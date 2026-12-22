// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureLayout.cs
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

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// The layout of a signature in its area: the texts above and below, the signature between them with its shape.
/// </summary>
internal static class PdfSignatureLayout
{
	/// <summary>
	/// Divides the area among the texts and the signature.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <param name="padding">The space inside its sides.</param>
	/// <param name="spacing">The space between the signature and each text.</param>
	/// <param name="labelHeight">The height of the text above, 0 for none.</param>
	/// <param name="captionHeight">The height of the text below, 0 for none.</param>
	/// <returns>The area of each part (the signature empty when no space is left).</returns>
	public static (Rect Label, Rect Ink, Rect Caption) Arrange(Rect area, Thickness padding, double spacing, double labelHeight, double captionHeight)
	{
		double left = area.X + padding.Left;
		double width = Math.Max(0, area.Width - padding.HorizontalThickness);
		double top = area.Y + padding.Top;
		double bottom = area.Bottom - padding.Bottom;
		spacing = Math.Max(0, spacing);

		var label = new Rect(left, top, width, Math.Max(0, labelHeight));
		var caption = new Rect(left, bottom - Math.Max(0, captionHeight), width, Math.Max(0, captionHeight));
		double inkTop = labelHeight > 0 ? label.Bottom + spacing : top;
		double inkBottom = captionHeight > 0 ? caption.Y - spacing : bottom;
		return (label, new Rect(left, inkTop, width, Math.Max(0, inkBottom - inkTop)), caption);
	}

	/// <summary>
	/// Fits a content in a box: as large as it fits, with its shape, centered.
	/// </summary>
	/// <param name="width">The width of the content.</param>
	/// <param name="height">The height of the content.</param>
	/// <param name="box">The box.</param>
	/// <returns>The area of the content; empty for an empty content or box.</returns>
	public static Rect Fit(double width, double height, Rect box)
	{
		if (!(width > 0) || !(height > 0) || box.Width <= 0 || box.Height <= 0)
		{
			return Rect.Zero;
		}

		double scale = Math.Min(box.Width / width, box.Height / height);
		double w = width * scale;
		double h = height * scale;
		return new(box.X + ((box.Width - w) / 2), box.Y + ((box.Height - h) / 2), w, h);
	}
}
