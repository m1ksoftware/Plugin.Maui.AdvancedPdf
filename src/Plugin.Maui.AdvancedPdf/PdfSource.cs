// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSource.cs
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

using Plugin.Maui.AdvancedPdf.Sources;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// The document shown by a <see cref="PdfView"/>: a file, a stream, bytes, a file of the app package or a web address.
/// </summary>
/// <remarks>
/// The engines of the systems read files: a document that is not a file is copied once into a file of the private cache
/// of the app, deleted when no viewer shows it any longer (and at the next start, if the app was killed). A downloaded
/// document can also be kept in the cache for the next time (<see cref="FromUri"/>).
/// </remarks>
public abstract class PdfSource
{
	/// <summary>
	/// Guards <see cref="users"/> and <see cref="acquiring"/>.
	/// </summary>
	private readonly Lock counts = new();

	/// <summary>
	/// The viewers that use the file of the source.
	/// </summary>
	private int users;

	/// <summary>
	/// The viewers getting the file now: the copy is not deleted under them.
	/// </summary>
	private int acquiring;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfSource"/> class.
	/// </summary>
	private protected PdfSource()
	{
	}

	/// <summary>
	/// Gets the name of the document, for the password requests, the messages of the app and the file shared.
	/// </summary>
	public abstract string Name { get; }

	/// <summary>
	/// A document in a file of the device.
	/// </summary>
	/// <param name="path">The full path of the file.</param>
	/// <returns>The source.</returns>
	public static PdfSource FromFile(string path) => new FilePdfSource(path);

	/// <summary>
	/// A document read from a stream, e.g. a response of the app's own client or a decrypted file. The stream is copied
	/// when the document is shown and disposed; the copy serves the reloads, and is deleted when no viewer shows the
	/// document.
	/// </summary>
	/// <param name="open">Opens a new stream of the document; called again if the document is shown after its copy was deleted.</param>
	/// <param name="name">The name of the document (default "document.pdf").</param>
	/// <returns>The source.</returns>
	public static PdfSource FromStream(Func<CancellationToken, Task<Stream>> open, string? name = null) => new StreamPdfSource(open, name);

	/// <summary>
	/// A document read from a stream already open. The stream can be read only once: it is copied when the document is
	/// first shown and disposed, and the copy is kept as long as the source (deleted when the source is collected, and at
	/// the next start), so the source can be shown again.
	/// </summary>
	/// <param name="stream">The stream, read from its position.</param>
	/// <param name="name">The name of the document (default "document.pdf").</param>
	/// <returns>The source.</returns>
	public static PdfSource FromStream(Stream stream, string? name = null)
	{
		ArgumentNullException.ThrowIfNull(stream);
		int read = 0;
		return new StreamPdfSource(
			_ => Interlocked.Exchange(ref read, 1) == 0
				? Task.FromResult(stream)
				: throw new InvalidOperationException("The stream of the document was already read and cannot be read again."),
			name,
			keepCopy: true);
	}

	/// <summary>
	/// Deletes the documents downloaded and kept in the cache by <see cref="FromUri"/> (e.g. at the sign out of a user, or
	/// to get the new version of a document changed on the server). The documents shown now are deleted when it is
	/// possible.
	/// </summary>
	public static void ClearDownloadCache() => PdfSourceFiles.ClearDownloads();

	/// <summary>
	/// A document in memory.
	/// </summary>
	/// <param name="bytes">The bytes of the PDF file (not copied: do not change them while the document is opened).</param>
	/// <param name="name">The name of the document (default "document.pdf").</param>
	/// <returns>The source.</returns>
	public static PdfSource FromBytes(byte[] bytes, string? name = null)
	{
		ArgumentNullException.ThrowIfNull(bytes);
		return new StreamPdfSource(_ => Task.FromResult<Stream>(new MemoryStream(bytes, writable: false)), name);
	}

	/// <summary>
	/// A document in the package of the app (a <c>MauiAsset</c>, e.g. <c>Resources/Raw/guide.pdf</c> as "guide.pdf").
	/// </summary>
	/// <param name="fileName">The name of the file in the package, as for <c>FileSystem.OpenAppPackageFileAsync</c>.</param>
	/// <returns>The source.</returns>
	public static PdfSource FromAppPackage(string fileName) => new AppPackagePdfSource(fileName);

