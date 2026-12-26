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

using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Text;
using AutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using ScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility;
using ScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;
using Stretch = Microsoft.UI.Xaml.Media.Stretch;
using SolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WinColor = Windows.UI.Color;
using WinGrid = Microsoft.UI.Xaml.Controls.Grid;
using WinImage = Microsoft.UI.Xaml.Controls.Image;
using WinRectangle = Microsoft.UI.Xaml.Shapes.Rectangle;

namespace Plugin.Maui.AdvancedPdf.Platforms.Windows;

/// <summary>
/// Windows: the native view of <see cref="PdfView"/>. The pages one under the other (<see cref="PdfDocumentLayout"/>, as
/// on Android) in a <see cref="ScrollViewer"/> of WinUI, which scrolls and zooms them (touch, wheel, Ctrl + wheel, the
/// pinch of the touchpad); only the pages in view are drawn by <c>Windows.Data.Pdf</c>, again at the resolution of the
/// zoom when it stops. The highlights of the search are drawn over the pages.
/// </summary>
/// <remarks>Units: the layout is in device independent pixels of Windows, the units of MAUI.</remarks>
public sealed partial class PdfDocumentView : WinGrid
{
	/// <summary>
	/// The widest page drawn, in pixels: larger zooms are drawn at this width and scaled.
	/// </summary>
	private const int MaxPagePixels = 4096;

	/// <summary>
	/// The pages kept drawn around the ones in view.
	/// </summary>
	private const int KeptAround = 2;

	/// <summary>
	/// The scrolling and the zoom.
	/// </summary>
	private readonly ScrollViewer scroller;

	/// <summary>
	/// The pages, at zoom 1.
	/// </summary>
	private readonly Canvas content;

	/// <summary>
	/// The pages shown, by index.
	/// </summary>
	private readonly Dictionary<int, PageVisual> visuals = [];

	/// <summary>
	/// The texts found, by page.
	/// </summary>
	private readonly Dictionary<int, List<PdfTextMatch>> searchByPage = [];

	/// <summary>
	/// The document shown, or <see langword="null"/>.
	/// </summary>
	private WindowsPdfDocument? document;

	/// <summary>
	/// The pages at zoom 1, or <see langword="null"/> before the size of the view is known.
	/// </summary>
	private PdfDocumentLayout? layout;

	/// <summary>
	/// Changes with every document and every new drawing (night mode): late pictures are dropped.
	/// </summary>
	private int generation;

	/// <summary>
	/// Whether the drawing loop is running.
	/// </summary>
	private bool rendering;

	/// <summary>
	/// The texts found, in order.
	/// </summary>
	private IReadOnlyList<PdfTextMatch> searchResults = [];

	/// <summary>
	/// The text found shown now, or -1.
	/// </summary>
	private int searchCurrent = -1;

	/// <summary>
	/// The space around the pages.
	/// </summary>
	private double padding = 12;

	/// <summary>
	/// The space between two pages.
	/// </summary>
	private double spacing = 12;

	/// <summary>
	/// The widest a page is shown at zoom 1.
	/// </summary>
	private double maxPageWidth = double.PositiveInfinity;

	/// <summary>
	/// The largest zoom.
	/// </summary>
	private double maxZoom = 5;

	/// <summary>
	/// The zoom of the double tap.
	/// </summary>
	private double doubleTapZoom = 2.5;

	/// <summary>
	/// What the pages fit at zoom 1.
	/// </summary>
	private PdfZoomMode zoomMode = PdfZoomMode.FitWidth;

	/// <summary>
	/// The direction of the pages, how many side by side, and how the view moves from page to page.
	/// </summary>
	private PdfPageArrangement arrangement = new(PdfPageLayout.Vertical, PdfPageSpread.Single, PdfPageMode.Continuous);

	/// <summary>
	/// The spread the view stays within when only the current page is shown, or -1 for the one in the middle.
	/// </summary>
	private int confinedSpread = -1;

	/// <summary>
	/// The spread the view settled on last (the pages turned one by one), or -1.
	/// </summary>
	private int settledSpread = -1;

	/// <summary>
	/// The color under the pages.
	/// </summary>
	private WinColor pageColor = Microsoft.UI.Colors.White;

	/// <summary>
	/// Whether the colors are inverted.
	/// </summary>
	private bool nightMode;

	/// <summary>
	/// The color of the texts found.
	/// </summary>
	private WinColor searchColor = WinColor.FromArgb(110, 255, 213, 79);

	/// <summary>
	/// The color of the text found shown now.
	/// </summary>
	private WinColor currentSearchColor = WinColor.FromArgb(140, 255, 140, 0);

	/// <summary>
	/// The page in the middle of the view, from 1; 0 without document.
	/// </summary>
	private int currentPage;

	/// <summary>
	/// The zoom told last.
	/// </summary>
	private double toldZoom = 1;

	/// <summary>
	/// Whether the end of the last page was seen since the document was shown.
	/// </summary>
	private bool reachedEnd;

	/// <summary>
	/// The page to show once the layout is known (from 0), or -1.
	/// </summary>
	private int pendingPage = -1;

	/// <summary>
	/// The position to show once the layout is known, or <see langword="null"/>.
	/// </summary>
	private PdfViewPosition? pendingPosition;

