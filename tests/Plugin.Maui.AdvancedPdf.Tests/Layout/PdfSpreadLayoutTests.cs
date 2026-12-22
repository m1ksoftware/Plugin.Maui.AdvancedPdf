// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSpreadLayoutTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
// Created:     2026-12-22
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

using Plugin.Maui.AdvancedPdf.Layout;

namespace Plugin.Maui.AdvancedPdf.Tests.Layout;

/// <summary>
/// Tests of <see cref="PdfDocumentLayout"/> with two pages side by side (<see cref="PdfPageSpread"/>) and with the pages
/// one beside the other (<see cref="PdfPageLayout.Horizontal"/>).
/// </summary>
public sealed class PdfSpreadLayoutTests
{
	/// <summary>
	/// An A4 page in points.
	/// </summary>
	private static readonly PdfSize A4 = new(595, 842);

	/// <summary>
	/// An A4 page in landscape, in points.
	/// </summary>
	private static readonly PdfSize A4Landscape = new(842, 595);

	/// <summary>
	/// Two pages side by side: 1-2, 3-4, then the last page on its own on the left; the two pages with their space fit
	/// the width; the spreads one under the other.
	/// </summary>
	[Fact]
	public void TwoPages_PairsFitTheWidth()
	{
		var layout = new PdfDocumentLayout([A4, A4, A4, A4, A4], 400, 10, 8, double.PositiveInfinity, spread: PdfPageSpread.TwoPages);
		PdfRect first = layout.PageBounds(0);
		PdfRect second = layout.PageBounds(1);

		Assert.Equal(3, layout.SpreadCount);
		Assert.Equal([0, 0, 1, 1, 2], Enumerable.Range(0, 5).Select(layout.SpreadOf));
		Assert.Equal((2, 3), layout.SpreadPages(1));
		Assert.Equal(372d / 1190, layout.Scale, 9);
		Assert.Equal(10, first.X, 9);
		Assert.Equal(first.Right + 8, second.X, 9);
		Assert.Equal(390, second.Right, 9);
		Assert.Equal(first.Y, second.Y, 9);
		Assert.Equal(first.Bottom + 8, layout.PageBounds(2).Y, 9);
		Assert.Equal(first.X, layout.PageBounds(4).X, 9);
		Assert.Equal(10 + (3 * first.Height) + 16 + 10, layout.ContentHeight, 9);
		Assert.Equal(400, layout.ContentWidth);
	}

	/// <summary>
	/// As a book: the cover on its own on the right, then 2-3; a last page on its own on the left.
	/// </summary>
	[Fact]
	public void Book_CoverOnTheRight()
	{
		var layout = new PdfDocumentLayout([A4, A4, A4, A4], 400, 10, 8, double.PositiveInfinity, spread: PdfPageSpread.Book);

		Assert.Equal(3, layout.SpreadCount);
		Assert.Equal([0, 1, 1, 2], Enumerable.Range(0, 4).Select(layout.SpreadOf));
		Assert.Equal(layout.PageBounds(2).X, layout.PageBounds(0).X, 9);
		Assert.Equal(layout.PageBounds(1).Right + 8, layout.PageBounds(0).X, 9);
		Assert.Equal(layout.PageBounds(1).X, layout.PageBounds(3).X, 9);
	}

	/// <summary>
	/// Pages of different sizes side by side: the shorter one centred on the height of the spread.
	/// </summary>
	[Fact]
	public void TwoPages_ShorterPageCentred()
	{
		var layout = new PdfDocumentLayout([A4, A4Landscape], 600, 0, 10, double.PositiveInfinity, spread: PdfPageSpread.TwoPages);
		PdfRect portrait = layout.PageBounds(0);
		PdfRect landscape = layout.PageBounds(1);

		Assert.Equal(portrait.Y + ((portrait.Height - landscape.Height) / 2), landscape.Y, 9);
		Assert.Equal(portrait.Height, layout.SpreadBounds(0).Height, 9);
	}

