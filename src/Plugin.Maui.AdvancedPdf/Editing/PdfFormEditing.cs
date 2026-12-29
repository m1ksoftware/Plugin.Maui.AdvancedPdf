// --------------------------------------------------------------------------------------------------------------------
// File:        PdfFormEditing.cs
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

using PdfSharp.Pdf;
using PdfSharp.Pdf.Forms;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// Fills the form of a document and makes it part of its pages.
/// </summary>
/// <param name="document">The document.</param>
/// <param name="options">How it is edited.</param>
/// <param name="font">The font for the letters the fonts of the form do not have, prepared, or <see langword="null"/>.</param>
internal sealed class PdfFormEditing(PdfDocument document, PdfEditOptions options, string? font)
{
	/// <summary>
	/// The places of the fields, by the name of the field; <see langword="null"/> until asked, and after the pages change.
	/// </summary>
	private ILookup<string, Signing.PdfFormField>? fields;

	/// <summary>
	/// Draws the values.
	/// </summary>
	private readonly PdfFieldDrawing drawing = new(document);

	/// <summary>
	/// Gets a value indicating whether a value was written without how it looks.
	/// </summary>
	public bool LacksAppearance { get; private set; }

	/// <summary>
	/// Forgets the fields: the pages changed.
	/// </summary>
	public void Forget() => this.fields = null;

	/// <summary>
	/// Writes the value of a field.
	/// </summary>
	/// <param name="name">The full name of the field.</param>
	/// <param name="value">The value; <see langword="null"/> or empty to clear it.</param>
	public void Fill(string name, string? value) => this.Change(name, (field, places) =>
	{
		switch (PdfFormReader.KindOf(field))
		{
			case PdfFormFieldKind.Text when field is PdfFormTextField text:
				string written = (value ?? string.Empty).ReplaceLineEndings("\n");
				written = PdfFormReader.IsMultiline(field) ? written : written.Replace('\n', ' ');
				if (written.Length > (PdfFormReader.MaxLengthOf(field) ?? int.MaxValue))
				{
					return false;
				}

				// A text with styles says the old value to the readers that show them
				field.Elements.Remove("/RV");
				this.Draw(field, places, written, () => text.Text = written);
				if (written is ['\u00FE', '\u00FF', ..] or ['\u00FF', '\u00FE', ..] or ['\u00EF', '\u00BB', '\u00BF', ..])
				{
					// Written with a byte for each letter, the first ones would say that the others are Unicode
					field.Elements["/V"] = new PdfString(written, PdfStringEncoding.Unicode);
				}

				return true;

			case PdfFormFieldKind.ComboBox or PdfFormFieldKind.ListBox when field is PdfFormChoiceField choice:
				int index = string.IsNullOrEmpty(value) ? -1 : IndexOf(choice.ExportValues, value);
				index = index < 0 && !string.IsNullOrEmpty(value) ? IndexOf(choice.Options, value) : index;
				if (index < 0 && !string.IsNullOrEmpty(value) && !PdfFormReader.AllowsOtherValues(field))
				{
					return false;
				}

				this.DrawChoice(choice, places, index, value ?? string.Empty);
				return true;

			case PdfFormFieldKind.CheckBox or PdfFormFieldKind.RadioButtons:
				if (string.IsNullOrEmpty(value))
				{
					this.CheckButtons(field, places, null);
					return true;
				}

				string? state = places.Select((place, i) => PdfFormReader.StateOf(field, place.Widget) is { } on && PdfFormReader.ButtonValueOf(field, i, on) == value ? on : null).FirstOrDefault(on => on != null);
				if (state != null)
				{
					this.CheckButtons(field, places, state);
				}

				return state != null;

			default:
				return false;
		}
	});

	/// <summary>
	/// Checks or clears a check box.
	/// </summary>
	/// <param name="name">The full name of the field.</param>
	/// <param name="isChecked">Whether it is checked.</param>
	public void Check(string name, bool isChecked) => this.Change(name, (field, places) =>
	{
		if (PdfFormReader.KindOf(field) != PdfFormFieldKind.CheckBox)
		{
			return false;
		}

		this.CheckButtons(field, places, isChecked ? places.Select(place => PdfFormReader.StateOf(field, place.Widget)).First() : null);
		return true;
	});

