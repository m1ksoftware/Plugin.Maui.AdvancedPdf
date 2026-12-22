// --------------------------------------------------------------------------------------------------------------------
// File:        IPdfMultiSignaturePlacement.cs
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
/// Chooses several places for the same signature in a document, signed together in one pass: e.g. every signature field
/// (<see cref="AllSignatureFieldsPlacement"/>), or the bottom of every page with a rule of the app.
/// </summary>
public interface IPdfMultiSignaturePlacement : IPdfSignaturePlacement
{
	/// <summary>
	/// Chooses the areas of the signature. It can change the document through it, as <see cref="IPdfSignaturePlacement.Place"/>.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The areas, in the order they are signed; none when this document has no place for the signature.</returns>
	IReadOnlyList<PdfSignatureTarget> PlaceAll(PdfSignatureDocument document);
}
