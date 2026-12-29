// --------------------------------------------------------------------------------------------------------------------
// File:        PdfRemovedPages.cs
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
/// The pages deleted from a document: takes away what leads to them, so that the file does not keep them. A page out of the
/// list of the pages is still written when a link, an entry of the outline or a field refers to it.
/// </summary>
/// <param name="document">The document.</param>
internal sealed class PdfRemovedPages(PdfDocument document)
{
	/// <summary>
	/// The deepest object read.
	/// </summary>
	private const int MaxDepth = 100;

	/// <summary>
	/// The entries that hold a place of the document: with its page gone they lead nowhere.
	/// </summary>
	private static readonly HashSet<string> Destinations = ["/Dest", "/D", "/OpenAction"];

	/// <summary>
	/// The pages deleted, their annotations and what described them, by number of object.
	/// </summary>
	private readonly Dictionary<PdfObjectID, PdfDictionary> gone = [];

	/// <summary>
	/// The names of the document that stood for a place on the pages deleted.
	/// </summary>
	private readonly HashSet<string> goneNames = new(StringComparer.Ordinal);

	/// <summary>
	/// What the pages deleted were drawn with.
	/// </summary>
	private readonly PdfPageResources resources = new(document);

	/// <summary>
	/// Adds pages just deleted from the document, and takes their fields out of the form.
	/// </summary>
	/// <param name="pages">The pages.</param>
	public void Add(List<PdfPage> pages)
	{
		if (pages.Count == 0)
		{
			return;
		}

		// A malformed file can have a page twice, or an annotation on two pages: what is still shown stays
		var shown = new HashSet<PdfObjectID>();
		var known = new HashSet<PdfItem>(ReferenceEqualityComparer.Instance);
		foreach (PdfPage page in document.Pages)
		{
			if (page.Reference != null)
			{
				shown.Add(page.Reference.ObjectID);
			}

			shown.UnionWith(AnnotationsOf(page, known).Select(annotation => annotation.ObjectID));
		}

		foreach (PdfPage page in pages)
		{
			if (page.Reference == null || shown.Contains(page.Reference.ObjectID))
			{
				continue;
			}

			this.gone[page.Reference.ObjectID] = page;
			this.resources.Suspect(page);
			foreach (PdfReference annotation in AnnotationsOf(page, known))
			{
				if (!shown.Contains(annotation.ObjectID) && annotation.Value is PdfDictionary dictionary)
				{
					this.gone[annotation.ObjectID] = dictionary;
				}
			}
		}

		if (PdfAnnotationReader.Resolve(document.Internals.Catalog.Elements["/AcroForm"]) is PdfDictionary form
			&& PdfAnnotationReader.Resolve(form.Elements["/Fields"]) is PdfArray fields)
		{
			int before = this.gone.Count;
			bool removed = this.RemoveFields(fields, null, shown, new(ReferenceEqualityComparer.Instance), 0);
			if (removed || this.gone.Count > before)
			{
				// Another form of the same document (XFA) would keep the values of the fields
				form.Elements.Remove("/XFA");
				if (PdfAnnotationReader.Resolve(form.Elements["/CO"]) is PdfArray order)
				{
					RemoveFrom(order, this.IsGone);
				}
			}
		}
	}

	/// <summary>
	/// Adds fields that became part of the pages: something could still refer to them, and keep their values in the file.
	/// </summary>
	/// <param name="fields">The fields, and their places on the pages.</param>
	public void Add(IEnumerable<PdfDictionary> fields)
	{
		foreach (PdfDictionary field in fields.Where(field => field.Reference != null))
		{
			this.gone[field.Reference!.ObjectID] = field;
		}
	}

