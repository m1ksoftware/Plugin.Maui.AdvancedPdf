// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureLayoutTests.cs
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

using Plugin.Maui.AdvancedPdf.Signing;
using Plugin.Maui.AdvancedPdf.Text;
using LayoutAlignment = Microsoft.Maui.Primitives.LayoutAlignment;

namespace Plugin.Maui.AdvancedPdf.Tests.Signing;

/// <summary>
/// Tests of the geometry of the signatures: the parts of the area, the fit of the signature, the alignment of the area
/// on a new page, the strokes and the transformation from the page as seen to the user space.
/// </summary>
public sealed class PdfSignatureLayoutTests
{
	/// <summary>
	/// The texts at the top and at the bottom inside the padding, the signature between them with the spacing; without
	/// texts the signature takes everything.
	/// </summary>
	[Fact]
	public void Arrange_TextsAndSignature()
	{
		(Rect label, Rect ink, Rect caption) = PdfSignatureLayout.Arrange(new Rect(10, 20, 200, 100), new Thickness(5), 4, 12, 10);
		(Rect noLabel, Rect all, Rect noCaption) = PdfSignatureLayout.Arrange(new Rect(10, 20, 200, 100), new Thickness(0), 4, 0, 0);

		Assert.Equal(new Rect(15, 25, 190, 12), label);
		Assert.Equal(new Rect(15, 41, 190, 60), ink);
		Assert.Equal(new Rect(15, 105, 190, 10), caption);
		Assert.Equal(new Rect(10, 20, 200, 100), all);
		Assert.Equal(0, noLabel.Height);
		Assert.Equal(0, noCaption.Height);
	}

	/// <summary>
	/// The signature as large as it fits, with its shape, centered; nothing for an empty content.
	/// </summary>
	[Fact]
	public void Fit_ShapeKeptAndCentered()
	{
		Assert.Equal(new Rect(0, 25, 200, 50), PdfSignatureLayout.Fit(400, 100, new Rect(0, 0, 200, 100)));
		Assert.Equal(new Rect(75, 0, 50, 100), PdfSignatureLayout.Fit(1, 2, new Rect(0, 0, 200, 100)));
		Assert.Equal(Rect.Zero, PdfSignatureLayout.Fit(0, 10, new Rect(0, 0, 200, 100)));
	}

	/// <summary>
	/// The area on a new page: aligned within the margins, never larger than the space between them.
	/// </summary>
	[Fact]
	public void Align_WithinTheMargins()
	{
		Assert.Equal((335.0, 220.0), AppendPagePlacement.Align(LayoutAlignment.End, 40, 555, 220));
		Assert.Equal((40.0, 220.0), AppendPagePlacement.Align(LayoutAlignment.Start, 40, 555, 220));
		Assert.Equal((187.5, 220.0), AppendPagePlacement.Align(LayoutAlignment.Center, 40, 555, 220));
		Assert.Equal((40.0, 515.0), AppendPagePlacement.Align(LayoutAlignment.Fill, 40, 555, 220));
		Assert.Equal((40.0, 515.0), AppendPagePlacement.Align(LayoutAlignment.End, 40, 555, 900));
	}

	/// <summary>
	/// The area of the strokes with the width of the pen; points not finite and empty strokes left out; no stroke refused.
	/// </summary>
	[Fact]
	public void Strokes_BoundsAndValidation()
	{
		PdfSignatureInk ink = PdfSignatureInk.FromStrokes([[new(10, 20), new(110, 70)], [], [new(float.NaN, 0)]], 4);

		Assert.Single(ink.Strokes);
		Assert.Equal(new RectF(8, 18, 104, 54), ink.StrokeBounds());
		Assert.Throws<ArgumentException>(() => PdfSignatureInk.FromStrokes([[]]));
		Assert.Throws<ArgumentException>(() => PdfSignatureInk.FromStrokes([[new(1, 1)]], 0));
		Assert.Throws<ArgumentException>(() => PdfSignatureInk.FromImage([]));
	}

	/// <summary>
	/// The spaces of other widths (the narrow one before "PM" in the times of .NET, the one that does not break) become
	/// plain spaces, which every font has.
	/// </summary>
	[Fact]
	public void Texts_PlainSpaces()
	{
		Assert.Equal("5:05 PM, 11 dic", PdfSignatureRenderer.PlainSpaces("5:05\u202FPM,\u00A011\u2009dic"));
		Assert.Equal("plain", PdfSignatureRenderer.PlainSpaces("plain"));
	}

	/// <summary>
	/// From the page as seen to the user space and back, on cropped pages in every rotation.
	/// </summary>
	/// <param name="rotation">The rotation of the page.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(90)]
	[InlineData(180)]
	[InlineData(270)]
	public void DisplayToUser_InverseOfToDisplay(int rotation)
	{
		var space = new PdfPageSpace(50, 40, 545, 800, rotation);
		var m = space.DisplayToUser();

		foreach ((double x, double y) in new[] { (0.0, 0.0), (10.0, 300.0), (200.0, 35.5) })
		{
			double ux = (x * m.M11) + (y * m.M21) + m.OffsetX;
			double uy = (x * m.M12) + (y * m.M22) + m.OffsetY;
			(double backX, double backY) = space.ToDisplay(ux, uy);

			Assert.Equal(x, backX, 6);
			Assert.Equal(y, backY, 6);
		}
	}
}
