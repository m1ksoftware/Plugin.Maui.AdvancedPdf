// --------------------------------------------------------------------------------------------------------------------
// File:        PdfFieldDrawing.cs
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
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using Plugin.Maui.AdvancedPdf.Annotations;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// Draws the values of the fields of a form. FreePDF draws the texts; this adds what it does not: the fields turned with
/// their page, the texts written one letter for each cell, the fonts of the forms made with Acrobat, and the marks of the
/// buttons without a drawing.
/// </summary>
/// <param name="document">The document.</param>
internal sealed class PdfFieldDrawing(PdfDocument document)
{
	/// <summary>
	/// The most cells of a text drawn one letter for each.
	/// </summary>
	private const int MaxCells = 200;

	/// <summary>
	/// The space FreePDF leaves around a text, in points, and the height of its lines.
	/// </summary>
	private const double Inset = 2, LineHeight = 1.15;

	/// <summary>
	/// The size of the texts whose field does not tell it.
	/// </summary>
	private const double AutomaticSize = 12;

	/// <summary>
	/// The fonts every reader has, written with the letters FreePDF writes, by name.
	/// </summary>
	private readonly Dictionary<string, PdfReference> fonts = [];

	/// <summary>
	/// Tells whether a field has the drawing of its value on the page.
	/// </summary>
	/// <param name="widget">The field on the page.</param>
	/// <returns><see langword="true"/> when it has.</returns>
	public static bool IsDrawn(PdfDictionary widget)
		=> PdfAnnotationReader.Resolve((PdfAnnotationReader.Resolve(widget.Elements["/AP"]) as PdfDictionary)?.Elements["/N"]) is PdfDictionary normal
			&& (normal.Stream != null || (PdfAnnotationReader.NameOf(widget.Elements["/AS"]) is { Length: > 1 } state && PdfAnnotationReader.Resolve(normal.Elements[state]) is PdfDictionary { Stream: not null }));

	/// <summary>
	/// Puts back a value changed for a while.
	/// </summary>
	/// <param name="dictionary">What has it.</param>
	/// <param name="key">The key.</param>
	/// <param name="value">The value it had, or <see langword="null"/> for none.</param>
	public static void Restore(PdfDictionary dictionary, string key, PdfItem? value)
	{
		if (value == null)
		{
			dictionary.Elements.Remove(key);
		}
		else
		{
			dictionary.Elements[key] = value;
		}
	}

	/// <summary>
	/// Writes the value of a text or of a list, and draws it.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="widgets">Its places on the pages.</param>
	/// <param name="shown">The text shown; empty for none.</param>
	/// <param name="write">Writes the value with FreePDF, which draws it.</param>
	/// <returns><see langword="false"/> when it cannot be drawn: the old drawing is taken away, and the readers are asked for one.</returns>
	public bool Draw(PdfDictionary field, PdfDictionary[] widgets, string shown, Action write)
	{
		PdfSharp.Pdf.Forms.PdfForm form = document.Catalog.GetAcroForm()!;
		PdfItem? resources = field.Elements["/DR"], appearance = field.Elements["/DA"];
		PdfItem?[] areas = [.. widgets.Select(widget => widget.Elements["/Rect"])], drawings = [.. widgets.Select(widget => widget.Elements["/AP"])];
		string style = StyleOf(field);
		string name = FontOf(style);
		try
		{
			foreach (PdfDictionary widget in widgets)
			{
				// A field turned with its page is drawn upright, and then turned
				if (RotationOf(widget) is 90 or 270 && SizeOf(widget) is { } size)
				{
					widget.Elements["/Rect"] = new PdfRectangle(new XRect(0, 0, size.Height, size.Width));
				}
			}

			form.NeedAppearances = false;
			if (this.StandardFontOf(field, name) is { } standard)
			{
				UseFont(standard);
			}

			write();
			if (form.NeedAppearances && shown.Length > 0)
			{
				// Without the font of the field, nor one of the app, the letters every reader has
				form.NeedAppearances = false;
				UseFont("/Helvetica");
				write();
			}

			bool drawn = !form.NeedAppearances;
			if (drawn && PdfFormReader.CellsOf(field) is > 0 and <= MaxCells and int cells && shown.Length > 0 && shown.Length <= cells && !shown.Any(char.IsSurrogate))
			{
				this.DrawCells(field, widgets, shown, cells, field.Elements["/V"]);
			}

			if (!drawn)
			{
				form.NeedAppearances = shown.Length > 0;
				foreach (PdfDictionary widget in widgets)
				{
					widget.Elements.Remove("/AP");
				}
			}

			return drawn || shown.Length == 0;
		}
		finally
		{
			Restore(field, "/DR", resources);
			Restore(field, "/DA", appearance);
			for (int i = 0; i < widgets.Length; i++)
			{
				Restore(widgets[i], "/Rect", areas[i]);
				if (!ReferenceEquals(widgets[i].Elements["/AP"], drawings[i]))
				{
					Turn(widgets[i]);
				}
			}
		}

		void UseFont(string font)
		{
			field.Elements["/DR"] = new PdfDictionary(document) { Elements = { ["/Font"] = new PdfDictionary(document) { Elements = { [name] = this.Font(font) } } } };
			field.Elements["/DA"] = new PdfString(style);
		}
	}

