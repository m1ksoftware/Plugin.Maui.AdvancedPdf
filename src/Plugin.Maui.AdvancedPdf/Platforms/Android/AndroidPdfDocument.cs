// --------------------------------------------------------------------------------------------------------------------
// File:        AndroidPdfDocument.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-11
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

using Android.Content;
using Android.Graphics;
using Android.Graphics.Pdf;
using Android.Graphics.Pdf.Content;
using Android.Graphics.Pdf.Models;
using Android.OS;
using Android.OS.Ext;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Security;
using Plugin.Maui.AdvancedPdf.Text;
using JavaFile = Java.IO.File;

namespace Plugin.Maui.AdvancedPdf.Platforms.Android;

/// <summary>
/// Android: a document opened by the engine of the system. Android 15+ opens
/// password protected documents with <c>PdfRenderer</c> and <c>LoadParams</c>; Android 11–14 with the SDK extension 13
/// with <c>PdfRendererPreV</c>; the older versions get an unprotected copy made by <see cref="PdfUnlocker"/> in the
/// private cache of the app, deleted when the document is closed.
/// </summary>
/// <remarks>
/// The engine draws one page at a time and is not thread safe: every call goes through a lock, and
/// <see cref="Dispose"/> waits for the drawing in progress.
/// </remarks>
internal sealed class AndroidPdfDocument : IDisposable
{
	/// <summary>
	/// The folder of the unprotected copies, in the cache of the app.
	/// </summary>
	private const string CopiesFolder = "advanced-pdf";

	/// <summary>
	/// The lock of the engine.
	/// </summary>
	private readonly object gate = new();

	/// <summary>
	/// The engine of Android 15+ and of the documents without password, or <see langword="null"/>.
	/// </summary>
	private readonly PdfRenderer? renderer;

	/// <summary>
	/// The engine of Android 11–14 with the SDK extension 13, or <see langword="null"/>.
	/// </summary>
	private readonly PdfRendererPreV? rendererPreV;

	/// <summary>
	/// The unprotected copy to delete when closed, or <see langword="null"/>.
	/// </summary>
	private readonly string? copyPath;

	/// <summary>
	/// The sizes of the pages, in points.
	/// </summary>
	private readonly PdfSize[] sizes;

	/// <summary>
	/// Whether the copies of a previous run were deleted: 1 after the first opening.
	/// </summary>
	private static int oldCopiesDeleted;

	/// <summary>
	/// Whether the document is closed.
	/// </summary>
	private bool closed;

	/// <summary>
	/// Initializes a new instance of the <see cref="AndroidPdfDocument"/> class.
	/// </summary>
	/// <param name="renderer">The engine of Android 15+ or of the documents without password.</param>
	/// <param name="rendererPreV">The engine of Android 11–14.</param>
	/// <param name="copyPath">The unprotected copy to delete when closed.</param>
	private AndroidPdfDocument(PdfRenderer? renderer, PdfRendererPreV? rendererPreV, string? copyPath)
	{
		this.renderer = renderer;
		this.rendererPreV = rendererPreV;
		this.copyPath = copyPath;
#pragma warning disable CA1416 // PdfRendererPreV: Android 11–14 with the SDK extension 13 (PreVAvailable)
		int count = renderer?.PageCount ?? rendererPreV?.PageCount ?? 0;
#pragma warning restore CA1416
		this.sizes = new PdfSize[count];
		try
		{
			for (int i = 0; i < count; i++)
			{
				this.sizes[i] = this.ReadSize(i);
			}
		}
		catch
		{
			// A page the engine cannot read: the engine (and its descriptor) closed here, the caller gets the error
			this.Dispose();
			throw;
		}
	}

	/// <summary>
	/// Gets the pages.
	/// </summary>
	public int PageCount => this.sizes.Length;

	/// <summary>
	/// Gets the sizes of the pages, in points.
	/// </summary>
	internal IReadOnlyList<PdfSize> PageSizes => this.sizes;

	/// <summary>
	/// Gets a value indicating whether the engine reads the text and the links of the pages (Android 15+): the search
	/// and the links of the documents whose text PdfPig does not read (<see cref="SearchNative"/>,
	/// <see cref="ReadLinksNative"/>).
	/// </summary>
	internal bool HasNativeText => this.renderer != null && OperatingSystem.IsAndroidVersionAtLeast(35);