	/// <summary>
	/// The size the layout was made for.
	/// </summary>
	private global::Windows.Foundation.Size laidOut;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfDocumentView"/> class.
	/// </summary>
	public PdfDocumentView()
	{
		this.content = new Canvas { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
		this.scroller = new ScrollViewer
		{
			ZoomMode = ZoomMode.Enabled,
			MinZoomFactor = 1,
			MaxZoomFactor = 5,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollMode = ScrollMode.Auto,
			VerticalScrollMode = ScrollMode.Auto,
			IsTabStop = true,
			Content = this.content,
		};
		this.scroller.ViewChanged += this.OnViewChanged;

		// The wheel moves the pages sideways when they are one beside the other (the scroller takes it otherwise)
		this.scroller.AddHandler(PointerWheelChangedEvent, new PointerEventHandler(this.OnWheel), handledEventsToo: true);
		this.content.Tapped += this.OnTapped;
		this.content.DoubleTapped += this.OnDoubleTapped;
		Children.Add(this.scroller);
		SizeChanged += this.OnSizeChanged;
	}

	/// <summary>
	/// Raised when the page in the middle of the view changes (from 1).
	/// </summary>
	public event Action<int>? CurrentPageChanged;

	/// <summary>
	/// Raised by one tap on a page: the page (from 0) and the point, in points from its top left corner.
	/// </summary>
	public event Action<int, double, double>? PageTapped;

	/// <summary>
	/// Raised when the zoom changes (1 for the pages fitted).
	/// </summary>
	public event Action<double>? ZoomChanged;

	/// <summary>
	/// Raised once per document, when the end of the last page is seen.
	/// </summary>
	public event Action? ReachedEnd;

	/// <summary>
	/// Gets or sets what the screen readers say of the page shown: the page (from 1) and the pages.
	/// </summary>
	public Func<int, int, string>? DescribePage { get; set; }

	/// <summary>
	/// Gets a value indicating whether the end of the last page was seen since the document was shown.
	/// </summary>
	public bool HasReachedEnd => this.reachedEnd;

	/// <summary>
	/// Gets the zoom: 1 for the pages fitted.
	/// </summary>
	private double Zoom => Math.Max(1, this.scroller.ZoomFactor);

	/// <summary>
	/// Gets the size of the view.
	/// </summary>
	private PdfSize ViewSize => new(this.scroller.ViewportWidth > 0 ? this.scroller.ViewportWidth : ActualWidth, this.scroller.ViewportHeight > 0 ? this.scroller.ViewportHeight : ActualHeight);

	/// <summary>
	/// Applies the options of the view; the layout is made again when they change it.
	/// </summary>
	/// <param name="pagePadding">The space around the pages.</param>
	/// <param name="pageSpacing">The space between two pages.</param>
	/// <param name="pageMaxWidth">The widest a page is shown at zoom 1.</param>
	/// <param name="zoomMax">The largest zoom.</param>
	/// <param name="zoomDoubleTap">The zoom of the double tap.</param>
	/// <param name="color">The color under the pages.</param>
	/// <param name="mode">What the pages fit at zoom 1.</param>
	public void SetOptions(double pagePadding, double pageSpacing, double pageMaxWidth, double zoomMax, double zoomDoubleTap, WinColor color, PdfZoomMode mode)
		=> this.SetOptions(pagePadding, pageSpacing, pageMaxWidth, zoomMax, zoomDoubleTap, color, mode, this.arrangement);

	/// <summary>
	/// Applies the options of the view and the arrangement of the pages; the layout is made again when they change it.
	/// </summary>
	/// <param name="pagePadding">The space around the pages.</param>
	/// <param name="pageSpacing">The space between two pages.</param>
	/// <param name="pageMaxWidth">The widest a page is shown at zoom 1.</param>
	/// <param name="zoomMax">The largest zoom.</param>
	/// <param name="zoomDoubleTap">The zoom of the double tap.</param>
	/// <param name="color">The color under the pages.</param>
	/// <param name="mode">What the pages fit at zoom 1.</param>
	/// <param name="pages">The direction of the pages, how many side by side, and whether they are turned one by one.</param>
	internal void SetOptions(double pagePadding, double pageSpacing, double pageMaxWidth, double zoomMax, double zoomDoubleTap, WinColor color, PdfZoomMode mode, PdfPageArrangement pages)
	{
		this.maxZoom = Math.Max(1, zoomMax);
		this.doubleTapZoom = Math.Clamp(zoomDoubleTap, 1, this.maxZoom);
		this.scroller.MaxZoomFactor = (float)this.maxZoom;
		bool redraw = !color.Equals(this.pageColor);
		this.pageColor = color;
		bool modeChanged = mode != this.zoomMode || pages != this.arrangement;
		bool relayout = modeChanged || pagePadding != this.padding || pageSpacing != this.spacing || pageMaxWidth != this.maxPageWidth;
		this.zoomMode = mode;
		this.arrangement = pages;
		this.settledSpread = -1;
		this.padding = pagePadding;
		this.spacing = pageSpacing;
		this.maxPageWidth = pageMaxWidth;
		if (relayout)
		{
			// Another fit or arrangement: zoom 1, the same point in the middle (its spread, turned one by one), in one move
			this.RebuildLayout(keepPosition: true, modeChanged ? 1 : null);
		}
		else if (redraw)
		{
			this.Redraw();
		}
	}

	/// <summary>
	/// Inverts the colors of the pages (night mode), or shows them as they are: the pages are drawn again.
	/// </summary>
	/// <param name="inverted">Whether the colors are inverted.</param>
	public void SetNightMode(bool inverted)
	{
		if (inverted != this.nightMode)
		{
			this.nightMode = inverted;
			this.Redraw();
		}
	}

	/// <summary>
	/// Sets the colors of the search.
	/// </summary>
	/// <param name="highlight">The texts found.</param>
	/// <param name="current">The text found shown now.</param>
	public void SetSearchColors(WinColor highlight, WinColor current)
	{
		this.searchColor = highlight;
		this.currentSearchColor = current;
		this.DrawAllHighlights();
	}

	/// <summary>
	/// Shows a document (the caller keeps it and closes it), or none.
	/// </summary>
	/// <param name="pdf">The document, or <see langword="null"/>.</param>
	internal void SetDocument(WindowsPdfDocument? pdf)
	{
		this.generation++;
		this.editor?.Cancel();
		this.annotatedPage = -1;
		this.plain = null;
		this.document = pdf;
		this.SetSearchResults(null);
		this.ClearVisuals();
		this.layout = null;
		this.laidOut = default;
		this.currentPage = 0;
		this.reachedEnd = false;
		this.toldZoom = 1;
		this.pendingPage = -1;
		this.pendingPosition = null;
		this.scroller.ChangeView(0, 0, 1, true);
		this.RebuildLayout(keepPosition: false);
	}

	/// <summary>
	/// Shows the texts found by a search, or none.
	/// </summary>
	/// <param name="results">The texts found, in order, or <see langword="null"/>.</param>
	internal void SetSearchResults(IReadOnlyList<PdfTextMatch>? results)
	{
		this.searchResults = results ?? [];
		this.searchCurrent = -1;
		this.searchByPage.Clear();
		foreach (PdfTextMatch match in this.searchResults)
		{
			if (!this.searchByPage.TryGetValue(match.Page, out List<PdfTextMatch>? page))
			{
				page = [];
				this.searchByPage[match.Page] = page;
			}

			page.Add(match);
		}

		this.DrawAllHighlights();
	}

	/// <summary>
	/// Shows a text found: its color, and in the middle of the view.
	/// </summary>
	/// <param name="index">The text, from 0; -1 for none.</param>
	internal void ShowSearchResult(int index)
	{
		this.searchCurrent = index;
		this.DrawAllHighlights();
		if (this.layout == null || index < 0 || index >= this.searchResults.Count || this.searchResults[index].Bounds.Count == 0)
		{
			return;
		}

		PdfTextMatch match = this.searchResults[index];
		if (this.Snapping)
		{
			// Turned one by one: the spread of the text, whole
			this.SettleOn(this.layout.SpreadOf(match.Page), animated: true);
			return;
		}

		this.confinedSpread = this.layout.SpreadOf(match.Page);
		PdfRect bounds = this.layout.PageBounds(match.Page);
		PdfRect first = match.Bounds[0];
		double zoom = this.Zoom;
		PdfSize view = this.ViewSize;
		double pageScale = this.layout.PageScale(match.Page);
		double x = (bounds.X + ((first.X + (first.Width / 2)) * pageScale)) * zoom;
		double y = (bounds.Y + ((first.Y + (first.Height / 2)) * pageScale)) * zoom;
		this.scroller.ChangeView(Math.Max(0, x - (view.Width / 2)), Math.Max(0, y - (view.Height / 2)), null, false);
	}

	/// <summary>
	/// Shows a page at the top of the view.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="animated">Whether the view scrolls to it.</param>
	internal void GoToPage(int page, bool animated)
	{
		if (this.document == null || this.document.PageCount == 0)
		{
			return;
		}

		int index = Math.Clamp(page - 1, 0, this.document.PageCount - 1);
		if (this.layout == null)
		{
			this.pendingPage = index;
			return;
		}

		// Only the current page shown: the new page at once, no pages passing by
		this.ShowPage(index, animated && !this.arrangement.IsSingle);
	}

	/// <summary>
	/// Zooms the view around its middle.
	/// </summary>
	/// <param name="zoom">The zoom, 1 for the pages fitted.</param>
	/// <param name="animated">Whether the zoom is animated.</param>
	internal void ZoomTo(double zoom, bool animated)
	{
		if (this.layout == null)
		{
			return;
		}

		double current = this.Zoom;
		double target = Math.Clamp(zoom, 1, this.maxZoom);
		PdfSize view = this.ViewSize;
		double x = ((this.scroller.HorizontalOffset + (view.Width / 2)) * target / current) - (view.Width / 2);
		double y = ((this.scroller.VerticalOffset + (view.Height / 2)) * target / current) - (view.Height / 2);
		this.scroller.ChangeView(Math.Max(0, x), Math.Max(0, y), (float)target, !animated);
	}

	/// <summary>
	/// Gives where the view is: the page at the top, its point at the top left corner of the view, the zoom.
	/// </summary>
	/// <returns>The position, or <see langword="null"/> before the layout.</returns>
	internal PdfViewPosition? GetPosition()
	{
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return this.pendingPosition;
		}

		double zoom = this.Zoom;
		(int page, double x, double y) = this.layout.PointAt(this.scroller.HorizontalOffset / zoom, this.scroller.VerticalOffset / zoom);
		return page < 0 ? null : new PdfViewPosition(page + 1, x, y, zoom);
	}

