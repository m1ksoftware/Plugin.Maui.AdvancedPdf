// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureTarget.cs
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
/// The area of a signature on a page.
/// </summary>
/// <param name="Page">The page, from 1.</param>
/// <param name="Area">
/// The area, in points, on the page as it is seen: from the top left corner of its visible part (the crop box), after its
/// rotation. The signature is drawn upright in it.
/// </param>
public sealed record PdfSignatureTarget(int Page, Rect Area)
{
	/// <summary>
	/// Gets the full name of the signature field the area comes from, or <see langword="null"/>: kept with the signature
	/// (<see cref="PdfSignatureInfo.FieldName"/>), so the field can be signed again later
	/// (<see cref="ExistingSignaturesPlacement"/>).
	/// </summary>
	public string? FieldName { get; init; }
}
