// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSourceFiles.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-19
// Author:      Michele Nucci
//
// Copyright (c) 2026 Michele Nucci
// SPDX-License-Identifier: Apache-2.0
//
// Licensed under the Apache License, Version 2.0 (the "License"); you may not use this file except in compliance
// with the License. You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software distributed under the License is distributed
// on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for
// the specific language governing permissions and limitations under the License.
// --------------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Plugin.Maui.AdvancedPdf.Sources;

/// <summary>
/// The files of the sources that are not files (<see cref="PdfSource"/>): the copies of streams, bytes and files of the
/// package, deleted when no viewer shows them and at the next start, and the downloads kept in the cache.
/// </summary>
/// <remarks>
/// The folders are in the cache of the app, apart from the unprotected copies of the viewer on Android (which are deleted
/// by their own rule).
/// </remarks>
internal static class PdfSourceFiles
{
	/// <summary>
	/// The folder of the copies, in the cache of the app.
	/// </summary>
	private const string CopiesFolder = "advanced-pdf-sources";

	/// <summary>
	/// The folder of the downloads kept, in the cache of the app.
	/// </summary>
	private const string DownloadsFolder = "advanced-pdf-downloads";

	/// <summary>
	/// The client of the downloads, created when first used.
	/// </summary>
	private static readonly Lazy<HttpClient> SharedClient = new(() => new HttpClient { Timeout = TimeSpan.FromMinutes(2) });

	/// <summary>
	/// One download of the same file at a time, by key: two viewers of the same document share it, other documents do
	/// not wait for it.
	/// </summary>
	private static readonly ConcurrentDictionary<string, SemaphoreSlim> DownloadGates = new();

	/// <summary>
	/// The root of the folders; the cache of the app by default.
	/// </summary>
	private static string? root;

	/// <summary>
	/// 1 once the copies of an earlier run were deleted.
	/// </summary>
	private static int oldCopiesDeleted;

	/// <summary>
	/// Gets or sets the folder that holds the copies and the downloads: the cache of the app by default (tests change it).
	/// </summary>
	internal static string Root
	{
		get => root ??= FileSystem.CacheDirectory;
		set
		{
			root = value;
			oldCopiesDeleted = 0;
		}
	}

	/// <summary>
	/// Gets or sets how the files of the package are opened: <c>FileSystem.OpenAppPackageFileAsync</c> by default (tests
	/// change it).
	/// </summary>
	internal static Func<string, Task<Stream>> OpenAppPackageFile { get; set; } = FileSystem.OpenAppPackageFileAsync;

	/// <summary>
	/// Gives a name of a file for a web address: its last part, with ".pdf" when it has no extension.
	/// </summary>
	/// <param name="uri">The address.</param>
	/// <returns>The name.</returns>
	internal static string NameOf(Uri uri)
	{
		string last = Uri.UnescapeDataString(uri.Segments.Length > 0 ? uri.Segments[^1].Trim('/') : string.Empty);
		last = SafeName(last);
		return last.Length == 0 ? "document.pdf" : Path.HasExtension(last) ? last : last + ".pdf";
	}

