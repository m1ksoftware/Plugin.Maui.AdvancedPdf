// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentLayout.cs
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

namespace Plugin.Maui.AdvancedPdf.Layout;

/// <summary>
/// The pages of a document at zoom 1, grouped in spreads (one page, or two side by side: <see cref="PdfPageSpread"/>)
/// laid out one under the other or one beside the other (<see cref="PdfPageLayout"/>). The widest spread fills the width
/// of the view (within the padding, each page at most <see cref="MaxPageWidth"/>), the others keep their size relative
/// to it and are centred; a space between spreads and between the two pages of a spread. With a height to fit
/// (<see cref="PdfZoomMode.FitPage"/>) the tallest spread also fits the height of the view. Units of the view (device
/// independent).
/// </summary>
/// <remarks>
/// The methods with one coordinate (<see cref="PageAt(double)"/>, <see cref="PagesIn(double, double)"/>,
/// <see cref="ScrollTopOf"/>, <see cref="IsEndVisible(double)"/>) work along the direction of the pages: the height for
/// <see cref="PdfPageLayout.Vertical"/>, the width for <see cref="PdfPageLayout.Horizontal"/>.
/// </remarks>
internal sealed class PdfDocumentLayout
{
	/// <summary>
	/// The start of the place of each spread along the direction of the pages, for the searches: the spread itself, or
	/// its page of the view when the pages are turned one by one.
	/// </summary>
	private readonly double[] starts;

	/// <summary>
	/// The end of the place of each spread along the direction of the pages.
	/// </summary>
	private readonly double[] ends;

	/// <summary>
	/// The first and the last page of each spread.
	/// </summary>
	private readonly (int First, int Last)[] spreads;

	/// <summary>
	/// The bounds of each spread: its pages and the space between them.
	/// </summary>
	private readonly PdfRect[] spreadBounds;

	/// <summary>
	/// The spread of each page.
	/// </summary>
	private readonly int[] spreadOfPage;

	/// <summary>
	/// The bounds of each page.
	/// </summary>
	private readonly PdfRect[] bounds;

