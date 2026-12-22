// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignerTests.cs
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

using System.Globalization;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Signing;
using Plugin.Maui.AdvancedPdf.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using static Plugin.Maui.AdvancedPdf.Tests.Signing.SigningDocuments;

namespace Plugin.Maui.AdvancedPdf.Tests.Signing;

/// <summary>
/// Tests of the signatures (<see cref="PdfSigner"/>): the placements, the texts, the pictures, the passwords and the
/// protection of the signed documents. The positions are read back from the signed documents, on the pages as seen.
/// </summary>
public sealed class PdfSignerTests
{
	/// <summary>
	/// The time of the signatures of the tests.
	/// </summary>
	private static readonly DateTimeOffset SignedAt = new(2026, 12, 11, 9, 30, 0, TimeSpan.Zero);

	/// <summary>
	/// The default placement: a new page of the size of the last one, the signature with its texts in the bottom right
	/// corner within the margins.
	/// </summary>
	[Fact]
	public async Task AppendPage_TextsInTheCorner()
	{
		PdfSignRequest request = Request(new AppendPagePlacement(), "SIGNATURE:", "Signed on {0:dd/MM/yyyy, HH:mm}");

		(PdfSignResult result, byte[] output) = await Sign(Document(), request);

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Equal(new PdfSignatureTarget(2, new Rect(335, 692, 220, 110)), result.Target);
		using PdfDocument signed = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		Assert.Equal(2, signed.PageCount);
		Assert.Equal(842, signed.Pages[1].Height.Point, 0.01);

		PdfPageText text = TextOf(output, 2);
		Assert.Contains("SIGNATURE:", text.Text, StringComparison.Ordinal);
		Assert.Contains("Signed on 11/12/2026, 09:30", text.Text, StringComparison.Ordinal);
		AssertWithin(text, "SIGNATURE:", new PdfRect(335, 692, 220, 30));
		AssertWithin(text, "Signed on", new PdfRect(335, 772, 220, 30));
	}

	/// <summary>
	/// An area on a page rotated and cropped: the text is upright on the page as seen, inside the area, whatever the rotation.
	/// </summary>
	/// <param name="rotation">The rotation of the page.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(90)]
	[InlineData(180)]
	[InlineData(270)]
	public async Task FixedArea_UprightOnRotatedAndCroppedPages(int rotation)
	{
		byte[] input = Document(setup: (_, page) =>
		{
			page.CropBox = new PdfRectangle(new PdfSharp.Drawing.XPoint(50, 40), new PdfSharp.Drawing.XPoint(545, 800));
			page.Rotate = rotation;
		});
		var area = new Rect(60, 70, 200, 90);
		PdfSignRequest request = Request(new FixedAreaPlacement(1, area), null, "ABCDEF");

		(PdfSignResult result, byte[] output) = await Sign(input, request);

		Assert.True(result.Succeeded, result.Error.ToString());
		PdfPageText text = TextOf(output, 1);
		Assert.Contains("ABCDEF", text.Text, StringComparison.Ordinal);
		AssertWithin(text, "ABCDEF", new PdfRect(area.X, area.Y, area.Width, area.Height));

		// Upright: the letters left to right on the same line
		int start = text.Text.IndexOf("ABCDEF", StringComparison.Ordinal);
		Assert.True(text.BoundsOf(start).X < text.BoundsOf(start + 5).X);
		Assert.Equal(text.BoundsOf(start).Bottom, text.BoundsOf(start + 5).Bottom, 1);
	}

	/// <summary>
	/// The content of a page that leaves its graphics state changed (a scale without restoring it) does not move the
	/// signature.
	/// </summary>
	[Fact]
	public async Task FixedArea_PageLeavingItsStateChanged()
	{
		byte[] input = Document(setup: (_, page) => page.Contents.AppendContent().CreateStream("2 0 0 2 30 30 cm\n"u8.ToArray()));
		var area = new Rect(100, 100, 200, 60);

		(PdfSignResult result, byte[] output) = await Sign(input, Request(new FixedAreaPlacement(-1, area), null, "XYZ"));

		Assert.True(result.Succeeded, result.Error.ToString());
		AssertWithin(TextOf(output, 1), "XYZ", new PdfRect(100, 100, 200, 60));
	}

