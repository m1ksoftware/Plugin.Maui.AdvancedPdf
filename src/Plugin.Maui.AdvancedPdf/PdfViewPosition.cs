// --------------------------------------------------------------------------------------------------------------------
// File:        PdfViewPosition.cs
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

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// Where a <see cref="PdfView"/> is in its document: the page at the top of the view, the point of that page at the top
/// left corner of the view and the zoom. Saved with <see cref="ToString"/> (e.g. in the preferences of the app) and
/// restored with <see cref="TryParse"/> and <see cref="PdfView.GoTo"/>, to reopen a document where the user left it.
/// </summary>
/// <remarks>
/// The point is in points on the page as seen, so the position holds on another screen, width or orientation.
/// </remarks>
/// <param name="Page">The page at the top of the view, from 1.</param>
/// <param name="X">The point of the page at the left side of the view, in points (negative in the margin left of the page).</param>
/// <param name="Y">The point of the page at the top side of the view, in points (negative in the space above the page).</param>
/// <param name="Zoom">The zoom, 1 for the pages fitted (<see cref="PdfView.ZoomMode"/>).</param>
public sealed record PdfViewPosition(int Page, double X, double Y, double Zoom)
{
	/// <summary>
	/// The prefix of the text of a position, with its version.
	/// </summary>
	private const string Prefix = "pdfpos1";

	/// <summary>
	/// Gives a position from its text (<see cref="ToString"/>).
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="position">The position, or <see langword="null"/> when the text is not one.</param>
	/// <returns><see langword="true"/> when the text is a position.</returns>
	public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out PdfViewPosition? position)
	{
		position = null;
		string[] parts = (text ?? string.Empty).Split(';');
		if (parts.Length != 5 || parts[0] != Prefix
			|| !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int page) || page < 1
			|| !TryParseNumber(parts[2], out double x) || !TryParseNumber(parts[3], out double y)
			|| !TryParseNumber(parts[4], out double zoom) || zoom <= 0)
		{
			return false;
		}

		position = new PdfViewPosition(page, x, y, zoom);
		return true;
	}

	/// <summary>
	/// Gives the text of the position, to save it: the same in every culture.
	/// </summary>
	/// <returns>The text, e.g. <c>pdfpos1;3;0;120.5;1.5</c>.</returns>
	public override string ToString()
		=> string.Join(';', Prefix, Page.ToString(CultureInfo.InvariantCulture), Number(X), Number(Y), Number(Zoom));

	/// <summary>
	/// Writes a number, rounded to a hundredth.
	/// </summary>
	/// <param name="value">The number.</param>
	/// <returns>The text.</returns>
	private static string Number(double value) => Math.Round(value, 2).ToString("R", CultureInfo.InvariantCulture);

	/// <summary>
	/// Reads a finite number.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The number.</param>
	/// <returns><see langword="true"/> when it is a finite number.</returns>
	private static bool TryParseNumber(string text, out double value)
		=> double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
