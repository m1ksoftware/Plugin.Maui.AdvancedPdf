// --------------------------------------------------------------------------------------------------------------------
// File:        PdfFormReader.cs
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

using System.Text;
using PdfSharp.Pdf;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// Reads the fields of the form of a document, for the app that fills them.
/// </summary>
internal static class PdfFormReader
{
	/// <summary>
	/// The name of a button that is not checked.
	/// </summary>
	public const string Off = "/Off";

	/// <summary>
	/// The most fields read.
	/// </summary>
	private const int MaxFields = 10_000;

	/// <summary>
	/// The most options read of a field.
	/// </summary>
	private const int MaxOptions = 10_000;

	/// <summary>
	/// The deepest tree of fields read.
	/// </summary>
	private const int MaxDepth = 32;

	/// <summary>
	/// The flags of a field (ISO 32000-1, tables 221, 226, 228 and 230).
	/// </summary>
	private const int ReadOnly = 1, Required = 1 << 1, Multiline = 1 << 12, Password = 1 << 13, Radio = 1 << 15, PushButton = 1 << 16, Combo = 1 << 17, FileSelect = 1 << 20, Comb = 1 << 24;

	/// <summary>
	/// The flag of a combo box that takes other texts than its options.
	/// </summary>
	public const int Edit = 1 << 18;

	/// <summary>
	/// The longest value written as a stream that is read, in bytes.
	/// </summary>
	private const int MaxStream = 256 * 1024;

	/// <summary>
	/// Reads the fields.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="cancellation">Stops the reading.</param>
	/// <returns>The fields, in the order of the form; the ones with the same name are one field.</returns>
	public static IReadOnlyList<PdfFormFieldInfo> Read(PdfDocument document, CancellationToken cancellation)
	{
		// A small file can ask for a lot: many fields with the same long value or the same options
		var budget = new PdfAnnotationReader.Budget(cancellation);
		List<PdfFormFieldInfo> fields = [];
		foreach (IGrouping<string, PdfFormField> named in new PdfSignatureDocument(document).Fields.Where(field => field.Name.Length > 0).GroupBy(field => field.Name).Take(MaxFields))
		{
			cancellation.ThrowIfCancellationRequested();
			if (budget.IsOver)
			{
				break;
			}

			fields.Add(ReadOne(named.Key, [.. named], budget));
		}

		return fields;
	}

	/// <summary>
	/// Gives the kind of a field.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns>The kind.</returns>
	public static PdfFormFieldKind KindOf(PdfDictionary field)
	{
		int flags = FlagsOf(field);
		return PdfAnnotationReader.NameOf(Inherited(field, "/FT")) switch
		{
			"/Tx" => PdfFormFieldKind.Text,
			"/Ch" => (flags & Combo) != 0 ? PdfFormFieldKind.ComboBox : PdfFormFieldKind.ListBox,
			"/Btn" => (flags & PushButton) != 0 ? PdfFormFieldKind.PushButton : (flags & Radio) != 0 ? PdfFormFieldKind.RadioButtons : PdfFormFieldKind.CheckBox,
			"/Sig" => PdfFormFieldKind.Signature,
			_ => PdfFormFieldKind.Unknown,
		};
	}

	/// <summary>
	/// Tells whether a field is read only.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	public static bool IsReadOnly(PdfDictionary field) => (FlagsOf(field) & ReadOnly) != 0;

	/// <summary>
	/// Tells whether a text has more lines.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns><see langword="true"/> when it has.</returns>
	public static bool IsMultiline(PdfDictionary field) => (FlagsOf(field) & Multiline) != 0;

	/// <summary>
	/// Tells whether a combo box takes other texts than its options.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public static bool AllowsOtherValues(PdfDictionary field) => (FlagsOf(field) & (Combo | Edit)) == (Combo | Edit);

	/// <summary>
	/// Gives how many equal cells a text is written in, one for each letter (e.g. the ones of a tax code).
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns>The cells, or 0 for a text written as usual.</returns>
	public static int CellsOf(PdfDictionary field)
		=> (FlagsOf(field) & (Comb | Multiline | Password | FileSelect)) == Comb ? MaxLengthOf(field) ?? 0 : 0;