	/// <summary>
	/// Gives the first option of a list to draw, so that the one selected is seen.
	/// </summary>
	/// <param name="field">The list.</param>
	/// <param name="widgets">Its places on the pages.</param>
	/// <param name="selected">The option selected, from 0.</param>
	/// <returns>The option, from 0.</returns>
	public int TopOf(PdfDictionary field, PdfDictionary[] widgets, int selected)
	{
		double line = (TextSizeOf(StyleOf(field)) is > 0 and double size ? size : AutomaticSize) * LineHeight;
		double height = widgets.Select(widget => SizeOf(widget) is { } box ? (RotationOf(widget) is 90 or 270 ? box.Width : box.Height) : 0).DefaultIfEmpty(0).Min();
		int rows = (int)Math.Clamp(Math.Floor((height - Inset - 1) / line), 1, 10_000);
		return Math.Max(0, selected - rows + 1);
	}

	/// <summary>
	/// Draws a button, with its mark when checked.
	/// </summary>
	/// <param name="widget">The button on the page.</param>
	/// <param name="state">The name of its state when checked.</param>
	/// <param name="isRound">Whether it is one of a group: round, with a dot.</param>
	public void DrawButton(PdfDictionary widget, string state, bool isRound)
	{
		if (SizeOf(widget) is not { } box)
		{
			return;
		}

		(double width, double height) = RotationOf(widget) is 90 or 270 ? (box.Height, box.Width) : (box.Width, box.Height);
		double side = Math.Min(width, height), x = (width - side) / 2, y = (height - side) / 2;
		var style = PdfAnnotationReader.Resolve(widget.Elements["/MK"]) as PdfDictionary;
		var back = new StringBuilder();
		string shape = isRound ? Circle(width / 2, height / 2, (side / 2) - 0.5) : Text($"0.5 0.5 {width - 1} {height - 1} re\n");
		if (Color(style?.Elements["/BG"], ["g", "rg", "k"]) is { } fill)
		{
			back.Append(fill).Append(shape).Append("f\n");
		}

		if (Color(style?.Elements["/BC"], ["G", "RG", "K"]) is { } border)
		{
			back.Append(border).Append("1 w\n").Append(shape).Append("S\n");
		}

		string mark = isRound
			? "0 g\n" + Circle(width / 2, height / 2, side * 0.22) + "f\n"
			: Text($"0 G {Math.Max(1, side * 0.1)} w 1 J 1 j {x + (side * 0.22)} {y + (side * 0.5)} m {x + (side * 0.42)} {y + (side * 0.27)} l {x + (side * 0.79)} {y + (side * 0.75)} l S\n");
		PdfDictionary states = new(document) { Elements = { [state] = this.Drawing(width, height, back + mark), [PdfFormReader.Off] = this.Drawing(width, height, back.ToString()) } };
		widget.Elements["/AP"] = new PdfDictionary(document) { Elements = { ["/N"] = states } };
		Turn(widget);

		static string Circle(double cx, double cy, double radius)
		{
			double curve = radius * 0.5523;
			return Text($"{cx + radius} {cy} m {cx + radius} {cy + curve} {cx + curve} {cy + radius} {cx} {cy + radius} c {cx - curve} {cy + radius} {cx - radius} {cy + curve} {cx - radius} {cy} c {cx - radius} {cy - curve} {cx - curve} {cy - radius} {cx} {cy - radius} c {cx + curve} {cy - radius} {cx + radius} {cy - curve} {cx + radius} {cy} c h\n");
		}

		static string? Color(PdfItem? item, string[] operators)
			=> PdfAnnotationReader.Resolve(item) is PdfArray { Elements.Count: 1 or 3 or 4 } parts
				? string.Join(' ', parts.Elements.Select(part => Text($"{Math.Clamp(PdfAnnotationReader.Number(part, 0), 0, 1)}"))) + $" {operators[parts.Elements.Count == 1 ? 0 : parts.Elements.Count - 2]}\n"
				: null;
	}

