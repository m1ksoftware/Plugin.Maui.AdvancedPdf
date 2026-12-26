// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationReader.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-26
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
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Signing;
using Plugin.Maui.AdvancedPdf.Text;

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// Reads the annotations of a document with FreePDF. A file can hold anything: what is not valid is left out, and there
/// is a limit to how much is read.
/// </summary>
internal static class PdfAnnotationReader
{
	/// <summary>
	/// The annotations read at most.
	/// </summary>
	private const int MaxAnnotations = 10_000;

	/// <summary>
	/// The annotations read at most on a page: all of them are drawn together.
	/// </summary>
	private const int MaxOnPage = 2_000;

	/// <summary>
	/// The points read at most, of all the annotations: what is drawn for each of them takes much more memory than the file.
	/// </summary>
	private const int MaxPoints = 1_000_000;

	/// <summary>
	/// The points read at most on a page.
	/// </summary>
	private const int MaxPointsOnPage = 200_000;

	/// <summary>
	/// The items of the lists looked at at most, also of the lists that are not valid.
	/// </summary>
	private const int MaxValues = 20_000_000;

	/// <summary>
	/// The characters of a text read at most.
	/// </summary>
	private const int MaxText = 50_000;

	/// <summary>
	/// The characters read at most, of all the texts: the ones of a text are counted each time it is read.
	/// </summary>
	private const int MaxAllText = 10_000_000;

	/// <summary>
	/// The characters of a name at most: with more of them it is as if there were none.
	/// </summary>
	private const int MaxName = 200;

	/// <summary>
	/// The entries of the pages looked at at most, also the ones of the kinds not shown.
	/// </summary>
	private const int MaxEntries = 500_000;

	/// <summary>
	/// The flags of the annotations never shown on the screen: hidden, or only printed.
	/// </summary>
	private const int HiddenFlags = 2 | 32;

	/// <summary>
	/// The flags of the annotations not to change: read only, or locked.
	/// </summary>
	private const int LockedFlags = 64 | 128;

	/// <summary>
	/// Reads the annotations the library shows; the others (links, fields, stamps, ...) stay in the file.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="cancellation">Stops the reading.</param>
	/// <returns>The annotations, page by page.</returns>
	public static List<PdfAnnotationOrigin> Read(PdfDocument document, CancellationToken cancellation)
	{
		List<PdfAnnotationOrigin> found = [];
		var names = new HashSet<string>(StringComparer.Ordinal);
		var known = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
		var budget = new Budget(cancellation);
		int entries = MaxEntries;
		for (int page = 1; page <= document.PageCount; page++)
		{
			cancellation.ThrowIfCancellationRequested();
			PdfPage pdfPage = document.Pages[page - 1];
			PdfArray? items = pdfPage.Elements.GetArray("/Annots");
			if (items == null || items.Elements.Count == 0)
			{
				continue;
			}

			PdfPageSpace space = PdfSignatureDocument.SpaceOf(pdfPage);
			int before = found.Count;
			budget.StartPage();
			for (int i = 0; i < items.Elements.Count && found.Count < MaxAnnotations && found.Count - before < MaxOnPage && !budget.IsOver && entries > 0; i++)
			{
				entries--;
				if (entries % 1024 == 0)
				{
					cancellation.ThrowIfCancellationRequested();
				}

				if (Resolve(items.Elements[i]) is not PdfDictionary dictionary || !known.Add(dictionary))
				{
					// Not an annotation, or one already read: the PDF wants each of them on one page, once
					continue;
				}

				PdfAnnotation? annotation;
				string mark;
				try
				{
					annotation = ReadOne(dictionary, page, space, budget)?.Checked();
					if (annotation == null)
					{
						continue;
					}

					mark = MarkOf(dictionary, budget);
				}
				catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
				{
					// Values of another type, or out of any page: an annotation that cannot be shown
					continue;
				}

				// Without a name, or with the one of another: its place in the file
				string name = NameIn(dictionary);
				if (name.Length == 0 || !names.Add(name))
				{
					name = $"{page}:{i}";
					while (!names.Add(name))
					{
						name += "'";
					}
				}

				found.Add(new(annotation with { Id = name }, i, mark));
			}
		}

		return found;
	}

