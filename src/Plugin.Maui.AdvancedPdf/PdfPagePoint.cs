// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPagePoint.cs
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

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// A point on a page of a <see cref="PdfView"/>: the page and the point in points (1/72 inch) from the top left corner of
/// the page as seen (crop box and rotation applied), the space of <see cref="PdfPageTappedEventArgs.Position"/> and of
/// <see cref="Signing.PdfSignatureTarget.Area"/>.
/// </summary>
/// <param name="Page">The page, from 1.</param>
/// <param name="Position">The point on the page, in points (outside the page in the margins around it).</param>
public readonly record struct PdfPagePoint(int Page, Point Position);
