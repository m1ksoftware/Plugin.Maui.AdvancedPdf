// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPageArrangement.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-22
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

namespace Plugin.Maui.AdvancedPdf.Layout;

/// <summary>
/// How a <see cref="PdfView"/> arranges its pages: their direction, how many side by side, and how it moves from page to
/// page.
/// </summary>
/// <param name="Layout">The direction of the pages (<see cref="PdfView.PageLayout"/>).</param>
/// <param name="Spread">How many pages side by side (<see cref="PdfView.PageSpread"/>).</param>
/// <param name="Mode">How the view moves from page to page (<see cref="PdfView.PageMode"/>).</param>
internal readonly record struct PdfPageArrangement(PdfPageLayout Layout, PdfPageSpread Spread, PdfPageMode Mode)
{
	/// <summary>
	/// Gets a value indicating whether one page (or pair) at a time fills the view: every mode but
	/// <see cref="PdfPageMode.Continuous"/>.
	/// </summary>
	public bool IsPaged => Mode != PdfPageMode.Continuous;

	/// <summary>
	/// Gets a value indicating whether a swipe at zoom 1 turns the page.
	/// </summary>
	public bool Swipes => Mode is PdfPageMode.Snap or PdfPageMode.SinglePage;

	/// <summary>
	/// Gets a value indicating whether only the current page is shown: the view stays within it.
	/// </summary>
	public bool IsSingle => Mode is PdfPageMode.SinglePage or PdfPageMode.SinglePageNoSwipe;

	/// <summary>
	/// Gets the arrangement of a view.
	/// </summary>
	/// <param name="view">The view.</param>
	/// <returns>Its arrangement.</returns>
	public static PdfPageArrangement Of(PdfView view) => new(view.PageLayout, view.PageSpread, view.PageMode);
}