	/// <summary>
	/// The units of the view for one point of each spread, at zoom 1.
	/// </summary>
	private readonly double[] spreadScales;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfDocumentLayout"/> class.
	/// </summary>
	/// <param name="pages">The sizes of the pages, in points.</param>
	/// <param name="viewWidth">The width of the view.</param>
	/// <param name="padding">The space around the pages.</param>
	/// <param name="spacing">The space between two spreads, and between the two pages of a spread.</param>
	/// <param name="maxPageWidth">The widest a page can be at zoom 1 (e.g. on tablets), or infinity.</param>
	/// <param name="fitHeight">The height of the view when every spread must also fit it, or infinity to fit the width only.</param>
	/// <param name="direction">The direction of the pages.</param>
	/// <param name="spread">How many pages side by side.</param>
	/// <param name="viewHeight">The height of the view: the content of the horizontal pages is at least as tall.</param>
	/// <param name="pageLength">The length of the view along the direction of the pages when they are turned one by one
	/// (<see cref="PdfView.PageMode"/>): each spread gets a place at least that long, centred in it, so one spread
	/// fills the view; 0 for the pages one after the other with <paramref name="spacing"/> between them.</param>
	/// <param name="fitEachSpread">Whether each spread is fitted on its own (only the current page shown, fitted to the
	/// width): every spread fills the width, instead of keeping its size relative to the widest one.</param>
	public PdfDocumentLayout(
		IReadOnlyList<PdfSize> pages,
		double viewWidth,
		double padding,
		double spacing,
		double maxPageWidth,
		double fitHeight = double.PositiveInfinity,
		PdfPageLayout direction = PdfPageLayout.Vertical,
		PdfPageSpread spread = PdfPageSpread.Single,
		double viewHeight = 0,
		double pageLength = 0,
		bool fitEachSpread = false)
	{
		ArgumentNullException.ThrowIfNull(pages);
		Padding = Math.Max(0, padding);
		Spacing = Math.Max(0, spacing);
		MaxPageWidth = maxPageWidth > 0 ? maxPageWidth : double.PositiveInfinity;
		Direction = direction;
		Spread = spread;
		IsPaged = pageLength > 0;
		viewWidth = Math.Max(0, viewWidth);

		this.spreads = Group(pages.Count, spread);
		this.spreadOfPage = new int[pages.Count];
		var slots = new (int Page, double Width, double Height)[this.spreads.Length][];
		var fits = new double[this.spreads.Length];
		double widestPage = 0;
		double tallest = 0;
		double scale = double.PositiveInfinity;
		double available = Math.Max(0, viewWidth - (2 * Padding));
		double height = Math.Max(0, fitHeight - (2 * Padding));
		for (int s = 0; s < this.spreads.Length; s++)
		{
			slots[s] = Slots(pages, this.spreads[s], spread, s);
			double width = 0;
			double widestHere = 0;
			double tallestHere = 0;
			foreach ((int page, double slotWidth, double slotHeight) in slots[s])
			{
				width += slotWidth;
				tallestHere = Math.Max(tallestHere, slotHeight);
				if (page >= 0)
				{
					widestHere = Math.Max(widestHere, slotWidth);
					this.spreadOfPage[page] = s;
				}
			}

			widestPage = Math.Max(widestPage, widestHere);
			tallest = Math.Max(tallest, tallestHere);

			// The space between the two pages is not scaled
			double gutter = slots[s].Length > 1 ? Spacing : 0;
			double fit = width > 0 ? Math.Max(0, available - gutter) / width : double.PositiveInfinity;
			scale = Math.Min(scale, fit);

			// The spread on its own: the width, the widest of its pages, the height
			fits[s] = Math.Min(fit, widestHere > 0 ? MaxPageWidth / widestHere : double.PositiveInfinity);
			if (double.IsFinite(fitHeight) && tallestHere > 0)
			{
				fits[s] = Math.Min(fits[s], height / tallestHere);
			}
		}

		Scale = double.IsFinite(scale) ? scale : 0;
		if (widestPage > 0 && double.IsFinite(MaxPageWidth))
		{
			Scale = Math.Min(Scale, MaxPageWidth / widestPage);
		}

		if (double.IsFinite(fitHeight) && tallest > 0)
		{
			Scale = Math.Min(Scale, height / tallest);
		}

		this.spreadScales = new double[this.spreads.Length];
		double tallestSpread = 0;
		for (int s = 0; s < this.spreads.Length; s++)
		{
			this.spreadScales[s] = fitEachSpread && double.IsFinite(fits[s]) ? fits[s] : Scale;
			tallestSpread = Math.Max(tallestSpread, slots[s].Max(slot => slot.Height) * this.spreadScales[s]);
		}

		this.starts = new double[this.spreads.Length];
		this.ends = new double[this.spreads.Length];
		this.spreadBounds = new PdfRect[this.spreads.Length];
		this.bounds = new PdfRect[pages.Count];
		bool vertical = direction == PdfPageLayout.Vertical;
		ContentWidth = viewWidth;
		ContentHeight = vertical ? 0 : Math.Max(Math.Max(0, viewHeight), tallestSpread + (2 * Padding));
		double cursor = IsPaged ? 0 : Padding;
		for (int s = 0; s < this.spreads.Length; s++)
		{
			(int Page, double Width, double Height)[] row = slots[s];
			double gutter = row.Length > 1 ? Spacing : 0;
			double factor = this.spreadScales[s];
			double width = (row.Sum(slot => slot.Width) * factor) + gutter;
			double rowHeight = row.Max(slot => slot.Height) * factor;
			double length = vertical ? rowHeight : width;

			// Turned one by one: the spread centred in a place as long as the view (at least the spread and its padding)
			double place = IsPaged ? Math.Max(length + (2 * Padding), pageLength) : length;
			double start = cursor + ((place - length) / 2);
			double left = vertical ? (ContentWidth - width) / 2 : start;
			double top = vertical ? start : (ContentHeight - rowHeight) / 2;
			this.starts[s] = cursor;
			this.ends[s] = cursor + place;
			this.spreadBounds[s] = new(left, top, width, rowHeight);

			double x = left;
			foreach ((int page, double slotWidth, double slotHeight) in row)
			{
				double pageWidth = slotWidth * factor;
				double pageHeight = slotHeight * factor;
				if (page >= 0)
				{
					// A page of a spread is centred on the height of the spread; a single page fills it
					this.bounds[page] = new(x, top + ((rowHeight - pageHeight) / 2), pageWidth, pageHeight);
				}

				x += pageWidth + gutter;
			}

			cursor += place + (!IsPaged && s < this.spreads.Length - 1 ? Spacing : 0);
		}

		double end = IsPaged ? cursor : cursor + Padding;
		if (vertical)
		{
			ContentHeight = pages.Count > 0 ? end : 0;
		}
		else
		{
			ContentWidth = pages.Count > 0 ? end : viewWidth;
			ContentHeight = pages.Count > 0 ? ContentHeight : 0;
		}
	}

