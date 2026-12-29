// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPageResources.cs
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
using Plugin.Maui.AdvancedPdf.Annotations;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// What the pages draw with: images, fonts, drawings. Many documents have one list of them for all the pages, so the images of
/// a page deleted, or not taken, would stay in the file with the pages that never show them: this takes them out of the list.
/// </summary>
/// <param name="document">The document.</param>
internal sealed class PdfPageResources(PdfDocument document)
{
	/// <summary>
	/// The longest content read, decoded, and the longest of all of them together. Beyond, everything stays.
	/// </summary>
	private const int MaxContent = 64 * 1024 * 1024, MaxAllContent = 1024 * 1024 * 1024;

	/// <summary>
	/// The most names looked up. Beyond, everything stays.
	/// </summary>
	private const int MaxNames = 20_000_000;

	/// <summary>
	/// The longest name (ISO 32000-1, annex C, says 127).
	/// </summary>
	private const int MaxName = 512;

	/// <summary>
	/// The lists of the resources whose items a content uses by name.
	/// </summary>
	private static readonly string[] Kinds = ["/XObject", "/Pattern", "/Font", "/ExtGState", "/Shading", "/Properties"];

	/// <summary>
	/// The lists that the pages deleted, or the ones taken from another document, could have more items in than needed.
	/// </summary>
	private readonly HashSet<PdfDictionary> suspects = new(ReferenceEqualityComparer.Instance);

	/// <summary>
	/// What <see cref="Suspect"/> already looked at.
	/// </summary>
	private readonly HashSet<PdfDictionary> known = new(ReferenceEqualityComparer.Instance);

	/// <summary>
	/// The names used of each list; <see langword="null"/> for all of them.
	/// </summary>
	private readonly Dictionary<PdfDictionary, HashSet<string>?> used = new(ReferenceEqualityComparer.Instance);

	/// <summary>
	/// The names in each content; <see langword="null"/> when it cannot be read.
	/// </summary>
	private readonly Dictionary<PdfDictionary, HashSet<string>?> names = new(ReferenceEqualityComparer.Instance);

	/// <summary>
	/// The contents still to read, each with the resources it uses.
	/// </summary>
	private readonly Stack<(PdfDictionary Content, PdfDictionary Resources)> waiting = [];

	/// <summary>
	/// The contents read, or waiting to be.
	/// </summary>
	private readonly HashSet<(PdfDictionary Content, PdfDictionary Resources)> found = [];

	/// <summary>
	/// The bytes and the names that can still be read.
	/// </summary>
	private long bytesLeft = MaxAllContent, namesLeft = MaxNames;

	/// <summary>
	/// Adds a page whose lists can have items that no page left uses.
	/// </summary>
	/// <param name="page">A page deleted, or taken from another document without all the others.</param>
	public void Suspect(PdfPage page) => Gather(page, this.suspects, this.known);

	/// <summary>
	/// Takes the items that nothing uses out of the lists of the pages added.
	/// </summary>
	/// <param name="pages">The pages that can use them.</param>
	/// <param name="cancellation">Stops the work.</param>
	public void Clean(IReadOnlyList<PdfPage> pages, CancellationToken cancellation)
	{
		if (this.suspects.Count == 0)
		{
			return;
		}

		// Most documents have a list for each page: nothing to read then
		HashSet<PdfDictionary> here = new(ReferenceEqualityComparer.Instance), seen = new(ReferenceEqualityComparer.Instance);
		foreach (PdfPage page in pages)
		{
			Gather(page, here, seen);
		}

		// Pages kept to be added by a script, and drawings with a name, are not looked for: they could use the lists too
		PdfDictionary.DictionaryElements catalog = document.Internals.Catalog.Elements;
		if (!here.Overlaps(this.suspects) || (PdfAnnotationReader.Resolve(catalog["/Names"]) is PdfDictionary named && (named.Elements.ContainsKey("/Templates") || named.Elements.ContainsKey("/AP"))))
		{
			return;
		}

		foreach (PdfPage page in pages)
		{
			if (PdfAnnotationReader.Resolve(PdfFormReader.Inherited(page, "/Resources")) is PdfDictionary resources)
			{
				PdfItem? contents = PdfAnnotationReader.Resolve(page.Elements["/Contents"]);
				foreach (PdfDictionary content in (contents is PdfArray list ? list.Elements.Select(PdfAnnotationReader.Resolve) : [contents]).OfType<PdfDictionary>())
				{
					this.Wait(content, resources);
				}
			}

			foreach (PdfDictionary drawing in DrawingsOf(page))
			{
				this.Follow(drawing, null);
			}
		}

		if (PdfAnnotationReader.Resolve(catalog["/AcroForm"]) is PdfDictionary form && PdfAnnotationReader.Resolve(form.Elements["/DR"]) is PdfDictionary ofForm)
		{
			// The fields use them when they are filled
			this.Use(ofForm, null);
		}

		while (this.waiting.TryPop(out (PdfDictionary Content, PdfDictionary Resources) next))
		{
			cancellation.ThrowIfCancellationRequested();
			this.Use(next.Resources, this.NamesOf(next.Content));
			if (this.bytesLeft <= 0 || this.namesLeft <= 0)
			{
				return;
			}
		}

		foreach (PdfDictionary list in this.suspects)
		{
			if (this.used.TryGetValue(list, out HashSet<string>? kept) && kept != null)
			{
				foreach (string name in list.Elements.Keys.Where(name => !kept.Contains(name)).ToArray())
				{
					list.Elements.Remove(name);
				}
			}
		}
	}

