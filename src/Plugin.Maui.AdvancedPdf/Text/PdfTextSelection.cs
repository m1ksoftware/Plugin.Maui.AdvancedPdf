// --------------------------------------------------------------------------------------------------------------------
// File:        PdfTextSelection.cs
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

using Plugin.Maui.AdvancedPdf.Layout;

namespace Plugin.Maui.AdvancedPdf.Text;

/// <summary>
/// A part of the text of a page: from <see cref="Start"/> to <see cref="End"/> excluded.
/// </summary>
/// <param name="Start">The first character.</param>
/// <param name="End">The character after the last one.</param>
internal readonly record struct PdfSelectionRange(int Start, int End)
{
	/// <summary>
	/// Gets the characters.
	/// </summary>
	public int Length => this.End - this.Start;
}

/// <summary>
/// The selection of the text of a page, the same on every engine without a selection of its own (Android): the character
/// under a finger, the word of a long press, the selection moved by its handles, the text selected.
/// </summary>
internal static class PdfTextSelection
{
	/// <summary>
	/// How far from a text a finger can start to mark it, in points.
	/// </summary>
	private const double StartDistance = 18;

	/// <summary>
	/// Finds the character at a point of the page.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <param name="x">The point, in points from the left side of the page.</param>
	/// <param name="y">The point, in points from the top side of the page.</param>
	/// <param name="nearest">Whether, out of every character, the nearest one is given (a handle dragged between lines).</param>
	/// <returns>The character, or -1.</returns>
	public static int HitTest(PdfPageText page, double x, double y, bool nearest)
	{
		ArgumentNullException.ThrowIfNull(page);
		int found = -1;
		double best = double.MaxValue;
		for (int index = 0; index < page.Text.Length; index++)
		{
			PdfRect bounds = page.BoundsOf(index);
			if (bounds.Width <= 0 && bounds.Height <= 0)
			{
				continue;
			}

			if (x >= bounds.X && x <= bounds.Right && y >= bounds.Y && y <= bounds.Bottom)
			{
				return index;
			}

			if (nearest)
			{
				// The distance from the rectangle, the vertical one counting more: the line first, then the place in it
				double dx = x < bounds.X ? bounds.X - x : x > bounds.Right ? x - bounds.Right : 0;
				double dy = y < bounds.Y ? bounds.Y - y : y > bounds.Bottom ? y - bounds.Bottom : 0;
				double distance = (dy * 4) + dx;
				if (distance < best)
				{
					best = distance;
					found = index;
				}
			}
		}

		return found;
	}

	/// <summary>
	/// Gives the word of a character: the characters around it up to the spaces.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <param name="index">The character.</param>
	/// <returns>The word; empty for a space.</returns>
	public static PdfSelectionRange WordAt(PdfPageText page, int index)
	{
		ArgumentNullException.ThrowIfNull(page);
		return WordAt(page.Text, index);
	}

	/// <summary>
	/// Gives the word of a character: the characters around it up to the spaces.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="index">The character.</param>
	/// <returns>The word; empty for a space.</returns>
	public static PdfSelectionRange WordAt(string text, int index)
	{
		ArgumentNullException.ThrowIfNull(text);
		if (index < 0 || index >= text.Length || char.IsWhiteSpace(text[index]))
		{
			return new(Math.Max(index, 0), Math.Max(index, 0));
		}

		int start = index;
		while (start > 0 && !char.IsWhiteSpace(text[start - 1]))
		{
			start--;
		}

		int end = index + 1;
		while (end < text.Length && !char.IsWhiteSpace(text[end]))
		{
			end++;
		}

		return new(start, end);
	}

	/// <summary>
	/// Moves an end of a selection to a character (a handle dragged): the other end stays; crossing it, the two swap.
	/// </summary>
	/// <param name="range">The selection.</param>
	/// <param name="index">The character reached.</param>
	/// <param name="movingStart">Whether the start handle is dragged (otherwise the end one).</param>
	/// <returns>The selection, at least one character.</returns>
	public static PdfSelectionRange Extend(PdfSelectionRange range, int index, bool movingStart)
	{
		if (index < 0)
		{
			return range;
		}

		int anchor = movingStart ? range.End - 1 : range.Start;
		return new(Math.Min(anchor, index), Math.Max(anchor, index) + 1);
	}

	/// <summary>
	/// Gives the areas of the words between two points of a page, as a highlighter marks them.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <param name="from">Where the finger started.</param>
	/// <param name="to">Where the finger is.</param>
	/// <returns>One area for each line; none when the finger did not start near a text.</returns>
	public static IReadOnlyList<Rect> AreasBetween(PdfPageText page, Point from, Point to)
	{
		ArgumentNullException.ThrowIfNull(page);
		int first = HitTest(page, from.X, from.Y, nearest: true);
		if (first < 0)
		{
			return [];
		}

		PdfRect near = page.BoundsOf(first);
		if (!new Rect(near.X, near.Y, near.Width, near.Height).Inflate(StartDistance, StartDistance).Contains(from))
		{
			return [];
		}

		int last = from == to ? first : HitTest(page, to.X, to.Y, nearest: true);
		PdfSelectionRange start = WordAt(page, Math.Min(first, last));
		PdfSelectionRange end = WordAt(page, Math.Max(first, last));
		return [.. PdfTextSearch.LineBounds(page, start.Start, end.End - start.Start).Select(line => new Rect(line.X, line.Y, line.Width, line.Height))];
	}

	/// <summary>
	/// Gives the text of a selection, without spaces at the ends.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <param name="range">The selection.</param>
	/// <returns>The text.</returns>
	public static string TextOf(PdfPageText page, PdfSelectionRange range)
	{
		ArgumentNullException.ThrowIfNull(page);
		int start = Math.Clamp(range.Start, 0, page.Text.Length);
		int end = Math.Clamp(range.End, start, page.Text.Length);
		return page.Text[start..end].Trim();
	}
}
