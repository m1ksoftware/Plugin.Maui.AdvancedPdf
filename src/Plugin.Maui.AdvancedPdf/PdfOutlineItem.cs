// --------------------------------------------------------------------------------------------------------------------
// File:        PdfOutlineItem.cs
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

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// An entry of the outline of a document (its bookmarks), given by <see cref="PdfView.GetOutlineAsync"/>.
/// </summary>
/// <param name="title">The title.</param>
/// <param name="page">The page it opens, from 1; 0 when it opens none (a web address, or a page of another file).</param>
/// <param name="uri">The web address it opens, or <see langword="null"/>.</param>
/// <param name="children">The entries under it.</param>
public sealed class PdfOutlineItem(string title, int page, Uri? uri, IReadOnlyList<PdfOutlineItem> children)
{
	/// <summary>
	/// Gets the title.
	/// </summary>
	public string Title { get; } = title ?? string.Empty;

	/// <summary>
	/// Gets the page it opens, from 1; 0 when it opens none.
	/// </summary>
	public int Page { get; } = page;

	/// <summary>
	/// Gets the web address it opens, or <see langword="null"/>.
	/// </summary>
	public Uri? Uri { get; } = uri;

	/// <summary>
	/// Gets the entries under it.
	/// </summary>
	public IReadOnlyList<PdfOutlineItem> Children { get; } = children ?? [];
}

/// <summary>
/// The arguments of <see cref="PdfView.LinkTapped"/>: a link to a web address (or to another file) was touched. The links
/// to a page of the document move the view without the event.
/// </summary>
/// <param name="uri">The address.</param>
public sealed class PdfLinkTappedEventArgs(Uri uri) : EventArgs
{
	/// <summary>
	/// Gets the address.
	/// </summary>
	public Uri Uri { get; } = uri;

	/// <summary>
	/// Gets or sets a value indicating whether the app handled the link; otherwise the library opens it with the system,
	/// when its scheme is in <see cref="AdvancedPdfOptions.OpenLinkSchemes"/>.
	/// </summary>
	public bool Handled { get; set; }
}
