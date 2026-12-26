// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationRemains.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-26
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

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// What a saving took out of the file with an annotation: the annotation as it was there, its pop-up and the answers to it.
/// When the removal is undone after the saving, the next one writes all of them again. Nothing here is of the document they
/// come from, which is closed.
/// </summary>
internal sealed class PdfAnnotationRemains
{
	/// <summary>
	/// The annotation.
	/// </summary>
	private readonly Node root;

	/// <summary>
	/// Its pop-up and the answers, in the order of the file.
	/// </summary>
	private readonly IReadOnlyList<Node> attached;

	/// <summary>
	/// The <see cref="PdfAnnotation.Id"/> of the annotation this one answers, or <see langword="null"/>.
	/// </summary>
	private readonly string? answers;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfAnnotationRemains"/> class.
	/// </summary>
	/// <param name="annotation">The annotation, as it was read.</param>
	/// <param name="root">The annotation in the file.</param>
	/// <param name="attached">Its pop-up and the answers.</param>
	/// <param name="answers">The annotation it answers, or <see langword="null"/>.</param>
	/// <param name="weight">The memory they take, more or less.</param>
	private PdfAnnotationRemains(PdfAnnotation annotation, Node root, IReadOnlyList<Node> attached, string? answers, long weight)
	{
		this.answers = answers;
		this.Annotation = annotation;
		this.root = root;
		this.attached = attached;
		this.Weight = weight;
	}

	/// <summary>
	/// Gets the annotation as it was in the file.
	/// </summary>
	public PdfAnnotation Annotation { get; }

	/// <summary>
	/// Gets the memory taken, more or less, in bytes; what is shared with others is counted once.
	/// </summary>
	public long Weight { get; }

	/// <summary>
	/// An item of a PDF without its document: a value, an array or a dictionary, maybe with a stream.
	/// </summary>
	private sealed class Node
	{
		/// <summary>
		/// Gets or sets the value, or <see langword="null"/> for the others.
		/// </summary>
		public PdfItem? Value { get; set; }

		/// <summary>
		/// Gets or sets the items of an array.
		/// </summary>
		public List<Node>? Items { get; set; }

		/// <summary>
		/// Gets or sets the items of an array of numbers only: a drawing has thousands of them.
		/// </summary>
		public double[]? Numbers { get; set; }

		/// <summary>
		/// Gets or sets the entries of a dictionary.
		/// </summary>
		public List<(string Key, Node Value)>? Entries { get; set; }

		/// <summary>
		/// Gets or sets the stream of a dictionary, as it is in the file.
		/// </summary>
		public byte[]? Stream { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether it is an object of the file, which others can refer to.
		/// </summary>
		public bool IsObject { get; set; }
	}

	/// <summary>
	/// Copies annotations out of a document, before they are removed.
	/// </summary>
	/// <param name="all">Every annotation of the document: one of them is copied only with the annotation it belongs to.</param>
	/// <param name="names">The <see cref="PdfAnnotation.Id"/> of the annotations the library read.</param>
	public sealed class Copier(IReadOnlySet<PdfDictionary> all, IReadOnlyDictionary<PdfDictionary, string> names)
	{
		/// <summary>
		/// The items copied at most, and how deep: an annotation is smaller, more of them are of a file made to fill the memory.
		/// </summary>
		private const int MostNodes = 100_000, MostDepth = 40;

		/// <summary>
		/// The bytes copied at most.
		/// </summary>
		private const long MostWeight = 16_000_000;

		/// <summary>
		/// The entries that lead out of an annotation: its page, the structure and the layers of the document.
		/// </summary>
		private static readonly HashSet<string> Outside = new(StringComparer.Ordinal) { "/P", "/StructParent", "/StructParents", "/OC", "/Length" };

		/// <summary>
		/// The objects already copied: a font is shared by many annotations.
		/// </summary>
		private readonly Dictionary<PdfObject, Node> copied = new(ReferenceEqualityComparer.Instance);

		/// <summary>
		/// The annotation being copied, with what belongs to it.
		/// </summary>
		private HashSet<PdfDictionary> own = [];

		/// <summary>
		/// The items copied.
		/// </summary>
		private int nodes;

		/// <summary>
		/// The bytes copied.
		/// </summary>
		private long weight;

