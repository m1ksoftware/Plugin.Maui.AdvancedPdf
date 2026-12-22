// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPageText.cs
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
/// The text of a page, for the search and the selection: the characters in reading order (words separated by one space)
/// and the rectangle of each character on the page as drawn (points from the top left corner; empty for the spaces
/// added between words).
/// </summary>
internal sealed class PdfPageText
{
	/// <summary>
	/// The rectangle of each character of <see cref="Text"/>.
	/// </summary>
	private readonly PdfRect[] bounds;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfPageText"/> class.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="text">The text.</param>
	/// <param name="bounds">The rectangle of each character of the text.</param>
	public PdfPageText(int page, string text, PdfRect[] bounds)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(bounds);
		if (text.Length != bounds.Length)
		{
			throw new ArgumentException("One rectangle for each character.", nameof(bounds));
		}

		Page = page;
		Text = text;
		this.bounds = bounds;
	}

	/// <summary>
	/// Gets the page, from 0.
	/// </summary>
	public int Page { get; }

	/// <summary>
	/// Gets the text.
	/// </summary>
	public string Text { get; }

	/// <summary>
	/// Gives the rectangle of a character.
	/// </summary>
	/// <param name="index">The character, from 0.</param>
	/// <returns>The rectangle; empty for a space added between words.</returns>
	public PdfRect BoundsOf(int index) => this.bounds[index];

	/// <summary>
	/// Makes the text of a page from its words, in reading order.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="words">The words: for each one its characters and their rectangles, on the page as drawn.</param>
	/// <returns>The text of the page.</returns>
	public static PdfPageText FromWords(int page, IEnumerable<IReadOnlyList<(string Value, PdfRect Bounds)>> words)
	{
		var text = new System.Text.StringBuilder();
		var bounds = new List<PdfRect>();
		foreach (IReadOnlyList<(string Value, PdfRect Bounds)> word in words)
		{
			if (word.Count == 0)
			{
				continue;
			}

			if (text.Length > 0)
			{
				text.Append(' ');
				bounds.Add(default);
			}

			foreach ((string value, PdfRect rect) in word)
			{
				// A glyph may be more characters (a ligature): each one takes its rectangle
				foreach (char character in value)
				{
					text.Append(character);
					bounds.Add(rect);
				}
			}
		}

		return new PdfPageText(page, text.ToString(), [.. bounds]);
	}
}
