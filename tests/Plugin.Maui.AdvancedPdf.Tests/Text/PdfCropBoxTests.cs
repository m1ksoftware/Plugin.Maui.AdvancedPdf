// --------------------------------------------------------------------------------------------------------------------
// File:        PdfCropBoxTests.cs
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
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Plugin.Maui.AdvancedPdf.Tests.Text;

/// <summary>
/// Tests of the text and of the links of pages whose crop box does not start at the corner of the page (cropped or
/// scanned documents): PdfPig gives them already from the crop box, so they are where they are drawn.
/// </summary>
public sealed class PdfCropBoxTests
{
	/// <summary>
	/// An A4 page cropped to 100–495 across and 100–742 up (395 × 642), with "Hello" at 150, 600 and a link on 150–250 ×
	/// 600–620: on the page as drawn, 50 from the left and 122 from the top.
	/// </summary>
	[Fact]
	public void TextAndLinks_FromTheCropBox()
	{
		using var index = new PdfTextIndex(WriteDocument(0), null);

		PdfPageText page = index.GetPage(0)!;
		PdfLink link = Assert.Single(index.GetLinks(0));

		Assert.Equal("Hello", page.Text);
		Assert.InRange(page.BoundsOf(0).X, 49, 51);
		Assert.InRange(page.BoundsOf(0).Bottom, 140, 148);
		AssertNear(new PdfRect(50, 122, 100, 20), link.Bounds);
	}

	/// <summary>
	/// The same page rotated by 90 degrees (642 × 395 as drawn): the link turned clockwise, from the crop box.
	/// </summary>
	[Fact]
	public void Links_FromTheCropBox_Rotated()
	{
		using var index = new PdfTextIndex(WriteDocument(90), null);

		PdfLink link = Assert.Single(index.GetLinks(0));

		AssertNear(new PdfRect(500, 50, 20, 100), link.Bounds);
	}

	/// <summary>
	/// A file PdfPig cannot read: no text, no links, no outline (and it is not read again for every page).
	/// </summary>
	[Fact]
	public void Unreadable_NothingFound()
	{
		string path = Path.Combine(Path.GetTempPath(), $"advanced-pdf-unreadable-{Guid.NewGuid():N}.pdf");
		File.WriteAllText(path, "not a PDF document");
		using var index = new PdfTextIndex(path, null);

		Assert.Equal(string.Empty, index.GetPage(0)!.Text);
		Assert.Equal(string.Empty, index.GetPage(1)!.Text);
		Assert.Empty(index.GetLinks(0));
		Assert.Empty(index.GetOutline());
	}

	/// <summary>
	/// <see cref="PdfTextIndex.CanRead"/> tells a document PdfPig reads from one it cannot read (the engine of the system
	/// takes over the second one on Android 15+), and a closed index reads nothing.
	/// </summary>
	[Fact]
	public void CanRead_ReadableUnreadableAndClosed()
	{
		string unreadable = Path.Combine(Path.GetTempPath(), $"advanced-pdf-unreadable-{Guid.NewGuid():N}.pdf");
		File.WriteAllText(unreadable, "not a PDF document");
		using var broken = new PdfTextIndex(unreadable, null);
		var readable = new PdfTextIndex(WriteDocument(0), null);

		Assert.False(broken.CanRead());
		Assert.False(broken.CanRead());
		Assert.True(readable.CanRead());
		Assert.Equal("Hello", readable.GetPage(0)!.Text);

		readable.Dispose();
		Assert.False(readable.CanRead());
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
	/// Writes the cropped page: the text with PdfPig, the crop box, the rotation and the link with FreePDF.
	/// </summary>
	/// <param name="rotation">The rotation of the page.</param>
	/// <returns>The file.</returns>
	private static string WriteDocument(int rotation)
	{
		using var builder = new PdfDocumentBuilder();
		PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);
		builder.AddPage(PageSize.A4).AddText("Hello", 20, new PdfPoint(150, 600), font);
		using var document = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(builder.Build()), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify);
		PdfSharp.Pdf.PdfPage page = document.Pages[0];
		page.CropBox = new PdfSharp.Pdf.PdfRectangle(new PdfSharp.Drawing.XPoint(100, 100), new PdfSharp.Drawing.XPoint(495, 742));
		page.Rotate = rotation;
		page.AddWebLink(new PdfSharp.Pdf.PdfRectangle(new PdfSharp.Drawing.XPoint(150, 600), new PdfSharp.Drawing.XPoint(250, 620)), "https://example.com");
		string path = Path.Combine(Path.GetTempPath(), $"advanced-pdf-crop-{Guid.NewGuid():N}.pdf");
		document.Save(path);
		return path;
	}
}
