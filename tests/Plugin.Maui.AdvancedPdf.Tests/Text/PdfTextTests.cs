// --------------------------------------------------------------------------------------------------------------------
// File:        PdfTextTests.cs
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

using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Plugin.Maui.AdvancedPdf.Tests.Text;

/// <summary>
/// Tests of the text of the pages: <see cref="PdfPageSpace"/> (coordinates of the page as drawn),
/// <see cref="PdfTextSearch"/> (search without case and accents) and <see cref="PdfTextIndex"/> (text read by PdfPig).
/// </summary>
public sealed class PdfTextTests
{
	/// <summary>
	/// The user space of a page with a crop box at (10, 20)–(110, 220), for each rotation: a point near the top left
	/// corner of the content goes where the rotation takes it, and the size swaps for 90 and 270 degrees.
	/// </summary>
	/// <param name="rotation">The rotation, clockwise.</param>
	/// <param name="x">The expected horizontal position.</param>
	/// <param name="y">The expected vertical position.</param>
	/// <param name="width">The expected width of the page.</param>
	/// <param name="height">The expected height of the page.</param>
	[Theory]
	[InlineData(0, 5, 10, 100, 200)]
	[InlineData(90, 190, 5, 200, 100)]
	[InlineData(180, 95, 190, 100, 200)]
	[InlineData(270, 10, 95, 200, 100)]
	[InlineData(450, 190, 5, 200, 100)]
	public void PageSpace_Rotations(int rotation, double x, double y, double width, double height)
	{
		var space = new PdfPageSpace(10, 20, 110, 220, rotation);

		// 5 points right of the left side, 10 points under the top side
		Assert.Equal((x, y), space.ToDisplay(15, 210));
		Assert.Equal(new PdfSize(width, height), space.DisplaySize);
	}

	/// <summary>
	/// A rectangle comes out normalized, whatever the rotation.
	/// </summary>
	[Fact]
	public void PageSpace_Rectangle()
	{
		Assert.Equal(new PdfRect(5, 10, 20, 30), new PdfPageSpace(10, 20, 110, 220, 0).ToDisplay(15, 180, 35, 210));
		Assert.Equal(new PdfRect(160, 5, 30, 20), new PdfPageSpace(10, 20, 110, 220, 90).ToDisplay(15, 180, 35, 210));
	}

	/// <summary>
	/// Folding: lower case, without accents, every space one space, as long as the text.
	/// </summary>
	[Fact]
	public void Search_Fold()
	{
		Assert.Equal("citta perche  e", PdfTextSearch.Fold("CITTÀ Perché\t È"));
		Assert.Equal("verbale di collaudo", PdfTextSearch.PrepareQuery("  Verbale   di\ncollaudo "));
		Assert.Equal(string.Empty, PdfTextSearch.PrepareQuery(" \t "));
	}

	/// <summary>
	/// The search finds every occurrence without overlapping, ignoring case and accents; the rectangles of a text on
	/// two lines are two; nothing found, nothing returned.
	/// </summary>
	[Fact]
	public void Search_Find()
	{
		PdfPageText page = Page(
			[("Città", 0, 10), ("città", 60, 10)],
			[("e", 0, 30), ("citta", 20, 30)]);

		List<PdfTextMatch> matches = PdfTextSearch.Find(page, PdfTextSearch.PrepareQuery("CITTA"));
		Assert.Equal([0, 6, 14], matches.Select(match => match.Start));
		Assert.All(matches, match => Assert.Single(match.Bounds));
		Assert.Equal(new PdfRect(0, 10, 50, 10), matches[0].Bounds[0]);

		// "città e": the end of the first line and the start of the second
		PdfTextMatch across = Assert.Single(PdfTextSearch.Find(page, PdfTextSearch.PrepareQuery("città e")));
		Assert.Equal([new PdfRect(60, 10, 50, 10), new PdfRect(0, 30, 10, 10)], across.Bounds);

		Assert.Empty(PdfTextSearch.Find(page, PdfTextSearch.PrepareQuery("roma")));
		Assert.Empty(PdfTextSearch.Find(page, string.Empty));
	}

