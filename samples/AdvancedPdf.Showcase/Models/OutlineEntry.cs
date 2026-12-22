// --------------------------------------------------------------------------------------------------------------------
// File:        OutlineEntry.cs
// Project:     AdvancedPdf.Showcase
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

namespace AdvancedPdf.Showcase.Models;

/// <summary>
/// An entry of the outline in the list of the panel, indented by its level.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Page">The page, from 1; 0 for an entry that opens no page (a web address).</param>
/// <param name="Level">The level, from 0.</param>
public sealed record OutlineEntry(string Title, int Page, int Level)
{
	/// <summary>
	/// Gets the space before the title.
	/// </summary>
	public Thickness Indent => new(20 + (this.Level * 18), 12, 20, 12);

	/// <summary>
	/// Gets the page as shown at the end of the row.
	/// </summary>
	public string PageText => this.Page > 0 ? this.Page.ToString(System.Globalization.CultureInfo.CurrentCulture) : "↗";

	/// <summary>
	/// Gets a value indicating whether the entry is of the first level (bold).
	/// </summary>
	public bool IsTopLevel => this.Level == 0;
}
