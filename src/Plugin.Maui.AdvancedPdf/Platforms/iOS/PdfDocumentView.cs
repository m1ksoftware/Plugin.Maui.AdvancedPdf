// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentView.cs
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

using CoreGraphics;
using Foundation;
using PdfKit;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Text;
using UIKit;
using NativePdfView = PdfKit.PdfView;

namespace Plugin.Maui.AdvancedPdf.Platforms.iOS;

/// <summary>
/// iOS: the native view of <see cref="Plugin.Maui.AdvancedPdf.PdfView"/>, a PDFKit view: pages one under the other,
/// zoom with the pinch and the double tap, scrolling, VoiceOver of PDFKit (which also reads the text of the pages).
/// </summary>
/// <remarks>
/// The pages fit the width (at most <c>MaxPageWidth</c>) and zoom up to <c>MaxZoom</c> times; a new width (rotation,
/// split view) fits them again. PDFKit draws the pages on white: <c>PageBackgroundColor</c> is not used on iOS.
/// </remarks>
public sealed partial class PdfDocumentView : UIView
{
	/// <summary>
	/// The recognizers that turn the page shown alone.
	/// </summary>
	private readonly List<UISwipeGestureRecognizer> pageSwipes = [];

	/// <summary>
	/// The PDFKit view.
	/// </summary>
	private readonly NativePdfView pdfView;

	/// <summary>
	/// Tells the links to web addresses.
	/// </summary>
	private readonly LinkDelegate links;

	/// <summary>
	/// The observer of the page changes.
	/// </summary>
	private NSObject? pageObserver;

	/// <summary>
	/// The observer of the selection changes.
	/// </summary>
	private NSObject? selectionObserver;

	/// <summary>
	/// The width the pages were fitted to.
	/// </summary>
	private nfloat fittedWidth;

	/// <summary>
	/// The width of the widest page of the document as shown (its rotation applied), in points; 0 without document.
	/// </summary>
	private double widestPage;

	/// <summary>
	/// The space around the pages.
	/// </summary>
	private double padding = 12;

	/// <summary>
	/// The space between two pages.
	/// </summary>
	private double spacing = 12;

	/// <summary>
	/// The widest a page is shown when fitted.
	/// </summary>
	private double maxPageWidth = double.PositiveInfinity;

	/// <summary>
	/// The largest zoom.
	/// </summary>
	private double maxZoom = 5;

	/// <summary>
	/// The page shown, from 1; 0 without document.
	/// </summary>
	private int currentPage;

	/// <summary>
	/// The height of the tallest page as shown, for <see cref="PdfZoomMode.FitPage"/>.
	/// </summary>
	private double tallestPage;

	/// <summary>
	/// The height the pages were fitted to (with <see cref="PdfZoomMode.FitPage"/>).
	/// </summary>
	private nfloat fittedHeight;

	/// <summary>
	/// The scale of the pages fitted, zoom 1; 0 before the first fit.
	/// </summary>
	private nfloat fit;

	/// <summary>
	/// What the pages fit at zoom 1.
	/// </summary>
	private PdfZoomMode zoomMode = PdfZoomMode.FitWidth;

	/// <summary>
	/// The direction of the pages, how many side by side, and whether they are turned one by one.
	/// </summary>
	private PdfPageArrangement arrangement = new(PdfPageLayout.Vertical, PdfPageSpread.Single, PdfPageMode.Continuous);

	/// <summary>
	/// The width of each page as shown, in points, for fitting the spreads.
	/// </summary>
	private double[] pageWidths = [];

	/// <summary>
	/// The height of each page as shown, in points, for the margins of the pages turned one by one.
	/// </summary>
	private double[] pageHeights = [];

	/// <summary>
	/// The scroll view whose dragging is followed (the pages turned one by one), or <see langword="null"/>.
	/// </summary>
	private UIScrollView? pannedScroll;

	/// <summary>
	/// The target added to the dragging of <see cref="pannedScroll"/>, or <see langword="null"/>.
	/// </summary>
	private UIGestureRecognizer.Token? panToken;

	/// <summary>
	/// Whether the drag in progress is made by fingers on the screen (not a wheel or a trackpad of a Mac).
	/// </summary>
	private bool panByTouch;

	/// <summary>
	/// The spread the view settled on last (the pages turned one by one), or -1.
	/// </summary>
	private int settledSpread = -1;

	/// <summary>
	/// Settles the view on a spread once its scrolling stops (the pages turned one by one), or <see langword="null"/>.
	/// </summary>
	private NSTimer? settleTimer;

	/// <summary>
	/// The spread the pages were fitted to, when each one is fitted to the width on its own; -1 otherwise.
	/// </summary>
	private int fittedSpread = -1;

	/// <summary>
	/// Whether the scale is being measured (<see cref="FitTwoUp"/>): the changes of PDFKit meanwhile are not told.
	/// </summary>
	private bool measuring;

	/// <summary>
	/// The zoom told last.
	/// </summary>
	private double toldZoom = 1;

	/// <summary>
	/// Whether the end of the last page was seen since the document was shown.
	/// </summary>
	private bool reachedEnd;

	/// <summary>
	/// The position to show once the pages are fitted, or <see langword="null"/>.
	/// </summary>
	private PdfViewPosition? pendingPosition;

	/// <summary>
	/// The scroll view inside the PDFKit view, found after its layout.
	/// </summary>
	private UIScrollView? scrollView;

	/// <summary>
	/// The observer of the scrolling, or <see langword="null"/>.
	/// </summary>
	private IDisposable? offsetObserver;

	/// <summary>
	/// The observer of the zoom of PDFKit, or <see langword="null"/>.
	/// </summary>
	private NSObject? scaleObserver;

	/// <summary>
	/// Inverts the colors under it (night mode): white, blended by difference.
	/// </summary>
	private readonly UIView nightOverlay;

	/// <summary>
	/// The texts found, in order.
	/// </summary>
	private PdfSelection[] searchResults = [];

	/// <summary>
	/// The color of the texts found.
	/// </summary>
	private UIColor searchColor = UIColor.FromRGBA(255, 213, 79, 110);

	/// <summary>
	/// The color of the text found shown now.
	/// </summary>
	private UIColor currentSearchColor = UIColor.FromRGBA(255, 140, 0, 140);

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfDocumentView"/> class.
	/// </summary>
	public PdfDocumentView()
	{
		this.pdfView = new NativePdfView
		{
			DisplayMode = PdfDisplayMode.SinglePageContinuous,
			DisplayDirection = PdfDisplayDirection.Vertical,
			DisplaysPageBreaks = true,
			AutoScales = false,
			BackgroundColor = UIColor.Clear,
		};
		this.links = new LinkDelegate(this);
		this.pdfView.Delegate = this.links;
		AddSubview(this.pdfView);
		this.nightOverlay = CreateNightOverlay();
		AddSubview(this.nightOverlay);
		this.ApplyMargins();

		// One touch on a page, after the time of a double tap (the zoom of PDFKit): both recognized with those of PDFKit
		var doubleTap = new UITapGestureRecognizer { NumberOfTapsRequired = 2, CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true };
		var singleTap = new UITapGestureRecognizer(this.OnTap)
		{
			NumberOfTapsRequired = 1,
			CancelsTouchesInView = false,
			ShouldRecognizeSimultaneously = (_, _) => true,
			ShouldReceiveTouch = (_, touch) =>
			{
				this.LockField(touch.LocationInView(this.pdfView));
				return true;
			},
		};
		singleTap.RequireGestureRecognizerToFail(doubleTap);
		this.pdfView.AddGestureRecognizer(doubleTap);
		this.pdfView.AddGestureRecognizer(singleTap);

		// Only the current page shown with swipes: a swipe turns it (PDFKit shows one page without swiping)
		foreach (UISwipeGestureRecognizerDirection direction in new[] { UISwipeGestureRecognizerDirection.Left, UISwipeGestureRecognizerDirection.Right, UISwipeGestureRecognizerDirection.Up, UISwipeGestureRecognizerDirection.Down })
		{
			var swipe = new UISwipeGestureRecognizer(recognizer => this.OnSwipe(recognizer.Direction))
			{
				Direction = direction,
				CancelsTouchesInView = false,
				ShouldRecognizeSimultaneously = (_, _) => true,
			};
			this.pdfView.AddGestureRecognizer(swipe);
			this.pageSwipes.Add(swipe);
		}
	}