	/// <summary>
	/// Gives what tells an annotation of a file, and that nobody changed it: its kind, its rectangle, its name, its time, its
	/// color and its texts, as written.
	/// </summary>
	/// <param name="dictionary">The annotation.</param>
	/// <param name="budget">How much can still be read; <see langword="null"/> for an annotation already read once.</param>
	/// <returns>The mark.</returns>
	public static string MarkOf(PdfDictionary dictionary, Budget? budget = null)
	{
		double[] rect = Numbers(dictionary.Elements["/Rect"], 4);
		double[] color = Numbers(dictionary.Elements["/C"], 4);
		int texts = HashCode.Combine(Text(dictionary, "/NM", budget), Text(dictionary, "/M", budget), Text(dictionary, "/Contents", budget), Text(dictionary, "/T", budget));
		return string.Create(CultureInfo.InvariantCulture, $"{NameOf(dictionary.Elements["/Subtype"])} {Rounded(rect, 1)} {Rounded(color, 2)} {texts}");

		static string Rounded(double[] values, int digits) => string.Join(' ', values.Select(value => Math.Round(value, digits).ToString(CultureInfo.InvariantCulture)));
	}

	/// <summary>
	/// Gives the name of an annotation (<c>/NM</c>), which tells it from the others of its page.
	/// </summary>
	/// <param name="dictionary">The annotation.</param>
	/// <returns>The name; empty without one, or with one too long.</returns>
	public static string NameIn(PdfDictionary dictionary) => TextOf(dictionary.Elements["/NM"]) is { Length: <= MaxName } name ? name : string.Empty;

	/// <summary>
	/// Gives the object an item stands for.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns>The object of a reference, or the item.</returns>
	public static PdfItem? Resolve(PdfItem? item) => item is PdfReference reference ? reference.Value : item;

	/// <summary>
	/// Gives a name, written in the annotation or as an object of its own.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns>The name, with its slash; empty when it is not a name.</returns>
	public static string NameOf(PdfItem? item) => Resolve(item) switch
	{
		PdfName name => name.Value,
		PdfNameObject name => name.Value,
		_ => string.Empty,
	};

	/// <summary>
	/// Reads the flags of an annotation.
	/// </summary>
	/// <param name="dictionary">The annotation.</param>
	/// <returns>The flags.</returns>
	public static int FlagsOf(PdfDictionary dictionary) => (int)Number(dictionary.Elements["/F"], 0);

