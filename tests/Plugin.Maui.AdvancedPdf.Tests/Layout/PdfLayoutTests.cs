// --------------------------------------------------------------------------------------------------------------------
// File:        PdfLayoutTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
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

using Plugin.Maui.AdvancedPdf.Layout;

namespace Plugin.Maui.AdvancedPdf.Tests.Layout;

/// <summary>
/// Tests of <see cref="PdfDocumentLayout"/>, <see cref="PdfViewport"/> and <see cref="PdfTiling"/>: the pages one under
/// the other, the zoom and the scrolling within the content, the tiles of the zoomed pages.
/// </summary>
public sealed class PdfLayoutTests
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
	/// The widest page fills the width within the padding; the others keep their relative size, centred; a space between
	/// the pages and the padding around them.
	/// </summary>
	[Fact]
	public void Layout_WidestPageFillsTheWidth()
	{
		var layout = new PdfDocumentLayout([A4, A4Landscape], viewWidth: 400, padding: 10, spacing: 8, maxPageWidth: double.PositiveInfinity);

		Assert.Equal(380d / 842, layout.Scale, 9);
		PdfRect portrait = layout.PageBounds(0);
		PdfRect landscape = layout.PageBounds(1);
		Assert.Equal((380d, 10d), (landscape.Width, landscape.X), new Tolerance());
		Assert.Equal(595 * layout.Scale, portrait.Width, 9);
		Assert.Equal((400 - portrait.Width) / 2, portrait.X, 9);
		Assert.Equal(10, portrait.Y);
		Assert.Equal(portrait.Bottom + 8, landscape.Y, 9);
		Assert.Equal(landscape.Bottom + 10, layout.ContentHeight, 9);
	}

	/// <summary>
	/// On a wide view the pages are not wider than the limit, and stay centred.
	/// </summary>
	[Fact]
	public void Layout_MaxPageWidth()
	{
		var layout = new PdfDocumentLayout([A4], viewWidth: 1200, padding: 16, spacing: 8, maxPageWidth: 800);

		Assert.Equal(800, layout.PageBounds(0).Width, 9);
		Assert.Equal(200, layout.PageBounds(0).X, 9);
	}

	/// <summary>
	/// No pages, or pages without size: nothing to show and nothing to divide by.
	/// </summary>
	[Fact]
	public void Layout_EmptyCases()
	{
		var empty = new PdfDocumentLayout([], 400, 10, 8, double.PositiveInfinity);
		Assert.Equal((0, 0d, -1, (-1, -1)), (empty.PageCount, empty.ContentHeight, empty.PageAt(10), empty.PagesIn(0, 100)));

		var flat = new PdfDocumentLayout([new PdfSize(0, 0)], 400, 10, 8, double.PositiveInfinity);
		Assert.Equal(0, flat.Scale);
	}

	/// <summary>
	/// The page at a height, also in the space between two pages (the one above) and past the ends.
	/// </summary>
	[Fact]
	public void Layout_PageAt()
	{
		var layout = new PdfDocumentLayout([A4, A4, A4], 400, 10, 8, double.PositiveInfinity);
		double gap = layout.PageBounds(0).Bottom + 4;

		Assert.Equal([0, 0, 0, 1, 2, 2], new[] { -50, 0, gap, layout.PageBounds(1).Y + 1, layout.PageBounds(2).Bottom - 1, 1e9 }.Select(y => layout.PageAt(y)));
	}

	/// <summary>
	/// The pages a band touches; a band in the space between two pages touches none.
	/// </summary>
	[Fact]
	public void Layout_PagesIn()
	{
		var layout = new PdfDocumentLayout([A4, A4, A4], 400, 10, 8, double.PositiveInfinity);
		PdfRect first = layout.PageBounds(0);
		PdfRect second = layout.PageBounds(1);

		Assert.Equal((0, 0), layout.PagesIn(0, first.Bottom - 1));
		Assert.Equal((0, 1), layout.PagesIn(first.Bottom - 1, second.Y + 1));
		Assert.Equal((-1, -1), layout.PagesIn(first.Bottom + 1, second.Y - 1));
		Assert.Equal((0, 2), layout.PagesIn(-100, layout.ContentHeight + 100));
		Assert.Equal((-1, -1), layout.PagesIn(50, 50));
	}

	/// <summary>
	/// The scroll position of a page: the page at the top with the padding above it.
	/// </summary>
	[Fact]
	public void Layout_ScrollTopOf()
	{
		var layout = new PdfDocumentLayout([A4, A4], 400, 10, 8, double.PositiveInfinity);

		Assert.Equal(0, layout.ScrollTopOf(0));
		Assert.Equal(layout.PageBounds(1).Y - 10, layout.ScrollTopOf(1), 9);
		Assert.Equal(layout.ScrollTopOf(1), layout.ScrollTopOf(9), 9);
	}

	/// <summary>
	/// The view never goes past the content; a content smaller than the view is centred; the zoom stays in its limits.
	/// </summary>
	[Fact]
	public void Viewport_Clamped()
	{
		var content = new PdfSize(400, 2000);
		var view = new PdfSize(400, 800);

		Assert.Equal(new PdfViewport(1, 0, 1200), new PdfViewport(1, 50, 5000).Clamped(content, view, 1, 5));
		Assert.Equal(new PdfViewport(1, 0, 0), new PdfViewport(1, -20, -30).Clamped(content, view, 1, 5));
		Assert.Equal(new PdfViewport(5, 1600, 0), new PdfViewport(9, 1e6, 0).Clamped(content, view, 1, 5));
		Assert.Equal(new PdfViewport(1, 0, -200), new PdfViewport(0.5, 0, 0).Clamped(new PdfSize(400, 400), view, 1, 5));
	}

	/// <summary>
	/// Zooming keeps the point under the fingers where it was.
	/// </summary>
	[Fact]
	public void Viewport_ZoomAtKeepsThePoint()
	{
		var start = new PdfViewport(1, 0, 300);
		PdfViewport zoomed = start.ZoomAt(2, 100, 200);

		// The content point under the focus, before and after
		Assert.Equal((100d, 500d), ((start.OffsetX + 100) / start.Zoom, (start.OffsetY + 200) / start.Zoom));
		Assert.Equal((100d, 500d), ((zoomed.OffsetX + 100) / zoomed.Zoom, (zoomed.OffsetY + 200) / zoomed.Zoom));
	}

	/// <summary>
	/// The double tap zooms in on the point from the fitted pages and goes back from a zoom.
	/// </summary>
	[Fact]
	public void Viewport_DoubleTapped()
	{
		Assert.Equal(2.5, PdfViewport.Start.DoubleTapped(100, 100, 2.5).Zoom);
		Assert.Equal(1, new PdfViewport(2.5, 300, 300).DoubleTapped(100, 100, 2.5).Zoom);
		Assert.Equal(1, new PdfViewport(4, 300, 300).DoubleTapped(100, 100, 2.5).Zoom);
	}

	/// <summary>
	/// The content shown and a content rectangle in the view, at a zoom.
	/// </summary>
	[Fact]
	public void Viewport_VisibleContentAndToView()
	{
		var viewport = new PdfViewport(2, 100, 400);

		Assert.Equal(new PdfRect(50, 200, 200, 400), viewport.VisibleContent(new PdfSize(400, 800)));
		Assert.Equal(new PdfRect(-80, -380, 200, 100), viewport.ToView(new PdfRect(10, 10, 100, 50)));
	}

	/// <summary>
	/// The tiles of a zoomed page in the view, smaller at the sides of the page; none when the page is out of the view.
	/// </summary>
	[Fact]
	public void Tiling_Visible()
	{
		// A page of 1000 x 700 pixels, its top left corner 100 pixels above and left of the view of 600 x 600
		List<PdfTile> tiles = PdfTiling.Visible(3, new PdfRect(-100, -100, 1000, 700), new PdfRect(0, 0, 600, 600), 256);

		Assert.Equal([(0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1), (0, 2), (1, 2), (2, 2)], tiles.Select(tile => (tile.Column, tile.Row)));
		Assert.All(tiles, tile => Assert.Equal(3, tile.Page));
		Assert.Equal(new PdfRect(512, 512, 256, 188), tiles[^1].Bounds);
		Assert.Empty(PdfTiling.Visible(0, new PdfRect(700, 0, 100, 100), new PdfRect(0, 0, 600, 600), 256));
		Assert.Empty(PdfTiling.Visible(0, new PdfRect(0, 0, 100, 100), new PdfRect(0, 0, 600, 600), 0));
	}

	/// <summary>
	/// Compares pairs of numbers with a tolerance.
	/// </summary>
	private sealed class Tolerance : IEqualityComparer<(double, double)>
	{
		/// <inheritdoc/>
		public bool Equals((double, double) x, (double, double) y) => Math.Abs(x.Item1 - y.Item1) < 1e-9 && Math.Abs(x.Item2 - y.Item2) < 1e-9;

		/// <inheritdoc/>
		public int GetHashCode((double, double) obj) => 0;
	}
}
