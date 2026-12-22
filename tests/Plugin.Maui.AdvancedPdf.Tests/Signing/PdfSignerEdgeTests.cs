// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignerEdgeTests.cs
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
/// Tests of the edges of the signatures: the streams, the values not valid, the boxes of the pages, the widgets, the
/// fonts, the permissions kept and the validation of the pad.
/// </summary>
public sealed class PdfSignerEdgeTests
{
	/// <summary>
	/// An output that cannot seek (e.g. the stream of a file of the system picker on Android) receives the document; one
	/// already written keeps what it had and gets the document after it, readable.
	/// </summary>
	[Fact]
	public async Task Streams_NotSeekableAndPositionedOutputs()
	{
		var forward = new ForwardOnlyStream();
		PdfSignResult first = await PdfSigner.SignAsync(Request(), new MemoryStream(Document()), forward, TestContext.Current.CancellationToken);

		using var positioned = new MemoryStream();
		positioned.Write(new byte[100]);
		PdfSignResult second = await PdfSigner.SignAsync(Request(), new MemoryStream(Document()), positioned, TestContext.Current.CancellationToken);

		Assert.True(first.Succeeded, first.Exception?.ToString());
		Assert.True(second.Succeeded, second.Exception?.ToString());
		Assert.Equal(positioned.Length, positioned.Position);
		AssertTwoPages(forward.ToArray());
		AssertTwoPages(positioned.ToArray()[100..]);
	}

	/// <summary>
	/// An input read from its position (after other bytes), or from a stream that cannot seek.
	/// </summary>
	[Fact]
	public async Task Streams_InputFromItsPosition()
	{
		var input = new MemoryStream();
		input.Write("not the document"u8);
		input.Write(Document());
		input.Position = 16;
		using var output = new MemoryStream();
		using var output2 = new MemoryStream();

		PdfSignResult result = await PdfSigner.SignAsync(Request(), input, output, TestContext.Current.CancellationToken);
		PdfSignResult forward = await PdfSigner.SignAsync(Request(), new ForwardOnlyStream(Document()), output2, TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded, result.Exception?.ToString());
		Assert.True(forward.Succeeded, forward.Exception?.ToString());
		AssertTwoPages(output.ToArray());
		AssertTwoPages(output2.ToArray());
	}

	/// <summary>
	/// A failure writes nothing to the output stream.
	/// </summary>
	[Fact]
	public async Task Streams_NothingWrittenOnFailure()
	{
		using var output = new MemoryStream();

		PdfSignResult result = await PdfSigner.SignAsync(new PdfSignRequest(Strokes(), new FixedAreaPlacement(5, new Rect(0, 0, 50, 50))), new MemoryStream(Document()), output, TestContext.Current.CancellationToken);

		Assert.Equal(PdfSignError.NoPlace, result.Error);
		Assert.Equal(0, output.Length);
	}