	/// <summary>
	/// The widest a page can be applies to each page of a spread; the spread is centred.
	/// </summary>
	[Fact]
	public void TwoPages_MaxPageWidth()
	{
		var layout = new PdfDocumentLayout([A4, A4], 2000, 10, 8, 300, spread: PdfPageSpread.TwoPages);

		Assert.Equal(300, layout.PageBounds(0).Width, 9);
		Assert.Equal((2000 - 608) / 2d, layout.PageBounds(0).X, 9);
	}

	/// <summary>
	/// The page under a point of a spread, the first one in the space between the two pages (where the middle of the view
	/// falls at zoom 1); the nearest page in the space between two spreads.
	/// </summary>
	[Fact]
	public void TwoPages_PageAtAndNearestPage()
	{
		var layout = new PdfDocumentLayout([A4, A4, A4, A4], 400, 10, 8, double.PositiveInfinity, spread: PdfPageSpread.TwoPages);
		PdfRect left = layout.PageBounds(0);
		PdfRect right = layout.PageBounds(1);
		double middle = left.Y + (left.Height / 2);

		Assert.Equal(0, layout.PageAt(left.X + 1, middle));
		Assert.Equal(1, layout.PageAt(right.X + 1, middle));
		Assert.Equal(0, layout.PageAt(left.Right + 1, middle));
		Assert.Equal(0, layout.PageAt(right.X - 1, middle));
		Assert.Equal(0, layout.PageAt(200, middle));
		Assert.Equal(1, layout.PageAt(1000, middle));
		Assert.Equal(0, layout.PageAt(middle));

		// In the space under the first spread: the first spread near it, the second one near the next
		Assert.Equal(1, layout.NearestPage(right.X + 1, left.Bottom + 1));
		Assert.Equal(3, layout.NearestPage(right.X + 1, left.Bottom + 7));
		Assert.Equal((0, 3), layout.PagesIn(new PdfRect(0, middle, 400, left.Height)));

		(int page, double x, double y) = layout.PointAt(right.X + (10 * layout.Scale), right.Y + (20 * layout.Scale));
		Assert.Equal((1, 10d, 20d), (page, Math.Round(x, 6), Math.Round(y, 6)));
		Assert.Equal((right.X, right.Y), layout.ContentPoint(1, 0, 0));
	}

	/// <summary>
	/// The pages one beside the other: from left to right with a space, centred on the height of the view, the content
	/// as wide as all of them; the searches along the width.
	/// </summary>
	[Fact]
	public void Horizontal_PagesSideBySide()
	{
		var layout = new PdfDocumentLayout([A4, A4, A4], 400, 10, 8, double.PositiveInfinity, fitHeight: 300, direction: PdfPageLayout.Horizontal, viewHeight: 300);
		PdfRect first = layout.PageBounds(0);
		PdfRect second = layout.PageBounds(1);

		Assert.Equal(280d / 842, layout.Scale, 9);
		Assert.Equal((10d, 10d), (Math.Round(first.X, 9), Math.Round(first.Y, 9)));
		Assert.Equal(first.Right + 8, second.X, 9);
		Assert.Equal(first.Y, second.Y, 9);
		Assert.Equal(300, layout.ContentHeight, 9);
		Assert.Equal(10 + (3 * first.Width) + 16 + 10, layout.ContentWidth, 9);

		Assert.Equal(1, layout.PageAt(second.X + 1));
		Assert.Equal(1, layout.PageAt(second.X + 1, 0));
		Assert.Equal((0, 1), layout.PagesIn(new PdfRect(first.Right - 1, 0, 10, 300)));
		Assert.Equal((-1, -1), layout.PagesIn(new PdfRect(first.Right + 1, 0, 6, 300)));
		Assert.Equal(second.X - 10, layout.ScrollTopOf(1), 9);
	}

	/// <summary>
	/// The pages one beside the other, fitted to the width only: a page taller than the view makes the content taller.
	/// </summary>
	[Fact]
	public void Horizontal_FitWidthTallerThanTheView()
	{
		var layout = new PdfDocumentLayout([A4, A4], 400, 10, 8, double.PositiveInfinity, direction: PdfPageLayout.Horizontal, viewHeight: 300);

		Assert.Equal(380d / 595, layout.Scale, 9);
		Assert.Equal(10, layout.PageBounds(0).Y, 9);
		Assert.Equal(layout.PageBounds(0).Height + 20, layout.ContentHeight, 9);
	}