	/// <summary>
	/// Reads an annotation.
	/// </summary>
	/// <param name="dictionary">The annotation in the file.</param>
	/// <param name="page">Its page, from 1.</param>
	/// <param name="space">The space of the page.</param>
	/// <param name="budget">How much can still be read.</param>
	/// <returns>The annotation, or <see langword="null"/> for a kind not shown or one that is hidden, not complete or too large.</returns>
	private static PdfAnnotation? ReadOne(PdfDictionary dictionary, int page, PdfPageSpace space, Budget budget)
	{
		int flags = FlagsOf(dictionary);
		if ((flags & HiddenFlags) != 0 || KindOf(dictionary) is not { } kind)
		{
			return null;
		}

		// An answer to another annotation has no place of its own on the page
		if (kind == PdfAnnotationKind.Note && dictionary.Elements.ContainsKey("/IRT"))
		{
			return null;
		}

		double[] rect = Numbers(dictionary.Elements["/Rect"], 4);
		if (rect.Length < 4)
		{
			return null;
		}

		var annotation = new PdfAnnotation(kind, page)
		{
			Opacity = Math.Clamp(Number(dictionary.Elements["/CA"], 1), 0, 1),
			Text = Text(dictionary, "/Contents", budget),
			Author = Text(dictionary, "/T", budget) is { Length: > 0 } author ? author : null,
			ModifiedAt = DateOf(Text(dictionary, "/M", budget)),
			IsLocked = (flags & LockedFlags) != 0,
		};
		Color? color = ColorOf(dictionary.Elements["/C"]);
		PdfRect box = space.ToDisplay(rect[0], rect[1], rect[2], rect[3]);
		var bounds = new Rect(box.X, box.Y, box.Width, box.Height);
		switch (kind)
		{
			case PdfAnnotationKind.Highlight or PdfAnnotationKind.Underline or PdfAnnotationKind.StrikeOut or PdfAnnotationKind.Squiggly:
				if (AreasOf(dictionary, space, budget) is not { } areas)
				{
					return null;
				}

				if (areas.Count == 0 && bounds.Width > 0 && bounds.Height > 0)
				{
					areas.Add(bounds);
				}

				// A wavy line is drawn with many more points than its area has
				return areas.Count == 0 || !budget.Take(kind == PdfAnnotationKind.Squiggly ? PdfAnnotationArt.WavesOf(areas) : 0)
					? null
					: annotation with { Areas = areas, Color = color ?? annotation.Color };

			case PdfAnnotationKind.Ink:
				return StrokesOf(dictionary, space, budget) is not { Count: > 0 } strokes ? null : annotation with { Strokes = strokes, Color = color ?? Colors.Black, Thickness = BorderOf(dictionary) };

			case PdfAnnotationKind.Note:
				// The icon has a size of its own, whatever the rectangle
				return annotation with { Bounds = new(bounds.X, bounds.Y, PdfAnnotation.NoteSize, PdfAnnotation.NoteSize), Color = color ?? annotation.Color };

			case PdfAnnotationKind.Line or PdfAnnotationKind.Arrow:
				double[] ends = Numbers(dictionary.Elements["/L"], 4);
				if (ends.Length < 4)
				{
					return null;
				}

				(double x1, double y1) = space.ToDisplay(ends[0], ends[1]);
				(double x2, double y2) = space.ToDisplay(ends[2], ends[3]);

				// An arrow only at the start points there
				bool back = kind == PdfAnnotationKind.Arrow && !IsArrow(dictionary, 1);
				return annotation with
				{
					Start = back ? new(x2, y2) : new(x1, y1),
					End = back ? new(x1, y1) : new(x2, y2),
					Color = color ?? Colors.Black,
					Thickness = BorderOf(dictionary),
				};

			case PdfAnnotationKind.FreeText:
				(Color text, double size) = AppearanceOf(Text(dictionary, "/DA", budget));

				// The frame has a width only when it is written: the default of the others would draw one never asked
				bool framed = dictionary.Elements.ContainsKey("/BS") || dictionary.Elements.ContainsKey("/Border");
				return annotation with
				{
					Bounds = Inside(bounds, dictionary, space),
					Color = text,
					FontSize = size,
					FillColor = color is { Alpha: > 0 } ? color : null,
					Thickness = framed ? BorderOf(dictionary) : 0,
				};

			default:
				return annotation with
				{
					Bounds = Inside(bounds, dictionary, space),
					Color = color ?? Colors.Black,
					FillColor = ColorOf(dictionary.Elements["/IC"]) is { Alpha: > 0 } fill ? fill : null,
					Thickness = color is { Alpha: 0 } ? 0 : BorderOf(dictionary),
				};
		}
	}

	/// <summary>
	/// Gives the kind of an annotation of a file.
	/// </summary>
	/// <param name="dictionary">The annotation.</param>
	/// <returns>The kind, or <see langword="null"/> for one not shown by the library.</returns>
	public static PdfAnnotationKind? KindOf(PdfDictionary dictionary) => NameOf(dictionary.Elements["/Subtype"]) switch
	{
		"/Highlight" => PdfAnnotationKind.Highlight,
		"/Underline" => PdfAnnotationKind.Underline,
		"/StrikeOut" => PdfAnnotationKind.StrikeOut,
		"/Squiggly" => PdfAnnotationKind.Squiggly,
		"/Ink" => PdfAnnotationKind.Ink,
		"/Text" => PdfAnnotationKind.Note,
		"/FreeText" => PdfAnnotationKind.FreeText,
		"/Square" => PdfAnnotationKind.Rectangle,
		"/Circle" => PdfAnnotationKind.Ellipse,
		"/Line" => IsArrow(dictionary, 0) || IsArrow(dictionary, 1) ? PdfAnnotationKind.Arrow : PdfAnnotationKind.Line,
		_ => null,
	};

