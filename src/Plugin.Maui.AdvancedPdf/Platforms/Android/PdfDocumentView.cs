// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentView.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-20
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

using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Views.Accessibility;
using Android.Views.Animations;
using Android.Widget;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Text;
using AView = Android.Views.View;
using Color = Android.Graphics.Color;
using Paint = Android.Graphics.Paint;
using Rect = Android.Graphics.Rect;
using RectF = Android.Graphics.RectF;

namespace Plugin.Maui.AdvancedPdf.Platforms.Android;

/// <summary>
/// Android: the native view of <see cref="PdfView"/>. The pages one under the other or one beside the other, one or two
/// side by side (<see cref="PdfDocumentLayout"/>), moved and zoomed by the fingers (<see cref="PdfViewport"/>): scrolling
/// and fling (settling on a spread when the pages are turned one by one), pinch around the fingers, double tap.
/// Each page is drawn whole at the resolution of the screen, and when zoomed past it the squares in the view
/// (<see cref="PdfTiling"/>) are drawn at the resolution of the zoom over it; the bitmaps are drawn by a
/// <see cref="PdfRenderWorker"/> and kept within a budget of memory (<see cref="PdfBitmapCache"/>).
/// </summary>
/// <remarks>
/// Units: the layout and the viewport are in units of the view (dp), the drawing in pixels. TalkBack hears the page shown
/// and can move one page at a time (scroll actions).
/// </remarks>
public sealed class PdfDocumentView : AView
{
	/// <summary>
	/// The memory of the whole pages kept.
	/// </summary>
	private const long WholePagesBudget = 48L * 1024 * 1024;

	/// <summary>
	/// The memory of the tiles kept.
	/// </summary>
	private const long TilesBudget = 40L * 1024 * 1024;

	/// <summary>
	/// The largest whole page, in pixels: larger pages are drawn smaller, and the tiles make them sharp.
	/// </summary>
	private const double MaxWholePagePixels = 2_200_000;

	/// <summary>
	/// The side of a tile, in pixels.
	/// </summary>
	private const int TileSize = 512;

	/// <summary>
	/// How long the double tap zooms, in milliseconds.
	/// </summary>
	private const int ZoomAnimationMilliseconds = 220;

	/// <summary>
	/// How long the scroll to a page lasts, in milliseconds.
	/// </summary>
	private const int PageScrollMilliseconds = 300;

	/// <summary>
	/// The speed of a swipe that turns the page when the pages are turned one by one, in units of the view per second.
	/// </summary>
	private const float TurnVelocity = 400;

	/// <summary>
	/// The radius of the round part of a handle of the selection, in units of the view.
	/// </summary>
	private const float HandleRadius = 9;

	/// <summary>
	/// The space between the text and the round part of a handle, in units of the view.
	/// </summary>
	private const float HandleGap = 3;

	/// <summary>
	/// How far from its round part a handle can be taken, in units of the view.
	/// </summary>
	private const float HandleTouch = 24;

	/// <summary>
	/// The whole pages.
	/// </summary>
	private readonly PdfBitmapCache wholePages = new(WholePagesBudget);

	/// <summary>
	/// The tiles of the zoomed pages.
	/// </summary>
	private readonly PdfBitmapCache tiles = new(TilesBudget);

	/// <summary>
	/// Draws the color under the pages.
	/// </summary>
	private readonly Paint pagePaint = new() { AntiAlias = false };

	/// <summary>
	/// Draws the bitmaps, smoothed when scaled.
	/// </summary>
	private readonly Paint bitmapPaint = new(PaintFlags.FilterBitmap);

	/// <summary>
	/// The most a highlight colors the pages in night mode, so that the light text stays readable on it.
	/// </summary>
	private const float NightHighlightStrength = 0.6f;

	/// <summary>
	/// Blends the highlights with the pages as they are.
	/// </summary>
	private static readonly PorterDuffXfermode MultiplyBlend = new(PorterDuff.Mode.Multiply!);

	/// <summary>
	/// Blends the highlights with the inverted pages.
	/// </summary>
	private static readonly PorterDuffXfermode ScreenBlend = new(PorterDuff.Mode.Screen!);

	/// <summary>
	/// Draws the texts found, as a highlighter: blended with the page, the text stays readable (see <see cref="ApplySearchColor"/>).
	/// </summary>
	private readonly Paint searchPaint = new() { AntiAlias = true };

	/// <summary>
	/// Draws the text found shown now, as <see cref="searchPaint"/>.
	/// </summary>
	private readonly Paint currentSearchPaint = new() { AntiAlias = true };

	/// <summary>
	/// The color of the texts found, as given.
	/// </summary>
	private Color searchColor = Color.Argb(110, 255, 213, 79);

	/// <summary>
	/// The color of the text found shown now, as given.
	/// </summary>
	private Color currentSearchColor = Color.Argb(140, 255, 140, 0);

	/// <summary>
	/// The texts found, by page.
	/// </summary>
	private readonly Dictionary<int, List<PdfTextMatch>> searchByPage = [];

	/// <summary>
	/// Draws the text selected.
	/// </summary>
	private readonly Paint selectionPaint = new() { AntiAlias = true, Color = Color.Argb(85, 47, 128, 237) };

	/// <summary>
	/// Draws the handles of the selection.
	/// </summary>
	private readonly Paint handlePaint = new() { AntiAlias = true, Color = Color.Argb(255, 47, 128, 237), StrokeWidth = 2 };

	/// <summary>
	/// The pixels of the screen for one unit of the view.
	/// </summary>
	private readonly float density;

	/// <summary>
	/// Recognizes the pinch.
	/// </summary>
	private readonly ScaleGestureDetector scaleDetector;

	/// <summary>
	/// Recognizes scrolling, fling and double tap.
	/// </summary>
	private readonly GestureDetector gestureDetector;

	/// <summary>
	/// Moves the view after a fling and to a page.
	/// </summary>
	private readonly OverScroller scroller;

	/// <summary>
	/// The document, or <see langword="null"/>.
	/// </summary>
	private AndroidPdfDocument? document;

	/// <summary>
	/// Draws the bitmaps of the document.
	/// </summary>
	private PdfRenderWorker? worker;

	/// <summary>
	/// The pages at zoom 1, or <see langword="null"/> before the size of the view is known.
	/// </summary>
	private PdfDocumentLayout? layout;

	/// <summary>
	/// What the view shows.
	/// </summary>
	private PdfViewport viewport = PdfViewport.Start;

	/// <summary>
	/// The zoom animation of the double tap.
	/// </summary>
	private ValueAnimator? zoomAnimation;

	/// <summary>
	/// The texts found, in order.
	/// </summary>
	private IReadOnlyList<PdfTextMatch> searchResults = [];

	/// <summary>
	/// The text found shown now (from 0), or -1.
	/// </summary>
	private int searchCurrent = -1;

	/// <summary>
	/// The text of the page of the selection, or <see langword="null"/> without selection.
	/// </summary>
	private PdfPageText? selectionText;

	/// <summary>
	/// The characters selected.
	/// </summary>
	private PdfSelectionRange selection;

	/// <summary>
	/// The handle dragged: 0 none, 1 the start, 2 the end.
	/// </summary>
	private int draggedHandle;

	/// <summary>
	/// The menu of the system over the selection ("Copia", "Seleziona tutto"), or <see langword="null"/>.
	/// </summary>
	private ActionMode? selectionMenu;

	/// <summary>
	/// The page to show once the layout is known (from 0), or -1.
	/// </summary>
	private int pendingPage = -1;

	/// <summary>
	/// The page in the middle of the view, from 1; 0 without document.
	/// </summary>
	private int currentPage;

	/// <summary>
	/// Whether the fingers are pinching.
	/// </summary>
	private bool pinching;

	/// <summary>
	/// Whether the scroller is moving the view.
	/// </summary>
	private bool scrolling;

	/// <summary>
	/// Where the fingers of the pinch were, in pixels.
	/// </summary>
	private (float X, float Y) pinchFocus;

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
	/// The color under the pages.
	/// </summary>
	private Color pageColor = Color.White;

	/// <summary>
	/// What the pages fit at zoom 1.
	/// </summary>
	private PdfZoomMode zoomMode = PdfZoomMode.FitWidth;

	/// <summary>
	/// The direction of the pages.
	/// </summary>
	private PdfPageLayout pageLayout = PdfPageLayout.Vertical;

	/// <summary>
	/// How many pages side by side.
	/// </summary>
	private PdfPageSpread pageSpread = PdfPageSpread.Single;

	/// <summary>
	/// How the view moves from page to page.
	/// </summary>
	private PdfPageMode pageMode = PdfPageMode.Continuous;

	/// <summary>
	/// The spread the view stays within when only the current page is shown, or -1 for the one in the middle.
	/// </summary>
	private int confinedSpread = -1;

	/// <summary>
	/// Whether the colors of the pages are inverted.
	/// </summary>
	private bool nightMode;

	/// <summary>
	/// Whether the end of the last page was seen since the document was shown.
	/// </summary>
	private bool reachedEnd;

	/// <summary>
	/// The zoom told last.
	/// </summary>
	private double toldZoom = 1;

	/// <summary>
	/// The position to show once the layout is known, or <see langword="null"/>.
	/// </summary>
	private PdfViewPosition? pendingPosition;

	/// <summary>
	/// How far a finger touches an annotation, in units of the view.
	/// </summary>
	private const double FingerReach = 22;

	/// <summary>
	/// The radius of the handle of the annotation selected.
	/// </summary>
	private const float AnnotationHandleRadius = 7;

	/// <summary>
	/// Draws the annotations.
	/// </summary>
	private readonly PdfAnnotationPainter annotationPainter = new();

	/// <summary>
	/// The paint of the frame and of the handles of the annotation selected.
	/// </summary>
	private readonly Paint framePaint = new() { AntiAlias = true };

	/// <summary>
	/// What gives the annotations and takes the gestures on them; <see langword="null"/> when they are not shown.
	/// </summary>
	private PdfAnnotationEditor? editor;

	/// <summary>
	/// The page of the gesture on the annotations, from 0; -1 for none.
	/// </summary>
	private int annotatedPage = -1;

	/// <summary>
	/// Whether the finger on the view was annotating when the app stopped it.
	/// </summary>
	private bool droppedTouch;

	/// <summary>
	/// The first touch of the gesture on the annotations: given to the scrolling when a second finger comes.
	/// </summary>
	private MotionEvent? annotationDown;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfDocumentView"/> class.
	/// </summary>
	/// <param name="context">The context.</param>
	public PdfDocumentView(Context context)
		: base(context)
	{
		this.density = context.Resources?.DisplayMetrics?.Density ?? 1;
		this.scaleDetector = new ScaleGestureDetector(context, new ScaleListener(this));
		this.gestureDetector = new GestureDetector(context, new GestureListener(this));
		this.scroller = new OverScroller(context);
		this.pagePaint.Color = this.pageColor;
		this.ApplySearchColors();
		ImportantForAccessibility = ImportantForAccessibility.Yes;
		Focusable = true;
	}

