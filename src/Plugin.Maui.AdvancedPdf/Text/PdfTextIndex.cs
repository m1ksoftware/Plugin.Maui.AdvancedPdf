// --------------------------------------------------------------------------------------------------------------------
// File:        PdfTextIndex.cs
// Project:     Plugin.Maui.AdvancedPdf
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
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Outline;
using UglyToad.PdfPig.Content;
using PdfPigPage = UglyToad.PdfPig.Content.Page;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Tokens;

namespace Plugin.Maui.AdvancedPdf.Text;

/// <summary>
/// The text of a document read by PdfPig (Apache 2.0), for the engines without text of their own (Android): the
/// document opened the first time a page is asked, each page read once and kept.
/// Thread safe: PdfPig is used by one thread at a time.
/// </summary>
internal sealed class PdfTextIndex : IDisposable
{
	/// <summary>
	/// The lock of the document.
	/// </summary>
	private readonly object gate = new();

	/// <summary>
	/// The file of the document.
	/// </summary>
	private readonly string path;

	/// <summary>
	/// The password of the document, or <see langword="null"/>.
	/// </summary>
	private readonly string? password;

	/// <summary>
	/// The text of each page read.
	/// </summary>
	private readonly Dictionary<int, PdfPageText> pages = [];

	/// <summary>
	/// The links of each page read.
	/// </summary>
	private readonly Dictionary<int, IReadOnlyList<PdfLink>> links = [];

	/// <summary>
	/// The document, open after the first page asked.
	/// </summary>
	private PdfDocument? document;

	/// <summary>
	/// Whether PdfPig could not open the document: it is not read again for every page.
	/// </summary>
	private bool unreadable;