	/// <summary>
	/// Shows a position.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <param name="animated">Whether the view moves there with an animation.</param>
	internal void GoTo(PdfViewPosition position, bool animated)
	{
		if (this.document == null)
		{
			return;
		}

		if (this.layout == null)
		{
			this.pendingPosition = position;
			return;
		}

		double zoom = Math.Clamp(position.Zoom, 1, this.maxZoom);
		(double x, double y) = this.layout.ContentPoint(position.Page - 1, position.X, position.Y);
		this.settledSpread = -1;
		this.confinedSpread = this.layout.SpreadOf(position.Page - 1);
		this.scroller.ChangeView(Math.Max(0, x * zoom), Math.Max(0, y * zoom), (float)zoom, !animated);
	}

	/// <summary>
	/// Converts a point of the view to the page under it.
	/// </summary>
	/// <param name="x">The horizontal coordinate in the view.</param>
	/// <param name="y">The vertical coordinate in the view.</param>
	/// <returns>The page (from 1) and the point on it; <see langword="null"/> before the layout.</returns>
	internal (int Page, double X, double Y)? ViewToPage(double x, double y)
	{
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return null;
		}

		// In the space between two spreads, the nearest page
		double zoom = this.Zoom;
		double contentX = (x + this.scroller.HorizontalOffset) / zoom;
		double contentY = (y + this.scroller.VerticalOffset) / zoom;
		int page = this.layout.NearestPage(contentX, contentY);
		double scale = page < 0 ? 0 : this.layout.PageScale(page);
		if (scale <= 0)
		{
			return null;
		}

