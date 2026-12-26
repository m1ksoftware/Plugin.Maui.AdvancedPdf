// --------------------------------------------------------------------------------------------------------------------
// File:        PdfViewHandler.cs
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

using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform;
using PdfKit;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Platforms.iOS;
using Plugin.Maui.AdvancedPdf.Security;
using Plugin.Maui.AdvancedPdf.Text;
using UIKit;
using Annotation = Plugin.Maui.AdvancedPdf.Annotations.PdfAnnotation;

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// iOS part of <see cref="PdfViewHandler"/>: <see cref="PdfDocumentView"/> with a PDFKit document, unlocked with the
/// password on every version.
/// </summary>
public partial class PdfViewHandler
{
	/// <summary>
	/// The document shown, or <see langword="null"/>.
	/// </summary>
	private PdfDocument? shown;

	/// <summary>
	/// The document shown for the work on background threads: disposed after the last one, not under it.
	/// </summary>
	private PdfDocumentLease<PdfDocument>? lease;

	/// <summary>
	/// The thumbnails of the document shown, by page and size in pixels.
	/// </summary>
	private PdfLruCache<(int Page, int Width, int Height), UIImage>? thumbnails;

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
	/// <param name="point">The point, in points of the view.</param>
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
	/// Gives the size of a page of the document shown, as PDFKit shows it (the crop box, turned by the rotation).
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The size, in points; empty without document or for a page not in it.</returns>
	internal PdfSize GetPageSize(int page)
	{
		PdfDocument? document = this.shown;
		PdfPage? pdfPage = document != null && page >= 1 && page <= (int)document.PageCount ? document.GetPage(page - 1) : null;
		if (pdfPage == null)
		{
			return default;
		}

		CGRect bounds = pdfPage.GetBoundsForBox(PdfDisplayBox.Crop);
		return pdfPage.Rotation % 180 != 0 ? new(bounds.Height, bounds.Width) : new(bounds.Width, bounds.Height);
	}

	/// <summary>
	/// Gives a thumbnail already drawn.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="width">The width, in pixels.</param>
	/// <param name="height">The height, in pixels.</param>
	/// <returns>The image, or <see langword="null"/> when not in the cache.</returns>
	internal UIImage? GetCachedThumbnail(int page, int width, int height)
		=> this.thumbnails != null && this.thumbnails.TryGet((page, width, height), out UIImage image) ? image : null;