	/// <summary>
	/// Takes away what still leads to the pages deleted.
	/// </summary>
	/// <param name="cancellation">Stops the work.</param>
	public void Clean(CancellationToken cancellation)
	{
		if (this.gone.Count == 0)
		{
			return;
		}

		PdfDictionary.DictionaryElements catalog = document.Internals.Catalog.Elements;
		this.CleanNames(catalog);
		if (PdfAnnotationReader.Resolve(catalog["/Outlines"]) is PdfDictionary)
		{
			// Asking for the outline makes its dictionary another one
			PdfOutlineCollection outline = document.Outlines;
			if (this.CleanOutline(outline, (PdfDictionary)PdfAnnotationReader.Resolve(catalog["/Outlines"])!, 0) && outline.Count == 0)
			{
				catalog.Remove("/Outlines");
				if (PdfAnnotationReader.NameOf(catalog["/PageMode"]) == "/UseOutlines")
				{
					catalog.Remove("/PageMode");
				}
			}
		}

		if (PdfAnnotationReader.Resolve(catalog["/Threads"]) is PdfArray threads)
		{
			RemoveFrom(threads, thread => PdfAnnotationReader.Resolve(thread) is PdfDictionary article && !this.CleanThread(article, cancellation));
		}

		if (PdfAnnotationReader.Resolve(catalog["/StructTreeRoot"]) is PdfDictionary structure)
		{
			this.CleanStructure(structure, cancellation);
		}

		int count = 0;
		foreach (PdfObject item in document.Internals.GetAllObjects())
		{
			if (++count % 1024 == 0)
			{
				cancellation.ThrowIfCancellationRequested();
			}

			if (item.Reference == null || !this.gone.ContainsKey(item.Reference.ObjectID))
			{
				this.CleanObject(item, 0);
			}
		}

		// Whatever could still refer to them finds nothing
		foreach (PdfDictionary dictionary in this.gone.Values)
		{
			dictionary.Elements.Clear();
		}

		this.resources.Clean([.. document.Pages.Cast<PdfPage>()], cancellation);
	}

	/// <summary>
	/// Gives the annotations of a page.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="known">The lists already read: a malformed file can have one for all its pages.</param>
	/// <returns>The annotations.</returns>
	private static IEnumerable<PdfReference> AnnotationsOf(PdfPage page, HashSet<PdfItem> known)
		=> PdfAnnotationReader.Resolve(page.Elements["/Annots"]) is PdfArray list && known.Add(list) ? list.Elements.OfType<PdfReference>() : [];

	/// <summary>
	/// Removes items of an array.
	/// </summary>
	/// <param name="array">The array.</param>
	/// <param name="which">Tells the ones to remove.</param>
	private static void RemoveFrom(PdfArray array, Func<PdfItem, bool> which)
	{
		PdfItem[] kept = [.. array.Elements.Where(item => !which(item))];
		if (kept.Length < array.Elements.Count)
		{
			array.Elements.Clear();
			foreach (PdfItem item in kept)
			{
				array.Elements.Add(item);
			}
		}
	}

	/// <summary>
	/// Takes the names of places on the pages deleted out of the document, and keeps them: links and entries of the outline
	/// may use them.
	/// </summary>
	/// <param name="catalog">The catalog.</param>
	private void CleanNames(PdfDictionary.DictionaryElements catalog)
	{
		if (PdfAnnotationReader.Resolve(catalog["/Dests"]) is PdfDictionary names)
		{
			foreach (string name in names.Elements.Keys.ToArray())
			{
				if (IsGonePlace(names.Elements[name]))
				{
					this.goneNames.Add(name[1..]);
					names.Elements.Remove(name);
				}
			}
		}

		if (PdfAnnotationReader.Resolve(catalog["/Names"]) is PdfDictionary trees && PdfAnnotationReader.Resolve(trees.Elements["/Dests"]) is PdfDictionary tree)
		{
			CleanTree(tree, new(ReferenceEqualityComparer.Instance), 0);
		}

		bool IsGonePlace(PdfItem? item)
			=> this.LeadsToGone(PdfAnnotationReader.Resolve(item) is PdfDictionary place ? place.Elements["/D"] : item);

		void CleanTree(PdfDictionary node, HashSet<PdfDictionary> known, int depth)
		{
			if (depth > MaxDepth || !known.Add(node))
			{
				return;
			}

			if (PdfAnnotationReader.Resolve(node.Elements["/Names"]) is PdfArray pairs)
			{
				List<PdfItem> kept = [];
				for (int i = 0; i + 1 < pairs.Elements.Count; i += 2)
				{
					if (IsGonePlace(pairs.Elements[i + 1]))
					{
						this.goneNames.Add(PdfAnnotationReader.TextOf(pairs.Elements[i]));
					}
					else
					{
						kept.Add(pairs.Elements[i]);
						kept.Add(pairs.Elements[i + 1]);
					}
				}

				if (kept.Count < pairs.Elements.Count)
				{
					pairs.Elements.Clear();
					kept.ForEach(pairs.Elements.Add);
				}
			}

			foreach (PdfDictionary kid in ((PdfAnnotationReader.Resolve(node.Elements["/Kids"]) as PdfArray)?.Elements ?? Enumerable.Empty<PdfItem>()).Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>())
			{
				CleanTree(kid, known, depth + 1);
			}
		}
	}