		PdfRect bounds = this.layout.PageBounds(page);
		return (page + 1, (contentX - bounds.X) / scale, (contentY - bounds.Y) / scale);
	}

	/// <summary>
	/// Converts a point of a page to the view.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="x">The horizontal coordinate on the page, in points.</param>
	/// <param name="y">The vertical coordinate on the page, in points.</param>
	/// <returns>The point of the view; <see langword="null"/> before the layout.</returns>
	internal (double X, double Y)? PageToView(int page, double x, double y)
	{
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return null;
		}

		double zoom = this.Zoom;
		(double contentX, double contentY) = this.layout.ContentPoint(page - 1, x, y);
		return ((contentX * zoom) - this.scroller.HorizontalOffset, (contentY * zoom) - this.scroller.VerticalOffset);
	}

	/// <summary>
	/// A new size: the layout is made again (the width, and the height when the whole pages fit), the same page in the
	/// middle.
	/// </summary>
	/// <param name="sender">The view.</param>
	/// <param name="e">The sizes.</param>
	private void OnSizeChanged(object sender, SizeChangedEventArgs e)
	{
		bool widthChanged = Math.Abs(e.NewSize.Width - this.laidOut.Width) > 0.5;
		bool heightMatters = this.zoomMode == PdfZoomMode.FitPage || this.arrangement.IsPaged || this.arrangement.Layout == PdfPageLayout.Horizontal;
		bool heightChanged = heightMatters && Math.Abs(e.NewSize.Height - this.laidOut.Height) > 0.5;
		if (this.layout == null || widthChanged || heightChanged)
		{
			this.RebuildLayout(keepPosition: true);
		}
		else
		{
			this.UpdateView();
		}
	}

	/// <summary>
	/// Makes the layout of the pages for the size of the view.
	/// </summary>
	/// <param name="keepPosition">Whether the point in the middle stays there.</param>
	/// <param name="targetZoom">The zoom to show the layout at, or <see langword="null"/> to keep the current one.</param>
	private void RebuildLayout(bool keepPosition, double? targetZoom = null)
	{
		if (this.document == null || ActualWidth <= 0 || ActualHeight <= 0)
		{
			this.layout = null;
			return;
		}

		// The point in the middle of the view as it was (the size it was laid out for), as a page and a part of it both
		// ways (the direction may change)
		(int Page, double PartX, double PartY)? anchor = null;
		double zoom = this.Zoom;
		if (keepPosition && this.layout is { PageCount: > 0 } old)
		{
			double seenWidth = this.laidOut.Width > 0 ? this.laidOut.Width : this.ViewSize.Width;
			double seenHeight = this.laidOut.Height > 0 ? this.laidOut.Height : this.ViewSize.Height;
			double middleX = (this.scroller.HorizontalOffset + (seenWidth / 2)) / zoom;
			double middleY = (this.scroller.VerticalOffset + (seenHeight / 2)) / zoom;
			int page = old.PageAt(middleX, middleY);
			PdfRect bounds = old.PageBounds(page);
			anchor = (page, bounds.Width > 0 ? (middleX - bounds.X) / bounds.Width : 0, bounds.Height > 0 ? (middleY - bounds.Y) / bounds.Height : 0);
		}

		this.laidOut = new global::Windows.Foundation.Size(ActualWidth, ActualHeight);
		bool horizontal = this.arrangement.Layout == PdfPageLayout.Horizontal;
		// Snap shows every page whole; with only the current page shown the zoom mode is kept, each page fitted on its own
		bool whole = this.zoomMode == PdfZoomMode.FitPage || this.arrangement.Mode == PdfPageMode.Snap;
		bool eachSpread = this.arrangement.IsSingle && this.zoomMode == PdfZoomMode.FitWidth;
		double fitHeight = whole ? ActualHeight : double.PositiveInfinity;
		double pageLength = this.arrangement.IsPaged ? (horizontal ? ActualWidth : ActualHeight) : 0;
		this.layout = new PdfDocumentLayout(this.document.PageSizes, ActualWidth, this.padding, this.spacing, this.maxPageWidth, fitHeight, this.arrangement.Layout, this.arrangement.Spread, ActualHeight, pageLength, eachSpread);
		this.content.Width = this.layout.ContentWidth;
		this.content.Height = this.layout.ContentHeight;
		this.ClearVisuals();
		this.settledSpread = -1;
		this.confinedSpread = -1;

		// The scroller takes the new size of the content before it is moved: its moves apply later otherwise, and were
		// clamped to the old size
		this.scroller.UpdateLayout();
		double shown = Math.Clamp(targetZoom ?? zoom, 1, this.maxZoom);
		if (anchor is { } kept)
		{
			PdfRect bounds = this.layout.PageBounds(kept.Page);
			PdfSize view = this.ViewSize;
			double x = ((bounds.X + (kept.PartX * bounds.Width)) * shown) - (view.Width / 2);
			double y = ((bounds.Y + (kept.PartY * bounds.Height)) * shown) - (view.Height / 2);
			this.confinedSpread = this.layout.SpreadOf(kept.Page);
			if (this.arrangement.IsPaged && shown <= 1.001)
			{
				// Turned one by one: the spread of that point, centred
				this.settledSpread = this.layout.SpreadOf(kept.Page);
				int first = this.layout.SpreadPages(this.settledSpread).First;
				if (this.layout.IsVertical)
				{
					y = this.layout.MainOffsetOf(first, view.Height, shown, center: true);
				}
				else
				{
					x = this.layout.MainOffsetOf(first, view.Width, shown, center: true);
				}
			}

			// One move: the position and the zoom together
			this.scroller.ChangeView(Math.Max(0, x), Math.Max(0, y), (float)shown, true);
		}
		else if (targetZoom != null)
		{
			this.scroller.ChangeView(null, null, (float)shown, true);
		}

		if (this.pendingPage >= 0)
		{
			int page = this.pendingPage;
			this.pendingPage = -1;
			this.GoToPage(page + 1, animated: false);
		}

		if (this.pendingPosition is { } position)
		{
			this.pendingPosition = null;
			this.GoTo(position, animated: false);
		}

		this.UpdateView();
	}

	/// <summary>
	/// The view moved or zoomed: the pages in view are shown (drawn again at the new zoom when it stops), the page, the zoom
	/// and the end are told.
	/// </summary>
	/// <param name="sender">The scroller.</param>
	/// <param name="e">Whether the change goes on.</param>
	private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
	{
		this.Confine();
		this.UpdateView();
		if (!e.IsIntermediate)
		{
			this.StartRendering();
			if (this.Snapping)
			{
				this.SettleAfterScroll();
			}
			else if (this.Zoom > 1.001)
			{
				// Zoomed in the pages move freely: back at zoom 1 the view settles on the nearest spread
				this.settledSpread = -1;
			}
		}
	}

	/// <summary>
	/// Shows the pages in view and tells the page, the zoom and the end.
	/// </summary>
	private void UpdateView()
	{
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return;
		}

		double zoom = this.Zoom;
		PdfSize view = this.ViewSize;
		var visible = new PdfRect(this.scroller.HorizontalOffset / zoom, this.scroller.VerticalOffset / zoom, view.Width / zoom, view.Height / zoom);
		(int first, int last) = this.layout.PagesIn(visible);
		if (first < 0)
		{
			first = last = this.layout.PageAt(visible.X, visible.Y);
		}

		// The pages around the view kept, the others released
		int keepFrom = Math.Max(0, first - KeptAround);
		int keepTo = Math.Min(this.layout.PageCount - 1, last + KeptAround);
		foreach (int page in this.visuals.Keys.Where(p => p < keepFrom || p > keepTo).ToList())
		{
			this.content.Children.Remove(this.visuals[page].Root);
			this.visuals.Remove(page);
		}

		for (int page = first; page <= last; page++)
		{
			this.EnsureVisual(page);
		}

		int current = this.layout.PageAt(visible.X + (visible.Width / 2), visible.Y + (visible.Height / 2)) + 1;
		if (current != this.currentPage)
		{
			this.currentPage = current;
			AutomationProperties.SetName(this, this.DescribePage?.Invoke(current, this.layout.PageCount) ?? string.Empty);
			this.CurrentPageChanged?.Invoke(current);
		}

		if (Math.Abs(zoom - this.toldZoom) > 0.0005)
		{
			this.toldZoom = zoom;
			this.ZoomChanged?.Invoke(zoom);
			this.OnEditorChanged();
		}

		if (!this.reachedEnd && this.layout.IsEndVisible(visible))
		{
			this.reachedEnd = true;
			this.ReachedEnd?.Invoke();
		}

		this.StartRendering();
	}

	/// <summary>
	/// Creates the picture of a page and its highlights, placed in the content.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	private void EnsureVisual(int page)
	{
		if (this.layout == null || this.visuals.ContainsKey(page))
		{
			return;
		}

		PdfRect bounds = this.layout.PageBounds(page);
		var root = new WinGrid
		{
			Width = bounds.Width,
			Height = bounds.Height,
			Background = new SolidColorBrush(this.nightMode ? Inverted(this.pageColor) : this.pageColor),
		};
		var image = new WinImage { Stretch = Stretch.Fill };
		var highlights = new Canvas { IsHitTestVisible = false };
		var annotations = new Canvas { IsHitTestVisible = false };
		root.Children.Add(image);
		root.Children.Add(annotations);
		root.Children.Add(highlights);
		root.Clip = new RectangleGeometry { Rect = new global::Windows.Foundation.Rect(0, 0, bounds.Width, bounds.Height) };
		this.SetManipulation(root);
		Canvas.SetLeft(root, bounds.X);
		Canvas.SetTop(root, bounds.Y);
		this.content.Children.Add(root);
		var visual = new PageVisual(root, image, annotations, highlights);
		this.visuals[page] = visual;
		this.DrawAnnotations(page, visual);
		this.DrawHighlights(page, visual);
		this.OnEditorChanged();
	}

	/// <summary>
	/// Draws, one at a time, the pages in view that are missing or drawn at another zoom.
	/// </summary>
	private async void StartRendering()
	{
		if (this.rendering)
		{
			return;
		}

		this.rendering = true;
		try
		{
			while (this.NextToRender() is { } next)
			{
				int generationAtStart = this.generation;
				WindowsPdfDocument? pdf = this.plain ?? this.document;
				if (pdf == null)
				{
					break;
				}

				(byte[] Pixels, int Width, int Height)? drawn = await pdf.RenderAsync(next.Page, next.Width, this.pageColor, this.nightMode, CancellationToken.None);
				if (generationAtStart != this.generation || !ReferenceEquals(pdf, this.plain ?? this.document))
				{
					continue;
				}

				if (!this.visuals.TryGetValue(next.Page, out PageVisual? visual))
				{
					continue;
				}

				visual.RenderedWidth = next.Width;
				if (drawn is { } picture)
				{
					var bitmap = new WriteableBitmap(picture.Width, picture.Height);
					using (Stream pixels = bitmap.PixelBuffer.AsStream())
					{
						pixels.Write(picture.Pixels, 0, picture.Pixels.Length);
					}

					bitmap.Invalidate();
					visual.Image.Source = bitmap;
				}
			}
		}
		finally
		{
			this.rendering = false;
		}
	}

	/// <summary>
	/// Gives the next page to draw: one in view, missing or drawn at a width far from the one of the zoom.
	/// </summary>
	/// <returns>The page (from 0) and the width in pixels, or <see langword="null"/> when all are drawn.</returns>
	private (int Page, int Width)? NextToRender()
	{
		if (this.layout == null)
		{
			return null;
		}

		double scale = XamlRoot?.RasterizationScale ?? 1;
		double zoom = this.Zoom;
		foreach ((int page, PageVisual visual) in this.visuals.OrderBy(pair => Math.Abs(pair.Key - (this.currentPage - 1))))
		{
			int width = (int)Math.Clamp(Math.Round(this.layout.PageBounds(page).Width * zoom * scale), 1, MaxPagePixels);
			if (visual.RenderedWidth == 0 || Math.Abs(visual.RenderedWidth - width) > width * 0.15)
			{
				return (page, width);
			}
		}

		return null;
	}

	/// <summary>
	/// Draws every page again (night mode, color of the pages).
	/// </summary>
	private void Redraw()
	{
		this.generation++;
		this.ClearVisuals();
		this.UpdateView();
	}

	/// <summary>
	/// Removes the pictures of the pages.
	/// </summary>
	private void ClearVisuals()
	{
		this.content.Children.Clear();
		this.visuals.Clear();
	}

	/// <summary>
	/// Draws the highlights of the search on every page shown.
	/// </summary>
	private void DrawAllHighlights()
	{
		foreach ((int page, PageVisual visual) in this.visuals)
		{
			this.DrawHighlights(page, visual);
		}
	}

	/// <summary>
	/// Draws the highlights of the search on a page, the current one with its color.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="visual">Its picture.</param>
	private void DrawHighlights(int page, PageVisual visual)
	{
		visual.Highlights.Children.Clear();
		if (this.layout == null || !this.searchByPage.TryGetValue(page, out List<PdfTextMatch>? matches))
		{
			return;
		}

		PdfTextMatch? current = this.searchCurrent >= 0 && this.searchCurrent < this.searchResults.Count ? this.searchResults[this.searchCurrent] : null;
		double scale = this.layout.PageScale(page);
		foreach (PdfTextMatch match in matches)
		{
			var brush = new SolidColorBrush(ReferenceEquals(match, current) ? this.currentSearchColor : this.searchColor);
			foreach (PdfRect rect in match.Bounds)
			{
				var mark = new WinRectangle { Width = Math.Max(1, rect.Width * scale), Height = Math.Max(1, rect.Height * scale), Fill = brush, RadiusX = 2, RadiusY = 2 };
				Canvas.SetLeft(mark, rect.X * scale);
				Canvas.SetTop(mark, rect.Y * scale);
				visual.Highlights.Children.Add(mark);
			}
		}
	}

	/// <summary>
	/// One tap: the page and the point on it go to the handler (links, then the app).
	/// </summary>
	/// <param name="sender">The content.</param>
	/// <param name="e">The tap.</param>
	private void OnTapped(object sender, TappedRoutedEventArgs e)
	{
		if (this.layout == null || this.document == null || this.tookLastPress || this.editor?.HasTool == true)
		{
			return;
		}

		global::Windows.Foundation.Point point = e.GetPosition(this.content);
		int page = this.layout.PageAt(point.X, point.Y);
		if (page < 0)
		{
			return;
		}

		PdfRect bounds = this.layout.PageBounds(page);
		double x = (point.X - bounds.X) / this.layout.PageScale(page);
		double y = (point.Y - bounds.Y) / this.layout.PageScale(page);
		PdfSize size = this.document.PageSizes[page];
		if (x >= 0 && y >= 0 && x <= size.Width && y <= size.Height)
		{
			this.PageTapped?.Invoke(page, x, y);
		}
	}

	/// <summary>
	/// A double tap: the zoom of the double tap around the finger, or back to the pages fitted.
	/// </summary>
	/// <param name="sender">The content.</param>
	/// <param name="e">The tap.</param>
	private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
	{
		if (this.tookLastPress || this.editor?.HasTool == true)
		{
			return;
		}

		double zoom = this.Zoom;
		double target = zoom < (1 + this.doubleTapZoom) / 2 ? this.doubleTapZoom : 1;
		global::Windows.Foundation.Point inView = e.GetPosition(this.scroller);
		double x = ((this.scroller.HorizontalOffset + inView.X) * target / zoom) - inView.X;
		double y = ((this.scroller.VerticalOffset + inView.Y) * target / zoom) - inView.Y;
		this.scroller.ChangeView(Math.Max(0, x), Math.Max(0, y), (float)target, false);
		e.Handled = true;
	}

	/// <summary>
	/// Gets a value indicating whether the view settles on a spread: the pages turned one by one, at zoom 1.
	/// </summary>
	private bool Snapping => this.arrangement.Swipes && this.layout is { PageCount: > 0 } && this.Zoom <= 1.001
		&& (this.arrangement.Mode != PdfPageMode.SinglePage || this.SpreadFits(this.confinedSpread >= 0 ? this.confinedSpread : this.CurrentSpread()));

	/// <summary>
	/// Tells whether a spread is seen whole along the direction of the pages at the current zoom, with its padding.
	/// </summary>
	/// <param name="spread">The spread, from 0 (none: seen whole).</param>
	/// <returns><see langword="true"/> when it fits the view.</returns>
	private bool SpreadFits(int spread)
	{
		if (this.layout is not { SpreadCount: > 0 } laid || spread < 0 || spread >= laid.SpreadCount)
		{
			return true;
		}

		PdfSize view = this.ViewSize;
		(double min, double max) = laid.OffsetsWithin(spread, laid.IsVertical ? view.Height : view.Width, this.Zoom);
		return max - min < 0.5;
	}

	/// <summary>
	/// Gets a value indicating whether the view stays within the current page: only it shown, always without swipes and
	/// when zoomed in with them.
	/// </summary>
	private bool Confined => this.layout is { IsPaged: true, SpreadCount: > 0 }
		&& (this.arrangement.Mode == PdfPageMode.SinglePageNoSwipe
			|| (this.arrangement.Mode == PdfPageMode.SinglePage && (this.Zoom > 1.001 || !this.SpreadFits(this.confinedSpread))));

	/// <summary>
	/// Brings the view back within the current page when it went past it (only the current page shown).
	/// </summary>
	private void Confine()
	{
		if (!this.Confined || this.layout is not { } laid)
		{
			return;
		}

		PdfSize view = this.ViewSize;
		double zoom = this.Zoom;
		bool vertical = laid.IsVertical;
		double length = vertical ? view.Height : view.Width;
		double offset = vertical ? this.scroller.VerticalOffset : this.scroller.HorizontalOffset;
		if (this.confinedSpread < 0 || this.confinedSpread >= laid.SpreadCount)
		{
			this.confinedSpread = laid.NearestSpread((offset + (length / 2)) / zoom);
		}

		(double min, double max) = laid.OffsetsWithin(this.confinedSpread, length, zoom);
		double within = Math.Clamp(offset, min, max);
		if (Math.Abs(within - offset) >= 0.5)
		{
			this.scroller.ChangeView(vertical ? null : within, vertical ? within : null, null, true);
		}
	}

	/// <summary>
	/// Shows a page: its spread at the start of the view (the pages one after the other) or centred (horizontal, or
	/// turned one by one); the zoom and the position across kept.
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <param name="animated">Whether the view scrolls to it.</param>
	private void ShowPage(int index, bool animated)
	{
		if (this.layout == null)
		{
			return;
		}

		PdfSize view = this.ViewSize;
		double zoom = this.Zoom;
		bool centre = this.arrangement.IsPaged || !this.layout.IsVertical;
		this.confinedSpread = this.layout.SpreadOf(index);
		if (this.arrangement.IsPaged)
		{
			// The spread shown is the one settled on: no turn when the scrolling stops
			this.settledSpread = this.layout.SpreadOf(index);
		}

		if (this.layout.IsVertical)
		{
			this.scroller.ChangeView(null, Math.Max(0, this.layout.MainOffsetOf(index, view.Height, zoom, centre)), null, !animated);
		}
		else
		{
			this.scroller.ChangeView(Math.Max(0, this.layout.MainOffsetOf(index, view.Width, zoom, centre)), null, null, !animated);
		}
	}

	/// <summary>
	/// Gives the spread nearest the middle of the view, along the direction of the pages.
	/// </summary>
	/// <returns>The spread, from 0; -1 without layout.</returns>
	private int CurrentSpread()
	{
		if (this.layout is not { PageCount: > 0 } laid)
		{
			return -1;
		}

		double zoom = this.Zoom;
		PdfSize view = this.ViewSize;
		double middle = laid.IsVertical
			? (this.scroller.VerticalOffset + (view.Height / 2)) / zoom
			: (this.scroller.HorizontalOffset + (view.Width / 2)) / zoom;
		return laid.NearestSpread(middle);
	}

	/// <summary>
	/// Moves the view to a spread, whole (the pages turned one by one).
	/// </summary>
	/// <param name="spread">The spread, from 0 (kept within the spreads).</param>
	/// <param name="animated">Whether the view scrolls to it.</param>
	private void SettleOn(int spread, bool animated)
	{
		if (this.layout is not { SpreadCount: > 0 } laid)
		{
			return;
		}

		this.settledSpread = Math.Clamp(spread, 0, laid.SpreadCount - 1);
		this.ShowPage(laid.SpreadPages(this.settledSpread).First, animated);
	}

	/// <summary>
	/// The view stopped with the pages turned one by one: a move of more than a tenth of the view from the spread it was
	/// on turns to the next or the previous one (a swipe, a turn of the wheel, a key), a longer one to the nearest; a
	/// shorter one goes back.
	/// </summary>
	private void SettleAfterScroll()
	{
		if (this.layout is not { SpreadCount: > 0 } laid)
		{
			return;
		}

		int nearest = this.CurrentSpread();
		if (this.settledSpread < 0)
		{
			this.SettleOn(nearest, animated: true);
			return;
		}

		PdfSize view = this.ViewSize;
		double length = laid.IsVertical ? view.Height : view.Width;
		double offset = laid.IsVertical ? this.scroller.VerticalOffset : this.scroller.HorizontalOffset;
		double settled = Math.Max(0, laid.MainOffsetOf(laid.SpreadPages(this.settledSpread).First, length, this.Zoom, center: true));
		double moved = offset - settled;
		if (Math.Abs(moved) < 1)
		{
			return;
		}

		int target = nearest == this.settledSpread && Math.Abs(moved) > length / 10
			? this.settledSpread + Math.Sign(moved)
			: nearest;
		this.SettleOn(target, animated: true);
	}

	/// <summary>
	/// The wheel over the pages one beside the other, without the control key (the zoom) and with nothing to scroll up
	/// and down: the pages move sideways.
	/// </summary>
	/// <param name="sender">The scroller.</param>
	/// <param name="e">The wheel.</param>
	private void OnWheel(object sender, PointerRoutedEventArgs e)
	{
		Microsoft.UI.Input.PointerPointProperties properties = e.GetCurrentPoint(this.scroller).Properties;
		int delta = properties.MouseWheelDelta;
		if (this.layout == null || delta == 0 || e.KeyModifiers.HasFlag(global::Windows.System.VirtualKeyModifiers.Control))
		{
			return;
		}

		if (this.arrangement.Mode == PdfPageMode.SinglePage && this.Confined && this.confinedSpread >= 0)
		{
			// Only the current page, longer than the view or zoomed in: the wheel scrolls it, and at its end turns it
			int direction = properties.IsHorizontalMouseWheel ? Math.Sign(delta) : -Math.Sign(delta);
			PdfSize view = this.ViewSize;
			bool vertical = this.layout.IsVertical;
			double offset = vertical ? this.scroller.VerticalOffset : this.scroller.HorizontalOffset;
			(double min, double max) = this.layout.OffsetsWithin(this.confinedSpread, vertical ? view.Height : view.Width, this.Zoom);
			int target = this.confinedSpread + direction;
			if ((direction > 0 ? offset >= max - 1 : offset <= min + 1) && target >= 0 && target < this.layout.SpreadCount)
			{
				this.confinedSpread = target;
				(double targetMin, double targetMax) = this.layout.OffsetsWithin(target, vertical ? view.Height : view.Width, this.Zoom);
				double main = Math.Max(0, direction > 0 ? targetMin : targetMax);
				this.scroller.ChangeView(vertical ? null : main, vertical ? main : null, null, true);
				e.Handled = true;
			}

			return;
		}

		if (this.Snapping)
		{
			// Turned one by one: one notch, one spread (whatever the width of the window)
			int from = this.settledSpread >= 0 ? this.settledSpread : this.CurrentSpread();
			int step = properties.IsHorizontalMouseWheel ? Math.Sign(delta) : -Math.Sign(delta);
			this.SettleOn(from + step, animated: true);
			e.Handled = true;
			return;
		}

		// The horizontal pages with nothing to scroll up and down: the wheel moves them sideways, unless the scroller
		// already used it (a horizontal wheel, a tilt, the shift key)
		if (e.Handled || properties.IsHorizontalMouseWheel || this.layout.IsVertical || this.scroller.ScrollableHeight >= 1)
		{
			return;
		}

		this.scroller.ChangeView(Math.Max(0, this.scroller.HorizontalOffset - delta), null, null, false);
		e.Handled = true;
	}

	/// <summary>
	/// Inverts a color, for the background of the pages in night mode.
	/// </summary>
	/// <param name="color">The color.</param>
	/// <returns>The inverted color.</returns>
	private static WinColor Inverted(WinColor color) => WinColor.FromArgb(color.A, (byte)(255 - color.R), (byte)(255 - color.G), (byte)(255 - color.B));

	/// <summary>
	/// The picture of a page and its highlights.
	/// </summary>
	/// <param name="root">The page, placed in the content.</param>
	/// <param name="image">The picture.</param>
	/// <param name="annotations">The annotations.</param>
	/// <param name="highlights">The highlights of the search.</param>
	private sealed class PageVisual(WinGrid root, WinImage image, Canvas annotations, Canvas highlights)
	{
		/// <summary>
		/// Gets the page placed in the content.
		/// </summary>
		public WinGrid Root { get; } = root;

		/// <summary>
		/// Gets the picture.
		/// </summary>
		public WinImage Image { get; } = image;

		/// <summary>
		/// Gets the annotations.
		/// </summary>
		public Canvas Annotations { get; } = annotations;

		/// <summary>
		/// Gets the annotations as they are drawn, one for each child of <see cref="Annotations"/>.
		/// </summary>
		public List<Plugin.Maui.AdvancedPdf.Annotations.PdfAnnotation> Drawn { get; } = [];

		/// <summary>
		/// Gets or sets a value indicating whether the annotations are drawn with the colors inverted.
		/// </summary>
		public bool IsNight { get; set; }

		/// <summary>
		/// Gets the highlights of the search.
		/// </summary>
		public Canvas Highlights { get; } = highlights;

		/// <summary>
		/// Gets or sets the width the picture was drawn at, in pixels; 0 before.
		/// </summary>
		public int RenderedWidth { get; set; }
	}
}
