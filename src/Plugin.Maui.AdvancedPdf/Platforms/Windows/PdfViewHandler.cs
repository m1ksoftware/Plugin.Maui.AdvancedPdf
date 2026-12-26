// --------------------------------------------------------------------------------------------------------------------
// File:        PdfViewHandler.cs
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

using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Media.Imaging;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Platforms.Windows;
using Plugin.Maui.AdvancedPdf.Security;
using Plugin.Maui.AdvancedPdf.Text;

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// Windows part of <see cref="PdfViewHandler"/>: <see cref="PdfDocumentView"/> with a <see cref="WindowsPdfDocument"/>; the
/// text, the search, the links and the outline read by PdfPig, as on Android.
/// </summary>
public partial class PdfViewHandler
{
	/// <summary>
	/// The document shown, or <see langword="null"/>.
	/// </summary>
	private WindowsPdfDocument? shown;

	/// <summary>
	/// The text of the document shown, for the search; <see langword="null"/> when too large or without document.
	/// </summary>
	private PdfTextIndex? text;

	/// <summary>
	/// The thumbnails of the document shown, by page and size in pixels.
	/// </summary>
	private PdfLruCache<(int Page, int Width, int Height), WriteableBitmap>? thumbnails;

	/// <summary>
	/// Draws one thumbnail at a time.
	/// </summary>
	private SemaphoreSlim? thumbnailGate;

	/// <summary>
	/// A copy of the document shown without the annotations the library draws: the engine may draw them too. Kept only when
	/// the file has some.
	/// </summary>
	private WindowsPdfDocument? plain;

	/// <summary>
	/// Gives where the view is in the document.
	/// </summary>
	/// <returns>The position, or <see langword="null"/>.</returns>
	internal PdfViewPosition? GetPosition() => Native?.GetPosition();

	/// <summary>
	/// Converts a point of the view to the page under it.
	/// </summary>
	/// <param name="point">The point, in units of the view.</param>
	/// <returns>The page and the point on it, or <see langword="null"/>.</returns>
	internal PdfPagePoint? ViewToPage(Microsoft.Maui.Graphics.Point point)
		=> Native?.ViewToPage(point.X, point.Y) is { } found ? new PdfPagePoint(found.Page, new Microsoft.Maui.Graphics.Point(found.X, found.Y)) : null;

	/// <summary>
	/// Converts a point of a page to the view.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="position">The point on the page.</param>
	/// <returns>The point of the view, or <see langword="null"/>.</returns>
	internal Microsoft.Maui.Graphics.Point? PageToView(int page, Microsoft.Maui.Graphics.Point position)
		=> Native?.PageToView(page, position.X, position.Y) is { } found ? new Microsoft.Maui.Graphics.Point(found.X, found.Y) : null;

	/// <summary>
	/// Gives the size of a page of the document shown.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The size, in points; empty without document or for a page not in it.</returns>
	internal PdfSize GetPageSize(int page)
		=> this.shown != null && page >= 1 && page <= this.shown.PageCount ? this.shown.PageSizes[page - 1] : default;

	/// <summary>
	/// Gives a thumbnail already drawn.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="width">The width, in pixels.</param>
	/// <param name="height">The height, in pixels.</param>
	/// <returns>The picture, or <see langword="null"/> when not in the cache.</returns>
	internal WriteableBitmap? GetCachedThumbnail(int page, int width, int height)
		=> this.thumbnails != null && this.thumbnails.TryGet((page, width, height), out WriteableBitmap bitmap) ? bitmap : null;

