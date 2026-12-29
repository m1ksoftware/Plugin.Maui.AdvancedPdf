// --------------------------------------------------------------------------------------------------------------------
// File:        PdfLayers.cs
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
/// The layers of a document (optional content): the document, not its pages, tells which ones are hidden. Pages taken to
/// another document without that would show what was hidden.
/// </summary>
internal static class PdfLayers
{
	/// <summary>
	/// The entries of an object that lead out of its page, or that have no layers.
	/// </summary>
	private static readonly HashSet<string> NotFollowed = ["/Parent", "/P", "/Dest", "/A", "/AA", "/Popup", "/Font", "/ColorSpace", "/B"];

	/// <summary>
	/// Adds the layers of pages to the document that took them, hidden as they were.
	/// </summary>
	/// <param name="from">The document they come from.</param>
	/// <param name="to">The document that has them now.</param>
	/// <param name="pages">Each page, in the first document and in the other.</param>
	/// <param name="cancellation">Stops the work.</param>
	public static void Copy(PdfDocument from, PdfDocument to, IEnumerable<(PdfPage From, PdfPage To)> pages, CancellationToken cancellation)
	{
		if (PdfAnnotationReader.Resolve(from.Internals.Catalog.Elements["/OCProperties"]) is not PdfDictionary properties)
		{
			return;
		}

		PdfObjectID[] listed = [.. References(properties, "/OCGs").Distinct()];
		HashSet<PdfObjectID> layers = [.. listed];
		if (layers.Count == 0)
		{
			return;
		}

		Dictionary<PdfObjectID, List<PdfReference>> taken = [];
		var known = new HashSet<PdfItem>(ReferenceEqualityComparer.Instance);
		foreach ((PdfPage page, PdfPage copy) in pages)
		{
			cancellation.ThrowIfCancellationRequested();
			Find(layers, taken, known, PdfFormReader.Inherited(page, "/Resources"), PdfFormReader.Inherited(copy, "/Resources"));
			Find(layers, taken, known, page.Elements["/Annots"], copy.Elements["/Annots"]);
		}

		if (taken.Count > 0)
		{
			Add(to, PdfAnnotationReader.Resolve(properties.Elements["/D"]) as PdfDictionary, [.. listed.Where(taken.ContainsKey)], taken);
		}
	}

	/// <summary>
	/// Finds the layers two copies of the same object refer to.
	/// </summary>
	/// <param name="layers">The layers of the first document.</param>
	/// <param name="taken">Receives the ones of the other, by the ones of the first.</param>
	/// <param name="known">The objects already read.</param>
	/// <param name="first">The object in the first document.</param>
	/// <param name="second">The object in the other.</param>
	private static void Find(HashSet<PdfObjectID> layers, Dictionary<PdfObjectID, List<PdfReference>> taken, HashSet<PdfItem> known, PdfItem? first, PdfItem? second)
	{
		var left = new Stack<(PdfItem? First, PdfItem? Second)>([(first, second)]);
		while (left.TryPop(out (PdfItem? First, PdfItem? Second) pair))
		{
			switch (PdfAnnotationReader.Resolve(pair.First), PdfAnnotationReader.Resolve(pair.Second))
			{
				case (PdfDictionary { Reference: { } layer }, PdfDictionary { Reference: { } copy }) when layers.Contains(layer.ObjectID):
					if (!taken.TryGetValue(layer.ObjectID, out List<PdfReference>? copies))
					{
						taken[layer.ObjectID] = copies = [];
					}

					if (!copies.Contains(copy))
					{
						copies.Add(copy);
					}

					break;

				case (PdfDictionary original, PdfDictionary copied) when original is not PdfPage && known.Add(copied):
					foreach (string key in original.Elements.Keys.Where(key => !NotFollowed.Contains(key)))
					{
						if (original.Elements[key] is PdfReference or PdfObject)
						{
							left.Push((original.Elements[key], copied.Elements[key]));
						}
					}

					break;

				case (PdfArray original, PdfArray copied) when original.Elements.Count == copied.Elements.Count && known.Add(copied):
					for (int i = 0; i < original.Elements.Count; i++)
					{
						if (original.Elements[i] is PdfReference or PdfObject)
						{
							left.Push((original.Elements[i], copied.Elements[i]));
						}
					}

					break;
			}
		}
	}

