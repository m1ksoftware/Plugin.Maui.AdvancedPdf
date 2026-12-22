// --------------------------------------------------------------------------------------------------------------------
// File:        SignatureFieldPlacement.cs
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
/// Places the signature in an empty signature field of the form of the document (<c>/FT /Sig</c>), prepared by who made
/// the document: the field with a name, or the first one not signed.
/// </summary>
/// <remarks>
/// The signature is drawn on the page in the area of the field. The field is then removed (default): the document looks
/// the same, and readers do not offer to sign it again. A field with a digital signature is never used.
/// </remarks>
public sealed class SignatureFieldPlacement : IPdfSignaturePlacement
{
	/// <summary>
	/// Gets or sets the full name of the field (<see cref="PdfFormField.Name"/>); <see langword="null"/> (default) for the
	/// first empty signature field shown on a page.
	/// </summary>
	public string? FieldName { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the field is removed from the form after the signature is drawn in its area
	/// (default <see langword="true"/>).
	/// </summary>
	public bool RemoveField { get; set; } = true;

	/// <summary>
	/// Finds the field and gives its area.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area of the field, or <see langword="null"/> without such an empty field.</returns>
	public PdfSignatureTarget? Place(PdfSignatureDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);
		PdfFormField? field = document.Fields.FirstOrDefault(f =>
			f.IsSignature
			&& !f.IsSigned
			&& f.Page > 0
			&& f.Area.Width > 0
			&& f.Area.Height > 0
			&& (this.FieldName == null || string.Equals(f.Name, this.FieldName, StringComparison.Ordinal)));
		if (field == null)
		{
			return null;
		}

		if (this.RemoveField)
		{
			document.RemoveField(field);
		}

		return new(field.Page, field.Area) { FieldName = field.Name };
	}
}
