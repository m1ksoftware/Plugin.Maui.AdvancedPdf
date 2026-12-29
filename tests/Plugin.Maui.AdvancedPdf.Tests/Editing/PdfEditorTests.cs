// --------------------------------------------------------------------------------------------------------------------
// File:        PdfEditorTests.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-29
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

using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.Forms;
using PdfSharp.Pdf.IO;
using Plugin.Maui.AdvancedPdf.Editing;
using Plugin.Maui.AdvancedPdf.Signing;
using static Plugin.Maui.AdvancedPdf.Tests.Editing.EditingDocuments;
using PdfPermissions = Plugin.Maui.AdvancedPdf.Signing.PdfPermissions;

namespace Plugin.Maui.AdvancedPdf.Tests.Editing;

/// <summary>
/// Tests of the editing of a document (<see cref="PdfEditor"/>): the pages, the forms, the protection and the data.
/// </summary>
public sealed class PdfEditorTests : IDisposable
{
	/// <summary>
	/// The folder of the files of a test.
	/// </summary>
	private readonly string folder = Directory.CreateTempSubdirectory("advanced-pdf-editing").FullName;

	/// <summary>
	/// Gets the document written by a test.
	/// </summary>
	private string Output => Path.Combine(this.folder, "output.pdf");

	/// <summary>
	/// Deletes the files.
	/// </summary>
	public void Dispose() => Directory.Delete(this.folder, true);

	/// <summary>
	/// The changes of the pages are applied one after the other, and what leads to a page follows it.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Pages_ChangedInOrder()
	{
		string input = this.File("a.pdf", Pages("A", 5));
		PdfEdit edit = new PdfEdit()
			.DeletePages(2)
			.MovePage(4, 1)
			.InsertBlankPage(2)
			.InsertBlankPage(1, new Size(100, 200))
			.RotatePages(90, 2, 2)
			.RotateAllPages(-180);

		await this.Apply(edit, input);

		Assert.Equal(" A5  A1 A3 A4", Texts(this.Output));
		Assert.Equal("A1 entry>4, A3 entry>5, A4 entry>6, A5 entry>2", Outline(this.Output));
		Assert.Equal([4, 0, 6, 2], Links(this.Output));
		PdfDocumentDetails details = await PdfEditor.ReadAsync(this.Output, null, TestContext.Current.CancellationToken);
		Assert.Equal([new(100, 200), new(600, 400), new(400, 600), new(400, 600), new(400, 600), new(400, 600)], details.PageSizes);

		// The order of a list the user dragged; the whole order or nothing
		await this.Apply(new PdfEdit().ArrangePages(3, 2, 1, 5, 4), input);
		Assert.Equal("A3 A2 A1 A5 A4", Texts(this.Output));
		await this.Fails(PdfEditError.PageNotFound, new PdfEdit().ArrangePages(1, 2, 3), input);
		await this.Fails(PdfEditError.PageNotFound, new PdfEdit().ArrangePages(1, 2, 3, 4, 4), input);
	}