	/// <summary>
	/// Draws a thumbnail of a page with PDFKit on a background thread (one at a time) and keeps it in the cache.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="width">The width, in pixels, with the shape of the page.</param>
	/// <param name="height">The height, in pixels.</param>
	/// <param name="scale">The pixels for one point of the screen.</param>
	/// <param name="cancellationToken">Stops before drawing (the thumbnail is no longer shown).</param>
	/// <returns>The image, or <see langword="null"/> without document.</returns>
	internal async Task<UIImage?> RenderThumbnailAsync(int page, int width, int height, double scale, CancellationToken cancellationToken)
	{
		PdfDocument? document = this.shown;
		PdfLruCache<(int Page, int Width, int Height), UIImage>? cache = this.thumbnails;
		SemaphoreSlim? gate = this.thumbnailGate;
		if (document == null || cache == null || gate == null || page < 1 || page > (int)document.PageCount || width < 1 || height < 1)
		{
			return null;
		}

		if (cache.TryGet((page, width, height), out UIImage cached))
		{
			return cached;
		}

		await gate.WaitAsync(cancellationToken);
		try
		{
			// Drawn while this one waited (the same page in two thumbnails)
			if (cache.TryGet((page, width, height), out cached))
			{
				return cached;
			}

			int version = this.annotationsVersion;
			Native?.PrepareAnnotations(page);
			IReadOnlyList<Annotation> over = Native?.DrawnOver(page) ?? [];
			UIImage? image = await this.UseDocumentAsync(shownDocument => DrawThumbnail(shownDocument, page, width, height, scale, over), cancellationToken);
			if (image != null && ReferenceEquals(document, this.shown) && version == this.annotationsVersion)
			{
				cache.Add((page, width, height), image);
			}

			return image;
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
	/// Follows the page of the native view.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	protected override void ConnectHandler(PdfDocumentView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.CurrentPageChanged += this.OnCurrentPageChanged;
		platformView.UriTapped += this.OnUriTapped;
		platformView.SelectionChanged += this.OnSelectionChanged;
		platformView.ZoomChanged += this.OnZoomChanged;
		platformView.ReachedEnd += this.OnReachedEnd;
		platformView.PageTapped += this.OnPageTapped;
	}

	/// <summary>
	/// Stops following the native view; the document is closed by the shared part.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	partial void OnDisconnecting(PdfDocumentView platformView)
	{
		platformView.CurrentPageChanged -= this.OnCurrentPageChanged;
		platformView.UriTapped -= this.OnUriTapped;
		platformView.SelectionChanged -= this.OnSelectionChanged;
		platformView.ZoomChanged -= this.OnZoomChanged;
		platformView.ReachedEnd -= this.OnReachedEnd;
		platformView.PageTapped -= this.OnPageTapped;
		platformView.SetEditor(null, null, closing: true);
		if (VirtualView is { } view)
		{
			view.Editor.TextReader = null;
		}
	}

	/// <summary>
	/// Gives the areas of the text selected with PDFKit.
	/// </summary>
	/// <returns>Its pages, from 1, with one area for each line; none without selection.</returns>
	internal IReadOnlyList<(int Page, IReadOnlyList<Microsoft.Maui.Graphics.Rect> Areas)> GetSelectionAreas() => Native?.GetSelectionAreas() ?? [];

	/// <summary>
	/// Shows the annotations in the native view, with the tool of the view.
	/// </summary>
	/// <param name="view">The view.</param>
	partial void ApplyAnnotations(PdfView view)
	{
		// PDFKit gives the text at once: nothing to read before
		view.Editor.TextReader = page => Task.FromResult<Func<Microsoft.Maui.Graphics.Point, Microsoft.Maui.Graphics.Point, IReadOnlyList<Microsoft.Maui.Graphics.Rect>>?>(Native?.ReadTextAreas(page));
		bool shows = view.AnnotationMode != PdfAnnotationMode.None;
		Native?.SetEditor(shows ? view.Editor : null, shows ? view.Annotations : null);
	}

	/// <summary>
	/// Draws again the annotations of a page, also in its thumbnails.
	/// </summary>
	/// <param name="page">The page, from 1; 0 for every page.</param>
	partial void InvalidateAnnotations(int page)
	{
		this.annotationsVersion++;
		this.thumbnails?.RemoveWhere(key => page == 0 || key.Page == page);
		Native?.RefreshAnnotations(page);
	}

	/// <summary>
	/// Tells the end already seen by the native view, when the document was laid out before its state.
	/// </summary>
	partial void OnDocumentShown()
	{
		if (Native is not { } view)
		{
			return;
		}

		view.RefreshReachedEnd();
		if (view.HasReachedEnd)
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
	/// Zooms the native view (PDFKit has no animation).
	/// </summary>
	/// <param name="zoom">The zoom, 1 for the pages fitted.</param>
	/// <param name="animated">Not used.</param>
	private void ZoomToPlatform(double zoom, bool animated) => Native?.ZoomTo(zoom);

	/// <summary>
	/// Shows a position in the native view (PDFKit has no animation).
	/// </summary>
	/// <param name="position">The position.</param>
	/// <param name="animated">Not used.</param>
	private void GoToPlatform(PdfViewPosition position, bool animated) => Native?.GoTo(position);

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
	/// A page was touched outside its links.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="x">The point, in points from the left side of the page as seen.</param>
	/// <param name="y">The point, in points from the top side of the page as seen.</param>
	private void OnPageTapped(int page, double x, double y) => VirtualView?.OnPageTapped(page, new Microsoft.Maui.Graphics.Point(x, y));

	/// <summary>
	/// Draws a page with PDFKit, off the main thread: PDFKit makes an image of as many pixels as the size it gets (at
	/// scale 1), so it gets the pixels and the image takes the scale of the screen (with the points it was a third of
	/// the pixels on a 3x screen, and blurred).
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="page">The page, from 1.</param>
	/// <param name="width">The width, in pixels.</param>
	/// <param name="height">The height, in pixels.</param>
	/// <param name="scale">The pixels for one point of the screen.</param>
	/// <param name="over">The annotations PDFKit does not draw.</param>
	/// <returns>The image, or <see langword="null"/> for a page not in the document.</returns>
	private static UIImage? DrawThumbnail(PdfDocument document, int page, int width, int height, double scale, IReadOnlyList<Annotation> over)
	{
		PdfPage? pdfPage = document.GetPage(page - 1);
		UIImage? image = pdfPage?.GetThumbnail(new CGSize(width, height), PdfDisplayBox.Crop);
		CGImage? pixels = image?.CGImage;
		if (image == null || pixels == null)
		{
			return image;
		}

		using CGImage? annotated = over.Count > 0 ? DrawOver(pixels, pdfPage!, over) : null;
		pixels = annotated ?? pixels;
		UIImage scaled = UIImage.FromImage(pixels, (nfloat)scale, UIImageOrientation.Up);
		image.Dispose();
		return scaled;
	}

	/// <summary>
	/// Draws annotations over the image of a page, with Core Graphics: UIKit wants the main thread.
	/// </summary>
	/// <param name="image">The image.</param>
	/// <param name="page">The page.</param>
	/// <param name="annotations">The annotations.</param>
	/// <returns>The image with the annotations, or <see langword="null"/> when it cannot be made.</returns>
	private static CGImage? DrawOver(CGImage image, PdfPage page, IReadOnlyList<Annotation> annotations)
	{
		CGRect crop = page.GetBoundsForBox(PdfDisplayBox.Crop);
		nfloat scale = image.Width / (page.Rotation % 180 != 0 ? crop.Height : crop.Width);
		using CGColorSpace colors = CGColorSpace.CreateDeviceRGB();
		using var context = new CGBitmapContext(null, image.Width, image.Height, 8, 0, colors, CGImageAlphaInfo.PremultipliedLast);
		context.DrawImage(new CGRect(0, 0, image.Width, image.Height), image);

		// The page as seen goes down, the image up
		context.TranslateCTM(0, image.Height);
		context.ScaleCTM(scale, -scale);
		foreach (Annotation annotation in annotations)
		{
			PdfArtAnnotation.Draw(context, annotation, true);
		}

		return context.ToImage();
	}

	/// <summary>
	/// Applies the options of the view (the color of the pages is PDFKit's).
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapOptions(PdfViewHandler handler, PdfView view)
		=> handler.Native?.SetOptions(view.PagePadding, view.PageSpacing, view.MaxPageWidth, view.MaxZoom, view.ZoomMode, PdfPageArrangement.Of(view));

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
			handler.Native?.GoToPage(request.Page);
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
	/// The color of the selection: of the frame of the annotation selected (PDFKit draws the selection of the text with its
	/// own).
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapSelectionColor(PdfViewHandler handler, PdfView view)
		=> handler.Native?.SetSelectionColor((view.SelectionColor ?? Colors.CornflowerBlue).ToPlatform());

	/// <summary>
	/// Releases a document that is not shown.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/>.</param>
	private static void ReleaseDocument(PdfDocument? document) => document?.Dispose();

	/// <summary>
	/// Opens a document, off the main thread: PDFKit opens the documents protected only by an owner password, and the
	/// others with their password.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Stops before opening.</param>
	/// <returns>The document, or why it is not open.</returns>
	private Task<PdfOpenResult<PdfDocument>> OpenPlatformAsync(string path, string? password, CancellationToken cancellationToken)
		=> Task.Run(
			() =>
			{
				if (!File.Exists(path))
				{
					return new PdfOpenResult<PdfDocument>(PdfOpenStatus.FileNotFound);
				}

				PdfDocument document;
				try
				{
					// Not a PDF, or damaged: the native initializer returns nil and the binding throws
					document = new PdfDocument(NSUrl.FromFilename(path));
				}
				catch (Exception exception)
				{
					return new PdfOpenResult<PdfDocument>(PdfOpenStatus.Unreadable, null, exception);
				}

				if (!document.IsLocked)
				{
					return new PdfOpenResult<PdfDocument>(PdfOpenStatus.Opened, document);
				}

				if (password != null && document.Unlock(password))
				{
					return new PdfOpenResult<PdfDocument>(PdfOpenStatus.Opened, document);
				}

				document.Dispose();
				return new PdfOpenResult<PdfDocument>(password == null ? PdfOpenStatus.NeedsPassword : PdfOpenStatus.WrongPassword);
			},
			cancellationToken);

	/// <summary>
	/// Shows a document.
	/// </summary>
	/// <param name="document">The document (closed with the next one).</param>
	/// <returns>Its pages.</returns>
	private int ShowDocument(PdfDocument document)
	{
		this.shown = document;
		this.lease = new(document);
		this.thumbnails = new(AdvancedPdfOptions.Current.ThumbnailCacheSize, image => (long)(image.Size.Width * image.CurrentScale * image.Size.Height * image.CurrentScale * 4));
		this.thumbnailGate ??= new SemaphoreSlim(1, 1);
		Native?.SetDocument(document);
		return (int)document.PageCount;
	}

	/// <summary>
	/// Closes the document shown.
	/// </summary>
	private void CloseDocument()
	{
		Native?.SetDocument(null);

		// Disposed now, or by the search, the outline or the thumbnail still running on it
		this.lease?.Close();
		this.lease = null;
		this.shown = null;
		this.thumbnails?.Clear();
		this.thumbnails = null;
	}

	/// <summary>
	/// Searches a text with PDFKit (without regard to case and accents, as on Android), off the main thread.
	/// </summary>
	/// <param name="query">The text.</param>
	/// <param name="cancellationToken">Stops the search before it starts.</param>
	/// <returns>How many times the text was found.</returns>
	private async Task<int> SearchPlatformAsync(string query, CancellationToken cancellationToken)
	{
		string prepared = PdfTextSearch.PrepareQuery(query);
		if (prepared.Length == 0)
		{
			return 0;
		}

		PdfSelection[] found = await this.UseDocumentAsync(
			document => document.Find(prepared, NSStringCompareOptions.CaseInsensitiveSearch | NSStringCompareOptions.DiacriticInsensitiveSearch),
			cancellationToken) ?? [];
		cancellationToken.ThrowIfCancellationRequested();
		Native?.SetSearchResults(found);
		return found.Length;
	}

	/// <summary>
	/// Reads the outline with PDFKit, off the main thread.
	/// </summary>
	/// <returns>The entries; none without document.</returns>
	private async Task<IReadOnlyList<PdfOutlineItem>> GetOutlinePlatformAsync()
		=> await this.UseDocumentAsync(PdfDocumentView.ReadOutline, CancellationToken.None) ?? [];

	/// <summary>
	/// Runs a work on the document shown on a background thread, holding it open until the work ends.
	/// </summary>
	/// <typeparam name="T">The result.</typeparam>
	/// <param name="work">The work.</param>
	/// <param name="cancellationToken">Stops the work before it starts.</param>
	/// <returns>The result, or the default without document.</returns>
	private async Task<T?> UseDocumentAsync<T>(Func<PdfDocument, T> work, CancellationToken cancellationToken)
	{
		PdfDocumentLease<PdfDocument>? used = this.lease;
		if (used == null || !used.TryAcquire())
		{
			return default;
		}

		try
		{
			return await Task.Run(() => work(used.Document), cancellationToken);
		}
		finally
		{
			used.Release();
		}
	}

	/// <summary>
	/// A link to a web address was touched: the view tells the app, and opens it unless the app handled it.
	/// </summary>
	/// <param name="uri">The address.</param>
	private void OnUriTapped(Uri uri) => VirtualView?.OnLinkTapped(uri);

	/// <summary>
	/// The text selected with PDFKit changed.
	/// </summary>
	/// <param name="selected">The text, or empty.</param>
	private void OnSelectionChanged(string selected) => VirtualView?.SetSelectedText(selected);

	/// <summary>
	/// Removes the selection of PDFKit.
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
	/// The page shown by the native view changed.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	private void OnCurrentPageChanged(int page) => VirtualView?.SetCurrentPage(page);
}
