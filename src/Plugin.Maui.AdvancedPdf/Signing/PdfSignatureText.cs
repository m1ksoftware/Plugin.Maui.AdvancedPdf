// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureText.cs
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
/// A line of text next to a signature (<see cref="PdfSignatureAppearance"/>): one line, made smaller when it does not fit
/// the width of the area.
/// </summary>
public sealed class PdfSignatureText
{
	/// <summary>
	/// The size of the font.
	/// </summary>
	private double fontSize = 10;

	/// <summary>
	/// The color.
	/// </summary>
	private Color color = Colors.Black;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfSignatureText"/> class.
	/// </summary>
	/// <param name="text">
	/// The text: a composite format where <c>{0}</c> is the time of the signature (<see cref="PdfSignRequest.SignedAt"/>),
	/// <c>{1}</c> the fingerprint of the document (<see cref="PdfSignResult.DocumentFingerprint"/>) and <c>{2}</c> the name
	/// of the signer (<see cref="PdfSignRequest.SignerName"/>), e.g. <c>"Signed on {0:d} at {0:t}"</c>, <c>"Document {1}"</c>
	/// or <c>"Signed by {2}"</c>; braces written twice for a brace.
	/// </param>
	/// <exception cref="ArgumentException">The text is not a valid composite format with those arguments.</exception>
	public PdfSignatureText(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		try
		{
			_ = string.Format(System.Globalization.CultureInfo.InvariantCulture, text, DateTimeOffset.UnixEpoch, "0000-0000-0000-0000", "Name");
		}
		catch (FormatException exception)
		{
			throw new ArgumentException("The text is not a valid composite format: write braces twice ({{ }}) and use only {0}, {1} and {2}.", nameof(text), exception);
		}

		this.Text = text;
	}

	/// <summary>
	/// Gets the text, a composite format where <c>{0}</c> is the time of the signature, <c>{1}</c> the fingerprint of the
	/// document and <c>{2}</c> the name of the signer.
	/// </summary>
	public string Text { get; }

	/// <summary>
	/// Gets or sets the size of the font, in points (default 10): the largest size, made smaller to fit.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The size is not a positive number.</exception>
	public double FontSize
	{
		get => this.fontSize;
		set => this.fontSize = double.IsFinite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The size of the font must be a positive number.");
	}

	/// <summary>
	/// Gets or sets the font, as registered with <see cref="AdvancedPdfOptions.AddFont"/>; <see langword="null"/> for the
	/// font of the appearance (<see cref="PdfSignatureAppearance.FontFamily"/>).
	/// </summary>
	public string? FontFamily { get; set; }

	/// <summary>
	/// Gets or sets the color (default black).
	/// </summary>
	public Color Color
	{
		get => this.color;
		set => this.color = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>
	/// Gets or sets the alignment across the area (default centered).
	/// </summary>
	public TextAlignment Alignment { get; set; } = TextAlignment.Center;
}
