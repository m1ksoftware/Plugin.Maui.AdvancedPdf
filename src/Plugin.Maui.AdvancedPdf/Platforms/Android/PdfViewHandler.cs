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

using Android.Graphics;
using Microsoft.Maui.Platform;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Platforms.Android;
using Plugin.Maui.AdvancedPdf.Security;
using Plugin.Maui.AdvancedPdf.Text;

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// Android part of <see cref="PdfViewHandler"/>: <see cref="PdfDocumentView"/> with an <see cref="AndroidPdfDocument"/>.
/// </summary>
public partial class PdfViewHandler
{
	/// <summary>
	/// The document shown, or <see langword="null"/>.
	/// </summary>
	private AndroidPdfDocument? shown;

	/// <summary>
	/// The text of the document shown, for the search; <see langword="null"/> when too large or without document.
	/// </summary>
	private AndroidPdfText? text;

	/// <summary>
	/// The thumbnails of the document shown, by page and size in pixels.
	/// </summary>
	private PdfLruCache<(int Page, int Width, int Height), Bitmap>? thumbnails;

	/// <summary>
	/// Draws one thumbnail at a time: the others wait without holding a thread.
	/// </summary>
	private SemaphoreSlim? thumbnailGate;

	/// <summary>
	/// Counts the changes of the annotations: a thumbnail drawn before the last one is not kept.
	/// </summary>
	private int annotationsVersion;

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
	/// <returns>The bitmap, or <see langword="null"/> when not in the cache.</returns>
	internal Bitmap? GetCachedThumbnail(int page, int width, int height)
		=> this.thumbnails != null && this.thumbnails.TryGet((page, width, height), out Bitmap bitmap) ? bitmap : null;

