// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationText.cs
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

using System.Text;

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// The text of an annotation written on the page: the same lines in the viewer and in the file, measured with the widths
/// of Helvetica (one of the fonts every PDF reader has).
/// </summary>
internal static class PdfAnnotationText
{
	/// <summary>
	/// The space between the area and its text.
	/// </summary>
	public const double Padding = 3;

	/// <summary>
	/// The height of a line, for a text of size 1.
	/// </summary>
	public const double LineHeight = 1.2;

	/// <summary>
	/// The lines written at most (a file may hold a text of any length).
	/// </summary>
	private const int MaxLines = 500;

	/// <summary>
	/// The characters of Windows-1252 from 128 to 159; 0 for the ones not used.
	/// </summary>
	private static readonly char[] Upper =
	[
		'€', '\0', '‚', 'ƒ', '„', '…', '†', '‡', 'ˆ', '‰', 'Š', '‹', 'Œ', '\0', 'Ž', '\0',
		'\0', '‘', '’', '“', '”', '•', '–', '—', '˜', '™', 'š', '›', 'œ', '\0', 'ž', 'Ÿ',
	];

	/// <summary>
	/// The widths of Helvetica for the characters of Windows-1252 from 32, in thousandths of the size.
	/// </summary>
	private static readonly short[] Widths =
	[
		278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
		556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
		1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
		667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
		333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
		556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584, 350,
		556, 350, 222, 556, 333, 1000, 556, 556, 333, 1000, 667, 333, 1000, 350, 611, 350,
		350, 222, 222, 333, 333, 350, 556, 1000, 333, 1000, 500, 333, 944, 350, 500, 667,
		278, 333, 556, 556, 556, 556, 260, 556, 333, 737, 370, 556, 584, 333, 737, 333,
		400, 584, 333, 333, 333, 556, 537, 278, 333, 333, 365, 556, 834, 834, 834, 611,
		667, 667, 667, 667, 667, 667, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278,
		722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611,
		556, 556, 556, 556, 556, 556, 889, 500, 556, 556, 556, 556, 278, 278, 278, 278,
		556, 556, 556, 556, 556, 556, 556, 584, 611, 556, 556, 556, 556, 500, 556, 500,
	];

	/// <summary>
	/// Writes a text in Windows-1252, the encoding of the fonts of the PDF readers.
	/// </summary>
	/// <param name="text">The text, on one line.</param>
	/// <returns>The bytes, or <see langword="null"/> when a character is not in it.</returns>
	public static byte[]? Encode(string text)
	{
		byte[] bytes = new byte[text.Length];
		for (int i = 0; i < text.Length; i++)
		{
			int code = CodeOf(text[i]);
			if (code < 0)
			{
				return null;
			}

			bytes[i] = (byte)code;
		}

		return bytes;
	}

	/// <summary>
	/// Measures a text on one line.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="size">The size of the font, in points.</param>
	/// <returns>The width, in points.</returns>
	public static double Measure(string text, double size)
	{
		double width = 0;
		foreach (char character in text)
		{
			width += WidthOf(character);
		}

		return width * size;
	}

	/// <summary>
	/// Splits a text into lines: where it says, and between two words (or within a long one) when it is wider than the
	/// area.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="size">The size of the font, in points.</param>
	/// <param name="width">The width of the lines, in points.</param>
	/// <returns>The lines.</returns>
	public static List<string> Lines(string text, double size, double width)
	{
		List<string> lines = [];
		double available = Math.Max(width, 0) / size;
		var line = new StringBuilder();
		foreach (string paragraph in text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\t', ' ').Split('\n', MaxLines + 1))
		{
			double used = 0;
			int space = -1;
			line.Clear();
			foreach (char character in paragraph)
			{
				if (char.IsControl(character))
				{
					continue;
				}

				double next = WidthOf(character);
				if (used + next > available && line.Length > 0 && character != ' ' && !char.IsLowSurrogate(character))
				{
					// The last word goes on the next line, or a word longer than the line goes on there
					string rest = space >= 0 ? line.ToString(space + 1, line.Length - space - 1) : string.Empty;
					lines.Add((space >= 0 ? line.ToString(0, space) : line.ToString()).TrimEnd());
					if (lines.Count >= MaxLines)
					{
						return lines;
					}

					line.Clear().Append(rest);
					used = Measure(rest, 1);
					space = -1;
				}

				if (character == ' ')
				{
					space = line.Length;
				}

				line.Append(character);
				used += next;
			}

			lines.Add(line.ToString().TrimEnd());
			if (lines.Count >= MaxLines)
			{
				return lines;
			}
		}

		return lines;
	}

	/// <summary>
	/// Gives the area a text needs.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="size">The size of the font, in points.</param>
	/// <param name="maxWidth">The widest it can be, in points.</param>
	/// <returns>The size, the space around the text included.</returns>
	public static Size SizeOf(string text, double size, double maxWidth)
	{
		List<string> lines = Lines(text, size, maxWidth - (2 * Padding));
		double width = lines.Count == 0 ? 0 : lines.Max(line => Measure(line, size));

		// A little more than measured: the lines must not break again for a rounding
		return new(Math.Min(maxWidth, Math.Ceiling(width) + 1 + (2 * Padding)), (lines.Count * size * LineHeight) + (2 * Padding));
	}

	/// <summary>
	/// Gives the code of a character in Windows-1252.
	/// </summary>
	/// <param name="character">The character.</param>
	/// <returns>The code, or -1.</returns>
	private static int CodeOf(char character)
	{
		if (character is >= ' ' and <= '~' or >= '\u00A0' and <= 'ÿ')
		{
			return character;
		}

		int upper = character == '\0' ? -1 : Array.IndexOf(Upper, character);
		return upper < 0 ? -1 : 128 + upper;
	}

	/// <summary>
	/// Gives the width of a character for a font of size 1: of Helvetica, or about the one of the other writings.
	/// </summary>
	/// <param name="character">The character.</param>
	/// <returns>The width.</returns>
	private static double WidthOf(char character)
	{
		int code = CodeOf(character);
		return code >= 0
			? Widths[code - 32] / 1000d
			: character switch
			{
				// The ideographs and the syllables of the East fill a square; the two halves of an emoji share it
				>= '\u2E80' and <= '\uD7FF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFF60' => 1,
				>= '\uD800' and <= '\uDFFF' => 0.6,
				_ => 0.62,
			};
	}
}
