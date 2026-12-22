// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignerMultipleTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
// Created:     2026-12-19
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
using System.Security.Cryptography;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Plugin.Maui.AdvancedPdf.Signing;
using static Plugin.Maui.AdvancedPdf.Tests.Signing.SigningDocuments;

namespace Plugin.Maui.AdvancedPdf.Tests.Signing;

/// <summary>
/// Tests of the signatures in several places at once (<see cref="AllSignatureFieldsPlacement"/>,
/// <see cref="IPdfMultiSignaturePlacement"/>) and of the seal with the fingerprint of the document.
/// </summary>
public sealed class PdfSignerMultipleTests
{
	/// <summary>
	/// The area of the fields of the tests, in user space (bottom left 100,100).
	/// </summary>
	private static readonly PdfRectangle FieldRect = new(new PdfSharp.Drawing.XPoint(100, 100), new PdfSharp.Drawing.XPoint(300, 160));

	/// <summary>
	/// Every empty signature field of the document, one per page, is signed in one pass, and the fields are removed.
	/// </summary>
	[Fact]
	public async Task AllFields_OnePerPageAllSigned()
	{
		byte[] input = Document(setup: (document, page) =>
		{
			PdfPage second = document.AddPage();
			PdfPage third = document.AddPage();
			AddForm(document, Field(document, page, "Page1"), Field(document, second, "Page2"), Field(document, third, "Page3"));
		});

		(PdfSignResult result, byte[] output) = await Sign(input, Request(new AllSignatureFieldsPlacement(), caption: "Signed"));

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Equal([1, 2, 3], result.Targets.Select(t => t.Page));
		Assert.Equal(new Rect(100, 682, 200, 60), result.Targets[0].Area);
		Assert.All(result.Targets, t => Assert.Equal((100d, 200d, 60d), (t.Area.X, t.Area.Width, t.Area.Height)));
		Assert.Equal(result.Targets[0], result.Target);
		for (int page = 1; page <= 3; page++)
		{
			Assert.Contains("Signed", TextOf(output, page).Text, StringComparison.Ordinal);
		}

		using PdfDocument after = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		Assert.Empty(new PdfSignatureDocument(after).Fields);
	}

	/// <summary>
	/// A field shown on two pages (two widgets) is signed on both, and removed once.
	/// </summary>
	[Fact]
	public async Task AllFields_WidgetsOnTwoPagesBothSigned()
	{
		byte[] input = Document(setup: (document, page) =>
		{
			PdfPage second = document.AddPage();
			var field = new PdfDictionary(document);
			field.Elements["/T"] = new PdfString("Initials");
			field.Elements["/FT"] = new PdfName("/Sig");
			document.Internals.AddObject(field);
			PdfDictionary one = AddAnnotation(document, page, ("/Subtype", new PdfName("/Widget")), ("/Parent", field.Reference!), ("/Rect", FieldRect));
			PdfDictionary two = AddAnnotation(document, second, ("/Subtype", new PdfName("/Widget")), ("/Parent", field.Reference!), ("/Rect", FieldRect));
			field.Elements["/Kids"] = new PdfArray(document, one.Reference!, two.Reference!);
			AddForm(document, field);
		});

		(PdfSignResult result, byte[] output) = await Sign(input, Request(new AllSignatureFieldsPlacement()));

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Equal([1, 2], result.Targets.Select(t => t.Page));
		using PdfDocument after = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		Assert.Empty(new PdfSignatureDocument(after).Fields);
	}

	/// <summary>
	/// The filter chooses the fields; the others, and the fields kept when asked, stay in the form.
	/// </summary>
	[Fact]
	public async Task AllFields_FilterAndKeep()
	{
		byte[] input = Document(setup: (document, page) =>
			AddForm(document, Field(document, page, "Customer"), Field(document, page, "Witness", new PdfRectangle(new PdfSharp.Drawing.XPoint(320, 100), new PdfSharp.Drawing.XPoint(520, 160)))));

		var placement = new AllSignatureFieldsPlacement { Filter = f => f.Name == "Customer", RemoveFields = false };
		(PdfSignResult result, byte[] output) = await Sign(input, Request(placement));

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Single(result.Targets);
		using PdfDocument after = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		Assert.Equal(["Customer", "Witness"], new PdfSignatureDocument(after).Fields.Select(f => f.Name).Order());
	}

	/// <summary>
	/// Without signature fields, the fallback signs on a new page; without any place, no place.
	/// </summary>
	[Fact]
	public async Task AllFields_NoneFallsBackToANewPage()
	{
		byte[] input = Document();

		(PdfSignResult appended, _) = await Sign(input, Request(new FallbackPlacement(new AllSignatureFieldsPlacement(), new AppendPagePlacement())));
		(PdfSignResult none, _) = await Sign(input, Request(new AllSignatureFieldsPlacement()));

		Assert.True(appended.Succeeded, appended.Error.ToString());
		Assert.Equal(2, appended.Target?.Page);
		Assert.Equal(PdfSignError.NoPlace, none.Error);
		Assert.Empty(none.Targets);
	}