	/// <summary>
	/// The end of the document: the bottom of the last spread for the vertical pages; its right side and its bottom for
	/// the horizontal ones.
	/// </summary>
	[Fact]
	public void IsEndVisible_BothDirections()
	{
		var vertical = new PdfDocumentLayout([A4, A4], 400, 10, 8, double.PositiveInfinity);
		PdfRect last = vertical.PageBounds(1);
		Assert.True(vertical.IsEndVisible(new PdfRect(0, last.Bottom - 100, 400, 100)));
		Assert.False(vertical.IsEndVisible(new PdfRect(0, last.Bottom - 200, 400, 100)));

		var horizontal = new PdfDocumentLayout([A4, A4], 400, 10, 8, double.PositiveInfinity, direction: PdfPageLayout.Horizontal, viewHeight: 300);
		PdfRect end = horizontal.PageBounds(1);
		Assert.False(horizontal.IsEndVisible(new PdfRect(end.Right - 400, 0, 400, 300)));
		Assert.True(horizontal.IsEndVisible(new PdfRect(end.Right - 400, end.Bottom - 300, 400, 300)));
		Assert.False(horizontal.IsEndVisible(new PdfRect(end.Right - 500, end.Bottom - 300, 400, 300)));
	}

	/// <summary>
	/// Where the view goes for a page: at its start with the padding before it, or centred when asked and it fits; the
	/// spread a swipe settles on is the one whose middle is nearest.
	/// </summary>
	[Fact]
	public void MainOffsetOfAndNearestSpread()
	{
		var layout = new PdfDocumentLayout([A4, A4, A4], 400, 10, 8, double.PositiveInfinity, fitHeight: 300, direction: PdfPageLayout.Horizontal, viewHeight: 300);
		PdfRect second = layout.PageBounds(1);
		double middle = second.X + (second.Width / 2);

		Assert.Equal(second.X - 10, layout.MainOffsetOf(1, 400, 1, center: false), 9);
		Assert.Equal(middle - 200, layout.MainOffsetOf(1, 400, 1, center: true), 9);
		Assert.Equal((middle * 2) - 200, layout.MainOffsetOf(1, 400, 2, center: true), 9);
		Assert.Equal(3 * (second.X - 10), layout.MainOffsetOf(1, 400, 3, center: true), 9);

		Assert.Equal(1, layout.NearestSpread(middle));
		Assert.Equal(1, layout.NearestSpread(second.X - 3));
		Assert.Equal(0, layout.NearestSpread(layout.PageBounds(0).X + 5));
		Assert.Equal(2, layout.NearestSpread(1e9));
	}

	/// <summary>
	/// Turned one by one and zoomed in past the view: the view goes to the start of the spread itself (with the padding),
	/// not to the blank start of its place.
	/// </summary>
	[Fact]
	public void Paged_ZoomedOffsetAtTheSpread()
	{
		var layout = new PdfDocumentLayout([A4Landscape, A4Landscape], 300, 10, 8, double.PositiveInfinity, fitHeight: 600, viewHeight: 600, pageLength: 600);
		PdfRect second = layout.PageBounds(1);

		Assert.Equal(600, layout.MainOffsetOf(1, 600, 1, center: true), 9);
		Assert.Equal((second.Y - 10) * 3, layout.MainOffsetOf(1, 600, 3, center: true), 9);
		Assert.Equal(900, layout.SpreadMiddle(1), 9);
		Assert.Equal((600d, 1200d), layout.PlaceOf(1));

		// Only the current page: centred at zoom 1, within the page and its padding when zoomed in
		Assert.Equal((600d, 600d), layout.OffsetsWithin(1, 600, 1));
		(double min, double max) = layout.OffsetsWithin(1, 600, 4);
		Assert.Equal((second.Y * 4) - 10, min, 9);
		Assert.Equal((second.Bottom * 4) + 10 - 600, max, 9);
	}