	/// <summary>
	/// The empty signature field of the document: the signature in its area, the field removed from the form and from
	/// the page; kept when asked.
	/// </summary>
	/// <param name="removeField">Whether the field is removed.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SignatureField_InItsArea(bool removeField)
	{
		byte[] input = Document(setup: (document, page) =>
		{
			PdfDictionary field = AddAnnotation(
				document,
				page,
				("/Subtype", new PdfName("/Widget")),
				("/FT", new PdfName("/Sig")),
				("/T", new PdfString("Customer")),
				("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(100, 100), new PdfSharp.Drawing.XPoint(300, 160))),
				("/F", new PdfInteger(4)));
			AddForm(document, field);
		});

		(PdfSignResult result, byte[] output) = await Sign(input, Request(new SignatureFieldPlacement { RemoveField = removeField }, null, "Signed"));

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Equal(new PdfSignatureTarget(1, new Rect(100, 682, 200, 60)) { FieldName = "Customer" }, result.Target);
		AssertWithin(TextOf(output, 1), "Signed", new PdfRect(100, 682, 200, 60));
		using UglyToad.PdfPig.PdfDocument pig = UglyToad.PdfPig.PdfDocument.Open(output);
		Assert.Equal(removeField, !pig.TryGetForm(out UglyToad.PdfPig.AcroForms.AcroForm? form) || form.Fields.Count == 0);
		Assert.Equal(removeField ? 0 : 1, pig.GetPage(1).GetAnnotations().Count());
	}

	/// <summary>
	/// The field by its full name, among fields with a parent; a signed field and a missing name are no place; the field
	/// used is removed, its sibling and their parent stay. The document has a digital signature: refused unless allowed.
	/// </summary>
	[Fact]
	public async Task SignatureField_ByName()
	{
		byte[] input = Document(setup: (document, page) =>
		{
			var parent = new PdfDictionary(document);
			parent.Elements["/T"] = new PdfString("Signatures");
			parent.Elements["/FT"] = new PdfName("/Sig");
			document.Internals.AddObject(parent);
			PdfDictionary customer = AddAnnotation(
				document,
				page,
				("/Subtype", new PdfName("/Widget")),
				("/T", new PdfString("Customer")),
				("/V", new PdfDictionary(document)),
				("/Parent", parent.Reference!),
				("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(50, 50), new PdfSharp.Drawing.XPoint(250, 110))));
			PdfDictionary technician = AddAnnotation(
				document,
				page,
				("/Subtype", new PdfName("/Widget")),
				("/T", new PdfString("Technician")),
				("/Parent", parent.Reference!),
				("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(300, 50), new PdfSharp.Drawing.XPoint(500, 110))));
			parent.Elements["/Kids"] = new PdfArray(document, customer.Reference!, technician.Reference!);
			AddForm(document, parent);
		});

		(PdfSignResult refused, _) = await Sign(input, Request(new SignatureFieldPlacement(), null, null));
		(PdfSignResult first, _) = await Sign(input, Allowed(Request(new SignatureFieldPlacement(), null, null)));
		(PdfSignResult named, byte[] output) = await Sign(input, Allowed(Request(new SignatureFieldPlacement { FieldName = "Signatures.Technician" }, null, null)));
		(PdfSignResult signed, _) = await Sign(input, Allowed(Request(new SignatureFieldPlacement { FieldName = "Signatures.Customer" }, null, null)));
		(PdfSignResult missing, _) = await Sign(input, Allowed(Request(new SignatureFieldPlacement { FieldName = "Other" }, null, null)));

		Assert.Equal(PdfSignError.DigitallySigned, refused.Error);
		Assert.Equal(new Rect(300, 732, 200, 60), first.Target?.Area);
		Assert.Equal(new Rect(300, 732, 200, 60), named.Target?.Area);
		Assert.Equal(PdfSignError.NoPlace, signed.Error);
		Assert.Equal(PdfSignError.NoPlace, missing.Error);
		using PdfDocument after = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		var remaining = new PdfSignatureDocument(after).Fields;
		Assert.Equal("Signatures.Customer", Assert.Single(remaining).Name);
		Assert.Single(after.Pages[0].Elements.GetArray("/Annots")!.Elements);
	}

	/// <summary>
	/// A field shown on two pages, alone under its parent: removed from both pages, and the parent left without fields
	/// removed from the form.
	/// </summary>
	[Fact]
	public async Task SignatureField_WidgetsOnTwoPagesAndEmptyParent()
	{
		byte[] input = Document(setup: (document, page) =>
		{
			PdfPage second = document.AddPage();
			var parent = new PdfDictionary(document);
			parent.Elements["/T"] = new PdfString("Group");
			document.Internals.AddObject(parent);
			var field = new PdfDictionary(document);
			field.Elements["/T"] = new PdfString("Sign");
			field.Elements["/FT"] = new PdfName("/Sig");
			field.Elements["/Parent"] = parent.Reference!;
			document.Internals.AddObject(field);
			PdfDictionary one = AddAnnotation(document, page, ("/Subtype", new PdfName("/Widget")), ("/Parent", field.Reference!), ("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(50, 50), new PdfSharp.Drawing.XPoint(250, 110))));
			PdfDictionary two = AddAnnotation(document, second, ("/Subtype", new PdfName("/Widget")), ("/Parent", field.Reference!), ("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(50, 50), new PdfSharp.Drawing.XPoint(250, 110))));
			field.Elements["/Kids"] = new PdfArray(document, one.Reference!, two.Reference!);
			parent.Elements["/Kids"] = new PdfArray(document, field.Reference!);
			AddForm(document, parent);
		});

		(PdfSignResult result, byte[] output) = await Sign(input, Request(new SignatureFieldPlacement(), null, null));

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Equal(1, result.Target?.Page);
		using PdfDocument after = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		Assert.Empty(new PdfSignatureDocument(after).Fields);
		Assert.Empty(after.Internals.Catalog.Elements.GetDictionary("/AcroForm")!.Elements.GetArray("/Fields")!.Elements);
		for (int i = 0; i < after.PageCount; i++)
		{
			Assert.Equal(0, after.Pages[i].Elements.GetArray("/Annots")?.Elements.Count ?? 0);
		}
	}

	/// <summary>
	/// A malformed form whose fields are parents of each other: removing the field ends (it looped for ever).
	/// </summary>
	[Fact]
	public async Task SignatureField_ParentLoopEnds()
	{
		byte[] input = Document(setup: (document, page) =>
		{
			var first = new PdfDictionary(document);
			var second = new PdfDictionary(document);
			document.Internals.AddObject(first);
			document.Internals.AddObject(second);
			first.Elements["/T"] = new PdfString("A");
			second.Elements["/T"] = new PdfString("B");
			first.Elements["/Parent"] = second.Reference!;
			second.Elements["/Parent"] = first.Reference!;
			PdfDictionary widget = AddAnnotation(document, page, ("/Subtype", new PdfName("/Widget")), ("/FT", new PdfName("/Sig")), ("/T", new PdfString("S")), ("/Parent", first.Reference!), ("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(50, 50), new PdfSharp.Drawing.XPoint(250, 110))));
			first.Elements["/Kids"] = new PdfArray(document, widget.Reference!);
			AddForm(document, widget);
		});

		(PdfSignResult result, _) = await Sign(input, Request(new SignatureFieldPlacement(), null, null)).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded, result.Error.ToString());
	}

	/// <summary>
	/// The signature field, or a new page when the document has none.
	/// </summary>
	[Fact]
	public async Task Fallback_NewPageWithoutField()
	{
		var placement = new FallbackPlacement(new SignatureFieldPlacement(), new AppendPagePlacement());

		(PdfSignResult result, _) = await Sign(Document(), Request(placement, null, null));

		Assert.True(result.Succeeded);
		Assert.Equal(2, result.Target?.Page);
	}

	/// <summary>
	/// The annotation with a name: the signature in its area, the annotation and its pop-up removed.
	/// </summary>
	[Fact]
	public async Task Annotation_WithName()
	{
		byte[] input = Document(setup: (document, page) =>
		{
			PdfDictionary popup = AddAnnotation(
				document,
				page,
				("/Subtype", new PdfName("/Popup")),
				("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(400, 400), new PdfSharp.Drawing.XPoint(500, 450))));
			AddAnnotation(
				document,
				page,
				("/Subtype", new PdfName("/Square")),
				("/NM", new PdfString("signature-box")),
				("/Contents", new PdfString("Sign here")),
				("/Popup", popup.Reference!),
				("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(40, 700), new PdfSharp.Drawing.XPoint(240, 760))));
			AddAnnotation(
				document,
				page,
				("/Subtype", new PdfName("/Text")),
				("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(10, 10), new PdfSharp.Drawing.XPoint(30, 30))));
		});

		(PdfSignResult result, byte[] output) = await Sign(input, Request(AnnotationPlacement.WithName("SIGNATURE-BOX"), null, "Here"));
		(PdfSignResult byText, _) = await Sign(input, Request(AnnotationPlacement.WithContents(" sign here "), null, null));
		(PdfSignResult none, _) = await Sign(input, Request(AnnotationPlacement.WithName("other"), null, null));

		Assert.Equal(new PdfSignatureTarget(1, new Rect(40, 82, 200, 60)), result.Target);
		AssertWithin(TextOf(output, 1), "Here", new PdfRect(40, 82, 200, 60));
		using UglyToad.PdfPig.PdfDocument pig = UglyToad.PdfPig.PdfDocument.Open(output);
		Assert.Equal("Text", Assert.Single(pig.GetPage(1).GetAnnotations()).Type.ToString());
		Assert.Equal(result.Target, byText.Target);
		Assert.Equal(PdfSignError.NoPlace, none.Error);
	}

	/// <summary>
	/// A picture as signature: drawn as an image of the page; bytes that are not a picture are refused.
	/// </summary>
	[Fact]
	public async Task Image_PngAndInvalid()
	{
		var placement = new FixedAreaPlacement(1, new Rect(100, 100, 200, 100));

		(PdfSignResult result, byte[] output) = await Sign(Document(), new PdfSignRequest(PdfSignatureInk.FromImage(Png), placement));
		(PdfSignResult invalid, _) = await Sign(Document(), new PdfSignRequest(PdfSignatureInk.FromImage([1, 2, 3, 4]), placement));

		Assert.True(result.Succeeded, result.Error.ToString());
		using UglyToad.PdfPig.PdfDocument pig = UglyToad.PdfPig.PdfDocument.Open(output);
		UglyToad.PdfPig.Content.IPdfImage image = Assert.Single(pig.GetPage(1).GetImages());

		// 4 × 2 pixels in 200 × 100: the whole area (842 - 100 - 100 = 642 from the bottom)
		Assert.Equal(100, image.BoundingBox.Left, 0.5);
		Assert.Equal(642, image.BoundingBox.Bottom, 0.5);
		Assert.Equal(200, image.BoundingBox.Width, 0.5);
		Assert.Equal(PdfSignError.InvalidImage, invalid.Error);
	}

	/// <summary>
	/// The passwords of a protected document: none or a wrong one refused, the one to open it not enough, the one of the
	/// owner signs and keeps the protection.
	/// </summary>
	[Fact]
	public async Task Passwords_OwnerNeeded()
	{
		byte[] input = Document(setup: (document, _) =>
		{
			document.SecuritySettings.UserPassword = "user";
			document.SecuritySettings.OwnerPassword = "owner";
		});

		Assert.Equal(PdfSignError.PasswordRequired, (await Sign(input, Request(new AppendPagePlacement(), null, null, null))).Result.Error);
		Assert.Equal(PdfSignError.WrongPassword, (await Sign(input, Request(new AppendPagePlacement(), null, null, "wrong"))).Result.Error);
		Assert.Equal(PdfSignError.OwnerPasswordRequired, (await Sign(input, Request(new AppendPagePlacement(), null, null, "user"))).Result.Error);

		(PdfSignResult result, byte[] output) = await Sign(input, Request(new AppendPagePlacement(), null, null, "owner"));

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Throws<PdfReaderException>(() => PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import));
		using PdfDocument signed = PdfReader.Open(new MemoryStream(output), "user", PdfDocumentOpenMode.Import);
		Assert.Equal(2, signed.PageCount);
	}

	/// <summary>
	/// A document protected only against changes (no password to open it, as the signed reports of some apps): it needs
	/// the password of the owner; removing the protection gives a document anyone can change.
	/// </summary>
	[Fact]
	public async Task OwnerOnly_UnprotectedOutput()
	{
		byte[] input = Document(setup: (document, _) =>
		{
			document.SecuritySettings.OwnerPassword = "owner";
			document.SecuritySettings.PermitModifyDocument = false;
		});

		(PdfSignResult refused, _) = await Sign(input, Request(new AppendPagePlacement(), null, null, null));
		PdfSignRequest request = Request(new AppendPagePlacement(), null, null, "owner");
		request.Security = PdfOutputSecurity.Unprotected;
		(PdfSignResult result, byte[] output) = await Sign(input, request);

		Assert.Equal(PdfSignError.OwnerPasswordRequired, refused.Error);
		Assert.True(result.Succeeded, result.Error.ToString());
		using PdfDocument signed = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Modify);
		Assert.Equal(2, signed.PageCount);
	}

	/// <summary>
	/// A new protection: the document opens without a password, changes only with the one of the owner, and keeps the
	/// permissions asked.
	/// </summary>
	/// <param name="encryption">The encryption.</param>
	[Theory]
	[InlineData(PdfEncryption.Aes256)]
	[InlineData(PdfEncryption.Aes128)]
	public async Task Protect_OwnerPasswordAndPermissions(PdfEncryption encryption)
	{
		PdfSignRequest request = Request(new AppendPagePlacement(), null, null);
		request.Security = PdfOutputSecurity.Protect("secret", PdfPermissions.Print | PdfPermissions.PrintHighQuality, encryption: encryption);

		(PdfSignResult result, byte[] output) = await Sign(Document(), request);
		(PdfSignResult again, _) = await Sign(output, Request(new AppendPagePlacement(), null, null, null));

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.Equal(PdfSignError.OwnerPasswordRequired, again.Error);
		using UglyToad.PdfPig.PdfDocument pig = UglyToad.PdfPig.PdfDocument.Open(output);
		Assert.Equal(2, pig.NumberOfPages);
		using PdfDocument owner = PdfReader.Open(new MemoryStream(output), "secret", PdfDocumentOpenMode.Modify);
		Assert.Equal(2, owner.PageCount);
	}

	/// <summary>
	/// The failures that leave no document: not a PDF, an area too small, a font not registered.
	/// </summary>
	[Fact]
	public async Task Failures_NothingWritten()
	{
		(PdfSignResult unreadable, byte[] none) = await Sign("not a PDF document"u8.ToArray(), Request(new AppendPagePlacement(), null, null));
		(PdfSignResult small, byte[] none2) = await Sign(Document(), Request(new FixedAreaPlacement(1, new Rect(10, 10, 3, 3)), null, null));
		PdfSignRequest crowded = Request(new FixedAreaPlacement(1, new Rect(10, 10, 100, 30)), "Label", "Caption");
		PdfSignRequest unknownFont = Request(new FixedAreaPlacement(1, new Rect(10, 10, 100, 60)), "Label", null);
		unknownFont.Appearance.Label = new PdfSignatureText("Label") { FontFamily = "Missing" };

		Assert.Equal(PdfSignError.Unreadable, unreadable.Error);
		Assert.Equal(PdfSignError.AreaTooSmall, small.Error);
		Assert.Equal(PdfSignError.AreaTooSmall, (await Sign(Document(), crowded)).Result.Error);
		Assert.Equal(PdfSignError.FontMissing, (await Sign(Document(), unknownFont)).Result.Error);
		Assert.Equal(PdfSignError.NoPlace, (await Sign(Document(), Request(new FixedAreaPlacement(3, new Rect(0, 0, 50, 50)), null, null))).Result.Error);
		Assert.Empty(none);
		Assert.Empty(none2);
	}

	/// <summary>
	/// A text too long for the area is made smaller, and stays inside it.
	/// </summary>
	[Fact]
	public async Task Text_SmallerToFit()
	{
		var area = new Rect(100, 100, 120, 80);
		PdfSignRequest request = Request(new FixedAreaPlacement(1, area), null, "A caption much longer than the width of the area");

		(PdfSignResult result, byte[] output) = await Sign(Document(), request);

		Assert.True(result.Succeeded, result.Error.ToString());
		AssertWithin(TextOf(output, 1), "A caption", new PdfRect(area.X - 1, area.Y, area.Width + 2, area.Height));
		AssertWithin(TextOf(output, 1), "area", new PdfRect(area.X - 1, area.Y, area.Width + 2, area.Height));
	}

	/// <summary>
	/// Signing a file onto itself: the file is replaced, no temporary file is left; a failure leaves it as it was.
	/// </summary>
	[Fact]
	public async Task Files_SameFileReplaced()
	{
		string folder = Path.Combine(Path.GetTempPath(), $"advanced-pdf-sign-{Guid.NewGuid():N}");
		Directory.CreateDirectory(folder);
		try
		{
			string path = Path.Combine(folder, "report.pdf");
			File.WriteAllBytes(path, Document());

			PdfSignResult result = await PdfSigner.SignAsync(Request(new AppendPagePlacement(), null, null), path, path, TestContext.Current.CancellationToken);
			byte[] signed = File.ReadAllBytes(path);
			PdfSignResult failed = await PdfSigner.SignAsync(Request(new FixedAreaPlacement(9, new Rect(0, 0, 50, 50)), null, null), path, path, TestContext.Current.CancellationToken);

			Assert.True(result.Succeeded, result.Error.ToString());
			Assert.Equal(PdfSignError.NoPlace, failed.Error);
			Assert.Equal(signed, File.ReadAllBytes(path));
			Assert.Equal(["report.pdf"], Directory.GetFiles(folder).Select(Path.GetFileName));
			using PdfDocument document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
			Assert.Equal(2, document.PageCount);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	/// <summary>
	/// Allows signing a document with a digital signature.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The same request.</returns>
	private static PdfSignRequest Allowed(PdfSignRequest request)
	{
		request.AllowInvalidatingDigitalSignatures = true;
		return request;
	}

	/// <summary>
	/// Creates a request with a signature of strokes and the font of the tests.
	/// </summary>
	/// <param name="placement">Where the signature goes.</param>
	/// <param name="label">The text above, or <see langword="null"/>.</param>
	/// <param name="caption">The text below, or <see langword="null"/>.</param>
	/// <param name="password">The password of the document.</param>
	/// <returns>The request.</returns>
	private static PdfSignRequest Request(IPdfSignaturePlacement placement, string? label, string? caption, string? password = null)
		=> new(Strokes(), placement)
		{
			Appearance = new PdfSignatureAppearance
			{
				Label = label == null ? null : new PdfSignatureText(label),
				Caption = caption == null ? null : new PdfSignatureText(caption),
				FontFamily = SigningDocuments.Font,
				Culture = CultureInfo.InvariantCulture,
			},
			Password = password,
			SignedAt = SignedAt,
		};

	/// <summary>
	/// Checks that every letter of a text is inside an area of the page as seen.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <param name="value">The text.</param>
	/// <param name="area">The area.</param>
	private static void AssertWithin(PdfPageText page, string value, PdfRect area)
	{
		int start = page.Text.IndexOf(value, StringComparison.Ordinal);
		Assert.True(start >= 0, $"'{value}' not in '{page.Text}'");
		for (int i = start; i < start + value.Length; i++)
		{
			PdfRect letter = page.BoundsOf(i);
			if (letter.Width <= 0)
			{
				continue;
			}

			Assert.True(
				letter.X >= area.X - 0.5 && letter.Right <= area.Right + 0.5 && letter.Y >= area.Y - 0.5 && letter.Bottom <= area.Bottom + 0.5,
				$"'{page.Text[i]}' at {letter} outside {area}");
		}
	}
}
