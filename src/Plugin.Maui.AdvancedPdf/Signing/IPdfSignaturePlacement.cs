// --------------------------------------------------------------------------------------------------------------------
// File:        IPdfSignaturePlacement.cs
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
/// Chooses where a signature goes in a document: the library has <see cref="AppendPagePlacement"/>,
/// <see cref="SignatureFieldPlacement"/>, <see cref="AnnotationPlacement"/>, <see cref="FixedAreaPlacement"/> and
/// <see cref="FallbackPlacement"/>; an app can write its own rule.
/// </summary>
public interface IPdfSignaturePlacement
{
	/// <summary>
	/// Chooses the area of the signature. It can change the document through it: add a page, remove the field or the
	/// annotation that marked the place.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area, or <see langword="null"/> when this document has no place for the signature.</returns>
	PdfSignatureTarget? Place(PdfSignatureDocument document);
}