	/// <summary>
	/// Copies a stream into a new file of the folder of the copies, in a folder of its own so it keeps its name (the name
	/// a share shows).
	/// </summary>
	/// <param name="name">The name of the document.</param>
	/// <param name="open">Opens the stream; it is disposed after the copy.</param>
	/// <param name="cancellationToken">Stops the copy.</param>
	/// <param name="pdfOnly">Whether a content that is not a PDF is refused (a download: a page of a captive portal).</param>
	/// <returns>The full path of the copy.</returns>
	internal static async Task<string> CopyAsync(string name, Func<CancellationToken, Task<Stream>> open, CancellationToken cancellationToken, bool pdfOnly = false)
	{
		string folder = Path.Combine(Root, CopiesFolder);
		DeleteOldCopies(folder);
		string own = Path.Combine(folder, Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(own);
		string path = Path.Combine(own, SafeName(name) is { Length: > 0 } safe ? safe : "document.pdf");
		try
		{
			Stream source = await open(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("The source gave no stream.");
			await using (source.ConfigureAwait(false))
			{
				await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
				await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
			}

			if (pdfOnly)
			{
				EnsurePdf(path);
			}

			return path;
		}
		catch
		{
			DeleteCopy(path);
			throw;
		}
	}

	/// <summary>
	/// Deletes a copy and its folder.
	/// </summary>
	/// <param name="path">The copy, or <see langword="null"/>.</param>
	internal static void DeleteCopy(string? path)
	{
		if (path == null)
		{
			return;
		}

		try
		{
			string? folder = Path.GetDirectoryName(path);
			if (folder != null && Directory.Exists(folder))
			{
				Directory.Delete(folder, recursive: true);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Deleted at the next start
		}
	}

	/// <summary>
	/// Downloads a document to a stream in memory (a copy deleted when no longer shown).
	/// </summary>
	/// <param name="uri">The address.</param>
	/// <param name="headers">The headers of the request.</param>
	/// <param name="client">The client, or <see langword="null"/> for the shared one.</param>
	/// <param name="cancellationToken">Stops the download.</param>
	/// <returns>The response, as a stream.</returns>
	internal static async Task<Stream> DownloadAsync(Uri uri, IReadOnlyDictionary<string, string> headers, HttpClient? client, CancellationToken cancellationToken)
	{
		HttpResponseMessage response = await SendAsync(uri, headers, client, cancellationToken).ConfigureAwait(false);
		return await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Gives the file of a document kept in the cache, downloading it when it is not there yet (through a partial file, so
	/// a download stopped leaves nothing).
	/// </summary>
	/// <param name="uri">The address.</param>
	/// <param name="headers">The headers of the request (part of the key: another user gets another file).</param>
	/// <param name="client">The client, or <see langword="null"/> for the shared one.</param>
	/// <param name="cancellationToken">Stops the download.</param>
	/// <returns>The full path of the file.</returns>
	internal static async Task<string> DownloadCachedAsync(Uri uri, IReadOnlyDictionary<string, string> headers, HttpClient? client, CancellationToken cancellationToken)
	{
		// In a folder of its own, with the name of the document: the name a share shows
		string key = Key(uri, headers);
		string folder = Path.Combine(Root, DownloadsFolder, key);
		string path = Path.Combine(folder, NameOf(uri));
		if (File.Exists(path))
		{
			return path;
		}

		SemaphoreSlim gate = DownloadGates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (File.Exists(path))
			{
				return path;
			}

			Directory.CreateDirectory(folder);
			string partial = path + ".part";
			try
			{
				using HttpResponseMessage response = await SendAsync(uri, headers, client, cancellationToken).ConfigureAwait(false);
				long written;
				await using (var target = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
				{
					await response.Content.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
					written = target.Length;
				}

				// A body cut short, or a page that is not a PDF (a captive portal, an error page with status 200): not kept
				if (response.Content.Headers.ContentLength is long length && length != written)
				{
					throw new IOException($"The download was cut short: {written} of {length} bytes.");
				}

				EnsurePdf(partial);
				File.Move(partial, path, overwrite: true);
				return path;
			}
			catch
			{
				TryDelete(partial);
				throw;
			}
		}
		finally
		{
			gate.Release();
		}
	}

	/// <summary>
	/// Deletes the download kept for an address and its headers (a file that could not be opened as a PDF).
	/// </summary>
	/// <param name="uri">The address.</param>
	/// <param name="headers">The headers.</param>
	internal static void DeleteCachedDownload(Uri uri, IReadOnlyDictionary<string, string> headers)
	{
		try
		{
			string folder = Path.Combine(Root, DownloadsFolder, Key(uri, headers));
			if (Directory.Exists(folder))
			{
				Directory.Delete(folder, recursive: true);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// In use: downloaded again another time
		}
	}

	/// <summary>
	/// Refuses a file that does not start as a PDF: <c>%PDF-</c> within its first kilobyte, as the readers accept it.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <exception cref="InvalidDataException">The file is not a PDF.</exception>
	private static void EnsurePdf(string path)
	{
		byte[] start = new byte[1024];
		int read;
		using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			read = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
		}

		if (start.AsSpan(0, read).IndexOf("%PDF-"u8) < 0)
		{
			throw new InvalidDataException("The source did not give a PDF document.");
		}
	}

	/// <summary>
	/// Deletes the downloads kept in the cache.
	/// </summary>
	internal static void ClearDownloads()
	{
		string folder = Path.Combine(Root, DownloadsFolder);
		try
		{
			if (Directory.Exists(folder))
			{
				Directory.Delete(folder, recursive: true);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A file in use: deleted another time
		}
	}

	/// <summary>
	/// Removes from a name what a file name cannot hold.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <returns>The name, possibly empty.</returns>
	private static string SafeName(string name)
	{
		char[] invalid = Path.GetInvalidFileNameChars();
		var builder = new StringBuilder(name.Length);
		foreach (char character in Path.GetFileName(name ?? string.Empty))
		{
			builder.Append(invalid.Contains(character) || character is '/' or '\\' or ':' ? '_' : character);
		}

		return builder.ToString().Trim().TrimStart('.');
	}

	/// <summary>
	/// Sends the request of a download.
	/// </summary>
	/// <param name="uri">The address.</param>
	/// <param name="headers">The headers.</param>
	/// <param name="client">The client, or <see langword="null"/> for the shared one.</param>
	/// <param name="cancellationToken">Stops the request.</param>
	/// <returns>The response, successful (its headers read, the content not yet).</returns>
	private static async Task<HttpResponseMessage> SendAsync(Uri uri, IReadOnlyDictionary<string, string> headers, HttpClient? client, CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, uri);
		foreach ((string header, string value) in headers)
		{
			request.Headers.TryAddWithoutValidation(header, value);
		}

		HttpResponseMessage response = await (client ?? SharedClient.Value).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		if (!response.IsSuccessStatusCode)
		{
			response.Dispose();
			throw new HttpRequestException($"The download failed: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
		}

		return response;
	}

	/// <summary>
	/// Gives the name of the file kept for an address and its headers.
	/// </summary>
	/// <param name="uri">The address.</param>
	/// <param name="headers">The headers.</param>
	/// <returns>A hash, in hexadecimal.</returns>
	private static string Key(Uri uri, IReadOnlyDictionary<string, string> headers)
	{
		var text = new StringBuilder(uri.AbsoluteUri);
		foreach ((string header, string value) in headers.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
		{
			text.Append('\n').Append(header.ToLowerInvariant()).Append(':').Append(value);
		}

		return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..32];
	}

	/// <summary>
	/// Deletes the copies left by a run of the app that was killed, once per run (before the first copy of this run).
	/// </summary>
	/// <param name="folder">The folder of the copies.</param>
	private static void DeleteOldCopies(string folder)
	{
		if (Interlocked.Exchange(ref oldCopiesDeleted, 1) == 1 || !Directory.Exists(folder))
		{
			return;
		}

		foreach (string old in Directory.EnumerateDirectories(folder))
		{
			try
			{
				Directory.Delete(old, recursive: true);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// In use: deleted another time
			}
		}
	}

	/// <summary>
	/// Deletes a file, if it can.
	/// </summary>
	/// <param name="path">The file.</param>
	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Left in the cache, which the system empties
		}
	}
}

/// <summary>
/// The copy of a source in a file, made once and shared by the viewers until it is deleted.
/// </summary>
internal sealed class PdfSourceCopy(bool keepCopy = false)
{
	/// <summary>
	/// One copy at a time.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// The copy, or <see langword="null"/>.
	/// </summary>
	private string? path;

	/// <summary>
	/// Gives the copy, making it the first time.
	/// </summary>
	/// <param name="name">The name of the document.</param>
	/// <param name="open">Opens the stream to copy.</param>
	/// <param name="cancellationToken">Stops the copy.</param>
	/// <param name="pdfOnly">Whether a content that is not a PDF is refused.</param>
	/// <returns>The full path of the copy.</returns>
	public async Task<string> GetAsync(string name, Func<CancellationToken, Task<Stream>> open, CancellationToken cancellationToken, bool pdfOnly = false)
	{
		await this.gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (this.path != null && File.Exists(this.path))
			{
				return this.path;
			}

			this.path = await PdfSourceFiles.CopyAsync(name, open, cancellationToken, pdfOnly).ConfigureAwait(false);
			return this.path;
		}
		finally
		{
			this.gate.Release();
		}
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="PdfSourceCopy"/> class: a copy kept as long as its source is deleted.
	/// </summary>
	~PdfSourceCopy() => PdfSourceFiles.DeleteCopy(this.path);

	/// <summary>
	/// Deletes the copy, unless it is kept as long as the source (a stream that cannot be read again).
	/// </summary>
	public void Delete()
	{
		if (keepCopy)
		{
			return;
		}

		string? deleted = Interlocked.Exchange(ref this.path, null);
		PdfSourceFiles.DeleteCopy(deleted);
	}
}