	/// <summary>
	/// Draws a thumbnail of a page, one at a time, and keeps it in the cache.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="width">The width, in pixels.</param>
	/// <param name="height">The height, in pixels.</param>
	/// <param name="cancellationToken">Stops before drawing.</param>
	/// <returns>The picture, or <see langword="null"/> without document or when the engine cannot draw it.</returns>
	internal async Task<WriteableBitmap?> RenderThumbnailAsync(int page, int width, int height, CancellationToken cancellationToken)
	{
		WindowsPdfDocument? document = this.shown;
		PdfLruCache<(int Page, int Width, int Height), WriteableBitmap>? cache = this.thumbnails;
		SemaphoreSlim? gate = this.thumbnailGate;
		if (document == null || cache == null || gate == null || page < 1 || page > document.PageCount || width < 1 || height < 1)
		{
			return null;
		}

		if (cache.TryGet((page, width, height), out WriteableBitmap cached))
		{
			return cached;
		}

		global::Windows.UI.Color pageColor = (VirtualView?.PageBackgroundColor ?? Colors.White).ToWindowsColor();
		bool inverted = VirtualView?.NightMode == true;
		await gate.WaitAsync(cancellationToken);
		try
		{
			if (cache.TryGet((page, width, height), out cached))
			{
				return cached;
			}

			(byte[] Pixels, int Width, int Height)? drawn = await document.RenderAsync(page - 1, width, pageColor, inverted, cancellationToken);
			if (drawn is not { } picture || !ReferenceEquals(document, this.shown))
			{
				return null;
			}

			var bitmap = new WriteableBitmap(picture.Width, picture.Height);
			using (Stream pixels = bitmap.PixelBuffer.AsStream())
			{
				pixels.Write(picture.Pixels, 0, picture.Pixels.Length);
			}

			bitmap.Invalidate();
			cache.Add((page, width, height), bitmap);
			return bitmap;
		}
		finally
		{
			gate.Release();
		}
	}

	/// <summary>
	/// Creates the native view.
	/// </summary>
	/// <returns>The view.</returns>
	protected override PdfDocumentView CreatePlatformView() => new();

