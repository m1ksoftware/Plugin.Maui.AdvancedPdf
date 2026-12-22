// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureRecordTests.cs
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
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Plugin.Maui.AdvancedPdf.Signing;
using static Plugin.Maui.AdvancedPdf.Tests.Signing.SigningDocuments;

namespace Plugin.Maui.AdvancedPdf.Tests.Signing;

/// <summary>
/// Tests of the records of the signatures (<see cref="PdfSignatureInfo"/>): who, when, where; their removal and their
/// replacement; the signature on every page; the signature kept as JSON.
/// </summary>
public sealed class PdfSignatureRecordTests : IDisposable
{
	/// <summary>
	/// The folder of the files of the test.
	/// </summary>
	private readonly string folder = Directory.CreateTempSubdirectory("advanced-pdf-records").FullName;

	/// <summary>
	/// Deletes the files of the test.
	/// </summary>
	public void Dispose() => Directory.Delete(this.folder, recursive: true);

	/// <summary>
	/// A signature records the signer, the reason, the place, the time, the field and the fingerprint; the name is the
	/// {2} of the texts.
	/// </summary>
	[Fact]
	public async Task Record_WhoWhenWhere()
	{
		string input = this.Write("contract.pdf", Document(setup: (document, page) => AddForm(document, Field(document, page, "Customer"))));
		string output = Path.Combine(this.folder, "signed.pdf");
		PdfSignRequest request = Request(new SignatureFieldPlacement(), caption: "Signed by {2}");
		request.SignerName = "Mario Rossi";
		request.Reason = "Approval";
		request.Location = "Milano";
		request.RecordSignedAt = true;

		PdfSignResult result = await PdfSigner.SignAsync(request, input, output, TestContext.Current.CancellationToken);
		IReadOnlyList<PdfSignatureInfo> signatures = await PdfSigner.GetSignaturesAsync(output, cancellation: TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded, result.Error.ToString());
		PdfSignatureInfo signature = Assert.Single(signatures);
		Assert.Equal((1, new Rect(100, 682, 200, 60)), (signature.Page, signature.Area));
		Assert.Equal(("Mario Rossi", "Approval", "Milano", "Customer"), (signature.SignerName, signature.Reason, signature.Location, signature.FieldName));
		Assert.Equal(request.SignedAt, signature.SignedAt);
		Assert.Equal(result.DocumentFingerprint, signature.DocumentFingerprint);
		Assert.Contains("Signed by Mario Rossi", TextOf(await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken), 1).Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// The details are optional: without them only the identifier, the area and the fingerprint are recorded, and the
	/// time is not recorded unless asked (also when the texts show it).
	/// </summary>
	[Fact]
	public async Task Record_DetailsOptional()
	{
		(PdfSignResult result, byte[] output) = await Sign(Document(), Request(new FixedAreaPlacement(1, new Rect(100, 100, 200, 80)), caption: "{0:d}"));

		Assert.True(result.Succeeded, result.Error.ToString());
		using PdfDocument document = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		PdfSignatureInfo signature = Assert.Single(new PdfSignatureDocument(document).GetSignatures());
		Assert.Equal((null, null, null, null, null), (signature.SignedAt, signature.SignerName, signature.Reason, signature.Location, signature.FieldName));
		Assert.Equal(result.DocumentFingerprint, signature.DocumentFingerprint);
		Assert.Contains("12/11/2026", TextOf(output, 1).Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// A signature removed takes away its drawing and its record, and nothing else: the other signature of the page stays;
	/// none to remove is no place.
	/// </summary>
	[Fact]
	public async Task Remove_DrawingAndRecordOnly()
	{
		string input = this.Write("page.pdf", Document());
		string once = Path.Combine(this.folder, "once.pdf");
		string twice = Path.Combine(this.folder, "twice.pdf");
		string cleaned = Path.Combine(this.folder, "cleaned.pdf");
		await PdfSigner.SignAsync(Request(new FixedAreaPlacement(1, new Rect(100, 100, 200, 80)), caption: "Kept"), input, once, TestContext.Current.CancellationToken);
		await PdfSigner.SignAsync(Request(new FixedAreaPlacement(1, new Rect(100, 400, 200, 80)), caption: "Removed"), once, twice, TestContext.Current.CancellationToken);

		PdfSignResult removed = await PdfSigner.RemoveSignaturesAsync(twice, cleaned, s => s.Area.Y > 300, cancellation: TestContext.Current.CancellationToken);
		PdfSignResult none = await PdfSigner.RemoveSignaturesAsync(cleaned, Path.Combine(this.folder, "again.pdf"), s => s.Area.Y > 300, cancellation: TestContext.Current.CancellationToken);

		Assert.True(removed.Succeeded, removed.Error.ToString());
		Assert.Equal(new Rect(100, 400, 200, 80), Assert.Single(removed.Targets).Area);
		Assert.Single(await PdfSigner.GetSignaturesAsync(cleaned, cancellation: TestContext.Current.CancellationToken));
		string text = TextOf(await File.ReadAllBytesAsync(cleaned, TestContext.Current.CancellationToken), 1).Text;
		Assert.Contains("Kept", text, StringComparison.Ordinal);
		Assert.DoesNotContain("Removed", text, StringComparison.Ordinal);
		Assert.Equal(PdfSignError.NoPlace, none.Error);

		// The only signature of a page without other content
		PdfSignResult all = await PdfSigner.RemoveSignaturesAsync(once, cleaned, cancellation: TestContext.Current.CancellationToken);
		Assert.True(all.Succeeded, all.Error.ToString());
		Assert.DoesNotContain("Kept", TextOf(await File.ReadAllBytesAsync(cleaned, TestContext.Current.CancellationToken), 1).Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// A field signed (and removed) is signed again in its place: the earlier signature goes, the new one keeps the name
	/// of the field; replacing on overlap does the same for any area.
	/// </summary>
	[Fact]
	public async Task Replace_FieldSignedAgain()
	{
		byte[] input = Document(setup: (document, page) => AddForm(document, Field(document, page, "Customer")));
		(PdfSignResult first, byte[] once) = await Sign(input, Request(new SignatureFieldPlacement(), caption: "First"));

		(PdfSignResult again, byte[] twice) = await Sign(once, Request(new ExistingSignaturesPlacement { Filter = s => s.FieldName == "Customer" }, caption: "Second"));
		PdfSignRequest overlap = Request(new FixedAreaPlacement(1, new Rect(120, 690, 150, 40)), caption: "Third");
		overlap.OnOverlap = PdfSignatureOverlap.Replace;
		(PdfSignResult replaced, byte[] thrice) = await Sign(twice, overlap);

		Assert.True(first.Succeeded && again.Succeeded && replaced.Succeeded, $"{first.Error} {again.Error} {replaced.Error}");
		Assert.Equal("Customer", again.Target?.FieldName);
		string afterAgain = TextOf(twice, 1).Text;
		Assert.DoesNotContain("First", afterAgain, StringComparison.Ordinal);
		Assert.Contains("Second", afterAgain, StringComparison.Ordinal);
		string afterReplace = TextOf(thrice, 1).Text;
		Assert.DoesNotContain("Second", afterReplace, StringComparison.Ordinal);
		Assert.Contains("Third", afterReplace, StringComparison.Ordinal);
		using PdfDocument document = PdfReader.Open(new MemoryStream(thrice), PdfDocumentOpenMode.Import);
		Assert.Single(new PdfSignatureDocument(document).GetSignatures());
	}

	/// <summary>
	/// The same corner of every page, the pages chosen: the last one left out.
	/// </summary>
	[Fact]
	public async Task EveryPage_InitialsButTheLast()
	{
		byte[] input = Document(setup: (document, _) =>
		{
			document.AddPage().Height = PdfSharp.Drawing.XUnit.FromPoint(842);
			document.AddPage().Height = PdfSharp.Drawing.XUnit.FromPoint(842);
		});

		(PdfSignResult result, _) = await Sign(input, Request(new EveryPagePlacement { Pages = (page, count) => page < count }));

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Equal([1, 2], result.Targets.Select(t => t.Page));
		Assert.Equal(new Rect(595 - 24 - 90, 842 - 24 - 45, 90, 45), result.Targets[0].Area);
	}

	/// <summary>
	/// A signature kept as JSON comes back the same: strokes, pen, color; a picture; a text that is not one fails.
	/// </summary>
	[Fact]
	public void Json_RoundTrip()
	{
		PdfSignatureInk ink = PdfSignatureInk.FromStrokes([[new PointF(1.26f, 2), new PointF(30, 40.5f)], [new PointF(5, 5)]], 2.5f, Color.FromArgb("#801C1B29"));

		PdfSignatureInk back = PdfSignatureInk.FromJson(ink.ToJson());
		PdfSignatureInk picture = PdfSignatureInk.FromJson(PdfSignatureInk.FromImage(Png).ToJson());

		Assert.Equal(2, back.Strokes.Count);
		Assert.Equal(new PointF(1.3f, 2), back.Strokes[0][0]);
		Assert.Equal(new PointF(30, 40.5f), back.Strokes[0][1]);
		Assert.Equal(2.5f, back.StrokeWidth);
		Assert.Equal(ink.StrokeColor.ToArgbHex(true), back.StrokeColor.ToArgbHex(true));
		Assert.Equal(Png, picture.Image.ToArray());
		Assert.Throws<FormatException>(() => PdfSignatureInk.FromJson("{\"v\":1}"));
		Assert.Throws<FormatException>(() => PdfSignatureInk.FromJson("not json"));
	}

	/// <summary>
	/// Writes a document in the folder of the test.
	/// </summary>
	/// <param name="name">The name of the file.</param>
	/// <param name="bytes">The document.</param>
	/// <returns>The full path.</returns>
	private string Write(string name, byte[] bytes)
	{
		string path = Path.Combine(this.folder, name);
		File.WriteAllBytes(path, bytes);
		return path;
	}

	/// <summary>
	/// Adds a signature field merged with its widget to a page, at 100,100–300,160 in user space.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="page">The page.</param>
	/// <param name="name">The name of the field.</param>
	/// <returns>The field.</returns>
	private static PdfDictionary Field(PdfDocument document, PdfPage page, string name)
		=> AddAnnotation(
			document,
			page,
			("/Subtype", new PdfName("/Widget")),
			("/FT", new PdfName("/Sig")),
			("/T", new PdfString(name)),
			("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(100, 100), new PdfSharp.Drawing.XPoint(300, 160))),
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
			SignedAt = new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.FromHours(1)),
		};
}
