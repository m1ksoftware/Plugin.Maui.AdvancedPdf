// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureRenderer.cs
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

using System.Globalization;
using Plugin.Maui.AdvancedPdf.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// Draws a signature and its texts in its area, on the page of FreePDF, upright on the page as it is seen.
/// </summary>
internal static class PdfSignatureRenderer
{
	/// <summary>
	/// The smallest size of a text made smaller to fit, in points.
	/// </summary>
	private const double MinimumFontSize = 4;

	/// <summary>
	/// The smallest side of the signature, in points.
	/// </summary>
	private const double MinimumInkSize = 4;

	/// <summary>
	/// The tension of the curves through the points of the strokes (0 straight lines, 1 round).
	/// </summary>
	private const double CurveTension = 0.5;

	/// <summary>
	/// Draws the signature.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="area">The area, on the page as it is seen.</param>
	/// <param name="request">The signature and its appearance.</param>
	/// <param name="signedAt">The time of the signature.</param>
	/// <param name="labelFont">The font of the text above, prepared.</param>
	/// <param name="captionFont">The font of the text below, prepared.</param>
	/// <param name="sealFont">The font of the text across the signature, prepared.</param>
	/// <param name="fingerprint">The fingerprint of the document, the <c>{1}</c> of the texts.</param>
	/// <returns><see cref="PdfSignError.None"/>, or why the signature was not drawn.</returns>
	public static PdfSignError Draw(PdfPage page, Rect area, PdfSignRequest request, DateTimeOffset signedAt, string? labelFont, string? captionFont, string? sealFont, string fingerprint)
	{
		PdfSignatureAppearance appearance = request.Appearance ?? new();
		PdfSignatureInk ink = request.Ink;
		CultureInfo culture = appearance.Culture ?? CultureInfo.CurrentCulture;
		string signer = request.SignerName ?? string.Empty;

		// FreePDF closes what the page drew before in its own graphics state (q … Q) when it appends: a page may leave it
		// changed (tested)
		using XGraphics graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

		// From the page as it is seen to the space of FreePDF (from the top left of the media box, downwards)
		PdfPageSpace space = PdfSignatureDocument.SpaceOf(page);
		var m = space.DisplayToUser();
		graphics.MultiplyTransform(new XMatrix(m.M11, -m.M12, m.M21, -m.M22, m.OffsetX, page.Height.Point - m.OffsetY));

		PreparedText? label;
		PreparedText? caption;
		try
		{
			label = Prepare(graphics, appearance.Label, labelFont, signedAt, fingerprint, signer, culture, area.Width - appearance.Padding.HorizontalThickness);
			caption = Prepare(graphics, appearance.Caption, captionFont, signedAt, fingerprint, signer, culture, area.Width - appearance.Padding.HorizontalThickness);
		}
		catch (InvalidOperationException)
		{
			// FreePDF found no face for the family
			return PdfSignError.FontMissing;
		}

		(Rect labelArea, Rect inkBox, Rect captionArea) = PdfSignatureLayout.Arrange(
			area,
			appearance.Padding,
			appearance.Spacing,
			label?.Height ?? 0,
			caption?.Height ?? 0);
		if (inkBox.Width < MinimumInkSize || inkBox.Height < MinimumInkSize)
		{
			return PdfSignError.AreaTooSmall;
		}

		PdfSignError error = ink.IsImage ? DrawImage(graphics, ink, inkBox) : DrawStrokes(graphics, ink, inkBox);
		if (error != PdfSignError.None)
		{
			return error;
		}

		DrawText(graphics, label, labelArea);
		DrawText(graphics, caption, captionArea);

		// The seal over the strokes, across the middle of the signature: it ties the signature to the document
		if (appearance.Seal != null)
		{
			PreparedText? seal;
			try
			{
				seal = Prepare(graphics, appearance.Seal, sealFont, signedAt, fingerprint, signer, culture, inkBox.Width);
			}
			catch (InvalidOperationException)
			{
				return PdfSignError.FontMissing;
			}

			if (seal != null)
			{
				DrawText(graphics, seal, new Rect(inkBox.X, inkBox.Center.Y - (seal.Height / 2), inkBox.Width, seal.Height));
			}
		}

		return PdfSignError.None;
	}

	/// <summary>
	/// Replaces the spaces of other widths (e.g. the narrow space before "PM" in the times of .NET) with plain spaces: many
	/// fonts do not have them, and would show a box.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with plain spaces.</returns>
	internal static string PlainSpaces(string text)
	{
		if (!text.Any(c => c != ' ' && char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator))
		{
			return text;
		}

		return string.Create(text.Length, text, (span, source) =>
		{
			for (int i = 0; i < source.Length; i++)
			{
				span[i] = char.GetUnicodeCategory(source[i]) == UnicodeCategory.SpaceSeparator ? ' ' : source[i];
			}
		});
	}

