// --------------------------------------------------------------------------------------------------------------------
// File:        PdfFormField.cs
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
/// A field of the form of a document, as seen on one of its pages (a field shown on more pages appears once per page).
/// </summary>
public sealed class PdfFormField
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PdfFormField"/> class.
	/// </summary>
	/// <param name="name">The full name.</param>
	/// <param name="kind">The kind (<c>Sig</c>, <c>Tx</c>, <c>Btn</c>, <c>Ch</c>).</param>
	/// <param name="isSigned">Whether the field has a value.</param>
	/// <param name="page">The page, from 1; 0 when not shown on a page.</param>
	/// <param name="area">The area on the page as seen.</param>
	/// <param name="field">The dictionary of the field.</param>
	/// <param name="widget">The dictionary of its widget on the page.</param>
	internal PdfFormField(string name, string kind, bool isSigned, int page, Rect area, PdfDictionary field, PdfDictionary widget)
	{
		this.Name = name;
		this.Kind = kind;
		this.IsSigned = isSigned;
		this.Page = page;
		this.Area = area;
		this.Field = field;
		this.Widget = widget;
	}

	/// <summary>
	/// Gets the full name of the field: the names of its parents and its own, separated by dots.
	/// </summary>
	public string Name { get; }

	/// <summary>
	/// Gets the kind of the field, as in the PDF: <c>Sig</c> (signature), <c>Tx</c> (text), <c>Btn</c> (button), <c>Ch</c>
	/// (choice); empty when not given.
	/// </summary>
	public string Kind { get; }

	/// <summary>
	/// Gets a value indicating whether the field is a signature field.
	/// </summary>
	public bool IsSignature => this.Kind == "Sig";

	/// <summary>
	/// Gets a value indicating whether the field has a value: for a signature field, a digital signature.
	/// </summary>
	public bool IsSigned { get; }

	/// <summary>
	/// Gets the page, from 1; 0 when the field is not shown on a page.
	/// </summary>
	public int Page { get; }

	/// <summary>
	/// Gets the area of the field, in points, on the page as it is seen (<see cref="PdfSignatureTarget.Area"/>).
	/// </summary>
	public Rect Area { get; }

	/// <summary>
	/// Gets the dictionary of the field.
	/// </summary>
	internal PdfDictionary Field { get; }

	/// <summary>
	/// Gets the dictionary of the widget of the field on its page (the field itself when they are merged).
	/// </summary>
	internal PdfDictionary Widget { get; }
}