	/// <summary>
	/// Takes the parts on the pages deleted out of an article, whose parts are a ring.
	/// </summary>
	/// <param name="article">The article.</param>
	/// <param name="cancellation">Stops the work.</param>
	/// <returns><see langword="false"/> when nothing of it is left.</returns>
	private bool CleanThread(PdfDictionary article, CancellationToken cancellation)
	{
		List<PdfDictionary> parts = [];
		var known = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
		for (var part = PdfAnnotationReader.Resolve(article.Elements["/F"]) as PdfDictionary; part != null && known.Add(part); part = PdfAnnotationReader.Resolve(part.Elements["/N"]) as PdfDictionary)
		{
			cancellation.ThrowIfCancellationRequested();
			parts.Add(part);
		}

		PdfDictionary[] kept = [.. parts.Where(part => !this.IsGone(part.Elements["/P"]) && part.Reference != null)];
		if (kept.Length == parts.Count || kept.Length == 0)
		{
			return kept.Length > 0 || parts.Count == 0;
		}

		article.Elements["/F"] = kept[0].Reference!;
		kept[0].Elements["/T"] = article.Reference ?? kept[0].Elements["/T"] ?? PdfNull.Value;
		for (int i = 0; i < kept.Length; i++)
		{
			PdfDictionary next = kept[(i + 1) % kept.Length];
			kept[i].Elements["/N"] = next.Reference!;
			next.Elements["/V"] = kept[i].Reference!;
		}

		return true;
	}

	/// <summary>
	/// Takes the fields of the pages deleted out of the form, with the parents left without any.
	/// </summary>
	/// <param name="fields">A list of fields.</param>
	/// <param name="parent">The field they are of, or <see langword="null"/>.</param>
	/// <param name="shown">The annotations of the pages left.</param>
	/// <param name="known">The lists already read: a malformed file may have a loop.</param>
	/// <param name="depth">The depth.</param>
	/// <returns><see langword="true"/> when one was taken out.</returns>
	private bool RemoveFields(PdfArray fields, PdfDictionary? parent, HashSet<PdfObjectID> shown, HashSet<PdfArray> known, int depth)
	{
		if (depth > MaxDepth || !known.Add(fields))
		{
			return false;
		}

		bool removed = false;

		// The options of a group of buttons follow the buttons
		PdfArray? options = parent != null && PdfAnnotationReader.Resolve(parent.Elements["/Opt"]) is PdfArray list && list.Elements.Count == fields.Elements.Count
			&& PdfFormReader.KindOf(parent) is PdfFormFieldKind.RadioButtons or PdfFormFieldKind.CheckBox ? list : null;
		for (int i = fields.Elements.Count - 1; i >= 0; i--)
		{
			bool empty = this.IsGone(fields.Elements[i]);
			if (!empty && PdfAnnotationReader.Resolve(fields.Elements[i]) is PdfDictionary { Reference: { } place } widget && this.IsGone(widget.Elements["/P"]) && !shown.Contains(place.ObjectID))
			{
				// It tells that it is on a page deleted, which did not list it
				this.gone[place.ObjectID] = widget;
				empty = true;
			}

			if (!empty && PdfAnnotationReader.Resolve(fields.Elements[i]) is PdfDictionary field && PdfAnnotationReader.Resolve(field.Elements["/Kids"]) is PdfArray { Elements.Count: > 0 } kids)
			{
				removed |= this.RemoveFields(kids, field, shown, known, depth + 1);
				empty = kids.Elements.Count == 0;
				if (empty && field.Reference != null)
				{
					// Its value goes too, also when something else refers to it
					this.gone[field.Reference.ObjectID] = field;
				}
			}

			if (empty)
			{
				fields.Elements.RemoveAt(i);
				options?.Elements.RemoveAt(i);
				removed = true;
			}
		}

		return removed;
	}