	/// <summary>
	/// Gets the file whose text is read for the search: the document, or its unprotected copy.
	/// </summary>
	internal string TextPath { get; private init; } = string.Empty;

	/// <summary>
	/// Gets the password of <see cref="TextPath"/>, or <see langword="null"/>.
	/// </summary>
	internal string? TextPassword { get; private init; }

	/// <summary>
	/// Gets a value indicating whether the system opens password protected documents (Android 15+, or 11–14 with the
	/// SDK extension 13).
	/// </summary>
	private static bool NativePasswords => OperatingSystem.IsAndroidVersionAtLeast(35) || PreVAvailable;

	/// <summary>
	/// Gets a value indicating whether <c>PdfRendererPreV</c> is available (Android 11–14 with the SDK extension 13).
	/// </summary>
	/// <remarks>
	/// <c>SdkExtensions.getExtensionVersion</c> exists since Android 11 (API 30), though the binding marks it 33; the
	/// extension of Android 12 (S, API 31) is read.
	/// </remarks>
#pragma warning disable CA1416
	private static bool PreVAvailable
		=> OperatingSystem.IsAndroidVersionAtLeast(30) && !OperatingSystem.IsAndroidVersionAtLeast(35)
			&& SdkExtensions.GetExtensionVersion(31) >= 13;
#pragma warning restore CA1416

	/// <summary>
	/// Opens a document, off the main thread.
	/// </summary>
	/// <param name="context">The context (for the cache folder).</param>
	/// <param name="path">The file.</param>
	/// <param name="password">The password, or <see langword="null"/> to open it without.</param>
	/// <param name="cancellationToken">Stops before opening.</param>
	/// <returns>The document, or why it is not open.</returns>
	public static Task<PdfOpenResult<AndroidPdfDocument>> OpenAsync(Context context, string path, string? password, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		string cache = System.IO.Path.Combine(context.CacheDir!.AbsolutePath, CopiesFolder);
		return Task.Run(() => Open(cache, path, password), cancellationToken);
	}

	/// <summary>
	/// Draws a part of a page in a bitmap.
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <param name="bitmap">The bitmap (ARGB 8888), already filled with the color of the page.</param>
	/// <param name="scale">The pixels of the bitmap for one point of the page.</param>
	/// <param name="left">The left side of the bitmap in the scaled page, in pixels.</param>
	/// <param name="top">The top side of the bitmap in the scaled page, in pixels.</param>
	/// <returns><see langword="false"/> when the document is closed.</returns>
	public bool Render(int index, Bitmap bitmap, double scale, double left, double top)
	{
		ArgumentNullException.ThrowIfNull(bitmap);
		using var transform = new Matrix();
		transform.SetScale((float)scale, (float)scale);
		transform.PostTranslate((float)-left, (float)-top);
		lock (this.gate)
		{
			if (this.closed)
			{
				return false;
			}

			if (this.renderer != null)
			{
				// Closed explicitly: disposing the binding does not close the page, and the engine opens one at a time
				using PdfRenderer.Page page = this.renderer.OpenPage(index);
				try
				{
					page.Render(bitmap, null, transform, PdfRenderMode.ForDisplay);
				}
				finally
				{
					page.Close();
				}
			}
			else if (this.rendererPreV != null)
			{
#pragma warning disable CA1416 // PdfRendererPreV: Android 11–14 with the SDK extension 13 (PreVAvailable)
				using PdfRendererPreV.Page page = this.rendererPreV.OpenPage(index);
				using RenderParams parameters = new RenderParams.Builder((int)RenderParamsRenderMode.ForDisplay).Build();
				try
				{
					page.Render(bitmap, null, transform, parameters);
				}
				finally
				{
					page.Close();
				}
#pragma warning restore CA1416
			}

			return true;
		}
	}

