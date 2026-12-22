// --------------------------------------------------------------------------------------------------------------------
// File:        PdfThumbnailLayout.cs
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
/// The sizes of a thumbnail of a page (<see cref="PdfThumbnail"/>): the size it asks to the layout, with the shape of the
/// page, and the bitmap that fills its box without changing that shape.
/// </summary>
internal static class PdfThumbnailLayout
{
	/// <summary>
	/// The shape of a page not known yet (the document is opening): A4 portrait.
	/// </summary>
	public static readonly PdfSize DefaultPage = new(595, 842);

	/// <summary>
	/// Gives the size of a thumbnail: the width it gets (or asks) and the height of the page at that width; when the height
	/// is too much, the height it gets and the width of the page at that height.
	/// </summary>
	/// <param name="page">The size of the page, in points; empty for <see cref="DefaultPage"/>.</param>
	/// <param name="widthConstraint">The width available (infinite when free).</param>
	/// <param name="heightConstraint">The height available (infinite when free).</param>
	/// <param name="widthRequest">The width asked by the app, or a negative value.</param>
	/// <param name="heightRequest">The height asked by the app, or a negative value.</param>
	/// <param name="defaultWidth">The width without constraints and requests.</param>
	/// <returns>The size.</returns>
	public static PdfSize Measure(PdfSize page, double widthConstraint, double heightConstraint, double widthRequest, double heightRequest, double defaultWidth)
	{
		if (page.Width <= 0 || page.Height <= 0)
		{
			page = DefaultPage;
		}

		double ratio = page.Height / page.Width;
		if (widthRequest >= 0 && heightRequest >= 0)
		{
			return new(widthRequest, heightRequest);
		}

		if (widthRequest >= 0)
		{
			return new(widthRequest, widthRequest * ratio);
		}

		if (heightRequest >= 0)
		{
			return new(heightRequest / ratio, heightRequest);
		}

		bool freeWidth = double.IsInfinity(widthConstraint) || double.IsNaN(widthConstraint);
		bool freeHeight = double.IsInfinity(heightConstraint) || double.IsNaN(heightConstraint);
		double width = freeWidth ? (freeHeight ? defaultWidth : heightConstraint / ratio) : widthConstraint;
		double height = width * ratio;
		if (!freeHeight && height > heightConstraint)
		{
			height = heightConstraint;
			width = height / ratio;
		}

		return new(Math.Max(0, width), Math.Max(0, height));
	}

	/// <summary>
	/// Gives the bitmap of a page in a box: as large as it fits, with the shape of the page.
	/// </summary>
	/// <param name="page">The size of the page, in points.</param>
	/// <param name="width">The width of the box, in pixels.</param>
	/// <param name="height">The height of the box, in pixels.</param>
	/// <returns>The size of the bitmap, in whole pixels (at least 1 × 1); empty for an empty page or box.</returns>
	public static (int Width, int Height) Fit(PdfSize page, double width, double height)
	{
		if (page.Width <= 0 || page.Height <= 0 || width < 1 || height < 1)
		{
			return (0, 0);
		}

		double scale = Math.Min(width / page.Width, height / page.Height);
		return (Math.Max(1, (int)Math.Round(page.Width * scale)), Math.Max(1, (int)Math.Round(page.Height * scale)));
	}
}