	/// <summary>
	/// A document on the web, downloaded when it is first shown (the view stays <see cref="PdfViewState.Loading"/>
	/// meanwhile); a download that fails is <see cref="PdfLoadError.SourceUnavailable"/>.
	/// </summary>
	/// <param name="uri">The address: <c>http</c> or <c>https</c> (a <c>file</c> address is a file).</param>
	/// <param name="headers">Headers of the request, e.g. an authorization; none by default.</param>
	/// <param name="cache">
	/// Whether the file is kept in the cache of the app and shown again without downloading it (default); otherwise it
	/// is deleted when no viewer shows it.
	/// </param>
	/// <param name="client">The client of the download, e.g. with the handler of the app; a shared one by default.</param>
	/// <returns>The source.</returns>
	public static PdfSource FromUri(Uri uri, IReadOnlyDictionary<string, string>? headers = null, bool cache = true, HttpClient? client = null)
	{
		ArgumentNullException.ThrowIfNull(uri);
		return uri.IsAbsoluteUri && uri.IsFile ? new FilePdfSource(uri.LocalPath) : new UriPdfSource(uri, headers, cache, client);
	}

	/// <summary>
	/// Gives the file of the document, copying or downloading it the first time; every call is matched by a
	/// <see cref="ReleaseFile"/>.
	/// </summary>
	/// <param name="cancellationToken">Stops the copy or the download.</param>
	/// <returns>The full path of the file.</returns>
	internal async Task<string> AcquireFileAsync(CancellationToken cancellationToken)
	{
		lock (this.counts)
		{
			this.acquiring++;
		}

		bool acquired = false;
		try
		{
			string path = await this.GetFileAsync(cancellationToken).ConfigureAwait(false);
			lock (this.counts)
			{
				this.users++;
				acquired = true;
			}

			return path;
		}
		finally
		{
			bool unused;
			lock (this.counts)
			{
				this.acquiring--;
				unused = !acquired && this.users == 0 && this.acquiring == 0;
			}

			// A copy made for a viewer that stopped meanwhile, with no other viewer: deleted
			if (unused)
			{
				this.DeleteFile();
			}
		}
	}

	/// <summary>
	/// A viewer no longer uses the file: the copy is deleted when no viewer uses it or is getting it.
	/// </summary>
	internal void ReleaseFile()
	{
		bool unused;
		lock (this.counts)
		{
			this.users = Math.Max(0, this.users - 1);
			unused = this.users == 0 && this.acquiring == 0;
		}

		if (unused)
		{
			this.DeleteFile();
		}
	}

	/// <summary>
	/// The file of the source could not be opened as a PDF: a download kept in the cache is deleted, so the next opening
	/// downloads it again.
	/// </summary>
	internal virtual void InvalidateFile()
	{
	}

	/// <summary>
	/// Gives the file of the document, copying or downloading it the first time.
	/// </summary>
	/// <param name="cancellationToken">Stops the copy or the download.</param>
	/// <returns>The full path of the file.</returns>
	private protected abstract Task<string> GetFileAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Deletes the copy of the document, if the source made one.
	/// </summary>
	private protected virtual void DeleteFile()
	{
	}
}

/// <summary>
/// A document in a file of the device. The engines of the systems read the file directly, without copying it.
/// </summary>
public sealed class FilePdfSource : PdfSource
{
	/// <summary>
	/// Initializes a new instance of the <see cref="FilePdfSource"/> class.
	/// </summary>
	/// <param name="path">The full path of the file.</param>
	public FilePdfSource(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		Path = path;
	}

	/// <summary>
	/// Gets the full path of the file.
	/// </summary>
	public string Path { get; }

	/// <inheritdoc/>
	public override string Name => System.IO.Path.GetFileName(Path);

	/// <inheritdoc/>
	private protected override Task<string> GetFileAsync(CancellationToken cancellationToken) => Task.FromResult(Path);
}

/// <summary>
/// A document read from a stream, or from bytes in memory: copied once into a file of the cache.
/// </summary>
public sealed class StreamPdfSource : PdfSource
{
	/// <summary>
	/// Opens the stream.
	/// </summary>
	private readonly Func<CancellationToken, Task<Stream>> open;

	/// <summary>
	/// The copy of the document.
	/// </summary>
	private readonly PdfSourceCopy copy;