	/// <summary>
	/// Finds the lists a page can use, also through its drawings.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="lists">Receives the lists.</param>
	/// <param name="known">What was already looked at.</param>
	private static void Gather(PdfPage page, HashSet<PdfDictionary> lists, HashSet<PdfDictionary> known)
	{
		var left = new Stack<PdfItem?>([PdfFormReader.Inherited(page, "/Resources"), .. DrawingsOf(page).Select(drawing => drawing.Elements["/Resources"])]);
		while (left.TryPop(out PdfItem? item))
		{
			if (PdfAnnotationReader.Resolve(item) is not PdfDictionary resources || !known.Add(resources))
			{
				continue;
			}

			foreach (PdfDictionary list in ListsOf(resources).Where(lists.Add))
			{
				foreach (PdfDictionary drawing in list.Elements.Values.Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>().Where(known.Add))
				{
					left.Push(drawing.Elements["/Resources"]);
					left.Push(MaskOf(drawing)?.Elements["/Resources"]);
				}
			}
		}
	}

	/// <summary>
	/// Gives the lists of some resources.
	/// </summary>
	/// <param name="resources">The resources.</param>
	/// <returns>The lists.</returns>
	private static IEnumerable<PdfDictionary> ListsOf(PdfDictionary resources)
		=> Kinds.Select(kind => PdfAnnotationReader.Resolve(resources.Elements[kind])).OfType<PdfDictionary>();

	/// <summary>
	/// Gives how the annotations of a page are drawn.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <returns>The drawings, of all their states.</returns>
	private static IEnumerable<PdfDictionary> DrawingsOf(PdfPage page)
	{
		foreach (PdfDictionary annotation in (PdfAnnotationReader.Resolve(page.Elements["/Annots"]) as PdfArray)?.Elements.Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>() ?? [])
		{
			foreach (PdfDictionary drawing in ((PdfAnnotationReader.Resolve(annotation.Elements["/AP"]) as PdfDictionary)?.Elements.Values ?? Enumerable.Empty<PdfItem?>()).Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>())
			{
				if (drawing.Stream != null)
				{
					yield return drawing;
					continue;
				}

				foreach (PdfDictionary state in drawing.Elements.Values.Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>())
				{
					yield return state;
				}
			}
		}
	}

	/// <summary>
	/// Gives the drawing a graphics state uses as a mask.
	/// </summary>
	/// <param name="state">The graphics state, or any other item.</param>
	/// <returns>The drawing, or <see langword="null"/>.</returns>
	private static PdfDictionary? MaskOf(PdfDictionary state)
		=> PdfAnnotationReader.Resolve(state.Elements["/SMask"]) is PdfDictionary { Stream: null } mask ? PdfAnnotationReader.Resolve(mask.Elements["/G"]) as PdfDictionary : null;