	/// <summary>
	/// Gives the most characters of a text.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns>The characters, or <see langword="null"/> without a limit.</returns>
	public static int? MaxLengthOf(PdfDictionary field)
		=> PdfAnnotationReader.Number(Inherited(field, "/MaxLen"), 0) is >= 1 and <= int.MaxValue and var length ? (int)length : null;

	/// <summary>
	/// Gives the name of the state of a button when checked: each document chooses its own.
	/// </summary>
	/// <param name="widget">The button on the page.</param>
	/// <returns>The name, with its slash; <see langword="null"/> when the button has no drawing for it.</returns>
	public static string? OnStateOf(PdfDictionary widget)
		=> PdfAnnotationReader.Resolve(widget.Elements["/AP"]) is PdfDictionary appearance && PdfAnnotationReader.Resolve(appearance.Elements["/N"]) is PdfDictionary { Stream: null } states
			? states.Elements.Keys.FirstOrDefault(state => state != Off)
			: null;

	/// <summary>
	/// Gives the name of the state of a button when checked, also of one without drawings.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="widget">The button on the page.</param>
	/// <returns>The name, with its slash; <see langword="null"/> when the document does not tell it.</returns>
	public static string? StateOf(PdfDictionary field, PdfDictionary widget)
	{
		if (OnStateOf(widget) is { } drawn)
		{
			return drawn;
		}

		string state = PdfAnnotationReader.NameOf(widget.Elements["/AS"]);
		if (state.Length < 2 || state == Off)
		{
			state = KindOf(field) == PdfFormFieldKind.CheckBox ? PdfAnnotationReader.NameOf(Inherited(field, "/V")) : string.Empty;
			state = state.Length < 2 || state == Off ? KindOf(field) == PdfFormFieldKind.CheckBox ? "/Yes" : string.Empty : state;
		}

		return state.Length > 1 ? state : null;
	}

	/// <summary>
	/// Tells whether a button is checked: the field tells it; without it, how the button is drawn does.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="widget">The button on the page.</param>
	/// <param name="state">The name of its state when checked.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	public static bool IsChecked(PdfDictionary field, PdfDictionary widget, string state)
		=> state == (PdfAnnotationReader.NameOf(Inherited(field, "/V")) is { Length: > 0 } value ? value : PdfAnnotationReader.NameOf(widget.Elements["/AS"]));