	/// <summary>
	/// Gets the pages.
	/// </summary>
	public int PageCount => this.bounds.Length;

	/// <summary>
	/// Gets the spreads: groups of pages side by side.
	/// </summary>
	public int SpreadCount => this.spreads.Length;

	/// <summary>
	/// Gets the direction of the pages.
	/// </summary>
	public PdfPageLayout Direction { get; }

	/// <summary>
	/// Gets how many pages are side by side.
	/// </summary>
	public PdfPageSpread Spread { get; }

	/// <summary>
	/// Gets the units of the view for one point of the pages, at zoom 1 (of every page, unless each spread is fitted on
	/// its own: <see cref="PageScale"/>).
	/// </summary>
	public double Scale { get; }

	/// <summary>
	/// Gives the units of the view for one point of a page, at zoom 1.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The scale.</returns>
	public double PageScale(int page) => this.spreadScales[this.spreadOfPage[page]];

	/// <summary>
	/// Gets the width of the content: the width of the view for the vertical pages, of all the spreads with the spaces
	/// for the horizontal ones.
	/// </summary>
	public double ContentWidth { get; }

	/// <summary>
	/// Gets the height of the content: of all the spreads with the spaces for the vertical pages, at least the height of
	/// the view for the horizontal ones.
	/// </summary>
	public double ContentHeight { get; }

	/// <summary>
	/// Gets the space around the pages.
	/// </summary>
	public double Padding { get; }

	/// <summary>
	/// Gets the space between two spreads, and between the two pages of a spread.
	/// </summary>
	public double Spacing { get; }

	/// <summary>
	/// Gets the widest a page can be at zoom 1.
	/// </summary>
	public double MaxPageWidth { get; }

	/// <summary>
	/// Gets a value indicating whether the pages are turned one by one: each spread in a place as long as the view.
	/// </summary>
	public bool IsPaged { get; }

	/// <summary>
	/// Gets a value indicating whether the pages are laid out one under the other.
	/// </summary>
	public bool IsVertical => Direction == PdfPageLayout.Vertical;

	/// <summary>
	/// Gives the bounds of a page, at zoom 1.
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <returns>The bounds.</returns>
	public PdfRect PageBounds(int index) => this.bounds[index];

	/// <summary>
	/// Gives the spread of a page.
	/// </summary>
	/// <param name="page">The page, from 0 (kept within the pages).</param>
	/// <returns>The spread, from 0; -1 without pages.</returns>
	public int SpreadOf(int page) => this.spreadOfPage.Length == 0 ? -1 : this.spreadOfPage[Math.Clamp(page, 0, this.spreadOfPage.Length - 1)];

	/// <summary>
	/// Gives the pages of a spread.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <returns>The first and the last page, from 0.</returns>
	public (int First, int Last) SpreadPages(int spread) => this.spreads[spread];

	/// <summary>
	/// Gives the bounds of a spread, at zoom 1: its pages and the space between them.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <returns>The bounds.</returns>
	public PdfRect SpreadBounds(int spread) => this.spreadBounds[spread];

	/// <summary>
	/// Gives the spread at a point along the direction of the pages: the spread there, or the one before when it falls
	/// in a space.
	/// </summary>
	/// <param name="main">The coordinate along the direction of the pages, at zoom 1.</param>
	/// <returns>The spread, from 0; -1 without pages.</returns>
	public int SpreadAt(double main)
	{
		if (this.starts.Length == 0)
		{
			return -1;
		}

		int found = Array.BinarySearch(this.starts, main);
		int index = found >= 0 ? found : (~found) - 1;
		return Math.Clamp(index, 0, this.starts.Length - 1);
	}

