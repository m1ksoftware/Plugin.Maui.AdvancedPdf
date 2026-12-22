// --------------------------------------------------------------------------------------------------------------------
// File:        AndroidPdfText.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-22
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

using Plugin.Maui.AdvancedPdf.Text;

namespace Plugin.Maui.AdvancedPdf.Platforms.Android;

/// <summary>
/// Android: the text of the document shown, for the search, the links, the selection and the outline. It is read by
/// PdfPig on every version; on Android 15+ the engine of the system takes over the search and the links of the
/// documents PdfPig does not read (larger than <see cref="AdvancedPdfOptions.MaxTextFileSize"/>, or that it cannot
/// parse). The selection and the outline need PdfPig: the engine gives no rectangle for each character and no outline.
/// </summary>
internal sealed class AndroidPdfText : IDisposable
{
	/// <summary>
	/// PdfPig has not been asked yet whether it reads the document.
	/// </summary>
	private const int Unknown = 0;

	/// <summary>
	/// PdfPig reads the document.
	/// </summary>
	private const int Readable = 1;

	/// <summary>
	/// PdfPig does not read the document (or it is too large for it).
	/// </summary>
	private const int Unreadable = 2;

	/// <summary>
	/// The text read by PdfPig, or <see langword="null"/> for a file larger than the limit.
	/// </summary>
	private readonly PdfTextIndex? index;

	/// <summary>
	/// The document, closed by its owner.
	/// </summary>
	private readonly AndroidPdfDocument document;

	/// <summary>
	/// Whether PdfPig reads the document: <see cref="Unknown"/>, <see cref="Readable"/> or <see cref="Unreadable"/>.
	/// </summary>
	private int pdfPig;

	/// <summary>
	/// Initializes a new instance of the <see cref="AndroidPdfText"/> class.
	/// </summary>
	/// <param name="document">The document (not closed by this text).</param>
	/// <param name="maxTextFileSize">The largest file PdfPig reads.</param>
	public AndroidPdfText(AndroidPdfDocument document, long maxTextFileSize)
	{
		ArgumentNullException.ThrowIfNull(document);
		this.document = document;
		long size = new FileInfo(document.TextPath).Length;
		if (size <= maxTextFileSize)
		{
			this.index = new PdfTextIndex(document.TextPath, document.TextPassword);
		}
		else
		{
			this.pdfPig = Unreadable;
		}
	}

	/// <summary>
	/// Gets a value indicating whether the document may have links: read by PdfPig, or by the engine of the system.
	/// </summary>
	public bool HasLinks => this.index != null || this.document.HasNativeText;

	/// <summary>
	/// Searches a text in all the pages, off the calling thread.
	/// </summary>
	/// <param name="query">The text.</param>
	/// <param name="cancellationToken">Stops the search (a new one, the document closed).</param>
	/// <returns>The texts found, page after page.</returns>
	public Task<List<PdfTextMatch>> SearchAsync(string query, CancellationToken cancellationToken)
		=> Task.Run(
			async () =>
			{
				if (this.UsePdfPig())
				{
					return await this.index!.SearchAsync(query, this.document.PageCount, cancellationToken).ConfigureAwait(false);
				}

				return this.document.HasNativeText ? this.SearchNative(query, cancellationToken) : [];
			},
			cancellationToken);

	/// <summary>
	/// Reads the links of a page (blocking: call it off the main thread).
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The links; none when the document has no text.</returns>
	public IReadOnlyList<PdfLink> GetLinks(int page)
	{
		if (this.UsePdfPig())
		{
			return this.index!.GetLinks(page);
		}

		if (!this.document.HasNativeText)
		{
			return [];
		}

		try
		{
			return this.document.ReadLinksNative(page) ?? [];
		}
		catch (Java.Lang.Exception)
		{
			// A page the engine cannot read: no links
			return [];
		}
	}

	/// <summary>
	/// Reads the text of a page, for the selection (blocking: call it off the main thread).
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The text, or <see langword="null"/> when PdfPig does not read the document.</returns>
	public PdfPageText? GetPage(int page) => this.UsePdfPig() ? this.index!.GetPage(page) : null;

	/// <summary>
	/// Reads the outline of the document (blocking: call it off the main thread).
	/// </summary>
	/// <returns>The entries; none when PdfPig does not read the document.</returns>
	public IReadOnlyList<PdfOutlineItem> GetOutline() => this.UsePdfPig() ? this.index!.GetOutline() : [];

	/// <summary>
	/// Closes the text read by PdfPig (after the reading in progress); the document stays open.
	/// </summary>
	public void Dispose() => this.index?.Dispose();

	/// <summary>
	/// Tells whether PdfPig reads the document, asking it the first time (blocking: PdfPig opens the file).
	/// </summary>
	/// <returns><see langword="true"/> to read the text with PdfPig.</returns>
	private bool UsePdfPig()
	{
		int state = Volatile.Read(ref this.pdfPig);
		if (state == Unknown)
		{
			// Two threads asking at once get the same answer: the index opens the document once, under its lock
			state = this.index!.CanRead() ? Readable : Unreadable;
			Volatile.Write(ref this.pdfPig, state);
		}

		return state == Readable;
	}

	/// <summary>
	/// Searches a text with the engine of the system, page after page.
	/// </summary>
	/// <param name="query">The text.</param>
	/// <param name="cancellationToken">Stops the search.</param>
	/// <returns>The texts found.</returns>
	private List<PdfTextMatch> SearchNative(string query, CancellationToken cancellationToken)
	{
		var matches = new List<PdfTextMatch>();

		// The spaces made one, as the search of PdfPig does; case and accents are left to the engine
		string prepared = string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
		if (prepared.Length == 0)
		{
			return matches;
		}

		for (int page = 0; page < this.document.PageCount; page++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				if (this.document.SearchNative(page, prepared) is { } found)
				{
					matches.AddRange(found);
				}
			}
			catch (Java.Lang.Exception)
			{
				// A page the engine cannot read: nothing found there
			}
		}

		return matches;
	}
}