		/// <summary>
		/// Copies an annotation.
		/// </summary>
		/// <param name="annotation">The annotation, as it was read.</param>
		/// <param name="dictionary">The annotation in the file.</param>
		/// <param name="attached">Its pop-up and the answers to it.</param>
		/// <returns>The copy; <see langword="null"/> when it is too large.</returns>
		public PdfAnnotationRemains? Copy(PdfAnnotation annotation, PdfDictionary dictionary, IReadOnlyList<PdfDictionary> attached)
		{
			long before = this.weight;
			this.own = new(attached, ReferenceEqualityComparer.Instance) { dictionary };
			Node? root = this.Copy(dictionary, 0, true);
			Node[] others = [.. attached.Select(other => this.Copy(other, 0, true)).OfType<Node>()];
			if (root == null || this.nodes > MostNodes || this.weight > MostWeight)
			{
				return null;
			}

			// Written in a list of annotations, also when they were not objects of their own
			root.IsObject = true;
			Array.ForEach(others, other => other.IsObject = true);
			string? answers = PdfAnnotationReader.Resolve(dictionary.Elements["/IRT"]) is PdfDictionary to && !this.own.Contains(to) ? names.GetValueOrDefault(to) : null;
			return new(annotation, root, others, answers, this.weight - before);
		}

		/// <summary>
		/// Copies an item.
		/// </summary>
		/// <param name="item">The item, or a reference to it.</param>
		/// <param name="depth">How many items it is in.</param>
		/// <param name="related">Whether it may be an annotation: the one to copy, or one that belongs to it.</param>
		/// <returns>The copy, or <see langword="null"/> for what is not of the annotation.</returns>
		private Node? Copy(PdfItem? item, int depth, bool related = false)
		{
			PdfItem? resolved = PdfAnnotationReader.Resolve(item);
			if (resolved is not (PdfDictionary or PdfArray))
			{
				PdfItem? value = ValueOf(resolved);
				this.nodes++;
				this.weight += 96 + (2L * (value switch { PdfString text => text.Value.Length, PdfName name => name.Value.Length, _ => 0 }));
				return value == null ? null : new() { Value = value };
			}

			// Another annotation, reached in some other way: its text would come back with this one
			var container = (PdfObject)resolved;
			if (!related && container is PdfDictionary other && all.Contains(other))
			{
				return null;
			}

			if (this.copied.TryGetValue(container, out Node? known))
			{
				return known;
			}

			if (IsOfDocument(container) || depth > MostDepth || ++this.nodes > MostNodes || this.weight > MostWeight)
			{
				return null;
			}

			// Known before its items: they can refer back to it
			var node = new Node { IsObject = item is PdfReference || container.IsIndirect };
			this.copied[container] = node;
			this.weight += 160;
			if (container is PdfArray array)
			{
				if (array.Elements.Count > 0 && array.Elements.All(number => number is PdfReal or PdfInteger))
				{
					node.Numbers = [.. array.Elements.Select(number => number is PdfReal real ? real.Value : ((PdfInteger)number).Value)];
					this.nodes += node.Numbers.Length / 16;
					this.weight += 8L * node.Numbers.Length;
					return node;
				}

				// Nothing in the place of what is left out: the others keep theirs
				node.Items = [.. array.Elements.Select(other => this.Copy(other, depth + 1) ?? new Node { Value = PdfNull.Value })];
				return node;
			}

			var dictionary = (PdfDictionary)container;
			node.Entries = [];
			foreach (string key in dictionary.Elements.Keys.Where(key => !Outside.Contains(key)))
			{
				PdfItem? entry = dictionary.Elements[key];
				bool relation = key is "/IRT" or "/Parent" or "/Popup";
				if ((!relation || (related && PdfAnnotationReader.Resolve(entry) is PdfDictionary to && this.own.Contains(to))) && this.Copy(entry, depth + 1, relation) is { } value)
				{
					node.Entries.Add((key, value));
					this.weight += 32 + (2L * key.Length);
				}
			}

			if (dictionary.Stream is { } stream)
			{
				node.Stream = [.. stream.Value];
				node.IsObject = true;
				this.weight += node.Stream.Length;
			}

			return node;
		}

		/// <summary>
		/// Tells whether an object is of the whole document: a link to a page does not take the page.
		/// </summary>
		/// <param name="container">The object.</param>
		/// <returns><see langword="true"/> when it is.</returns>
		private static bool IsOfDocument(PdfObject container)
			=> container is PdfDictionary dictionary && PdfAnnotationReader.NameOf(dictionary.Elements["/Type"]) is "/Page" or "/Pages" or "/Catalog";

