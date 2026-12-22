// --------------------------------------------------------------------------------------------------------------------
// File:        EveryPagePlacement.cs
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

using LayoutAlignment = Microsoft.Maui.Primitives.LayoutAlignment;

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// Places the signature at the same corner of every page, in one pass: e.g. the initials on each page of a contract
/// (with <see cref="Pages"/> leaving out the last page, signed in full in another pass).
/// </summary>
public sealed class EveryPagePlacement : IPdfMultiSignaturePlacement
{
	/// <summary>
	/// Gets or sets the size of the area on each page, in points (default 90 × 45).
	/// </summary>
	public Size AreaSize { get; set; } = new(90, 45);

	/// <summary>
	/// Gets or sets where the area goes across the page (default the right side).
	/// </summary>
	public LayoutAlignment HorizontalAlignment { get; set; } = LayoutAlignment.End;

	/// <summary>
	/// Gets or sets where the area goes along the page (default the bottom).
	/// </summary>
	public LayoutAlignment VerticalAlignment { get; set; } = LayoutAlignment.End;

	/// <summary>
	/// Gets or sets the space between the area and the sides of the page, in points (default 24).
	/// </summary>
	public Thickness Margin { get; set; } = new(24);

	/// <summary>
	/// Gets or sets which pages are signed, from the page (from 1) and the pages of the document; <see langword="null"/>
	/// for all of them (default). E.g. <c>(page, count) =&gt; page &lt; count</c> leaves out the last page.
	/// </summary>
	public Func<int, int, bool>? Pages { get; set; }

	/// <summary>
	/// Gives the area of the first page chosen.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area, or <see langword="null"/> when no page is chosen.</returns>
	public PdfSignatureTarget? Place(PdfSignatureDocument document) => this.PlaceAll(document).FirstOrDefault();

	/// <summary>
	/// Gives the area of every page chosen, at the same corner of each one (the size of each page as seen counts).
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The areas, page by page.</returns>
	public IReadOnlyList<PdfSignatureTarget> PlaceAll(PdfSignatureDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);
		List<PdfSignatureTarget> targets = [];
		for (int page = 1; page <= document.PageCount; page++)
		{
			if (this.Pages != null && !this.Pages(page, document.PageCount))
			{
				continue;
			}

			Size size = document.GetPageSize(page);
			Thickness margin = this.Margin;
			(double x, double width) = AppendPagePlacement.Align(this.HorizontalAlignment, margin.Left, size.Width - margin.Right, this.AreaSize.Width);
			(double y, double height) = AppendPagePlacement.Align(this.VerticalAlignment, margin.Top, size.Height - margin.Bottom, this.AreaSize.Height);
			if (width > 0 && height > 0)
			{
				targets.Add(new PdfSignatureTarget(page, new Rect(x, y, width, height)));
			}
		}

		return targets;
	}
}