	/// <summary>
	/// Adds layers to a document.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="source">How the layers were shown in the first document, or <see langword="null"/> for all of them.</param>
	/// <param name="layers">The layers of the first document that are taken, in its order.</param>
	/// <param name="taken">The layers here, by the ones of the first document.</param>
	private static void Add(PdfDocument document, PdfDictionary? source, PdfObjectID[] layers, Dictionary<PdfObjectID, List<PdfReference>> taken)
	{
		PdfDictionary.DictionaryElements catalog = document.Internals.Catalog.Elements;
		bool isNew = PdfAnnotationReader.Resolve(catalog["/OCProperties"]) is not PdfDictionary;
		PdfDictionary properties = Part(document.Internals.Catalog, "/OCProperties"), shown = Part(properties, "/D");
		bool isHidden = BaseIsHidden(source), isHiddenHere = BaseIsHidden(shown);
		HashSet<PdfObjectID> on = [.. References(source, "/ON")], off = [.. References(source, "/OFF")], here = [.. References(properties, "/OCGs")];
		foreach (PdfObjectID layer in layers)
		{
			foreach (PdfReference copy in taken[layer].Where(copy => here.Add(copy.ObjectID)))
			{
				List(properties, "/OCGs").Elements.Add(copy);
				if (off.Contains(layer) || (isHidden && !on.Contains(layer)))
				{
					List(shown, "/OFF").Elements.Add(copy);
				}
				else if (isHiddenHere)
				{
					List(shown, "/ON").Elements.Add(copy);
				}

				// The list the readers show; without one here, a list of these alone would hide the others
				if (isNew || shown.Elements.ContainsKey("/Order"))
				{
					List(shown, "/Order").Elements.Add(copy);
				}
			}
		}

		// The layers shown only on the screen, or only on paper
		foreach (PdfDictionary use in (PdfAnnotationReader.Resolve(source?.Elements["/AS"]) as PdfArray)?.Elements.Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>().Take(100) ?? [])
		{
			PdfReference[] used = [.. References(use, "/OCGs").Distinct().Where(taken.ContainsKey).SelectMany(layer => taken[layer])];
			if (used.Length > 0)
			{
				string[] categories = [.. (PdfAnnotationReader.Resolve(use.Elements["/Category"]) as PdfArray)?.Elements.Select(PdfAnnotationReader.NameOf).Where(name => name.Length > 1).Take(20) ?? []];
				List(shown, "/AS").Elements.Add(new PdfDictionary(document)
				{
					Elements =
					{
						["/Event"] = new PdfName(PdfAnnotationReader.NameOf(use.Elements["/Event"]) is { Length: > 1 } name ? name : "/View"),
						["/Category"] = new PdfArray(document, [.. categories.Select(category => new PdfName(category))]),
						["/OCGs"] = new PdfArray(document, [.. used]),
					},
				});
			}
		}

		PdfDictionary Part(PdfDictionary parent, string key)
		{
			if (PdfAnnotationReader.Resolve(parent.Elements[key]) is not PdfDictionary part)
			{
				parent.Elements[key] = part = new PdfDictionary(document);
			}

			return part;
		}

		PdfArray List(PdfDictionary parent, string key)
		{
			if (PdfAnnotationReader.Resolve(parent.Elements[key]) is not PdfArray list)
			{
				parent.Elements[key] = list = new PdfArray(document);
			}

			return list;
		}
	}

	/// <summary>
	/// Tells whether the layers are hidden unless listed.
	/// </summary>
	/// <param name="shown">How the layers are shown.</param>
	/// <returns><see langword="true"/> when they are.</returns>
	private static bool BaseIsHidden(PdfDictionary? shown) => PdfAnnotationReader.NameOf(shown?.Elements["/BaseState"]) == "/OFF";

	/// <summary>
	/// Gives the objects a list refers to.
	/// </summary>
	/// <param name="parent">What has the list, or <see langword="null"/>.</param>
	/// <param name="key">The key of the list.</param>
	/// <returns>The objects.</returns>
	private static IEnumerable<PdfObjectID> References(PdfDictionary? parent, string key)
		=> (PdfAnnotationReader.Resolve(parent?.Elements[key]) as PdfArray)?.Elements.OfType<PdfReference>().Select(reference => reference.ObjectID) ?? [];
}