	/// <summary>
	/// Raised when the page shown changes (from 1).
	/// </summary>
	public event Action<int>? CurrentPageChanged;

	/// <summary>
	/// Raised when a link to a web address is touched (PDFKit opens the links to a page of the document itself).
	/// </summary>
	public event Action<Uri>? UriTapped;

	/// <summary>
	/// Raised when the text selected with PDFKit changes (empty: no selection).
	/// </summary>
	public event Action<string>? SelectionChanged;

	/// <summary>
	/// Raised when the zoom changes (1 for the pages fitted).
	/// </summary>
	public event Action<double>? ZoomChanged;

	/// <summary>
	/// Raised once per document, when the end of the last page is seen.
	/// </summary>
	public event Action? ReachedEnd;

	/// <summary>
	/// Raised by one touch on a page outside its links: the page (from 1) and the point on the page as seen, in points.
	/// </summary>
	public event Action<int, double, double>? PageTapped;

	/// <summary>
	/// Gets a value indicating whether the end of the last page was seen since the document was shown.
	/// </summary>
	public bool HasReachedEnd => this.reachedEnd;

	/// <summary>
	/// Creates a white view that inverts the colors under it by its blending (the filters of the layers of iOS).
	/// </summary>
	/// <returns>The view, hidden and transparent to the touches.</returns>
	internal static UIView CreateNightOverlay()
	{
		var overlay = new UIView { BackgroundColor = UIColor.White, UserInteractionEnabled = false, Hidden = true };
		overlay.Layer.CompositingFilter = new NSString("differenceBlendMode");
		return overlay;
	}

	/// <summary>
	/// Shows a document (the caller keeps it and closes it), or none.
	/// </summary>
	/// <param name="document">The document, or <see langword="null"/>.</param>
	public void SetDocument(PdfDocument? document)
	{
		this.SetSearchResults(null);

		this.editor?.Cancel();
		this.annotatedPages.Clear();

		// Reset before the document is set: PDFKit may scroll (and the observers run) while it is set
		this.fittedWidth = 0;
		this.fittedHeight = 0;
		this.fit = 0;
		this.currentPage = 0;
		this.reachedEnd = false;
		this.toldZoom = 1;
		this.pendingPosition = null;
		this.settledSpread = -1;
		(this.widestPage, this.tallestPage, this.pageWidths, this.pageHeights) = document == null ? (0, 0, [], []) : PageExtent(document);
		this.pdfView.Document = document;
		this.FitPages();
		this.UpdateCurrentPage();
	}

	/// <summary>
	/// Looks again whether the end of the document is in view (after its state was told: a short document cannot scroll).
	/// </summary>
	public void RefreshReachedEnd()
	{
		this.pdfView.LayoutDocumentView();
		this.CheckReachedEnd();
	}

	/// <summary>
	/// Applies the options of the view.
	/// </summary>
	/// <param name="pagePadding">The space around the pages.</param>
	/// <param name="pageSpacing">The space between two pages.</param>
	/// <param name="pageMaxWidth">The widest a page is shown when fitted.</param>
	/// <param name="zoomMax">The largest zoom.</param>
	/// <param name="mode">What the pages fit at zoom 1.</param>
	public void SetOptions(double pagePadding, double pageSpacing, double pageMaxWidth, double zoomMax, PdfZoomMode mode)
		=> this.SetOptions(pagePadding, pageSpacing, pageMaxWidth, zoomMax, mode, this.arrangement);

	/// <summary>
	/// Applies the options of the view and the arrangement of the pages.
	/// </summary>
	/// <param name="pagePadding">The space around the pages.</param>
	/// <param name="pageSpacing">The space between two pages.</param>
	/// <param name="pageMaxWidth">The widest a page is shown when fitted.</param>
	/// <param name="zoomMax">The largest zoom.</param>
	/// <param name="mode">What the pages fit at zoom 1.</param>
	/// <param name="pages">The direction of the pages, how many side by side, and whether they are turned one by one.</param>
	internal void SetOptions(double pagePadding, double pageSpacing, double pageMaxWidth, double zoomMax, PdfZoomMode mode, PdfPageArrangement pages)
	{
		double newPadding = Math.Max(0, pagePadding);
		double newSpacing = Math.Max(0, pageSpacing);
		double newMaxWidth = pageMaxWidth > 0 ? pageMaxWidth : double.PositiveInfinity;
		double newMaxZoom = Math.Max(1, zoomMax);
		bool arranged = pages != this.arrangement;
		bool modeChanged = mode != this.zoomMode || arranged;
		if (!modeChanged && newPadding == this.padding && newSpacing == this.spacing && newMaxWidth == this.maxPageWidth && newMaxZoom == this.maxZoom)
		{
			// Options of the other platform (the color of the pages, the zoom of the double tap): nothing to fit again
			return;
		}

		this.zoomMode = mode;
		this.padding = newPadding;
		this.spacing = newSpacing;
		this.maxPageWidth = newMaxWidth;
		this.maxZoom = newMaxZoom;
		PdfPage? shown = this.pdfView.CurrentPage;
		if (arranged)
		{
			this.arrangement = pages;
			this.ApplyArrangement();
		}

		this.ApplyMargins();
		this.fittedWidth = 0;
		this.FitPages(keepZoom: !modeChanged);
		if (arranged && shown != null)
		{
			// The same page in view after the new arrangement (its spread centred, turned one by one)
			this.pdfView.LayoutDocumentView();
			this.GoToPage((int)this.pdfView.Document!.GetPageIndex(shown) + 1);
		}
	}

	/// <summary>
	/// Sets the arrangement of the pages on the PDFKit view: direction, one or two pages (as a book), continuous or
	/// turned one by one (a page view controller).
	/// </summary>
	private void ApplyArrangement()
	{
		// Always continuous: the pages turned one by one settle at the end of a drag (OnPan), in the direction of the pages,
		// also two by two (the page view controller of PDFKit shows one page only, and always sideways). PDFKit lays out
		// the pages two by two only one under the other, whatever the direction
		bool two = this.arrangement.Spread != PdfPageSpread.Single;
		this.pdfView.DisplayDirection = this.arrangement.Layout == PdfPageLayout.Horizontal ? PdfDisplayDirection.Horizontal : PdfDisplayDirection.Vertical;
		this.pdfView.DisplayMode = (two, this.arrangement.IsSingle) switch
		{
			// Only the current page: the modes of PDFKit that are not continuous, zoomed within the page
			(false, true) => PdfDisplayMode.SinglePage,
			(true, true) => PdfDisplayMode.TwoUp,
			(true, false) => PdfDisplayMode.TwoUpContinuous,
			_ => PdfDisplayMode.SinglePageContinuous,
		};
		this.pdfView.DisplaysAsBook = this.arrangement.Spread == PdfPageSpread.Book;
		this.settledSpread = -1;

		// The scroll view of PDFKit may be another one now: looked up again, and observed
		this.DetachScroll();
		this.scrollView = null;
		this.ObserveScrolling();
	}

