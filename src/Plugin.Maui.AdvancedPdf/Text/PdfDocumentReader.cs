// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentReader.cs
// Project:     Plugin.Maui.AdvancedPdf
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

namespace Plugin.Maui.AdvancedPdf.Text;

/// <summary>
/// What <see cref="PdfDocumentReader"/> read of a document: its pages, the language it declares and the text of its
/// first pages.
/// </summary>
/// <param name="PageCount">The number of pages.</param>
/// <param name="Language">The language the document declares in its catalog (<c>/Lang</c>, e.g. <c>it-IT</c>), or
/// <see langword="null"/> when it declares none.</param>
/// <param name="PageTexts">The text of the first pages read, in order (an empty text for a page without text or that cannot
/// be read).</param>
public sealed record PdfDocumentContent(int PageCount, string? Language, IReadOnlyList<string> PageTexts);

/// <summary>
/// Reads the text and the declared language of a PDF document without showing it, on every platform (PdfPig): for an app
/// that needs to know what a document says before changing it, e.g. the language of the texts to add next to a signature.
/// </summary>
public static class PdfDocumentReader
{
	/// <summary>
	/// Reads a document off the calling thread.
	/// </summary>
	/// <param name="path">The file of the document.</param>
	/// <param name="pages">How many pages to read the text of, from the first (0 for none).</param>
	/// <param name="password">The password of a protected document, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Stops the reading before it starts.</param>
	/// <returns>What was read, or <see langword="null"/> when the file is missing or is not a PDF document that can be
	/// read.</returns>
	/// <exception cref="ArgumentException">The path is empty.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The number of pages is negative.</exception>
	public static Task<PdfDocumentContent?> ReadAsync(string path, int pages = 1, string? password = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentOutOfRangeException.ThrowIfNegative(pages);
		return Task.Run(() => Read(path, pages, password), cancellationToken);
	}

	/// <summary>
	/// Reads a document on the calling thread.
	/// </summary>
	/// <param name="path">The file of the document.</param>
	/// <param name="pages">How many pages to read the text of.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <returns>What was read, or <see langword="null"/>.</returns>
	internal static PdfDocumentContent? Read(string path, int pages, string? password)
	{
		if (!File.Exists(path))
		{
			return null;
		}

		using var index = new PdfTextIndex(path, password);
		if (index.GetDocumentInfo() is not { } info)
		{
			return null;
		}

		(int pageCount, string? language) = info;

		var texts = new List<string>();
		for (int page = 0; page < Math.Min(pages, pageCount); page++)
		{
			texts.Add(index.GetPage(page)?.Text ?? string.Empty);
		}

		return new PdfDocumentContent(pageCount, language, texts);
	}
}
