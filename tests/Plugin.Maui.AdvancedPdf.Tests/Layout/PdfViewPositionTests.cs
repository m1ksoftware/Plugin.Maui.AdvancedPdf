// --------------------------------------------------------------------------------------------------------------------
// File:        PdfViewPositionTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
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

using System.Globalization;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Text;

namespace Plugin.Maui.AdvancedPdf.Tests.Layout;

/// <summary>
/// Tests of the position of the view (<see cref="PdfViewPosition"/>), of the fit of the whole page, of the points of the
/// pages in the layout, of the end of the document and of the inverse of <see cref="PdfPageSpace"/>.
/// </summary>
public sealed class PdfViewPositionTests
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
	/// A position is written the same in every culture and read back.
	/// </summary>
	[Fact]
	public void Position_RoundTripsInEveryCulture()
	{
		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");
			var position = new PdfViewPosition(3, -12.345, 120.5, 1.75);

			string text = position.ToString();

			Assert.Equal("pdfpos1;3;-12.35;120.5;1.75", text);
			Assert.True(PdfViewPosition.TryParse(text, out PdfViewPosition? read));
			Assert.Equal(new PdfViewPosition(3, -12.35, 120.5, 1.75), read);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	/// <summary>
	/// Texts that are not positions are refused.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("pdfpos1;0;0;0;1")]
	[InlineData("pdfpos1;2;0;0;0")]
	[InlineData("pdfpos1;2;NaN;0;1")]
	[InlineData("pdfpos2;2;0;0;1")]
	[InlineData("pdfpos1;2;0;0")]
	public void Position_InvalidTextsRefused(string? text)
	{
		Assert.False(PdfViewPosition.TryParse(text, out PdfViewPosition? position));
		Assert.Null(position);
	}

	/// <summary>
	/// The fit of the whole page: the tallest page fits the height of the view, so a portrait page on a wide view is
	/// smaller than fitted to the width.
	/// </summary>
	[Fact]
	public void FitPage_TallestPageFitsTheHeight()
	{
		var width = new PdfDocumentLayout([A4, A4], viewWidth: 800, padding: 10, spacing: 8, maxPageWidth: double.PositiveInfinity);
		var page = new PdfDocumentLayout([A4, A4], viewWidth: 800, padding: 10, spacing: 8, maxPageWidth: double.PositiveInfinity, fitHeight: 600);

		Assert.Equal(780d / 595, width.Scale, 9);
		Assert.Equal(580d / 842, page.Scale, 9);
		Assert.Equal(580, page.PageBounds(0).Height, 9);
		Assert.Equal((800 - page.PageBounds(0).Width) / 2, page.PageBounds(0).X, 9);

		// A landscape page on a tall view: the width is the limit, as when fitted to the width
		var landscape = new PdfDocumentLayout([A4Landscape], viewWidth: 400, padding: 10, spacing: 8, maxPageWidth: double.PositiveInfinity, fitHeight: 900);
		Assert.Equal(380d / 842, landscape.Scale, 9);
	}

	/// <summary>
	/// A point of the content gives the page that starts above it and the point on it, and back; in the space between
	/// two pages the point is past the bottom of the upper page.
	/// </summary>
	[Fact]
	public void PointAt_RoundTripsWithContentPoint()
	{
		var layout = new PdfDocumentLayout([A4, A4Landscape, A4], viewWidth: 400, padding: 10, spacing: 8, maxPageWidth: double.PositiveInfinity);
		PdfRect second = layout.PageBounds(1);

		(int page, double x, double y) = layout.PointAt(second.X + 38, second.Y + 19);
		Assert.Equal(1, page);
		Assert.Equal(38 / layout.Scale, x, 9);
		Assert.Equal(19 / layout.Scale, y, 9);
		Assert.Equal((second.X + 38, second.Y + 19), layout.ContentPoint(page, x, y), new Tolerance());

		(int gapPage, _, double gapY) = layout.PointAt(10, second.Y - 4);
		Assert.Equal(0, gapPage);
		Assert.True(gapY > A4.Height);

		(int above, _, double aboveY) = layout.PointAt(0, 0);
		Assert.Equal(0, above);
		Assert.True(aboveY < 0);
	}

	/// <summary>
	/// The end is seen when the bottom of the last page is in view.
	/// </summary>
	[Fact]
	public void IsEndVisible_AtTheBottomOfTheLastPage()
	{
		var layout = new PdfDocumentLayout([A4, A4], viewWidth: 400, padding: 10, spacing: 8, maxPageWidth: double.PositiveInfinity);
		double bottom = layout.PageBounds(1).Bottom;

		Assert.False(layout.IsEndVisible(bottom - 5));
		Assert.True(layout.IsEndVisible(bottom));
		Assert.True(layout.IsEndVisible(layout.ContentHeight));
		Assert.False(new PdfDocumentLayout([], 400, 10, 8, double.PositiveInfinity).IsEndVisible(1000));
	}

	/// <summary>
	/// The point of the page as seen goes back to the user space on every rotation, also on a cropped page.
	/// </summary>
	/// <param name="rotation">The rotation of the page.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(90)]
	[InlineData(180)]
	[InlineData(270)]
	public void PageSpace_ToUserIsTheInverseOfToDisplay(int rotation)
	{
		var space = new PdfPageSpace(20, 30, 520, 830, rotation);

		(double x, double y) = space.ToDisplay(100, 700);
		(double userX, double userY) = space.ToUser(x, y);

		Assert.Equal(100, userX, 9);
		Assert.Equal(700, userY, 9);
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
