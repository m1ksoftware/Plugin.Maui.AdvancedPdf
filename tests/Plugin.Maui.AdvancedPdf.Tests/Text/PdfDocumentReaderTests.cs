// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentReaderTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
// Created:     2026-12-12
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
using Plugin.Maui.AdvancedPdf.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Plugin.Maui.AdvancedPdf.Tests.Text;

/// <summary>
/// Tests of <see cref="PdfDocumentReader"/>: pages, declared language and text of the first pages.
/// </summary>
public sealed class PdfDocumentReaderTests
{
	/// <summary>
	/// A document that declares its language: the language, the number of pages and the text of the first page only.
	/// </summary>
	/// <returns>A task.</returns>
	[Fact]
	public async Task Read_LanguageAndFirstPage()
	{
		string path = WriteDocument(language: "it-IT", encrypt: false);

		PdfDocumentContent content = (await PdfDocumentReader.ReadAsync(path, cancellationToken: TestContext.Current.CancellationToken))!;

		Assert.Equal((3, "it-IT"), (content.PageCount, content.Language));
		string text = Assert.Single(content.PageTexts);
		Assert.Contains("Rapportino di intervento", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// A document without a declared language, all its pages asked (more than it has) or none.
	/// </summary>
	/// <returns>A task.</returns>
	[Fact]
	public async Task Read_NoLanguage_PagesAsked()
	{
		string path = WriteDocument(language: null, encrypt: false);

		PdfDocumentContent all = (await PdfDocumentReader.ReadAsync(path, pages: 10, cancellationToken: TestContext.Current.CancellationToken))!;
		PdfDocumentContent none = (await PdfDocumentReader.ReadAsync(path, pages: 0, cancellationToken: TestContext.Current.CancellationToken))!;

		Assert.Null(all.Language);
		Assert.Equal(3, all.PageTexts.Count);
		Assert.Contains("pagina 3", all.PageTexts[2], StringComparison.Ordinal);
		Assert.Empty(none.PageTexts);
	}

	/// <summary>
	/// A protected document is read with its password (its declared language may come encrypted: then it is not
	/// given, never a garbled text); without the password it cannot be read.
	/// </summary>
	/// <returns>A task.</returns>
	[Fact]
	public async Task Read_Protected()
	{
		string path = WriteDocument(language: "en-GB", encrypt: true);

		PdfDocumentContent? withPassword = await PdfDocumentReader.ReadAsync(path, password: "segreta", cancellationToken: TestContext.Current.CancellationToken);
		PdfDocumentContent? without = await PdfDocumentReader.ReadAsync(path, cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(withPassword);
		Assert.Contains("Rapportino di intervento", withPassword.PageTexts[0], StringComparison.Ordinal);
		Assert.True(withPassword.Language is null or "en-GB", withPassword.Language);
		Assert.Null(without);
	}

	/// <summary>
	/// A missing file and a file that is not a PDF document give nothing; wrong arguments throw.
	/// </summary>
	/// <returns>A task.</returns>
	[Fact]
	public async Task Read_NotADocument()
	{
		string text = Path.Combine(Path.GetTempPath(), $"advanced-pdf-reader-{Guid.NewGuid():N}.pdf");
		await File.WriteAllTextAsync(text, "not a pdf", TestContext.Current.CancellationToken);

		Assert.Null(await PdfDocumentReader.ReadAsync(text, cancellationToken: TestContext.Current.CancellationToken));
		Assert.Null(await PdfDocumentReader.ReadAsync(text + ".missing", cancellationToken: TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<ArgumentException>(() => PdfDocumentReader.ReadAsync(" ", cancellationToken: TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => PdfDocumentReader.ReadAsync(text, -1, cancellationToken: TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Writes a document of 3 pages with a text on each, its language declared or not, protected or not.
	/// </summary>
	/// <param name="language">The language to declare, or <see langword="null"/>.</param>
	/// <param name="encrypt">Whether protected with the password "segreta".</param>
	/// <returns>The file.</returns>
	private static string WriteDocument(string? language, bool encrypt)
	{
		using var builder = new PdfDocumentBuilder();
		PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);
		for (int number = 1; number <= 3; number++)
		{
			PdfPageBuilder page = builder.AddPage(PageSize.A4);
			page.AddText(number == 1 ? "Rapportino di intervento" : $"pagina {number}", 14, new PdfPoint(50, 700), font);
		}

		byte[] bytes = builder.Build();
		string path = Path.Combine(Path.GetTempPath(), $"advanced-pdf-reader-{Guid.NewGuid():N}.pdf");
		using var document = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Modify);
		if (language != null)
		{
			document.Internals.Catalog.Elements["/Lang"] = new PdfString(language);
		}

		if (encrypt)
		{
			document.SecurityHandler.SetEncryption(PdfDefaultEncryption.V5);
			document.SecuritySettings.UserPassword = "segreta";
			document.SecuritySettings.OwnerPassword = "proprietario";
		}

		document.Save(path);
		return path;
	}
}