	/// <summary>
	/// The seal is written across the signature with the fingerprint of the document before the signature, which the
	/// result gives too; the texts accept <c>{1}</c> and refuse other arguments.
	/// </summary>
	[Fact]
	public async Task Seal_FingerprintOfTheDocument()
	{
		byte[] input = Document();
		string hex = Convert.ToHexString(SHA256.HashData(input), 0, 8);
		string expected = $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}-{hex[12..]}";
		PdfSignRequest request = Request(new FixedAreaPlacement(1, new Rect(100, 100, 300, 120)), caption: "Document {1}");
		request.Appearance.Seal = new PdfSignatureText("{0:yyyy-MM-dd} {1}") { Color = Color.FromRgba(200, 0, 0, 90) };

		(PdfSignResult result, byte[] output) = await Sign(input, request);

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Equal(expected, result.DocumentFingerprint);
		string text = TextOf(output, 1).Text;
		Assert.Contains($"Document {expected}", text, StringComparison.Ordinal);
		Assert.Contains($"2026-12-11 {expected}", text, StringComparison.Ordinal);
		Assert.Throws<ArgumentException>(() => new PdfSignatureText("{3}"));
	}

	/// <summary>
	/// Signing a signed document again never covers the earlier signature: the same area fails (also partly covered),
	/// an area next to it succeeds, the fallback moves on to a new page, and it is allowed when asked. The areas are kept
	/// in the document.
	/// </summary>
	[Fact]
	public async Task Overlap_RefusedUnlessAllowed()
	{
		var area = new Rect(100, 100, 200, 80);
		(PdfSignResult first, byte[] signed) = await Sign(Document(), Request(new FixedAreaPlacement(1, area)));

		(PdfSignResult same, _) = await Sign(signed, Request(new FixedAreaPlacement(1, area)));
		(PdfSignResult partly, _) = await Sign(signed, Request(new FixedAreaPlacement(1, new Rect(250, 150, 200, 80))));
		(PdfSignResult beside, byte[] twice) = await Sign(signed, Request(new FixedAreaPlacement(1, new Rect(300, 100, 200, 80))));
		(PdfSignResult moved, _) = await Sign(signed, Request(new FallbackPlacement(new FixedAreaPlacement(1, area), new AppendPagePlacement())));
		PdfSignRequest allowed = Request(new FixedAreaPlacement(1, area));
		allowed.OnOverlap = PdfSignatureOverlap.Allow;
		(PdfSignResult over, _) = await Sign(signed, allowed);

		Assert.True(first.Succeeded, first.Error.ToString());
		Assert.Equal(PdfSignError.Overlaps, same.Error);
		Assert.Equal(PdfSignError.Overlaps, partly.Error);
		Assert.True(beside.Succeeded, beside.Error.ToString());
		Assert.Equal(2, moved.Target?.Page);
		Assert.True(over.Succeeded, over.Error.ToString());
		using PdfDocument after = PdfReader.Open(new MemoryStream(twice), PdfDocumentOpenMode.Import);
		Assert.Equal([area, new Rect(300, 100, 200, 80)], new PdfSignatureDocument(after).GetSignedAreas(1));
	}

	/// <summary>
	/// Two areas of the same pass that overlap: the second fails.
	/// </summary>
	[Fact]
	public async Task Overlap_WithinOnePass()
	{
		(PdfSignResult result, _) = await Sign(Document(), Request(new TwoAreas(new Rect(100, 100, 200, 80), new Rect(150, 120, 200, 80))));

		Assert.Equal(PdfSignError.Overlaps, result.Error);
	}

	/// <summary>
	/// Adds a signature field merged with its widget to a page.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="page">The page.</param>
	/// <param name="name">The name of the field.</param>
	/// <param name="rect">Its area in user space; <see cref="FieldRect"/> by default.</param>
	/// <returns>The field.</returns>
	private static PdfDictionary Field(PdfDocument document, PdfPage page, string name, PdfRectangle? rect = null)
		=> AddAnnotation(
			document,
			page,
			("/Subtype", new PdfName("/Widget")),
			("/FT", new PdfName("/Sig")),
			("/T", new PdfString(name)),
			("/Rect", rect ?? FieldRect),
			("/F", new PdfInteger(4)));

	/// <summary>
	/// Creates a request with a signature of strokes and the font of the tests.
	/// </summary>
	/// <param name="placement">Where the signature goes.</param>
	/// <param name="caption">The text below, or <see langword="null"/>.</param>
	/// <returns>The request.</returns>
	private static PdfSignRequest Request(IPdfSignaturePlacement placement, string? caption = null)
		=> new(Strokes(), placement)
		{
			Appearance = new PdfSignatureAppearance
			{
				Caption = caption == null ? null : new PdfSignatureText(caption) { FontSize = 9 },
				FontFamily = SigningDocuments.Font,
				Culture = CultureInfo.InvariantCulture,
			},
			SignedAt = new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.Zero),
		};

	/// <summary>
	/// A rule of the tests: two areas on the first page.
	/// </summary>
	/// <param name="first">The first area.</param>
	/// <param name="second">The second area.</param>
	private sealed class TwoAreas(Rect first, Rect second) : IPdfMultiSignaturePlacement
	{
		/// <inheritdoc/>
		public PdfSignatureTarget? Place(PdfSignatureDocument document) => new(1, first);

		/// <inheritdoc/>
		public IReadOnlyList<PdfSignatureTarget> PlaceAll(PdfSignatureDocument document) => [new(1, first), new(1, second)];
	}
}
