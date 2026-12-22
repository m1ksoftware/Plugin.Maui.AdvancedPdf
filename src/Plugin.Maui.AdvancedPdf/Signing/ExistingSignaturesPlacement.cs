// --------------------------------------------------------------------------------------------------------------------
// File:        ExistingSignaturesPlacement.cs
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
/// Signs again where earlier signatures of this library are, removing them first: a signature done again, also in a
/// signature field signed before (the field was removed by then, its signature keeps its name,
/// <see cref="PdfSignatureInfo.FieldName"/>). Only the signatures recorded by this library are found
/// (<see cref="PdfSignatureDocument.GetSignatures"/>).
/// </summary>
public sealed class ExistingSignaturesPlacement : IPdfMultiSignaturePlacement
{
	/// <summary>
	/// Gets or sets which earlier signatures are replaced, e.g. <c>s =&gt; s.FieldName == "Customer"</c> or
	/// <c>s =&gt; s.SignerName == "Mario Rossi"</c>; <see langword="null"/> for every signature of the library.
	/// </summary>
	public Func<PdfSignatureInfo, bool>? Filter { get; set; }

	/// <summary>
	/// Gives the area of the first signature chosen, removed.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area, or <see langword="null"/> when no signature is chosen.</returns>
	public PdfSignatureTarget? Place(PdfSignatureDocument document) => this.PlaceAll(document).FirstOrDefault();

	/// <summary>
	/// Gives the areas of the signatures chosen (with the names of their fields), and removes them from the document.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The areas; none when no signature is chosen.</returns>
	public IReadOnlyList<PdfSignatureTarget> PlaceAll(PdfSignatureDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);
		List<PdfSignatureInfo> chosen = [.. document.GetSignatures().Where(s => this.Filter?.Invoke(s) ?? true)];
		foreach (PdfSignatureInfo signature in chosen)
		{
			document.RemoveSignature(signature);
		}

		return [.. chosen.Select(s => new PdfSignatureTarget(s.Page, s.Area) { FieldName = s.FieldName })];
	}
}
