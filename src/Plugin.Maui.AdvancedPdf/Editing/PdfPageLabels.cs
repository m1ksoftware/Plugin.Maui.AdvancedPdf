// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPageLabels.cs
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

using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using Plugin.Maui.AdvancedPdf.Annotations;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// The numbers of the pages as a document writes them (<c>/PageLabels</c>: i, ii, iii, 1, 2…): ranges of pages, by index, that
/// must follow their pages when these are deleted, moved or inserted.
/// </summary>
internal sealed class PdfPageLabels
{
	/// <summary>
	/// The deepest tree of ranges read.
	/// </summary>
	private const int MaxDepth = 32;

	/// <summary>
	/// The longest text before the numbers that is written: it is written again for each range.
	/// </summary>
	private const int MaxPrefix = 250;

	/// <summary>
	/// The document.
	/// </summary>
	private readonly PdfDocument document;

	/// <summary>
	/// The pages when the document was opened.
	/// </summary>
	private readonly List<PdfPage> pages = [];

	/// <summary>
	/// The range of each of those pages.
	/// </summary>
	private readonly Dictionary<PdfPage, Range> ranges = new(ReferenceEqualityComparer.Instance);

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfPageLabels"/> class, with the numbers the document has.
	/// </summary>
	/// <param name="document">The document.</param>
	public PdfPageLabels(PdfDocument document)
	{
		this.document = document;
		var starts = new SortedDictionary<int, Range>();
		Read(document.Internals.Catalog.Elements["/PageLabels"], document.PageCount, starts, new(ReferenceEqualityComparer.Instance), 0);
		if (starts.Count == 0)
		{
			return;
		}

		Range? range = null;
		for (int i = 0; i < document.PageCount; i++)
		{
			range = starts.GetValueOrDefault(i, range!);
			PdfPage page = document.Pages[i];
			this.pages.Add(page);
			if (range != null)
			{
				this.ranges[page] = range;
			}
		}
	}

	/// <summary>
	/// Writes the ranges for the pages as they are now: each one goes on where it was left, and a new page takes the numbers
	/// of the one before it.
	/// </summary>
	public void Update()
	{
		List<PdfPage> now = [.. this.document.Pages.Cast<PdfPage>()];
		if (this.pages.Count == 0 || now.SequenceEqual(this.pages))
		{
			return;
		}

		var next = new Dictionary<Range, int>();
		var prefixes = new Dictionary<PdfDictionary, string>(ReferenceEqualityComparer.Instance);
		var numbers = new PdfArray(this.document);
		Range? current = null;
		Range? last = now.Select(page => this.ranges.GetValueOrDefault(page)).FirstOrDefault(range => range != null);
		for (int i = 0; i < now.Count; i++)
		{
			Range? range = last = this.ranges.GetValueOrDefault(now[i], last!);
			if (range == null)
			{
				break;
			}

			if (!next.TryGetValue(range, out int number))
			{
				number = (int)Math.Clamp(PdfAnnotationReader.Number(range.Values.Elements["/St"], 1), 1, int.MaxValue / 2);
			}

			next[range] = number + 1;
			if (ReferenceEquals(range, current))
			{
				continue;
			}

			current = range;
			var entry = new PdfDictionary(this.document);
			if (PdfAnnotationReader.NameOf(range.Values.Elements["/S"]) is { Length: > 1 } style)
			{
				entry.Elements["/S"] = new PdfName(style);
			}

			if (!prefixes.TryGetValue(range.Values, out string? prefix))
			{
				prefix = PdfAnnotationReader.TextOf(range.Values.Elements["/P"]);
				prefixes[range.Values] = prefix = prefix.Length > MaxPrefix ? prefix[..MaxPrefix] : prefix;
			}

			if (prefix.Length > 0)
			{
				entry.Elements["/P"] = new PdfString(prefix, PdfStringEncoding.Unicode);
			}

			entry.Elements["/St"] = new PdfInteger(number);
			numbers.Elements.Add(new PdfInteger(i));
			numbers.Elements.Add(entry);
		}

		var labels = new PdfDictionary(this.document);
		labels.Elements["/Nums"] = numbers;
		this.document.Internals.Catalog.Elements["/PageLabels"] = labels;
	}

	/// <summary>
	/// Reads the ranges of a tree.
	/// </summary>
	/// <param name="item">The tree, or a part of it.</param>
	/// <param name="count">The pages of the document.</param>
	/// <param name="starts">Receives the ranges, by the index of their first page.</param>
	/// <param name="known">The parts already read: a malformed file may have a loop.</param>
	/// <param name="depth">The depth.</param>
	private static void Read(PdfItem? item, int count, SortedDictionary<int, Range> starts, HashSet<PdfDictionary> known, int depth)
	{
		if (PdfAnnotationReader.Resolve(item) is not PdfDictionary node || depth > MaxDepth || !known.Add(node))
		{
			return;
		}

		if (PdfAnnotationReader.Resolve(node.Elements["/Nums"]) is PdfArray numbers)
		{
			for (int i = 0; i + 1 < numbers.Elements.Count; i += 2)
			{
				double index = PdfAnnotationReader.Number(numbers.Elements[i], -1);
				if (index >= 0 && index < count && PdfAnnotationReader.Resolve(numbers.Elements[i + 1]) is PdfDictionary values)
				{
					starts[(int)index] = new(values);
				}
			}
		}

		if (PdfAnnotationReader.Resolve(node.Elements["/Kids"]) is PdfArray kids)
		{
			for (int i = 0; i < kids.Elements.Count; i++)
			{
				Read(kids.Elements[i], count, starts, known, depth + 1);
			}
		}
	}

	/// <summary>
	/// A range of pages, with the numbers of its own.
	/// </summary>
	/// <param name="values">How its numbers are written, which more ranges can share.</param>
	private sealed class Range(PdfDictionary values)
	{
		/// <summary>
		/// Gets how the numbers are written.
		/// </summary>
		public PdfDictionary Values { get; } = values;
	}
}
