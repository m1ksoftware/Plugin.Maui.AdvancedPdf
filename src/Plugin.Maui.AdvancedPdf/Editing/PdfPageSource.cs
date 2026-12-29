// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPageSource.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-29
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

using System.Globalization;
using System.Text;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// The pages of a document to add to another one (<see cref="PdfEdit.InsertPages"/>, <see cref="PdfEditor.MergeAsync"/>). A
/// path is a source too: <c>PdfEditor.MergeAsync([first, second], output)</c>.
/// </summary>
/// <param name="Path">The document.</param>
public sealed record PdfPageSource(string Path)
{
	/// <summary>
	/// Gets the password of the owner of a protected document.
	/// </summary>
	public string? Password { get; init; }

	/// <summary>
	/// Gets the pages, from 1, in the order they are added (each one once, also when given twice); <see langword="null"/>
	/// (default) for all.
	/// </summary>
	public IEnumerable<int>? Pages { get; init; }

	/// <summary>
	/// Gets a value indicating whether the entries of the outline that lead to the pages are added to the outline of the
	/// document (default <see langword="true"/>).
	/// </summary>
	public bool KeepOutline { get; init; } = true;

	/// <summary>
	/// Gets the title of an entry of the outline that opens the first page added and holds the others, e.g. the name of the
	/// file; <see langword="null"/> (default) for none.
	/// </summary>
	public string? OutlineTitle { get; init; }

	/// <summary>
	/// Makes a source of every page of a document that is not protected.
	/// </summary>
	/// <param name="path">The document.</param>
	public static implicit operator PdfPageSource(string path) => new(path);

	/// <summary>
	/// Writes the source as a text, without the password: it could end in a log.
	/// </summary>
	/// <param name="builder">Receives the text.</param>
	/// <returns><see langword="true"/>: there is something to write.</returns>
	private bool PrintMembers(StringBuilder builder)
	{
		builder.Append(CultureInfo.InvariantCulture, $"{nameof(this.Path)} = {this.Path}, {nameof(this.Password)} = {(this.Password == null ? "none" : "***")}, {nameof(this.Pages)} = {(this.Pages == null ? "all" : string.Join(' ', this.Pages))}, {nameof(this.KeepOutline)} = {this.KeepOutline}, {nameof(this.OutlineTitle)} = {this.OutlineTitle}");
		return true;
	}
}