	/// <summary>
	/// Raised when the page in the middle of the view changes (from 1).
	/// </summary>
	public event Action<int>? CurrentPageChanged;

	/// <summary>
	/// Raised by a single touch on a page (not the first of a double tap): the page (from 0) and the point, in points
	/// from its top left corner.
	/// </summary>
	public event Action<int, double, double>? PageTapped;

	/// <summary>
	/// Raised by a long press on a page: the page (from 0) and the point, in points from its top left corner.
	/// </summary>
	public event Action<int, double, double>? PageLongPressed;

	/// <summary>
	/// Raised when the zoom changes (1 for the pages fitted).
	/// </summary>
	public event Action<double>? ZoomChanged;

	/// <summary>
	/// Raised once per document, when the end of the last page is seen.
	/// </summary>
	public event System.Action? ReachedEnd;

	/// <summary>
	/// Raised when the text selected changes (empty: no selection).
	/// </summary>
	public event Action<string>? SelectionChanged;

	/// <summary>
	/// Gets or sets what the screen readers say for a page (from 1) and the pages.
	/// </summary>
	public Func<int, int, string>? DescribePage { get; set; }

	/// <summary>
	/// Gets the size of the view, in units of the view.
	/// </summary>
	private PdfSize ViewSize => new(Width / this.density, Height / this.density);

	/// <summary>
	/// Gets the arrangement of the pages.
	/// </summary>
	private PdfPageArrangement Arrangement => new(this.pageLayout, this.pageSpread, this.pageMode);

	/// <summary>
	/// Gets a value indicating whether the view settles on a spread: the pages turned one by one, at zoom 1 (zoomed in,
	/// the fingers move freely).
	/// </summary>
	private bool Snapping => this.Arrangement.Swipes && this.layout is { PageCount: > 0 } && this.viewport.Zoom <= 1.001
		&& (this.pageMode != PdfPageMode.SinglePage || this.SpreadFits(this.confinedSpread >= 0 ? this.confinedSpread : this.CurrentSpread(), 1));

	/// <summary>
	/// Gets a value indicating whether each spread is fitted to the width on its own: only the current page shown, with
	/// <see cref="PdfZoomMode.FitWidth"/>.
	/// </summary>
	private bool FitsEachSpread => this.Arrangement.IsSingle && this.zoomMode == PdfZoomMode.FitWidth;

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
	public void SetOptions(double pagePadding, double pageSpacing, double pageMaxWidth, double zoomMax, double zoomDoubleTap, Color color, PdfZoomMode mode)
		=> this.SetOptions(pagePadding, pageSpacing, pageMaxWidth, zoomMax, zoomDoubleTap, color, mode, this.Arrangement);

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
	/// <param name="arrangement">The direction of the pages, how many side by side, and whether they are turned one by one.</param>
	internal void SetOptions(double pagePadding, double pageSpacing, double pageMaxWidth, double zoomMax, double zoomDoubleTap, Color color, PdfZoomMode mode, PdfPageArrangement arrangement)
	{
		this.maxZoom = Math.Max(1, zoomMax);
		this.doubleTapZoom = Math.Clamp(zoomDoubleTap, 1, this.maxZoom);
		if (color != this.pageColor)
		{
			// The bitmaps are drawn on the color of the pages
			this.pageColor = color;
			this.pagePaint.Color = color;
			this.ReleaseDrawing();
			this.StartWorker();
		}

		if (mode != this.zoomMode || arrangement != this.Arrangement)
		{
			// Another fit or arrangement: the pages laid out again around the same point, then fitted (zoom 1) around the
			// middle; turned one by one, the view settles on the spread
			this.zoomMode = mode;
			(this.pageLayout, this.pageSpread, this.pageMode) = (arrangement.Layout, arrangement.Spread, arrangement.Mode);
			this.padding = pagePadding;
			this.spacing = pageSpacing;
			this.maxPageWidth = pageMaxWidth;
			this.RebuildLayout(keepPosition: true);
			PdfSize view = this.ViewSize;
			this.SetViewport(this.viewport.ZoomAt(1, view.Width / 2, view.Height / 2));
			if (this.Snapping)
			{
				this.SetViewport(this.SpreadViewport(this.CurrentSpread()));
			}
		}
		else if (pagePadding != this.padding || pageSpacing != this.spacing || pageMaxWidth != this.maxPageWidth)
		{
			this.padding = pagePadding;
			this.spacing = pageSpacing;
			this.maxPageWidth = pageMaxWidth;
			this.RebuildLayout(keepPosition: true);
		}
		else
		{
			this.SetViewport(this.viewport);
		}

		this.Invalidate();
		this.ScheduleRendering();
	}

	/// <summary>
	/// Sets the color of the selection: the handles with it, the text with a third of its opacity.
	/// </summary>
	/// <param name="color">The color.</param>
	public void SetSelectionColor(Color color)
	{
		this.handlePaint.Color = color;
		this.selectionPaint.Color = Color.Argb(color.A / 3, color.R, color.G, color.B);
		this.Invalidate();
	}

	/// <summary>
	/// Removes the selection and its menu.
	/// </summary>
	public void ClearSelection()
	{
		bool had = this.selectionText != null;
		this.selectionText = null;
		this.selection = default;
		this.draggedHandle = 0;
		ActionMode? menu = this.selectionMenu;
		this.selectionMenu = null;
		menu?.Finish();
		this.Invalidate();
		if (had)
		{
			this.SelectionChanged?.Invoke(string.Empty);
		}
	}

	/// <summary>
	/// Sets the colors of the texts found.
	/// </summary>
	/// <param name="highlight">The color of every text found.</param>
	/// <param name="current">The color of the text found shown now.</param>
	public void SetSearchColors(Color highlight, Color current)
	{
		this.searchColor = highlight;
		this.currentSearchColor = current;
		this.ApplySearchColors();
		this.Invalidate();
	}

	/// <summary>
	/// Sets the paints of the texts found from their colors and the night mode.
	/// </summary>
	private void ApplySearchColors()
	{
		ApplySearchColor(this.searchPaint, this.searchColor, this.nightMode);
		ApplySearchColor(this.currentSearchPaint, this.currentSearchColor, this.nightMode);
	}

	/// <summary>
	/// Sets a paint of the texts found as a highlighter, which colors the paper and not the text, whatever the opacity
	/// of the color: on the pages as they are the color, laid on white by its opacity, is multiplied with the page (the
	/// white paper takes the color, the dark text stays dark); on the inverted pages the color, darkened by its opacity,
	/// is blended by screen (the dark paper takes the color, the light text stays light).
	/// </summary>
	/// <param name="paint">The paint.</param>
	/// <param name="color">The color, as given.</param>
	/// <param name="night">Whether the colors of the pages are inverted.</param>
	private static void ApplySearchColor(Paint paint, Color color, bool night)
	{
		float alpha = color.A / 255f;
		if (night)
		{
			float strength = Math.Min(alpha, NightHighlightStrength);
			paint.Color = Color.Argb(255, (int)(color.R * strength), (int)(color.G * strength), (int)(color.B * strength));
			paint.SetXfermode(ScreenBlend);
		}
		else
		{
			paint.Color = Color.Argb(
				255,
				255 - (int)((255 - color.R) * alpha),
				255 - (int)((255 - color.G) * alpha),
				255 - (int)((255 - color.B) * alpha));
			paint.SetXfermode(MultiplyBlend);
		}
	}

	/// <summary>
	/// Shows a text found: centred in the view (the zoom stays), highlighted with the color of the current one.
	/// </summary>
	/// <param name="index">The text, from 0; -1 for none.</param>
	public void ShowSearchResult(int index)
	{
		this.searchCurrent = index >= 0 && index < this.searchResults.Count ? index : -1;
		this.Invalidate();
		if (this.searchCurrent < 0 || this.layout == null || this.document == null)
		{
			return;
		}

		PdfTextMatch match = this.searchResults[this.searchCurrent];
		if (match.Bounds.Count == 0)
		{
			return;
		}

		PdfRect target = this.ToContent(match.Page, match.Bounds[0]);
		PdfSize view = this.ViewSize;
		PdfViewport shown = this.viewport;
		PdfRect visible = shown.VisibleContent(view);

		PdfViewport next;
		if (this.Snapping)
		{
			// Turned one by one: the spread of the text, whole
			next = this.SpreadViewport(this.layout.SpreadOf(match.Page));
		}
		else
		{
			// Only the current page shown: the page of the text becomes the current one
			this.confinedSpread = this.layout.SpreadOf(match.Page);

			// Along the direction of the pages always in the middle; across only when out of the view
			double centreX = ((target.X + (target.Width / 2)) * shown.Zoom) - (view.Width / 2);
			double centreY = ((target.Y + (target.Height / 2)) * shown.Zoom) - (view.Height / 2);
			bool insideX = target.X >= visible.X && target.Right <= visible.Right;
			bool insideY = target.Y >= visible.Y && target.Bottom <= visible.Bottom;
			next = this.layout.IsVertical
				? shown with { OffsetX = insideX ? shown.OffsetX : centreX, OffsetY = centreY }
				: shown with { OffsetX = centreX, OffsetY = insideY ? shown.OffsetY : centreY };
		}

		this.ScrollTo(this.Clamp(next));
	}

	/// <summary>
	/// Gets a value indicating whether the end of the last page was seen since the document was shown.
	/// </summary>
	public bool HasReachedEnd => this.reachedEnd;

	/// <summary>
	/// Inverts the colors of the pages (night mode), or shows them as they are.
	/// </summary>
	/// <param name="inverted">Whether the colors are inverted.</param>
	public void SetNightMode(bool inverted)
	{
		if (inverted == this.nightMode)
		{
			return;
		}

		this.nightMode = inverted;
		ColorFilter? filter = inverted ? CreateInvertFilter() : null;
		this.bitmapPaint.SetColorFilter(filter);
		this.pagePaint.SetColorFilter(filter);
		this.ApplySearchColors();
		this.Invalidate();
	}

	/// <summary>
	/// Creates the filter that inverts the colors and keeps the transparency.
	/// </summary>
	/// <returns>The filter.</returns>
	public static ColorFilter CreateInvertFilter()
		=> new ColorMatrixColorFilter(new ColorMatrix(
		[
			-1, 0, 0, 0, 255,
			0, -1, 0, 0, 255,
			0, 0, -1, 0, 255,
			0, 0, 0, 1, 0,
		]));

