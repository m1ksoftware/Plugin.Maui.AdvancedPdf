// --------------------------------------------------------------------------------------------------------------------
// File:        SigningDocuments.cs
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

using Plugin.Maui.AdvancedPdf.Signing;
using Plugin.Maui.AdvancedPdf.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Plugin.Maui.AdvancedPdf.Tests.Signing;

/// <summary>
/// The documents, the signatures and the checks of the tests of the signatures.
/// </summary>
internal static class SigningDocuments
{
	/// <summary>
	/// The font of the texts, registered once for all the tests.
	/// </summary>
	public const string Font = "OpenSans";

	/// <summary>
	/// A PNG of 4 × 2 black pixels.
	/// </summary>
	public static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAQAAAACCAYAAAB/qH1jAAAAEElEQVR4nGNgYGD4j4ZRBQB7pgf5fzpslgAAAABJRU5ErkJggg==");

	/// <summary>
	/// Registers the font of the tests.
	/// </summary>
	static SigningDocuments()
	{
		string path = Path.Combine(AppContext.BaseDirectory, "Fonts", "OpenSans-Regular.ttf");
		AdvancedPdfOptions.Use(new AdvancedPdfOptions().AddFont(Font, () => Task.FromResult<Stream>(File.OpenRead(path))));
	}

	/// <summary>
	/// Gives a signature of three strokes, 300 × 100 in the unit of the pad.
	/// </summary>
	/// <returns>The signature.</returns>
	public static PdfSignatureInk Strokes()
		=> PdfSignatureInk.FromStrokes(
			[
				[new(10, 90), new(60, 10), new(110, 90), new(160, 10)],
				[new(200, 50), new(290, 50)],
				[new(250, 80)],
			],
			4);

	/// <summary>
	/// Writes a document of one page.
	/// </summary>
	/// <param name="width">The width of the media box.</param>
	/// <param name="height">The height of the media box.</param>
	/// <param name="setup">Changes the document before it is written.</param>
	/// <returns>The bytes of the document.</returns>
	public static byte[] Document(double width = 595, double height = 842, Action<PdfDocument, PdfPage>? setup = null)
	{
		using var document = new PdfDocument();
		PdfPage page = document.AddPage();
		page.Width = PdfSharp.Drawing.XUnit.FromPoint(width);
		page.Height = PdfSharp.Drawing.XUnit.FromPoint(height);
		setup?.Invoke(document, page);
		using var stream = new MemoryStream();
		document.Save(stream, false);
		return stream.ToArray();
	}

	/// <summary>
	/// Adds an annotation (or a field merged with its widget) to a page.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="page">The page.</param>
	/// <param name="entries">The entries of the annotation, besides <c>/Type</c>.</param>
	/// <returns>The annotation.</returns>
	public static PdfDictionary AddAnnotation(PdfDocument document, PdfPage page, params (string Key, PdfItem Value)[] entries)
	{
		var annotation = new PdfDictionary(document);
		annotation.Elements["/Type"] = new PdfName("/Annot");
		foreach ((string key, PdfItem value) in entries)
		{
			annotation.Elements[key] = value;
		}

		document.Internals.AddObject(annotation);
		PdfArray annotations = page.Elements.GetArray("/Annots") ?? new PdfArray(document);
		annotations.Elements.Add(annotation.Reference!);
		page.Elements["/Annots"] = annotations;
		return annotation;
	}

	/// <summary>
	/// Adds the form of a document with its fields at the root.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="fields">The fields at the root.</param>
	public static void AddForm(PdfDocument document, params PdfDictionary[] fields)
	{
		var form = new PdfDictionary(document);
		form.Elements["/Fields"] = new PdfArray(document, [.. fields.Select(f => (PdfItem)f.Reference!)]);
		form.Elements["/SigFlags"] = new PdfInteger(1);
		document.Internals.Catalog.Elements["/AcroForm"] = form;
	}

	/// <summary>
	/// Signs a document.
	/// </summary>
	/// <param name="input">The document.</param>
	/// <param name="request">The request.</param>
	/// <returns>How it went and the signed document (empty when not signed).</returns>
	public static async Task<(PdfSignResult Result, byte[] Output)> Sign(byte[] input, PdfSignRequest request)
	{
		using var output = new MemoryStream();
		PdfSignResult result = await PdfSigner.SignAsync(request, new MemoryStream(input), output, TestContext.Current.CancellationToken);
		return (result, output.ToArray());
	}

	/// <summary>
	/// Reads the text of a page as it is seen, with the area of each letter.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="page">The page, from 1.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <returns>The text.</returns>
	public static PdfPageText TextOf(byte[] document, int page, string? password = null)
	{
		string path = Path.Combine(Path.GetTempPath(), $"advanced-pdf-signed-{Guid.NewGuid():N}.pdf");
		File.WriteAllBytes(path, document);
		try
		{
			using var index = new PdfTextIndex(path, password);
			return index.GetPage(page - 1)!;
		}
		finally
		{
			File.Delete(path);
		}
	}
}