	/// <summary>
	/// Whether the index is closed.
	/// </summary>
	private bool closed;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfTextIndex"/> class.
	/// </summary>
	/// <param name="path">The file of the document.</param>
	/// <param name="password">The password of the document, or <see langword="null"/>.</param>
	public PdfTextIndex(string path, string? password)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		this.path = path;
		this.password = password;
	}

	/// <summary>
	/// Tells whether PdfPig reads the document, opening it the first time.
	/// </summary>
	/// <returns><see langword="false"/> when the document cannot be read (or the index is closed).</returns>
	public bool CanRead()
	{
		lock (this.gate)
		{
			if (this.closed)
			{
				return false;
			}

			try
			{
				this.Document();
				return true;
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				return false;
			}
		}
	}

	/// <summary>
	/// Reads the text of a page.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The text, or <see langword="null"/> when the document cannot be read (or the index is closed).</returns>
	public PdfPageText? GetPage(int page)
	{
		lock (this.gate)
		{
			if (this.closed)
			{
				return null;
			}

			if (this.pages.TryGetValue(page, out PdfPageText? text))
			{
				return text;
			}

			try
			{
				PdfDocument document = this.Document();
				if (page < 0 || page >= document.NumberOfPages)
				{
					return null;
				}

				text = Extract(document.GetPage(page + 1), page);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// A page (or a document) PdfPig cannot read: no text for it
				text = new PdfPageText(page, string.Empty, []);
			}

			this.pages[page] = text;
			return text;
		}
	}

	/// <summary>
	/// Reads the links of a page: to a page of the document, or to a web address.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The links; none when the document cannot be read.</returns>
	public IReadOnlyList<PdfLink> GetLinks(int page)
	{
		lock (this.gate)
		{
			if (this.closed)
			{
				return [];
			}

			if (this.links.TryGetValue(page, out IReadOnlyList<PdfLink>? read))
			{
				return read;
			}

			try
			{
				PdfDocument document = this.Document();
				read = page >= 0 && page < document.NumberOfPages ? ExtractLinks(document.GetPage(page + 1), page) : [];
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				read = [];
			}

			this.links[page] = read;
			return read;
		}
	}

	/// <summary>
	/// Reads the outline of the document (its bookmarks).
	/// </summary>
	/// <returns>The entries of the first level; none when the document has none or cannot be read.</returns>
	public IReadOnlyList<PdfOutlineItem> GetOutline()
	{
		lock (this.gate)
		{
			if (this.closed)
			{
				return [];
			}

			try
			{
				return this.Document().TryGetBookmarks(out Bookmarks? bookmarks) && bookmarks != null
					? [.. bookmarks.Roots.Select(Outline)]
					: [];
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				return [];
			}
		}
	}

	/// <summary>
	/// Reads the number of pages and the language the document declares (the <c>/Lang</c> entry of its catalog).
	/// </summary>
	/// <returns>The pages and the language (<see langword="null"/> when not declared), or <see langword="null"/> when the
	/// document cannot be read (or the index is closed).</returns>
	public (int PageCount, string? Language)? GetDocumentInfo()
	{
		lock (this.gate)
		{
			if (this.closed)
			{
				return null;
			}

			try
			{
				PdfDocument document = this.Document();
				string? language = document.Structure.Catalog.CatalogDictionary.TryGet(NameToken.Lang, out IToken? token)
					? token switch
					{
						StringToken text => text.Data,
						HexToken hex => hex.Data,
						NameToken name => name.Data,
						_ => null,
					}
					: null;
				// Only a language tag (e.g. "it-IT"): the strings of a protected document may come still encrypted
				language = language?.Trim();
				return (document.NumberOfPages, language != null && IsLanguageTag(language) ? language : null);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// A document PdfPig cannot read
				return null;
			}
		}
	}

	/// <summary>
	/// Searches a text in all the pages, off the calling thread.
	/// </summary>
	/// <param name="query">The text.</param>
	/// <param name="pageCount">The pages of the document.</param>
	/// <param name="cancellationToken">Stops the search (a new one, the document closed).</param>
	/// <returns>The texts found, page after page.</returns>
	public Task<List<PdfTextMatch>> SearchAsync(string query, int pageCount, CancellationToken cancellationToken)
		=> Task.Run(
			() =>
			{
				var matches = new List<PdfTextMatch>();
				string prepared = PdfTextSearch.PrepareQuery(query);
				if (prepared.Length == 0)
				{
					return matches;
				}

				for (int page = 0; page < pageCount; page++)
				{
					cancellationToken.ThrowIfCancellationRequested();
					if (this.GetPage(page) is { } text)
					{
						matches.AddRange(PdfTextSearch.Find(text, prepared));
					}
				}

				return matches;
			},
			cancellationToken);

	/// <summary>
	/// Closes the document (after the reading in progress).
	/// </summary>
	public void Dispose()
	{
		lock (this.gate)
		{
			this.closed = true;
			this.document?.Dispose();
			this.document = null;
			this.pages.Clear();
		}
	}

	/// <summary>
	/// Reads the text of a page of PdfPig, in the coordinates of the page as drawn: the letters in the order of the
	/// content, a new word at a space or where a letter does not follow the baseline of the one before it (any direction,
	/// so also the text of rotated pages, which the word extractor of PdfPig splits letter by letter).
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="index">The page, from 0.</param>
	/// <returns>The text.</returns>
	internal static PdfPageText Extract(PdfPigPage page, int index)
	{
		// PdfPig gives the letters already from the bottom left corner of the crop box, and on a rotated page already
		// rotated (its width and height swapped): only the vertical axis is turned
		PdfPageSpace space = new(0, 0, page.Width, page.Height, 0);
		var words = new List<IReadOnlyList<(string Value, PdfRect Bounds)>>();
		List<(string Value, PdfRect Bounds)>? word = null;
		Letter? previous = null;
		foreach (Letter letter in page.Letters)
		{
			if (string.IsNullOrWhiteSpace(letter.Value))
			{
				word = null;
				previous = null;
				continue;
			}

			if (word == null || previous == null || !Follows(previous, letter))
			{
				word = [];
				words.Add(word);
			}

			// The loose box: the same height for all the letters of a font, as a line
			PdfRectangle box = letter.GlyphRectangleLoose;
			word.Add((letter.Value, space.ToDisplay(box.Left, box.Bottom, box.Right, box.Top)));
			previous = letter;
		}

		return PdfPageText.FromWords(index, words);
	}

	/// <summary>
	/// Reads the links of a page of PdfPig, in the coordinates of the page as drawn.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="index">The page, from 0.</param>
	/// <returns>The links to a page of the document (from 0) or to a web address.</returns>
	internal static IReadOnlyList<PdfLink> ExtractLinks(PdfPigPage page, int index)
	{
		// As the letters: from the crop box, and already rotated
		PdfPageSpace space = new(0, 0, page.Width, page.Height, 0);
		var links = new List<PdfLink>();
		foreach (Annotation annotation in page.GetAnnotations())
		{
			if (annotation.Type != AnnotationType.Link)
			{
				continue;
			}

			PdfRectangle box = annotation.Rectangle;
			PdfRect bounds = space.ToDisplay(box.Left, box.Bottom, box.Right, box.Top);
			switch (annotation.Action)
			{
				case UriAction uri when Uri.TryCreate(uri.Uri, UriKind.Absolute, out Uri? address):
					links.Add(new(index, bounds, -1, address));
					break;
				case GoToAction goTo when goTo.Destination != null:
					links.Add(new(index, bounds, goTo.Destination.PageNumber - 1, null));
					break;
			}
		}

		return links;
	}

	/// <summary>
	/// Converts an entry of the outline of PdfPig.
	/// </summary>
	/// <param name="node">The entry.</param>
	/// <returns>The entry, with the ones under it.</returns>
	private static PdfOutlineItem Outline(BookmarkNode node)
	{
		int page = node is DocumentBookmarkNode document ? document.PageNumber : 0;
		Uri? uri = node is UriBookmarkNode web && Uri.TryCreate(web.Uri, UriKind.Absolute, out Uri? address) ? address : null;
		return new PdfOutlineItem(node.Title, page, uri, [.. node.Children.Select(Outline)]);
	}

	/// <summary>
	/// Tells whether a text is a language tag as PDF documents declare it (BCP 47: letters, digits and hyphens, e.g.
	/// <c>it</c>, <c>it-IT</c>, <c>en-GB</c>).
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> for a language tag.</returns>
	private static bool IsLanguageTag(string text)
	{
		string[] parts = text.Split('-');
		if (text.Length > 35 || parts[0].Length is < 2 or > 8 || !parts[0].All(char.IsAsciiLetter))
		{
			return false;
		}

		return parts.Skip(1).All(part => part.Length is >= 1 and <= 8 && part.All(char.IsAsciiLetterOrDigit));
	}

	/// <summary>
	/// Opens the document the first time (under the lock).
	/// </summary>
	/// <returns>The document.</returns>
	private PdfDocument Document()
	{
		if (this.document != null)
		{
			return this.document;
		}

		if (this.unreadable)
		{
			throw new InvalidOperationException("PdfPig cannot read the document.");
		}

		try
		{
			return this.document = PdfDocument.Open(this.path, new ParsingOptions
			{
				UseLenientParsing = true,
				SkipMissingFonts = true,
				Passwords = this.password == null ? [string.Empty] : [string.Empty, this.password],
			});
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A file the engine of the system shows and PdfPig does not: no text, without reading it again
			this.unreadable = true;
			throw;
		}
	}

	/// <summary>
	/// Tells whether a letter continues the word of the one before it: it starts where the other ends on the baseline,
	/// within a quarter of the size of the font.
	/// </summary>
	/// <param name="previous">The letter before.</param>
	/// <param name="letter">The letter.</param>
	/// <returns><see langword="true"/> when in the same word.</returns>
	private static bool Follows(Letter previous, Letter letter)
	{
		double gap = Math.Sqrt(Math.Pow(letter.StartBaseLine.X - previous.EndBaseLine.X, 2) + Math.Pow(letter.StartBaseLine.Y - previous.EndBaseLine.Y, 2));
		double size = Math.Max(Math.Max(letter.PointSize, previous.PointSize), 1);
		return gap <= size / 4;
	}
}
