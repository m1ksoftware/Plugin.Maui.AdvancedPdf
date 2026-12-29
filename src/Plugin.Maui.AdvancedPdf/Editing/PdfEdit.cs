// --------------------------------------------------------------------------------------------------------------------
// File:        PdfEdit.cs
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

using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// The changes of a document, applied together by <see cref="PdfEditor"/>: the document is read and written once.
/// </summary>
/// <remarks>
/// <para>
/// The changes are applied in the order they are asked, each one to the document as the ones before left it: after
/// <c>DeletePages(1)</c>, page 1 is the one that was page 2. When one of them cannot be done nothing is written.
/// </para>
/// <para>
/// <code>
/// var edit = new PdfEdit()
///     .RotatePages(90, 2, 3)
///     .DeletePages(5)
///     .FillField("name", "Ada Lovelace")
///     .FlattenForm();
/// PdfEditResult result = await PdfEditor.ApplyAsync(edit, input, output);
/// </code>
/// </para>
/// </remarks>
public sealed class PdfEdit
{
	/// <summary>
	/// The largest side of a page, in points: 200 inches, the most the readers show.
	/// </summary>
	private const double MaxPageSide = 14400;

	/// <summary>
	/// The changes, in order.
	/// </summary>
	private readonly List<Action<PdfEditSession>> changes = [];

	/// <summary>
	/// Gets how many changes were asked.
	/// </summary>
	public int Count => this.changes.Count;

	/// <summary>
	/// Gets the protection asked for the document written.
	/// </summary>
	internal PdfOutputSecurity Security { get; private set; } = PdfOutputSecurity.Unchanged;

	/// <summary>
	/// Turns pages clockwise, from how they are now.
	/// </summary>
	/// <param name="degrees">The degrees: a multiple of 90, also negative.</param>
	/// <param name="pages">The pages, from 1.</param>
	/// <returns>This edit.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The degrees are not a multiple of 90.</exception>
	public PdfEdit RotatePages(int degrees, params IEnumerable<int> pages)
	{
		ArgumentNullException.ThrowIfNull(pages);
		int[] turned = [.. pages];
		return this.Rotate(degrees, _ => turned);
	}

	/// <summary>
	/// Turns every page clockwise, from how it is now.
	/// </summary>
	/// <param name="degrees">The degrees: a multiple of 90, also negative.</param>
	/// <returns>This edit.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The degrees are not a multiple of 90.</exception>
	public PdfEdit RotateAllPages(int degrees) => this.Rotate(degrees, session => Enumerable.Range(1, session.PageCount));

	/// <summary>
	/// Deletes pages, with their annotations and their fields. What leads to them (the outline, the links) goes too, and
	/// nothing of them is left in the file.
	/// </summary>
	/// <param name="pages">The pages, from 1, as they are before the first one is deleted.</param>
	/// <returns>This edit.</returns>
	/// <remarks>
	/// Pages can share a list of images and fonts: the ones no page left uses go too, unless the content of a page cannot be
	/// decoded, to tell which ones it uses.
	/// </remarks>
	public PdfEdit DeletePages(params IEnumerable<int> pages)
	{
		ArgumentNullException.ThrowIfNull(pages);
		int[] deleted = [.. pages];
		return this.Add(session => session.DeletePages(deleted));
	}

	/// <summary>
	/// Moves a page.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="to">The page it becomes, from 1.</param>
	/// <returns>This edit.</returns>
	public PdfEdit MovePage(int page, int to) => this.Add(session => session.MovePage(page, to));

	/// <summary>
	/// Puts the pages in another order, e.g. the one of a list the user changed by dragging.
	/// </summary>
	/// <param name="order">Every page of the document, once, in the new order: <c>[3, 1, 2]</c> puts the third page first.</param>
	/// <returns>This edit.</returns>
	public PdfEdit ArrangePages(params IEnumerable<int> order)
	{
		ArgumentNullException.ThrowIfNull(order);
		int[] arranged = [.. order];
		return this.Add(session => session.ArrangePages(arranged));
	}

	/// <summary>
	/// Inserts an empty page.
	/// </summary>
	/// <param name="at">The page it becomes, from 1; one more than the pages to add it at the end.</param>
	/// <param name="size">Its size, in points; <see langword="null"/> (default) for the one of the page before it.</param>
	/// <returns>This edit.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The size is not positive, or is of more than 14,400 points (200 inches).</exception>
	public PdfEdit InsertBlankPage(int at, Size? size = null)
	{
		if (size is { } asked && !(asked is { Width: > 0 and <= MaxPageSide, Height: > 0 and <= MaxPageSide }))
		{
			throw new ArgumentOutOfRangeException(nameof(size), size, "The sides of a page must be positive and of 14,400 points at most.");
		}

		return this.Add(session => session.InsertBlankPage(at, size));
	}