	/// <summary>
	/// Inverts the colors of the pages (night mode), or shows them as they are.
	/// </summary>
	/// <param name="inverted">Whether the colors are inverted.</param>
	public void SetNightMode(bool inverted) => this.nightOverlay.Hidden = !inverted;

	/// <summary>
	/// Zooms the pages.
	/// </summary>
	/// <param name="zoom">The zoom, 1 for the pages fitted.</param>
	public void ZoomTo(double zoom)
	{
		if (this.fit > 0)
		{
			this.pdfView.ScaleFactor = (nfloat)(this.fit * Math.Clamp(zoom, 1, this.maxZoom));
		}
	}

	/// <summary>
	/// Gives where the view is: the page at the top, its point at the top left corner of the view, the zoom.
	/// </summary>
	/// <returns>The position, or <see langword="null"/> without document or before the pages are fitted.</returns>
	public PdfViewPosition? GetPosition()
	{
		PdfDocument? document = this.pdfView.Document;
		if (document == null || this.fit <= 0)
		{
			return this.pendingPosition;
		}

		PdfPage? page = this.pdfView.GetPage(CGPoint.Empty, true);
		if (page == null)
		{
			return null;
		}

		CGPoint point = this.pdfView.ConvertPointToPage(CGPoint.Empty, page);
		(double x, double y) = SpaceOf(page).ToDisplay(point.X, point.Y);
		return new PdfViewPosition((int)document.GetPageIndex(page) + 1, x, y, this.pdfView.ScaleFactor / this.fit);
	}

	/// <summary>
	/// Converts a point of the view to the page under it (the nearest one in the space between pages) and the point on it.
	/// </summary>
	/// <param name="x">The horizontal coordinate in the view, in points.</param>
	/// <param name="y">The vertical coordinate in the view, in points.</param>
	/// <returns>The page (from 1) and the point on the page as seen; <see langword="null"/> without document.</returns>
	public (int Page, double X, double Y)? ViewToPage(double x, double y)
	{
		PdfDocument? document = this.pdfView.Document;
		var location = new CGPoint(x, y);
		PdfPage? page = document == null ? null : this.pdfView.GetPage(location, true);
		if (document == null || page == null)
		{
			return null;
		}

		CGPoint point = this.pdfView.ConvertPointToPage(location, page);
		(double pageX, double pageY) = SpaceOf(page).ToDisplay(point.X, point.Y);
		return ((int)document.GetPageIndex(page) + 1, pageX, pageY);
	}

	/// <summary>
	/// Converts a point of a page to the view, the inverse of <see cref="ViewToPage"/>.
	/// </summary>
	/// <param name="pageNumber">The page, from 1.</param>
	/// <param name="x">The horizontal coordinate on the page as seen, in points.</param>
	/// <param name="y">The vertical coordinate on the page as seen, in points.</param>
	/// <returns>The point of the view, in points; <see langword="null"/> without document.</returns>
	public (double X, double Y)? PageToView(int pageNumber, double x, double y)
	{
		PdfDocument? document = this.pdfView.Document;
		PdfPage? page = document == null || document.PageCount == 0 ? null : document.GetPage((nint)Math.Clamp(pageNumber - 1, 0, (int)document.PageCount - 1));
		if (page == null)
		{
			return null;
		}

		(double userX, double userY) = SpaceOf(page).ToUser(x, y);
		CGPoint inView = this.pdfView.ConvertPointFromPage(new CGPoint(userX, userY), page);
		return (inView.X, inView.Y);
	}

	/// <summary>
	/// Shows a position: its point at the top left corner of the view (as far as the content allows), at its zoom.
	/// </summary>
	/// <param name="position">The position.</param>
	public void GoTo(PdfViewPosition position)
	{
		PdfDocument? document = this.pdfView.Document;
		if (document == null || document.PageCount == 0)
		{
			return;
		}

		if (this.fit <= 0)
		{
			this.pendingPosition = position;
			return;
		}

		PdfPage? page = document.GetPage((nint)Math.Clamp(position.Page - 1, 0, (int)document.PageCount - 1));
		if (page == null)
		{
			return;
		}

		this.pdfView.ScaleFactor = (nfloat)(this.fit * Math.Clamp(position.Zoom, 1, this.maxZoom));
		this.pdfView.LayoutDocumentView();
		this.settledSpread = -1;
		(double userX, double userY) = SpaceOf(page).ToUser(position.X, position.Y);
		var target = new CGPoint(userX, userY);
		UIScrollView? scroll = this.FindScrollView();
		if (scroll == null)
		{
			this.pdfView.GoToDestination(new PdfDestination(page, target));
			return;
		}

		// The point of the page moved to the top left corner: the scrolling moves the view by the same distance
		CGPoint inView = this.pdfView.ConvertPointFromPage(target, page);
		UIEdgeInsets inset = scroll.AdjustedContentInset;
		nfloat maxX = nfloat.Max(-inset.Left, scroll.ContentSize.Width + inset.Right - scroll.Bounds.Width);
		nfloat maxY = nfloat.Max(-inset.Top, scroll.ContentSize.Height + inset.Bottom - scroll.Bounds.Height);
		scroll.ContentOffset = new CGPoint(
			nfloat.Min(maxX, nfloat.Max(-inset.Left, scroll.ContentOffset.X + inView.X)),
			nfloat.Min(maxY, nfloat.Max(-inset.Top, scroll.ContentOffset.Y + inView.Y)));
	}

	/// <summary>
	/// Removes the selection of PDFKit.
	/// </summary>
	public void ClearSelection() => this.pdfView.ClearSelection();

	/// <summary>
	/// Sets the colors of the texts found.
	/// </summary>
	/// <param name="highlight">The color of every text found.</param>
	/// <param name="current">The color of the text found shown now.</param>
	public void SetSearchColors(UIColor highlight, UIColor current)
	{
		this.searchColor = highlight;
		this.currentSearchColor = current;
	}

	/// <summary>
	/// Shows the texts found by a search (highlighted), or none.
	/// </summary>
	/// <param name="results">The texts found, in order, or <see langword="null"/>.</param>
	public void SetSearchResults(PdfSelection[]? results)
	{
		this.searchResults = results ?? [];
		foreach (PdfSelection selection in this.searchResults)
		{
			selection.Color = this.searchColor;
		}

		this.pdfView.HighlightedSelections = this.searchResults.Length > 0 ? this.searchResults : null;
	}