	/// <summary>
	/// Draws a thumbnail of a page on a background thread (one at a time, through the lock of the engine shared with the
	/// pages) and keeps it in the cache.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="width">The width, in pixels, with the shape of the page.</param>
	/// <param name="height">The height, in pixels.</param>
	/// <param name="cancellationToken">Stops before drawing (the thumbnail is no longer shown).</param>
	/// <returns>The bitmap, or <see langword="null"/> without document or when the engine cannot draw it.</returns>
	internal async Task<Bitmap?> RenderThumbnailAsync(int page, int width, int height, CancellationToken cancellationToken)
	{
		AndroidPdfDocument? document = this.shown;
		PdfLruCache<(int Page, int Width, int Height), Bitmap>? cache = this.thumbnails;
		SemaphoreSlim? gate = this.thumbnailGate;
		if (document == null || cache == null || gate == null || page < 1 || page > document.PageCount || width < 1 || height < 1)
		{
			return null;
		}

		if (cache.TryGet((page, width, height), out Bitmap cached))
		{
			return cached;
		}

		global::Android.Graphics.Color pageColor = (VirtualView?.PageBackgroundColor ?? Colors.White).ToPlatform();
		await gate.WaitAsync(cancellationToken);
		try
		{
			// Drawn while this one waited (the same page in two thumbnails)
			if (cache.TryGet((page, width, height), out cached))
			{
				return cached;
			}

			int version = this.annotationsVersion;
			IReadOnlyList<PdfAnnotation> annotations = VirtualView is { AnnotationMode: not PdfAnnotationMode.None } view ? view.Annotations.OnPage(page) : [];
			Bitmap? bitmap = await Task.Run(() => DrawThumbnail(document, page, width, height, pageColor, annotations), cancellationToken);
			if (bitmap != null && !ReferenceEquals(document, this.shown))
			{
				// The document was closed meanwhile: the thumbnail is of no use
				bitmap.Recycle();
				bitmap.Dispose();
				return null;
			}

			if (bitmap != null && version == this.annotationsVersion)
			{
				cache.Add((page, width, height), bitmap);
			}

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
	protected override PdfDocumentView CreatePlatformView() => new(Context);

	/// <summary>
	/// Follows the page of the native view.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	protected override void ConnectHandler(PdfDocumentView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.CurrentPageChanged += this.OnCurrentPageChanged;
		platformView.PageTapped += this.OnPageTapped;
		platformView.PageLongPressed += this.OnPageLongPressed;
		platformView.SelectionChanged += this.OnSelectionChanged;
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
		platformView.PageLongPressed -= this.OnPageLongPressed;
		platformView.SelectionChanged -= this.OnSelectionChanged;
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
	/// Gives the areas of the text selected.
	/// </summary>
	/// <returns>The page, from 1, with one area for each line; none without selection.</returns>
	internal IReadOnlyList<(int Page, IReadOnlyList<Microsoft.Maui.Graphics.Rect> Areas)> GetSelectionAreas()
		=> Native?.GetSelection() is { } selected ? [(selected.Page + 1, [.. selected.Lines.Select(line => new Microsoft.Maui.Graphics.Rect(line.X, line.Y, line.Width, line.Height))])] : [];

	/// <summary>
	/// Shows the annotations in the native view, with the tool of the view.
	/// </summary>
	/// <param name="view">The view.</param>
	partial void ApplyAnnotations(PdfView view)
	{
		view.Editor.TextReader = this.ReadTextAreasAsync;
		Native?.SetEditor(view.AnnotationMode == PdfAnnotationMode.None ? null : view.Editor);
		if (view.Editor.HasTool)
		{
			Native?.ClearSelection();
		}
	}

	/// <summary>
	/// Draws again the annotations of a page, also in its thumbnails.
	/// </summary>
	/// <param name="page">The page, from 1; 0 for every page.</param>
	partial void InvalidateAnnotations(int page)
	{
		this.annotationsVersion++;
		this.thumbnails?.RemoveWhere(key => page == 0 || key.Page == page);
		Native?.Invalidate();
	}

	/// <summary>
	/// Reads the text of a page for the tools that mark it.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>Gives the areas of the words between two points; <see langword="null"/> without text.</returns>
	private async Task<Func<Microsoft.Maui.Graphics.Point, Microsoft.Maui.Graphics.Point, IReadOnlyList<Microsoft.Maui.Graphics.Rect>>?> ReadTextAreasAsync(int page)
	{
		AndroidPdfText? index = this.text;
		PdfPageText? pageText = index == null ? null : await Task.Run(() => index.GetPage(page - 1));
		return pageText == null || !ReferenceEquals(index, this.text) ? null : (from, to) => PdfTextSelection.AreasBetween(pageText, from, to);
	}

	/// <summary>
	/// Tells the zoom and the end already seen by the native view, when the document was laid out before its state.
	/// </summary>
	partial void OnDocumentShown()
	{
		if (Native is { } view && view.HasReachedEnd)
		{
			VirtualView?.SetReachedEnd();
		}
	}

	/// <summary>
	/// Applies the night mode.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapNightMode(PdfViewHandler handler, PdfView view) => handler.Native?.SetNightMode(view.NightMode);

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
	/// The zoom of the native view changed.
	/// </summary>
	/// <param name="zoom">The zoom.</param>
	private void OnZoomChanged(double zoom) => VirtualView?.SetZoom(zoom);

	/// <summary>
	/// The end of the last page is seen.
	/// </summary>
	private void OnReachedEnd() => VirtualView?.SetReachedEnd();

	/// <summary>
	/// Applies the options of the view.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapOptions(PdfViewHandler handler, PdfView view)
		=> handler.Native?.SetOptions(view.PagePadding, view.PageSpacing, view.MaxPageWidth, view.MaxZoom, view.DoubleTapZoom, (view.PageBackgroundColor ?? Colors.White).ToPlatform(), view.ZoomMode, PdfPageArrangement.Of(view));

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
			(view.SearchHighlightColor ?? Colors.Yellow).ToPlatform(),
			(view.CurrentSearchHighlightColor ?? Colors.Orange).ToPlatform());

	/// <summary>
	/// Applies the color of the selection.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapSelectionColor(PdfViewHandler handler, PdfView view)
		=> handler.Native?.SetSelectionColor((view.SelectionColor ?? Colors.CornflowerBlue).ToPlatform());

	/// <summary>
	/// Closes a document that is not shown.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/>.</param>
	private static void ReleaseDocument(AndroidPdfDocument? document) => document?.Dispose();

	/// <summary>
	/// Draws a whole page in a new bitmap, off the main thread.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="page">The page, from 1.</param>
	/// <param name="width">The width, in pixels.</param>
	/// <param name="height">The height, in pixels.</param>
	/// <param name="pageColor">The color under the page.</param>
	/// <param name="annotations">The annotations of the page.</param>
	/// <returns>The bitmap, or <see langword="null"/> when the document is closed or the engine cannot draw it.</returns>
	private static Bitmap? DrawThumbnail(AndroidPdfDocument document, int page, int width, int height, global::Android.Graphics.Color pageColor, IReadOnlyList<PdfAnnotation> annotations)
	{
		Bitmap? bitmap = null;
		try
		{
			bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
			bitmap.EraseColor(pageColor);
			double scale = width / document.PageSizes[page - 1].Width;
			if (document.Render(page - 1, bitmap, scale, 0, 0))
			{
				if (annotations.Count > 0)
				{
					using var canvas = new Canvas(bitmap);
					using var painter = new PdfAnnotationPainter();
					painter.Draw(canvas, annotations, 0, 0, (float)scale, width, height, false);
				}

				return bitmap;
			}
		}
		catch (Exception exception) when (exception is Java.Lang.OutOfMemoryError or Java.Lang.IllegalStateException or Java.Lang.IllegalArgumentException)
		{
			// No memory left, or a page the engine cannot draw: no thumbnail
		}

		bitmap?.Recycle();
		bitmap?.Dispose();
		return null;
	}

	/// <summary>
	/// Opens a document, off the main thread.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Stops before opening.</param>
	/// <returns>The document, or why it is not open.</returns>
	private Task<PdfOpenResult<AndroidPdfDocument>> OpenPlatformAsync(string path, string? password, CancellationToken cancellationToken)
		=> AndroidPdfDocument.OpenAsync(Context, path, password, cancellationToken);

	/// <summary>
	/// Shows a document.
	/// </summary>
	/// <param name="document">The document (closed with the next one).</param>
	/// <returns>Its pages.</returns>
	private int ShowDocument(AndroidPdfDocument document)
	{
		this.shown = document;
		this.thumbnails = new(AdvancedPdfOptions.Current.ThumbnailCacheSize, bitmap => bitmap.ByteCount);
		this.thumbnailGate ??= new SemaphoreSlim(1, 1);
		this.text = new AndroidPdfText(document, AdvancedPdfOptions.Current.MaxTextFileSize);
		Native?.SetDocument(document);
		return document.PageCount;
	}

	/// <summary>
	/// Closes the document shown.
	/// </summary>
	private void CloseDocument()
	{
		Native?.ClearSelection();
		Native?.SetDocument(null);

		// Closed off the main thread: both wait for the reading or the drawing in progress (a large file read the first
		// time by PdfPig, a tile), which must not stop the interface
		AndroidPdfText? closingText = this.text;
		AndroidPdfDocument? closing = this.shown;
		this.text = null;
		this.shown = null;
		if (closingText != null || closing != null)
		{
			_ = Task.Run(() =>
			{
				closingText?.Dispose();
				closing?.Dispose();
			});
		}

		// The bitmaps are not recycled: a thumbnail may still show one, and the collector frees them
		this.thumbnails?.Clear();
		this.thumbnails = null;
	}

	/// <summary>
	/// Searches a text (PdfPig, or the engine of the system for the documents PdfPig does not read), and gives the results
	/// to the native view.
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

		List<PdfTextMatch> matches = await this.text.SearchAsync(query, cancellationToken);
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
		AndroidPdfText? index = this.text;
		return index == null ? Task.FromResult<IReadOnlyList<PdfOutlineItem>>([]) : Task.Run(index.GetOutline);
	}