	/// <summary>
	/// Turned one by one: each spread centred in a place as long as the view, so one spread fills the view and the view
	/// settles exactly on it; the places follow one another without spaces.
	/// </summary>
	[Fact]
	public void Paged_OneSpreadPerView()
	{
		var horizontal = new PdfDocumentLayout([A4, A4, A4], 400, 10, 8, double.PositiveInfinity, fitHeight: 300, direction: PdfPageLayout.Horizontal, viewHeight: 300, pageLength: 400);
		double width = 595 * 280d / 842;

		Assert.True(horizontal.IsPaged);
		Assert.Equal(1200, horizontal.ContentWidth, 9);
		Assert.Equal((400 - width) / 2, horizontal.PageBounds(0).X, 9);
		Assert.Equal(400 + ((400 - width) / 2), horizontal.PageBounds(1).X, 9);
		Assert.Equal(400, horizontal.MainOffsetOf(1, 400, 1, center: true), 9);
		Assert.Equal(400, horizontal.ScrollTopOf(1), 9);
		Assert.Equal(1, horizontal.NearestSpread(600));
		Assert.Equal(1, horizontal.NearestSpread(401));
		Assert.Equal((1, 1), horizontal.PagesIn(new PdfRect(400, 0, 400, 300)));
		Assert.Equal(1, horizontal.NearestPage(410, 150));

		var book = new PdfDocumentLayout([A4, A4, A4], 400, 10, 8, double.PositiveInfinity, fitHeight: 700, spread: PdfPageSpread.Book, viewHeight: 700, pageLength: 700);
		Assert.Equal((2, 1400d), (book.SpreadCount, book.ContentHeight));
		Assert.Equal(700 + ((700 - book.PageBounds(1).Height) / 2), book.PageBounds(1).Y, 9);
		Assert.Equal(700, book.MainOffsetOf(2, 700, 1, center: true), 9);
	}

	/// <summary>
	/// Only the current page shown, fitted to the width: each spread fills the width on its own (a portrait page as wide
	/// as a landscape one), with its own scale for the points of its pages; a page taller than the view makes a longer
	/// place.
	/// </summary>
	[Fact]
	public void FitEachSpread_EveryPageFillsTheWidth()
	{
		var layout = new PdfDocumentLayout([A4, A4Landscape], 400, 10, 8, double.PositiveInfinity, viewHeight: 500, pageLength: 500, fitEachSpread: true);
		PdfRect portrait = layout.PageBounds(0);
		PdfRect landscape = layout.PageBounds(1);

		Assert.Equal((380d, 380d), (Math.Round(portrait.Width, 9), Math.Round(landscape.Width, 9)));
		Assert.Equal(380d / 595, layout.PageScale(0), 9);
		Assert.Equal(380d / 842, layout.PageScale(1), 9);
		Assert.Equal(portrait.Height + 20, layout.PlaceOf(0).End, 9);
		(int page, double x, double y) = layout.PointAt(landscape.X + 38, landscape.Y + 19);
		Assert.Equal((1, 84.2, 42.1), (page, Math.Round(x, 6), Math.Round(y, 6)));
		(double backX, double backY) = layout.ContentPoint(1, 84.2, 42.1);
		Assert.Equal(landscape.X + 38, backX, 6);
		Assert.Equal(landscape.Y + 19, backY, 6);
	}

	/// <summary>
	/// No pages, with spreads and horizontal: nothing to find.
	/// </summary>
	[Fact]
	public void EmptyDocument_NothingFound()
	{
		var layout = new PdfDocumentLayout([], 400, 10, 8, double.PositiveInfinity, direction: PdfPageLayout.Horizontal, spread: PdfPageSpread.Book, viewHeight: 300);

		Assert.Equal((0, 0, 0d), (layout.PageCount, layout.SpreadCount, layout.ContentHeight));
		Assert.Equal((-1, -1, -1, -1), (layout.PageAt(1, 1), layout.NearestPage(1, 1), layout.NearestSpread(1), layout.SpreadOf(0)));
		Assert.Equal((-1, -1), layout.PagesIn(new PdfRect(0, 0, 400, 300)));
		Assert.False(layout.IsEndVisible(new PdfRect(0, 0, 400, 300)));
	}
}