	/// <summary>
	/// The text of a real page read by PdfPig: the words in order, and the rectangle of a word where it was drawn (the
	/// page drawn from its top left corner).
	/// </summary>
	[Fact]
	public void Index_ReadsThePage()
	{
		string path = WriteDocument(rotation: 0, encrypt: false);
		using var index = new PdfTextIndex(path, null);

		PdfPageText text = index.GetPage(0)!;
		Assert.Contains("Verbale di collaudo", text.Text, StringComparison.Ordinal);
		PdfTextMatch match = Assert.Single(PdfTextSearch.Find(text, "collaudo"));
		PdfRect bounds = Assert.Single(match.Bounds);

		// Drawn at x 152 (after "Verbale di "), baseline 700 of 842: about 142 points from the top
		Assert.InRange(bounds.X, 100, 170);
		Assert.InRange(bounds.Y, 120, 150);
		Assert.InRange(bounds.Width, 40, 90);
		Assert.Null(index.GetPage(5));
	}

	/// <summary>
	/// A page rotated by 90 degrees: the rectangles are on the page as drawn (landscape).
	/// </summary>
	[Fact]
	public void Index_RotatedPage()
	{
		string path = WriteDocument(rotation: 90, encrypt: false);
		using var index = new PdfTextIndex(path, null);

		PdfRect bounds = Assert.Single(Assert.Single(PdfTextSearch.Find(index.GetPage(0)!, "collaudo")).Bounds);

		// The text runs downwards near the right side of the landscape page (842 x 595)
		Assert.InRange(bounds.X, 650, 730);
		Assert.True(bounds.Height > bounds.Width);
	}

	/// <summary>
	/// A protected document is read with its password, and the search goes through all the pages.
	/// </summary>
	/// <returns>A task that completes when the test ends.</returns>
	[Fact]
	public async Task Index_ProtectedDocument_SearchAllPages()
	{
		string path = WriteDocument(rotation: 0, encrypt: true);
		using var index = new PdfTextIndex(path, "segreta");

		List<PdfTextMatch> matches = await index.SearchAsync("COLLAUDO", 2, TestContext.Current.CancellationToken);

		Assert.Equal([0, 1], matches.Select(match => match.Page));
		using var wrong = new PdfTextIndex(path, "sbagliata");
		Assert.Equal(string.Empty, wrong.GetPage(0)!.Text);
	}

	/// <summary>
	/// Makes the text of a page from lines of words, each letter 10 points wide and 10 high.
	/// </summary>
	/// <param name="lines">The lines: words with their left side and top side.</param>
	/// <returns>The text of the page.</returns>
	private static PdfPageText Page(params (string Word, double Left, double Top)[][] lines)
		=> PdfPageText.FromWords(0, lines.SelectMany(line => line).Select(word =>
			(IReadOnlyList<(string, PdfRect)>)word.Word.Select((letter, i) => (letter.ToString(), new PdfRect(word.Left + (i * 10), word.Top, 10, 10))).ToList()));

	/// <summary>
	/// Writes a document of two A4 pages with "Verbale di collaudo" (Helvetica, 20 points) at the top of each.
	/// </summary>
	/// <param name="rotation">The rotation of the first page.</param>
	/// <param name="encrypt">Whether the document is protected by the password "segreta".</param>
	/// <returns>The file.</returns>
	private static string WriteDocument(int rotation, bool encrypt)
	{
		using var builder = new PdfDocumentBuilder();
		PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);
		for (int number = 0; number < 2; number++)
		{
			PdfPageBuilder page = builder.AddPage(PageSize.A4);
			if (number == 0 && rotation != 0)
			{
				page.SetRotation(new PageRotationDegrees(rotation));
			}

			page.AddText("Verbale di collaudo", 20, new PdfPoint(50, 700), font);
		}

		byte[] bytes = builder.Build();
		string path = Path.Combine(Path.GetTempPath(), $"advanced-pdf-text-{Guid.NewGuid():N}.pdf");
		if (!encrypt)
		{
			File.WriteAllBytes(path, bytes);
			return path;
		}

		using var document = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Modify);
		document.SecurityHandler.SetEncryption(PdfDefaultEncryption.V5);
		document.SecuritySettings.UserPassword = "segreta";
		document.SecuritySettings.OwnerPassword = "proprietario";
		document.Save(path);
		return path;
	}
}
