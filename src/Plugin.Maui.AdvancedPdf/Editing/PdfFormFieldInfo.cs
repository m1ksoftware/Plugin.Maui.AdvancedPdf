// --------------------------------------------------------------------------------------------------------------------
// File:        PdfFormFieldInfo.cs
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
/// The kind of a field of a form.
/// </summary>
public enum PdfFormFieldKind
{
	/// <summary>
	/// Another kind, which the library does not know.
	/// </summary>
	Unknown,

	/// <summary>
	/// A text, on one line or more (<see cref="PdfFormFieldInfo.IsMultiline"/>).
	/// </summary>
	Text,

	/// <summary>
	/// A check box.
	/// </summary>
	CheckBox,

	/// <summary>
	/// A group of radio buttons, one for each option.
	/// </summary>
	RadioButtons,

	/// <summary>
	/// A list that opens, with a text to write too when <see cref="PdfFormFieldInfo.AllowsOtherValues"/>.
	/// </summary>
	ComboBox,

	/// <summary>
	/// A list always open.
	/// </summary>
	ListBox,

	/// <summary>
	/// A button, without a value.
	/// </summary>
	PushButton,

	/// <summary>
	/// A field for a signature.
	/// </summary>
	Signature,
}

/// <summary>
/// A field of the form of a document (<see cref="PdfDocumentDetails.Fields"/>).
/// </summary>
/// <param name="Name">The full name: the names of its parents and its own, separated by dots.</param>
/// <param name="Kind">The kind.</param>
public sealed record PdfFormFieldInfo(string Name, PdfFormFieldKind Kind)
{
	/// <summary>
	/// Gets the description of the field for the people who fill it, when it has one.
	/// </summary>
	public string? Description { get; init; }

	/// <summary>
	/// Gets the value: the text, or the option selected or checked (<see cref="PdfFormFieldOption.Value"/>); the first one of
	/// <see cref="Values"/>. <see langword="null"/> when the field is empty.
	/// </summary>
	public string? Value => this.Values.Count > 0 ? this.Values[0] : null;

	/// <summary>
	/// Gets the values: more than one only for a list where several options can be selected.
	/// </summary>
	public IReadOnlyList<string> Values { get; init; } = [];

	/// <summary>
	/// Gets the options of a list or of a group of buttons; for a check box, what its value is when checked.
	/// </summary>
	public IReadOnlyList<PdfFormFieldOption> Options { get; init; } = [];

	/// <summary>
	/// Gets where the field is on the pages: one place for each button of a group, more than one also for a field shown
	/// again on other pages.
	/// </summary>
	public IReadOnlyList<PdfFormFieldPlace> Places { get; init; } = [];

	/// <summary>
	/// Gets a value indicating whether a check box is checked.
	/// </summary>
	public bool IsChecked => this.Kind == PdfFormFieldKind.CheckBox && this.Value != null;

	/// <summary>
	/// Gets a value indicating whether the form asks not to change the field (<see cref="PdfEditOptions.AllowReadOnlyFields"/>).
	/// </summary>
	public bool IsReadOnly { get; init; }

	/// <summary>
	/// Gets a value indicating whether the form asks to fill the field. The library does not check it.
	/// </summary>
	public bool IsRequired { get; init; }

	/// <summary>
	/// Gets a value indicating whether a text can have more lines.
	/// </summary>
	public bool IsMultiline { get; init; }

	/// <summary>
	/// Gets a value indicating whether a text is a password, shown as asterisks.
	/// </summary>
	public bool IsPassword { get; init; }

	/// <summary>
	/// Gets a value indicating whether a combo box takes also a text that is not one of its options.
	/// </summary>
	public bool AllowsOtherValues { get; init; }

	/// <summary>
	/// Gets the most characters of a text, or <see langword="null"/> without a limit.
	/// </summary>
	public int? MaxLength { get; init; }

	/// <summary>
	/// Writes the field as a text, without its value when it is a password: it could end in a log.
	/// </summary>
	/// <param name="builder">Receives the text.</param>
	/// <returns><see langword="true"/>: there is something to write.</returns>
	private bool PrintMembers(StringBuilder builder)
	{
		builder.Append(CultureInfo.InvariantCulture, $"{nameof(this.Name)} = {this.Name}, {nameof(this.Kind)} = {this.Kind}, {nameof(this.Value)} = {(this.Value == null ? "none" : this.IsPassword ? "***" : this.Value)}, {nameof(this.IsReadOnly)} = {this.IsReadOnly}, {nameof(this.IsRequired)} = {this.IsRequired}");
		return true;
	}
}

/// <summary>
/// An option of a field.
/// </summary>
/// <param name="Value">The value it gives to the field.</param>
/// <param name="Text">The text the document shows for it.</param>
public sealed record PdfFormFieldOption(string Value, string Text);

/// <summary>
/// A place of a field on a page.
/// </summary>
/// <param name="Page">The page, from 1.</param>
/// <param name="Area">The area, in points on the page as seen.</param>
/// <param name="Option">The option of a button of a group, or of a check box; <see langword="null"/> for the other fields.</param>
/// <param name="IsVisible">Whether the field is shown there.</param>
public sealed record PdfFormFieldPlace(int Page, Rect Area, string? Option, bool IsVisible);

/// <summary>
/// A field found at a point of a page (<see cref="PdfDocumentDetails.FieldAt"/>).
/// </summary>
/// <param name="Field">The field.</param>
/// <param name="Place">Its place there, with the option of the button touched.</param>
public sealed record PdfFormFieldHit(PdfFormFieldInfo Field, PdfFormFieldPlace Place);
