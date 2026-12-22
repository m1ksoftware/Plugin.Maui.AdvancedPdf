// --------------------------------------------------------------------------------------------------------------------
// File:        PdfLinksTests.cs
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
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Outline;
using UglyToad.PdfPig.Outline.Destinations;
using UglyToad.PdfPig.Writer;

namespace Plugin.Maui.AdvancedPdf.Tests.Text;

/// <summary>
/// Tests of the outline and of the links read by <see cref="PdfTextIndex"/>: entries with their pages and children,
/// links to a page and to a web address where they are on the page as drawn (also on a rotated page).
/// </summary>
public sealed class PdfLinksTests
{
	/// <summary>
	/// The outline: the entries of the first level with their pages (from 1), the children, a web address.
	/// </summary>
	[Fact]
	public void Outline_EntriesAndChildren()
	{
		using var index = new PdfTextIndex(WriteDocument(0), null);

		IReadOnlyList<PdfOutlineItem> outline = index.GetOutline();

		Assert.Equal(["Controlli", "Sito"], outline.Select(item => item.Title));
		Assert.Equal((1, 2), (outline[0].Page, outline[0].Children.Single().Page));
		Assert.Equal("Schema", outline[0].Children.Single().Title);
		Assert.Equal((0, new Uri("https://example.com/manuale")), (outline[1].Page, outline[1].Uri));
	}

	/// <summary>
	/// A document without outline gives none.
	/// </summary>
	[Fact]
	public void Outline_None()
	{
		using var builder = new PdfDocumentBuilder();
		builder.AddPage(PageSize.A4);
		string path = Path.Combine(Path.GetTempPath(), $"advanced-pdf-plain-{Guid.NewGuid():N}.pdf");
		File.WriteAllBytes(path, builder.Build());
		using var index = new PdfTextIndex(path, null);

		Assert.Empty(index.GetOutline());
	}

	/// <summary>
	/// The links of a page: to page 2 (index 1) and to a web address, where they were drawn (from the top left corner).
	/// </summary>
	[Fact]
	public void Links_PageAndAddress()
	{
		using var index = new PdfTextIndex(WriteDocument(0), null);

		IReadOnlyList<PdfLink> links = index.GetLinks(0);

		PdfLink toPage = Assert.Single(links, link => link.TargetPage >= 0);
		Assert.Equal(1, toPage.TargetPage);
		AssertNear(new PdfRect(50, 92, 200, 20), toPage.Bounds);
		PdfLink toAddress = Assert.Single(links, link => link.Uri != null);
		Assert.Equal(new Uri("https://example.com/manuale"), toAddress.Uri);
		Assert.Empty(index.GetLinks(1));
		Assert.Empty(index.GetLinks(9));
	}

	/// <summary>
	/// A link of a page rotated by 90 degrees is on the page as drawn (landscape, 842 x 595).
	/// </summary>
	[Fact]
	public void Links_RotatedPage()
	{
		using var index = new PdfTextIndex(WriteDocument(90), null);

		PdfLink toPage = Assert.Single(index.GetLinks(0), link => link.TargetPage >= 0);

		// The area 50–250 across and 730–750 up, turned clockwise: near the right side, running down
		AssertNear(new PdfRect(730, 50, 20, 200), toPage.Bounds);
	}

	/// <summary>
	/// Checks a rectangle within a point.
	/// </summary>
	/// <param name="expected">The rectangle expected.</param>
	/// <param name="actual">The rectangle.</param>
	private static void AssertNear(PdfRect expected, PdfRect actual)
	{
		Assert.InRange(actual.X, expected.X - 1, expected.X + 1);
		Assert.InRange(actual.Y, expected.Y - 1, expected.Y + 1);
		Assert.InRange(actual.Width, expected.Width - 1, expected.Width + 1);
		Assert.InRange(actual.Height, expected.Height - 1, expected.Height + 1);
	}

	/// <summary>
	/// Writes two A4 pages: on the first one a link to the second (50–250 across, 730–750 up) and one to a web address;
	/// an outline with "Controlli" (page 1) holding "Schema" (page 2), and "Sito" (a web address).
	/// </summary>
	/// <param name="rotation">The rotation of the first page.</param>
	/// <returns>The file.</returns>
	private static string WriteDocument(int rotation)
	{
		using var builder = new PdfDocumentBuilder();
		PdfPageBuilder first = builder.AddPage(PageSize.A4);
		if (rotation != 0)
		{
			first.SetRotation(new PageRotationDegrees(rotation));
		}

		builder.AddPage(PageSize.A4);
		first.AddLink(new ExplicitDestination(2, ExplicitDestinationType.FitPage, ExplicitDestinationCoordinates.Empty), new PdfRectangle(50, 730, 250, 750));
		first.AddLink("https://example.com/manuale", new PdfRectangle(50, 600, 250, 620));
		builder.Bookmarks = new Bookmarks(
		[
			new DocumentBookmarkNode("Controlli", 0, new ExplicitDestination(1, ExplicitDestinationType.FitPage, ExplicitDestinationCoordinates.Empty),
			[
				new DocumentBookmarkNode("Schema", 1, new ExplicitDestination(2, ExplicitDestinationType.FitPage, ExplicitDestinationCoordinates.Empty), []),
			]),
			new UriBookmarkNode("Sito", 0, "https://example.com/manuale", []),
		]);
		string path = Path.Combine(Path.GetTempPath(), $"advanced-pdf-links-{Guid.NewGuid():N}.pdf");
		File.WriteAllBytes(path, builder.Build());
		return path;
	}
}
