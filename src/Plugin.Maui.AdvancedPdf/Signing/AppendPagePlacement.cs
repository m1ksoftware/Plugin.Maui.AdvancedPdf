// --------------------------------------------------------------------------------------------------------------------
// File:        AppendPagePlacement.cs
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

using LayoutAlignment = Microsoft.Maui.Primitives.LayoutAlignment;

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// Places the signature on a new page at the end of the document, in an area aligned to the page within its margins
/// (default: the bottom right corner).
/// </summary>
public sealed class AppendPagePlacement : IPdfSignaturePlacement
{
	/// <summary>
	/// The size of an A4 page, for a document without pages.
	/// </summary>
	private static readonly Size A4 = new(595, 842);

	/// <summary>
	/// Gets or sets the size of the new page, in points; <see langword="null"/> (default) for the size of the last page as
	/// it is seen.
	/// </summary>
	public Size? PageSize { get; set; }

	/// <summary>
	/// Gets or sets the size of the area of the signature (texts included), in points (default 220 × 110).
	/// </summary>
	public Size AreaSize { get; set; } = new(220, 110);

	/// <summary>
	/// Gets or sets the alignment of the area across the page (default <see cref="LayoutAlignment.End"/>;
	/// <see cref="LayoutAlignment.Fill"/> takes the width between the margins).
	/// </summary>
	public LayoutAlignment HorizontalAlignment { get; set; } = LayoutAlignment.End;

	/// <summary>
	/// Gets or sets the alignment of the area down the page (default <see cref="LayoutAlignment.End"/>;
	/// <see cref="LayoutAlignment.Fill"/> takes the height between the margins).
	/// </summary>
	public LayoutAlignment VerticalAlignment { get; set; } = LayoutAlignment.End;

	/// <summary>
	/// Gets or sets the margins of the page, in points (default 40).
	/// </summary>
	public Thickness Margin { get; set; } = new(40);

	/// <summary>
	/// Adds the page and gives the area on it.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area on the new page.</returns>
	public PdfSignatureTarget? Place(PdfSignatureDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);
		Size size = this.PageSize ?? (document.PageCount > 0 ? document.GetPageSize(document.PageCount) : A4);
		int page = document.AddPage(size);
		Thickness margin = this.Margin;
		(double x, double width) = Align(this.HorizontalAlignment, margin.Left, size.Width - margin.Right, this.AreaSize.Width);
		(double y, double height) = Align(this.VerticalAlignment, margin.Top, size.Height - margin.Bottom, this.AreaSize.Height);
		return new(page, new(x, y, width, height));
	}

	/// <summary>
	/// Aligns a side of the area between two margins.
	/// </summary>
	/// <param name="alignment">The alignment.</param>
	/// <param name="start">The first margin.</param>
	/// <param name="end">The second margin.</param>
	/// <param name="length">The length asked.</param>
	/// <returns>The start and the length of the side.</returns>
	internal static (double Start, double Length) Align(LayoutAlignment alignment, double start, double end, double length)
	{
		double available = Math.Max(0, end - start);
		if (alignment == LayoutAlignment.Fill)
		{
			return (start, available);
		}

		length = Math.Min(Math.Max(0, length), available);
		return alignment switch
		{
			LayoutAlignment.Start => (start, length),
			LayoutAlignment.Center => (start + ((available - length) / 2), length),
			_ => (end - length, length),
		};
	}
}