	/// <summary>
	/// A touch on a page: a link there opens its page, or its address (through the view, which tells the app).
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

		AndroidPdfText? index = this.text;
		AndroidPdfDocument? document = this.shown;
		if (index == null || !index.HasLinks)
		{
			// No text (a file too large before Android 15): no links, the touch goes to the app
			VirtualView?.OnPageTapped(page + 1, new Microsoft.Maui.Graphics.Point(x, y));
			return;
		}

		IReadOnlyList<PdfLink> links = await Task.Run(() => index.GetLinks(page));
		if (!ReferenceEquals(index, this.text) || !ReferenceEquals(document, this.shown))
		{
			return;
		}

		// A small margin around the areas: the fingers are less precise than a pointer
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
	/// A long press on a page: the word there is selected, with the menu of the system.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="x">The point, in points from the left side of the page.</param>
	/// <param name="y">The point, in points from the top side of the page.</param>
	private async void OnPageLongPressed(int page, double x, double y)
	{
		AndroidPdfText? index = this.text;
		if (index == null)
		{
			return;
		}

		PdfPageText? pageText = await Task.Run(() => index.GetPage(page));
		if (pageText == null || !ReferenceEquals(index, this.text))
		{
			return;
		}

		int character = PdfTextSelection.HitTest(pageText, x, y, nearest: false);
		PdfSelectionRange word = PdfTextSelection.WordAt(pageText, character);
		if (character >= 0 && word.Length > 0)
		{
			Native?.PerformHapticFeedback(global::Android.Views.FeedbackConstants.LongPress);
			Native?.SetSelection(pageText, word);
		}
	}

	/// <summary>
	/// The text selected changed.
	/// </summary>
	/// <param name="selected">The text, or empty.</param>
	private void OnSelectionChanged(string selected) => VirtualView?.SetSelectedText(selected);

	/// <summary>
	/// Removes the selection.
	/// </summary>
	private void ClearSelectionPlatform() => Native?.ClearSelection();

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
}