	/// <summary>
	/// Draws a text one letter for each cell: each letter is drawn by FreePDF as the text of a field as large as a cell.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="widgets">Its places on the pages, upright.</param>
	/// <param name="text">The text.</param>
	/// <param name="cells">How many cells.</param>
	/// <param name="value">The value written.</param>
	private void DrawCells(PdfDictionary field, PdfDictionary[] widgets, string text, int cells, PdfItem? value)
	{
		if (field is not PdfSharp.Pdf.Forms.PdfFormTextField letters || widgets.Any(widget => SizeOf(widget) == null))
		{
			return;
		}

		string style = StyleOf(field);
		Size[] boxes = [.. widgets.Select(widget => SizeOf(widget)!.Value)];
		double size = TextSizeOf(style) is > 0 and double asked ? asked : boxes.Min(box => Math.Min(Math.Min(AutomaticSize, (box.Height - (2 * Inset)) * 0.8), box.Width / cells));
		if (size <= 0)
		{
			return;
		}

		int alignment = (int)PdfAnnotationReader.Number(PdfFormReader.Inherited(field, "/Q"), 0);
		int start = alignment switch { 1 => (cells - text.Length) / 2, 2 => cells - text.Length, _ => 0 };
		(string Key, PdfItem? Value)[] ofField = [.. new[] { "/Q", "/DA", "/MaxLen" }.Select(key => (key, field.Elements[key]))];
		(PdfItem? Area, PdfItem? Style, PdfItem? Border)[] ofWidgets = [.. widgets.Select(widget => (widget.Elements["/Rect"], widget.Elements["/MK"], widget.Elements["/BS"]))];
		try
		{
			letters.Text = string.Empty;
			PdfItem[] empty = Drawings();
			for (int i = 0; i < widgets.Length; i++)
			{
				widgets[i].Elements.Remove("/MK");
				widgets[i].Elements.Remove("/BS");
				widgets[i].Elements["/Rect"] = new PdfRectangle(new XRect(0, 0, boxes[i].Width / cells, boxes[i].Height));
			}

			field.Elements["/Q"] = new PdfInteger(1);
			field.Elements["/DA"] = new PdfString(WithSize(style, size));
			var drawn = new Dictionary<char, PdfItem[]>();
			foreach (char letter in text.Distinct().Where(letter => letter != ' '))
			{
				letters.Text = letter.ToString();
				drawn[letter] = Drawings();
			}

			for (int i = 0; i < widgets.Length; i++)
			{
				var parts = new PdfDictionary(document) { Elements = { ["/Empty"] = empty[i] } };
				var content = new StringBuilder("/Empty Do\n/Tx BMC\n");
				for (int j = 0; j < text.Length; j++)
				{
					if (drawn.TryGetValue(text[j], out PdfItem[]? letter))
					{
						string name = string.Create(CultureInfo.InvariantCulture, $"/U{(int)text[j]}");
						parts.Elements[name] = letter[i];
						content.Append(Text($"q 1 0 0 1 {(start + j) * boxes[i].Width / cells} 0 cm {name} Do Q\n"));
					}
				}

				PdfReference whole = this.Drawing(boxes[i].Width, boxes[i].Height, content.Append("EMC\n").ToString());
				((PdfDictionary)whole.Value).Elements["/Resources"] = new PdfDictionary(document) { Elements = { ["/XObject"] = parts } };
				widgets[i].Elements["/AP"] = new PdfDictionary(document) { Elements = { ["/N"] = whole } };
			}
		}
		finally
		{
			Restore(field, "/V", value);
			foreach ((string key, PdfItem? item) in ofField)
			{
				Restore(field, key, item);
			}

			for (int i = 0; i < widgets.Length; i++)
			{
				Restore(widgets[i], "/Rect", ofWidgets[i].Area);
				Restore(widgets[i], "/MK", ofWidgets[i].Style);
				Restore(widgets[i], "/BS", ofWidgets[i].Border);
			}
		}

		PdfItem[] Drawings() => [.. widgets.Select(widget => ((PdfDictionary)PdfAnnotationReader.Resolve(widget.Elements["/AP"])!).Elements["/N"]!)];
	}