	/// <summary>
	/// A page deleted leaves nothing in the file, whatever leads to it: its text, its notes, its fields, and the descriptions
	/// for the screen readers.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task DeletePages_LeavesNothingBehind()
	{
		string input = this.File("form.pdf", Form((document, form) =>
		{
			// The first page is described, referred to by an action and by a name; its field is computed from others
			PdfReference first = document.Pages[0].Reference!, second = document.Pages[1].Reference!;
			PdfDictionary root = New(document), section = New(document), secret = New(document), kept = New(document);
			foreach ((PdfDictionary element, PdfReference page, string text) in new[] { (secret, first, "SECRET description"), (kept, second, "kept description") })
			{
				element.Elements["/S"] = new PdfName("/P");
				element.Elements["/P"] = section.Reference!;
				element.Elements["/Pg"] = page;
				element.Elements["/K"] = new PdfInteger(0);
				element.Elements["/Alt"] = new PdfString(text);
			}

			section.Elements["/S"] = new PdfName("/Sect");
			section.Elements["/K"] = new PdfArray(document, secret.Reference!, kept.Reference!);
			root.Elements["/Type"] = new PdfName("/StructTreeRoot");
			root.Elements["/K"] = section.Reference!;
			document.Internals.Catalog.Elements["/StructTreeRoot"] = root.Reference!;
			document.Internals.Catalog.Elements["/OpenAction"] = new PdfArray(document, first, new PdfName("/Fit"));
			document.Internals.Catalog.Elements["/Dests"] = new PdfDictionary(document) { Elements = { ["/start"] = new PdfArray(document, first, new PdfName("/Fit")) } };
			form.Elements["/CO"] = new PdfArray(document, ((PdfDictionary)form.Fields[0]).Reference!);
			((PdfFormTextField)form.Fields[0]).Text = "SECRET value";
			Signing.SigningDocuments.AddAnnotation(document, document.Pages[0], ("/Subtype", new PdfName("/Text")), ("/Contents", new PdfString("SECRET note")));
			Write(document, document.Pages[0], "SECRET page");
		}));
		Assert.Contains("SECRET", Everything(input), StringComparison.Ordinal);

		await this.Apply(new PdfEdit().DeletePages(1), input);

		string everything = Everything(this.Output);
		Assert.DoesNotContain("SECRET", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("F1 entry", everything, StringComparison.Ordinal);
		Assert.Contains("kept description", everything, StringComparison.Ordinal);
		PdfDocumentDetails details = await PdfEditor.ReadAsync(this.Output, null, TestContext.Current.CancellationToken);
		Assert.Equal(["second"], details.Fields.Select(field => field.Name));
		await this.Fails(PdfEditError.NoPagesLeft, new PdfEdit().DeletePages(1, 2), input);
		await this.Fails(PdfEditError.PageNotFound, new PdfEdit().DeletePages(3), input);
	}

	/// <summary>
	/// The entries of the outline, the names and the articles of a page deleted go with it, wherever it is.
	/// </summary>
	/// <param name="deleted">The page deleted.</param>
	/// <param name="outline">The outline left; FreePDF does not tell the page of an entry that leads to a name.</param>
	/// <returns>The test.</returns>
	[Theory]
	[InlineData(1, "A2 entry>1, A3 entry>2 [by name>0]")]
	[InlineData(2, "A1 entry>1, A3 entry>2")]
	[InlineData(3, "A1 entry>1, A2 entry>2, A3 entry>0 [by name>0]")]
	public async Task DeletePages_LeavesNoEntry(int deleted, string outline)
	{
		string input = this.File("a.pdf", Pages("A", 3, document =>
		{
			// The second page has a name, used by an entry and by a link; an article goes through all of them
			PdfOutline named = document.Outlines[2].Outlines.Add("by name", document.Pages[1]);
			named.DestinationPage = null;
			named.Elements["/Dest"] = new PdfString("the second");
			document.Internals.Catalog.Elements["/Names"] = New(document, ("/Dests", New(document, ("/Names", new PdfArray(document, new PdfString("the second"), new PdfArray(document, document.Pages[1].Reference!, new PdfName("/Fit")))))));
			PdfDictionary[] parts = [.. document.Pages.Cast<PdfPage>().Select(page => New(document, ("/P", page.Reference!)))];
			PdfDictionary article = New(document, ("/F", parts[0].Reference!));
			for (int i = 0; i < 3; i++)
			{
				parts[i].Elements["/N"] = parts[(i + 1) % 3].Reference!;
				parts[i].Elements["/V"] = parts[(i + 2) % 3].Reference!;
			}

			document.Internals.Catalog.Elements["/Threads"] = new PdfArray(document, article.Reference!);
		}));

		await this.Apply(new PdfEdit().DeletePages(deleted), input);

		Assert.Equal(outline, Outline(this.Output));
		string everything = Everything(this.Output);
		Assert.Equal(deleted == 3, everything.Contains($"A{deleted} entry", StringComparison.Ordinal));
		Assert.Equal(deleted != 2, everything.Contains("the second", StringComparison.Ordinal));
		using PdfDocument document = PdfReader.Open(this.Output, PdfDocumentOpenMode.Import);
		PdfDictionary first = document.Internals.Catalog.Elements.GetArray("/Threads")!.Elements.GetDictionary(0)!.Elements.GetDictionary("/F")!;
		PdfDictionary second = first.Elements.GetDictionary("/N")!;
		Assert.Equal(document.Pages.Cast<PdfPage>().Select(page => page.Reference!.ObjectID), new[] { first, second }.Select(part => part.Elements.GetReference("/P")!.ObjectID));
		Assert.Same(first, second.Elements.GetDictionary("/N"));

		// Without entries there is no outline
		string single = this.File("b.pdf", Pages("B", 2, document => document.Outlines.RemoveAt(1)));
		await this.Apply(new PdfEdit().DeletePages(1), single);
		Assert.DoesNotContain("B1", Everything(this.Output), StringComparison.Ordinal);
	}

	/// <summary>
	/// Pages that share the list of what they draw with do not keep the images of the pages deleted, or not taken, and keep
	/// their own: also the ones used by another drawing, or whose name is written with codes.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task SharedImages_StayOnlyWhereUsed()
	{
		string input = this.File("a.pdf", Pages("A", 3, document =>
		{
			PdfDictionary drawings = New(document), resources = New(document, ("/XObject", drawings.Reference!));
			foreach ((string name, string content) in new[] { ("/One", "/In#6eer Do"), ("/Inner", "% inner of one"), ("/Two", "/Deep Do % picture of two"), ("/Deep", "% inner of two"), ("/Three", "% picture of three") })
			{
				PdfDictionary drawing = New(document, ("/Type", new PdfName("/XObject")), ("/Subtype", new PdfName("/Form")), ("/BBox", new PdfArray(document, new PdfInteger(0), new PdfInteger(0), new PdfInteger(9), new PdfInteger(9))));
				if (name != "/One")
				{
					drawing.Elements["/Resources"] = resources.Reference!;
				}

				drawing.CreateStream(Encoding.ASCII.GetBytes(content));
				drawings.Elements[name] = drawing.Reference!;
			}

			for (int i = 0; i < 3; i++)
			{
				PdfDictionary content = New(document);
				content.CreateStream(Encoding.ASCII.GetBytes(new[] { "/One Do", "/Two Do", "q /Three Do Q" }[i]));
				document.Pages[i].Elements["/Resources"] = resources.Reference!;
				document.Pages[i].Elements["/Contents"] = content.Reference!;
			}
		}));

		await this.Apply(new PdfEdit().DeletePages(2), input);
		Check(["inner of one", "picture of three"], ["picture of two", "inner of two"]);

		Assert.True((await PdfEditor.MergeAsync([new PdfPageSource(input) { Pages = [1] }], this.Output, null, null, TestContext.Current.CancellationToken)).Succeeded);
		Check(["inner of one"], ["picture of two", "inner of two", "picture of three"]);

		void Check(string[] kept, string[] gone)
		{
			string everything = Everything(this.Output);
			Assert.All(kept, text => Assert.Contains(text, everything, StringComparison.Ordinal));
			Assert.All(gone, text => Assert.DoesNotContain(text, everything, StringComparison.Ordinal));
		}
	}

	/// <summary>
	/// A layer hidden in a document stays hidden with its pages in another one.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Merge_KeepsLayersHidden()
	{
		string first = this.File("a.pdf", Pages("A", 1)), second = this.File("b.pdf", Pages("B", 2, document =>
		{
			PdfDictionary hidden = New(document, ("/Type", new PdfName("/OCG")), ("/Name", new PdfString("answers"))), shown = New(document, ("/Type", new PdfName("/OCG")), ("/Name", new PdfString("notes")));
			document.Pages[1].Resources.Elements["/Properties"] = new PdfDictionary(document) { Elements = { ["/L1"] = hidden.Reference!, ["/L2"] = shown.Reference! } };
			document.Internals.Catalog.Elements["/OCProperties"] = New(document, ("/OCGs", new PdfArray(document, hidden.Reference!, shown.Reference!)), ("/D", New(document, ("/OFF", new PdfArray(document, hidden.Reference!)))));
		}));

		PdfEditResult result = await PdfEditor.MergeAsync([first, second], this.Output, null, null, TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded, result.Exception?.ToString());
		using PdfDocument document = PdfReader.Open(this.Output, PdfDocumentOpenMode.Import);
		PdfDictionary layers = document.Internals.Catalog.Elements.GetDictionary("/OCProperties")!;
		Assert.Equal(["answers", "notes"], layers.Elements.GetArray("/OCGs")!.Elements.Select(NameOf));
		Assert.Equal(["answers"], layers.Elements.GetDictionary("/D")!.Elements.GetArray("/OFF")!.Elements.Select(NameOf));
		Assert.Same(document.Pages[2].Resources.Elements.GetDictionary("/Properties")!.Elements.GetDictionary("/L1"), layers.Elements.GetArray("/OCGs")!.Elements.GetDictionary(0));

		static string NameOf(PdfItem layer) => ((PdfDictionary)((PdfReference)layer).Value).Elements.GetString("/Name");
	}

	/// <summary>
	/// Pages of another document: only the ones asked, in the order asked, with the links between them, their outline and
	/// their fields, renamed when the document has the same.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task InsertPages_BringsWhatIsOfThem()
	{
		string input = this.File("form.pdf", Form()), other = this.File("b.pdf", Pages("B", 4));

		await this.Apply(new PdfEdit().InsertPages(2, new(other) { Pages = [4, 1, 3], OutlineTitle = "B.pdf" }), input);

		Assert.Equal("F1 B4 B1 B3 F2", Texts(this.Output));
		Assert.Equal("F1 entry>1, F2 entry>5, B.pdf>2 [B1 entry>3, B3 entry>4, B4 entry>2]", Outline(this.Output));
		Assert.Equal([5, 3, 0, 2, 1], Links(this.Output));

		PdfEditResult result = await PdfEditor.ApplyAsync(new PdfEdit().AppendPages(new(input) { KeepOutline = false }).FillField("name_2", "Second"), input, this.Output, null, TestContext.Current.CancellationToken);
		Assert.True(result.Succeeded, result.Exception?.ToString());
		Assert.Contains(new(input, "name", "name_2"), result.RenamedFields);
		PdfDocumentDetails details = await PdfEditor.ReadAsync(this.Output, null, TestContext.Current.CancellationToken);
		Assert.Equal("Second", details.Fields.Single(field => field.Name == "name_2").Value);
		Assert.Null(details.Fields.Single(field => field.Name == "name").Value);
		Assert.Equal("F1 entry>1, F2 entry>2", Outline(this.Output));
	}

	/// <summary>
	/// A new document from others, one of which is the file written, with the data of the first one and its own protection.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Merge_MakesANewDocument()
	{
		string first = this.File("a.pdf", Pages("A", 2)), second = this.File("b.pdf", Pages("B", 3));

		PdfEditResult result = await PdfEditor.MergeAsync(
			[first, new PdfPageSource(second) { Pages = [2] }, first],
			first,
			new PdfEdit().SetSecurity(PdfOutputSecurity.Protect("owner", PdfPermissions.Print, "user")),
			null,
			TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded, result.Exception?.ToString());
		Assert.Equal(5, result.PageCount);
		Assert.Equal("A1 A2 B2 A1 A2", Texts(first, "user"));
		PdfDocumentDetails details = await PdfEditor.ReadAsync(first, "user", TestContext.Current.CancellationToken);
		Assert.Equal(("A", true, false, PdfPermissions.Print), (details.Metadata.Title, details.IsProtected, details.CanEdit, details.Permissions));

		// Its pages are taken only with the password of the owner, and the document that lacks it is told
		foreach ((string? password, PdfEditError error) in new[] { (null, PdfEditError.PasswordRequired), ("wrong", PdfEditError.WrongPassword), ("user", PdfEditError.OwnerPasswordRequired), ("owner", PdfEditError.None) })
		{
			result = await PdfEditor.MergeAsync([second, new PdfPageSource(first) { Password = password }], this.Output, null, null, TestContext.Current.CancellationToken);
			Assert.Equal((error, error == PdfEditError.None ? null : first), (result.Error, result.SourcePath));
		}
	}

	/// <summary>
	/// The numbers that a document gives to its pages (i, ii, 1, 2…) follow the pages.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task PageLabels_FollowThePages()
	{
		string input = this.File("a.pdf", Pages("A", 6, document =>
		{
			PdfDictionary roman = new(document) { Elements = { ["/S"] = new PdfName("/r") } }, decimals = new(document) { Elements = { ["/S"] = new PdfName("/D"), ["/P"] = new PdfString("p. ") } };
			document.Internals.Catalog.Elements["/PageLabels"] = new PdfDictionary(document) { Elements = { ["/Nums"] = new PdfArray(document, new PdfInteger(0), roman, new PdfInteger(3), decimals) } };
		}));

		// i ii iii 1 2 3 → i ii (new) iii 2 | then the page ii after the last one
		await this.Apply(new PdfEdit().DeletePages(4).InsertBlankPage(3).MovePage(2, 6), input);

		using PdfDocument document = PdfReader.Open(this.Output, PdfDocumentOpenMode.Import);
		PdfArray numbers = document.Internals.Catalog.Elements.GetDictionary("/PageLabels")!.Elements.GetArray("/Nums")!;
		Assert.Equal(
			["0 /r 1", "3 /D 1", "5 /r 4"],
			Enumerable.Range(0, numbers.Elements.Count / 2).Select(i => $"{numbers.Elements.GetInteger(i * 2)} {numbers.Elements.GetDictionary((i * 2) + 1)!.Elements.GetName("/S")} {numbers.Elements.GetDictionary((i * 2) + 1)!.Elements.GetInteger("/St")}"));
	}

	/// <summary>
	/// The fields of a form are read, filled and made part of the page.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Form_ReadFilledAndFlattened()
	{
		string input = this.File("form.pdf", Form());
		PdfDocumentDetails details = await PdfEditor.ReadAsync(input, null, TestContext.Current.CancellationToken);
		Assert.Equal(
			[("name", PdfFormFieldKind.Text), ("notes", PdfFormFieldKind.Text), ("agree", PdfFormFieldKind.CheckBox), ("color", PdfFormFieldKind.RadioButtons), ("country", PdfFormFieldKind.ComboBox), ("languages", PdfFormFieldKind.ListBox), ("second", PdfFormFieldKind.Text)],
			details.Fields.Select(field => (field.Name, field.Kind)));
		Assert.All(details.Fields, field => Assert.Null(field.Value));
		Assert.Equal(("Your name", false, true), (details.Fields[0].Description, details.Fields[0].IsMultiline, details.Fields[1].IsMultiline));
		Assert.Equal(["red", "blue"], details.Fields[3].Options.Select(option => option.Value));

		// The button touched, a little out of it, gives its option
		PdfFormFieldHit hit = details.FieldAt(1, new Point(97, 188))!;
		Assert.Equal(("color", "blue"), (hit.Field.Name, hit.Place.Option));
		Assert.Null(details.FieldAt(1, new Point(300, 500)));
		Assert.Equal("second", details.FieldAt(2, new Point(60, 60))!.Field.Name);

		PdfEdit edit = new PdfEdit()
			.FillFields(new Dictionary<string, string?> { ["name"] = "Ada Łovelace", ["notes"] = "one\r\ntwo", [hit.Field.Name] = hit.Place.Option, ["country"] = "France", ["languages"] = "de" })
			.FillField("agree", true);
		PdfEditResult result = await this.Apply(edit, input);
		Assert.False(result.LacksAppearance);
		details = await PdfEditor.ReadAsync(this.Output, null, TestContext.Current.CancellationToken);
		Assert.Equal(["Ada Łovelace", "one\ntwo", "Yes", "blue", "France", "de", null], details.Fields.Select(field => field.Value?.ReplaceLineEndings("\n")));
		Assert.True(details.Fields[2].IsChecked);

		// Cleared, one by one; and made part of the page
		string filled = this.File("filled.pdf", await System.IO.File.ReadAllBytesAsync(this.Output, TestContext.Current.CancellationToken));
		await this.Apply(new PdfEdit().FillFields(details.Fields.Select(field => new KeyValuePair<string, string?>(field.Name, null))), filled);
		details = await PdfEditor.ReadAsync(this.Output, null, TestContext.Current.CancellationToken);
		Assert.All(details.Fields, field => Assert.Null(field.Value));

		await this.Apply(new PdfEdit().FlattenForm(), filled);
		Assert.Empty((await PdfEditor.ReadAsync(this.Output, null, TestContext.Current.CancellationToken)).Fields);
		string page = Texts(this.Output);
		Assert.All(new[] { "Ada", "ovelace", "France" }, text => Assert.Contains(text, page, StringComparison.Ordinal));
	}

	/// <summary>
	/// The fields that are not of the plain kind: what is made part of the page is what they show, not what they showed, also
	/// when nothing was drawn for it.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Form_DrawsWhatTheFieldsShow()
	{
		string input = this.File("form.pdf", Form((document, form) =>
		{
			PdfDictionary name = form.Fields[0], notes = form.Fields[1], agree = form.Fields[2], languages = form.Fields[5], second = form.Fields[6];

			// A tax code, turned with its page; a note with its text in a stream and the font of the forms made with Acrobat; a
			// box checked without a drawing; a list with the option selected out of sight; a field seen only on paper
			name.Elements["/Ff"] = new PdfInteger(1 << 24);
			name.Elements["/MaxLen"] = new PdfInteger(10);
			name.Elements.GetDictionary("/MK")!.Elements["/R"] = new PdfInteger(90);
			PdfDictionary value = New(document);
			value.CreateStream("from a stream"u8.ToArray());
			notes.Elements["/V"] = value.Reference!;
			notes.Elements["/DA"] = new PdfString("/Acro 10 Tf 0 g");
			notes.Elements["/DR"] = New(document, ("/Font", New(document, ("/Acro", New(document, ("/Type", new PdfName("/Font")), ("/Subtype", new PdfName("/Type1")), ("/BaseFont", new PdfName("/Helvetica")), ("/Encoding", New(document, ("/Type", new PdfName("/Encoding"))))).Reference!))));
			notes.Elements.Remove("/AP");
			agree.Elements.Remove("/AP");
			agree.Elements["/V"] = agree.Elements["/AS"] = new PdfName("/Sure");
			languages.Elements["/Opt"] = new PdfArray(document, [.. Enumerable.Range(1, 30).Select(i => new PdfString($"option{i}"))]);
			second.Elements["/V"] = new PdfString("only on paper");
			second.Elements["/F"] = new PdfInteger(32);
		}));
		PdfDocumentDetails details = await PdfEditor.ReadAsync(input, null, TestContext.Current.CancellationToken);
		Assert.Equal(("from a stream", "Sure"), (details.Fields[1].Value, details.Fields[2].Value));

		PdfEditResult result = await this.Apply(new PdfEdit().FillField("name", "RSSMRA").FillField("languages", "option29").FillField("country", "Italy").FillField("country", null), input);
		Assert.False(result.LacksAppearance);
		string filled = this.File("filled.pdf", await System.IO.File.ReadAllBytesAsync(this.Output, TestContext.Current.CancellationToken));
		using (PdfDocument document = PdfReader.Open(filled, PdfDocumentOpenMode.Import))
		{
			PdfDictionary widget = document.Internals.Catalog.Elements.GetDictionary("/AcroForm")!.Elements.GetArray("/Fields")!.Elements.GetDictionary(0)!;
			PdfDictionary drawing = widget.Elements.GetDictionary("/AP")!.Elements.GetDictionary("/N")!;
			Assert.Equal(("RSSMRA", 200d), (widget.Elements.GetString("/V"), widget.Elements.GetRectangle("/Rect")!.Width));
			Assert.Equal((20d, 200d, 1d), (drawing.Elements.GetRectangle("/BBox")!.Width, drawing.Elements.GetRectangle("/BBox")!.Height, drawing.Elements.GetArray("/Matrix")!.Elements.GetReal(1)));
		}

		await this.Apply(new PdfEdit().FlattenForm(), filled);

		string page = Texts(this.Output);
		Assert.All(new[] { "from a stream", "option29", "RSSMRA" }, text => Assert.Contains(text, page, StringComparison.Ordinal));
		Assert.All(new[] { "Italy", "option1 ", "only on paper" }, text => Assert.DoesNotContain(text, page, StringComparison.Ordinal));
		Assert.Contains("1 J 1 j", Everything(this.Output), StringComparison.Ordinal);
	}

	/// <summary>
	/// What a form does not allow is told, with the name of the field, and nothing is written.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Form_RefusesWhatItDoesNotAllow()
	{
		string input = this.File("form.pdf", Form((_, form) =>
		{
			form.Fields[0].Elements["/MaxLen"] = new PdfInteger(3);
			form.Fields[1].IsReadOnly = true;
		}));

		Assert.Equal("missing", (await this.Fails(PdfEditError.FieldNotFound, new PdfEdit().FillField("missing", "x"), input)).FieldName);
		Assert.Equal("name", (await this.Fails(PdfEditError.InvalidValue, new PdfEdit().FillField("name", "1234"), input)).FieldName);
		await this.Fails(PdfEditError.InvalidValue, new PdfEdit().FillField("country", "Spain"), input);
		await this.Fails(PdfEditError.InvalidValue, new PdfEdit().FillField("color", "green"), input);
		await this.Fails(PdfEditError.InvalidValue, new PdfEdit().FillField("name", true), input);
		await this.Fails(PdfEditError.FieldReadOnly, new PdfEdit().FillField("notes", "x"), input);

		PdfEditResult result = await PdfEditor.ApplyAsync(new PdfEdit().FillField("notes", "x"), input, this.Output, new() { AllowReadOnlyFields = true }, TestContext.Current.CancellationToken);
		Assert.True(result.Succeeded, result.Exception?.ToString());
		PdfFormFieldInfo notes = (await PdfEditor.ReadAsync(this.Output, null, TestContext.Current.CancellationToken)).Fields[1];
		Assert.Equal(("x", true), (notes.Value, notes.IsReadOnly));

		// Letters that no font has: written, and told; they cannot be drawn on the page
		result = await this.Apply(new PdfEdit().FillField("name", "日本"), input);
		Assert.True(result.LacksAppearance);
		await this.Fails(PdfEditError.FontMissing, new PdfEdit().FillField("name", "日本").FlattenForm(), input);
	}

	/// <summary>
	/// The title and the others are the same in both the places where a document says them, and the rest stays.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Metadata_WrittenEverywhere()
	{
		string input = this.File("a.pdf", Pages("A", 1, document =>
		{
			document.Info.Author = "Somebody";
			PdfDictionary packet = New(document);
			packet.Elements["/Type"] = new PdfName("/Metadata");
			packet.Elements["/Subtype"] = new PdfName("/XML");
			packet.CreateStream(Encoding.UTF8.GetBytes("""
				<?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" xmlns:own="http://own/" pdf:Keywords="old keywords"><dc:title><rdf:Alt><rdf:li xml:lang="x-default">old title</rdf:li></rdf:Alt></dc:title><dc:creator><rdf:Seq><rdf:li>Somebody</rdf:li></rdf:Seq></dc:creator><own:other>kept</own:other></rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end="w"?>
				"""));
			document.Internals.Catalog.Elements["/Metadata"] = packet.Reference!;
		}));

		await this.Apply(new PdfEdit().SetMetadata(new() { Title = "Nuova città <1>", Keywords = "new keywords", Author = string.Empty }), input);

		PdfDocumentMetadata metadata = (await PdfEditor.ReadAsync(this.Output, null, TestContext.Current.CancellationToken)).Metadata;
		Assert.Equal(("Nuova città <1>", null, "new keywords"), (metadata.Title, metadata.Author, metadata.Keywords));
		string everything = Everything(this.Output);
		Assert.All(new[] { "old title", "old keywords", "Somebody" }, text => Assert.DoesNotContain(text, everything, StringComparison.Ordinal));
		Assert.All(new[] { "Nuova citt", "&lt;1&gt;", "<pdf:Keywords>new keywords<", "<own:other>kept<" }, text => Assert.Contains(text, everything, StringComparison.Ordinal));
	}

	/// <summary>
	/// The protection stays as it is, changes or goes away, always with the password of the owner.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task Security_KeptChangedAndRemoved()
	{
		string path = this.File("a.pdf", Pages("A", 2));
		await Edit(new PdfEdit().SetSecurity(PdfOutputSecurity.Protect("owner", PdfPermissions.Print | PdfPermissions.CopyContent, "user")), null);

		Assert.Equal(PdfEditError.PasswordRequired, (await PdfEditor.ReadAsync(path, null, TestContext.Current.CancellationToken)).Error);
		Assert.Equal(PdfEditError.WrongPassword, (await PdfEditor.ReadAsync(path, "wrong", TestContext.Current.CancellationToken)).Error);
		await this.Fails(PdfEditError.PasswordRequired, new PdfEdit().DeletePages(1), path);
		await this.Fails(PdfEditError.OwnerPasswordRequired, new PdfEdit().DeletePages(1), path, new() { Password = "user" });

		await Edit(new PdfEdit().DeletePages(1), "owner");
		PdfDocumentDetails details = await PdfEditor.ReadAsync(path, "user", TestContext.Current.CancellationToken);
		Assert.Equal((1, true, false, PdfPermissions.Print | PdfPermissions.CopyContent), (details.PageCount, details.IsProtected, details.CanEdit, details.Permissions));
		Assert.True((await PdfEditor.ReadAsync(path, "owner", TestContext.Current.CancellationToken)).CanEdit);

		await Edit(new PdfEdit().SetSecurity(PdfOutputSecurity.Unprotected), "owner");
		details = await PdfEditor.ReadAsync(path, null, TestContext.Current.CancellationToken);
		Assert.Equal((false, true, PdfPermissions.All), (details.IsProtected, details.CanEdit, details.Permissions));
		Assert.Equal("A2", Texts(path));

		async Task Edit(PdfEdit edit, string? password)
		{
			PdfEditResult result = await PdfEditor.ApplyAsync(edit, path, path, new() { Password = password }, TestContext.Current.CancellationToken);
			Assert.True(result.Succeeded, $"{result.Error} {result.Exception}");
		}
	}

	/// <summary>
	/// A document with a digital signature is not touched unless asked, nor its pages taken; the streams work as the files.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task DigitalSignature_NotInvalidatedByMistake()
	{
		byte[] signed = Signing.SigningDocuments.Document(setup: (document, page) => Signing.SigningDocuments.AddForm(
			document,
			Signing.SigningDocuments.AddAnnotation(document, page, ("/Subtype", new PdfName("/Widget")), ("/FT", new PdfName("/Sig")), ("/T", new PdfString("signature")), ("/V", new PdfDictionary(document)))));
		string input = this.File("signed.pdf", signed), other = this.File("a.pdf", Pages("A", 1));

		Assert.True((await PdfEditor.ReadAsync(input, null, TestContext.Current.CancellationToken)).IsDigitallySigned);
		await this.Fails(PdfEditError.DigitallySigned, new PdfEdit().RotateAllPages(90), input);
		Assert.Equal(input, (await this.Fails(PdfEditError.DigitallySigned, new PdfEdit().AppendPages(input), other)).SourcePath);

		// Also a malformed one: a field that does not tell its kind, only on the page
		string odd = this.File("odd.pdf", Pages("A", 1, document =>
		{
			PdfDictionary field = New(document, ("/T", new PdfString("signature")), ("/V", new PdfDictionary(document) { Elements = { ["/ByteRange"] = new PdfArray(document) } }));
			document.Pages[0].Elements["/Annots"] = new PdfArray(document, New(document, ("/Subtype", new PdfName("/Widget")), ("/Parent", field.Reference!)).Reference!);
		}));
		await this.Fails(PdfEditError.DigitallySigned, new PdfEdit().RotateAllPages(90), odd);

		using var output = new MemoryStream();
		using var source = new MemoryStream(signed);
		PdfEditResult result = await PdfEditor.ApplyAsync(new PdfEdit().AppendPages(other), source, output, new() { AllowInvalidatingDigitalSignatures = true }, TestContext.Current.CancellationToken);
		Assert.Equal((PdfEditError.None, 2), (result.Error, result.PageCount));
		Assert.Equal((true, source.Length), (source.CanRead, source.Position));
		Assert.Equal("%PDF"u8.ToArray(), output.ToArray()[..4]);
	}

	/// <summary>
	/// Files with loops and wrong values are read and edited in a short time, without errors or with one told.
	/// </summary>
	/// <returns>The test.</returns>
	[Fact]
	public async Task HostileFile_DoesNoHarm()
	{
		string input = this.File("loop.pdf", Pages("A", 3, document =>
		{
			// A field that is its own kid twice, a structure and page numbers that go around, a rotation that is not one
			PdfDictionary field = New(document), element = New(document), labels = New(document);
			field.Elements["/T"] = new PdfString("loop");
			field.Elements["/Kids"] = new PdfArray(document, field.Reference!, field.Reference!);
			Signing.SigningDocuments.AddForm(document, field);
			element.Elements["/S"] = new PdfName("/P");
			element.Elements["/Pg"] = document.Pages[0].Reference!;
			element.Elements["/K"] = new PdfArray(document, element.Reference!, element.Reference!);
			document.Internals.Catalog.Elements["/StructTreeRoot"] = element.Reference!;
			labels.Elements["/Kids"] = new PdfArray(document, labels.Reference!, labels.Reference!);
			labels.Elements["/Nums"] = new PdfArray(document, new PdfInteger(-5), labels.Reference!, new PdfInteger(0), new PdfInteger(7), new PdfInteger(1));
			document.Internals.Catalog.Elements["/PageLabels"] = labels.Reference!;
			document.Pages[1].Elements["/Rotate"] = new PdfInteger(int.MaxValue);
		}));
		using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(20));

		await PdfEditor.ReadAsync(input, null, limit.Token);
		PdfEditResult result = await PdfEditor.ApplyAsync(new PdfEdit().DeletePages(1).RotateAllPages(90), input, this.Output, null, limit.Token);
		Assert.True(result.Succeeded, result.Exception?.ToString());
		Assert.Equal("A2 A3", Texts(this.Output));

		// A small file that would take minutes or gigabytes: metadata that go deep, a stream of many megabytes, a long name for
		// many fields and for the numbers of many pages
		string deep = "<r xmlns='a'>" + string.Concat(Enumerable.Range(0, 30_000).Select(i => $"<a xmlns:n{i}='{i}'>")) + string.Concat(Enumerable.Repeat("</a>", 30_000)) + "</r>";
		foreach (byte[] packet in new[] { Encoding.ASCII.GetBytes(deep), new byte[200_000_000] })
		{
			string large = this.File("large.pdf", Pages("A", 300, document =>
			{
				PdfDictionary metadata = New(document, ("/Type", new PdfName("/Metadata")), ("/Subtype", new PdfName("/XML"))), label = New(document, ("/S", new PdfName("/D")), ("/P", new PdfString(new string('p', 100_000))));
				metadata.CreateStream(packet);
				metadata.Stream!.Zip();
				PdfDictionary field = New(document, ("/T", new PdfString(new string('f', 200_000))));
				field.Elements["/Kids"] = new PdfArray(document, [.. Enumerable.Range(0, 20_000).Select(i => New(document, ("/T", new PdfString($"{i}"))).Reference!)]);
				Signing.SigningDocuments.AddForm(document, field);
				document.Internals.Catalog.Elements["/Metadata"] = metadata.Reference!;
				document.Internals.Catalog.Elements["/PageLabels"] = New(document, ("/Nums", new PdfArray(document, [.. Enumerable.Range(0, 300).SelectMany(i => new PdfItem[] { new PdfInteger(i), label.Reference! })])));
			}));

			await PdfEditor.ReadAsync(large, null, limit.Token);
			result = await PdfEditor.ApplyAsync(new PdfEdit().DeletePages(1).SetMetadata(new() { Title = "new" }), large, this.Output, null, limit.Token);
			Assert.True(result.Succeeded, result.Exception?.ToString());
			Assert.InRange(new FileInfo(this.Output).Length, 1, 5_000_000);
		}

		string wrong = this.File("wrong.pdf", "not a document"u8.ToArray());
		Assert.Equal(PdfEditError.Unreadable, (await PdfEditor.ReadAsync(wrong, null, limit.Token)).Error);
		await this.Fails(PdfEditError.Unreadable, new PdfEdit().RotateAllPages(90), wrong);
		Assert.Equal(PdfEditError.Failed, (await PdfEditor.ReadAsync(wrong + "missing", null, limit.Token)).Error);
	}

