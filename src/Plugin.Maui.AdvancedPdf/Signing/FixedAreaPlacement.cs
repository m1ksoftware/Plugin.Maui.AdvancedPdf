// --------------------------------------------------------------------------------------------------------------------
// File:        FixedAreaPlacement.cs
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
/// Places the signature in an area chosen by the app, on a page of the document.
/// </summary>
/// <param name="page">The page, from 1; a negative number counts from the end (-1 is the last page).</param>
/// <param name="area">The area, in points, on the page as it is seen (<see cref="PdfSignatureTarget.Area"/>).</param>
public sealed class FixedAreaPlacement(int page, Rect area) : IPdfSignaturePlacement
{
	/// <summary>
	/// Gets the page, from 1; a negative number counts from the end.
	/// </summary>
	public int Page { get; } = page;

	/// <summary>
	/// Gets the area, in points, on the page as it is seen.
	/// </summary>
	public Rect Area { get; } = area;

	/// <summary>
	/// Gives the area, when the document has the page.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area, or <see langword="null"/> when there is no such page.</returns>
	public PdfSignatureTarget? Place(PdfSignatureDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);
		int page = this.Page < 0 ? document.PageCount + 1 + this.Page : this.Page;
		return page >= 1 && page <= document.PageCount ? new(page, this.Area) : null;
	}
}