	/// <summary>
	/// Makes a drawing.
	/// </summary>
	/// <param name="width">Its width, in points.</param>
	/// <param name="height">Its height.</param>
	/// <param name="content">What it draws.</param>
	/// <returns>The drawing.</returns>
	private PdfReference Drawing(double width, double height, string content)
	{
		var drawing = new PdfDictionary(document);
		drawing.Elements["/Type"] = new PdfName("/XObject");
		drawing.Elements["/Subtype"] = new PdfName("/Form");
		drawing.Elements["/BBox"] = new PdfRectangle(new XRect(0, 0, width, height));
		drawing.Elements["/Resources"] = new PdfDictionary(document);
		drawing.CreateStream(Encoding.ASCII.GetBytes(content));
		document.Internals.AddObject(drawing);
		return drawing.Reference!;
	}

	/// <summary>
	/// Turns the drawing of a field as its page is.
	/// </summary>
	/// <param name="widget">The field on the page, with its drawing upright.</param>
	private static void Turn(PdfDictionary widget)
	{
		if (RotationOf(widget) is not (> 0 and int rotation) || SizeOf(widget) is not { } size
			|| PdfAnnotationReader.Resolve((PdfAnnotationReader.Resolve(widget.Elements["/AP"]) as PdfDictionary)?.Elements["/N"]) is not PdfDictionary normal)
		{
			return;
		}

		double[] matrix = rotation switch
		{
			90 => [0, 1, -1, 0, size.Width, 0],
			180 => [-1, 0, 0, -1, size.Width, size.Height],
			_ => [0, -1, 1, 0, 0, size.Height],
		};
		foreach (PdfDictionary drawing in normal.Stream != null ? [normal] : normal.Elements.Values.Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>())
		{
			drawing.Elements["/Matrix"] = new PdfArray(drawing.Owner, [.. matrix.Select(value => new PdfReal(value))]);
		}
	}

	/// <summary>
	/// Gives how much a field is turned on its page, counterclockwise.
	/// </summary>
	/// <param name="widget">The field on the page.</param>
	/// <returns>0, 90, 180 or 270 degrees.</returns>
	private static int RotationOf(PdfDictionary widget)
	{
		double rotation = PdfAnnotationReader.Number((PdfAnnotationReader.Resolve(widget.Elements["/MK"]) as PdfDictionary)?.Elements["/R"], 0) % 360;
		return rotation % 90 == 0 ? ((int)rotation + 360) % 360 : 0;
	}

	/// <summary>
	/// Gives the size of a field on its page.
	/// </summary>
	/// <param name="widget">The field on the page.</param>
	/// <returns>The size, or <see langword="null"/> without one.</returns>
	private static Size? SizeOf(PdfDictionary widget)
		=> widget.Elements.TryGetRectangle("/Rect", out PdfRectangle? area) && Math.Abs(area.X2 - area.X1) is > 0 and double width && Math.Abs(area.Y2 - area.Y1) is > 0 and double height
			? new(width, height)
			: null;

	/// <summary>
	/// Gives how the text of a field is written: its font, its size and its color.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns>The operators.</returns>
	private static string StyleOf(PdfDictionary field)
	{
		string style = PdfAnnotationReader.TextOf(PdfFormReader.Inherited(field, "/DA"));
		style = style.Length > 0 ? style : PdfAnnotationReader.TextOf(field.Owner.Catalog.GetAcroForm()?.Elements["/DA"]);
		return FontOf(style).Length > 1 ? style : "/Helv 0 Tf 0 g";
	}