	/// <summary>
	/// Writes a file of a test.
	/// </summary>
	/// <param name="name">Its name.</param>
	/// <param name="bytes">What it holds.</param>
	/// <returns>Its path.</returns>
	private string File(string name, byte[] bytes)
	{
		string path = Path.Combine(this.folder, name);
		System.IO.File.WriteAllBytes(path, bytes);
		return path;
	}

	/// <summary>
	/// Edits a document, which must go well.
	/// </summary>
	/// <param name="edit">The edit.</param>
	/// <param name="input">The document.</param>
	/// <returns>How it went.</returns>
	private async Task<PdfEditResult> Apply(PdfEdit edit, string input)
	{
		PdfEditResult result = await PdfEditor.ApplyAsync(edit, input, this.Output, null, TestContext.Current.CancellationToken);
		Assert.True(result.Succeeded, $"{result.Error} {result.FieldName} {result.Exception}");
		return result;
	}

	/// <summary>
	/// Edits a document over itself, which must fail and leave it as it was.
	/// </summary>
	/// <param name="error">The error expected.</param>
	/// <param name="edit">The edit.</param>
	/// <param name="input">The document.</param>
	/// <param name="options">The options.</param>
	/// <returns>How it went.</returns>
	private async Task<PdfEditResult> Fails(PdfEditError error, PdfEdit edit, string input, PdfEditOptions? options = null)
	{
		byte[] before = await System.IO.File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken);
		int files = Directory.GetFiles(this.folder).Length;
		PdfEditResult result = await PdfEditor.ApplyAsync(edit, input, input, options, TestContext.Current.CancellationToken);
		Assert.True(error == result.Error, $"{result.Error} {result.Exception}");
		Assert.Equal(before, await System.IO.File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
		Assert.Equal(files, Directory.GetFiles(this.folder).Length);
		return result;
	}
}