	/// <summary>
	/// Tells whether an end of a line has an arrow.
	/// </summary>
	/// <param name="dictionary">The line.</param>
	/// <param name="end">0 for the start, 1 for the end.</param>
	/// <returns><see langword="true"/> with an arrow.</returns>
	public static bool IsArrow(PdfDictionary dictionary, int end)
		=> Resolve(dictionary.Elements["/LE"]) is PdfArray ends && end < ends.Elements.Count && NameOf(ends.Elements[end]) is "/OpenArrow" or "/ClosedArrow";

	/// <summary>
	/// Gives the area inside the margins of a rectangle (<c>/RD</c>), where a shape or a text is.
	/// </summary>
	/// <param name="bounds">The rectangle on the page as seen.</param>
	/// <param name="dictionary">The annotation.</param>
	/// <param name="space">The space of the page.</param>
	/// <returns>The area.</returns>
	private static Rect Inside(Rect bounds, PdfDictionary dictionary, PdfPageSpace space)
	{
		double[] rect = Numbers(dictionary.Elements["/Rect"], 4);
		double[] margins = Numbers(dictionary.Elements["/RD"], 4);
		if (margins.Length < 4 || margins.Any(margin => margin < 0))
		{
			return bounds;
		}

		double left = Math.Min(rect[0], rect[2]) + margins[0], bottom = Math.Min(rect[1], rect[3]) + margins[3];
		double right = Math.Max(rect[0], rect[2]) - margins[2], top = Math.Max(rect[1], rect[3]) - margins[1];
		if (right <= left || top <= bottom)
		{
			return bounds;
		}

		PdfRect inside = space.ToDisplay(left, bottom, right, top);
		return new(inside.X, inside.Y, inside.Width, inside.Height);
	}

	/// <summary>
	/// Reads the areas of a text marked.
	/// </summary>
	/// <param name="dictionary">The annotation.</param>
	/// <param name="space">The space of the page.</param>
	/// <param name="budget">How much can still be read.</param>
	/// <returns>The areas on the page as seen; <see langword="null"/> when they are too many.</returns>
	private static List<Rect>? AreasOf(PdfDictionary dictionary, PdfPageSpace space, Budget budget)
	{
		List<Rect> areas = [];
		double[] corners = Numbers(dictionary.Elements["/QuadPoints"], int.MaxValue, budget);
		if (!budget.Take(corners.Length / 2))
		{
			return null;
		}

		for (int i = 0; i + 8 <= corners.Length; i += 8)
		{
			// The four corners, in any order
			double[] x = [corners[i], corners[i + 2], corners[i + 4], corners[i + 6]];
			double[] y = [corners[i + 1], corners[i + 3], corners[i + 5], corners[i + 7]];
			PdfRect area = space.ToDisplay(x.Min(), y.Min(), x.Max(), y.Max());
			if (area.Width > 0 && area.Height > 0)
			{
				areas.Add(new(area.X, area.Y, area.Width, area.Height));
			}
		}

		return areas;
	}

	/// <summary>
	/// Reads the strokes of a drawing: all of them or none, or the drawing would lose the others once changed and saved.
	/// </summary>
	/// <param name="dictionary">The annotation.</param>
	/// <param name="space">The space of the page.</param>
	/// <param name="budget">How much can still be read.</param>
	/// <returns>The strokes on the page as seen; <see langword="null"/> when they are too many.</returns>
	private static List<IReadOnlyList<Point>>? StrokesOf(PdfDictionary dictionary, PdfPageSpace space, Budget budget)
	{
		List<IReadOnlyList<Point>> strokes = [];
		PdfArray? list = Resolve(dictionary.Elements["/InkList"]) as PdfArray;
		for (int i = 0; i < (list?.Elements.Count ?? 0); i++)
		{
			// Also an empty stroke counts, and a dot is drawn with some points
			double[] values = Numbers(list!.Elements[i], int.MaxValue, budget);
			if (!budget.Take(Math.Max(6, values.Length / 2)))
			{
				return null;
			}

			if (values.Length >= 2)
			{
				strokes.Add([.. Enumerable.Range(0, values.Length / 2).Select(j => space.ToDisplay(values[2 * j], values[(2 * j) + 1])).Select(point => new Point(point.X, point.Y))]);
			}
		}

		return strokes;
	}

	/// <summary>
	/// Reads a color: gray, RGB or CMYK, from the number of its values; transparent without values.
	/// </summary>
	/// <param name="item">The values.</param>
	/// <returns>The color, or <see langword="null"/> when it is not written.</returns>
	private static Color? ColorOf(PdfItem? item)
	{
		if (Resolve(item) is not PdfArray)
		{
			return null;
		}

		return ColorOf(Numbers(item, 4));
	}

