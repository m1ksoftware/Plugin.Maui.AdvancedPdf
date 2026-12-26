// --------------------------------------------------------------------------------------------------------------------
// File:        PdfTextSelectionTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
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
using Plugin.Maui.AdvancedPdf.Text;

namespace Plugin.Maui.AdvancedPdf.Tests.Text;

/// <summary>
/// Tests of <see cref="PdfTextSelection"/>: the character under the finger, the word of a long press, the handles, the text.
/// </summary>
public sealed class PdfTextSelectionTests
{
	/// <summary>
	/// Two lines: "Verbale di" at the top (y 10–20), "collaudo" under it (y 30–40); each letter 10 wide.
	/// </summary>
	private static readonly PdfPageText Page = PdfPageText.FromWords(0, new[]
	{
		("Verbale", 0d, 10d), ("di", 80d, 10d), ("collaudo", 0d, 30d),
	}.Select(word => (IReadOnlyList<(string, PdfRect)>)word.Item1.Select((letter, i) => (letter.ToString(), new PdfRect(word.Item2 + (i * 10), word.Item3, 10, 10))).ToList()));

	/// <summary>
	/// The character under the finger; out of the text none, or the nearest one when asked (the line first).
	/// </summary>
	[Fact]
	public void HitTest_UnderOrNearest()
	{
		Assert.Equal("Verbale di collaudo", Page.Text);
		Assert.Equal(2, PdfTextSelection.HitTest(Page, 25, 15, nearest: false));
		Assert.Equal(-1, PdfTextSelection.HitTest(Page, 300, 15, nearest: false));
		Assert.Equal(9, PdfTextSelection.HitTest(Page, 300, 15, nearest: true));
		Assert.Equal(11, PdfTextSelection.HitTest(Page, 2, 28, nearest: true));
	}

	/// <summary>
	/// The word of a character, and of a space none.
	/// </summary>
	[Fact]
	public void WordAt()
	{
		Assert.Equal(new PdfSelectionRange(0, 7), PdfTextSelection.WordAt(Page, 3));
		Assert.Equal(new PdfSelectionRange(11, 19), PdfTextSelection.WordAt(Page, 18));
		Assert.Equal(0, PdfTextSelection.WordAt(Page, 7).Length);
		Assert.Equal("collaudo", PdfTextSelection.TextOf(Page, PdfTextSelection.WordAt(Page, 12)));
	}

	/// <summary>
	/// The handles: the end handle extends forward, the start handle backward, crossing swaps the ends; a character not
	/// found keeps the selection.
	/// </summary>
	[Fact]
	public void Extend_Handles()
	{
		var di = new PdfSelectionRange(8, 10);

		Assert.Equal(new PdfSelectionRange(8, 19), PdfTextSelection.Extend(di, 18, movingStart: false));
		Assert.Equal(new PdfSelectionRange(0, 10), PdfTextSelection.Extend(di, 0, movingStart: true));
		Assert.Equal(new PdfSelectionRange(0, 9), PdfTextSelection.Extend(di, 0, movingStart: false));
		Assert.Equal(di, PdfTextSelection.Extend(di, -1, movingStart: true));
		Assert.Equal("di collaudo", PdfTextSelection.TextOf(Page, new PdfSelectionRange(7, 19)));
		Assert.Equal(string.Empty, PdfTextSelection.TextOf(Page, new PdfSelectionRange(30, 40)));
	}

	/// <summary>
	/// The areas of the words between two points: one for each line, also with lines that start one under the other, and
	/// one for each column of a vertical text; none away from the text.
	/// </summary>
	[Fact]
	public void AreasBetween_OneForEachLine()
	{
		PdfPageText lines = PageOf(i => new PdfRect(i % 4 * 10, 10 + (i / 4 * 12), 10, 10));
		PdfPageText columns = PageOf(i => new PdfRect(10 + (i / 4 * 12), i % 4 * 10, 10, 10));

		Assert.Equal([new Rect(0, 10, 40, 10), new Rect(0, 22, 40, 10)], PdfTextSelection.AreasBetween(lines, new Point(12, 15), new Point(12, 27)));
		Assert.Equal([new Rect(10, 0, 10, 40), new Rect(22, 0, 10, 40)], PdfTextSelection.AreasBetween(columns, new Point(15, 12), new Point(27, 12)));
		Assert.Empty(PdfTextSelection.AreasBetween(lines, new Point(200, 200), new Point(12, 27)));

		static PdfPageText PageOf(Func<int, PdfRect> place) => new(0, "treeleaf", [.. Enumerable.Range(0, 8).Select(place)]);
	}
}
