// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationFileTests.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-26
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
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using Plugin.Maui.AdvancedPdf.Annotations;
using static Plugin.Maui.AdvancedPdf.Tests.Signing.SigningDocuments;

namespace Plugin.Maui.AdvancedPdf.Tests.Annotations;

/// <summary>
/// Tests of the annotations in a file (<see cref="PdfAnnotationFile"/>): what is written is read back, the rest of the
/// document stays as it is, and a file with wrong values does no harm.
/// </summary>
public sealed class PdfAnnotationFileTests : IDisposable
{
	/// <summary>
	/// The folder of the files of a test.
	/// </summary>
	private readonly string folder = Directory.CreateTempSubdirectory("advanced-pdf-annotations").FullName;

	/// <summary>
	/// Gets the document of a test.
	/// </summary>
	private string Input => Path.Combine(this.folder, "input.pdf");

	/// <summary>
	/// Gets the document written by a test.
	/// </summary>
	private string Output => Path.Combine(this.folder, "output.pdf");

	/// <summary>
	/// Deletes the files.
	/// </summary>
	public void Dispose() => Directory.Delete(this.folder, true);

	/// <summary>
	/// Every kind, with its colors, texts and lines, on a page turned and cropped: read back in the same place.
	/// </summary>
	/// <param name="rotation">The rotation of the page.</param>
	/// <returns>The test.</returns>
	[Theory]
	[InlineData(0)]
	[InlineData(90)]
	[InlineData(180)]
	[InlineData(270)]
	public async Task EveryKind_ReadBack(int rotation)
	{
		this.WriteInput((_, page) =>
		{
			page.Rotate = rotation;
			page.CropBox = new PdfRectangle(new PdfSharp.Drawing.XPoint(20, 30), new PdfSharp.Drawing.XPoint(520, 700));
		});
		PdfAnnotation[] added = [.. OneOfEach()];

		PdfAnnotationSaveResult result = await PdfAnnotationFile.AddAsync(this.Input, this.Output, added, null, TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded, result.Exception?.ToString());
		Assert.False(result.LacksFont);
		IReadOnlyList<PdfAnnotation> read = await PdfAnnotationFile.ReadAsync(this.Output, null, TestContext.Current.CancellationToken);
		Assert.Equal(added.Select(a => (a.Id, a.Kind)), read.Select(a => (a.Id, a.Kind)));
		foreach ((PdfAnnotation expected, PdfAnnotation actual) in added.Zip(read))
		{
			AssertNear(expected.Bounds, actual.Bounds);
			Assert.Equal(expected.Areas.Count, actual.Areas.Count);
			Assert.Equal(expected.Strokes.Select(stroke => stroke.Count), actual.Strokes.Select(stroke => stroke.Count));
			Assert.True(expected.Start.Distance(actual.Start) < 0.01 && expected.End.Distance(actual.End) < 0.01, $"{expected.Kind}: {actual.Start} {actual.End}");
			Assert.Equal(expected.Color.ToHex(), actual.Color.ToHex());
			Assert.Equal(expected.FillColor?.ToHex(), actual.FillColor?.ToHex());
			Assert.Equal((expected.Text, expected.Author), (actual.Text, actual.Author));
			Assert.Equal(expected.Opacity, actual.Opacity, 3);
			Assert.Equal(expected.Thickness, actual.Thickness, 3);
			Assert.Equal(expected.Kind == PdfAnnotationKind.FreeText ? expected.FontSize : 16, actual.FontSize, 3);
			Assert.NotNull(actual.ModifiedAt);
		}
	}