	/// <summary>
	/// Inserts pages of another document, with their annotations, their fields and the entries of the outline that lead to
	/// them.
	/// </summary>
	/// <param name="at">The page the first one becomes, from 1; one more than the pages to add them at the end.</param>
	/// <param name="source">The document and its pages; a path for all of them.</param>
	/// <returns>This edit.</returns>
	public PdfEdit InsertPages(int at, PdfPageSource source)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentException.ThrowIfNullOrEmpty(source.Path);
		PdfPageSource taken = source with { Pages = source.Pages == null ? null : [.. source.Pages] };
		return this.Add(session => session.InsertPages(at, taken));
	}

	/// <summary>
	/// Adds pages of another document at the end (<see cref="InsertPages"/>).
	/// </summary>
	/// <param name="source">The document and its pages; a path for all of them.</param>
	/// <returns>This edit.</returns>
	public PdfEdit AppendPages(PdfPageSource source)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentException.ThrowIfNullOrEmpty(source.Path);
		PdfPageSource taken = source with { Pages = source.Pages == null ? null : [.. source.Pages] };
		return this.Add(session => session.InsertPages(session.PageCount + 1, taken));
	}

	/// <summary>
	/// Writes the value of a field of the form (<see cref="PdfDocumentDetails.Fields"/>).
	/// </summary>
	/// <param name="name">The full name of the field.</param>
	/// <param name="value">
	/// The value: the text of a text field; one of the options of a list or of a group of buttons
	/// (<see cref="PdfFormFieldOption.Value"/>, or its text); for a check box the one of its option when checked.
	/// <see langword="null"/> or empty to clear the field.
	/// </param>
	/// <returns>This edit.</returns>
	/// <remarks>
	/// The scripts of the form do not run: a field that a script computes from others must be filled too
	/// (<see cref="PdfEditOptions.AllowReadOnlyFields"/>). A list with more values selected is left with this one. A password
	/// (<see cref="PdfFormFieldInfo.IsPassword"/>) is drawn as asterisks, but who opens the file can read it: protect the
	/// document, or do not write it.
	/// </remarks>
	public PdfEdit FillField(string name, string? value)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		return this.Add(session => session.Form.Fill(name, value));
	}

	/// <summary>
	/// Checks or clears a check box of the form.
	/// </summary>
	/// <param name="name">The full name of the field.</param>
	/// <param name="isChecked">Whether it is checked.</param>
	/// <returns>This edit.</returns>
	public PdfEdit FillField(string name, bool isChecked)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		return this.Add(session => session.Form.Check(name, isChecked));
	}

	/// <summary>
	/// Writes the values of several fields of the form (<see cref="FillField(string, string?)"/>).
	/// </summary>
	/// <param name="values">The values, by full name of the field.</param>
	/// <returns>This edit.</returns>
	public PdfEdit FillFields(IEnumerable<KeyValuePair<string, string?>> values)
	{
		ArgumentNullException.ThrowIfNull(values);
		foreach ((string name, string? value) in values)
		{
			this.FillField(name, value);
		}

		return this;
	}

	/// <summary>
	/// Makes the form part of the pages: every field is drawn on its page as it looks and stops being a field, so its value
	/// cannot be changed any more.
	/// </summary>
	/// <returns>This edit.</returns>
	public PdfEdit FlattenForm() => this.Add(session => session.FlattenForm());

	/// <summary>
	/// Changes the title, the author and the other data of the document.
	/// </summary>
	/// <param name="metadata">The data: <see langword="null"/> leaves a value as it is, an empty text removes it.</param>
	/// <returns>This edit.</returns>
	public PdfEdit SetMetadata(PdfDocumentMetadata metadata)
	{
		ArgumentNullException.ThrowIfNull(metadata);
		return this.Add(session => PdfMetadataEditing.Write(session.Document, metadata));
	}

	/// <summary>
	/// Changes the protection of the document: new passwords and permissions (<see cref="PdfOutputSecurity.Protect"/>), or none
	/// (<see cref="PdfOutputSecurity.Unprotected"/>). Without it the document stays protected as it is.
	/// </summary>
	/// <param name="security">The protection.</param>
	/// <returns>This edit.</returns>
	public PdfEdit SetSecurity(PdfOutputSecurity security)
	{
		ArgumentNullException.ThrowIfNull(security);
		this.Security = security;
		return this.Add(_ => { });
	}

	/// <summary>
	/// Gives the edit as it is now: one changed while it is applied would not be.
	/// </summary>
	/// <returns>The copy.</returns>
	internal PdfEdit Copy() => new PdfEdit().With(this);

	/// <summary>
	/// Adds the changes of another edit.
	/// </summary>
	/// <param name="other">The other edit, or <see langword="null"/>.</param>
	/// <returns>This edit.</returns>
	internal PdfEdit With(PdfEdit? other)
	{
		if (other != null)
		{
			this.changes.AddRange(other.changes);
			this.Security = other.Security;
		}

		return this;
	}

	/// <summary>
	/// Makes the changes.
	/// </summary>
	/// <param name="session">The document.</param>
	internal void Apply(PdfEditSession session)
	{
		foreach (Action<PdfEditSession> change in this.changes)
		{
			session.Cancellation.ThrowIfCancellationRequested();
			change(session);
		}
	}

	/// <summary>
	/// Adds a rotation.
	/// </summary>
	/// <param name="degrees">The degrees.</param>
	/// <param name="pages">Gives the pages, from the document.</param>
	/// <returns>This edit.</returns>
	private PdfEdit Rotate(int degrees, Func<PdfEditSession, IEnumerable<int>> pages)
	{
		if (degrees % 90 != 0)
		{
			throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "The degrees must be a multiple of 90.");
		}

		return this.Add(session => session.RotatePages(degrees, pages(session)));
	}

	/// <summary>
	/// Adds a change.
	/// </summary>
	/// <param name="change">The change.</param>
	/// <returns>This edit.</returns>
	private PdfEdit Add(Action<PdfEditSession> change)
	{
		this.changes.Add(change);
		return this;
	}
}