	/// <summary>
	/// Shows a text found, with the color of the current one.
	/// </summary>
	/// <param name="index">The text, from 0; -1 for none.</param>
	public void ShowSearchResult(int index)
	{
		for (int i = 0; i < this.searchResults.Length; i++)
		{
			this.searchResults[i].Color = i == index ? this.currentSearchColor : this.searchColor;
		}

		// Assigned again: PDFKit draws the colors when the highlights change
		this.pdfView.HighlightedSelections = this.searchResults.Length > 0 ? this.searchResults : null;
		if (index >= 0 && index < this.searchResults.Length)
		{
			this.pdfView.GoToSelection(this.searchResults[index]);
		}
	}

	/// <summary>
	/// Shows a page at the top of the view.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	public void GoToPage(int page)
	{
		PdfDocument? document = this.pdfView.Document;
		if (document == null || document.PageCount == 0)
		{
			return;
		}

		int index = Math.Clamp(page - 1, 0, (int)document.PageCount - 1);
		PdfPage? target = document.GetPage((nint)index);
		if (target != null)
		{
			this.pdfView.GoToPage(target);
			if (this.Snapping)
			{
				// Turned one by one: the spread of the page, centred
				this.pdfView.LayoutDocumentView();
				int spread = Array.FindIndex(PdfDocumentLayout.Group((int)document.PageCount, this.arrangement.Spread), s => index >= s.First && index <= s.Last);
				this.SettleOn(spread);
			}
		}
	}

	/// <summary>
	/// Reads the outline of a document of PDFKit.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The entries of the first level, each one with the ones under it.</returns>
	public static IReadOnlyList<PdfOutlineItem> ReadOutline(PdfDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);
		PdfOutline? root = document.OutlineRoot;
		return root == null ? [] : Children(document, root);

