// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureAppearance.cs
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

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// How a signature looks in its area: optional texts above and below it (e.g. "Signature:" and the date), the space
/// around it, the font. The signature fills the rest of the area, with its shape, centered.
/// </summary>
/// <remarks>
/// The library has no texts of its own: the app gives them, in its language. The fonts are those registered with
/// <see cref="AdvancedPdfOptions.AddFont"/>.
/// </remarks>
public sealed class PdfSignatureAppearance
{
	/// <summary>
	/// The space inside the sides of the area.
	/// </summary>
	private Thickness padding;

	/// <summary>
	/// The space between the signature and the texts.
	/// </summary>
	private double spacing = 4;

	/// <summary>
	/// Gets or sets the text above the signature, or <see langword="null"/> for none.
	/// </summary>
	public PdfSignatureText? Label { get; set; }

	/// <summary>
	/// Gets or sets the text below the signature, or <see langword="null"/> for none.
	/// </summary>
	public PdfSignatureText? Caption { get; set; }

	/// <summary>
	/// Gets or sets a text written across the middle of the signature, over its strokes, or <see langword="null"/> for none:
	/// e.g. <c>"{0:d} · {1}"</c>, the date and the fingerprint of the document. It ties the signature to this document: a
	/// signature copied out of it carries the text with it, and cannot be cut out clean. Give it a translucent color (e.g.
	/// red at 35% opacity) so the signature stays readable; it is made smaller to fit the width of the signature.
	/// </summary>
	public PdfSignatureText? Seal { get; set; }

	/// <summary>
	/// Gets or sets the font of the texts that do not name one (<see cref="PdfSignatureText.FontFamily"/>), as registered with
	/// <see cref="AdvancedPdfOptions.AddFont"/>; <see langword="null"/> for the first font registered.
	/// </summary>
	public string? FontFamily { get; set; }

	/// <summary>
	/// Gets or sets the space between the sides of the area and its content, in points (default none).
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">A side is negative or not a number.</exception>
	public Thickness Padding
	{
		get => this.padding;
		set => this.padding = IsValid(value.Left) && IsValid(value.Top) && IsValid(value.Right) && IsValid(value.Bottom)
			? value
			: throw new ArgumentOutOfRangeException(nameof(value), value, "The padding must be made of numbers not negative.");
	}

	/// <summary>
	/// Gets or sets the space between the signature and the texts, in points (default 4).
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The space is negative or not a number.</exception>
	public double Spacing
	{
		get => this.spacing;
		set => this.spacing = IsValid(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The spacing must be a number not negative.");
	}

	/// <summary>
	/// Gets or sets the culture of the dates and numbers of the texts; <see langword="null"/> for the current culture.
	/// </summary>
	public CultureInfo? Culture { get; set; }

	/// <summary>
	/// Tells whether a length is a number not negative.
	/// </summary>
	/// <param name="value">The length.</param>
	/// <returns><see langword="true"/> when valid.</returns>
	private static bool IsValid(double value) => double.IsFinite(value) && value >= 0;
}