	/// <summary>
	/// Gives the operands of the font.
	/// </summary>
	/// <param name="style">The operators of a text.</param>
	/// <returns>The operators, and the index of the one of the font; -1 without one.</returns>
	private static (string[] Parts, int Index) FontOperator(string style)
	{
		string[] parts = style.Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
		int index = Array.LastIndexOf(parts, "Tf");
		return (parts, index >= 2 && parts[index - 2].StartsWith('/') ? index : -1);
	}

	/// <summary>
	/// Gives the name of the font of a text.
	/// </summary>
	/// <param name="style">The operators of the text.</param>
	/// <returns>The name, with its slash; empty without one.</returns>
	private static string FontOf(string style) => FontOperator(style) is (string[] parts, > 0 and int index) ? parts[index - 2] : string.Empty;

	/// <summary>
	/// Gives the size of a text.
	/// </summary>
	/// <param name="style">The operators of the text.</param>
	/// <returns>The size, in points; 0 when it follows the field.</returns>
	private static double TextSizeOf(string style)
		=> FontOperator(style) is (string[] parts, > 0 and int index) && double.TryParse(parts[index - 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double size) && double.IsFinite(size) ? size : 0;

	/// <summary>
	/// Changes the size of a text.
	/// </summary>
	/// <param name="style">The operators of the text.</param>
	/// <param name="size">The size, in points.</param>
	/// <returns>The operators.</returns>
	private static string WithSize(string style, double size)
	{
		(string[] parts, int index) = FontOperator(style);
		parts[index - 1] = Text($"{size}");
		return string.Join(' ', parts);
	}

	/// <summary>
	/// Writes numbers as a document does.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The text written.</returns>
	private static string Text(FormattableString text)
		=> string.Format(CultureInfo.InvariantCulture, text.Format, [.. text.GetArguments().Select(value => value is double number ? number.ToString("0.####", CultureInfo.InvariantCulture) : value)]);

	/// <summary>
	/// Gives the font of a field when it is one every reader has, with a list of letters of its own (the forms made with
	/// Acrobat): FreePDF does not write with it, but does with the same font without the list.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="name">The name of the font in the form.</param>
	/// <returns>The font, or <see langword="null"/> for another one.</returns>
	private string? StandardFontOf(PdfDictionary field, string name)
	{
		var resources = (PdfAnnotationReader.Resolve(field.Elements["/DR"]) ?? PdfAnnotationReader.Resolve(document.Catalog.GetAcroForm()?.Elements["/DR"])) as PdfDictionary;
		return PdfAnnotationReader.Resolve((PdfAnnotationReader.Resolve(resources?.Elements["/Font"]) as PdfDictionary)?.Elements[name]) is PdfDictionary font
			&& PdfAnnotationReader.NameOf(font.Elements["/Subtype"]) == "/Type1" && PdfAnnotationReader.Resolve(font.Elements["/Encoding"]) is PdfDictionary
			&& !font.Elements.ContainsKey("/FontDescriptor")
			&& PdfAnnotationReader.NameOf(font.Elements["/BaseFont"]) is "/Helvetica" or "/Helvetica-Bold" or "/Helvetica-Oblique" or "/Helvetica-BoldOblique"
				or "/Times-Roman" or "/Times-Bold" or "/Times-Italic" or "/Times-BoldItalic" or "/Courier" or "/Courier-Bold" or "/Courier-Oblique" or "/Courier-BoldOblique"
			? PdfAnnotationReader.NameOf(font.Elements["/BaseFont"])
			: null;
	}

	/// <summary>
	/// Gives a font every reader has.
	/// </summary>
	/// <param name="name">Its name, with its slash.</param>
	/// <returns>The font.</returns>
	private PdfReference Font(string name)
	{
		if (!this.fonts.TryGetValue(name, out PdfReference? font))
		{
			var dictionary = new PdfDictionary(document) { Elements = { ["/Type"] = new PdfName("/Font"), ["/Subtype"] = new PdfName("/Type1"), ["/BaseFont"] = new PdfName(name), ["/Encoding"] = new PdfName("/WinAnsiEncoding") } };
			document.Internals.AddObject(dictionary);
			this.fonts[name] = font = dictionary.Reference!;
		}

		return font;
	}
}