	/// <summary>
	/// Makes a color from its values.
	/// </summary>
	/// <param name="values">One value (gray), three (RGB) or four (CMYK), from 0 to 1.</param>
	/// <returns>The color; transparent for another number of values.</returns>
	private static Color ColorOf(double[] values)
	{
		double At(int index) => Math.Clamp(values[index], 0, 1);

		// To the nearest of the 256 values: the files write few digits, and a color must stay the one it was
		static Color Of(double red, double green, double blue) => Color.FromRgb((byte)Math.Round(red * 255), (byte)Math.Round(green * 255), (byte)Math.Round(blue * 255));
		return values.Length switch
		{
			1 => Of(At(0), At(0), At(0)),
			3 => Of(At(0), At(1), At(2)),
			4 => Of((1 - At(0)) * (1 - At(3)), (1 - At(1)) * (1 - At(3)), (1 - At(2)) * (1 - At(3))),
			_ => new Color(0, 0, 0, 0),
		};
	}

	/// <summary>
	/// Reads the width of the lines.
	/// </summary>
	/// <param name="dictionary">The annotation.</param>
	/// <returns>The width; 1, the default of the PDF, when it is not written.</returns>
	private static double BorderOf(PdfDictionary dictionary)
	{
		double width = 1;
		if (Resolve(dictionary.Elements["/BS"]) is PdfDictionary style)
		{
			width = Number(style.Elements["/W"], 1);
		}
		else if (Numbers(dictionary.Elements["/Border"], 3) is { Length: 3 } border)
		{
			width = border[2];
		}

		return Math.Clamp(width, 0, 100);
	}

	/// <summary>
	/// Reads how a text is written (<c>/DA</c>, e.g. <c>/Helv 12 Tf 0 0 1 rg</c>).
	/// </summary>
	/// <param name="text">The operators.</param>
	/// <returns>The color and the size of the text.</returns>
	private static (Color Color, double Size) AppearanceOf(string text)
	{
		Color color = Colors.Black;
		double size = 12;
		List<double> values = [];
		foreach (string part in text.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
		{
			if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value))
			{
				values.Add(value);
				continue;
			}

			if (part == "Tf" && values.Count > 0 && values[^1] > 0)
			{
				size = Math.Clamp(values[^1], 1, 1000);
			}
			else if (part is "g" or "rg" or "k" && values.Count == (part == "g" ? 1 : part == "rg" ? 3 : 4))
			{
				color = ColorOf([.. values]);
			}

			values.Clear();
		}