	/// <summary>
	/// The changes of a view written over its own file twice: only what changed is written, the links, the annotations of
	/// other kinds and the ones not changed stay as they were, and the answers to an annotation removed go with it.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Changes_TouchOnlyTheirAnnotations()
	{
		this.WriteInput((document, page) =>
		{
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Link")), ("/Rect", Box(10, 10, 50, 50)));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", Box(100, 100, 200, 200)), ("/Custom", new PdfString("kept")), ("/NM", new PdfString("square")));
			PdfDictionary note = AddAnnotation(document, page, ("/Subtype", new PdfName("/Text")), ("/Rect", Box(300, 300, 320, 320)), ("/Contents", new PdfString("Question")), ("/NM", new PdfString("note")));
			PdfDictionary popup = AddAnnotation(document, page, ("/Subtype", new PdfName("/Popup")), ("/Rect", Box(300, 100, 400, 200)), ("/Parent", note.Reference!));
			note.Elements["/Popup"] = popup.Reference!;
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Text")), ("/Rect", Box(300, 300, 320, 320)), ("/Contents", new PdfString("Answer")), ("/IRT", note.Reference!));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Highlight")), ("/Rect", Box(50, 500, 150, 520)), ("/Custom", new PdfString("changed")));
		});
		var collection = new PdfAnnotationCollection();
		collection.Reset(1);
		collection.Load(await PdfAnnotationFile.ReadOriginsAsync(this.Input, null, TestContext.Current.CancellationToken));
		Assert.Equal([PdfAnnotationKind.Rectangle, PdfAnnotationKind.Note, PdfAnnotationKind.Highlight], collection.Select(a => a.Kind));

		collection.Remove(collection.Find("note")!);
		collection.Update(collection.Last() with { Color = Colors.Lime });
		PdfAnnotation added = collection.Add(PdfAnnotation.Line(1, new(10, 10), new(90, 60), arrow: true));
		await this.SaveOver(collection);
		Assert.False(collection.HasChanges);

		using (PdfDocument saved = PdfReader.Open(this.Input, PdfDocumentOpenMode.Import))
		{
			Assert.Equal(["/Link", "/Square", "/Highlight", "/Line"], Subtypes(saved));
			PdfDictionary square = At(saved, 1);
			Assert.Equal("kept", square.Elements.GetString("/Custom"));
			Assert.False(square.Elements.ContainsKey("/AP"));
			Assert.Equal("changed", At(saved, 2).Elements.GetString("/Custom"));
			Assert.True(At(saved, 2).Elements.ContainsKey("/AP"));
		}

		// Again, from the places of the file just written; then undone, which is a change too
		collection.Update(added with { Thickness = 5 });
		collection.Remove(collection.Find("square")!);
		await this.SaveOver(collection);
		collection.Undo();
		Assert.True(collection.HasChanges);
		await this.SaveOver(collection);
		IReadOnlyList<PdfAnnotation> read = await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken);

		// The one that came back is under the others, as it was
		Assert.Equal([PdfAnnotationKind.Rectangle, PdfAnnotationKind.Highlight, PdfAnnotationKind.Arrow], read.Select(a => a.Kind));
		Assert.Equal(5, read[2].Thickness);
	}

	/// <summary>
	/// A file changed by another app after it was read is not written: the changes would go to the wrong annotations, or
	/// take away what the other app wrote.
	/// </summary>
	/// <param name="subtype">The annotation there is now.</param>
	/// <param name="text">Its text.</param>
	/// <returns>The test.</returns>
	[Theory]
	[InlineData("/Circle", "old")]
	[InlineData("/Square", "new")]
	public async Task FileChanged_Refused(string subtype, string text)
	{
		this.WriteInput((document, page) => AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", Box(100, 100, 200, 200)), ("/Contents", new PdfString("old"))));
		var collection = new PdfAnnotationCollection();
		collection.Reset(1);
		collection.Load(await PdfAnnotationFile.ReadOriginsAsync(this.Input, null, TestContext.Current.CancellationToken));
		collection.Update(collection.First() with { Color = Colors.Blue });
		this.WriteInput((document, page) => AddAnnotation(document, page, ("/Subtype", new PdfName(subtype)), ("/Rect", Box(100, 100, 200, 200)), ("/Contents", new PdfString(text))));
		byte[] before = File.ReadAllBytes(this.Input);

		(PdfAnnotationSaveResult result, _) = await PdfAnnotationFile.SaveAsync(this.Input, this.Input, _ => collection.GetChanges(), null, TestContext.Current.CancellationToken);

		Assert.Equal(PdfAnnotationError.FileChanged, result.Error);
		Assert.Equal(before, File.ReadAllBytes(this.Input));
	}

	/// <summary>
	/// A protected document needs the password of its owner, and stays protected; a digital signature stops the writing
	/// unless the app allows it. A refusal writes no file.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task ProtectedAndSigned_OnlyWhenAllowed()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		PdfAnnotation[] added = [PdfAnnotation.Rectangle(1, new(10, 10, 50, 50))];
		this.WriteInput((document, _) =>
		{
			document.SecuritySettings.UserPassword = "user";
			document.SecuritySettings.OwnerPassword = "owner";
		});

		Assert.Equal(PdfAnnotationError.PasswordRequired, (await PdfAnnotationFile.AddAsync(this.Input, this.Output, added, null, token)).Error);
		Assert.Equal(PdfAnnotationError.OwnerPasswordRequired, (await PdfAnnotationFile.AddAsync(this.Input, this.Output, added, new() { Password = "user" }, token)).Error);
		Assert.False(File.Exists(this.Output));
		Assert.True((await PdfAnnotationFile.AddAsync(this.Input, this.Output, added, new() { Password = "owner" }, token)).Succeeded);
		Assert.Empty(await PdfAnnotationFile.ReadAsync(this.Output, null, token));
		Assert.Single(await PdfAnnotationFile.ReadAsync(this.Output, "user", token));

		File.Delete(this.Output);
		this.WriteInput((document, page) =>
		{
			var signature = new PdfDictionary(document);
			signature.Elements["/Type"] = new PdfName("/Sig");
			document.Internals.AddObject(signature);
			AddForm(document, AddAnnotation(document, page, ("/Subtype", new PdfName("/Widget")), ("/FT", new PdfName("/Sig")), ("/T", new PdfString("S")), ("/V", signature.Reference!), ("/Rect", Box(50, 50, 200, 100))));
		});
		Assert.Equal(PdfAnnotationError.DigitallySigned, (await PdfAnnotationFile.AddAsync(this.Input, this.Output, added, null, token)).Error);
		Assert.False(File.Exists(this.Output));
		Assert.True((await PdfAnnotationFile.AddAsync(this.Input, this.Output, added, new() { AllowInvalidatingDigitalSignatures = true }, token)).Succeeded);
	}

	/// <summary>
	/// A text out of Windows-1252 is drawn with the font of the app, embedded: the page made for it is not left.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task TextOfAnotherAlphabet_EmbedsTheFont()
	{
		this.WriteInput();
		PdfAnnotationSaveResult result = await PdfAnnotationFile.AddAsync(this.Input, this.Output, [PdfAnnotation.FreeText(1, new(50, 50, 200, 40), "Привет, мир")], null, TestContext.Current.CancellationToken);

		Assert.True(result is { Succeeded: true, LacksFont: false }, result.Exception?.ToString());
		using PdfDocument saved = PdfReader.Open(this.Output, PdfDocumentOpenMode.Import);
		Assert.Equal(1, saved.PageCount);
		PdfDictionary form = At(saved, 0).Elements.GetDictionary("/AP")!.Elements.GetDictionary("/N")!;
		Assert.True(form.Elements.GetDictionary("/Resources")!.Elements.GetDictionary("/XObject")!.Elements.ContainsKey("/T0"));
	}

	/// <summary>
	/// Wrong values in a file: the annotations that cannot be shown are left out, the hidden ones too, the others are read
	/// with names of their own.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task WrongValues_LeftOut()
	{
		this.WriteInput((document, page) =>
		{
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", new PdfString("no")));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Ink")), ("/Rect", Box(0, 0, 10, 10)), ("/InkList", new PdfArray(document, new PdfArray(document), new PdfInteger(3))));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Line")), ("/Rect", Box(0, 0, 10, 10)), ("/L", new PdfArray(document, new PdfInteger(1)))); 
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", Box(0, 0, 10, 10)), ("/F", new PdfInteger(2)));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", new PdfArray(document, new PdfReal(0), new PdfReal(0), new PdfReal(1e12), new PdfReal(5))));

			// Two with the same name, one with wrong values that have a default, locked
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", Box(10, 10, 60, 60)), ("/NM", new PdfString("same")));
			AddAnnotation(
				document,
				page,
				("/Subtype", new PdfName("/Highlight")),
				("/Rect", Box(10, 10, 60, 60)),
				("/NM", new PdfString("same")),
				("/F", new PdfInteger(128)),
				("/C", new PdfArray(document, new PdfReal(7), new PdfReal(-1), new PdfReal(0.5))),
				("/CA", new PdfReal(9)),
				("/M", new PdfString("yesterday")),
				("/QuadPoints", new PdfArray(document, new PdfInteger(1), new PdfName("/x"))));
			page.Elements.GetArray("/Annots")!.Elements.Add(new PdfInteger(5));
		});

		IReadOnlyList<PdfAnnotation> read = await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken);

		Assert.Equal([PdfAnnotationKind.Rectangle, PdfAnnotationKind.Highlight], read.Select(a => a.Kind));
		Assert.NotEqual(read[0].Id, read[1].Id);
		Assert.True(read[1] is { IsLocked: true, Opacity: 1, ModifiedAt: null, Areas.Count: 1 });

		File.WriteAllText(this.Input, "not a document");
		Assert.Empty(await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// The values written as objects of their own are read as the others, and stay when only the color changes.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task ValuesInTheirOwnObjects_ReadAndKept()
	{
		this.WriteRaw(
			"<</Type/Catalog/Pages 2 0 R>>",
			"<</Type/Pages/Kids[3 0 R]/Count 1/MediaBox[0 0 300 300]>>",
			"<</Type/Page/Parent 2 0 R/Annots[4 0 R]>>",
			"<</Type/Annot/Subtype 10 0 R/Rect[1 1 50 50]/Contents 5 0 R/T 6 0 R/CA 7 0 R/F 8 0 R/C 9 0 R>>",
			"(the comment)",
			"(Anna)",
			"0.5",
			"128",
			"[1 0 0]",
			"/Square");
		PdfAnnotationCollection collection = await this.LoadAsync(1);
		Assert.True(Assert.Single(collection) is { Kind: PdfAnnotationKind.Rectangle, Text: "the comment", Author: "Anna", Opacity: 0.5, IsLocked: true });

		collection.Update(collection.First() with { Color = Colors.Blue });
		await this.SaveOver(collection);
		PdfAnnotation read = Assert.Single(await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken));
		Assert.True(read is { Text: "the comment", Author: "Anna", Opacity: 0.5, IsLocked: true });
		Assert.Equal(Colors.Blue.ToHex(), read.Color.ToHex());
	}

	/// <summary>
	/// Of an annotation of another app only what changed is written: a mark at an angle and the dashes of a border stay.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task ChangedAnnotation_KeepsWhatTheLibraryDoesNotRead()
	{
		int[] corners = [100, 110, 190, 210, 110, 100, 200, 200];
		this.WriteInput((document, page) =>
		{
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Highlight")), ("/Rect", Box(100, 100, 200, 210)), ("/QuadPoints", new PdfArray(document, [.. corners.Select(value => (PdfItem)new PdfInteger(value))])));
			var border = new PdfDictionary(document);
			border.Elements["/W"] = new PdfInteger(1);
			border.Elements["/S"] = new PdfName("/D");
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", Box(10, 10, 50, 50)), ("/BS", border), ("/F", new PdfInteger(4 | 64)));
		});
		PdfAnnotationCollection collection = await this.LoadAsync(1);
		collection.Update(collection.First() with { Text = "comment", Color = Colors.Lime });
		collection.Update(collection.Last() with { Thickness = 3, IsLocked = false });
		await this.SaveOver(collection);

		using PdfDocument saved = PdfReader.Open(this.Input, PdfDocumentOpenMode.Import);
		PdfArray quads = At(saved, 0).Elements.GetArray("/QuadPoints")!;
		Assert.Equal(corners, Enumerable.Range(0, 8).Select(quads.Elements.GetInteger));
		PdfDictionary style = At(saved, 1).Elements.GetDictionary("/BS")!;
		Assert.Equal(("/D", 3d, 4), (style.Elements.GetName("/S"), style.Elements.GetReal("/W"), At(saved, 1).Elements.GetInteger("/F")));
	}

	/// <summary>
	/// The annotations the app saved before the ones of the file were read, or in a copy that then replaced the file, are not
	/// written twice.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task SavedBeforeTheReading_NotWrittenTwice()
	{
		this.WriteInput((document, page) => AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", Box(100, 100, 200, 200))));
		var collection = new PdfAnnotationCollection();
		collection.Reset(1);
		collection.Add(PdfAnnotation.Note(1, new(5, 5), "first"));
		PdfAnnotation removed = collection.Add(PdfAnnotation.Note(1, new(5, 50), "removed later"));
		await this.SaveOver(collection);
		collection.Remove(removed);
		collection.Load(await PdfAnnotationFile.ReadOriginsAsync(this.Input, null, TestContext.Current.CancellationToken));
		Assert.Equal([PdfAnnotationKind.Rectangle, PdfAnnotationKind.Note], collection.Select(a => a.Kind));

		// The file replaced without telling: its new places are not known
		collection.Add(PdfAnnotation.Ellipse(1, new(300, 300, 50, 50)));
		collection.Undo();
		collection.Redo();
		await this.SaveOver(collection);
		collection.Add(PdfAnnotation.Note(1, new(5, 90), "second"));
		PdfAnnotationChanges changes = collection.GetChanges();
		Assert.True((await PdfAnnotationFile.SaveAsync(this.Input, this.Input, _ => changes, null, TestContext.Current.CancellationToken)).Result.Succeeded);
		collection.SetSaved(changes, null);
		collection.Add(PdfAnnotation.Note(1, new(5, 130), "third"));
		await this.SaveOver(collection);
		Assert.Equal(collection.Select(a => a.Id).Order(), (await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken)).Select(a => a.Id).Order());
	}

	/// <summary>
	/// The pages that share one list of annotations are changed one by one.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task ListSharedByPages_ChangedForOne()
	{
		const string Page = "<</Type/Page/Parent 2 0 R/Annots 3 0 R>>";
		this.WriteRaw("<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Kids[5 0 R 6 0 R]/Count 2/MediaBox[0 0 300 300]>>", "[4 0 R]", "<</Type/Annot/Subtype/Link/Rect[1 1 50 50]>>", Page, Page);

		Assert.True((await PdfAnnotationFile.AddAsync(this.Input, this.Output, [PdfAnnotation.Note(1, new(5, 5), "one")], null, TestContext.Current.CancellationToken)).Succeeded);

		using PdfDocument saved = PdfReader.Open(this.Output, PdfDocumentOpenMode.Import);
		Assert.Equal([2, 1], Enumerable.Range(0, 2).Select(i => saved.Pages[i].Elements.GetArray("/Annots")!.Elements.Count));
	}

	/// <summary>
	/// The answers of the kinds the library does not show go with their annotation; a mark that answers it stays, alone.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Removed_WithItsAnswers()
	{
		this.WriteInput((document, page) =>
		{
			PdfDictionary strike = AddAnnotation(document, page, ("/Subtype", new PdfName("/StrikeOut")), ("/Rect", Box(1, 1, 50, 50)));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Caret")), ("/Rect", Box(1, 1, 50, 50)), ("/IRT", strike.Reference!), ("/RT", new PdfName("/Group")));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Highlight")), ("/Rect", Box(1, 1, 50, 50)), ("/IRT", strike.Reference!));
			AddAnnotation(document, page, ("/Subtype", new PdfString("wrong")), ("/Rect", Box(1, 1, 50, 50)));
		});
		PdfAnnotationCollection collection = await this.LoadAsync(1);
		collection.Remove(collection.First());
		await this.SaveOver(collection);

		using PdfDocument saved = PdfReader.Open(this.Input, PdfDocumentOpenMode.Import);
		Assert.Equal(2, saved.Pages[0].Elements.GetArray("/Annots")!.Elements.Count);
		Assert.False(At(saved, 0).Elements.ContainsKey("/IRT"));
	}

	/// <summary>
	/// A note removed and saved, then back with an undo, is in the file as it was: with its pop-up, the answers to it and what
	/// the library does not read, also in a protected document; removed again, all of it goes.
	/// </summary>
	/// <param name="password">The password of the owner, or <see langword="null"/>.</param>
	/// <returns>The test.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("owner")]
	public async Task UndoneAfterTheSaving_BackWithItsAnswers(string? password)
	{
		byte[] drawing = "0 0 20 20 re f"u8.ToArray();
		this.WriteInput((document, page) =>
		{
			PdfDictionary note = AddAnnotation(document, page, ("/Subtype", new PdfName("/Text")), ("/Rect", Box(300, 300, 320, 320)), ("/Contents", new PdfString("Question")), ("/NM", new PdfString("note")), ("/Custom", new PdfString("kept")));
			var look = new PdfDictionary(document);
			look.Elements["/Subtype"] = new PdfName("/Form");
			look.CreateStream(drawing);
			document.Internals.AddObject(look);
			var looks = new PdfDictionary(document);
			looks.Elements["/N"] = look.Reference!;
			note.Elements["/AP"] = looks;
			PdfDictionary popup = AddAnnotation(document, page, ("/Subtype", new PdfName("/Popup")), ("/Rect", Box(300, 100, 400, 200)), ("/Parent", note.Reference!), ("/P", page.Reference!));
			note.Elements["/Popup"] = popup.Reference!;
			PdfDictionary answer = AddAnnotation(document, page, ("/Subtype", new PdfName("/Text")), ("/Rect", Box(300, 300, 320, 320)), ("/Contents", new PdfString("Answer")), ("/IRT", note.Reference!));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Text")), ("/Rect", Box(300, 300, 320, 320)), ("/Contents", new PdfString("Thanks")), ("/IRT", answer.Reference!));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Link")), ("/Rect", Box(10, 10, 50, 50)));
			if (password != null)
			{
				document.SecuritySettings.OwnerPassword = password;
			}
		});
		PdfAnnotationCollection collection = await this.LoadAsync(1);
		collection.Remove(collection.Find("note")!);
		await this.SaveOver(collection, password);
		using (PdfDocument saved = PdfReader.Open(this.Input, PdfDocumentOpenMode.Import))
		{
			Assert.Equal(["/Link"], Subtypes(saved));
		}

		// Twice: what comes back can go again
		for (int i = 0; i < 2; i++)
		{
			collection.Undo();
			await this.SaveOver(collection, password);
			using (PdfDocument saved = PdfReader.Open(this.Input, PdfDocumentOpenMode.Import))
			{
				Assert.Equal(["/Link", "/Text", "/Popup", "/Text", "/Text"], Subtypes(saved));
				(PdfDictionary note, PdfDictionary popup, PdfDictionary answer, PdfDictionary thanks) = (At(saved, 1), At(saved, 2), At(saved, 3), At(saved, 4));
				Assert.Equal(["Question", "Answer", "Thanks"], new[] { note, answer, thanks }.Select(item => item.Elements.GetString("/Contents")));
				Assert.Equal("kept", note.Elements.GetString("/Custom"));
				Assert.Equal(drawing, note.Elements.GetDictionary("/AP")!.Elements.GetDictionary("/N")!.Stream!.UnfilteredValue);
				Assert.Same(popup, note.Elements.GetDictionary("/Popup"));
				Assert.Same(note, popup.Elements.GetDictionary("/Parent"));
				Assert.Same(note, answer.Elements.GetDictionary("/IRT"));
				Assert.Same(answer, thanks.Elements.GetDictionary("/IRT"));
				Assert.Same(saved.Pages[0], popup.Elements.GetDictionary("/P"));
			}

			collection.Redo();
			await this.SaveOver(collection, password);
			using PdfDocument again = PdfReader.Open(this.Input, PdfDocumentOpenMode.Import);
			Assert.Equal(["/Link"], Subtypes(again));
		}
	}

	/// <summary>
	/// A small file made to fill the memory, the same long texts for thousands of annotations: read once.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task RepeatedAnnotation_ReadOnce()
	{
		const string Page = "<</Type/Page/Parent 2 0 R/Annots 3 0 R>>";
		this.WriteRaw(
			"<</Type/Catalog/Pages 2 0 R>>",
			"<</Type/Pages/Kids[5 0 R 6 0 R]/Count 2/MediaBox[0 0 300 300]>>",
			$"[{string.Concat(Enumerable.Repeat("4 0 R ", 2000))}]",
			$"<</Type/Annot/Subtype/Square/Rect[1 1 50 50]/Contents({new string('a', 60_000)})>>",
			Page,
			Page);
		Assert.Equal(50_000, Assert.Single(await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken)).Text.Length);
	}

	/// <summary>
	/// What is removed is not in the file any more, also when something else there refers to it: an answer on another page,
	/// a pop-up that does not tell whose it is, the structure of the document, a second page that shows the same annotation.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task RemovedButReferredTo_NotInTheFile()
	{
		this.WriteRaw(
			"<</Type/Catalog/Pages 2 0 R/StructTreeRoot 9 0 R>>",
			"<</Type/Pages/Kids[3 0 R 4 0 R]/Count 2/MediaBox[0 0 400 400]>>",
			"<</Type/Page/Parent 2 0 R/Annots[5 0 R 6 0 R 10 0 R]>>",
			"<</Type/Page/Parent 2 0 R/Annots[7 0 R 5 0 R 8 0 R]>>",
			"<</Subtype/Highlight/Rect[10 10 90 30]/NM(first)/Contents(SECRET)/Popup 6 0 R>>",
			"<</Subtype/Popup/Rect[10 10 90 30]/Contents(SECRET)>>",
			"<</Subtype/Text/Rect[10 10 30 30]/Contents(SECRET)/IRT 5 0 R>>",
			"<</Subtype/Link/Rect[10 50 30 70]/IRT 5 0 R>>",
			"<</Type/StructTreeRoot/K<</S/Annot/K<</Type/OBJR/Obj 5 0 R>>>>>>",
			"<</Subtype/Square/Rect[10 90 90 130]/NM(second)/Private 5 0 R>>");
		PdfAnnotationCollection collection = await this.LoadAsync(2);
		collection.Remove(collection.Find("first")!);
		await this.SaveOver(collection);
		Assert.Equal(["second"], (await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken)).Select(a => a.Id));
		Assert.DoesNotContain(TextsIn(this.Input), text => text == "SECRET");
		using (PdfDocument saved = PdfReader.Open(this.Input, PdfDocumentOpenMode.Import))
		{
			Assert.Single(saved.Pages[1].Elements.GetArray("/Annots")!.Elements);
		}

		// Another one that referred to it does not bring it back
		collection.Undo();
		collection.Remove(collection.Find("second")!);
		await this.SaveOver(collection);
		Assert.Contains(TextsIn(this.Input), text => text == "SECRET");
		collection.Remove(collection.Find("first")!);
		await this.SaveOver(collection);
		collection.Undo();
		collection.Undo();
		collection.Remove(collection.Find("first")!);
		await this.SaveOver(collection);
		Assert.Equal(["second"], (await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken)).Select(a => a.Id));
		Assert.DoesNotContain(TextsIn(this.Input), text => text == "SECRET");
	}

	/// <summary>
	/// An annotation that comes back after the saving does not take the place of another one with the same name, and is tied
	/// again to the one it answers.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task UndoneAfterTheSaving_TouchesOnlyItself()
	{
		this.WriteInput((document, page) =>
		{
			PdfDictionary note = AddAnnotation(document, page, ("/Subtype", new PdfName("/Text")), ("/Rect", Box(300, 300, 320, 320)), ("/NM", new PdfString("note")));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", Box(10, 10, 50, 50)), ("/NM", new PdfString("same")), ("/Contents", new PdfString("one")), ("/IRT", note.Reference!), ("/RT", new PdfName("/Group")));
			AddAnnotation(document, page, ("/Subtype", new PdfName("/Square")), ("/Rect", Box(60, 60, 90, 90)), ("/NM", new PdfString("same")), ("/Contents", new PdfString("two")));
		});
		PdfAnnotationCollection collection = await this.LoadAsync(1);
		collection.Clear();
		collection.Undo();
		collection.Remove(collection.Find("same")!);
		await this.SaveOver(collection);
		collection.Undo();
		await this.SaveOver(collection);
		Check();

		// All of them removed together
		collection.Clear();
		await this.SaveOver(collection);
		collection.Undo();
		await this.SaveOver(collection);
		Check();

		void Check()
		{
			using PdfDocument saved = PdfReader.Open(this.Input, PdfDocumentOpenMode.Import);
			Assert.Equal(["", "one", "two"], Enumerable.Range(0, 3).Select(i => At(saved, i).Elements.GetString("/Contents")));
			Assert.Same(At(saved, 0), ((PdfReference)At(saved, 1).Elements["/IRT"]!).Value);
			Assert.Equal("/Group", At(saved, 1).Elements.GetName("/RT"));
		}
	}

	/// <summary>
	/// An annotation of another file can have the name of one of this file: neither is written in the place of the other.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task NameOfAnotherFile_NotMixed()
	{
		this.WriteInput((document, page) => AddAnnotation(document, page, ("/Subtype", new PdfName("/Highlight")), ("/Rect", Box(10, 10, 50, 50)), ("/NM", new PdfString("same")), ("/Contents", new PdfString("of the file"))));
		PdfAnnotation other = PdfAnnotation.Rectangle(1, new(100, 100, 50, 50)) with { Id = "same" };
		var before = new PdfAnnotationCollection();
		before.Reset(1);
		before.Add(other);
		before.Load(await PdfAnnotationFile.ReadOriginsAsync(this.Input, null, TestContext.Current.CancellationToken));
		Assert.Equal([PdfAnnotationKind.Highlight, PdfAnnotationKind.Rectangle], before.Select(a => a.Kind));

		PdfAnnotationCollection after = await this.LoadAsync(1);
		after.Remove(after.Single());
		after.Add(other);
		await this.SaveOver(after);
		PdfAnnotation read = Assert.Single(await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken));
		Assert.Equal((PdfAnnotationKind.Rectangle, string.Empty), (read.Kind, read.Text));
	}

	/// <summary>
	/// A small file can ask for a lot: the same long list, or text, for thousands of annotations. The reading ends, stops when
	/// asked, and keeps the annotations around the ones too large.
	/// </summary>
	/// <param name="list">What all of them share.</param>
	/// <param name="key">Where it is in each of them.</param>
	/// <returns>The test.</returns>
	[Theory]
	[InlineData("[1 1 2 2 3 3 4 4", "/InkList[{0}]")]
	[InlineData("[(x)", "/InkList[{0}]")]
	[InlineData("(text", "/InkList[[1 1 9 9]]/Contents 5 0 R/T 5 0 R")]
	public async Task HostileFile_ReadWithinLimits(string list, string key)
	{
		string end = list[0] == '[' ? "]" : ")";
		string repeated = list[0] == '[' ? $"[{string.Concat(Enumerable.Repeat(list[1..] + " ", 20_000))}{end}" : $"({new string('x', 100_000)}{end}";
		string lists = string.Format(System.Globalization.CultureInfo.InvariantCulture, key, string.Concat(Enumerable.Repeat("5 0 R ", 2000)));
		this.WriteRaw(
			"<</Type/Catalog/Pages 2 0 R>>",
			"<</Type/Pages/Kids[3 0 R]/Count 1/MediaBox[0 0 400 400]>>",
			$"<</Type/Page/Parent 2 0 R/Annots[<</Subtype/Square/Rect[10 90 90 130]/NM(small)>>{string.Concat(Enumerable.Range(0, 1500).Select(i => $"<</Subtype/Ink/Rect[1 1 9 9]/Key {i}/Look 4 0 R{lists}>>").Take(key.Contains('{') ? 20 : 1500))}]>>",
			"<<>>",
			repeated);
		var watch = System.Diagnostics.Stopwatch.StartNew();
		IReadOnlyList<PdfAnnotation> read = await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken);
		Assert.InRange(watch.Elapsed.TotalSeconds, 0, 20);
		Assert.Equal("small", read[0].Id);
		Assert.InRange(read.Sum(a => a.Strokes.Sum(stroke => stroke.Count)), 0, 200_000);
		Assert.InRange(read.Sum(a => (long)a.Text.Length), 0, 10_100_000);
	}

	/// <summary>
	/// A digital signature is seen wherever it is: also without a place on the pages, out of the form, or of who certified the
	/// document. An empty field is not one.
	/// </summary>
	/// <param name="catalog">What is in the catalog.</param>
	/// <param name="field">The field.</param>
	/// <param name="signed">Whether there is a signature.</param>
	/// <returns>The test.</returns>
	[Theory]
	[InlineData("/AcroForm<</SigFlags 1/Fields[4 0 R]>>", "/T(a)/FT/Sig", false)]
	[InlineData("/AcroForm<</Fields[4 0 R]>>", "/T(a)/FT/Sig/Kids[]/V 5 0 R", true)]
	[InlineData("/AcroForm<</Fields[6 0 R]>>", "/T(a)/V 5 0 R", true)]
	[InlineData("", "/T(a)/FT/Sig/V 5 0 R", true)]
	[InlineData("/Perms<</DocMDP 5 0 R>>", "/T(a)/FT/Tx/V(x)", true)]
	[InlineData("/AcroForm<</SigFlags 3/Fields[]>>", "/T(a)/FT/Tx/V(x)", true)]
	public async Task DigitalSignature_SeenWhereverItIs(string catalog, string field, bool signed)
	{
		this.WriteRaw(
			$"<</Type/Catalog/Pages 2 0 R{catalog}>>",
			"<</Type/Pages/Kids[3 0 R]/Count 1/MediaBox[0 0 400 400]>>",
			"<</Type/Page/Parent 2 0 R/Annots[4 0 R]>>",
			$"<</Type/Annot/Subtype/Widget/Rect[0 0 0 0]{field}>>",
			"<</Type/Sig/Filter/Adobe.PPKLite>>",
			"<</T(p)/FT/Sig/Kids[4 0 R]>>");
		PdfAnnotationSaveResult result = await PdfAnnotationFile.AddAsync(this.Input, this.Output, [PdfAnnotation.Note(1, new(50, 50), "x")], null, TestContext.Current.CancellationToken);
		Assert.Equal(signed ? PdfAnnotationError.DigitallySigned : PdfAnnotationError.None, result.Error);
		Assert.Equal(!signed, File.Exists(this.Output));
	}

	/// <summary>
	/// The document written over itself through a link: the link stays, and so do the permissions of the file.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task WrittenThroughALink_KeepsItAndThePermissions()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Unix permissions");
			return;
		}

		const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		this.WriteInput();
		File.SetUnixFileMode(this.Input, Mine);
		File.CreateSymbolicLink(this.Output, this.Input);

		Assert.True((await PdfAnnotationFile.AddAsync(this.Output, this.Output, [PdfAnnotation.Note(1, new(5, 5), "x")], null, TestContext.Current.CancellationToken)).Succeeded);

		Assert.NotNull(new FileInfo(this.Output).LinkTarget);
		Assert.Equal(Mine, File.GetUnixFileMode(this.Input));
		Assert.Single(await PdfAnnotationFile.ReadAsync(this.Input, null, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Gives an annotation of each kind, with the values of its kind.
	/// </summary>
	/// <returns>The annotations.</returns>
	private static IEnumerable<PdfAnnotation> OneOfEach()
	{
		Rect[] lines = [new(60, 60, 200, 14), new(60, 80, 120, 14)];
		foreach (PdfAnnotationKind kind in new[] { PdfAnnotationKind.Highlight, PdfAnnotationKind.Underline, PdfAnnotationKind.StrikeOut, PdfAnnotationKind.Squiggly })
		{
			yield return PdfAnnotation.Markup(kind, 1, lines) with { Opacity = 0.5, Text = "Perché “no”? – 漢字" };
		}

		yield return PdfAnnotation.Ink(1, [[new(100, 200), new(120, 220), new(140, 190)], [new(150, 200)]]) with { Color = Colors.Red, Thickness = 3 };
		yield return PdfAnnotation.Note(1, new(200, 200), "Nota\nsu due righe") with { Author = "Anna" };
		yield return PdfAnnotation.FreeText(1, new(50, 300, 150, 60), "Un testo (con \\ parentesi) lungo più di una riga") with { Color = Colors.Navy, FontSize = 14, FillColor = Colors.Beige, Thickness = 1 };
		yield return PdfAnnotation.Rectangle(1, new(220, 300, 100, 50)) with { FillColor = Colors.Yellow, Opacity = 0.4 };
		yield return PdfAnnotation.Ellipse(1, new(330, 300, 100, 50)) with { Thickness = 4 };
		yield return PdfAnnotation.Line(1, new(60, 400), new(260, 420));
		yield return PdfAnnotation.Line(1, new(260, 440), new(60, 460), arrow: true);
	}

	/// <summary>
	/// Gives a rectangle of a file.
	/// </summary>
	/// <param name="left">The left side.</param>
	/// <param name="bottom">The bottom side.</param>
	/// <param name="right">The right side.</param>
	/// <param name="top">The top side.</param>
	/// <returns>The rectangle.</returns>
	private static PdfRectangle Box(double left, double bottom, double right, double top) => new(new PdfSharp.Drawing.XPoint(left, bottom), new PdfSharp.Drawing.XPoint(right, top));

	/// <summary>
	/// Gives an annotation of the first page of a document.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="index">The annotation, from 0.</param>
	/// <returns>The annotation.</returns>
	private static PdfDictionary At(PdfDocument document, int index) => (PdfDictionary)((PdfReference)document.Pages[0].Elements.GetArray("/Annots")!.Elements[index]).Value;

	/// <summary>
	/// Gives the kinds of the annotations of the first page of a document.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The kinds, as written.</returns>
	private static string[] Subtypes(PdfDocument document)
		=> [.. Enumerable.Range(0, document.Pages[0].Elements.GetArray("/Annots")!.Elements.Count).Select(i => At(document, i).Elements.GetName("/Subtype"))];

	/// <summary>
	/// Checks that two areas are the same, within the rounding of the file.
	/// </summary>
	/// <param name="expected">The area expected.</param>
	/// <param name="actual">The area.</param>
	private static void AssertNear(Rect expected, Rect actual)
		=> Assert.True(expected.Location.Distance(actual.Location) < 0.01 && Math.Abs(expected.Width - actual.Width) < 0.01 && Math.Abs(expected.Height - actual.Height) < 0.01, $"{expected} / {actual}");

	/// <summary>
	/// Writes the document of a test.
	/// </summary>
	/// <param name="setup">Changes the document before it is written.</param>
	private void WriteInput(Action<PdfDocument, PdfPage>? setup = null) => File.WriteAllBytes(this.Input, Document(setup: setup));

	/// <summary>
	/// Gives every text in the objects of a file, also of the ones no page shows.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <returns>The texts.</returns>
	private static List<string> TextsIn(string path)
	{
		using PdfDocument document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
		return [.. document.Internals.GetAllObjects().OfType<PdfDictionary>().SelectMany(item => item.Elements.Values).OfType<PdfString>().Select(text => text.Value)];
	}

	/// <summary>
	/// Writes the document of a test from its objects.
	/// </summary>
	/// <param name="objects">The objects, from the number 1: the catalog first.</param>
	private void WriteRaw(params string[] objects)
	{
		var file = new System.Text.StringBuilder("%PDF-1.5\n");
		List<int> places = [];
		foreach (string item in objects)
		{
			places.Add(file.Length);
			file.Append($"{places.Count} 0 obj\n{item}\nendobj\n");
		}

		int table = file.Length;
		file.Append($"xref\n0 {places.Count + 1}\n0000000000 65535 f \n").Append(string.Concat(places.Select(place => $"{place:D10} 00000 n \n")));
		file.Append($"trailer<</Size {places.Count + 1}/Root 1 0 R>>\nstartxref\n{table}\n%%EOF");
		File.WriteAllText(this.Input, file.ToString(), System.Text.Encoding.Latin1);
	}

	/// <summary>
	/// Reads the annotations of the document as a view does.
	/// </summary>
	/// <param name="pages">Its pages.</param>
	/// <returns>The annotations.</returns>
	private async Task<PdfAnnotationCollection> LoadAsync(int pages)
	{
		var collection = new PdfAnnotationCollection();
		collection.Reset(pages);
		collection.Load(await PdfAnnotationFile.ReadOriginsAsync(this.Input, null, TestContext.Current.CancellationToken));
		return collection;
	}

	/// <summary>
	/// Writes the changes of a collection over its file, as the view does.
	/// </summary>
	/// <param name="collection">The collection.</param>
	/// <param name="password">The password of the owner, or <see langword="null"/>.</param>
	/// <returns>The writing.</returns>
	private async Task SaveOver(PdfAnnotationCollection collection, string? password = null)
	{
		PdfAnnotationChanges changes = collection.GetChanges();
		(PdfAnnotationSaveResult result, List<PdfAnnotationOrigin> written) = await PdfAnnotationFile.SaveAsync(this.Input, this.Input, _ => changes, new() { Password = password }, TestContext.Current.CancellationToken);
		Assert.True(result.Succeeded, $"{result.Error} {result.Exception}");
		collection.SetSaved(changes, written);
	}
}