	/// <summary>
	/// Takes the entries that lead to the pages deleted out of the outline; one that holds others stays, without a place.
	/// </summary>
	/// <param name="entries">The entries.</param>
	/// <param name="parent">The entry, or the outline, they are of.</param>
	/// <param name="depth">The depth.</param>
	/// <returns><see langword="true"/> when one of these was taken out.</returns>
	private bool CleanOutline(PdfOutlineCollection entries, PdfDictionary parent, int depth)
	{
		if (depth > MaxDepth)
		{
			return false;
		}

		bool removed = false;
		for (int i = entries.Count - 1; i >= 0; i--)
		{
			PdfOutline entry = entries[i];
			if (entry.HasChildren)
			{
				this.CleanOutline(entry.Outlines, entry, depth + 1);
			}

			// FreePDF gives the page of an entry it read; the one of an entry added with its pages is only written in it
			bool leads = entry.DestinationPage is { } page ? this.IsGone(page.Reference) : this.LeadsToGone(entry.Elements["/Dest"]) || this.GoesToGone(entry.Elements["/A"]);
			if (leads && entry.HasChildren)
			{
				entry.DestinationPage = null;
				entry.Elements.Remove("/Dest");
				entry.Elements.Remove("/A");
			}
			else if (leads)
			{
				entries.RemoveAt(i);
				entry.Elements.Clear();
				removed = true;
			}
		}

		if (!removed)
		{
			return false;
		}

		// FreePDF writes who comes before and after an entry, but does not take away who came: the entry would still be there
		foreach (PdfOutline entry in entries)
		{
			entry.Elements.Remove("/Prev");
			entry.Elements.Remove("/Next");
		}

		foreach (string key in entries.Count == 0 ? ["/First", "/Last", "/Count"] : new[] { "/First", "/Last" })
		{
			parent.Elements.Remove(key);
		}

		return true;
	}

	/// <summary>
	/// Takes the parts of the pages deleted out of the structure for the screen readers, whose elements can hold their texts.
	/// </summary>
	/// <param name="root">The structure.</param>
	/// <param name="cancellation">Stops the work.</param>
	private void CleanStructure(PdfDictionary root, CancellationToken cancellation)
	{
		// From the root down, each element with whether its content is on a page deleted unless it tells its own; then back
		// up, so that the kids of an element come before it. The tree can be deep, and a malformed file may have a loop
		List<(PdfDictionary Element, bool OnGone)> elements = [];
		var known = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance) { root };
		var left = new Stack<(PdfDictionary Element, bool OnGone)>([(root, false)]);
		while (left.TryPop(out (PdfDictionary Element, bool OnGone) next))
		{
			if (elements.Count % 1024 == 0)
			{
				cancellation.ThrowIfCancellationRequested();
			}

			next.OnGone = next.Element.Elements["/Pg"] is { } page ? this.IsGone(page) : next.OnGone;
			elements.Add(next);
			PdfItem? kids = PdfAnnotationReader.Resolve(next.Element.Elements["/K"]);
			foreach (PdfDictionary kid in (kids is PdfArray list ? list.Elements.Select(PdfAnnotationReader.Resolve) : [kids]).OfType<PdfDictionary>())
			{
				if (kid.Elements.ContainsKey("/S") && known.Add(kid))
				{
					left.Push((kid, next.OnGone));
				}
			}
		}