		/// <summary>
		/// Copies a value, also one that is an object of the file.
		/// </summary>
		/// <param name="item">The value.</param>
		/// <returns>The copy, or <see langword="null"/>.</returns>
		private static PdfItem? ValueOf(PdfItem? item) => item switch
		{
			PdfStringObject value => new PdfString(value.Value, value.Encoding),
			PdfNameObject value => new PdfName(value.Value),
			PdfIntegerObject value => new PdfInteger(value.Value),
			PdfLongIntegerObject value => new PdfLongInteger(value.Value),
			PdfRealObject value => new PdfReal(value.Value),
			PdfBooleanObject value => new PdfBoolean(value.Value),
			null or PdfObject => null,
			_ => item.Clone(),
		};
	}

	/// <summary>
	/// Writes annotations again in a document.
	/// </summary>
	/// <param name="document">The document.</param>
	public sealed class Restorer(PdfDocument document)
	{
		/// <summary>
		/// How deep the items are at most: what is shared can make them deeper than each annotation copied.
		/// </summary>
		private const int MostDepth = 200;

		/// <summary>
		/// The objects already written.
		/// </summary>
		private readonly Dictionary<Node, PdfObject> written = [];

		/// <summary>
		/// The annotations written that answer others, by <see cref="PdfAnnotation.Id"/>.
		/// </summary>
		private readonly List<(PdfDictionary Dictionary, string To)> answers = [];

		/// <summary>
		/// Writes an annotation, its pop-up and the answers to it on their page.
		/// </summary>
		/// <param name="remains">The annotation.</param>
		/// <param name="page">The page.</param>
		/// <param name="list">The annotations of the page.</param>
		/// <param name="place">The place of the annotation in the list; the others follow it.</param>
		/// <returns>The annotation in the document.</returns>
		public PdfDictionary Write(PdfAnnotationRemains remains, PdfPage page, PdfArray list, int place)
		{
			foreach (Node node in remains.attached.Prepend(remains.root))
			{
				list.Elements.Insert(place++, this.ToItem(node, 0));
				if (page.Reference != null)
				{
					((PdfDictionary)this.written[node]).Elements["/P"] = page.Reference;
				}
			}

			var root = (PdfDictionary)this.written[remains.root];
			if (remains.answers != null)
			{
				this.answers.Add((root, remains.answers));
			}

			return root;
		}

		/// <summary>
		/// Ties again the annotations written to the ones they answer, once all of them are in the document.
		/// </summary>
		/// <param name="find">Gives an annotation of the document by its <see cref="PdfAnnotation.Id"/>.</param>
		public void Tie(Func<string, PdfDictionary?> find)
		{
			foreach ((PdfDictionary dictionary, string to) in this.answers)
			{
				if (find(to)?.Reference is { } reference)
				{
					dictionary.Elements["/IRT"] = reference;
				}
				else
				{
					dictionary.Elements.Remove("/RT");
				}
			}
		}

		/// <summary>
		/// Writes an item.
		/// </summary>
		/// <param name="node">The item.</param>
		/// <param name="depth">How many items it is in.</param>
		/// <returns>The item of the document, or the reference to it.</returns>
		private PdfItem ToItem(Node node, int depth)
		{
			if (node.Value != null)
			{
				return node.Value.Clone();
			}

			if (this.written.TryGetValue(node, out PdfObject? known))
			{
				return known.Reference!;
			}

			if (depth > MostDepth)
			{
				return PdfNull.Value;
			}

			PdfObject container = node.Entries == null ? new PdfArray(document) : new PdfDictionary(document);
			if (node.IsObject)
			{
				document.Internals.AddObject(container);
				this.written[node] = container;
			}

			if (container is PdfArray array)
			{
				node.Items?.ForEach(item => array.Elements.Add(this.ToItem(item, depth + 1)));
				Array.ForEach(node.Numbers ?? [], number => array.Elements.Add(new PdfReal(number)));
			}
			else
			{
				var dictionary = (PdfDictionary)container;
				node.Entries!.ForEach(entry => dictionary.Elements[entry.Key] = this.ToItem(entry.Value, depth + 1));
				if (node.Stream != null)
				{
					dictionary.CreateStream(node.Stream);
				}
			}

			return node.IsObject ? container.Reference! : container;
		}
	}
}
