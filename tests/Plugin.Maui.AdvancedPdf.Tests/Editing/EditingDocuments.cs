// --------------------------------------------------------------------------------------------------------------------
// File:        EditingDocuments.cs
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
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.Forms;
using PdfSharp.Pdf.IO;

namespace Plugin.Maui.AdvancedPdf.Tests.Editing;

/// <summary>
/// The documents and the checks of the tests of the editing.
/// </summary>
internal static class EditingDocuments
{
	/// <summary>
	/// Writes a document whose pages say their name (<c>A1</c>, <c>A2</c>…), each one with an entry of the outline and a link to
	/// the next one.
	/// </summary>
	/// <param name="name">The name of the document.</param>
	/// <param name="pages">How many pages.</param>
	/// <param name="setup">Changes the document before it is written.</param>
	/// <returns>The bytes of the document.</returns>
	public static byte[] Pages(string name, int pages, Action<PdfDocument>? setup = null)
	{
		using var document = new PdfDocument();
		document.Info.Title = name;
		for (int i = 1; i <= pages; i++)
		{
			PdfPage page = document.AddPage();
			page.Width = XUnit.FromPoint(400);
			page.Height = XUnit.FromPoint(600);
			Write(document, page, $"{name}{i}");
			document.Outlines.Add($"{name}{i} entry", page);
		}

		for (int i = 1; i <= pages; i++)
		{
			document.Pages[i - 1].AddDocumentLink(new PdfRectangle(new XRect(10, 10, 50, 50)), (i % pages) + 1);
		}

		setup?.Invoke(document);
		return Save(document);
	}

	/// <summary>
	/// Writes a document with a form: a field of each kind on the first page, and the first one again on the second.
	/// </summary>
	/// <param name="setup">Changes the document before it is written.</param>
	/// <returns>The bytes of the document.</returns>
	public static byte[] Form(Action<PdfDocument, PdfForm>? setup = null)
		=> Pages("F", 2, document =>
		{
			PdfForm form = document.Catalog.GetOrCreateAcroForm();
			PdfPage page = document.Pages[0];
			var style = new PdfFormFieldStyle { FontSize = 12, BorderColor = XColors.Black, BorderWidth = 1, ToolTip = "Your name" };
			form.AddTextField("name", page, new XRect(50, 50, 200, 20), style);
			style.ToolTip = string.Empty;
			form.AddTextField("notes", page, new XRect(50, 80, 200, 60), style).IsMultiLine = true;
			form.AddCheckBox("agree", page, new XRect(50, 150, 15, 15), style);
			form.AddRadioButtonGroup("color", page, [("red", new XRect(50, 180, 15, 15)), ("blue", new XRect(80, 180, 15, 15))], style);
			form.AddComboBox("country", page, new XRect(50, 210, 100, 20), ["Italy", "France"], style);
			form.AddListBox("languages", page, new XRect(50, 240, 100, 60), ["it", "fr", "de"], style);
			form.AddTextField("second", document.Pages[1], new XRect(50, 50, 200, 20), style);
			setup?.Invoke(document, form);
		});

	/// <summary>
	/// Makes an object of a document.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="entries">What it holds.</param>
	/// <returns>The object.</returns>
	public static PdfDictionary New(PdfDocument document, params (string Key, PdfItem Value)[] entries)
	{
		var dictionary = new PdfDictionary(document);
		foreach ((string key, PdfItem value) in entries)
		{
			dictionary.Elements[key] = value;
		}

		document.Internals.AddObject(dictionary);
		return dictionary;
	}

	/// <summary>
	/// Writes a document to bytes.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The bytes.</returns>
	public static byte[] Save(PdfDocument document)
	{
		using var stream = new MemoryStream();
		document.Save(stream, false);
		return stream.ToArray();
	}

	/// <summary>
	/// Writes a text as the content of a page.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="page">The page.</param>
	/// <param name="text">The text.</param>
	public static void Write(PdfDocument document, PdfPage page, string text)
	{
		var font = new PdfDictionary(document);
		font.Elements["/Type"] = new PdfName("/Font");
		font.Elements["/Subtype"] = new PdfName("/Type1");
		font.Elements["/BaseFont"] = new PdfName("/Helvetica");
		var fonts = new PdfDictionary(document);
		fonts.Elements["/F"] = font;
		page.Resources.Elements["/Font"] = fonts;
		var content = new PdfDictionary(document);
		content.CreateStream(Encoding.ASCII.GetBytes($"BT /F 20 Tf 100 400 Td ({text}) Tj ET"));
		document.Internals.AddObject(content);
		page.Elements["/Contents"] = content.Reference!;
	}

	/// <summary>
	/// Gives the texts of the pages.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <returns>The texts, one for each page, separated by spaces.</returns>
	public static string Texts(string path, string? password = null)
	{
		using var document = UglyToad.PdfPig.PdfDocument.Open(path, new UglyToad.PdfPig.ParsingOptions { Password = password ?? string.Empty });
		return string.Join(' ', document.GetPages().Select(page => page.Text.Trim()));
	}

	/// <summary>
	/// Gives everything a file holds, with the streams decoded: to look for what must not be there.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <returns>The objects.</returns>
	public static string Everything(string path)
	{
		using PdfDocument document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
		var all = new StringBuilder();
		foreach (PdfObject item in document.Internals.GetAllObjects())
		{
			all.AppendLine(item.ToString());
			if (item is PdfDictionary { Stream: { } stream })
			{
				all.AppendLine(Encoding.Latin1.GetString(stream.UnfilteredValue));
			}
		}

		// The texts written as UTF-16 are read too
		return Regex.Replace(all.ToString(), "<FEFF([0-9A-F]*)>", text => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(text.Groups[1].Value)), RegexOptions.IgnoreCase);
	}

	/// <summary>
	/// Gives the outline: the titles, with the page each one leads to, and the ones under it in brackets.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <returns>The outline.</returns>
	public static string Outline(string path)
	{
		using PdfDocument document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
		return document.Internals.Catalog.Elements.ContainsKey("/Outlines") ? Entries(document.Outlines) : string.Empty;

		string Entries(PdfOutlineCollection entries) => string.Join(", ", entries.Select(entry =>
			$"{entry.Title}>{(entry.DestinationPage is { } page ? PageOf(document, page.Reference) : 0)}{(entry.HasChildren ? $" [{Entries(entry.Outlines)}]" : string.Empty)}"));
	}

	/// <summary>
	/// Gives the page each link of the document leads to, page by page; 0 for the ones that lead nowhere.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <returns>The pages.</returns>
	public static int[] Links(string path)
	{
		using PdfDocument document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
		return [.. document.Pages.Cast<PdfPage>()
			.SelectMany(page => page.Elements.GetArray("/Annots")?.Elements.Select(item => (PdfDictionary)((item as PdfReference)?.Value ?? item)) ?? [])
			.Where(annotation => annotation.Elements.GetName("/Subtype") == "/Link")
			.Select(link => PageOf(document, link.Elements.GetArray("/Dest")?.Elements[0] as PdfReference))];
	}

	/// <summary>
	/// Gives the number of a page.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="page">The page.</param>
	/// <returns>The page, from 1; 0 when it is not of the document.</returns>
	private static int PageOf(PdfDocument document, PdfReference? page)
		=> page == null ? 0 : document.Pages.Cast<PdfPage>().ToList().FindIndex(other => other.Reference!.ObjectID == page.ObjectID) + 1;
}