	/// <summary>
	/// Draws the fields on their pages and removes them.
	/// </summary>
	/// <returns>The fields and their places on the pages, not in the form any more.</returns>
	public IReadOnlyList<PdfDictionary> Flatten()
	{
		if (this.FormOf() is not { } form)
		{
			return [];
		}

		form.Elements.Remove("/XFA");
		bool redraw = form.NeedAppearances;
		form.NeedAppearances = false;
		foreach (IGrouping<PdfDictionary, Signing.PdfFormField> field in this.fields!.SelectMany(named => named).GroupBy(place => place.Field))
		{
			this.PrepareToFlatten(field.Key, [.. field], redraw);
		}

		PdfDictionary[] flattened = [.. this.fields!.SelectMany(named => named).SelectMany(place => new[] { place.Field, place.Widget }).Distinct()];
		try
		{
			document.Flatten();
		}
		catch (InvalidOperationException exception) when (IsAboutFonts(exception))
		{
			throw new PdfEditException(PdfEditError.FontMissing, exception);
		}

		this.Forget();
		return flattened;
	}

	/// <summary>
	/// Tells whether FreePDF could not draw a value for the lack of a font; it throws the same exception for a malformed form.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <returns><see langword="true"/> when it is so.</returns>
	private static bool IsAboutFonts(InvalidOperationException exception) => exception.Message.Contains("font", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Draws what a field shows and is not drawn: only what is drawn becomes part of the page.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="places">Its places on the pages.</param>
	/// <param name="redraw">Whether the form asks to draw its values again.</param>
	private void PrepareToFlatten(PdfDictionary field, Signing.PdfFormField[] places, bool redraw)
	{
		foreach (Signing.PdfFormField place in places)
		{
			// Hidden on the screen: nor it is seen as a part of the page
			int flags = PdfAnnotationReader.FlagsOf(place.Widget);
			if ((flags & 32) != 0)
			{
				place.Widget.Elements["/F"] = new PdfInteger(flags | 2);
			}
		}

		switch (PdfFormReader.KindOf(field))
		{
			case PdfFormFieldKind.CheckBox or PdfFormFieldKind.RadioButtons:
				foreach (PdfDictionary widget in places.Select(place => place.Widget))
				{
					if (PdfFormReader.StateOf(field, widget) is { } state && PdfFormReader.IsChecked(field, widget, state))
					{
						widget.Elements["/AS"] = new PdfName(state);
						if (!PdfFieldDrawing.IsDrawn(widget))
						{
							this.drawing.DrawButton(widget, state, PdfFormReader.KindOf(field) == PdfFormFieldKind.RadioButtons);
						}
					}
				}

				break;

			case PdfFormFieldKind.Text or PdfFormFieldKind.ComboBox or PdfFormFieldKind.ListBox when redraw || places.Any(place => !PdfFieldDrawing.IsDrawn(place.Widget)):
				PdfItem? value = PdfAnnotationReader.Resolve(PdfFormReader.Inherited(field, "/V"));
				Unlocked(field, () =>
				{
					if (field is PdfFormTextField text)
					{
						string written = PdfFormReader.TextOf(value);
						return this.Draw(field, places, written, () => text.Text = written);
					}

					if (field is PdfFormChoiceField choice && value is not PdfArray { Elements.Count: > 1 })
					{
						string selected = PdfFormReader.TextOf(value is PdfArray { Elements.Count: 1 } one ? one.Elements[0] : value);
						return this.DrawChoice(choice, places, selected.Length == 0 ? -1 : choice.SelectedIndex, selected);
					}

					// A list with more values: FreePDF draws it with the pages
					foreach (Signing.PdfFormField place in places)
					{
						place.Widget.Elements.Remove("/AP");
					}

					return true;
				});
				break;
		}

		void Unlocked(PdfDictionary locked, Func<bool> draw)
		{
			bool readOnly = Unlock(locked);
			try
			{
				if (!draw())
				{
					throw new PdfEditException(PdfEditError.FontMissing) { FieldName = places[0].Name };
				}
			}
			catch (InvalidOperationException exception) when (IsAboutFonts(exception))
			{
				throw new PdfEditException(PdfEditError.FontMissing, exception) { FieldName = places[0].Name };
			}

			Lock(locked, readOnly);
		}
	}

	/// <summary>
	/// Lets a field change.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns><see langword="true"/> when it was read only.</returns>
	private static bool Unlock(PdfDictionary field)
	{
		bool readOnly = PdfFormReader.IsReadOnly(field);
		if (readOnly && field is PdfSharp.Pdf.Forms.PdfFormField locked)
		{
			locked.IsReadOnly = false;
		}

		return readOnly;
	}

	/// <summary>
	/// Makes a field read only again.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="readOnly">Whether it was.</param>
	private static void Lock(PdfDictionary field, bool readOnly)
	{
		if (readOnly && field is PdfSharp.Pdf.Forms.PdfFormField filled)
		{
			filled.IsReadOnly = true;
		}
	}

	/// <summary>
	/// Writes a value and draws it.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="places">Its places on the pages.</param>
	/// <param name="shown">The text shown.</param>
	/// <param name="write">Writes the value.</param>
	/// <returns><see langword="true"/> when it was drawn.</returns>
	private bool Draw(PdfDictionary field, Signing.PdfFormField[] places, string shown, Action write)
	{
		bool drawn = this.drawing.Draw(field, [.. places.Select(place => place.Widget)], shown, write);
		this.LacksAppearance |= !drawn;
		return drawn;
	}

	/// <summary>
	/// Writes the value of a list and draws it.
	/// </summary>
	/// <param name="choice">The list.</param>
	/// <param name="places">Its places on the pages.</param>
	/// <param name="index">The option, or -1 for another text.</param>
	/// <param name="value">The text, when it is not an option; empty for none.</param>
	/// <returns><see langword="true"/> when it was drawn.</returns>
	private bool DrawChoice(PdfFormChoiceField choice, Signing.PdfFormField[] places, int index, string value)
	{
		if (index < 0)
		{
			// Written empty, not taken away: the value of a parent, and the drawing of the old one, would be back
			PdfItem? flags = choice.Elements["/Ff"];
			choice.Elements["/Ff"] = new PdfInteger(PdfFormReader.FlagsOf(choice) | PdfFormReader.Edit);
			bool drawn = this.Draw(choice, places, value.Length > 0 || choice is PdfFormListBoxField ? "?" : string.Empty, () => choice.SelectedValue = value);
			PdfFieldDrawing.Restore(choice, "/Ff", flags);
			return drawn;
		}

		// A long list is drawn from the option that lets the one selected be seen
		int top = choice is PdfFormListBoxField ? this.drawing.TopOf(choice, [.. places.Select(place => place.Widget)], index) : 0;
		if (top == 0)
		{
			choice.Elements.Remove("/TI");
			return this.Draw(choice, places, "?", () => choice.SelectedIndex = index);
		}

		PdfItem? options = choice.Elements["/Opt"];
		var shown = new PdfArray(document);
		foreach (PdfItem option in ((PdfArray)PdfAnnotationReader.Resolve(PdfFormReader.Inherited(choice, "/Opt"))!).Elements.Skip(top))
		{
			shown.Elements.Add(option);
		}

		choice.Elements["/Opt"] = shown;
		bool done = this.Draw(choice, places, "?", () => choice.SelectedIndex = index - top);
		PdfFieldDrawing.Restore(choice, "/Opt", options);
		choice.Elements["/TI"] = new PdfInteger(top);
		choice.Elements["/I"] = new PdfArray(document, new PdfInteger(index));
		return done;
	}

	/// <summary>
	/// Finds a text in a list.
	/// </summary>
	/// <param name="texts">The list.</param>
	/// <param name="text">The text.</param>
	/// <returns>Its index, or -1.</returns>
	private static int IndexOf(IReadOnlyList<string> texts, string text)
	{
		for (int i = 0; i < texts.Count; i++)
		{
			if (texts[i] == text)
			{
				return i;
			}
		}

		return -1;
	}

	/// <summary>
	/// Changes the fields with a name (usually one), checking that they can be.
	/// </summary>
	/// <param name="name">The full name.</param>
	/// <param name="change">Changes a field, from it and its places; <see langword="false"/> when it cannot have the value.</param>
	private void Change(string name, Func<PdfDictionary, Signing.PdfFormField[], bool> change)
	{
		if (this.FormOf() is not { } form)
		{
			throw new PdfEditException(PdfEditError.FieldNotFound) { FieldName = name };
		}

		IGrouping<PdfDictionary, Signing.PdfFormField>[] found = [.. this.fields![name].GroupBy(place => place.Field)];
		if (found.Length == 0)
		{
			throw new PdfEditException(PdfEditError.FieldNotFound) { FieldName = name };
		}

		if (!options.AllowReadOnlyFields && found.Any(field => PdfFormReader.IsReadOnly(field.Key)))
		{
			throw new PdfEditException(PdfEditError.FieldReadOnly) { FieldName = name };
		}

		// FreePDF asks the readers to draw a value it cannot draw; another form of the document (XFA) would say the old values
		bool asked = form.NeedAppearances;
		form.NeedAppearances = false;
		form.Elements.Remove("/XFA");
		try
		{
			foreach (IGrouping<PdfDictionary, Signing.PdfFormField> field in found)
			{
				bool readOnly = Unlock(field.Key);
				if (!change(field.Key, [.. field]))
				{
					throw new PdfEditException(PdfEditError.InvalidValue) { FieldName = name };
				}

				Lock(field.Key, readOnly);
			}
		}
		catch (InvalidOperationException exception) when (IsAboutFonts(exception))
		{
			throw new PdfEditException(PdfEditError.FontMissing, exception) { FieldName = name };
		}

		form.NeedAppearances |= asked || this.LacksAppearance;
	}

	/// <summary>
	/// Checks the buttons of a field with a state, and clears the others.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="places">The buttons on the pages.</param>
	/// <param name="state">The name of the state; <see langword="null"/> to clear all of them.</param>
	private void CheckButtons(PdfDictionary field, Signing.PdfFormField[] places, string? state)
	{
		var states = places.Select(place => place.Widget).Distinct().ToDictionary(widget => widget, widget => PdfFormReader.StateOf(field, widget));
		field.Elements["/V"] = new PdfName(state ?? PdfFormReader.Off);
		foreach (PdfDictionary widget in places.Select(place => place.Widget))
		{
			bool isChecked = state != null && states[widget] == state;
			widget.Elements["/AS"] = new PdfName(isChecked ? state! : PdfFormReader.Off);
			if (isChecked && !PdfFieldDrawing.IsDrawn(widget))
			{
				this.drawing.DrawButton(widget, state!, PdfFormReader.KindOf(field) == PdfFormFieldKind.RadioButtons);
			}
		}
	}

	/// <summary>
	/// Gives the form, with its fields read.
	/// </summary>
	/// <returns>The form, or <see langword="null"/> without one.</returns>
	private PdfForm? FormOf()
	{
		if (document.Catalog.GetAcroForm() is not { } form)
		{
			return null;
		}

		if (this.fields == null)
		{
			form.FallbackFontFamily = font;

			// Asking for the fields gives them their types
			_ = form.Fields.GetAllFields(false).Count();
			this.fields = new PdfSignatureDocument(document).Fields.ToLookup(field => field.Name);

			// FreePDF reads only values written as a text, not as a stream
			foreach (PdfDictionary field in this.fields.SelectMany(named => named).Select(place => place.Field).Where(field => PdfFormReader.KindOf(field) == PdfFormFieldKind.Text))
			{
				if (PdfFormReader.Inherited(field, "/V") is { } value and not PdfString)
				{
					field.Elements["/V"] = new PdfString(PdfFormReader.TextOf(value), PdfStringEncoding.Unicode);
				}
			}
		}

		return form;
	}
}
