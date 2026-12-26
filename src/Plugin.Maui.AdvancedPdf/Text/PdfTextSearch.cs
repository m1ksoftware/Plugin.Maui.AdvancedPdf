// --------------------------------------------------------------------------------------------------------------------
// File:        PdfTextSearch.cs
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

using System.Globalization;
using System.Text;
using Plugin.Maui.AdvancedPdf.Layout;

namespace Plugin.Maui.AdvancedPdf.Text;

/// <summary>
/// A text found on a page.
/// </summary>
/// <param name="Page">The page, from 0.</param>
/// <param name="Start">The first character, in the text of the page.</param>
/// <param name="Length">The characters.</param>
/// <param name="Bounds">The rectangles to highlight on the page as drawn, one for each line of the text found.</param>
internal sealed record PdfTextMatch(int Page, int Start, int Length, IReadOnlyList<PdfRect> Bounds);

/// <summary>
/// A link of a page.
/// </summary>
/// <param name="Page">The page of the link, from 0.</param>
/// <param name="Bounds">The area of the link on the page as drawn.</param>
/// <param name="TargetPage">The page it opens, from 0; -1 for a web address.</param>
/// <param name="Uri">The web address it opens, or <see langword="null"/>.</param>
internal sealed record PdfLink(int Page, PdfRect Bounds, int TargetPage, Uri? Uri);

/// <summary>
/// The search of a text in the pages, the same on every engine: without regard to upper and lower case and to accents
/// ("citta" finds "Città"), with the words of the text separated by any space (also the end of a line).
/// </summary>
/// <remarks>
/// Each character is folded on its own (one character for one), so the positions of the folded text are the positions
/// of the text of the page.
/// </remarks>
internal static class PdfTextSearch
{
	/// <summary>
	/// Folds a text: lower case, without accents, every space as one space character.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The folded text, as long as the text.</returns>
	public static string Fold(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		var folded = new StringBuilder(text.Length);
		foreach (char character in text)
		{
			folded.Append(FoldCharacter(character));
		}

		return folded.ToString();
	}

	/// <summary>
	/// Prepares a text to search: folded, the spaces at the ends removed and the others made one.
	/// </summary>
	/// <param name="query">The text.</param>
	/// <returns>The text to search; empty when there is nothing to search.</returns>
	public static string PrepareQuery(string? query)
	{
		if (string.IsNullOrWhiteSpace(query))
		{
			return string.Empty;
		}

		return string.Join(' ', Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries));
	}

	/// <summary>
	/// Finds a text on a page.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <param name="query">The text to search, prepared by <see cref="PrepareQuery"/>.</param>
	/// <returns>The texts found, in order, without overlapping.</returns>
	public static List<PdfTextMatch> Find(PdfPageText page, string query)
	{
		ArgumentNullException.ThrowIfNull(page);
		var matches = new List<PdfTextMatch>();
		if (string.IsNullOrEmpty(query))
		{
			return matches;
		}

		string text = Fold(page.Text);
		int start = text.IndexOf(query, StringComparison.Ordinal);
		while (start >= 0)
		{
			matches.Add(new(page.Page, start, query.Length, LineBounds(page, start, query.Length)));
			start = text.IndexOf(query, start + query.Length, StringComparison.Ordinal);
		}

		return matches;
	}

	/// <summary>
	/// Gives the rectangles of a part of the text: the characters of the same line joined in one rectangle.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <param name="start">The first character.</param>
	/// <param name="length">The characters.</param>
	/// <returns>One rectangle for each line.</returns>
	public static List<PdfRect> LineBounds(PdfPageText page, int start, int length)
	{
		ArgumentNullException.ThrowIfNull(page);
		var lines = new List<PdfRect>();
		PdfRect? current = null;
		bool? vertical = null;
		for (int index = start; index < start + length && index < page.Text.Length; index++)
		{
			PdfRect bounds = page.BoundsOf(index);
			if (bounds.Width <= 0 && bounds.Height <= 0)
			{
				continue;
			}

			if (current is { } line && SameLine(line, bounds, ref vertical))
			{
				current = Union(line, bounds);
			}
			else
			{
				if (current is { } done)
				{
					lines.Add(done);
				}

				current = bounds;
				vertical = null;
			}
		}

		if (current is { } last)
		{
			lines.Add(last);
		}

		return lines;
	}

	/// <summary>
	/// Folds a character: lower case and without accents; a space of any kind is a space.
	/// </summary>
	/// <param name="character">The character.</param>
	/// <returns>The folded character.</returns>
	private static char FoldCharacter(char character)
	{
		if (char.IsWhiteSpace(character))
		{
			return ' ';
		}

		if (character < 128)
		{
			return char.ToLowerInvariant(character);
		}

		// The base letter of an accented one ("à" is "a" and a combining grave accent)
		string decomposed = character.ToString().Normalize(NormalizationForm.FormD);
		char basic = decomposed.Length > 0 && CharUnicodeInfo.GetUnicodeCategory(decomposed[0]) != UnicodeCategory.NonSpacingMark ? decomposed[0] : character;
		return char.ToLowerInvariant(basic);
	}

	/// <summary>
	/// Tells whether a character is on the same line as the ones before it: a horizontal line overlaps it vertically for
	/// at least half the smaller height; a vertical line (the text of a rotated page) overlaps it horizontally for at
	/// least half the smaller width and touches it.
	/// </summary>
	/// <param name="line">The line so far.</param>
	/// <param name="next">The next character.</param>
	/// <param name="vertical">Whether the line is vertical, known from its second character: the line under another one, or
	/// the column next to another one, is not the same line.</param>
	/// <returns><see langword="true"/> when on the same line.</returns>
	private static bool SameLine(PdfRect line, PdfRect next, ref bool? vertical)
	{
		double overlap = Math.Min(line.Bottom, next.Bottom) - Math.Max(line.Y, next.Y);
		if (vertical != true && overlap >= Math.Min(line.Height, next.Height) / 2)
		{
			vertical = false;
			return true;
		}

		double horizontal = Math.Min(line.Right, next.Right) - Math.Max(line.X, next.X);
		double gap = Math.Max(next.Y - line.Bottom, line.Y - next.Bottom);
		if (vertical != false && horizontal >= Math.Min(line.Width, next.Width) / 2 && gap <= Math.Min(line.Height, next.Height) / 2)
		{
			vertical = true;
			return true;
		}

		return false;
	}

	/// <summary>
	/// Gives the rectangle that holds two rectangles.
	/// </summary>
	/// <param name="a">The first one.</param>
	/// <param name="b">The second one.</param>
	/// <returns>The rectangle that holds them.</returns>
	private static PdfRect Union(PdfRect a, PdfRect b)
	{
		double left = Math.Min(a.X, b.X);
		double top = Math.Min(a.Y, b.Y);
		return new(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
	}
}