	/// <summary>
	/// Initializes a new instance of the <see cref="StreamPdfSource"/> class.
	/// </summary>
	/// <param name="open">Opens a new stream of the document, each time a copy is needed.</param>
	/// <param name="name">The name of the document (default "document.pdf").</param>
	public StreamPdfSource(Func<CancellationToken, Task<Stream>> open, string? name = null)
		: this(open, name, keepCopy: false)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="StreamPdfSource"/> class.
	/// </summary>
	/// <param name="open">Opens the stream.</param>
	/// <param name="name">The name of the document.</param>
	/// <param name="keepCopy">Whether the copy is kept as long as the source (a stream that can be read only once).</param>
	internal StreamPdfSource(Func<CancellationToken, Task<Stream>> open, string? name, bool keepCopy)
	{
		ArgumentNullException.ThrowIfNull(open);
		this.open = open;
		this.copy = new PdfSourceCopy(keepCopy);
		Name = string.IsNullOrWhiteSpace(name) ? "document.pdf" : name;
	}

	/// <inheritdoc/>
	public override string Name { get; }

	/// <inheritdoc/>
	private protected override Task<string> GetFileAsync(CancellationToken cancellationToken)
		=> this.copy.GetAsync(Name, this.open, cancellationToken);

	/// <inheritdoc/>
	private protected override void DeleteFile() => this.copy.Delete();
}

/// <summary>
/// A document in the package of the app: copied into a file of the cache when shown.
/// </summary>
public sealed class AppPackagePdfSource : PdfSource
{
	/// <summary>
	/// The copy of the document.
	/// </summary>
	private readonly PdfSourceCopy copy = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="AppPackagePdfSource"/> class.
	/// </summary>
	/// <param name="fileName">The name of the file in the package.</param>
	public AppPackagePdfSource(string fileName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
		FileName = fileName;
	}

	/// <summary>
	/// Gets the name of the file in the package.
	/// </summary>
	public string FileName { get; }

	/// <inheritdoc/>
	public override string Name => System.IO.Path.GetFileName(FileName);

	/// <inheritdoc/>
	private protected override Task<string> GetFileAsync(CancellationToken cancellationToken)
		=> this.copy.GetAsync(Name, _ => PdfSourceFiles.OpenAppPackageFile(FileName), cancellationToken);

	/// <inheritdoc/>
	private protected override void DeleteFile() => this.copy.Delete();
}

/// <summary>
/// A document on the web: downloaded when shown, and kept in the cache of the app when asked.
/// </summary>
public sealed class UriPdfSource : PdfSource
{
	/// <summary>
	/// The client of the download, or <see langword="null"/> for the shared one.
	/// </summary>
	private readonly HttpClient? client;

	/// <summary>
	/// The copy of the document when it is not kept.
	/// </summary>
	private readonly PdfSourceCopy copy = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="UriPdfSource"/> class.
	/// </summary>
	/// <param name="uri">The address, <c>http</c> or <c>https</c>.</param>
	/// <param name="headers">Headers of the request, or <see langword="null"/>.</param>
	/// <param name="cache">Whether the file is kept in the cache of the app.</param>
	/// <param name="client">The client of the download, or <see langword="null"/> for a shared one.</param>
	public UriPdfSource(Uri uri, IReadOnlyDictionary<string, string>? headers = null, bool cache = true, HttpClient? client = null)
	{
		ArgumentNullException.ThrowIfNull(uri);
		if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
		{
			throw new ArgumentException("The address must be absolute, http or https.", nameof(uri));
		}

		Uri = uri;
		Headers = headers ?? new Dictionary<string, string>();
		Cache = cache;
		this.client = client;
	}

	/// <summary>
	/// Gets the address of the document.
	/// </summary>
	public Uri Uri { get; }

	/// <summary>
	/// Gets the headers of the request.
	/// </summary>
	public IReadOnlyDictionary<string, string> Headers { get; }

	/// <summary>
	/// Gets a value indicating whether the file is kept in the cache of the app.
	/// </summary>
	public bool Cache { get; }

	/// <inheritdoc/>
	public override string Name => PdfSourceFiles.NameOf(Uri);

	/// <inheritdoc/>
	internal override void InvalidateFile()
	{
		if (Cache)
		{
			PdfSourceFiles.DeleteCachedDownload(Uri, Headers);
		}
		else
		{
			this.copy.Delete();
		}
	}

	/// <inheritdoc/>
	private protected override Task<string> GetFileAsync(CancellationToken cancellationToken)
		=> Cache
			? PdfSourceFiles.DownloadCachedAsync(Uri, Headers, this.client, cancellationToken)
			: this.copy.GetAsync(Name, token => PdfSourceFiles.DownloadAsync(Uri, Headers, this.client, token), cancellationToken, pdfOnly: true);

	/// <inheritdoc/>
	private protected override void DeleteFile() => this.copy.Delete();
}
