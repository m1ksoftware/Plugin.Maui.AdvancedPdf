// --------------------------------------------------------------------------------------------------------------------
// File:        PdfEditResult.cs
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
/// Why a document was not edited, or not read.
/// </summary>
public enum PdfEditError
{
	/// <summary>
	/// It went well.
	/// </summary>
	None,

	/// <summary>
	/// The file is not a PDF document, or it is damaged.
	/// </summary>
	Unreadable,

	/// <summary>
	/// The document needs a password.
	/// </summary>
	PasswordRequired,

	/// <summary>
	/// The password is wrong.
	/// </summary>
	WrongPassword,

	/// <summary>
	/// The password opens the document but does not allow to change it, nor to take its pages: the one of the owner is
	/// needed.
	/// </summary>
	OwnerPasswordRequired,

	/// <summary>
	/// The document has a digital signature, which would stop being valid
	/// (<see cref="PdfEditOptions.AllowInvalidatingDigitalSignatures"/>).
	/// </summary>
	DigitallySigned,

	/// <summary>
	/// The document has no such page, or the new order does not have every page once.
	/// </summary>
	PageNotFound,

	/// <summary>
	/// No page would be left.
	/// </summary>
	NoPagesLeft,

	/// <summary>
	/// The form has no such field (<see cref="PdfEditResult.FieldName"/>).
	/// </summary>
	FieldNotFound,

	/// <summary>
	/// The field is read only (<see cref="PdfEditOptions.AllowReadOnlyFields"/>).
	/// </summary>
	FieldReadOnly,

	/// <summary>
	/// The field cannot have the value: it is not one of its options, it is too long, or the field is a button or a
	/// signature.
	/// </summary>
	InvalidValue,

	/// <summary>
	/// A value of the form cannot be drawn on its page with the fonts there are: register a font with its letters
	/// (<see cref="AdvancedPdfOptions.AddFont"/>).
	/// </summary>
	FontMissing,

	/// <summary>
	/// The files could not be read or written, or the document has something the library cannot change
	/// (<see cref="PdfEditResult.Exception"/>).
	/// </summary>
	Failed,
}

/// <summary>
/// How a document is edited.
/// </summary>
public sealed record PdfEditOptions
{
	/// <summary>
	/// Gets the password of the owner of a protected document, which stays protected as it is unless the edit changes its
	/// protection (<see cref="PdfEdit.SetSecurity"/>).
	/// </summary>
	public string? Password { get; init; }

	/// <summary>
	/// Gets a value indicating whether a document with a digital signature may be edited, or its pages taken, which makes the
	/// signature not valid (default <see langword="false"/>).
	/// </summary>
	public bool AllowInvalidatingDigitalSignatures { get; init; }

	/// <summary>
	/// Gets a value indicating whether the fields that the form marks as read only may be filled too (default
	/// <see langword="false"/>): they stay read only for the readers.
	/// </summary>
	public bool AllowReadOnlyFields { get; init; }

	/// <summary>
	/// Gets the font, registered with <see cref="AdvancedPdfOptions.AddFont"/>, for the values with letters that the font of
	/// their field does not have; <see langword="null"/> (default) for the first one registered.
	/// </summary>
	public string? FontFamily { get; init; }

	/// <summary>
	/// Writes the options as a text, without the password: it could end in a log.
	/// </summary>
	/// <param name="builder">Receives the text.</param>
	/// <returns><see langword="true"/>: there is something to write.</returns>
	private bool PrintMembers(StringBuilder builder)
	{
		builder.Append(CultureInfo.InvariantCulture, $"{nameof(this.Password)} = {(this.Password == null ? "none" : "***")}, {nameof(this.AllowInvalidatingDigitalSignatures)} = {this.AllowInvalidatingDigitalSignatures}, {nameof(this.AllowReadOnlyFields)} = {this.AllowReadOnlyFields}, {nameof(this.FontFamily)} = {this.FontFamily}");
		return true;
	}
}

/// <summary>
/// How an edit went.
/// </summary>
/// <param name="Error">Why the document was not written; <see cref="PdfEditError.None"/> when it was.</param>
/// <param name="Exception">The exception, when there was one.</param>
public sealed record PdfEditResult(PdfEditError Error, Exception? Exception = null)
{
	/// <summary>
	/// Gets a value indicating whether the document was written.
	/// </summary>
	public bool Succeeded => this.Error == PdfEditError.None;

	/// <summary>
	/// Gets the pages of the document written; 0 when it was not.
	/// </summary>
	public int PageCount { get; init; }

	/// <summary>
	/// Gets the document whose pages could not be taken (<see cref="PdfPageSource.Path"/>), or <see langword="null"/> when the
	/// error is of the document edited.
	/// </summary>
	public string? SourcePath { get; init; }

	/// <summary>
	/// Gets the field that could not be filled, or <see langword="null"/>.
	/// </summary>
	public string? FieldName { get; init; }

	/// <summary>
	/// Gets the fields that got another name, because the document already had a field with the same one.
	/// </summary>
	public IReadOnlyList<PdfRenamedField> RenamedFields { get; init; } = [];

	/// <summary>
	/// Gets a value indicating whether the value of a field was written without how it looks, because no font has its letters
	/// (<see cref="AdvancedPdfOptions.AddFont"/>) or the form gives no drawing for it: some readers draw it themselves, others
	/// show the field as it was.
	/// </summary>
	public bool LacksAppearance { get; init; }
}

/// <summary>
/// A field that got another name when its page was added to a document with a field of the same name.
/// </summary>
/// <param name="SourcePath">The document it comes from.</param>
/// <param name="Name">Its name there.</param>
/// <param name="NewName">Its name in the document written.</param>
public sealed record PdfRenamedField(string SourcePath, string Name, string NewName);