		static IReadOnlyList<PdfOutlineItem> Children(PdfDocument document, PdfOutline parent)
		{
			var items = new List<PdfOutlineItem>();
			for (nint i = 0; i < parent.ChildrenCount; i++)
			{
				PdfOutline? child = parent.Child(i);
				if (child == null)
				{
					continue;
				}

				PdfPage? target = child.Destination?.Page ?? (child.Action as PdfActionGoTo)?.Destination?.Page;
				int page = target != null ? (int)document.GetPageIndex(target) + 1 : 0;
				Uri? uri = (child.Action as PdfActionUrl)?.Url is { } url && Uri.TryCreate(url.AbsoluteString, UriKind.Absolute, out Uri? address) ? address : null;
				items.Add(new PdfOutlineItem(child.Label ?? string.Empty, page, uri, Children(document, child)));
			}

			return items;
		}
	}

	/// <summary>
	/// Sizes the PDFKit view; a new width fits the pages again.
	/// </summary>
	public override void LayoutSubviews()
	{
		base.LayoutSubviews();
		this.pdfView.Frame = Bounds;
		this.nightOverlay.Frame = Bounds;
		if (this.overlay != null)
		{
			this.overlay.Frame = Bounds;
		}

		this.FitPages();
		this.ObserveScrolling();
		this.CheckReachedEnd();
	}

	/// <summary>
	/// Observes the pages and the selection while the view is in a window: the observers of the notification center hold
	/// the view, and MAUI does not dispose the native views, so a view out of the windows (its page closed) is freed.
	/// </summary>
	public override void MovedToWindow()
	{
		base.MovedToWindow();
		if (Window != null)
		{
			this.StartObserving();
			this.UpdateCurrentPage();
		}
		else
		{
			this.StopObserving();
		}
	}

	/// <summary>
	/// Stops observing the pages.
	/// </summary>
	/// <param name="disposing">Whether called by <see cref="IDisposable.Dispose"/>.</param>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			this.StopObserving();
			this.DetachScroll();
		}

		base.Dispose(disposing);
	}

	/// <summary>
	/// Gives the width of the widest page and the height of the tallest one of a document as shown: the crop box, its
	/// sides swapped by a rotation of 90 or 270 degrees.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The width and the height, in points, and the width and the height of each page.</returns>
	private static (double Widest, double Tallest, double[] Widths, double[] Heights) PageExtent(PdfDocument document)
	{
		double widest = 0;
		double tallest = 0;
		double[] widths = new double[document.PageCount];
		double[] heights = new double[document.PageCount];
		for (nint i = 0; i < document.PageCount; i++)
		{
			PdfPage? page = document.GetPage(i);
			if (page == null)
			{
				continue;
			}

			CGRect box = page.GetBoundsForBox(PdfDisplayBox.Crop);
			bool turned = page.Rotation % 180 != 0;
			widths[i] = turned ? box.Height : box.Width;
			heights[i] = turned ? box.Width : box.Height;
			widest = Math.Max(widest, widths[i]);
			tallest = Math.Max(tallest, heights[i]);
		}

		return (widest, tallest, widths, heights);
	}

	/// <summary>
	/// Starts observing the page shown and the selection of PDFKit.
	/// </summary>
	private void StartObserving()
	{
		this.pageObserver ??= NSNotificationCenter.DefaultCenter.AddObserver(NativePdfView.PageChangedNotification, _ => this.UpdateCurrentPage(), this.pdfView);
		this.selectionObserver ??= NSNotificationCenter.DefaultCenter.AddObserver(
			NativePdfView.SelectionChangedNotification,
			_ => this.SelectionChanged?.Invoke(this.pdfView.CurrentSelection?.Text?.Trim() ?? string.Empty),
			this.pdfView);
		this.scaleObserver ??= NSNotificationCenter.DefaultCenter.AddObserver(NativePdfView.ScaleChangedNotification, _ => this.UpdateZoom(), this.pdfView);
		this.ObserveScrolling();
	}

	/// <summary>
	/// Stops observing the page shown and the selection.
	/// </summary>
	private void StopObserving()
	{
		if (this.pageObserver != null)
		{
			NSNotificationCenter.DefaultCenter.RemoveObserver(this.pageObserver);
			this.pageObserver = null;
		}

		if (this.selectionObserver != null)
		{
			NSNotificationCenter.DefaultCenter.RemoveObserver(this.selectionObserver);
			this.selectionObserver = null;
		}

		if (this.scaleObserver != null)
		{
			NSNotificationCenter.DefaultCenter.RemoveObserver(this.scaleObserver);
			this.scaleObserver = null;
		}

		// The observer of the scrolling holds the view too
		this.DetachScroll();
	}

	/// <summary>
	/// Observes the scrolling of the scroll view of PDFKit, for the end of the document.
	/// </summary>
	private void ObserveScrolling()
	{
		// The scroll view looked up first: a new one drops the observers of the old one and is observed
		if (Window != null && this.FindScrollView() is { } scroll && this.offsetObserver == null)
		{
			this.AttachScroll(scroll);
		}
	}

	/// <summary>
	/// Follows the scroll view of PDFKit: its scrolling (the end of the document, the settling of the pages) and its
	/// dragging.
	/// </summary>
	/// <param name="scroll">The scroll view.</param>
	private void AttachScroll(UIScrollView scroll)
	{
		this.offsetObserver = scroll.AddObserver("contentOffset", NSKeyValueObservingOptions.New, _ =>
		{
			this.CheckReachedEnd();
			this.ScheduleSettle();
			this.OnAnnotationsScrolled();
		});
		UIPanGestureRecognizer pan = scroll.PanGestureRecognizer;
		this.panToken = pan.AddTarget(() => this.OnPan(pan));
		this.pannedScroll = scroll;
		if (this.editor != null)
		{
			this.ApplyAnnotationTool();
		}
	}

	/// <summary>
	/// Stops following the scroll view of PDFKit: its scrolling and its dragging.
	/// </summary>
	private void DetachScroll()
	{
		this.offsetObserver?.Dispose();
		this.offsetObserver = null;
		if (this.pannedScroll != null && this.panToken != null)
		{
			this.pannedScroll.PanGestureRecognizer.RemoveTarget(this.panToken);
		}

		this.pannedScroll = null;
		this.panToken = null;
		this.settleTimer?.Invalidate();
		this.settleTimer = null;
	}

	/// <summary>
	/// Gets a value indicating whether the view settles on a spread: the pages turned one by one, at zoom 1.
	/// </summary>
	private bool Snapping => this.arrangement.Mode == PdfPageMode.Snap && this.fit > 0 && this.pdfView.Document is { PageCount: > 0 } && this.pdfView.ScaleFactor / this.fit <= 1.001;

	/// <summary>
	/// Gets a value indicating whether PDFKit lays out the spreads one under the other: the vertical pages, and the pages
	/// two by two in any direction.
	/// </summary>
	private bool SpreadsVertical => this.arrangement.Layout == PdfPageLayout.Vertical || this.arrangement.Spread != PdfPageSpread.Single;

	/// <summary>
	/// The finger drags the pages turned one by one: a fast drag turns to the next or the previous spread from the one it
	/// started on, a slow one settles on the spread nearest the middle.
	/// </summary>
	/// <param name="pan">The dragging of the scroll view.</param>
	private void OnPan(UIPanGestureRecognizer pan)
	{
		if (this.arrangement.Mode == PdfPageMode.SinglePage)
		{
			this.TurnByWheel(pan);
			return;
		}

		if (!this.Snapping)
		{
			return;
		}

		switch (pan.State)
		{
			case UIGestureRecognizerState.Began:
				// A wheel or a trackpad of a Mac drags with no finger on the screen
				this.panByTouch = pan.NumberOfTouches > 0;
				if (this.settledSpread < 0)
				{
					this.settledSpread = this.CurrentSpread();
				}

				break;
			case UIGestureRecognizerState.Ended:
			case UIGestureRecognizerState.Cancelled:
				CGPoint velocity = pan.VelocityInView(this.pdfView);
				double speed = this.SpreadsVertical ? velocity.Y : velocity.X;
				bool byTouch = this.panByTouch;

				// After the scroll view has started its own deceleration, which the animation stops
				BeginInvokeOnMainThread(() =>
				{
					if (byTouch && Math.Abs(speed) >= 400)
					{
						this.SettleOn(this.TurnTarget(forward: speed < 0));
					}
					else
					{
						// A slow drag turns the page past a tenth of the view; a wheel or a trackpad at any move
						this.SettleAfterMove(byTouch ? 0.1 : 0);
					}
				});
				break;
		}
	}

	/// <summary>
	/// A swipe with only the current page shown (<see cref="PdfPageMode.SinglePage"/>), at zoom 1: the next page going
	/// forward (left, or up for the vertical pages), the previous one going back.
	/// </summary>
	/// <param name="direction">The direction of the swipe.</param>
	private void OnSwipe(UISwipeGestureRecognizerDirection direction)
	{
		if (this.arrangement.Mode != PdfPageMode.SinglePage || this.fit <= 0 || (this.editor != null && this.annotationRecognizer?.TookLastTouch == true && !this.editor.HasTool))
		{
			return;
		}

		bool horizontal = this.arrangement.Layout == PdfPageLayout.Horizontal;
		if (direction == (horizontal ? UISwipeGestureRecognizerDirection.Left : UISwipeGestureRecognizerDirection.Up))
		{
			this.TurnAtEdge(forward: true);
		}
		else if (direction == (horizontal ? UISwipeGestureRecognizerDirection.Right : UISwipeGestureRecognizerDirection.Down))
		{
			this.TurnAtEdge(forward: false);
		}
	}

	/// <summary>
	/// Turns the page shown alone when the view is at its end (going forward) or at its start (going back): a page
	/// longer than the view, or zoomed in, is scrolled first. The previous page shows from its end.
	/// </summary>
	/// <param name="forward">Whether to the next page.</param>
	private void TurnAtEdge(bool forward)
	{
		if (!this.AtEdge(forward))
		{
			return;
		}

		if (forward)
		{
			this.pdfView.GoToNextPage(null);
			return;
		}

		PdfPage? before = this.pdfView.CurrentPage;
		this.pdfView.GoToPreviousPage(null);
		if (!ReferenceEquals(before, this.pdfView.CurrentPage))
		{
			// After PDFKit has laid out the page: at its end, where the reading goes back from
			BeginInvokeOnMainThread(this.ShowEndOfPage);
		}
	}

	/// <summary>
	/// Tells whether the view is at the end (or the start) of the page shown alone, along the direction of the pages.
	/// </summary>
	/// <param name="forward">Whether the end is asked; otherwise the start.</param>
	/// <returns><see langword="true"/> at that edge, or when the page is not longer than the view.</returns>
	private bool AtEdge(bool forward)
	{
		if (this.FindScrollView() is not { } scroll)
		{
			return true;
		}

		UIEdgeInsets inset = scroll.AdjustedContentInset;
		bool vertical = this.arrangement.Layout == PdfPageLayout.Vertical;
		double offset = vertical ? scroll.ContentOffset.Y : scroll.ContentOffset.X;
		double min = vertical ? -inset.Top : -inset.Left;
		double max = vertical
			? scroll.ContentSize.Height - scroll.Bounds.Height + inset.Bottom
			: scroll.ContentSize.Width - scroll.Bounds.Width + inset.Right;
		if (max <= min + 1)
		{
			return true;
		}

		return forward ? offset >= max - 1 : offset <= min + 1;
	}

	/// <summary>
	/// Scrolls the page shown alone to its end, along the direction of the pages.
	/// </summary>
	private void ShowEndOfPage()
	{
		this.pdfView.LayoutDocumentView();
		if (this.FindScrollView() is not { } scroll)
		{
			return;
		}

		UIEdgeInsets inset = scroll.AdjustedContentInset;
		CGPoint offset = scroll.ContentOffset;
		if (this.arrangement.Layout == PdfPageLayout.Vertical)
		{
			offset.Y = (nfloat)Math.Max(-inset.Top, scroll.ContentSize.Height - scroll.Bounds.Height + inset.Bottom);
		}
		else
		{
			offset.X = (nfloat)Math.Max(-inset.Left, scroll.ContentSize.Width - scroll.Bounds.Width + inset.Right);
		}

		scroll.SetContentOffset(offset, false);
	}

	/// <summary>
	/// A turn of the wheel or a trackpad swipe of a Mac with only the current page shown, at zoom 1: the next or the
	/// previous page, in the direction of the pages.
	/// </summary>
	/// <param name="pan">The dragging of the scroll view.</param>
	private void TurnByWheel(UIPanGestureRecognizer pan)
	{
		if (pan.State == UIGestureRecognizerState.Began)
		{
			this.panByTouch = pan.NumberOfTouches > 0;
			return;
		}

		if (pan.State != UIGestureRecognizerState.Ended || this.panByTouch || this.fit <= 0)
		{
			return;
		}

		CGPoint moved = pan.TranslationInView(this.pdfView);
		double along = this.arrangement.Layout == PdfPageLayout.Horizontal ? moved.X : moved.Y;
		if (Math.Abs(along) >= 1)
		{
			this.TurnAtEdge(forward: along < 0);
		}
	}

	/// <summary>
	/// Settles the view on a spread a moment after its scrolling stops, when it was moved by something else than a drag
	/// (a link, the search, the keyboard, the zoom back to 1); zoomed in, the spread settled on is forgotten.
	/// </summary>
	private void ScheduleSettle()
	{
		if (this.measuring)
		{
			return;
		}

		if (!this.Snapping)
		{
			if (this.fit > 0 && this.pdfView.ScaleFactor / this.fit > 1.001)
			{
				this.settledSpread = -1;
			}

			return;
		}

		this.settleTimer?.Invalidate();
		this.settleTimer = NSTimer.CreateScheduledTimer(0.2, _ =>
		{
			this.settleTimer = null;
			if (this.pannedScroll is { } scroll && (scroll.Tracking || scroll.Dragging || scroll.Decelerating))
			{
				// Still moving: looked at again when it stops
				this.ScheduleSettle();
				return;
			}

			if (this.Snapping)
			{
				this.SettleAfterMove(0.1);
			}
		});
	}

	/// <summary>
	/// The view stopped with the pages turned one by one: a move from the spread it was on longer than a part of the view
	/// turns to the next or the previous one, a longer one to the nearest; a shorter one goes back.
	/// </summary>
	/// <param name="part">The part of the view that turns the page: 0.1 for a slow drag, 0 for a wheel.</param>
	private void SettleAfterMove(double part)
	{
		int nearest = this.CurrentSpread();
		if (nearest < 0 || this.pdfView.Document is not { } document)
		{
			return;
		}

		if (this.settledSpread < 0)
		{
			this.SettleOn(nearest);
			return;
		}

		(int First, int Last)[] spreads = PdfDocumentLayout.Group((int)document.PageCount, this.arrangement.Spread);
		CGRect settled = this.SpreadRect(document, spreads[Math.Clamp(this.settledSpread, 0, spreads.Length - 1)]);
		if (settled.IsNull())
		{
			this.SettleOn(nearest);
			return;
		}

		// How far the view went forward from the settled spread
		double moved = this.SpreadsVertical
			? this.pdfView.Bounds.GetMidY() - settled.GetMidY()
			: this.pdfView.Bounds.GetMidX() - settled.GetMidX();
		double length = this.SpreadsVertical ? this.pdfView.Bounds.Height : this.pdfView.Bounds.Width;
		if (Math.Abs(moved) < 1)
		{
			return;
		}

		bool turns = nearest == this.settledSpread && Math.Abs(moved) > Math.Max(1, length * part);
		this.SettleOn(turns ? this.settledSpread + Math.Sign(moved) : nearest);
	}

	/// <summary>
	/// Gives the spread a fast swipe turns to: the one after the view going forward, the one before it going back.
	/// </summary>
	/// <param name="forward">Whether the swipe goes to the next pages.</param>
	/// <returns>The spread, from 0 (kept within the spreads by <see cref="SettleOn"/>).</returns>
	private int TurnTarget(bool forward)
	{
		int nearest = this.CurrentSpread();
		if (nearest < 0 || this.pdfView.Document is not { } document)
		{
			return nearest;
		}

		(int First, int Last)[] spreads = PdfDocumentLayout.Group((int)document.PageCount, this.arrangement.Spread);
		CGRect area = this.SpreadRect(document, spreads[nearest]);
		double middle = this.SpreadsVertical ? this.pdfView.Bounds.GetMidY() : this.pdfView.Bounds.GetMidX();
		double centre = this.SpreadsVertical ? area.GetMidY() : area.GetMidX();
		int before = !area.IsNull() && middle < centre ? nearest - 1 : nearest;
		return forward ? before + 1 : before;
	}

	/// <summary>
	/// Gives the area of a spread in the PDFKit view.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="spread">The pages of the spread.</param>
	/// <returns>The area, in points of the view.</returns>
	private CGRect SpreadRect(PdfDocument document, (int First, int Last) spread)
	{
		CGRect area = CGRect.Null;
		for (int index = spread.First; index <= spread.Last; index++)
		{
			if (document.GetPage(index) is { } page)
			{
				area = area.UnionWith(this.pdfView.ConvertRectangleFromPage(page.GetBoundsForBox(PdfDisplayBox.Crop), page));
			}
		}

		return area;
	}

	/// <summary>
	/// Gives the spread whose middle is nearest the middle of the view, along the direction of the spreads.
	/// </summary>
	/// <returns>The spread, from 0; -1 without document.</returns>
	private int CurrentSpread()
	{
		if (this.pdfView.Document is not { PageCount: > 0 } document)
		{
			return -1;
		}

		(int First, int Last)[] spreads = PdfDocumentLayout.Group((int)document.PageCount, this.arrangement.Spread);
		PdfPage? shown = this.pdfView.GetPage(new CGPoint(this.pdfView.Bounds.GetMidX(), this.pdfView.Bounds.GetMidY()), true);
		int page = shown == null ? 0 : (int)document.GetPageIndex(shown);
		int near = Array.FindIndex(spreads, spread => page >= spread.First && page <= spread.Last);
		int best = Math.Max(0, near);
		double distance = double.PositiveInfinity;
		for (int candidate = Math.Max(0, near - 1); candidate <= Math.Min(spreads.Length - 1, near + 1); candidate++)
		{
			CGRect area = this.SpreadRect(document, spreads[candidate]);
			double gap = this.SpreadsVertical ? Math.Abs(area.GetMidY() - this.pdfView.Bounds.GetMidY()) : Math.Abs(area.GetMidX() - this.pdfView.Bounds.GetMidX());
			if (!area.IsNull() && gap < distance)
			{
				(best, distance) = (candidate, gap);
			}
		}

		return best;
	}

	/// <summary>
	/// Moves the view to a spread, centred in it (the pages turned one by one), with an animation.
	/// </summary>
	/// <param name="spread">The spread, from 0 (kept within the spreads).</param>
	private void SettleOn(int spread)
	{
		if (this.pdfView.Document is not { PageCount: > 0 } document || this.FindScrollView() is not { } scroll)
		{
			return;
		}

		(int First, int Last)[] spreads = PdfDocumentLayout.Group((int)document.PageCount, this.arrangement.Spread);
		this.settledSpread = Math.Clamp(spread, 0, spreads.Length - 1);
		CGRect area = this.SpreadRect(document, spreads[this.settledSpread]);
		if (area.IsNull())
		{
			return;
		}

		UIEdgeInsets inset = scroll.AdjustedContentInset;
		CGPoint offset = scroll.ContentOffset;
		if (this.SpreadsVertical)
		{
			nfloat y = offset.Y + area.GetMidY() - this.pdfView.Bounds.GetMidY();
			offset.Y = (nfloat)Math.Clamp(y, -inset.Top, Math.Max(-inset.Top, scroll.ContentSize.Height - scroll.Bounds.Height + inset.Bottom));
		}
		else
		{
			nfloat x = offset.X + area.GetMidX() - this.pdfView.Bounds.GetMidX();
			offset.X = (nfloat)Math.Clamp(x, -inset.Left, Math.Max(-inset.Left, scroll.ContentSize.Width - scroll.Bounds.Width + inset.Right));
		}

		scroll.SetContentOffset(offset, true);
	}

	/// <summary>
	/// Finds the scroll view inside the PDFKit view (created by PDFKit with its layout).
	/// </summary>
	/// <returns>The scroll view, or <see langword="null"/> before the layout.</returns>
	private UIScrollView? FindScrollView()
	{
		// Found again if PDFKit replaced it
		if (this.scrollView != null && this.scrollView.Superview != null)
		{
			return this.scrollView;
		}

		this.DetachScroll();

		this.scrollView = Find(this.pdfView);
		if (this.scrollView != null && Window != null)
		{
			this.AttachScroll(this.scrollView);
		}

		return this.scrollView;

		static UIScrollView? Find(UIView view)
		{
			foreach (UIView child in view.Subviews)
			{
				if (child is UIScrollView scroll)
				{
					return scroll;
				}

				if (Find(child) is { } found)
				{
					return found;
				}
			}

			return null;
		}
	}

	/// <summary>
	/// Tells the end of the document the first time the bottom of the last page is in view.
	/// </summary>
	private void CheckReachedEnd()
	{
		PdfDocument? document = this.pdfView.Document;
		if (this.measuring || this.reachedEnd || document == null || document.PageCount == 0 || this.fit <= 0 || this.pdfView.Bounds.Height <= 0)
		{
			return;
		}

		PdfPage? last = document.GetPage(document.PageCount - 1);
		if (last == null)
		{
			return;
		}

		CGRect inView = this.pdfView.ConvertRectangleFromPage(last.GetBoundsForBox(PdfDisplayBox.Crop), last);
		bool horizontal = !this.SpreadsVertical;
		if (inView.Height > 0 && inView.Bottom <= this.pdfView.Bounds.Height + 0.5 && (!horizontal || inView.Right <= this.pdfView.Bounds.Width + 0.5))
		{
			this.reachedEnd = true;
			this.ReachedEnd?.Invoke();
		}
	}

	/// <summary>
	/// Tells the zoom when PDFKit changes it.
	/// </summary>
	private void UpdateZoom()
	{
		if (this.fit <= 0 || this.measuring)
		{
			return;
		}

		double zoom = this.pdfView.ScaleFactor / this.fit;
		if (Math.Abs(zoom - this.toldZoom) > 0.0005)
		{
			this.toldZoom = zoom;
			this.ZoomChanged?.Invoke(zoom);
		}
	}

	/// <summary>
	/// Keeps PDFKit from filling the field of a form that is touched, before it gets the touch: what is written there would
	/// be only on the screen, and lost with the view. The app gets the touch and fills the field in the file. The buttons
	/// keep their actions.
	/// </summary>
	/// <param name="location">The point touched, on the view.</param>
	private void LockField(CGPoint location)
	{
		if (this.pdfView.Document != null && this.pdfView.GetPage(location, false) is { } page
			&& page.GetAnnotation(this.pdfView.ConvertPointToPage(location, page)) is { ReadOnly: false } field
			&& field.GetValue<NSString>(PdfAnnotationKey.Subtype)?.ToString().TrimStart('/') == "Widget" && field.WidgetControlType != PdfWidgetControlType.PushButton)
		{
			field.ReadOnly = true;
		}
	}

	/// <summary>
	/// One touch: the page and the point as seen go to the app, unless the touch is on a link (PDFKit follows it).
	/// </summary>
	/// <param name="recognizer">The recognizer.</param>
	private void OnTap(UITapGestureRecognizer recognizer)
	{
		if (this.editor != null && (this.editor.HasTool || this.annotationRecognizer?.TookLastTouch == true))
		{
			return;
		}

		PdfDocument? document = this.pdfView.Document;
		CGPoint location = recognizer.LocationInView(this.pdfView);
		PdfPage? page = document == null ? null : this.pdfView.GetPage(location, false);
		if (document == null || page == null)
		{
			return;
		}

		CGPoint point = this.pdfView.ConvertPointToPage(location, page);
		(double x, double y) = SpaceOf(page).ToDisplay(point.X, point.Y);
		if (this.editor?.Tap((int)document.GetPageIndex(page) + 1, new(x, y), this.Reach) == true)
		{
			return;
		}

		PdfAnnotation? annotation = page.GetAnnotation(point);
		if (annotation != null && (annotation.Url != null || annotation.Destination != null || annotation.Action != null))
		{
			return;
		}

		Layout.PdfSize size = SpaceOf(page).DisplaySize;
		if (x >= 0 && y >= 0 && x <= size.Width && y <= size.Height)
		{
			this.PageTapped?.Invoke((int)document.GetPageIndex(page) + 1, x, y);
		}
	}

	/// <summary>
	/// Gives the space of a page: from the coordinates of PDFKit (the user space of the PDF) to the page as seen.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <returns>The space.</returns>
	private static PdfPageSpace SpaceOf(PdfPage page)
	{
		CGRect crop = page.GetBoundsForBox(PdfDisplayBox.Crop);
		return new PdfPageSpace(crop.Left, crop.Top, crop.Right, crop.Bottom, (int)page.Rotation);
	}

	/// <summary>
	/// The spaces: between the pages and around them.
	/// </summary>
	private void ApplyMargins()
	{
		// PDFKit scales the margins with the pages: given in points of the pages, so that they are as wide on the screen as
		// asked (before the first fit, as given). Showing one page at a time, PDFKit lays them around the document too:
		// half of them
		double toPage = (this.fit > 0 ? 1 / this.fit : 1) * (this.arrangement.IsSingle ? 0.5 : 1);
		var half = (nfloat)(this.spacing / 2 * toPage);
		var side = (nfloat)(this.padding * toPage);
		bool horizontal = !this.SpreadsVertical;
		double[] lengths = horizontal ? this.pageWidths : this.pageHeights;
		if (this.arrangement.Mode == PdfPageMode.Snap && this.fit > 0 && lengths.Length > 0)
		{
			// Turned one by one: a margin that fills the view around the smallest page, so one spread is seen at a time
			double length = (horizontal ? Bounds.Width : Bounds.Height) - (lengths.Where(l => l > 0).DefaultIfEmpty(0).Min() * this.fit);
			half = (nfloat)Math.Max(half, length / 2 * toPage);
		}

		this.pdfView.PageBreakMargins = horizontal
			? new UIEdgeInsets(side, half, side, half)
			: new UIEdgeInsets(half, side, half, side);
	}

	/// <summary>
	/// Fits the pages to the width (at most the widest page allowed) when the width changes, and sets the zoom limits.
	/// </summary>
	/// <param name="keepZoom">Whether the zoom relative to the pages fitted is kept (a new size); otherwise zoom 1.</param>
	private void FitPages(bool keepZoom = true)
	{
		PdfDocument? document = this.pdfView.Document;
		nfloat width = Bounds.Width;
		// Snap shows every page whole; with only the current page shown the zoom mode is kept, each page fitted on its own
		nfloat height = this.zoomMode == PdfZoomMode.FitPage || this.arrangement.Mode == PdfPageMode.Snap ? Bounds.Height : 0;
		int spread = this.FitsEachSpread ? this.ShownSpread() : -1;
		if (document == null || width <= 0 || (width == this.fittedWidth && height == this.fittedHeight && spread == this.fittedSpread))
		{
			return;
		}

		this.fittedWidth = width;
		this.fittedHeight = height;
		this.fittedSpread = spread;
		if (this.widestPage <= 0)
		{
			return;
		}

		double scale = Math.Min(this.SpreadScale(width, spread), this.maxPageWidth / this.widestPage);
		if (height > 0 && this.tallestPage > 0)
		{
			// The margins of PDFKit across the pages: the padding (spreads side by side), or the spacing and the padding
			// (one under the other)
			double across = !this.SpreadsVertical ? 2 * this.padding : this.spacing + (2 * this.padding);
			scale = Math.Min(scale, Math.Max(1, height - across) / this.tallestPage);
		}

		// The zoom of the user kept on a new size (rotation, keyboard), within the new limits
		double zoom = keepZoom && this.fit > 0 ? Math.Clamp(this.pdfView.ScaleFactor / this.fit, 1, this.maxZoom) : 1;
		// The margins for this scale, then the pages two by two measured with them
		this.fit = (nfloat)scale;
		this.ApplyMargins();
		scale = this.FitTwoUp(scale, width);
		this.fit = (nfloat)scale;
		if (this.arrangement.Mode == PdfPageMode.Snap)
		{
			this.ApplyMargins();
		}

		this.pdfView.MinScaleFactor = this.fit;
		this.pdfView.MaxScaleFactor = (nfloat)(this.fit * this.maxZoom);
		this.pdfView.ScaleFactor = (nfloat)(this.fit * zoom);
		if (Math.Abs(zoom - this.toldZoom) > 0.0005)
		{
			this.toldZoom = zoom;
			this.ZoomChanged?.Invoke(zoom);
		}

		if (this.pendingPosition is { } position)
		{
			this.pendingPosition = null;
			this.GoTo(position);
		}

	}

	/// <summary>
	/// Makes the pages two by two fit the width as PDFKit lays them out (in two columns, with margins of its own): the
	/// width of the document is measured at two scales, and the scale where it meets the width of the view is taken.
	/// </summary>
	/// <param name="scale">The scale estimated.</param>
	/// <param name="width">The width of the view.</param>
	/// <returns>The scale; never larger than the one estimated.</returns>
	private double FitTwoUp(double scale, nfloat width)
	{
		if (this.arrangement.Spread == PdfPageSpread.Single || this.pdfView.DocumentView is not { } documentView || scale <= 0)
		{
			return scale;
		}

		// The limits opened to the scales measured; FitPages sets them again after
		this.pdfView.MinScaleFactor = (nfloat)(scale * 0.5);
		this.pdfView.MaxScaleFactor = (nfloat)Math.Max(this.pdfView.MaxScaleFactor, scale);
		double Measure(double at)
		{
			this.pdfView.ScaleFactor = (nfloat)at;
			this.pdfView.LayoutDocumentView();
			return documentView.Frame.Width;
		}

		this.measuring = true;
		try
		{
			double wide = Measure(scale);
			if (wide <= width + 0.5)
			{
				return scale;
			}

			// The width follows the scale in a straight line (pages and margins of PDFKit): two measures give it
			double smaller = scale * 0.97;
			double narrow = Measure(smaller);
			if (narrow >= wide || narrow <= width + 0.5)
			{
				return smaller;
			}

			double perScale = (wide - narrow) / (scale - smaller);
			double margins = wide - (perScale * scale);
			return Math.Clamp((width - margins) / perScale, scale * 0.5, scale);
		}
		finally
		{
			this.measuring = false;
		}
	}

	/// <summary>
	/// Gives the scale at which the widest spread fits a width with the margins of PDFKit around each page: the padding
	/// on both sides (vertical pages) or half the spacing (horizontal ones). A page on its own in a spread of two takes
	/// the place of two, as PDFKit leaves the other one empty.
	/// </summary>
	/// <param name="width">The width of the view.</param>
	/// <param name="only">The spread to fit alone (only the current page shown, fitted to the width), or -1 for all.</param>
	/// <returns>The scale, in units of the view for one point.</returns>
	private double SpreadScale(nfloat width, int only = -1)
	{
		bool two = this.arrangement.Spread != PdfPageSpread.Single;
		double margin = !this.SpreadsVertical ? this.spacing : 2 * this.padding;
		double scale = double.PositiveInfinity;
		(int First, int Last)[] spreads = PdfDocumentLayout.Group(this.pageWidths.Length, this.arrangement.Spread);
		for (int index = 0; index < spreads.Length; index++)
		{
			if (only >= 0 && index != only)
			{
				continue;
			}

			(int first, int last) = spreads[index];
			double sum = 0;
			for (int page = first; page <= last; page++)
			{
				sum += this.pageWidths[page];
			}

			int places = two ? 2 : 1;
			if (two && first == last)
			{
				sum *= 2;
			}

			if (sum > 0)
			{
				scale = Math.Min(scale, Math.Max(1, width - (places * margin)) / sum);
			}
		}

		return double.IsFinite(scale) ? scale : Math.Max(1, width - margin) / this.widestPage;
	}

	/// <summary>
	/// Gets a value indicating whether each spread is fitted to the width on its own: only the current page shown, with
	/// <see cref="PdfZoomMode.FitWidth"/>.
	/// </summary>
	private bool FitsEachSpread => this.arrangement.IsSingle && this.zoomMode == PdfZoomMode.FitWidth;

	/// <summary>
	/// Gives the spread of the page shown.
	/// </summary>
	/// <returns>The spread, from 0; 0 without document.</returns>
	private int ShownSpread()
	{
		PdfDocument? document = this.pdfView.Document;
		PdfPage? page = this.pdfView.CurrentPage;
		if (document == null || page == null)
		{
			return 0;
		}

		int index = (int)document.GetPageIndex(page);
		int spread = Array.FindIndex(PdfDocumentLayout.Group((int)document.PageCount, this.arrangement.Spread), s => index >= s.First && index <= s.Last);
		return Math.Max(0, spread);
	}

	/// <summary>
	/// Tells the page shown when it changes.
	/// </summary>
	private void UpdateCurrentPage()
	{
		if (this.measuring)
		{
			return;
		}

		// Each page fitted to the width on its own: the new page is fitted (zoom 1)
		if (this.FitsEachSpread && this.ShownSpread() != this.fittedSpread)
		{
			this.FitPages(keepZoom: false);
		}

		PdfDocument? document = this.pdfView.Document;
		PdfPage? page = this.pdfView.CurrentPage;
		int current = document != null && page != null ? (int)document.GetPageIndex(page) + 1 : 0;
		if (current == this.currentPage)
		{
			return;
		}

		this.currentPage = current;
		if (current > 0)
		{
			this.CurrentPageChanged?.Invoke(current);
		}

		// Turned one by one, a new page may come without scrolling: the end and the annotations looked at here too
		this.CheckReachedEnd();
		this.OnAnnotationsScrolled();
	}

	/// <summary>
	/// The delegate of the PDFKit view: the links to web addresses go to the app (and to the browser), not to PDFKit.
	/// </summary>
	/// <param name="owner">The view.</param>
	private sealed class LinkDelegate(PdfDocumentView owner) : PdfViewDelegate
	{
		/// <summary>
		/// A link to a web address was touched.
		/// </summary>
		/// <param name="sender">The PDFKit view.</param>
		/// <param name="url">The address.</param>
		public override void WillClickOnLink(NativePdfView sender, NSUrl url)
		{
			if (Uri.TryCreate(url.AbsoluteString, UriKind.Absolute, out Uri? address))
			{
				owner.UriTapped?.Invoke(address);
			}
		}
	}
}