	/// <summary>
	/// Gives the spread whose middle is nearest a point along the direction of the pages (the spread a swipe settles on).
	/// </summary>
	/// <param name="main">The coordinate along the direction of the pages, at zoom 1.</param>
	/// <returns>The spread, from 0; -1 without pages.</returns>
	public int NearestSpread(double main)
	{
		int spread = SpreadAt(main);
		if (spread < 0)
		{
			return -1;
		}

		int best = spread;
		double distance = double.PositiveInfinity;
		for (int candidate = Math.Max(0, spread - 1); candidate <= Math.Min(this.spreads.Length - 1, spread + 1); candidate++)
		{
			double gap = Math.Abs(this.MainMiddle(candidate) - main);
			if (gap < distance)
			{
				(best, distance) = (candidate, gap);
			}
		}

		return best;
	}

	/// <summary>
	/// Gives the page at a point along the direction of the pages: the first page of the spread there, or of the one
	/// before when it falls in a space.
	/// </summary>
	/// <param name="main">The coordinate along the direction of the pages, at zoom 1.</param>
	/// <returns>The page, from 0; -1 without pages.</returns>
	public int PageAt(double main)
	{
		int spread = SpreadAt(main);
		return spread < 0 ? -1 : this.spreads[spread].First;
	}

	/// <summary>
	/// Gives the page at a point of the content: in the spread there (or the one before, in a space), the page under the
	/// point; out of its pages, the nearest one, and the first one in the space between them.
	/// </summary>
	/// <param name="x">The horizontal coordinate, at zoom 1.</param>
	/// <param name="y">The vertical coordinate, at zoom 1.</param>
	/// <returns>The page, from 0; -1 without pages.</returns>
	public int PageAt(double x, double y)
	{
		int spread = SpreadAt(IsVertical ? y : x);
		return spread < 0 ? -1 : this.PageInSpread(spread, x);
	}

	/// <summary>
	/// Gives the page nearest a point of the content: in a space between two spreads, the page of the nearer one.
	/// </summary>
	/// <param name="x">The horizontal coordinate, at zoom 1.</param>
	/// <param name="y">The vertical coordinate, at zoom 1.</param>
	/// <returns>The page, from 0; -1 without pages.</returns>
	public int NearestPage(double x, double y)
	{
		double main = IsVertical ? y : x;
		int spread = SpreadAt(main);
		if (spread < 0)
		{
			return -1;
		}

		if (spread < this.spreads.Length - 1)
		{
			double end = this.ends[spread];
			double next = this.starts[spread + 1];
			if (main > end && main - end > next - main)
			{
				spread++;
			}
		}

		return this.PageInSpread(spread, x);
	}

	/// <summary>
	/// Gives the pages that a band of the content touches, along the direction of the pages.
	/// </summary>
	/// <param name="start">The start of the band, at zoom 1.</param>
	/// <param name="end">The end of the band, at zoom 1.</param>
	/// <returns>The first and the last page, from 0; (-1, -1) when the band touches none.</returns>
	public (int First, int Last) PagesIn(double start, double end)
	{
		if (this.starts.Length == 0 || end <= start)
		{
			return (-1, -1);
		}

		int first = SpreadAt(start);
		if (this.ends[first] <= start)
		{
			// In the space after a spread
			first++;
		}

		int last = SpreadAt(end);
		if (this.starts[last] >= end)
		{
			last--;
		}

		return first <= last && first < this.starts.Length && last >= 0 ? (this.spreads[first].First, this.spreads[last].Last) : (-1, -1);
	}

	/// <summary>
	/// Gives the pages that a part of the content touches.
	/// </summary>
	/// <param name="visible">The part of the content, at zoom 1.</param>
	/// <returns>The first and the last page, from 0; (-1, -1) when it touches none.</returns>
	public (int First, int Last) PagesIn(PdfRect visible)
		=> IsVertical ? PagesIn(visible.Y, visible.Bottom) : PagesIn(visible.X, visible.Right);

	/// <summary>
	/// Gives the point of a page at a point of the content: the page there (<see cref="PageAt(double, double)"/>), and
	/// the point in points on that page as seen (negative or past the page in the margins).
	/// </summary>
	/// <param name="contentX">The horizontal coordinate in the content, at zoom 1.</param>
	/// <param name="contentY">The vertical coordinate in the content, at zoom 1.</param>
	/// <returns>The page (from 0) and the point; page -1 without pages.</returns>
	public (int Page, double X, double Y) PointAt(double contentX, double contentY)
	{
		int page = PageAt(contentX, contentY);
		double scale = page < 0 ? 0 : this.PageScale(page);
		if (scale <= 0)
		{
			return (-1, 0, 0);
		}

		PdfRect box = this.bounds[page];
		return (page, (contentX - box.X) / scale, (contentY - box.Y) / scale);
	}