	/// <summary>
	/// Gives a text, also one written as a stream.
	/// </summary>
	/// <param name="item">The text.</param>
	/// <returns>The text, or empty.</returns>
	public static string TextOf(PdfItem? item)
	{
		if (PdfAnnotationReader.Resolve(item) is not PdfDictionary { Stream: not null } stream)
		{
			return PdfAnnotationReader.TextOf(item);
		}

		byte[] bytes = PdfPageResources.Decode(stream, MaxStream) ?? [];
		return bytes switch
		{
			[0xFE, 0xFF, ..] => Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2),
			[0xEF, 0xBB, 0xBF, ..] => Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3),
			_ => Encoding.Latin1.GetString(bytes),
		};
	}

	/// <summary>
	/// Gives the value of a button of a field when checked: the one the field lists, or the name of its state.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="index">The button, from 0.</param>
	/// <param name="state">The name of its state when checked.</param>
	/// <returns>The value.</returns>
	public static string ButtonValueOf(PdfDictionary field, int index, string state)
		=> PdfAnnotationReader.Resolve(Inherited(field, "/Opt")) is PdfArray options && index < options.Elements.Count && PdfAnnotationReader.TextOf(options.Elements[index]) is { Length: > 0 } listed
			? listed
			: state[1..];

	/// <summary>
	/// Reads a field.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <param name="places">Its places on the pages.</param>
	/// <param name="budget">How much can still be read.</param>
	/// <returns>The field.</returns>
	private static PdfFormFieldInfo ReadOne(string name, PdfFormField[] places, PdfAnnotationReader.Budget budget)
	{
		PdfDictionary field = places[0].Field;
		PdfFormFieldKind kind = KindOf(field);
		string?[] options = new string?[places.Length];
		List<string> values = [];
		List<PdfFormFieldOption> choices = [];
		if (kind is PdfFormFieldKind.CheckBox or PdfFormFieldKind.RadioButtons)
		{
			for (int i = 0; i < places.Length; i++)
			{
				if (StateOf(field, places[i].Widget) is not { } state)
				{
					continue;
				}

				string option = options[i] = ButtonValueOf(field, i, state);
				budget.Read(option);
				choices.Add(new(option, option));
				if (IsChecked(field, places[i].Widget, state))
				{
					values.Add(option);
				}
			}

			values = [.. values.Distinct()];
			choices = [.. choices.Distinct()];
		}
		else if (kind is PdfFormFieldKind.ComboBox or PdfFormFieldKind.ListBox or PdfFormFieldKind.Text)
		{
			PdfItem? value = PdfAnnotationReader.Resolve(Inherited(field, "/V"));
			if (kind != PdfFormFieldKind.Text)
			{
				foreach (PdfItem item in ItemsOf(Inherited(field, "/Opt")))
				{
					// The value alone, or with the text to show
					var pair = PdfAnnotationReader.Resolve(item) as PdfArray;
					string option = Limited(pair?.Elements.Count > 0 ? pair.Elements[0] : item);
					choices.Add(new(option, pair?.Elements.Count > 1 ? Limited(pair.Elements[1]) : option));
				}
			}

			values = [.. (value is PdfArray ? ItemsOf(value) : [value!]).Select(Limited).Where(text => text.Length > 0)];
		}

		int flags = FlagsOf(field);
		return new(name, kind)
		{
			Description = Limited(Inherited(field, "/TU")) is { Length: > 0 } description ? description : null,
			Values = values,
			Options = choices,
			Places = [.. places.Select((place, i) => new PdfFormFieldPlace(place.Page, place.Area, options[i], IsVisible(place.Widget))).Where(place => place.Page > 0)],
			IsReadOnly = (flags & ReadOnly) != 0,
			IsRequired = (flags & Required) != 0,
			IsMultiline = kind == PdfFormFieldKind.Text && (flags & Multiline) != 0,
			IsPassword = kind == PdfFormFieldKind.Text && (flags & Password) != 0,
			AllowsOtherValues = kind == PdfFormFieldKind.ComboBox && (flags & Edit) != 0,
			MaxLength = kind == PdfFormFieldKind.Text ? MaxLengthOf(field) : null,
		};

		string Limited(PdfItem? item)
		{
			string text = TextOf(item);
			text = text.Length > PdfAnnotationReader.MaxText ? text[..PdfAnnotationReader.MaxText] : text;
			budget.Read(text);
			return text;
		}

		IEnumerable<PdfItem> ItemsOf(PdfItem? list)
			=> (PdfAnnotationReader.Resolve(list) as PdfArray)?.Elements.Take(MaxOptions).TakeWhile(_ => budget.Look() && !budget.IsOver) ?? [];
	}

	/// <summary>
	/// Tells whether an annotation is shown (it is not hidden, nor only printed).
	/// </summary>
	/// <param name="widget">The annotation.</param>
	/// <returns><see langword="true"/> when it is shown.</returns>
	private static bool IsVisible(PdfDictionary widget) => ((int)PdfAnnotationReader.Number(widget.Elements["/F"], 0) & (2 | 32)) == 0;

	/// <summary>
	/// Gives the flags of a field.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns>The flags.</returns>
	public static int FlagsOf(PdfDictionary field) => (int)PdfAnnotationReader.Number(Inherited(field, "/Ff"), 0);

	/// <summary>
	/// Gives a value of a field, or of the nearest of its parents that has it.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="key">The key.</param>
	/// <returns>The value, or <see langword="null"/>.</returns>
	public static PdfItem? Inherited(PdfDictionary field, string key)
	{
		PdfDictionary? current = field;
		for (int depth = 0; current != null && depth <= MaxDepth; depth++)
		{
			if (PdfAnnotationReader.Resolve(current.Elements[key]) is { } value and not PdfNull)
			{
				return value;
			}

			current = PdfAnnotationReader.Resolve(current.Elements["/Parent"]) as PdfDictionary;
		}

		return null;
	}
}
