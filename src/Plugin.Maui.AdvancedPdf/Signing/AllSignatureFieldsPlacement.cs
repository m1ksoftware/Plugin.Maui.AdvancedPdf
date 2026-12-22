// --------------------------------------------------------------------------------------------------------------------
// File:        AllSignatureFieldsPlacement.cs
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

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// Places the signature in every empty signature field of the document (AcroForm <c>/FT /Sig</c> without a value), in one
/// pass: e.g. a contract with a field on each page. A field shown on several pages (one widget per page) is signed on
/// each of them. Fields with a digital signature are never used.
/// </summary>
public sealed class AllSignatureFieldsPlacement : IPdfMultiSignaturePlacement
{
	/// <summary>
	/// Gets or sets which fields are signed, by their full name or anything else of the field; <see langword="null"/> for
	/// every empty signature field (default).
	/// </summary>
	public Func<PdfFormField, bool>? Filter { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the fields are removed once signed (default), so the readers do not offer to
	/// sign them again; otherwise they stay, empty, over the signature.
	/// </summary>
	public bool RemoveFields { get; set; } = true;

	/// <summary>
	/// Chooses the first field, as <see cref="SignatureFieldPlacement"/> would: used when signed as a single placement.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area of the first field, or <see langword="null"/> without empty signature fields.</returns>
	public PdfSignatureTarget? Place(PdfSignatureDocument document) => this.PlaceAll(document).FirstOrDefault();

	/// <summary>
	/// Chooses the areas of every empty signature field shown on a page, page by page, and removes the fields when asked.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The areas; none without empty signature fields.</returns>
	public IReadOnlyList<PdfSignatureTarget> PlaceAll(PdfSignatureDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);
		List<PdfFormField> fields =
		[
			.. document.Fields
				.Where(f => f.IsSignature && !f.IsSigned && f.Page > 0 && f.Area.Width > 0 && f.Area.Height > 0 && (this.Filter?.Invoke(f) ?? true))
				.OrderBy(f => f.Page)
				.ThenBy(f => f.Area.Y)
				.ThenBy(f => f.Area.X),
		];
		List<PdfSignatureTarget> targets = [.. fields.Select(f => new PdfSignatureTarget(f.Page, f.Area) { FieldName = f.Name })];

		// Removed after reading every area: a field with widgets on several pages is removed once, with all of them
		if (this.RemoveFields)
		{
			foreach (PdfFormField field in fields.DistinctBy(f => f.Field))
			{
				document.RemoveField(field);
			}
		}

		return targets;
	}
}