	/// <summary>
	/// Gives the text and the font of a line: its size made smaller to fit the width.
	/// </summary>
	/// <param name="graphics">The graphics, to measure.</param>
	/// <param name="text">The line, or <see langword="null"/>.</param>
	/// <param name="family">The family of its font.</param>
	/// <param name="signedAt">The time of the signature.</param>
	/// <param name="fingerprint">The fingerprint of the document.</param>
	/// <param name="signer">The name of the signer.</param>
	/// <param name="culture">The culture of the texts.</param>
	/// <param name="width">The width available.</param>
	/// <returns>The line ready to draw, or <see langword="null"/> without a line.</returns>
	/// <exception cref="InvalidOperationException">The font is missing.</exception>
	private static PreparedText? Prepare(XGraphics graphics, PdfSignatureText? text, string? family, DateTimeOffset signedAt, string fingerprint, string signer, CultureInfo culture, double width)
	{
		if (text == null)
		{
			return null;
		}

		if (family == null)
		{
			throw new InvalidOperationException("No font for the texts of the signature.");
		}

		string value = PlainSpaces(string.Format(culture, text.Text, signedAt, fingerprint, signer));
		double size = Math.Max(MinimumFontSize, text.FontSize);
		var font = new XFont(family, size);
		double measured = graphics.MeasureString(value, font).Width;
		if (measured > width && measured > 0)
		{
			size = Math.Max(MinimumFontSize, size * width / measured);
			font = new XFont(family, size);
		}

		return new(value, font, font.GetHeight(), ToColor(text.Color), text.Alignment);
	}

	/// <summary>
	/// Draws a line of text.
	/// </summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="text">The line, or <see langword="null"/>.</param>
	/// <param name="area">Its area.</param>
	private static void DrawText(XGraphics graphics, PreparedText? text, Rect area)
	{
		if (text == null)
		{
			return;
		}

		XStringFormat format = text.Alignment switch
		{
			TextAlignment.Start => XStringFormats.TopLeft,
			TextAlignment.End => XStringFormats.TopRight,
			_ => XStringFormats.TopCenter,
		};
		graphics.DrawString(text.Value, text.Font, new XSolidBrush(text.Color), new XRect(area.X, area.Y, area.Width, area.Height), format);
	}

	/// <summary>
	/// Draws a picture.
	/// </summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="ink">The signature.</param>
	/// <param name="box">The box of the signature.</param>
	/// <returns><see cref="PdfSignError.None"/>, or <see cref="PdfSignError.InvalidImage"/>.</returns>
	private static PdfSignError DrawImage(XGraphics graphics, PdfSignatureInk ink, Rect box)
	{
		XImage image;
		try
		{
			Stream bytes = System.Runtime.InteropServices.MemoryMarshal.TryGetArray(ink.Image, out ArraySegment<byte> segment)
				? new MemoryStream(segment.Array!, segment.Offset, segment.Count, false)
				: new MemoryStream(ink.Image.ToArray(), false);
			image = XImage.FromStream(bytes);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return PdfSignError.InvalidImage;
		}

		using (image)
		{
			Rect fit = PdfSignatureLayout.Fit(image.PixelWidth, image.PixelHeight, box);
			if (fit.Width <= 0)
			{
				return PdfSignError.InvalidImage;
			}

			graphics.DrawImage(image, fit.X, fit.Y, fit.Width, fit.Height);
		}

		return PdfSignError.None;
	}

	/// <summary>
	/// Draws the strokes of a pen as curves, scaled with the width of the pen.
	/// </summary>
	/// <param name="graphics">The graphics.</param>
	/// <param name="ink">The signature.</param>
	/// <param name="box">The box of the signature.</param>
	/// <returns><see cref="PdfSignError.None"/>.</returns>
	private static PdfSignError DrawStrokes(XGraphics graphics, PdfSignatureInk ink, Rect box)
	{
		RectF bounds = ink.StrokeBounds();
		Rect fit = PdfSignatureLayout.Fit(bounds.Width, bounds.Height, box);
		double scale = fit.Width / bounds.Width;
		XColor color = ToColor(ink.StrokeColor);
		double width = ink.StrokeWidth * scale;
		var pen = new XPen(color, width) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
		var brush = new XSolidBrush(color);

		List<XPoint> points = [];
		foreach (IReadOnlyList<PointF> stroke in ink.Strokes)
		{
			points.Clear();
			foreach (PointF point in stroke)
			{
				var mapped = new XPoint(fit.X + ((point.X - bounds.X) * scale), fit.Y + ((point.Y - bounds.Y) * scale));
				if (points.Count == 0 || points[^1] != mapped)
				{
					points.Add(mapped);
				}
			}

			switch (points.Count)
			{
				case 1:
					graphics.DrawEllipse(brush, points[0].X - (width / 2), points[0].Y - (width / 2), width, width);
					break;
				case 2:
					graphics.DrawLine(pen, points[0], points[1]);
					break;
				default:
					graphics.DrawCurve(pen, [.. points], CurveTension);
					break;
			}
		}

		return PdfSignError.None;
	}

	/// <summary>
	/// Converts a color of .NET MAUI to one of FreePDF.
	/// </summary>
	/// <param name="color">The color.</param>
	/// <returns>The color of FreePDF.</returns>
	private static XColor ToColor(Color? color)
	{
		color ??= Colors.Black;
		return XColor.FromArgb(
			(int)Math.Round(Math.Clamp(color.Alpha, 0, 1) * 255),
			(int)Math.Round(Math.Clamp(color.Red, 0, 1) * 255),
			(int)Math.Round(Math.Clamp(color.Green, 0, 1) * 255),
			(int)Math.Round(Math.Clamp(color.Blue, 0, 1) * 255));
	}

	/// <summary>
	/// A line of text ready to draw.
	/// </summary>
	/// <param name="Value">The text, formatted.</param>
	/// <param name="Font">The font, at the size that fits.</param>
	/// <param name="Height">The height of the line.</param>
	/// <param name="Color">The color.</param>
	/// <param name="Alignment">The alignment.</param>
	private sealed record PreparedText(string Value, XFont Font, double Height, XColor Color, TextAlignment Alignment);
}