	/// <summary>
	/// Follows the native view.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	protected override void ConnectHandler(PdfDocumentView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.CurrentPageChanged += this.OnCurrentPageChanged;
		platformView.PageTapped += this.OnPageTapped;
		platformView.ZoomChanged += this.OnZoomChanged;
		platformView.ReachedEnd += this.OnReachedEnd;
		platformView.DescribePage = (page, count) => VirtualView?.DescribePage(page, count) ?? string.Empty;
	}

	/// <summary>
	/// Stops following the native view; the document is closed by the shared part.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	partial void OnDisconnecting(PdfDocumentView platformView)
	{
		platformView.CurrentPageChanged -= this.OnCurrentPageChanged;
		platformView.PageTapped -= this.OnPageTapped;
		platformView.ZoomChanged -= this.OnZoomChanged;
		platformView.ReachedEnd -= this.OnReachedEnd;
		platformView.DescribePage = null;
		platformView.SetEditor(null);
		if (VirtualView is { } view)
		{
			view.Editor.TextReader = null;
		}
	}

	/// <summary>
	/// Gives the areas of the text selected: no selection of the text on Windows yet.
	/// </summary>
	/// <returns>None.</returns>
	internal IReadOnlyList<(int Page, IReadOnlyList<Rect> Areas)> GetSelectionAreas() => [];

	/// <summary>
	/// Shows the annotations in the native view, with the tool of the view.
	/// </summary>
	/// <param name="view">The view.</param>
	partial void ApplyAnnotations(PdfView view)
	{
		view.Editor.TextReader = this.ReadTextAreasAsync;
		bool shows = view.AnnotationMode != PdfAnnotationMode.None;
		Native?.SetEditor(shows ? view.Editor : null);
		Native?.SetPlainDocument(shows ? this.plain : null);
	}

	/// <summary>
	/// Draws again the annotations of a page (the thumbnails show the pages as the engine draws them).
	/// </summary>
	/// <param name="page">The page, from 1; 0 for every page.</param>
	partial void InvalidateAnnotations(int page) => Native?.RefreshAnnotations(page);

	/// <summary>
	/// The file has annotations: the pages are drawn from a copy without them, or a drawing moved would be seen twice.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="password">The password that opened it.</param>
	/// <param name="cancellation">Canceled when the document is no longer shown.</param>
	async partial void OnAnnotationsRead(string path, string? password, CancellationToken cancellation)
	{
		WindowsPdfDocument? made = null;
		try
		{
			byte[]? copy = await PdfAnnotationFile.CopyWithoutAnnotationsAsync(path, password, cancellation);
			made = copy == null ? null : await WindowsPdfDocument.OpenAsync(copy, path, password);
		}
		catch (Exception exception) when (exception is OperationCanceledException or OutOfMemoryException)
		{
			// Too large for a second copy: the pages stay as the engine draws them
			return;
		}

		if (made == null)
		{
			return;
		}

		if (cancellation.IsCancellationRequested || made.PageCount != this.shown?.PageCount || VirtualView is not { } view)
		{
			made.Dispose();
			return;
		}

		this.plain = made;
		if (view.AnnotationMode != PdfAnnotationMode.None)
		{
			Native?.SetPlainDocument(made);
		}
	}

	/// <summary>
	/// Reads the text of a page for the tools that mark it.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>Gives the areas of the words between two points; <see langword="null"/> without text.</returns>
	private async Task<Func<Point, Point, IReadOnlyList<Rect>>?> ReadTextAreasAsync(int page)
	{
		PdfTextIndex? index = this.text;
		PdfPageText? pageText = index == null ? null : await Task.Run(() => index.GetPage(page - 1));
		return pageText == null || !ReferenceEquals(index, this.text) ? null : (from, to) => PdfTextSelection.AreasBetween(pageText, from, to);
	}

	/// <summary>
	/// Tells the end already seen by the native view, when the document was laid out before its state.
	/// </summary>
	partial void OnDocumentShown()
	{
		if (Native is { } view && view.HasReachedEnd)
		{
			VirtualView?.SetReachedEnd();
		}
	}

	/// <summary>
	/// Applies the options of the view.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapOptions(PdfViewHandler handler, PdfView view)
		=> handler.Native?.SetOptions(view.PagePadding, view.PageSpacing, view.MaxPageWidth, view.MaxZoom, view.DoubleTapZoom, (view.PageBackgroundColor ?? Colors.White).ToWindowsColor(), view.ZoomMode, PdfPageArrangement.Of(view));

	/// <summary>
	/// Shows a page.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	/// <param name="args">The page (<see cref="PdfGoToPageRequest"/>).</param>
	private static void MapGoToPage(PdfViewHandler handler, PdfView view, object? args)
	{
		if (args is PdfGoToPageRequest request)
		{
			handler.Native?.GoToPage(request.Page, request.Animated);
		}
	}

	/// <summary>
	/// Applies the colors of the search.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapSearchColors(PdfViewHandler handler, PdfView view)
		=> handler.Native?.SetSearchColors(
			(view.SearchHighlightColor ?? Colors.Yellow).ToWindowsColor(),
			(view.CurrentSearchHighlightColor ?? Colors.Orange).ToWindowsColor());

	/// <summary>
	/// The color of the selection: of the frame of the annotation selected (no selection of the text on Windows yet).
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapSelectionColor(PdfViewHandler handler, PdfView view)
		=> handler.Native?.SetSelectionColor((view.SelectionColor ?? Colors.CornflowerBlue).ToWindowsColor());

	/// <summary>
	/// Applies the night mode.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapNightMode(PdfViewHandler handler, PdfView view) => handler.Native?.SetNightMode(view.NightMode);

	/// <summary>
	/// Closes a document that is not shown.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/>.</param>
	private static void ReleaseDocument(WindowsPdfDocument? document) => document?.Dispose();

	/// <summary>
	/// Opens a document.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Stops before opening.</param>
	/// <returns>The document, or why it is not open.</returns>
	private Task<PdfOpenResult<WindowsPdfDocument>> OpenPlatformAsync(string path, string? password, CancellationToken cancellationToken)
		=> WindowsPdfDocument.OpenAsync(path, password, cancellationToken);

	/// <summary>
	/// Shows a document.
	/// </summary>
	/// <param name="document">The document (closed with the next one).</param>
	/// <returns>Its pages.</returns>
	private int ShowDocument(WindowsPdfDocument document)
	{
		this.shown = document;
		this.thumbnails = new(AdvancedPdfOptions.Current.ThumbnailCacheSize, bitmap => (long)bitmap.PixelWidth * bitmap.PixelHeight * 4);
		this.thumbnailGate ??= new SemaphoreSlim(1, 1);
		long size = new FileInfo(document.Path).Length;
		this.text = size <= AdvancedPdfOptions.Current.MaxTextFileSize ? new PdfTextIndex(document.Path, document.Password) : null;
		Native?.SetDocument(document);
		return document.PageCount;
	}

	/// <summary>
	/// Closes the document shown, off the main thread (the reading in progress of PdfPig is waited for).
	/// </summary>
	private void CloseDocument()
	{
		Native?.SetDocument(null);
		PdfTextIndex? closingText = this.text;
		WindowsPdfDocument? closing = this.shown;
		WindowsPdfDocument? closingPlain = this.plain;
		this.text = null;
		this.shown = null;
		this.plain = null;
		if (closingText != null || closing != null)
		{
			_ = Task.Run(() =>
			{
				closingText?.Dispose();
				closing?.Dispose();
				closingPlain?.Dispose();
			});
		}

		this.thumbnails?.Clear();
		this.thumbnails = null;
	}

	/// <summary>
	/// Searches a text with the text read by PdfPig.
	/// </summary>
	/// <param name="query">The text.</param>
	/// <param name="cancellationToken">Stops the search.</param>
	/// <returns>How many times the text was found.</returns>
	private async Task<int> SearchPlatformAsync(string query, CancellationToken cancellationToken)
	{
		if (this.text == null || this.shown == null)
		{
			return 0;
		}

		List<PdfTextMatch> matches = await this.text.SearchAsync(query, this.shown.PageCount, cancellationToken);
		cancellationToken.ThrowIfCancellationRequested();
		Native?.SetSearchResults(matches);
		return matches.Count;
	}

	/// <summary>
	/// Reads the outline with PdfPig, off the main thread.
	/// </summary>
	/// <returns>The entries; none without the text of the document.</returns>
	private Task<IReadOnlyList<PdfOutlineItem>> GetOutlinePlatformAsync()
	{
		PdfTextIndex? index = this.text;
		return index == null ? Task.FromResult<IReadOnlyList<PdfOutlineItem>>([]) : Task.Run(index.GetOutline);
	}

	/// <summary>
	/// A tap on a page: a link there opens its page or its address, otherwise the app is told.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="x">The point, in points from the left side of the page.</param>
	/// <param name="y">The point, in points from the top side of the page.</param>
	private async void OnPageTapped(int page, double x, double y)
	{
		// An annotation is over the page, and over its links
		if (VirtualView is { } view && Native is { } native && view.Editor.Tap(page + 1, new(x, y), native.ReachOn(page)))
		{
			return;
		}

		PdfTextIndex? index = this.text;
		WindowsPdfDocument? document = this.shown;
		if (index == null)
		{
			VirtualView?.OnPageTapped(page + 1, new Microsoft.Maui.Graphics.Point(x, y));
			return;
		}

		IReadOnlyList<PdfLink> links = await Task.Run(() => index.GetLinks(page));
		if (!ReferenceEquals(index, this.text) || !ReferenceEquals(document, this.shown))
		{
			return;
		}

		const double margin = 4;
		PdfLink? link = links.LastOrDefault(candidate =>
			x >= candidate.Bounds.X - margin && x <= candidate.Bounds.Right + margin && y >= candidate.Bounds.Y - margin && y <= candidate.Bounds.Bottom + margin);
		if (link?.TargetPage >= 0)
		{
			Native?.GoToPage(link.TargetPage + 1, animated: true);
		}
		else if (link?.Uri != null)
		{
			VirtualView?.OnLinkTapped(link.Uri);
		}
		else
		{
			VirtualView?.OnPageTapped(page + 1, new Microsoft.Maui.Graphics.Point(x, y));
		}
	}

	/// <summary>
	/// Zooms the native view.
	/// </summary>
	/// <param name="zoom">The zoom, 1 for the pages fitted.</param>
	/// <param name="animated">Whether animated.</param>
	private void ZoomToPlatform(double zoom, bool animated) => Native?.ZoomTo(zoom, animated);

	/// <summary>
	/// Shows a position in the native view.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <param name="animated">Whether animated.</param>
	private void GoToPlatform(PdfViewPosition position, bool animated) => Native?.GoTo(position, animated);

	/// <summary>
	/// The selection of the text: none on Windows yet.
	/// </summary>
	private void ClearSelectionPlatform()
	{
	}

	/// <summary>
	/// Shows a text found.
	/// </summary>
	/// <param name="index">The text, from 0; -1 for none.</param>
	private void ShowSearchResult(int index) => Native?.ShowSearchResult(index);

	/// <summary>
	/// Removes the highlights.
	/// </summary>
	private void ClearSearchPlatform() => Native?.SetSearchResults(null);

	/// <summary>
	/// The page in the middle of the native view changed.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	private void OnCurrentPageChanged(int page) => VirtualView?.SetCurrentPage(page);

	/// <summary>
	/// The zoom of the native view changed.
	/// </summary>
	/// <param name="zoom">The zoom.</param>
	private void OnZoomChanged(double zoom) => VirtualView?.SetZoom(zoom);

	/// <summary>
	/// The end of the last page is seen.
	/// </summary>
	private void OnReachedEnd() => VirtualView?.SetReachedEnd();
}