		return (color, size);
	}

	/// <summary>
	/// Reads a date (<c>D:20261226153000+01'00'</c>).
	/// </summary>
	/// <param name="text">The date.</param>
	/// <returns>The date, or <see langword="null"/> when it is not valid.</returns>
	private static DateTimeOffset? DateOf(string text)
	{
		string digits = text.StartsWith("D:", StringComparison.Ordinal) ? text[2..] : text;
		int length = digits.TakeWhile(char.IsAsciiDigit).Count();
		if (length < 8)
		{
			return null;
		}

		string date = digits[..Math.Min(length, 14)].PadRight(14, '0');
		if (!DateTime.TryParseExact(date, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime local))
		{
			return null;
		}

		// The zone: +01'00', -05'30', Z or nothing
		string zone = digits[length..].Replace("'", string.Empty, StringComparison.Ordinal);
		TimeSpan offset = TimeSpan.Zero;
		if (zone.Length >= 5 && zone[0] is '+' or '-'
			&& int.TryParse(zone.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int hours) && int.TryParse(zone.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
			&& hours <= 13 && minutes < 60)
		{
			offset = new TimeSpan(hours, minutes, 0) * (zone[0] == '-' ? -1 : 1);
		}

		try
		{
			return new DateTimeOffset(local, offset);
		}
		catch (ArgumentOutOfRangeException)
		{
			return null;
		}
	}

	/// <summary>
	/// Reads a text.
	/// </summary>
	/// <param name="dictionary">The annotation.</param>
	/// <param name="key">The key.</param>
	/// <param name="budget">How much can still be read; <see langword="null"/> for an annotation already read once.</param>
	/// <returns>The text, or empty.</returns>
	public static string Text(PdfDictionary dictionary, string key, Budget? budget = null)
	{
		string text = TextOf(dictionary.Elements[key]);
		text = text.Length > MaxText ? text[..MaxText] : text;
		budget?.Read(text);
		return text;
	}

	/// <summary>
	/// Gives a text, written in the annotation or as an object of its own.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns>The text, or empty.</returns>
	private static string TextOf(PdfItem? item) => Resolve(item) switch
	{
		PdfString value => value.Value,
		PdfStringObject value => value.Value,
		_ => string.Empty,
	};

	/// <summary>
	/// Reads a number.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <param name="missing">The value when there is none.</param>
	/// <returns>The number.</returns>
	private static double Number(PdfItem? item, double missing) => Resolve(item) switch
	{
		PdfReal real when double.IsFinite(real.Value) => real.Value,
		PdfInteger integer => integer.Value,
		PdfLongInteger large => large.Value,
		PdfRealObject real when double.IsFinite(real.Value) => real.Value,
		PdfIntegerObject integer => integer.Value,
		PdfLongIntegerObject large => large.Value,
		_ => missing,
	};

	/// <summary>
	/// Reads the numbers of an array.
	/// </summary>
	/// <param name="item">The array.</param>
	/// <param name="most">How many are read at most.</param>
	/// <param name="budget">How much can still be read; <see langword="null"/> for a few values.</param>
	/// <returns>The numbers; none when one of them is not a number.</returns>
	private static double[] Numbers(PdfItem? item, int most, Budget? budget = null)
	{
		// A rectangle is an object of its own in FreePDF
		if (Resolve(item) is PdfRectangle rectangle)
		{
			return [rectangle.X1, rectangle.Y1, rectangle.X2, rectangle.Y2];
		}

		if (Resolve(item) is not PdfArray array)
		{
			return [];
		}

		// Grows with the numbers found: a long list can be of something else
		int count = Math.Min(array.Elements.Count, most);
		var values = new List<double>(Math.Min(count, 1024));
		for (int i = 0; i < count; i++)
		{
			double value = Number(array.Elements[i], double.NaN);
			if (double.IsNaN(value) || budget?.Look() == false)
			{
				return [];
			}

			values.Add(value);
		}

		return [.. values];
	}

	/// <summary>
	/// How much of a document can still be read. A small file can ask for a lot: many annotations with the same long list.
	/// </summary>
	/// <param name="cancellation">Stops the reading.</param>
	internal sealed class Budget(CancellationToken cancellation)
	{
		/// <summary>
		/// The points left, of the document and of the page.
		/// </summary>
		private int points = MaxPoints, pointsOnPage = MaxPointsOnPage;

		/// <summary>
		/// The items of the lists left.
		/// </summary>
		private int values = MaxValues;

		/// <summary>
		/// The characters left.
		/// </summary>
		private int characters = MaxAllText;

		/// <summary>
		/// Gets a value indicating whether nothing more is read.
		/// </summary>
		public bool IsOver => this.points <= 0 || this.values <= 0 || this.characters <= 0;

		/// <summary>
		/// Goes to another page.
		/// </summary>
		public void StartPage() => this.pointsOnPage = MaxPointsOnPage;

		/// <summary>
		/// Counts an item of a list.
		/// </summary>
		/// <returns><see langword="false"/> when there are no more.</returns>
		public bool Look()
		{
			if (--this.values % 65536 == 0)
			{
				cancellation.ThrowIfCancellationRequested();
			}

			return this.values > 0;
		}

		/// <summary>
		/// Counts a text.
		/// </summary>
		/// <param name="text">The text.</param>
		public void Read(string text) => this.characters -= text.Length;

		/// <summary>
		/// Counts some points to draw.
		/// </summary>
		/// <param name="count">How many.</param>
		/// <returns><see langword="false"/> when they are more than the ones left: an annotation too large for the page is left out.</returns>
		public bool Take(int count)
		{
			if (count > this.points || count > this.pointsOnPage)
			{
				return false;
			}

			this.points -= count;
			this.pointsOnPage -= count;
			return true;
		}
	}
}