	/// <summary>
	/// Searches a text in a page with the engine of the system (Android 15+), for the documents whose text PdfPig does
	/// not read. The engine ignores upper and lower case, not accents.
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <param name="query">The text, with its spaces made one.</param>
	/// <returns>The texts found, or <see langword="null"/> when the engine has no text (or the document is closed).</returns>
	internal IReadOnlyList<PdfTextMatch>? SearchNative(int index, string query)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(35))
		{
			return null;
		}

		lock (this.gate)
		{
			if (this.closed || this.renderer == null)
			{
				return null;
			}

			using PdfRenderer.Page page = this.renderer.OpenPage(index);
			try
			{
				var matches = new List<PdfTextMatch>();
				IList<PageMatchBounds> found = page.SearchText(query);
				try
				{
					foreach (PageMatchBounds match in found)
					{
						using (match)
						{
							PdfRect[] bounds = ToRects(match.Bounds);
							if (bounds.Length > 0)
							{
								matches.Add(new(index, match.TextStartIndex, query.Length, bounds));
							}
						}
					}
				}
				finally
				{
					Release(found);
				}

				return matches;
			}
			finally
			{
				page.Close();
			}
		}
	}

	/// <summary>
	/// Reads the links of a page with the engine of the system (Android 15+), for the documents whose text PdfPig does
	/// not read.
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <returns>The links to a page of the document (from 0) or to a web address, or <see langword="null"/> when the
	/// engine has no links (or the document is closed).</returns>
	internal IReadOnlyList<PdfLink>? ReadLinksNative(int index)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(35))
		{
			return null;
		}

		lock (this.gate)
		{
			if (this.closed || this.renderer == null)
			{
				return null;
			}

			using PdfRenderer.Page page = this.renderer.OpenPage(index);
			try
			{
				var links = new List<PdfLink>();
				IList<PdfPageGotoLinkContent> gotoLinks = page.GotoLinks;
				IList<PdfPageLinkContent> webLinks = page.LinkContents;
				try
				{
					foreach (PdfPageGotoLinkContent link in gotoLinks)
					{
						using (link)
						{
							using PdfPageGotoLinkContent.Destination destination = link.GetDestination();
							int target = destination.PageNumber;
							if (target >= 0 && target < this.sizes.Length)
							{
								links.AddRange(ToRects(link.Bounds).Select(bounds => new PdfLink(index, bounds, target, null)));
							}
						}
					}

					foreach (PdfPageLinkContent link in webLinks)
					{
						using (link)
						{
							using global::Android.Net.Uri? uri = link.Uri;
							if (Uri.TryCreate(uri?.ToString(), UriKind.Absolute, out Uri? address))
							{
								links.AddRange(ToRects(link.Bounds).Select(bounds => new PdfLink(index, bounds, -1, address)));
							}
						}
					}
				}
				finally
				{
					Release(gotoLinks);
					Release(webLinks);
				}

				return links;
			}
			finally
			{
				page.Close();
			}
		}
	}

	/// <summary>
	/// Closes the engine (after the drawing in progress) and deletes the unprotected copy.
	/// </summary>
	public void Dispose()
	{
		lock (this.gate)
		{
			if (this.closed)
			{
				return;
			}

			this.closed = true;
			this.renderer?.Close();
			this.renderer?.Dispose();
#pragma warning disable CA1416 // PdfRendererPreV: Android 11–14 with the SDK extension 13 (PreVAvailable)
			this.rendererPreV?.Close();
#pragma warning restore CA1416
			this.rendererPreV?.Dispose();
		}

		DeleteCopy(this.copyPath);
	}

	/// <summary>
	/// Opens a document.
	/// </summary>
	/// <param name="cache">The folder of the unprotected copies.</param>
	/// <param name="path">The file.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <returns>The document, or why it is not open.</returns>
	private static PdfOpenResult<AndroidPdfDocument> Open(string cache, string path, string? password)
	{
		DeleteOldCopies(cache);
		if (!File.Exists(path))
		{
			return new(PdfOpenStatus.FileNotFound);
		}

		if (password == null)
		{
			try
			{
				return new(PdfOpenStatus.Opened, OpenNative(path, null));
			}
			catch (Java.Lang.SecurityException exception)
			{
				// A password is needed: the system asks it, or a copy is made (also without password: the documents
				// protected only by an owner password, if this engine refuses them)
				return NativePasswords ? new(PdfOpenStatus.NeedsPassword, null, exception) : OpenCopy(cache, path, null);
			}
			catch (Exception exception) when (exception is Java.IO.IOException or Java.Lang.IllegalArgumentException or IOException)
			{
				return new(PdfOpenStatus.Unreadable, null, exception);
			}
		}

		if (!NativePasswords)
		{
			return OpenCopy(cache, path, password);
		}

		try
		{
			return new(PdfOpenStatus.Opened, OpenNative(path, password));
		}
		catch (Java.Lang.SecurityException exception)
		{
			return new(PdfOpenStatus.WrongPassword, null, exception);
		}
		catch (Exception exception) when (exception is Java.IO.IOException or Java.Lang.IllegalArgumentException or IOException)
		{
			return new(PdfOpenStatus.Unreadable, null, exception);
		}
	}

	/// <summary>
	/// Opens a document with the engine of the system.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <returns>The document.</returns>
	private static AndroidPdfDocument OpenNative(string path, string? password)
	{
		ParcelFileDescriptor descriptor = ParcelFileDescriptor.Open(new JavaFile(path), ParcelFileMode.ReadOnly)!;
		try
		{
			if (password == null)
			{
				return new(new PdfRenderer(descriptor), null, null) { TextPath = path };
			}

			if (OperatingSystem.IsAndroidVersionAtLeast(35))
			{
				using LoadParams parameters = new LoadParams.Builder().SetPassword(password).Build();
				return new(new PdfRenderer(descriptor, parameters), null, null) { TextPath = path, TextPassword = password };
			}

#pragma warning disable CA1416 // LoadParams and PdfRendererPreV: Android 11–14 with the SDK extension 13 (PreVAvailable)
			using LoadParams parametersPreV = new LoadParams.Builder().SetPassword(password).Build();
			return new(null, new PdfRendererPreV(descriptor, parametersPreV), null) { TextPath = path, TextPassword = password };
#pragma warning restore CA1416
		}
		catch
		{
			// The engine takes the descriptor only when it opens the document
			descriptor.Close();
			throw;
		}
	}

	/// <summary>
	/// Opens the unprotected copy of a document (Android before 11, and 11–14 without the SDK extension 13).
	/// </summary>
	/// <param name="cache">The folder of the copies.</param>
	/// <param name="path">The file.</param>
	/// <param name="password">The password, or <see langword="null"/> to try only the empty one.</param>
	/// <returns>The document, or why it is not open.</returns>
	private static PdfOpenResult<AndroidPdfDocument> OpenCopy(string cache, string path, string? password)
	{
		AdvancedPdfOptions options = AdvancedPdfOptions.Current;
		if (new FileInfo(path).Length > options.MaxUnlockFileSize)
		{
			return new(PdfOpenStatus.TooLarge);
		}

		Directory.CreateDirectory(cache);
		string copy = System.IO.Path.Combine(cache, Guid.NewGuid().ToString("N") + ".pdf");

		// The copy stays only when a document opens it (deleted when closed) or when the copy still running deletes it;
		// any other way out deletes it here, also an exception not foreseen
		bool handedOver = false;
		try
		{
			// The copy cannot be stopped: past the time it is left to end, and deleted then
			Task<PdfUnlockResult> work = Task.Run(() =>
			{
				using FileStream source = File.OpenRead(path);
				using FileStream target = File.Create(copy);
				return PdfUnlocker.CopyUnlocked(source, password, target);
			});
			bool finished;
			try
			{
				finished = work.Wait(options.UnlockTimeout);
			}
			catch (AggregateException aggregate) when (aggregate.InnerException is { } inner)
			{
				// The error of the copy itself (the file, the disk, PdfPig); no memory left goes on as it is
				if (inner is OutOfMemoryException)
				{
					System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(inner);
				}

				return new(PdfOpenStatus.Unreadable, null, inner);
			}

			if (!finished)
			{
				handedOver = true;
				_ = work.ContinueWith(_ => DeleteCopy(copy), TaskScheduler.Default);
				return new(PdfOpenStatus.TooLarge);
			}

			switch (work.Result.Status)
			{
				case PdfUnlockStatus.Unlocked:
					// The text, the links and the outline from the original: the copy keeps only the pages
					AndroidPdfDocument document = OpenCopied(copy, path, password);
					handedOver = true;
					return new(PdfOpenStatus.Opened, document);
				case PdfUnlockStatus.PasswordRequired:
					return new(PdfOpenStatus.NeedsPassword);
				case PdfUnlockStatus.WrongPassword:
					return new(PdfOpenStatus.WrongPassword);
				default:
					return new(PdfOpenStatus.Unreadable);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return new(PdfOpenStatus.Unreadable, null, exception);
		}
		finally
		{
			if (!handedOver)
			{
				DeleteCopy(copy);
			}
		}
	}

	/// <summary>
	/// Opens the unprotected copy with the engine of the system.
	/// </summary>
	/// <param name="copy">The copy, deleted when the document is closed.</param>
	/// <param name="path">The original, for the text, the links and the outline.</param>
	/// <param name="password">The password of the original, or <see langword="null"/>.</param>
	/// <returns>The document.</returns>
	private static AndroidPdfDocument OpenCopied(string copy, string path, string? password)
	{
		ParcelFileDescriptor descriptor = ParcelFileDescriptor.Open(new JavaFile(copy), ParcelFileMode.ReadOnly)!;
		PdfRenderer renderer;
		try
		{
			renderer = new PdfRenderer(descriptor);
		}
		catch
		{
			// The engine takes the descriptor only when it opens the document
			descriptor.Close();
			throw;
		}

		// A failure reading the pages closes the engine in the constructor
		return new AndroidPdfDocument(renderer, null, copy) { TextPath = path, TextPassword = password };
	}

	/// <summary>
	/// Deletes an unprotected copy.
	/// </summary>
	/// <param name="path">The copy, or <see langword="null"/>.</param>
	private static void DeleteCopy(string? path)
	{
		if (path == null)
		{
			return;
		}

		try
		{
			File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Deleted at the next start
		}
	}

	/// <summary>
	/// Deletes the copies left by a run of the app that was killed, once per run.
	/// </summary>
	/// <param name="cache">The folder of the copies.</param>
	private static void DeleteOldCopies(string cache)
	{
		if (Interlocked.Exchange(ref oldCopiesDeleted, 1) == 1)
		{
			return;
		}

		if (!Directory.Exists(cache))
		{
			return;
		}

		foreach (string file in Directory.EnumerateFiles(cache, "*.pdf"))
		{
			DeleteCopy(file);
		}
	}

	/// <summary>
	/// Converts the rectangles of the engine, in points from the top left corner of the page as drawn, releasing them.
	/// </summary>
	/// <param name="rects">The rectangles.</param>
	/// <returns>The rectangles with an area.</returns>
	private static PdfRect[] ToRects(IList<global::Android.Graphics.RectF> rects)
	{
		var converted = new List<PdfRect>(rects.Count);
		try
		{
			foreach (global::Android.Graphics.RectF rect in rects)
			{
				using (rect)
				{
					if (rect.Width() > 0 && rect.Height() > 0)
					{
						converted.Add(new(rect.Left, rect.Top, rect.Width(), rect.Height()));
					}
				}
			}
		}
		finally
		{
			Release(rects);
		}

		return [.. converted];
	}

	/// <summary>
	/// Releases a list given by the engine: its Java object, not left to the collector (a search of a long document makes
	/// many of them).
	/// </summary>
	/// <param name="list">The list.</param>
	private static void Release(object list) => (list as IDisposable)?.Dispose();

	/// <summary>
	/// Reads the size of a page.
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <returns>The size, in points.</returns>
	private PdfSize ReadSize(int index)
	{
		lock (this.gate)
		{
			if (this.renderer != null)
			{
				using PdfRenderer.Page page = this.renderer.OpenPage(index);
				try
				{
					return new(page.Width, page.Height);
				}
				finally
				{
					page.Close();
				}
			}

#pragma warning disable CA1416 // PdfRendererPreV: Android 11–14 with the SDK extension 13 (PreVAvailable)
			using PdfRendererPreV.Page pagePreV = this.rendererPreV!.OpenPage(index);
			try
			{
				return new(pagePreV.Width, pagePreV.Height);
			}
			finally
			{
				pagePreV.Close();
			}
#pragma warning restore CA1416
		}
	}
}