	/// <summary>
	/// Reads the names in a content. Whatever follows a slash is one, also in a text: at worst something stays.
	/// </summary>
	/// <param name="content">The content, decoded.</param>
	/// <returns>The names, with their slash; <see langword="null"/> when one is too long to be a name.</returns>
	private static HashSet<string>? Names(ReadOnlySpan<byte> content)
	{
		HashSet<string> names = [];
		Span<byte> name = stackalloc byte[MaxName];
		HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ascii = names.GetAlternateLookup<ReadOnlySpan<char>>();
		Span<char> letters = stackalloc char[MaxName];
		for (int slash; (slash = content.IndexOf((byte)'/')) >= 0;)
		{
			content = content[slash..];
			int length = 1, i = 1;
			bool isAscii = true;
			name[0] = (byte)'/';
			letters[0] = '/';
			for (; i < content.Length && content[i] is > (byte)' ' and not ((byte)'/' or (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'%'); i++)
			{
				if (length == MaxName)
				{
					return null;
				}

				byte letter = content[i];
				if (letter == '#' && i + 2 < content.Length && char.IsAsciiHexDigit((char)content[i + 1]) && char.IsAsciiHexDigit((char)content[i + 2]))
				{
					letter = (byte)((Convert.FromHexString([(char)content[i + 1], (char)content[i + 2]]))[0]);
					i += 2;
				}

				isAscii &= letter < 0x80;
				letters[length] = (char)letter;
				name[length++] = letter;
			}

			ascii.Add(letters[..length]);
			if (!isAscii)
			{
				names.Add(Encoding.UTF8.GetString(name[..length]));
			}

			content = content[i..];
		}

		return names;
	}

	/// <summary>
	/// Gives the names in a content, read once.
	/// </summary>
	/// <param name="content">The content.</param>
	/// <returns>The names; <see langword="null"/> when it cannot be read.</returns>
	private HashSet<string>? NamesOf(PdfDictionary content)
	{
		if (!this.names.TryGetValue(content, out HashSet<string>? result))
		{
			byte[]? bytes = Decode(content, MaxContent);
			this.bytesLeft -= bytes?.Length ?? MaxContent;
			this.names[content] = result = bytes == null ? null : Names(bytes);
		}

		return result;
	}

	/// <summary>
	/// Marks the items a content uses, and reads the ones that are contents too.
	/// </summary>
	/// <param name="resources">The resources of the content.</param>
	/// <param name="names">The names in the content; <see langword="null"/> for all of them.</param>
	private void Use(PdfDictionary resources, HashSet<string>? names)
	{
		foreach (PdfDictionary list in ListsOf(resources))
		{
			if (!this.used.TryGetValue(list, out HashSet<string>? kept) && names != null)
			{
				this.used[list] = kept = [];
			}

			IEnumerable<string> asked = names == null || list.Elements.Count < names.Count ? list.Elements.Keys.Where(key => names?.Contains(key) != false) : names.Where(list.Elements.ContainsKey);
			this.namesLeft -= Math.Min(names?.Count ?? int.MaxValue, list.Elements.Count) + 1;
			foreach (string name in asked.ToArray())
			{
				kept?.Add(name);
				this.Follow(PdfAnnotationReader.Resolve(list.Elements[name]) as PdfDictionary, resources);
			}

			if (names == null)
			{
				this.used[list] = null;
			}

			if (this.namesLeft <= 0)
			{
				return;
			}
		}
	}

	/// <summary>
	/// Reads an item that is a content too: a drawing, a pattern, a font whose letters are drawings, or a mask.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <param name="resources">The resources of the content that uses it, for an item without its own.</param>
	private void Follow(PdfDictionary? item, PdfDictionary? resources)
	{
		if (item == null)
		{
			return;
		}

		resources = PdfAnnotationReader.Resolve(item.Elements["/Resources"]) as PdfDictionary ?? resources;
		if (item.Stream != null && (item.Elements.ContainsKey("/BBox") || PdfAnnotationReader.NameOf(item.Elements["/Subtype"]) == "/Form"))
		{
			this.Wait(item, resources);
		}
		else if (PdfAnnotationReader.Resolve(item.Elements["/CharProcs"]) is PdfDictionary letters)
		{
			this.namesLeft -= letters.Elements.Count;
			foreach (PdfDictionary letter in letters.Elements.Values.Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>())
			{
				this.Wait(letter, resources);
			}
		}
		else if (MaskOf(item) is { } mask)
		{
			this.Wait(mask, PdfAnnotationReader.Resolve(mask.Elements["/Resources"]) as PdfDictionary ?? resources);
		}
	}

	/// <summary>
	/// Adds a content to read.
	/// </summary>
	/// <param name="content">The content.</param>
	/// <param name="resources">The resources it uses.</param>
	private void Wait(PdfDictionary content, PdfDictionary? resources)
	{
		if (resources != null && content.Stream != null && this.found.Add((content, resources)))
		{
			this.waiting.Push((content, resources));
		}
	}

	/// <summary>
	/// Decodes a stream, unless it is too long: a small file can hold one of gigabytes.
	/// </summary>
	/// <param name="item">What has the stream.</param>
	/// <param name="limit">The most bytes.</param>
	/// <returns>The bytes; <see langword="null"/> when they are more, or cannot be decoded.</returns>
	public static byte[]? Decode(PdfDictionary item, int limit)
	{
		if (item.Stream is not { } stream)
		{
			return null;
		}

		if (!item.Elements.ContainsKey("/Filter"))
		{
			return stream.Value.Length <= limit ? stream.Value : null;
		}

		PdfDocument owner = item.Owner;
		long usual = owner.MaxDecodedStreamBytes;
		try
		{
			owner.MaxDecodedStreamBytes = limit;
			byte[] bytes = stream.UnfilteredValue;

			// What FreePDF gives instead of the bytes: «Cannot decode…
			return bytes.AsSpan().StartsWith("\u00ABCannot decode filter"u8[1..]) ? null : bytes;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return null;
		}
		finally
		{
			owner.MaxDecodedStreamBytes = usual;
		}
	}
}