	/// <summary>
	/// Values that are not numbers are refused where they are set, or as no place: they would make a damaged page.
	/// </summary>
	[Fact]
	public async Task Values_NotNumbersRefused()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new PdfSignatureText("A") { FontSize = double.NaN });
		Assert.Throws<ArgumentOutOfRangeException>(() => new PdfSignatureText("A") { FontSize = 0 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new PdfSignatureAppearance { Spacing = double.PositiveInfinity });
		Assert.Throws<ArgumentOutOfRangeException>(() => new PdfSignatureAppearance { Padding = new Thickness(double.NaN) });
		Assert.Throws<ArgumentException>(() => new PdfSignatureText("Signed by {name}"));
		Assert.Throws<ArgumentException>(() => PdfOutputSecurity.Protect("same", PdfPermissions.Print, "same"));

		(PdfSignResult infinite, _) = await Sign(Document(), new PdfSignRequest(Strokes(), new FixedAreaPlacement(1, new Rect(10, 10, double.PositiveInfinity, 50))));
		(PdfSignResult notANumber, _) = await Sign(Document(), new PdfSignRequest(Strokes(), new FixedAreaPlacement(1, new Rect(double.NaN, 10, 50, 50))));
		(PdfSignResult offThePage, _) = await Sign(Document(), new PdfSignRequest(Strokes(), new FixedAreaPlacement(1, new Rect(700, 10, 50, 50))));

		Assert.Equal(PdfSignError.NoPlace, infinite.Error);
		Assert.Equal(PdfSignError.NoPlace, notANumber.Error);
		Assert.Equal(PdfSignError.NoPlace, offThePage.Error);
	}

	/// <summary>
	/// A crop box larger than the media box counts within it (the new page has the size of the media box), and a media
	/// box that does not start at 0 places the signature as seen.
	/// </summary>
	[Fact]
	public async Task Boxes_CropWithinMediaAndMovedMedia()
	{
		byte[] large = Document(setup: (_, page) => page.CropBox = new PdfRectangle(new PdfSharp.Drawing.XPoint(-50, -30), new PdfSharp.Drawing.XPoint(650, 870)));
		byte[] moved = Document(setup: (_, page) =>
		{
			page.MediaBox = new PdfRectangle(new PdfSharp.Drawing.XPoint(100, 200), new PdfSharp.Drawing.XPoint(695, 1042));
			page.Rotate = 90;
		});

		(PdfSignResult appended, byte[] output) = await Sign(large, new PdfSignRequest(Strokes(), new AppendPagePlacement()));
		PdfSignRequest request = new(Strokes(), new FixedAreaPlacement(1, new Rect(60, 70, 200, 60)))
		{
			Appearance = new() { Caption = new PdfSignatureText("MOVED"), FontFamily = SigningDocuments.Font },
		};
		(PdfSignResult inMoved, byte[] movedOutput) = await Sign(moved, request);

		Assert.True(appended.Succeeded, appended.Error.ToString());
		using PdfDocument signed = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		Assert.Equal(595, signed.Pages[1].Width.Point, 0.01);
		Assert.Equal(842, signed.Pages[1].Height.Point, 0.01);
		Assert.True(inMoved.Succeeded, inMoved.Error.ToString());
		PdfPageText text = TextOf(movedOutput, 1);
		int start = text.Text.IndexOf("MOVED", StringComparison.Ordinal);
		Assert.True(start >= 0, text.Text);
		PdfRect letter = text.BoundsOf(start);
		Assert.InRange(letter.X, 59, 261);
		Assert.InRange(letter.Y, 69, 131);
	}

	/// <summary>
	/// The widgets of the form fields are not annotations to place in; removing one through the document removes its field.
	/// </summary>
	[Fact]
	public async Task Widgets_NotAnnotationsToPlaceIn()
	{
		byte[] input = Document(setup: (document, page) =>
		{
			PdfDictionary field = AddAnnotation(
				document,
				page,
				("/Subtype", new PdfName("/Widget")),
				("/FT", new PdfName("/Tx")),
				("/T", new PdfString("Name")),
				("/NM", new PdfString("box")),
				("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(50, 50), new PdfSharp.Drawing.XPoint(250, 110))));
			AddForm(document, field);
		});
		var removing = new RemoveFirstAnnotation();

		(PdfSignResult skipped, _) = await Sign(input, new PdfSignRequest(Strokes(), AnnotationPlacement.WithName("box")));
		(PdfSignResult removed, byte[] output) = await Sign(input, new PdfSignRequest(Strokes(), removing));

		Assert.Equal(PdfSignError.NoPlace, skipped.Error);
		Assert.True(removed.Succeeded, removed.Error.ToString());
		using PdfDocument after = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		Assert.Empty(new PdfSignatureDocument(after).Fields);
	}

	/// <summary>
	/// The resolver of the library hands the families it does not have to the fonts of the system, so the texts of the app
	/// drawn with FreePDF keep the fonts they had.
	/// </summary>
	[Fact]
	public async Task Fonts_SystemFamiliesHandedOver()
	{
		Assert.SkipUnless(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows(), "Arial is a font of the system on macOS and Windows only.");

		// A signature with a text: the resolver of the library is set in FreePDF
		PdfSignRequest request = new(Strokes(), new AppendPagePlacement()) { Appearance = new() { Caption = new("Text"), FontFamily = SigningDocuments.Font } };
		(PdfSignResult result, _) = await Sign(Document(), request);
		PdfSharp.Drawing.XGraphics measure = PdfSharp.Drawing.XGraphics.CreateMeasureContext(new PdfSharp.Drawing.XSize(100, 100), PdfSharp.Drawing.XGraphicsUnit.Point, PdfSharp.Drawing.XPageDirection.Downwards);

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.True(measure.MeasureString("Arial", new PdfSharp.Drawing.XFont("Arial", 10)).Width > 0);
	}

	/// <summary>
	/// The permissions asked are those of the signed document; a protection kept keeps its passwords and permissions.
	/// </summary>
	[Fact]
	public async Task Security_PermissionsWritten()
	{
		PdfSignRequest protect = new(Strokes(), new AppendPagePlacement())
		{
			Security = PdfOutputSecurity.Protect("owner", PdfPermissions.Print | PdfPermissions.CopyContent),
		};
		byte[] protectedInput = Document(setup: (document, _) =>
		{
			document.SecuritySettings.OwnerPassword = "owner";
			document.SecuritySettings.PermitModifyDocument = false;
			document.SecuritySettings.PermitExtractContent = false;
		});

		(PdfSignResult result, byte[] output) = await Sign(Document(), protect);
		(PdfSignResult kept, byte[] keptOutput) = await Sign(protectedInput, new PdfSignRequest(Strokes(), new AppendPagePlacement()) { Password = "owner" });

		Assert.True(result.Succeeded, result.Error.ToString());
		Assert.True(kept.Succeeded, kept.Error.ToString());
		using PdfDocument signed = PdfReader.Open(new MemoryStream(output), PdfDocumentOpenMode.Import);
		Assert.True(signed.SecuritySettings.PermitPrint);
		Assert.True(signed.SecuritySettings.PermitExtractContent);
		Assert.False(signed.SecuritySettings.PermitModifyDocument);
		Assert.False(signed.SecuritySettings.PermitAnnotations);
		Assert.False(signed.SecuritySettings.PermitAssembleDocument);
		using PdfDocument same = PdfReader.Open(new MemoryStream(keptOutput), PdfDocumentOpenMode.Import);
		Assert.False(same.SecuritySettings.PermitModifyDocument);
		Assert.False(same.SecuritySettings.PermitExtractContent);
		Assert.True(same.SecuritySettings.PermitPrint);
		Assert.Throws<PdfReaderException>(() => PdfReader.Open(new MemoryStream(keptOutput), PdfDocumentOpenMode.Modify));
	}

	/// <summary>
	/// The pad ignores a pen, a minimum length and a hint size that are not numbers or not positive (MAUI keeps the value
	/// before), so the signature never fails for them.
	/// </summary>
	[Fact]
	public void Pad_ValuesValidated()
	{
		var pad = new SignaturePad();

		pad.StrokeWidth = 0;
		pad.StrokeWidth = float.NaN;
		pad.MinimumLength = -1;
		pad.PlaceholderFontSize = 0;

		Assert.Equal(3, pad.StrokeWidth);
		Assert.Equal(40, pad.MinimumLength);
		Assert.Equal(13, pad.PlaceholderFontSize);
		Assert.Null(pad.ToInk());
		Assert.True(pad.IsEmpty);

		pad.SetStrokes([[new(0, 0), new(30, 40)]]);

		Assert.True(pad.HasSignature);
		Assert.Equal(3, pad.ToInk()!.StrokeWidth);
	}

	/// <summary>
	/// Gives a request with a signature of strokes on a new page.
	/// </summary>
	/// <returns>The request.</returns>
	private static PdfSignRequest Request() => new(Strokes(), new AppendPagePlacement());

	/// <summary>
	/// Checks that bytes are a document of two pages.
	/// </summary>
	/// <param name="bytes">The bytes.</param>
	private static void AssertTwoPages(byte[] bytes)
	{
		using PdfDocument document = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
		Assert.Equal(2, document.PageCount);
	}

	/// <summary>
	/// A placement that removes the first annotation of the first page and places the signature in its area.
	/// </summary>
	private sealed class RemoveFirstAnnotation : IPdfSignaturePlacement
	{
		/// <summary>
		/// Removes the annotation and gives its area.
		/// </summary>
		/// <param name="document">The document.</param>
		/// <returns>The area.</returns>
		public PdfSignatureTarget? Place(PdfSignatureDocument document)
		{
			PdfPageAnnotation annotation = document.GetAnnotations(1)[0];
			document.RemoveAnnotation(annotation);
			return new(1, annotation.Area);
		}
	}

	/// <summary>
	/// A stream that only goes forward, read or written (as the streams of the system picker or of the network).
	/// </summary>
	private sealed class ForwardOnlyStream : Stream
	{
		/// <summary>
		/// The bytes.
		/// </summary>
		private readonly MemoryStream inner;

		/// <summary>
		/// Initializes a new instance of the <see cref="ForwardOnlyStream"/> class.
		/// </summary>
		/// <param name="bytes">The bytes to read, or none for a stream to write.</param>
		public ForwardOnlyStream(byte[]? bytes = null)
		{
			this.inner = bytes == null ? new MemoryStream() : new MemoryStream(bytes);
		}

		/// <summary>
		/// Gets a value indicating whether the stream reads.
		/// </summary>
		public override bool CanRead => true;

		/// <summary>
		/// Gets a value indicating whether the stream seeks: never.
		/// </summary>
		public override bool CanSeek => false;

		/// <summary>
		/// Gets a value indicating whether the stream writes.
		/// </summary>
		public override bool CanWrite => true;

		/// <summary>
		/// Gets the length: not supported.
		/// </summary>
		public override long Length => throw new NotSupportedException();

		/// <summary>
		/// Gets or sets the position: not supported.
		/// </summary>
		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		/// <summary>
		/// Gives the bytes written.
		/// </summary>
		/// <returns>The bytes.</returns>
		public byte[] ToArray() => this.inner.ToArray();

		/// <summary>
		/// Does nothing.
		/// </summary>
		public override void Flush()
		{
		}

		/// <summary>
		/// Reads bytes.
		/// </summary>
		/// <param name="buffer">The buffer.</param>
		/// <param name="offset">Where to start in it.</param>
		/// <param name="count">How many.</param>
		/// <returns>The bytes read.</returns>
		public override int Read(byte[] buffer, int offset, int count) => this.inner.Read(buffer, offset, count);

		/// <summary>
		/// Seeks: not supported.
		/// </summary>
		/// <param name="offset">The offset.</param>
		/// <param name="origin">The origin.</param>
		/// <returns>Nothing.</returns>
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		/// <summary>
		/// Sets the length: not supported.
		/// </summary>
		/// <param name="value">The length.</param>
		public override void SetLength(long value) => throw new NotSupportedException();

		/// <summary>
		/// Writes bytes.
		/// </summary>
		/// <param name="buffer">The buffer.</param>
		/// <param name="offset">Where to start in it.</param>
		/// <param name="count">How many.</param>
		public override void Write(byte[] buffer, int offset, int count) => this.inner.Write(buffer, offset, count);
	}
}
