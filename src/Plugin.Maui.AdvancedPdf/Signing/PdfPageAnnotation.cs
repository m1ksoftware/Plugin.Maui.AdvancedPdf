// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPageAnnotation.cs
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

using PdfSharp.Pdf;

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// An annotation of a page (a rectangle, a note, a stamp…), e.g. drawn by who prepared the document to mark the place of
/// the signature.
/// </summary>
public sealed class PdfPageAnnotation
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PdfPageAnnotation"/> class.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="subtype">The kind, without the slash.</param>
	/// <param name="name">The name (<c>/NM</c>), or empty.</param>
	/// <param name="contents">The text (<c>/Contents</c>), or empty.</param>
	/// <param name="area">The area on the page as seen.</param>
	/// <param name="dictionary">The dictionary of the annotation.</param>
	internal PdfPageAnnotation(int page, string subtype, string name, string contents, Rect area, PdfDictionary dictionary)
	{
		this.Page = page;
		this.Subtype = subtype;
		this.Name = name;
		this.Contents = contents;
		this.Area = area;
		this.Dictionary = dictionary;
	}

	/// <summary>
	/// Gets the page, from 1.
	/// </summary>
	public int Page { get; }

	/// <summary>
	/// Gets the kind, as in the PDF without the slash: <c>Square</c>, <c>FreeText</c>, <c>Stamp</c>, <c>Text</c>,
	/// <c>Widget</c>…
	/// </summary>
	public string Subtype { get; }

	/// <summary>
	/// Gets the name given to the annotation (<c>/NM</c>), or an empty text.
	/// </summary>
	public string Name { get; }

	/// <summary>
	/// Gets the text of the annotation (<c>/Contents</c>), or an empty text.
	/// </summary>
	public string Contents { get; }

	/// <summary>
	/// Gets the area, in points, on the page as it is seen (<see cref="PdfSignatureTarget.Area"/>).
	/// </summary>
	public Rect Area { get; }

	/// <summary>
	/// Gets the dictionary of the annotation.
	/// </summary>
	internal PdfDictionary Dictionary { get; }
}