	/// <summary>
	/// Gives the point of the content of a point of a page, the inverse of <see cref="PointAt"/>.
	/// </summary>
	/// <param name="page">The page, from 0 (kept within the pages).</param>
	/// <param name="x">The horizontal coordinate on the page, in points.</param>
	/// <param name="y">The vertical coordinate on the page, in points.</param>
	/// <returns>The point of the content, at zoom 1.</returns>
	public (double X, double Y) ContentPoint(int page, double x, double y)
	{
		if (this.bounds.Length == 0)
		{
			return (0, 0);
		}

		int index = Math.Clamp(page, 0, this.bounds.Length - 1);
		PdfRect box = this.bounds[index];
		double scale = this.PageScale(index);
		return (box.X + (x * scale), box.Y + (y * scale));
	}

	/// <summary>
	/// Tells whether the end of the last spread is in view, along the direction of the pages.
	/// </summary>
	/// <param name="visibleEnd">The end of the part of the content in view, at zoom 1.</param>
	/// <returns><see langword="true"/> when the end of the last spread is seen.</returns>
	public bool IsEndVisible(double visibleEnd)
		=> this.spreads.Length > 0 && visibleEnd >= this.MainEnd(this.spreads.Length - 1) - 0.5;

	/// <summary>
	/// Tells whether the end of the document is in view: the bottom of the last spread for the vertical pages; the right
	/// side and the bottom of the last spread for the horizontal ones.
	/// </summary>
	/// <param name="visible">The part of the content in view, at zoom 1.</param>
	/// <returns><see langword="true"/> when the end of the document is seen.</returns>
	public bool IsEndVisible(PdfRect visible)
	{
		if (this.spreads.Length == 0)
		{
			return false;
		}

		PdfRect last = this.spreadBounds[^1];
		return IsVertical
			? visible.Bottom >= last.Bottom - 0.5
			: visible.Right >= last.Right - 0.5 && visible.Bottom >= last.Bottom - 0.5;
	}

	/// <summary>
	/// Gives where the spread of a page shows at the start of the view along the direction of the pages, with the padding
	/// before it (the start of its place when the pages are turned one by one).
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <returns>The coordinate in the content, at zoom 1.</returns>
	public double ScrollTopOf(int index)
	{
		double start = this.starts[this.SpreadOf(index)];
		return IsPaged ? start : Math.Max(0, start - Padding);
	}

	/// <summary>
	/// Gives the offset of the view along the direction of the pages that shows the spread of a page: at the start of
	/// the view with the padding before it, or in its middle when <paramref name="center"/> and it fits.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="viewLength">The length of the view along the direction of the pages.</param>
	/// <param name="zoom">The zoom.</param>
	/// <param name="center">Whether a spread shorter than the view is centred in it.</param>
	/// <returns>The offset, in units of the zoomed content (not clamped).</returns>
	public double MainOffsetOf(int page, double viewLength, double zoom, bool center)
	{
		int spread = this.SpreadOf(page);
		if (spread < 0)
		{
			return 0;
		}

		double length = (this.ends[spread] - this.starts[spread]) * zoom;
		if (center && length <= viewLength + 0.5)
		{
			return (this.MainMiddle(spread) * zoom) - (viewLength / 2);
		}

		// Turned one by one and zoomed in: the start of the spread itself, not of its place (blank around it)
		double start = IsPaged ? Math.Max(0, this.MainStart(spread) - Padding) : ScrollTopOf(page);
		return start * zoom;
	}

	/// <summary>
	/// Groups the pages in spreads.
	/// </summary>
	/// <param name="count">The pages.</param>
	/// <param name="spread">How many pages side by side.</param>
	/// <returns>The first and the last page of each spread.</returns>
	internal static (int First, int Last)[] Group(int count, PdfPageSpread spread)
	{
		var groups = new List<(int, int)>();
		int page = 0;
		if (spread == PdfPageSpread.Book && count > 0)
		{
			groups.Add((0, 0));
			page = 1;
		}

		while (page < count)
		{
			int last = spread == PdfPageSpread.Single ? page : Math.Min(page + 1, count - 1);
			groups.Add((page, last));
			page = last + 1;
		}

		return [.. groups];
	}