		var emptied = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
		for (int i = elements.Count - 1; i >= 0; i--)
		{
			(PdfDictionary element, bool onGone) = elements[i];
			bool empty = onGone;
			switch (PdfAnnotationReader.Resolve(element.Elements["/K"]))
			{
				case PdfArray { Elements.Count: > 0 } list:
					RemoveFrom(list, kid => IsEmpty(kid, onGone));
					empty = list.Elements.Count == 0;
					break;

				case { } kid and not PdfArray:
					empty = IsEmpty(kid, onGone);
					break;
			}

			if (empty && i > 0)
			{
				emptied.Add(element);
				if (element.Reference != null)
				{
					this.gone[element.Reference.ObjectID] = element;
				}
			}
		}

		// A kid is another element, a piece of the content of a page (its number, alone or with the page), or an annotation
		bool IsEmpty(PdfItem kid, bool onGone)
			=> PdfAnnotationReader.Resolve(kid) is not PdfDictionary part ? onGone
				: part.Elements.ContainsKey("/S") ? emptied.Contains(part)
				: this.IsGone(part.Elements["/Obj"]) || (part.Elements["/Pg"] is { } own ? this.IsGone(own) : onGone);
	}

	/// <summary>
	/// Takes what leads to the pages deleted out of an object, and out of the ones written in it.
	/// </summary>
	/// <param name="item">The object.</param>
	/// <param name="depth">The depth.</param>
	private void CleanObject(PdfItem? item, int depth)
	{
		if (depth > MaxDepth)
		{
			return;
		}

		switch (item)
		{
			case PdfArray array:
				for (int i = 0; i < array.Elements.Count; i++)
				{
					// The places of the others do not change: they can count
					if (this.IsGone(array.Elements[i]))
					{
						array.Elements[i] = PdfNull.Value;
					}
					else if (array.Elements[i] is not PdfReference)
					{
						this.CleanObject(array.Elements[i], depth + 1);
					}
				}

				break;

			case PdfDictionary dictionary:
				foreach (string key in dictionary.Elements.Keys.ToArray())
				{
					PdfItem? value = dictionary.Elements[key];
					if (this.IsGone(value) || (Destinations.Contains(key) && this.LeadsToGone(value)) || (key is "/A" or "/OpenAction" && this.GoesToGone(value)))
					{
						dictionary.Elements.Remove(key);
					}
					else if (value is not PdfReference)
					{
						this.CleanObject(value, depth + 1);
					}
				}

				break;
		}
	}

	/// <summary>
	/// Tells whether an action goes to a page deleted.
	/// </summary>
	/// <param name="item">The action.</param>
	/// <returns><see langword="true"/> when it does, or when its place was already taken away.</returns>
	private bool GoesToGone(PdfItem? item)
		=> PdfAnnotationReader.Resolve(item) is PdfDictionary action && PdfAnnotationReader.NameOf(action.Elements["/S"]) == "/GoTo"
			&& (!action.Elements.ContainsKey("/D") || this.LeadsToGone(action.Elements["/D"]));

	/// <summary>
	/// Tells whether a place is on a page deleted.
	/// </summary>
	/// <param name="item">The place: a page and how it is shown, or its name.</param>
	/// <returns><see langword="true"/> when it is, or when its page was already taken away.</returns>
	private bool LeadsToGone(PdfItem? item)
		=> PdfAnnotationReader.Resolve(item) switch
		{
			PdfArray { Elements.Count: > 0 } place => this.IsGone(place.Elements[0]) || place.Elements[0] is PdfNull,
			{ } name when this.goneNames.Count > 0 => this.goneNames.Contains(PdfAnnotationReader.NameOf(name) is { Length: > 1 } written ? written[1..] : PdfAnnotationReader.TextOf(name)),
			_ => false,
		};

	/// <summary>
	/// Tells whether an item is something deleted.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	private bool IsGone(PdfItem? item) => item switch
	{
		PdfReference reference => this.gone.ContainsKey(reference.ObjectID),
		PdfObject { Reference: { } own } => this.gone.ContainsKey(own.ObjectID),
		_ => false,
	};
}