	/// <summary>
	/// Zooms the view around its middle.
	/// </summary>
	/// <param name="zoom">The zoom, 1 for the pages fitted.</param>
	/// <param name="animated">Whether the zoom is animated.</param>
	public void ZoomTo(double zoom, bool animated)
	{
		if (this.layout == null)
		{
			return;
		}

		this.StopMoving();
		PdfSize view = this.ViewSize;
		PdfViewport target = this.Clamp(this.viewport.ZoomAt(Math.Clamp(zoom, 1, this.maxZoom), view.Width / 2, view.Height / 2));
		if (animated)
		{
			this.AnimateTo(target);
		}
		else
		{
			this.SetViewport(target);
			if (this.Snapping)
			{
				this.SetViewport(this.SpreadViewport(this.CurrentSpread()));
			}

			this.ScheduleRendering();
		}
	}

	/// <summary>
	/// Gives where the view is: the page at the top, its point at the top left corner of the view, the zoom.
	/// </summary>
	/// <returns>The position, or <see langword="null"/> before the layout.</returns>
	public PdfViewPosition? GetPosition()
	{
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return this.pendingPosition;
		}

		double zoom = this.viewport.Zoom;
		(int page, double x, double y) = this.layout.PointAt(this.viewport.OffsetX / zoom, this.viewport.OffsetY / zoom);
		return page < 0 ? null : new PdfViewPosition(page + 1, x, y, zoom);
	}

	/// <summary>
	/// Converts a point of the view (units of the view) to the page under it and the point on it.
	/// </summary>
	/// <param name="x">The horizontal coordinate in the view.</param>
	/// <param name="y">The vertical coordinate in the view.</param>
	/// <returns>The page (from 1) and the point, in points on the page as seen; <see langword="null"/> before the layout.</returns>
	public (int Page, double X, double Y)? ViewToPage(double x, double y)
	{
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return null;
		}

		double zoom = this.viewport.Zoom;
		double contentX = (x + this.viewport.OffsetX) / zoom;
		double contentY = (y + this.viewport.OffsetY) / zoom;
		// In the space between two spreads, the nearest page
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
	/// Converts a point of a page to the view, the inverse of <see cref="ViewToPage"/>.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="x">The horizontal coordinate on the page, in points.</param>
	/// <param name="y">The vertical coordinate on the page, in points.</param>
	/// <returns>The point of the view, in its units; <see langword="null"/> before the layout.</returns>
	public (double X, double Y)? PageToView(int page, double x, double y)
	{
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return null;
		}

		(double contentX, double contentY) = this.layout.ContentPoint(page - 1, x, y);
		return ((contentX * this.viewport.Zoom) - this.viewport.OffsetX, (contentY * this.viewport.Zoom) - this.viewport.OffsetY);
	}

	/// <summary>
	/// Shows a position: its point at the top left corner of the view (as far as the content allows), at its zoom.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <param name="animated">Whether the view moves there with an animation.</param>
	public void GoTo(PdfViewPosition position, bool animated)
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

		this.StopMoving();
		double zoom = Math.Clamp(position.Zoom, 1, this.maxZoom);
		(double x, double y) = this.layout.ContentPoint(position.Page - 1, position.X, position.Y);
		this.confinedSpread = this.layout.SpreadOf(position.Page - 1);
		PdfViewport target = this.Clamp(new PdfViewport(zoom, x * zoom, y * zoom));
		if (animated)
		{
			this.AnimateTo(target);
		}
		else
		{
			this.SetViewport(target);
			if (this.Snapping)
			{
				this.SetViewport(this.SpreadViewport(this.CurrentSpread()));
			}

			this.ScheduleRendering();
		}
	}

	/// <summary>
	/// Shows a page at the top of the view.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="animated">Whether the view scrolls to it.</param>
	public void GoToPage(int page, bool animated)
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

		this.StopMoving();
		PdfViewport target = this.Clamp(this.PageViewport(index));
		if (!animated || this.Arrangement.IsSingle)
		{
			// Only the current page shown: the new page at once, no pages passing by
			this.SetViewport(target);
			this.ScheduleRendering();
			return;
		}

		this.ScrollTo(target);
	}

	/// <summary>
	/// Moves the view with the scroller (fling and scroll to a page).
	/// </summary>
	public override void ComputeScroll()
	{
		base.ComputeScroll();
		if (!this.scrolling)
		{
			return;
		}

		if (this.scroller.ComputeScrollOffset())
		{
			this.SetViewport(new PdfViewport(this.viewport.Zoom, this.scroller.CurrX / this.density, this.scroller.CurrY / this.density));
			this.ScheduleRendering();
			this.PostInvalidateOnAnimation();
		}
		else
		{
			this.scrolling = false;
			this.ScheduleRendering();
		}
	}

	/// <summary>
	/// The touches: pinch, scrolling, fling and double tap. The parents do not take them (the view scrolls itself).
	/// </summary>
	/// <param name="e">The touch.</param>
	/// <returns><see langword="true"/>: the view handles the touches.</returns>
	public override bool OnTouchEvent(MotionEvent? e)
	{
		if (e == null || this.layout == null)
		{
			return base.OnTouchEvent(e);
		}

		if (this.OnAnnotationTouch(e))
		{
			return true;
		}

		if (e.ActionMasked == MotionEventActions.Down)
		{
			Parent?.RequestDisallowInterceptTouchEvent(true);
			this.draggedHandle = this.HandleAt(e.GetX(), e.GetY());
			if (this.draggedHandle != 0)
			{
				// The menu waits for the end of the drag
				ActionMode? menu = this.selectionMenu;
				this.selectionMenu = null;
				menu?.Finish();
				return true;
			}
		}

		if (this.draggedHandle != 0)
		{
			if (e.ActionMasked == MotionEventActions.Move)
			{
				this.DragHandle(e.GetX(), e.GetY());
			}
			else if (e.ActionMasked is MotionEventActions.Up or MotionEventActions.Cancel)
			{
				this.draggedHandle = 0;
				this.ShowSelectionMenu();
			}

			return true;
		}

		this.scaleDetector.OnTouchEvent(e);
		this.gestureDetector.OnTouchEvent(e);
		if (e.ActionMasked is MotionEventActions.Up or MotionEventActions.Cancel && !this.scrolling)
		{
			this.OnTouchesEnded();
		}

		return true;
	}

	/// <summary>
	/// The last finger left, and the view does not move: the pages settle and are drawn sharp.
	/// </summary>
	private void OnTouchesEnded()
	{
		// Turned one by one: a slow swipe settles on the spread nearest the middle (a fast one turned the page)
		if (this.Snapping && !this.pinching && this.zoomAnimation == null)
		{
			this.SettleOn(this.CurrentSpread());
		}

		this.ScheduleRendering();
	}

	/// <summary>
	/// TalkBack: the view scrolls, one page at a time.
	/// </summary>
	/// <param name="info">The information for the screen reader.</param>
	public override void OnInitializeAccessibilityNodeInfo(AccessibilityNodeInfo? info)
	{
		base.OnInitializeAccessibilityNodeInfo(info);
		if (info == null || this.document == null)
		{
			return;
		}

		info.ClassName = this.pageLayout == PdfPageLayout.Horizontal ? "android.widget.HorizontalScrollView" : "android.widget.ScrollView";
		info.Scrollable = this.document.PageCount > 1;
		if (this.CanStep(-1))
		{
			info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollBackward);
		}

		if (this.CanStep(1))
		{
			info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollForward);
		}
	}

	/// <summary>
	/// TalkBack: the next or the previous page.
	/// </summary>
	/// <param name="action">The action.</param>
	/// <param name="arguments">Its arguments.</param>
	/// <returns><see langword="true"/> when handled.</returns>
	public override bool PerformAccessibilityAction(global::Android.Views.Accessibility.Action action, Bundle? arguments)
	{
		switch (action)
		{
			case global::Android.Views.Accessibility.Action.ScrollForward when this.CanStep(1):
				this.GoToPage(this.StepPage(1), animated: false);
				return true;
			case global::Android.Views.Accessibility.Action.ScrollBackward when this.CanStep(-1):
				this.GoToPage(this.StepPage(-1), animated: false);
				return true;
			default:
				return base.PerformAccessibilityAction(action, arguments);
		}
	}

	/// <summary>
	/// Shows a document (the caller keeps it and closes it), or none.
	/// </summary>
	/// <param name="pdf">The document, or <see langword="null"/>.</param>
	internal void SetDocument(AndroidPdfDocument? pdf)
	{
		this.StopMoving();
		this.DropAnnotationTouch();
		this.ReleaseDrawing();
		this.document = pdf;
		this.SetSearchResults(null);
		this.viewport = PdfViewport.Start;
		this.pendingPage = -1;
		this.pendingPosition = null;
		this.confinedSpread = -1;
		this.reachedEnd = false;
		this.toldZoom = 1;
		this.currentPage = 0;
		this.layout = null;
		this.StartWorker();
		this.RebuildLayout(keepPosition: false);
		this.Invalidate();

		// The view may already have its size: no new size will ask the first bitmaps
		this.ScheduleRendering();
	}

	/// <summary>
	/// Shows the texts found by a search (highlighted), or none.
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

		this.Invalidate();
	}

	/// <summary>
	/// Selects a part of the text of a page (a word after a long press; "Seleziona tutto"), with the menu of the system.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <param name="range">The characters.</param>
	internal void SetSelection(PdfPageText page, PdfSelectionRange range)
	{
		if (range.Length <= 0)
		{
			return;
		}

		this.selectionText = page;
		this.selection = range;
		this.Invalidate();
		this.ShowSelectionMenu();
		this.SelectionChanged?.Invoke(PdfTextSelection.TextOf(page, range));
	}

	/// <summary>
	/// Shows the annotations of an editor and gives it the gestures, or hides them.
	/// </summary>
	/// <param name="next">The editor, or <see langword="null"/>.</param>
	internal void SetEditor(PdfAnnotationEditor? next)
	{
		if (!ReferenceEquals(this.editor, next))
		{
			this.DropAnnotationTouch();
			if (this.editor != null)
			{
				this.editor.Changed -= this.Invalidate;
			}

			this.editor = next;
			if (next != null)
			{
				next.Changed += this.Invalidate;
			}
		}

		this.Invalidate();
	}

	/// <summary>
	/// Gives how far a finger touches on a page.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The distance, in points of the page.</returns>
	internal double ReachOn(int page)
	{
		double scale = (this.layout?.PageScale(page) ?? 0) * this.viewport.Zoom;
		return scale > 0 ? FingerReach / scale : FingerReach;
	}

	/// <summary>
	/// Gives the text selected.
	/// </summary>
	/// <returns>Its page, from 0, and one area for each line; <see langword="null"/> without selection.</returns>
	internal (int Page, List<PdfRect> Lines)? GetSelection()
		=> this.selectionText == null || this.selection.Length <= 0 ? null : (this.selectionText.Page, PdfTextSearch.LineBounds(this.selectionText, this.selection.Start, this.selection.Length));

	/// <summary>
	/// A new size (rotation, split screen): the layout is made again, the same page in the middle.
	/// </summary>
	/// <param name="w">The new width.</param>
	/// <param name="h">The new height.</param>
	/// <param name="oldw">The old width.</param>
	/// <param name="oldh">The old height.</param>
	protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
	{
		base.OnSizeChanged(w, h, oldw, oldh);

		// Also without layout: a first size without height (a row that opens later) builds none
		bool heightMatters = this.zoomMode == PdfZoomMode.FitPage || this.Arrangement.IsPaged || this.pageLayout == PdfPageLayout.Horizontal;
		if (w != oldw || this.layout == null || (heightMatters && h != oldh))
		{
			// The point kept is the middle of the view as it was, before the new size
			this.RebuildLayout(keepPosition: true, oldw > 0 && oldh > 0 ? new PdfSize(oldw / this.density, oldh / this.density) : null);
			if (this.Snapping)
			{
				this.SetViewport(this.SpreadViewport(this.CurrentSpread()));
			}
		}
		else
		{
			this.SetViewport(this.viewport);
		}

		this.ScheduleRendering();
	}

	/// <summary>
	/// Draws the pages in the view: the color of the page, the whole page, the tiles of the zoom over it.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	protected override void OnDraw(Canvas canvas)
	{
		base.OnDraw(canvas);
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return;
		}

		// Within the view: the layouts of MAUI do not clip their children, and the pages would cover the views around
		canvas.ClipRect(0, 0, Width, Height);

		PdfRect visible = this.viewport.VisibleContent(this.ViewSize);
		(int first, int last) = this.layout.PagesIn(visible);
		for (int page = first; page >= 0 && page <= last; page++)
		{
			RectF bounds = this.PageInPixels(page);
			canvas.DrawRect(bounds, this.pagePaint);
			Bitmap? whole = this.wholePages.Get(PdfBitmapKey.WholePage(page));
			if (whole != null)
			{
				canvas.DrawBitmap(whole, null, bounds, this.bitmapPaint);
			}

			this.DrawTiles(canvas, page, bounds);
			this.DrawAnnotations(canvas, page, bounds);
			this.DrawSearchResults(canvas, page, bounds);
		}

		this.DrawSelection(canvas);
		this.DrawSelectedAnnotation(canvas);
	}

	/// <summary>
	/// Stops the animations when the view leaves the window.
	/// </summary>
	protected override void OnDetachedFromWindow()
	{
		this.StopMoving();
		base.OnDetachedFromWindow();
	}

	/// <summary>
	/// Releases the bitmaps and the worker (the document is closed by its owner).
	/// </summary>
	/// <remarks>The paints of the search are released with the others.</remarks>
	/// <param name="disposing">Whether called by <see cref="IDisposable.Dispose"/>.</param>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			this.StopMoving();
			this.ReleaseDrawing();
			this.pagePaint.Dispose();
			this.bitmapPaint.Dispose();
			this.searchPaint.Dispose();
			this.currentSearchPaint.Dispose();
			this.selectionPaint.Dispose();
			this.handlePaint.Dispose();
			this.annotationPainter.Dispose();
			this.framePaint.Dispose();
			this.annotationDown?.Recycle();
			this.annotationDown = null;
		}

		base.Dispose(disposing);
	}

	/// <summary>
	/// Converts units of the view to pixels.
	/// </summary>
	/// <param name="units">The units.</param>
	/// <returns>The pixels.</returns>
	private int Pixels(double units) => (int)Math.Round(units * this.density);

	/// <summary>
	/// Draws the tiles of a page kept, the ones of the zoom nearest to the current one last.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	/// <param name="page">The page, from 0.</param>
	/// <param name="bounds">The page in the view, in pixels.</param>
	private void DrawTiles(Canvas canvas, int page, RectF bounds)
	{
		float width = bounds.Width();
		foreach (PdfBitmapKey key in this.tiles.Keys.Where(key => key.Page == page).OrderByDescending(key => Math.Abs(key.Level - width)).ToList())
		{
			Bitmap? tile = this.tiles.Get(key);
			if (tile == null)
			{
				continue;
			}

			float factor = width / key.Level;
			float left = bounds.Left + (key.Column * TileSize * factor);
			float top = bounds.Top + (key.Row * TileSize * factor);
			using var target = new RectF(left, top, left + (tile.Width * factor), top + (tile.Height * factor));
			canvas.DrawBitmap(tile, null, target, this.bitmapPaint);
		}
	}

	/// <summary>
	/// Draws the texts found on a page, the current one with its color.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	/// <param name="page">The page, from 0.</param>
	/// <param name="bounds">The page in the view, in pixels.</param>
	private void DrawSearchResults(Canvas canvas, int page, RectF bounds)
	{
		if (!this.searchByPage.TryGetValue(page, out List<PdfTextMatch>? matches) || this.document == null)
		{
			return;
		}

		double points = this.document.PageSizes[page].Width;
		if (points <= 0)
		{
			return;
		}

		float scale = (float)(bounds.Width() / points);
		PdfTextMatch? current = this.searchCurrent >= 0 ? this.searchResults[this.searchCurrent] : null;
		foreach (PdfTextMatch match in matches)
		{
			Paint paint = ReferenceEquals(match, current) ? this.currentSearchPaint : this.searchPaint;
			foreach (PdfRect rect in match.Bounds)
			{
				using var target = new RectF(
					bounds.Left + (float)(rect.X * scale),
					bounds.Top + (float)(rect.Y * scale),
					bounds.Left + (float)(rect.Right * scale),
					bounds.Top + (float)(rect.Bottom * scale));
				canvas.DrawRoundRect(target, 2 * this.density, 2 * this.density, paint);
			}
		}
	}

	/// <summary>
	/// Gives a touch to the annotations: one finger annotates, or drags the annotation selected; the second one stops it,
	/// and the two scroll and zoom.
	/// </summary>
	/// <param name="e">The touch.</param>
	/// <returns><see langword="true"/> when the touch is of the annotations.</returns>
	private bool OnAnnotationTouch(MotionEvent e)
	{
		if (this.droppedTouch)
		{
			// What is left of a gesture the app stopped: nobody saw its start
			this.droppedTouch = e.ActionMasked is not (MotionEventActions.Up or MotionEventActions.Cancel or MotionEventActions.Down);
			if (e.ActionMasked != MotionEventActions.Down)
			{
				return true;
			}
		}

		if (this.editor is not { } used)
		{
			return false;
		}

		if (e.ActionMasked == MotionEventActions.Down)
		{
			this.EndAnnotationGesture();
			if ((e.ButtonState & MotionEventButtonState.Secondary) != 0 || this.draggedHandle != 0 || this.HandleAt(e.GetX(), e.GetY()) != 0 || this.PointOnPage(e.GetX(), e.GetY()) is not { } point
				|| !used.Begin(point.Page + 1, new(point.X, point.Y), this.ReachOn(point.Page)))
			{
				return false;
			}

			Parent?.RequestDisallowInterceptTouchEvent(true);
			this.StopMoving();
			this.annotatedPage = point.Page;
			this.annotationDown = MotionEvent.Obtain(e);
			return true;
		}

		if (this.annotatedPage < 0)
		{
			return false;
		}

		switch (e.ActionMasked)
		{
			case MotionEventActions.Move:
				// Also the points between two frames: the line follows a fast finger
				var points = new List<Microsoft.Maui.Graphics.Point>(e.HistorySize + 1);
				for (int i = 0; i < e.HistorySize; i++)
				{
					points.Add(this.PointOfAnnotation(e.GetHistoricalX(i), e.GetHistoricalY(i)));
				}

				points.Add(this.PointOfAnnotation(e.GetX(), e.GetY()));
				used.MoveThrough(points);
				return true;
			case MotionEventActions.Up:
				used.Move(this.PointOfAnnotation(e.GetX(), e.GetY()));
				if (this.annotatedPage >= 0)
				{
					this.annotatedPage = -1;
					this.EndAnnotationGesture();
					used.End();
				}

				this.OnTouchesEnded();
				return true;
			case MotionEventActions.PointerDown:
				// The first finger given to the detectors before the second one, as if it had always been theirs
				MotionEvent? down = this.annotationDown;
				this.annotationDown = null;
				this.EndAnnotationGesture();
				if (down != null)
				{
					this.scaleDetector.OnTouchEvent(down);
					this.gestureDetector.OnTouchEvent(down);
					down.Recycle();
				}

				return false;
			default:
				this.EndAnnotationGesture();
				if (e.ActionMasked == MotionEventActions.Cancel)
				{
					this.OnTouchesEnded();
				}

				return true;
		}
	}

	/// <summary>
	/// Gives a point of the finger on the page of the gesture.
	/// </summary>
	/// <param name="x">The point, in pixels from the left of the view.</param>
	/// <param name="y">The point, in pixels from the top of the view.</param>
	/// <returns>The point on the page.</returns>
	private Microsoft.Maui.Graphics.Point PointOfAnnotation(float x, float y)
	{
		(double pointX, double pointY) = this.PointOn(this.annotatedPage, x, y);
		return new(pointX, pointY);
	}

	/// <summary>
	/// Stops the gesture on the annotations while the finger is still on the view: another document, or another mode.
	/// </summary>
	private void DropAnnotationTouch()
	{
		this.droppedTouch |= this.annotatedPage >= 0;
		this.EndAnnotationGesture();
	}

	/// <summary>
	/// Forgets the gesture on the annotations; the one still in progress is dropped.
	/// </summary>
	private void EndAnnotationGesture()
	{
		if (this.annotatedPage >= 0)
		{
			this.annotatedPage = -1;
			this.editor?.Cancel();
		}

		this.annotationDown?.Recycle();
		this.annotationDown = null;
	}

	/// <summary>
	/// Draws the annotations of a page.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	/// <param name="page">The page, from 0.</param>
	/// <param name="bounds">The page in the view, in pixels.</param>
	private void DrawAnnotations(Canvas canvas, int page, RectF bounds)
	{
		double points = this.document?.PageSizes[page].Width ?? 0;
		if (this.editor == null || points <= 0)
		{
			return;
		}

		int saved = canvas.Save();
		canvas.ClipRect(bounds);
		this.annotationPainter.Draw(canvas, this.editor.ShownOn(page + 1), bounds.Left, bounds.Top, (float)(bounds.Width() / points), Width, Height, this.nightMode);
		canvas.RestoreToCount(saved);
	}

	/// <summary>
	/// Draws the frame and the handles of the annotation selected, with the color of the selection.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	private void DrawSelectedAnnotation(Canvas canvas)
	{
		if (this.editor?.Selected is not { } selected || this.document == null || selected.Page > this.document.PageCount)
		{
			return;
		}

		Microsoft.Maui.Graphics.Rect area = PdfAnnotationArt.Of(selected).Bounds;
		RectF frame = this.PageRectInPixels(selected.Page - 1, new(area.X, area.Y, area.Width, area.Height));
		float margin = 3 * this.density;
		frame.Inset(-margin, -margin);
		this.framePaint.SetStyle(Paint.Style.Stroke);
		this.framePaint.StrokeWidth = 1.5f * this.density;
		this.framePaint.Color = this.handlePaint.Color;
		canvas.DrawRoundRect(frame, margin, margin, this.framePaint);
		foreach (Microsoft.Maui.Graphics.Point handle in PdfAnnotationEditor.HandlesOf(selected))
		{
			RectF point = this.PageRectInPixels(selected.Page - 1, new(handle.X, handle.Y, 0, 0));
			this.framePaint.SetStyle(Paint.Style.Fill);
			this.framePaint.Color = Color.White;
			canvas.DrawCircle(point.Left, point.Top, AnnotationHandleRadius * this.density, this.framePaint);
			this.framePaint.Color = this.handlePaint.Color;
			canvas.DrawCircle(point.Left, point.Top, (AnnotationHandleRadius - 2) * this.density, this.framePaint);
		}
	}

	/// <summary>
	/// Converts a rectangle of a page (points from its top left corner) to the content at zoom 1.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="rect">The rectangle on the page.</param>
	/// <returns>The rectangle in the content.</returns>
	private PdfRect ToContent(int page, PdfRect rect)
	{
		PdfRect bounds = this.layout!.PageBounds(page);
		double points = this.document!.PageSizes[page].Width;
		double scale = points > 0 ? bounds.Width / points : 0;
		return new(bounds.X + (rect.X * scale), bounds.Y + (rect.Y * scale), rect.Width * scale, rect.Height * scale);
	}

	/// <summary>
	/// Gives a page in the view, in pixels.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The rectangle.</returns>
	private RectF PageInPixels(int page)
	{
		PdfRect view = this.viewport.ToView(this.layout!.PageBounds(page));
		return new RectF((float)(view.X * this.density), (float)(view.Y * this.density), (float)(view.Right * this.density), (float)(view.Bottom * this.density));
	}

	/// <summary>
	/// Asks the worker the bitmaps missing for the view: the whole visible pages, their tiles when zoomed past their
	/// resolution (not during a pinch or an animation), then the whole pages before and after.
	/// </summary>
	private void ScheduleRendering()
	{
		if (this.worker == null || this.document == null || this.layout == null || this.layout.PageCount == 0 || Width == 0)
		{
			return;
		}

		PdfRect visible = this.viewport.VisibleContent(this.ViewSize);
		(int first, int last) = this.layout.PagesIn(visible);
		if (first < 0)
		{
			this.worker.Request([]);
			return;
		}

		var jobs = new List<PdfRenderJob>();
		for (int page = first; page <= last; page++)
		{
			this.AddWholePage(jobs, page);
		}

		bool moving = this.pinching || this.zoomAnimation != null || this.scrolling;
		if (!moving)
		{
			var view = new PdfRect(0, 0, Width, Height);
			for (int page = first; page <= last; page++)
			{
				this.AddTiles(jobs, page, view);
			}
		}

		this.AddWholePage(jobs, first - 1);
		this.AddWholePage(jobs, last + 1);
		this.worker.Request(jobs);
	}

	/// <summary>
	/// Adds a whole page, when missing.
	/// </summary>
	/// <param name="jobs">The list.</param>
	/// <param name="page">The page, from 0 (ignored when out of the document).</param>
	private void AddWholePage(List<PdfRenderJob> jobs, int page)
	{
		if (page < 0 || page >= this.layout!.PageCount || this.wholePages.Contains(PdfBitmapKey.WholePage(page)))
		{
			return;
		}

		(int width, int height, double scale) = this.WholePageSize(page);
		if (width > 0 && height > 0)
		{
			jobs.Add(new(PdfBitmapKey.WholePage(page), width, height, scale, 0, 0));
		}
	}

	/// <summary>
	/// Adds the tiles of a page in the view, when it is zoomed past the resolution of its whole bitmap.
	/// </summary>
	/// <param name="jobs">The list.</param>
	/// <param name="page">The page, from 0.</param>
	/// <param name="view">The view, in pixels.</param>
	private void AddTiles(List<PdfRenderJob> jobs, int page, PdfRect view)
	{
		RectF bounds = this.PageInPixels(page);
		int level = (int)Math.Round(bounds.Width());
		(int wholeWidth, _, _) = this.WholePageSize(page);
		double points = this.document!.PageSizes[page].Width;
		if (level <= wholeWidth * 1.05 || points <= 0)
		{
			return;
		}

		double scale = level / points;
		var inView = new PdfRect(bounds.Left, bounds.Top, level, bounds.Height());
		foreach (PdfTile tile in PdfTiling.Visible(page, inView, view, TileSize))
		{
			var key = new PdfBitmapKey(page, level, tile.Column, tile.Row);
			int width = (int)Math.Ceiling(tile.Bounds.Width);
			int height = (int)Math.Ceiling(tile.Bounds.Height);
			if (!this.tiles.Contains(key) && width > 0 && height > 0)
			{
				jobs.Add(new(key, width, height, scale, tile.Bounds.X, tile.Bounds.Y));
			}
		}
	}

	/// <summary>
	/// Gives the size of the whole bitmap of a page: the page at zoom 1 on the screen, smaller when too large.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The width and the height in pixels, and the pixels for one point.</returns>
	private (int Width, int Height, double Scale) WholePageSize(int page)
	{
		PdfRect bounds = this.layout!.PageBounds(page);
		double width = bounds.Width * this.density;
		double height = bounds.Height * this.density;
		double pixels = width * height;
		if (pixels > MaxWholePagePixels)
		{
			double shrink = Math.Sqrt(MaxWholePagePixels / pixels);
			width *= shrink;
			height *= shrink;
		}

		double points = this.document!.PageSizes[page].Width;
		int w = (int)Math.Round(width);
		return (w, (int)Math.Round(height), points > 0 ? w / points : 0);
	}

	/// <summary>
	/// Makes the layout for the width of the view; with <paramref name="keepPosition"/> the same point of the content
	/// stays in the middle of the view. The bitmaps of the old layout are released.
	/// </summary>
	/// <param name="keepPosition">Whether the position is kept.</param>
	/// <param name="before">The size of the view the position was seen in, when it changed; the current one otherwise.</param>
	private void RebuildLayout(bool keepPosition, PdfSize? before = null)
	{
		if (this.document == null || Width == 0 || Height == 0)
		{
			this.layout = null;
			return;
		}

		// A scroll or a zoom in progress would go on to a point of the old layout
		this.StopMoving();

		// The point in the middle, as a page and a part of it (both ways: the direction may change)
		(int Page, double PartX, double PartY)? anchor = null;
		PdfSize view = this.ViewSize;
		if (keepPosition && this.layout is { PageCount: > 0 } old)
		{
			PdfSize seen = before ?? view;
			double middleX = (this.viewport.OffsetX + (seen.Width / 2)) / this.viewport.Zoom;
			double middleY = (this.viewport.OffsetY + (seen.Height / 2)) / this.viewport.Zoom;
			int page = old.PageAt(middleX, middleY);
			PdfRect bounds = old.PageBounds(page);
			anchor = (page, bounds.Width > 0 ? (middleX - bounds.X) / bounds.Width : 0, bounds.Height > 0 ? (middleY - bounds.Y) / bounds.Height : 0);
		}

		this.wholePages.Clear();
		this.tiles.Clear();
		this.layout = this.CreateLayout(view);
		if (anchor is { } kept)
		{
			PdfRect bounds = this.layout.PageBounds(kept.Page);
			double zoom = this.viewport.Zoom;
			this.confinedSpread = this.layout.SpreadOf(kept.Page);
			this.SetViewport(this.viewport with
			{
				OffsetX = ((bounds.X + (kept.PartX * bounds.Width)) * zoom) - (view.Width / 2),
				OffsetY = ((bounds.Y + (kept.PartY * bounds.Height)) * zoom) - (view.Height / 2),
			});
		}
		else
		{
			this.SetViewport(this.viewport);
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

		this.Invalidate();
	}

	/// <summary>
	/// Keeps a viewport within the zoom and the content.
	/// </summary>
	/// <param name="next">The viewport.</param>
	/// <returns>The viewport within the limits.</returns>
	private PdfViewport Clamp(PdfViewport next)
	{
		if (this.layout == null)
		{
			return next;
		}

		PdfSize view = this.ViewSize;
		return this.Confine(next.Clamped(new PdfSize(this.layout.ContentWidth, this.layout.ContentHeight), view, 1, this.maxZoom), view);
	}

	/// <summary>
	/// Keeps a viewport within the current page when only it is shown: always without swipes, when zoomed in with them
	/// (at zoom 1 the finger moves the page, and the view settles on the next one).
	/// </summary>
	/// <param name="next">The viewport, clamped to the content.</param>
	/// <param name="view">The size of the view.</param>
	/// <returns>The viewport within the place of the current spread.</returns>
	private PdfViewport Confine(PdfViewport next, PdfSize view)
	{
		if (!this.Arrangement.IsSingle || this.layout is not { IsPaged: true, SpreadCount: > 0 } laid)
		{
			return next;
		}

		bool vertical = laid.IsVertical;
		double length = vertical ? view.Height : view.Width;
		if (this.confinedSpread < 0 || this.confinedSpread >= laid.SpreadCount)
		{
			// The spread in the middle, from now on
			double middle = ((vertical ? next.OffsetY : next.OffsetX) + (length / 2)) / next.Zoom;
			this.confinedSpread = laid.NearestSpread(middle);
		}

		// With swipes, a page seen whole at zoom 1 moves with the finger (the view settles on the next one)
		(double min, double max) = laid.OffsetsWithin(this.confinedSpread, length, next.Zoom);
		bool free = this.pageMode == PdfPageMode.SinglePage && next.Zoom <= 1.001 && max - min < 0.5;
		if (free)
		{
			return next;
		}

		return vertical
			? next with { OffsetY = Math.Clamp(next.OffsetY, min, max) }
			: next with { OffsetX = Math.Clamp(next.OffsetX, min, max) };
	}

	/// <summary>
	/// Shows a viewport (clamped) and tells the page in the middle when it changes.
	/// </summary>
	/// <param name="next">The viewport.</param>
	private void SetViewport(PdfViewport next)
	{
		this.viewport = this.Clamp(next);
		this.Invalidate();
		this.selectionMenu?.InvalidateContentRect();
		if (this.layout == null || this.layout.PageCount == 0)
		{
			return;
		}

		if (Math.Abs(this.viewport.Zoom - this.toldZoom) > 0.0005)
		{
			this.toldZoom = this.viewport.Zoom;
			this.ZoomChanged?.Invoke(this.viewport.Zoom);
		}

		PdfSize view = this.ViewSize;
		if (!this.reachedEnd && this.layout.IsEndVisible(this.viewport.VisibleContent(view)))
		{
			this.reachedEnd = true;
			this.ReachedEnd?.Invoke();
		}

		double middleX = (this.viewport.OffsetX + (view.Width / 2)) / this.viewport.Zoom;
		double middleY = (this.viewport.OffsetY + (view.Height / 2)) / this.viewport.Zoom;
		int page = this.CurrentPageAt(middleX, middleY, this.viewport.VisibleContent(view)) + 1;
		if (page == this.currentPage)
		{
			return;
		}

		this.currentPage = page;
		ContentDescription = this.DescribePage?.Invoke(page, this.layout.PageCount);
		this.CurrentPageChanged?.Invoke(page);
	}

	/// <summary>
	/// Gives the page in the middle of the view: the first page of its spread when the spread is seen whole (two pages at
	/// zoom 1), otherwise the page under the middle.
	/// </summary>
	/// <param name="middleX">The middle of the view in the content, at zoom 1.</param>
	/// <param name="middleY">The middle of the view in the content, at zoom 1.</param>
	/// <param name="visible">The part of the content in view, at zoom 1.</param>
	/// <returns>The page, from 0.</returns>
	private int CurrentPageAt(double middleX, double middleY, PdfRect visible)
	{
		int page = this.layout!.PageAt(middleX, middleY);
		PdfRect spread = this.layout.SpreadBounds(this.layout.SpreadOf(page));
		bool whole = spread.X >= visible.X - 0.5 && spread.Right <= visible.Right + 0.5;
		return whole ? this.layout.SpreadPages(this.layout.SpreadOf(page)).First : page;
	}

	/// <summary>
	/// Moves the view by the fingers.
	/// </summary>
	/// <param name="dx">The move to the right, in pixels.</param>
	/// <param name="dy">The move down, in pixels.</param>
	private void ScrollByPixels(float dx, float dy)
	{
		this.SetViewport(this.viewport.ScrollBy(dx / this.density, dy / this.density));
		this.ScheduleRendering();
	}

	/// <summary>
	/// Starts a fling.
	/// </summary>
	/// <param name="velocityX">The speed to the right, in pixels per second.</param>
	/// <param name="velocityY">The speed down, in pixels per second.</param>
	private void Fling(float velocityX, float velocityY)
	{
		if (this.layout == null)
		{
			return;
		}

		if (this.pageMode == PdfPageMode.SinglePage && !this.Snapping && this.TurnAtEdge(this.layout.IsVertical ? velocityY : velocityX))
		{
			return;
		}

		if (this.Snapping)
		{
			// Turned one by one: a fast swipe turns to the spread after (or before) the view, a slow one settles on the
			// nearest
			float speed = (this.layout.IsVertical ? velocityY : velocityX) / this.density;
			this.SettleOn(Math.Abs(speed) >= TurnVelocity ? this.TurnTarget(forward: speed < 0) : this.CurrentSpread());
			return;
		}

		int startX = this.Pixels(this.viewport.OffsetX);
		int startY = this.Pixels(this.viewport.OffsetY);
		int maxX = Math.Max(startX, this.Pixels(this.layout.ContentWidth * this.viewport.Zoom) - Width);
		int maxY = Math.Max(startY, this.Pixels(this.layout.ContentHeight * this.viewport.Zoom) - Height);
		int minX = Math.Min(startX, 0);
		int minY = Math.Min(startY, 0);
		this.scroller.Fling(startX, startY, (int)-velocityX, (int)-velocityY, minX, maxX, minY, maxY);
		this.scrolling = true;
		this.PostInvalidateOnAnimation();
	}

	/// <summary>
	/// A single touch: the page and the point under the finger, when there is a page.
	/// </summary>
	/// <param name="x">The point, in pixels from the left of the view.</param>
	/// <param name="y">The point, in pixels from the top of the view.</param>
	private void OnSingleTap(float x, float y)
	{
		// A touch out of the selection removes it
		if (this.selectionText != null)
		{
			this.ClearSelection();
			return;
		}

		if (this.PointOnPage(x, y) is { } point)
		{
			this.PageTapped?.Invoke(point.Page, point.X, point.Y);
		}
	}

	/// <summary>
	/// A long press: the page and the point under the finger, when there is a page (the word there is selected).
	/// </summary>
	/// <param name="x">The point, in pixels from the left of the view.</param>
	/// <param name="y">The point, in pixels from the top of the view.</param>
	private void OnLongPress(float x, float y)
	{
		if (this.PointOnPage(x, y) is { } point)
		{
			this.PageLongPressed?.Invoke(point.Page, point.X, point.Y);
		}
	}

	/// <summary>
	/// Finds the page under a point of the view and the point on it.
	/// </summary>
	/// <param name="x">The point, in pixels from the left of the view.</param>
	/// <param name="y">The point, in pixels from the top of the view.</param>
	/// <returns>The page (from 0) and the point in points from its top left corner, or <see langword="null"/> out of the
	/// pages.</returns>
	private (int Page, double X, double Y)? PointOnPage(float x, float y)
	{
		if (this.layout == null || this.document == null || this.layout.PageCount == 0)
		{
			return null;
		}

		double contentX = ((x / this.density) + this.viewport.OffsetX) / this.viewport.Zoom;
		double contentY = ((y / this.density) + this.viewport.OffsetY) / this.viewport.Zoom;
		int page = this.layout.PageAt(contentX, contentY);
		(double pointX, double pointY) = this.PointOn(page, x, y);
		PdfSize size = this.document.PageSizes[page];
		return pointX < 0 || pointY < 0 || pointX > size.Width || pointY > size.Height ? null : (page, pointX, pointY);
	}

	/// <summary>
	/// Converts a point of the view to a page, also out of it.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="x">The point, in pixels from the left of the view.</param>
	/// <param name="y">The point, in pixels from the top of the view.</param>
	/// <returns>The point, in points from the top left corner of the page.</returns>
	private (double X, double Y) PointOn(int page, float x, float y)
	{
		double contentX = ((x / this.density) + this.viewport.OffsetX) / this.viewport.Zoom;
		double contentY = ((y / this.density) + this.viewport.OffsetY) / this.viewport.Zoom;
		PdfRect bounds = this.layout!.PageBounds(page);
		double points = this.document!.PageSizes[page].Width;
		double scale = points > 0 ? bounds.Width / points : 1;
		return ((contentX - bounds.X) / scale, (contentY - bounds.Y) / scale);
	}

	/// <summary>
	/// Draws the selection: the text with the color of the selection, the two handles under its ends.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	private void DrawSelection(Canvas canvas)
	{
		if (this.selectionText == null || this.layout == null || this.selection.Length <= 0)
		{
			return;
		}

		List<PdfRect> lines = PdfTextSearch.LineBounds(this.selectionText, this.selection.Start, this.selection.Length);
		foreach (PdfRect line in lines)
		{
			canvas.DrawRect(this.PageRectInPixels(this.selectionText.Page, line), this.selectionPaint);
		}

		if (this.HandlePoints() is { } handles)
		{
			this.DrawHandle(canvas, handles.Start);
			this.DrawHandle(canvas, handles.End);
		}
	}

	/// <summary>
	/// Draws a handle: a line down from the text and a round part under it.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	/// <param name="point">The bottom of the text at the end of the selection, in pixels.</param>
	private void DrawHandle(Canvas canvas, (float X, float Y) point)
	{
		float gap = HandleGap * this.density;
		float radius = HandleRadius * this.density;
		canvas.DrawLine(point.X, point.Y - (2 * this.density), point.X, point.Y + gap, this.handlePaint);
		canvas.DrawCircle(point.X, point.Y + gap + radius, radius, this.handlePaint);
	}

	/// <summary>
	/// Gives the points of the handles: the bottom left corner of the first character and the bottom right corner of
	/// the last one, in pixels.
	/// </summary>
	/// <returns>The points, or <see langword="null"/> without selection.</returns>
	private ((float X, float Y) Start, (float X, float Y) End)? HandlePoints()
	{
		if (this.selectionText == null || this.layout == null)
		{
			return null;
		}

		List<PdfRect> lines = PdfTextSearch.LineBounds(this.selectionText, this.selection.Start, this.selection.Length);
		if (lines.Count == 0)
		{
			return null;
		}

		RectF first = this.PageRectInPixels(this.selectionText.Page, lines[0]);
		RectF last = this.PageRectInPixels(this.selectionText.Page, lines[^1]);
		return ((first.Left, first.Bottom), (last.Right, last.Bottom));
	}

	/// <summary>
	/// Finds the handle under a finger.
	/// </summary>
	/// <param name="x">The finger, in pixels from the left of the view.</param>
	/// <param name="y">The finger, in pixels from the top of the view.</param>
	/// <returns>1 for the start handle, 2 for the end one, 0 for none.</returns>
	private int HandleAt(float x, float y)
	{
		if (this.HandlePoints() is not { } handles)
		{
			return 0;
		}

		float offset = (HandleGap + HandleRadius) * this.density;
		float reach = HandleTouch * this.density;
		static float Distance(float x1, float y1, float x2, float y2) => MathF.Sqrt(((x1 - x2) * (x1 - x2)) + ((y1 - y2) * (y1 - y2)));
		float start = Distance(x, y, handles.Start.X, handles.Start.Y + offset);
		float end = Distance(x, y, handles.End.X, handles.End.Y + offset);
		return Math.Min(start, end) > reach ? 0 : start <= end ? 1 : 2;
	}

	/// <summary>
	/// Moves the dragged handle to the character above the finger (the finger holds the round part, under the text); a
	/// handle that crosses the other one becomes the other end.
	/// </summary>
	/// <param name="x">The finger, in pixels from the left of the view.</param>
	/// <param name="y">The finger, in pixels from the top of the view.</param>
	private void DragHandle(float x, float y)
	{
		if (this.selectionText == null || this.layout == null)
		{
			return;
		}

		float above = (HandleGap + HandleRadius + 6) * this.density;
		(double pointX, double pointY) = this.PointOn(this.selectionText.Page, x, y - above);
		int index = PdfTextSelection.HitTest(this.selectionText, pointX, pointY, nearest: true);
		if (index < 0)
		{
			return;
		}

		bool movingStart = this.draggedHandle == 1;
		int anchor = movingStart ? this.selection.End - 1 : this.selection.Start;
		PdfSelectionRange next = PdfTextSelection.Extend(this.selection, index, movingStart);
		if (next == this.selection)
		{
			return;
		}

		this.draggedHandle = index > anchor ? 2 : index < anchor ? 1 : this.draggedHandle;
		this.selection = next;
		this.Invalidate();
		this.SelectionChanged?.Invoke(PdfTextSelection.TextOf(this.selectionText, next));
	}

	/// <summary>
	/// Shows the menu of the system over the selection, or moves it there.
	/// </summary>
	private void ShowSelectionMenu()
	{
		if (this.selectionText == null)
		{
			return;
		}

		if (this.selectionMenu != null)
		{
			this.selectionMenu.InvalidateContentRect();
			return;
		}

		this.selectionMenu = StartActionMode(new SelectionMenu(this), ActionModeType.Floating);
	}

	/// <summary>
	/// Gives the area of the selection in the view, for the menu of the system.
	/// </summary>
	/// <returns>The area, in pixels.</returns>
	private Rect SelectionArea()
	{
		if (this.selectionText == null)
		{
			return new Rect();
		}

		List<PdfRect> lines = PdfTextSearch.LineBounds(this.selectionText, this.selection.Start, this.selection.Length);
		var area = new RectF();
		foreach (PdfRect line in lines)
		{
			area.Union(this.PageRectInPixels(this.selectionText.Page, line));
		}

		return new Rect((int)area.Left, (int)area.Top, (int)area.Right, (int)area.Bottom);
	}

	/// <summary>
	/// Copies the text selected and removes the selection.
	/// </summary>
	private void CopySelection()
	{
		if (this.selectionText == null)
		{
			return;
		}

		string text = PdfTextSelection.TextOf(this.selectionText, this.selection);
		if (Context?.GetSystemService(Context.ClipboardService) is ClipboardManager clipboard && text.Length > 0)
		{
			clipboard.PrimaryClip = ClipData.NewPlainText("PDF", text);
		}

		this.ClearSelection();
	}

	/// <summary>
	/// Converts a rectangle of a page (points from its top left corner) to the view.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="rect">The rectangle on the page.</param>
	/// <returns>The rectangle, in pixels.</returns>
	private RectF PageRectInPixels(int page, PdfRect rect)
	{
		RectF bounds = this.PageInPixels(page);
		double points = this.document!.PageSizes[page].Width;
		float scale = points > 0 ? (float)(bounds.Width() / points) : 0;
		return new RectF(
			bounds.Left + (float)(rect.X * scale),
			bounds.Top + (float)(rect.Y * scale),
			bounds.Left + (float)(rect.Right * scale),
			bounds.Top + (float)(rect.Bottom * scale));
	}

	/// <summary>
	/// Zooms with an animation (double tap).
	/// </summary>
	/// <param name="target">The viewport at the end.</param>
	private void AnimateTo(PdfViewport target)
	{
		this.StopMoving();
		PdfViewport start = this.viewport;
		ValueAnimator animation = ValueAnimator.OfFloat(0, 1)!;
		animation.SetDuration(ZoomAnimationMilliseconds);
		animation.SetInterpolator(new DecelerateInterpolator());
		animation.Update += (_, e) =>
		{
			float t = (float)(e.Animation?.AnimatedValue ?? 1f);
			this.SetViewport(new PdfViewport(
				start.Zoom + ((target.Zoom - start.Zoom) * t),
				start.OffsetX + ((target.OffsetX - start.OffsetX) * t),
				start.OffsetY + ((target.OffsetY - start.OffsetY) * t)));
		};
		animation.AnimationEnd += (_, _) =>
		{
			if (ReferenceEquals(this.zoomAnimation, animation))
			{
				this.zoomAnimation = null;
				this.SetViewport(target);
				this.ScheduleRendering();
				if (this.Snapping)
				{
					// Back to zoom 1 with the pages turned one by one: the spread nearest the middle, whole
					this.SettleOn(this.CurrentSpread());
				}
			}
		};
		this.zoomAnimation = animation;
		animation.Start();
	}

	/// <summary>
	/// Makes the layout for a size of the view, with the options of the view; turned one by one, every spread fits the
	/// view and has a place as long as it.
	/// </summary>
	/// <param name="view">The size of the view.</param>
	/// <returns>The layout.</returns>
	private PdfDocumentLayout CreateLayout(PdfSize view)
	{
		bool horizontal = this.pageLayout == PdfPageLayout.Horizontal;
		bool paged = this.Arrangement.IsPaged;

		// Snap shows every page whole; with only the current page shown the zoom mode is kept, each page fitted on its own
		bool whole = this.zoomMode == PdfZoomMode.FitPage || this.pageMode == PdfPageMode.Snap;
		double fitHeight = whole ? view.Height : double.PositiveInfinity;
		double pageLength = paged ? (horizontal ? view.Width : view.Height) : 0;
		return new PdfDocumentLayout(this.document!.PageSizes, view.Width, this.padding, this.spacing, this.maxPageWidth, fitHeight, this.pageLayout, this.pageSpread, view.Height, pageLength, this.FitsEachSpread);
	}

	/// <summary>
	/// Gives the viewport that shows a page: its spread at the start of the view (the pages one after the other) or
	/// centred (horizontal, or turned one by one), the zoom and the position across kept.
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <returns>The viewport, not clamped.</returns>
	private PdfViewport PageViewport(int index)
	{
		PdfSize view = this.ViewSize;
		PdfDocumentLayout laid = this.layout!;
		bool centre = this.Arrangement.IsPaged || !laid.IsVertical;

		// Only the current page shown: the view stays within the spread of this page from now on
		this.confinedSpread = laid.SpreadOf(index);
		return laid.IsVertical
			? this.viewport with { OffsetY = laid.MainOffsetOf(index, view.Height, this.viewport.Zoom, centre) }
			: this.viewport with { OffsetX = laid.MainOffsetOf(index, view.Width, this.viewport.Zoom, centre) };
	}

	/// <summary>
	/// Gives the viewport that shows a spread whole, at zoom 1 (the pages turned one by one).
	/// </summary>
	/// <param name="spread">The spread, from 0 (kept within the spreads).</param>
	/// <returns>The viewport, clamped.</returns>
	private PdfViewport SpreadViewport(int spread)
	{
		if (this.layout is not { SpreadCount: > 0 } laid)
		{
			return this.viewport;
		}

		int first = laid.SpreadPages(Math.Clamp(spread, 0, laid.SpreadCount - 1)).First;
		return this.Clamp(this.PageViewport(first));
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

		PdfSize view = this.ViewSize;
		double middle = laid.IsVertical
			? (this.viewport.OffsetY + (view.Height / 2)) / this.viewport.Zoom
			: (this.viewport.OffsetX + (view.Width / 2)) / this.viewport.Zoom;
		return laid.NearestSpread(middle);
	}

	/// <summary>
	/// Tells whether a spread is seen whole along the direction of the pages at a zoom, with its padding.
	/// </summary>
	/// <param name="spread">The spread, from 0 (none: seen whole).</param>
	/// <param name="zoom">The zoom.</param>
	/// <returns><see langword="true"/> when it fits the view.</returns>
	private bool SpreadFits(int spread, double zoom)
	{
		if (this.layout is not { SpreadCount: > 0 } laid || spread < 0 || spread >= laid.SpreadCount)
		{
			return true;
		}

		PdfSize view = this.ViewSize;
		(double min, double max) = laid.OffsetsWithin(spread, laid.IsVertical ? view.Height : view.Width, zoom);
		return max - min < 0.5;
	}

	/// <summary>
	/// A fast swipe with only the current page shown, when the page is longer than the view or zoomed in: at the end of
	/// the page it turns to the start of the next one, at its start to the end of the previous one.
	/// </summary>
	/// <param name="velocity">The speed along the direction of the pages, in pixels per second (negative: forward).</param>
	/// <returns><see langword="true"/> when the page was turned.</returns>
	private bool TurnAtEdge(float velocity)
	{
		if (this.layout is not { SpreadCount: > 0 } laid || this.confinedSpread < 0 || Math.Abs(velocity / this.density) < TurnVelocity)
		{
			return false;
		}

		PdfSize view = this.ViewSize;
		bool vertical = laid.IsVertical;
		double length = vertical ? view.Height : view.Width;
		double offset = vertical ? this.viewport.OffsetY : this.viewport.OffsetX;
		(double min, double max) = laid.OffsetsWithin(this.confinedSpread, length, this.viewport.Zoom);
		int step = velocity < 0 ? 1 : -1;
		int target = this.confinedSpread + step;
		bool atEdge = step > 0 ? offset >= max - 1 : offset <= min + 1;
		if (!atEdge || target < 0 || target >= laid.SpreadCount)
		{
			return false;
		}

		// The next page from its start, the previous one from its end
		this.StopMoving();
		this.confinedSpread = target;
		(double targetMin, double targetMax) = laid.OffsetsWithin(target, length, this.viewport.Zoom);
		double main = step > 0 ? targetMin : targetMax;
		this.SetViewport(vertical ? this.viewport with { OffsetY = main } : this.viewport with { OffsetX = main });
		this.ScheduleRendering();
		return true;
	}

	/// <summary>
	/// Gives the spread a fast swipe turns to: the one after the view going forward, the one before it going back (the
	/// spread whose middle is before the middle of the view, and the next one).
	/// </summary>
	/// <param name="forward">Whether the swipe goes to the next pages.</param>
	/// <returns>The spread, from 0 (kept within the spreads by <see cref="SettleOn"/>).</returns>
	private int TurnTarget(bool forward)
	{
		int nearest = this.CurrentSpread();
		if (nearest < 0 || this.layout == null)
		{
			return nearest;
		}

		PdfSize view = this.ViewSize;
		double middle = this.layout.IsVertical
			? (this.viewport.OffsetY + (view.Height / 2)) / this.viewport.Zoom
			: (this.viewport.OffsetX + (view.Width / 2)) / this.viewport.Zoom;
		int before = middle < this.layout.SpreadMiddle(nearest) ? nearest - 1 : nearest;
		return forward ? before + 1 : before;
	}

	/// <summary>
	/// Moves the view to a spread, whole (the pages turned one by one).
	/// </summary>
	/// <param name="spread">The spread, from 0 (kept within the spreads).</param>
	private void SettleOn(int spread)
	{
		if (spread < 0 && this.CurrentSpread() < 0)
		{
			return;
		}

		this.ScrollTo(this.SpreadViewport(Math.Max(0, spread)));
	}

	/// <summary>
	/// Moves the view to a viewport (same zoom) with the scroller, or at once when it is there already.
	/// </summary>
	/// <param name="target">The viewport, clamped.</param>
	private void ScrollTo(PdfViewport target)
	{
		this.StopMoving();
		int startX = this.Pixels(this.viewport.OffsetX);
		int startY = this.Pixels(this.viewport.OffsetY);
		int dx = this.Pixels(target.OffsetX) - startX;
		int dy = this.Pixels(target.OffsetY) - startY;
		if (dx == 0 && dy == 0)
		{
			this.SetViewport(target);
			this.ScheduleRendering();
			return;
		}

		this.scroller.StartScroll(startX, startY, dx, dy, PageScrollMilliseconds);
		this.scrolling = true;
		this.PostInvalidateOnAnimation();
	}

	/// <summary>
	/// Tells whether there is a next or a previous spread (TalkBack).
	/// </summary>
	/// <param name="step">1 for the next spread, -1 for the previous one.</param>
	/// <returns><see langword="true"/> when the view can move there.</returns>
	private bool CanStep(int step)
	{
		if (this.document == null || this.currentPage < 1)
		{
			return false;
		}

		if (this.layout is not { SpreadCount: > 0 } laid)
		{
			return step > 0 ? this.currentPage < this.document.PageCount : this.currentPage > 1;
		}

		int spread = laid.SpreadOf(this.currentPage - 1) + step;
		return spread >= 0 && spread < laid.SpreadCount;
	}

	/// <summary>
	/// Gives the first page of the next or the previous spread (TalkBack moves one spread at a time).
	/// </summary>
	/// <param name="step">1 for the next spread, -1 for the previous one.</param>
	/// <returns>The page, from 1.</returns>
	private int StepPage(int step)
	{
		if (this.layout is not { SpreadCount: > 0 } laid)
		{
			return Math.Max(1, this.currentPage + step);
		}

		int spread = Math.Clamp(laid.SpreadOf(this.currentPage - 1) + step, 0, laid.SpreadCount - 1);
		return laid.SpreadPages(spread).First + 1;
	}

	/// <summary>
	/// Stops the fling and the scroll to a page.
	/// </summary>
	private void StopFling()
	{
		this.scroller.ForceFinished(true);
		this.scrolling = false;
	}

	/// <summary>
	/// Stops the fling, the scroll to a page and the zoom animation.
	/// </summary>
	private void StopMoving()
	{
		this.StopFling();
		ValueAnimator? animation = this.zoomAnimation;
		this.zoomAnimation = null;
		animation?.Cancel();
	}

	/// <summary>
	/// Starts a worker for the document (with the color of the pages), the results delivered on the main thread.
	/// </summary>
	private void StartWorker()
	{
		this.worker?.Dispose();
		this.worker = null;
		if (this.document == null)
		{
			return;
		}

		PdfRenderWorker? created = null;
		created = new PdfRenderWorker(this.document, this.pageColor, (job, bitmap) => this.Post(() => this.Deliver(created!, job, bitmap)));
		this.worker = created;
	}

	/// <summary>
	/// Keeps a bitmap drawn by the current worker and shows it; drops the others.
	/// </summary>
	/// <param name="from">The worker that drew it.</param>
	/// <param name="job">What it shows.</param>
	/// <param name="bitmap">The bitmap.</param>
	private void Deliver(PdfRenderWorker from, PdfRenderJob job, Bitmap bitmap)
	{
		if (!ReferenceEquals(from, this.worker) || this.layout == null)
		{
			bitmap.Recycle();
			bitmap.Dispose();
			return;
		}

		(job.Key.IsWholePage ? this.wholePages : this.tiles).Put(job.Key, bitmap);
		this.Invalidate();
	}

	/// <summary>
	/// Stops the worker and releases the bitmaps.
	/// </summary>
	private void ReleaseDrawing()
	{
		this.worker?.Dispose();
		this.worker = null;
		this.wholePages.Clear();
		this.tiles.Clear();
	}

	/// <summary>
	/// The scrolling, fling and double tap of the view.
	/// </summary>
	/// <param name="view">The view.</param>
	private sealed class GestureListener(PdfDocumentView view) : GestureDetector.SimpleOnGestureListener
	{
		/// <summary>
		/// A finger down: a fling stops. The zoom of a double tap goes on: Android calls this after
		/// <see cref="OnDoubleTap"/> for the second tap.
		/// </summary>
		/// <param name="e">The touch.</param>
		/// <returns><see langword="true"/>: the gesture goes on.</returns>
		public override bool OnDown(MotionEvent e)
		{
			view.StopFling();
			return true;
		}

		/// <summary>
		/// The finger moves the view (not during a pinch).
		/// </summary>
		/// <param name="e1">The first touch.</param>
		/// <param name="e2">The current touch.</param>
		/// <param name="distanceX">The move to the left, in pixels.</param>
		/// <param name="distanceY">The move up, in pixels.</param>
		/// <returns><see langword="true"/> when handled.</returns>
		public override bool OnScroll(MotionEvent? e1, MotionEvent e2, float distanceX, float distanceY)
		{
			if (view.pinching)
			{
				return false;
			}

			view.ScrollByPixels(distanceX, distanceY);
			return true;
		}

		/// <summary>
		/// The finger leaves fast: the view goes on.
		/// </summary>
		/// <param name="e1">The first touch.</param>
		/// <param name="e2">The last touch.</param>
		/// <param name="velocityX">The speed to the right.</param>
		/// <param name="velocityY">The speed down.</param>
		/// <returns><see langword="true"/> when handled.</returns>
		public override bool OnFling(MotionEvent? e1, MotionEvent e2, float velocityX, float velocityY)
		{
			if (view.pinching)
			{
				return false;
			}

			view.Fling(velocityX, velocityY);
			return true;
		}

		/// <summary>
		/// A long press: the word under the finger is selected.
		/// </summary>
		/// <param name="e">The press.</param>
		public override void OnLongPress(MotionEvent e)
		{
			if (!view.pinching)
			{
				view.OnLongPress(e.GetX(), e.GetY());
			}
		}

		/// <summary>
		/// A single tap, sure not to be the first of a double tap: the links.
		/// </summary>
		/// <param name="e">The tap.</param>
		/// <returns><see langword="true"/>: handled.</returns>
		public override bool OnSingleTapConfirmed(MotionEvent e)
		{
			view.OnSingleTap(e.GetX(), e.GetY());
			return true;
		}

		/// <summary>
		/// The double tap: zoom on the point, or back to the pages fitted.
		/// </summary>
		/// <param name="e">The tap.</param>
		/// <returns><see langword="true"/>: handled.</returns>
		public override bool OnDoubleTap(MotionEvent e)
		{
			PdfViewport target = view.viewport.DoubleTapped(e.GetX() / view.density, e.GetY() / view.density, view.doubleTapZoom);
			view.AnimateTo(view.Clamp(target));
			return true;
		}
	}

	/// <summary>
	/// The menu of the system over the selection: "Copia" and "Seleziona tutto" (the page), with the texts of Android.
	/// </summary>
	/// <param name="view">The view.</param>
	private sealed class SelectionMenu(PdfDocumentView view) : ActionMode.Callback2
	{
		/// <summary>
		/// Gets the view of the selection (the parameter <c>view</c> of <see cref="OnGetContentRect"/> hides it).
		/// </summary>
		private PdfDocumentView Owner => view;

		/// <summary>
		/// Makes the items of the menu.
		/// </summary>
		/// <param name="mode">The menu.</param>
		/// <param name="menu">Its items.</param>
		/// <returns><see langword="true"/>: the menu is shown.</returns>
		public override bool OnCreateActionMode(ActionMode? mode, IMenu? menu)
		{
			menu?.Add(0, global::Android.Resource.Id.Copy, 0, global::Android.Resource.String.Copy);
			menu?.Add(0, global::Android.Resource.Id.SelectAll, 1, global::Android.Resource.String.SelectAll);
			return true;
		}

		/// <summary>
		/// Nothing to change before showing.
		/// </summary>
		/// <param name="mode">The menu.</param>
		/// <param name="menu">Its items.</param>
		/// <returns><see langword="false"/>: nothing changed.</returns>
		public override bool OnPrepareActionMode(ActionMode? mode, IMenu? menu) => false;

		/// <summary>
		/// An item: copy, or select the whole page.
		/// </summary>
		/// <param name="mode">The menu.</param>
		/// <param name="item">The item.</param>
		/// <returns><see langword="true"/> when handled.</returns>
		public override bool OnActionItemClicked(ActionMode? mode, IMenuItem? item)
		{
			if (item?.ItemId == global::Android.Resource.Id.Copy)
			{
				view.CopySelection();
				return true;
			}

			if (item?.ItemId == global::Android.Resource.Id.SelectAll && view.selectionText is { } page)
			{
				view.SetSelection(page, new PdfSelectionRange(0, page.Text.Length));
				return true;
			}

			return false;
		}

		/// <summary>
		/// The menu is gone (the selection stays until a touch out of it).
		/// </summary>
		/// <param name="mode">The menu.</param>
		public override void OnDestroyActionMode(ActionMode? mode)
		{
			if (ReferenceEquals(view.selectionMenu, mode))
			{
				view.selectionMenu = null;
			}
		}

		/// <summary>
		/// The area the menu stays over: the selection.
		/// </summary>
		/// <param name="mode">The menu.</param>
		/// <param name="view">The view.</param>
		/// <param name="outRect">The area.</param>
		public override void OnGetContentRect(ActionMode? mode, AView? view, Rect? outRect)
		{
			outRect?.Set(this.Owner.SelectionArea());
		}
	}

	/// <summary>
	/// The pinch of the view: the zoom around the fingers, which also move the view.
	/// </summary>
	/// <param name="view">The view.</param>
	private sealed class ScaleListener(PdfDocumentView view) : ScaleGestureDetector.SimpleOnScaleGestureListener
	{
		/// <summary>
		/// The pinch starts.
		/// </summary>
		/// <param name="detector">The detector.</param>
		/// <returns><see langword="true"/>: the pinch goes on.</returns>
		public override bool OnScaleBegin(ScaleGestureDetector detector)
		{
			view.StopMoving();
			view.pinching = true;
			view.pinchFocus = (detector.FocusX, detector.FocusY);
			return true;
		}

		/// <summary>
		/// The fingers move: zoom around them, and the view follows them.
		/// </summary>
		/// <param name="detector">The detector.</param>
		/// <returns><see langword="true"/>: the scale is used.</returns>
		public override bool OnScale(ScaleGestureDetector detector)
		{
			float dx = view.pinchFocus.X - detector.FocusX;
			float dy = view.pinchFocus.Y - detector.FocusY;
			view.pinchFocus = (detector.FocusX, detector.FocusY);
			PdfViewport moved = view.viewport.ScrollBy(dx / view.density, dy / view.density);
			double zoom = Math.Clamp(moved.Zoom * detector.ScaleFactor, 1, view.maxZoom);
			view.SetViewport(moved.ZoomAt(zoom, detector.FocusX / view.density, detector.FocusY / view.density));
			view.ScheduleRendering();
			return true;
		}

		/// <summary>
		/// The pinch ends: the tiles of the new zoom are drawn.
		/// </summary>
		/// <param name="detector">The detector.</param>
		public override void OnScaleEnd(ScaleGestureDetector detector)
		{
			view.pinching = false;
			if (view.Snapping)
			{
				// Back to zoom 1 with the pages turned one by one: the spread nearest the middle, whole
				view.SettleOn(view.CurrentSpread());
			}

			view.ScheduleRendering();
		}
	}
}