	/// <summary>
	/// Gives the places of a spread, in points: one for a single page, two for the pages side by side; a page on its own
	/// in a spread of two keeps its side (the cover of a book on the right, a last page on the left) and the other place
	/// stays empty, as wide as it.
	/// </summary>
	/// <param name="pages">The sizes of the pages.</param>
	/// <param name="group">The pages of the spread.</param>
	/// <param name="spread">How many pages side by side.</param>
	/// <param name="index">The spread, from 0.</param>
	/// <returns>The page of each place (-1 for an empty one) and its size.</returns>
	private static (int Page, double Width, double Height)[] Slots(IReadOnlyList<PdfSize> pages, (int First, int Last) group, PdfPageSpread spread, int index)
	{
		static (int, double, double) Of(IReadOnlyList<PdfSize> pages, int page) => (page, Math.Max(0, pages[page].Width), Math.Max(0, pages[page].Height));

		if (spread == PdfPageSpread.Single)
		{
			return [Of(pages, group.First)];
		}

		if (group.Last > group.First)
		{
			return [Of(pages, group.First), Of(pages, group.Last)];
		}

		(int page, double width, double height) = Of(pages, group.First);
		return spread == PdfPageSpread.Book && index == 0
			? [(-1, width, 0), (page, width, height)]
			: [(page, width, height), (-1, width, 0)];
	}

	/// <summary>
	/// Gives the page of a spread under a horizontal coordinate: left of it the first, right of it the last, and the first
	/// in the space between the two pages.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <param name="x">The horizontal coordinate, at zoom 1.</param>
	/// <returns>The page, from 0.</returns>
	private int PageInSpread(int spread, double x)
	{
		(int first, int last) = this.spreads[spread];
		if (first == last)
		{
			return first;
		}

		PdfRect left = this.bounds[first];
		PdfRect right = this.bounds[last];
		if (x <= left.Right)
		{
			return first;
		}

		if (x >= right.X)
		{
			return last;
		}

		// In the space between the two pages: the first one (the middle of a spread at zoom 1 falls there)
		return first;
	}

	/// <summary>
	/// Gives the middle of the place of a spread along the direction of the pages.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <returns>The coordinate, at zoom 1.</returns>
	public double SpreadMiddle(int spread) => this.MainMiddle(spread);

	/// <summary>
	/// Gives the place of a spread along the direction of the pages: the spread itself, or its page of the view when the
	/// pages are turned one by one.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <returns>The start and the end, at zoom 1.</returns>
	public (double Start, double End) PlaceOf(int spread) => (this.starts[spread], this.ends[spread]);

	/// <summary>
	/// Gives the range of the offset of the view, along the direction of the pages, that keeps the view on a spread with
	/// its padding: only the current page shown. A spread shorter than the view is centred in it.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <param name="viewLength">The length of the view along the direction of the pages.</param>
	/// <param name="zoom">The zoom.</param>
	/// <returns>The smallest and the largest offset, in units of the zoomed content.</returns>
	public (double Min, double Max) OffsetsWithin(int spread, double viewLength, double zoom)
	{
		double start = (this.MainStart(spread) * zoom) - Padding;
		double end = (this.MainEnd(spread) * zoom) + Padding;
		if (end - start <= viewLength)
		{
			double centred = ((start + end) / 2) - (viewLength / 2);
			return (centred, centred);
		}

		return (start, end - viewLength);
	}

	/// <summary>
	/// Gives the start of a spread along the direction of the pages.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <returns>The coordinate, at zoom 1.</returns>
	private double MainStart(int spread) => IsVertical ? this.spreadBounds[spread].Y : this.spreadBounds[spread].X;

	/// <summary>
	/// Gives the end of a spread along the direction of the pages.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <returns>The coordinate, at zoom 1.</returns>
	private double MainEnd(int spread) => IsVertical ? this.spreadBounds[spread].Bottom : this.spreadBounds[spread].Right;

	/// <summary>
	/// Gives the middle of the place of a spread along the direction of the pages.
	/// </summary>
	/// <param name="spread">The spread, from 0.</param>
	/// <returns>The coordinate, at zoom 1.</returns>
	private double MainMiddle(int spread) => (this.starts[spread] + this.ends[spread]) / 2;
}
