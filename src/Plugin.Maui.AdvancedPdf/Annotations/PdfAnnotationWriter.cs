// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationWriter.cs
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

using System.Globalization;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Plugin.Maui.AdvancedPdf.Signing;
using Plugin.Maui.AdvancedPdf.Text;

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// Writes annotations in a document with FreePDF: the ones added and changed, with how they look
/// (<see cref="PdfAnnotationArt"/>) for the other readers. The annotations not changed stay as they are.
/// </summary>
/// <param name="document">The document, open to be changed.</param>
/// <param name="font">The font of the app for the texts out of Windows-1252, prepared; <see langword="null"/> without one.</param>
internal sealed class PdfAnnotationWriter(PdfDocument document, string? font)
{
	/// <summary>
	/// The flag of the annotations printed with their page.
	/// </summary>
	private const int PrintFlag = 4;

	/// <summary>
	/// The flags of the annotations not to change: read only, and locked. The library writes the second one.
	/// </summary>
	private const int ReadOnlyFlag = 64, LockedFlag = 128;

	/// <summary>
	/// The pages that use each list of annotations: a file can share one among some pages.
	/// </summary>
	private Dictionary<PdfArray, int>? listUses;

	/// <summary>
	/// Gets a value indicating whether a text was written without how it looks: letters out of Windows-1252, and no font.
	/// </summary>
	public bool LacksFont { get; private set; }

	/// <summary>
	/// Writes the changes.
	/// </summary>
	/// <param name="changes">The changes.</param>
	/// <returns>
	/// Gives the annotations as they are in the document, once it is written; <see langword="null"/> when the document is not
	/// the one the annotations were read from (nothing is changed then).
	/// </returns>
	public Func<List<PdfAnnotationOrigin>>? Write(PdfAnnotationChanges changes)
	{
		if (changes.PageCount > 0 && changes.PageCount != document.PageCount)
		{
			return null;
		}

		// Every annotation of the file found first, by its place: the places change with the first one removed
		var found = new Dictionary<PdfAnnotationOrigin, PdfDictionary>();
		foreach (PdfAnnotationOrigin origin in changes.Removed.Concat(changes.Kept).Concat(changes.Written.Where(item => item.Origin != null).Select(item => item.Origin!)))
		{
			int page = origin.Annotation.Page;
			PdfArray? list = page <= document.PageCount ? document.Pages[page - 1].Elements.GetArray("/Annots") : null;
			if (list == null || origin.Index >= list.Elements.Count || PdfAnnotationReader.Resolve(list.Elements[origin.Index]) is not PdfDictionary dictionary || PdfAnnotationReader.MarkOf(dictionary) != origin.Mark)
			{
				return null;
			}

			found[origin] = dictionary;
		}

		if (changes.Removed.Count > 0)
		{
			this.Remove([.. changes.Removed.Select(origin => (origin.Annotation, found[origin]))], found, changes.Taken);
		}

		// The ones with an annotation of their own: another one with the same name is not theirs
		var used = new HashSet<PdfDictionary>(found.Values, ReferenceEqualityComparer.Instance);
		var restorer = new PdfAnnotationRemains.Restorer(document);
		var names = new Dictionary<int, Dictionary<string, PdfDictionary>>();
		var written = new List<(PdfAnnotation Annotation, PdfDictionary Dictionary)>(changes.Kept.Select(origin => (origin.Annotation, found[origin])));
		foreach ((PdfAnnotation annotation, PdfAnnotationOrigin? origin) in changes.Written)
		{
			PdfPage page = document.Pages[annotation.Page - 1];
			PdfDictionary dictionary;
			PdfAnnotation? before = origin?.Annotation;
			if (origin != null)
			{
				dictionary = found[origin];
			}
			else if (changes.Remains?.GetValueOrDefault(annotation.Id) is { } remains && remains.Annotation.Kind == annotation.Kind && remains.Annotation.Page == annotation.Page)
			{
				// Removed by a saving, then back: as it was, with the answers to it
				PdfArray list = this.OwnList(page, create: true)!;
				dictionary = restorer.Write(remains, page, list, PlaceOf(annotation, list));
				before = remains.Annotation;
			}
			else if (Named(annotation) is { } same)
			{
				// Already there: the file shown was replaced by a copy the app saved
				dictionary = same;
			}
			else
			{
				dictionary = new PdfDictionary(document);
				document.Internals.AddObject(dictionary);
				PdfArray list = this.OwnList(page, create: true)!;
				list.Elements.Insert(PlaceOf(annotation, list), dictionary.Reference!);
			}

			used.Add(dictionary);
			this.Fill(dictionary, annotation, before, page);
			written.Add((annotation, dictionary));
		}

		restorer.Tie(id => written.Find(item => item.Annotation.Id == id).Dictionary);

		// Over the others, but one that came back under some of them
		int PlaceOf(PdfAnnotation annotation, PdfArray list)
		{
			if (changes.Above?.GetValueOrDefault(annotation.Id) is { } above && found.TryGetValue(above, out PdfDictionary? next))
			{
				for (int i = 0; i < list.Elements.Count; i++)
				{
					if (ReferenceEquals(PdfAnnotationReader.Resolve(list.Elements[i]), next))
					{
						return i;
					}
				}
			}

			return list.Elements.Count;
		}

		// The annotations of a page by their names, looked for only for the ones added
		PdfDictionary? Named(PdfAnnotation annotation)
		{
			if (!names.TryGetValue(annotation.Page, out Dictionary<string, PdfDictionary>? known))
			{
				names[annotation.Page] = known = new(StringComparer.Ordinal);
				foreach (PdfItem item in document.Pages[annotation.Page - 1].Elements.GetArray("/Annots")?.Elements ?? Enumerable.Empty<PdfItem>())
				{
					if (PdfAnnotationReader.Resolve(item) is PdfDictionary other && !used.Contains(other) && PdfAnnotationReader.KindOf(other) != null && PdfAnnotationReader.NameIn(other) is { Length: > 0 } name)
					{
						known.TryAdd(name, other);
					}
				}
			}

			return known.GetValueOrDefault(annotation.Id) is { } same && !used.Contains(same) ? same : null;
		}

		return () =>
		[
			.. written.GroupBy(item => item.Annotation.Page).SelectMany(page =>
			{
				PdfArray? list = document.Pages[page.Key - 1].Elements.GetArray("/Annots");
				var places = new Dictionary<PdfDictionary, int>(ReferenceEqualityComparer.Instance);
				for (int i = 0; i < (list?.Elements.Count ?? 0); i++)
				{
					if (PdfAnnotationReader.Resolve(list!.Elements[i]) is PdfDictionary dictionary)
					{
						places[dictionary] = i;
					}
				}

				return page.Where(item => places.ContainsKey(item.Dictionary))
					.Select(item => new PdfAnnotationOrigin(item.Annotation, places[item.Dictionary], PdfAnnotationReader.MarkOf(item.Dictionary)));
			}),
		];
	}

	/// <summary>
	/// Removes from every page the annotations the library shows, to draw the pages without them.
	/// </summary>
	/// <param name="shown">The annotations read.</param>
	public void RemoveShown(IReadOnlyList<PdfAnnotationOrigin> shown)
	{
		foreach (IGrouping<int, PdfAnnotationOrigin> page in shown.GroupBy(origin => origin.Annotation.Page))
		{
			PdfArray list = this.OwnList(document.Pages[page.Key - 1], create: false)!;
			foreach (PdfAnnotationOrigin origin in page.OrderByDescending(origin => origin.Index))
			{
				list.Elements.RemoveAt(origin.Index);
			}
		}
	}

	/// <summary>
	/// Gives the list of the annotations of a page, to change it: a page that shares it with others gets one of its own.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="create">Whether a page without list gets one.</param>
	/// <returns>The list, or <see langword="null"/>.</returns>
	private PdfArray? OwnList(PdfPage page, bool create)
	{
		if (this.listUses == null)
		{
			this.listUses = new(ReferenceEqualityComparer.Instance);
			for (int i = 0; i < document.PageCount; i++)
			{
				if (document.Pages[i].Elements.GetArray("/Annots") is { } used)
				{
					this.listUses[used] = this.listUses.GetValueOrDefault(used) + 1;
				}
			}
		}

		PdfArray? list = page.Elements.GetArray("/Annots");
		bool shared = list != null && this.listUses.GetValueOrDefault(list) > 1;
		if (shared || (list == null && create))
		{
			var own = new PdfArray(document);
			if (list != null)
			{
				this.listUses[list]--;
				foreach (PdfItem item in list.Elements)
				{
					own.Elements.Add(item);
				}
			}

			page.Elements["/Annots"] = own;
			return own;
		}

		return list;
	}

	/// <summary>
	/// Removes annotations from the document, with their pop-ups and the answers to them, also when something else in the
	/// file refers to them: what they say must not stay there. An annotation of a kind the library shows that answers one of
	/// them stays, on its own.
	/// </summary>
	/// <param name="removed">The annotations, as they were read and as they are in the file.</param>
	/// <param name="found">Every annotation read, as it is in the file.</param>
	/// <param name="taken">Receives a copy of what is removed; <see langword="null"/> when nobody needs it.</param>
	private void Remove(IReadOnlyList<(PdfAnnotation Annotation, PdfDictionary Dictionary)> removed, IReadOnlyDictionary<PdfAnnotationOrigin, PdfDictionary> found, List<PdfAnnotationRemains>? taken)
	{
		// The lists of the pages, each one once, and the annotations in them
		var lists = new HashSet<PdfArray>(ReferenceEqualityComparer.Instance);
		var all = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
		List<PdfDictionary> ordered = [];
		for (int i = 0; i < document.PageCount; i++)
		{
			if (document.Pages[i].Elements.GetArray("/Annots") is { } list && lists.Add(list))
			{
				ordered.AddRange(list.Elements.Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>().Where(all.Add));
			}
		}

		// What belongs to each annotation: its pop-up, the answers to it, the answers to those
		ILookup<PdfDictionary, PdfDictionary> attached = ordered
			.Select(item => (Item: item, To: PdfAnnotationReader.Resolve(item.Elements[IsPopup(item) ? "/Parent" : "/IRT"]) as PdfDictionary))
			.Where(pair => pair.To != null)
			.ToLookup(pair => pair.To!, pair => pair.Item, (IEqualityComparer<PdfDictionary>)ReferenceEqualityComparer.Instance);
		var gone = new HashSet<PdfDictionary>(removed.Select(item => item.Dictionary), ReferenceEqualityComparer.Instance);
		List<(PdfAnnotation Annotation, PdfDictionary Dictionary, List<PdfDictionary> With)> groups = [];
		foreach ((PdfAnnotation annotation, PdfDictionary dictionary) in removed)
		{
			List<PdfDictionary> with = [];
			var waiting = new Queue<PdfDictionary>([dictionary]);
			while (waiting.TryDequeue(out PdfDictionary? next))
			{
				// A pop-up may not tell whose it is
				IEnumerable<PdfDictionary> others = PdfAnnotationReader.Resolve(next.Elements["/Popup"]) is PdfDictionary popup && all.Contains(popup) && IsPopup(popup) ? attached[next].Append(popup) : attached[next];
				foreach (PdfDictionary other in others)
				{
					if (gone.Contains(other))
					{
						continue;
					}

					if (PdfAnnotationReader.KindOf(other) is not (null or PdfAnnotationKind.Note) || PdfAnnotationReader.NameOf(other.Elements["/Subtype"]) is "/Widget" or "/Link")
					{
						other.Elements.Remove("/IRT");
						other.Elements.Remove("/RT");
					}
					else
					{
						gone.Add(other);
						with.Add(other);
						waiting.Enqueue(other);
					}
				}
			}

			groups.Add((annotation, dictionary, with));
		}

		if (taken != null)
		{
			// There is a limit to what is copied: first what the library cannot write again by itself
			var names = new Dictionary<PdfDictionary, string>(ReferenceEqualityComparer.Instance);
			foreach ((PdfAnnotationOrigin origin, PdfDictionary dictionary) in found)
			{
				names[dictionary] = origin.Annotation.Id;
			}

			var copier = new PdfAnnotationRemains.Copier(all, names);
			taken.AddRange(groups.OrderBy(group => group.With.Count == 0).Select(group => copier.Copy(group.Annotation, group.Dictionary, group.With)).OfType<PdfAnnotationRemains>());
		}

		foreach (PdfArray list in lists)
		{
			PdfItem[] left = [.. list.Elements.Where(item => PdfAnnotationReader.Resolve(item) is not PdfDictionary dictionary || !gone.Contains(dictionary))];
			if (left.Length < list.Elements.Count)
			{
				list.Elements.Clear();
				Array.ForEach(left, list.Elements.Add);
			}
		}

		// Empty for what still refers to them: the structure of the document, an answer elsewhere
		foreach (PdfDictionary dictionary in gone)
		{
			dictionary.Elements.Clear();
			if (dictionary.Stream != null)
			{
				dictionary.Stream.Value = [];
			}
		}

		static bool IsPopup(PdfDictionary item) => PdfAnnotationReader.NameOf(item.Elements["/Subtype"]) == "/Popup";
	}

	/// <summary>
	/// Writes an annotation in its dictionary. Of one read from the file only what changed is written: the rest can say more
	/// than what the library reads (a text marked at an angle, the dashes of a border).
	/// </summary>
	/// <param name="dictionary">The dictionary, new or read from the file.</param>
	/// <param name="annotation">The annotation.</param>
	/// <param name="before">The annotation as it was in the file, or <see langword="null"/> to write all of it.</param>
	/// <param name="page">Its page.</param>
	private void Fill(PdfDictionary dictionary, PdfAnnotation annotation, PdfAnnotation? before, PdfPage page)
	{
		PdfDictionary.DictionaryElements elements = dictionary.Elements;
		DateTimeOffset changedAt = annotation.ModifiedAt ?? DateTimeOffset.Now;
		if (before == null)
		{
			foreach (string key in new[] { "/AP", "/AS", "/RC", "/DS", "/RD", "/BE", "/Border", "/BS", "/CL", "/IC", "/IT", "/QuadPoints" })
			{
				elements.Remove(key);
			}

			elements["/Type"] = new PdfName("/Annot");
			elements["/Subtype"] = new PdfName(annotation.Kind switch
			{
				PdfAnnotationKind.Note => "/Text",
				PdfAnnotationKind.Rectangle => "/Square",
				PdfAnnotationKind.Ellipse => "/Circle",
				PdfAnnotationKind.Arrow => "/Line",
				_ => $"/{annotation.Kind}",
			});
			elements["/F"] = new PdfInteger(PrintFlag | (annotation.IsLocked ? LockedFlag : 0));
			elements["/CreationDate"] = Date(changedAt);
			if (page.Reference != null)
			{
				elements["/P"] = page.Reference;
			}

			if (annotation.Kind == PdfAnnotationKind.Note)
			{
				elements["/Name"] = new PdfName("/Note");
			}
		}
		else if (annotation.IsLocked != before.IsLocked)
		{
			int flags = PdfAnnotationReader.FlagsOf(dictionary);
			elements["/F"] = new PdfInteger(annotation.IsLocked ? flags | LockedFlag : flags & ~(ReadOnlyFlag | LockedFlag));
		}

		elements["/NM"] = Text(annotation.Id);
		elements["/M"] = Date(changedAt);
		if (before == null || annotation.Text != before.Text)
		{
			elements["/Contents"] = Text(annotation.Text);
			elements.Remove("/RC");
		}

		if (before == null || annotation.Author != before.Author)
		{
			SetOrRemove(elements, "/T", string.IsNullOrEmpty(annotation.Author) ? null : Text(annotation.Author));
		}

		if (before == null || LooksDifferent(annotation, before))
		{
			this.FillLook(dictionary, annotation, before, PdfSignatureDocument.SpaceOf(page));
		}
	}

	/// <summary>
	/// Writes where an annotation is and how it looks.
	/// </summary>
	/// <param name="dictionary">The dictionary.</param>
	/// <param name="annotation">The annotation.</param>
	/// <param name="before">The annotation as it was in the file, or <see langword="null"/> to write all of it.</param>
	/// <param name="space">The space of the page.</param>
	private void FillLook(PdfDictionary dictionary, PdfAnnotation annotation, PdfAnnotation? before, PdfPageSpace space)
	{
		PdfDictionary.DictionaryElements elements = dictionary.Elements;
		bool colored = before == null || !annotation.Color.Equals(before.Color);
		bool filled = before == null || !Equals(annotation.FillColor, before.FillColor);
		bool placed = before == null || !SamePlace(annotation, before);
		if (before == null || !annotation.Opacity.Equals(before.Opacity))
		{
			SetOrRemove(elements, "/CA", annotation.Opacity < 1 ? new PdfReal(annotation.Opacity) : null);
		}

		// The rectangle is the one of what is drawn, without margins
		PdfAnnotationArt art = PdfAnnotationArt.Of(annotation);
		elements["/Rect"] = Rectangle(space, art.Bounds);
		elements.Remove("/RD");
		switch (annotation.Kind)
		{
			case PdfAnnotationKind.Highlight or PdfAnnotationKind.Underline or PdfAnnotationKind.StrikeOut or PdfAnnotationKind.Squiggly when placed:
				// The corners in the order of the readers: top left, top right, bottom left, bottom right
				elements["/QuadPoints"] = this.Numbers(annotation.Areas.SelectMany(area => new[] { area.Location, new Point(area.Right, area.Top), new Point(area.Left, area.Bottom), new Point(area.Right, area.Bottom) }).SelectMany(point => User(space, point)));
				break;
			case PdfAnnotationKind.Ink when placed:
				elements["/InkList"] = new PdfArray(document, [.. annotation.Strokes.Select(stroke => (PdfItem)this.Numbers(stroke.SelectMany(point => User(space, point))))]);
				break;
			case PdfAnnotationKind.Line or PdfAnnotationKind.Arrow:
				bool arrow = annotation.Kind == PdfAnnotationKind.Arrow;
				if (before == null)
				{
					elements["/LE"] = new PdfArray(document, new PdfName("/None"), new PdfName(arrow ? "/ClosedArrow" : "/None"));
				}

				if (placed)
				{
					// An arrow of the file that points to its start keeps its ends
					bool back = arrow && !PdfAnnotationReader.IsArrow(dictionary, 1);
					elements["/L"] = this.Numbers([.. User(space, back ? annotation.End : annotation.Start), .. User(space, back ? annotation.Start : annotation.End)]);
				}

				if (arrow && colored)
				{
					elements["/IC"] = this.Values(annotation.Color);
				}

				break;
			case PdfAnnotationKind.FreeText:
				// The text with styles and the line to what it speaks of are not drawn
				foreach (string key in new[] { "/RC", "/DS", "/CL", "/IT" })
				{
					elements.Remove(key);
				}

				elements["/DA"] = new PdfString(string.Create(CultureInfo.InvariantCulture, $"/Helv {annotation.FontSize:0.##} Tf {ColorValues(annotation.Color)} rg"));
				if (filled)
				{
					SetOrRemove(elements, "/C", annotation.FillColor is { } back ? this.Values(back) : null);
				}

				break;
			case PdfAnnotationKind.Rectangle or PdfAnnotationKind.Ellipse when filled:
				SetOrRemove(elements, "/IC", annotation.FillColor is { } fill ? this.Values(fill) : null);
				break;
		}

		if (colored && annotation.Kind != PdfAnnotationKind.FreeText)
		{
			elements["/C"] = this.Values(annotation.Color);
		}

		if (!annotation.IsMarkup && annotation.Kind != PdfAnnotationKind.Note && (before == null || !annotation.Thickness.Equals(before.Thickness)))
		{
			// The other entries of the border stay: its dashes
			var style = new PdfDictionary(document);
			style.Elements["/Type"] = new PdfName("/Border");
			style.Elements["/S"] = new PdfName("/S");
			if (PdfAnnotationReader.Resolve(elements["/BS"]) is PdfDictionary old)
			{
				foreach (string key in old.Elements.Keys)
				{
					style.Elements[key] = old.Elements[key];
				}
			}

			style.Elements["/W"] = new PdfReal(annotation.Thickness);
			elements["/BS"] = style;
			elements.Remove("/Border");
		}

		elements.Remove("/AP");
		elements.Remove("/AS");
		if (this.Appearance(art, space) is { } form)
		{
			var appearance = new PdfDictionary(document);
			appearance.Elements["/N"] = form.Reference!;
			elements["/AP"] = appearance;
		}
	}

	/// <summary>
	/// Tells whether two annotations are in the same place.
	/// </summary>
	/// <param name="one">An annotation.</param>
	/// <param name="other">The other one.</param>
	/// <returns><see langword="true"/> when they are.</returns>
	private static bool SamePlace(PdfAnnotation one, PdfAnnotation other)
		=> one.Bounds == other.Bounds && one.Start == other.Start && one.End == other.End
			&& (ReferenceEquals(one.Areas, other.Areas) || one.Areas.SequenceEqual(other.Areas))
			&& (ReferenceEquals(one.Strokes, other.Strokes) || (one.Strokes.Count == other.Strokes.Count && one.Strokes.Zip(other.Strokes).All(pair => pair.First.SequenceEqual(pair.Second))));

	/// <summary>
	/// Tells whether an annotation is drawn in another way than before.
	/// </summary>
	/// <param name="now">The annotation.</param>
	/// <param name="before">The annotation before.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	private static bool LooksDifferent(PdfAnnotation now, PdfAnnotation before)
		=> !SamePlace(now, before) || !now.Color.Equals(before.Color) || !Equals(now.FillColor, before.FillColor)
			|| !now.Opacity.Equals(before.Opacity) || !now.Thickness.Equals(before.Thickness)
			|| (now.Kind == PdfAnnotationKind.FreeText && (now.Text != before.Text || !now.FontSize.Equals(before.FontSize)));

	/// <summary>
	/// Makes the drawing of an annotation for the other readers: in the coordinates of the page as seen, which its matrix
	/// turns to the ones of the page, so that it is upright also on a rotated page.
	/// </summary>
	/// <param name="art">How the annotation looks.</param>
	/// <param name="space">The space of the page.</param>
	/// <returns>The drawing, or <see langword="null"/> when its text cannot be written with the fonts there are.</returns>
	private PdfDictionary? Appearance(PdfAnnotationArt art, PdfPageSpace space)
	{
		var content = new StringBuilder("/G0 gs 1 j 1 J\n");
		for (int i = 0; i < art.Paths.Count; i++)
		{
			PdfArtPath path = art.Paths[i];
			bool fills = path.Fill is { Alpha: > 0 };
			bool strokes = path is { Stroke.Alpha: > 0, Width: > 0 };
			if (!fills && !strokes)
			{
				continue;
			}

			// The pieces of a stroke are one path here: the opacity is of each path, and would show where two of them meet
			bool goesOn = i > 0 && SameLine(art.Paths[i - 1], path), ends = i + 1 == art.Paths.Count || !SameLine(path, art.Paths[i + 1]);
			if (fills)
			{
				content.Append(ColorValues(path.Fill!)).Append(" rg\n");
			}

			if (strokes && !goesOn)
			{
				content.Append(ColorValues(path.Stroke!)).Append(" RG ").Append(Value(path.Width)).Append(" w\n");
			}

			foreach (PdfArtStep step in goesOn && path.Steps[0].Point == art.Paths[i - 1].Steps[^1].Point ? path.Steps.Skip(1) : path.Steps)
			{
				_ = step.Verb switch
				{
					PdfArtVerb.Move => Add(content, step.Point).Append(" m\n"),
					PdfArtVerb.Line => Add(content, step.Point).Append(" l\n"),
					PdfArtVerb.Curve => Add(Add(Add(content, step.Control1).Append(' '), step.Control2).Append(' '), step.Point).Append(" c\n"),
					_ => content.Append("h\n"),
				};
			}

			content.Append(fills && strokes ? "B\n" : fills ? "f\n" : ends ? "S\n" : string.Empty);
		}

		var resources = new PdfDictionary(document);
		var state = new PdfDictionary(document);
		state.Elements["/CA"] = new PdfReal(art.Opacity);
		state.Elements["/ca"] = new PdfReal(art.Opacity);
		if (art.Multiplies)
		{
			state.Elements["/BM"] = new PdfName("/Multiply");
		}

		resources.Elements["/ExtGState"] = this.Single("/G0", state);
		if (art.Texts.Count > 0)
		{
			byte[]?[] lines = [.. art.Texts.Select(text => PdfAnnotationText.Encode(text.Text))];
			if (lines.All(line => line != null))
			{
				for (int i = 0; i < lines.Length; i++)
				{
					PdfArtText text = art.Texts[i];

					// The page as seen goes down: the letters are turned up again
					content.Append(CultureInfo.InvariantCulture, $"BT /Helv {Value(text.Size)} Tf {ColorValues(text.Color)} rg 1 0 0 -1 {Value(text.X)} {Value(text.Baseline)} Tm <{Convert.ToHexString(lines[i]!)}> Tj ET\n");
				}

				var helvetica = new PdfDictionary(document);
				helvetica.Elements["/Type"] = new PdfName("/Font");
				helvetica.Elements["/Subtype"] = new PdfName("/Type1");
				helvetica.Elements["/BaseFont"] = new PdfName("/Helvetica");
				helvetica.Elements["/Encoding"] = new PdfName("/WinAnsiEncoding");
				resources.Elements["/Font"] = this.Single("/Helv", helvetica);
			}
			else if (this.EmbeddedTexts(art) is { } texts)
			{
				content.Append(CultureInfo.InvariantCulture, $"q 1 0 0 -1 {Value(art.Bounds.X)} {Value(art.Bounds.Bottom)} cm /T0 Do Q\n");
				var forms = new PdfDictionary(document);
				forms.Elements["/T0"] = texts.Reference!;
				resources.Elements["/XObject"] = forms;
			}
			else
			{
				this.LacksFont = true;
				return null;
			}
		}

		var form = new PdfDictionary(document);
		form.Elements["/Type"] = new PdfName("/XObject");
		form.Elements["/Subtype"] = new PdfName("/Form");
		form.Elements["/BBox"] = this.Numbers([art.Bounds.Left, art.Bounds.Top, art.Bounds.Right, art.Bounds.Bottom]);
		(double m11, double m12, double m21, double m22, double x, double y) = space.DisplayToUser();
		form.Elements["/Matrix"] = this.Numbers([m11, m12, m21, m22, x, y]);
		form.Elements["/Resources"] = resources;

		// The colors mix with the page as one drawing
		var group = new PdfDictionary(document);
		group.Elements["/S"] = new PdfName("/Transparency");
		form.Elements["/Group"] = group;
		form.CreateStream(Encoding.ASCII.GetBytes(content.ToString())).Zip();
		document.Internals.AddObject(form);
		return form;
	}

	/// <summary>
	/// Tells whether two paths are lines drawn in the same way.
	/// </summary>
	/// <param name="one">A path.</param>
	/// <param name="other">The other one.</param>
	/// <returns><see langword="true"/> when they are.</returns>
	private static bool SameLine(PdfArtPath one, PdfArtPath other)
		=> one is { Fill: null, Stroke: { } color } && other is { Fill: null, Stroke: { } next } && color.Equals(next) && one.Width.Equals(other.Width);

	/// <summary>
	/// Draws the lines of a text with the font of the app, embedded by FreePDF.
	/// </summary>
	/// <param name="art">How the annotation looks.</param>
	/// <returns>The drawing: from the bottom left corner of the annotation, upwards; <see langword="null"/> without a font.</returns>
	private PdfDictionary? EmbeddedTexts(PdfAnnotationArt art)
	{
		XFont? face = null;
		try
		{
			face = font == null ? null : new XFont(font, 10);
		}
		catch (InvalidOperationException)
		{
			// A name that no resolver of the app knows
		}

		if (face == null)
		{
			return null;
		}

		// FreePDF gives its drawings only through a page: a page made for it, then removed
		PdfPage scratch = document.AddPage();
		using var form = new XForm(document, new XSize(Math.Max(1, art.Bounds.Width), Math.Max(1, art.Bounds.Height)));
		using (XGraphics graphics = XGraphics.FromForm(form))
		{
			foreach (PdfArtText text in art.Texts)
			{
				// The library measures these letters without the font: a line that comes out wider than its box is made smaller
				double room = art.Bounds.Right - text.X, width = graphics.MeasureString(text.Text, new XFont(font!, text.Size)).Width;
				double size = width > room && room > 0 ? Math.Max(1, text.Size * room / width) : text.Size;
				Color color = text.Color;
				var brush = new XSolidBrush(XColor.FromArgb((int)(art.Opacity * 255), (int)(color.Red * 255), (int)(color.Green * 255), (int)(color.Blue * 255)));
				graphics.DrawString(text.Text, new XFont(font!, size), brush, text.X - art.Bounds.X, text.Baseline - art.Bounds.Y);
			}
		}

		using (XGraphics graphics = XGraphics.FromPdfPage(scratch))
		{
			graphics.DrawImage(form, 0, 0);
		}

		PdfDictionary forms = scratch.Elements.GetDictionary("/Resources")!.Elements.GetDictionary("/XObject")!;
		var drawn = (PdfDictionary)PdfAnnotationReader.Resolve(forms.Elements.Values.First())!;
		document.Pages.Remove(scratch);
		return drawn;
	}

	/// <summary>
	/// Makes a dictionary of one entry.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	/// <returns>The dictionary.</returns>
	private PdfDictionary Single(string key, PdfItem value)
	{
		var dictionary = new PdfDictionary(document);
		dictionary.Elements[key] = value;
		return dictionary;
	}

	/// <summary>
	/// Writes a color as its three values; none when it is transparent.
	/// </summary>
	/// <param name="color">The color.</param>
	/// <returns>The values.</returns>
	private PdfArray Values(Color color) => color.Alpha <= 0 ? new PdfArray(document) : this.Numbers([color.Red, color.Green, color.Blue]);

	/// <summary>
	/// Writes some numbers.
	/// </summary>
	/// <param name="values">The numbers.</param>
	/// <returns>The array.</returns>
	private PdfArray Numbers(IEnumerable<double> values) => new(document, [.. values.Select(value => (PdfItem)new PdfReal(Math.Round(value, 3)))]);

	/// <summary>
	/// Gives a point in the space of the page.
	/// </summary>
	/// <param name="space">The space.</param>
	/// <param name="point">The point on the page as seen.</param>
	/// <returns>Its two coordinates.</returns>
	private static double[] User(PdfPageSpace space, Point point)
	{
		(double x, double y) = space.ToUser(point.X, point.Y);
		return [x, y];
	}

	/// <summary>
	/// Gives an area in the space of the page.
	/// </summary>
	/// <param name="space">The space.</param>
	/// <param name="area">The area on the page as seen.</param>
	/// <returns>The rectangle.</returns>
	private static PdfRectangle Rectangle(PdfPageSpace space, Rect area)
	{
		double[] first = User(space, area.Location);
		double[] second = User(space, new Point(area.Right, area.Bottom));
		return new(new XPoint(Math.Min(first[0], second[0]), Math.Min(first[1], second[1])), new XPoint(Math.Max(first[0], second[0]), Math.Max(first[1], second[1])));
	}

	/// <summary>
	/// Writes an entry, or removes it.
	/// </summary>
	/// <param name="elements">The entries.</param>
	/// <param name="key">The key.</param>
	/// <param name="value">The value, or <see langword="null"/>.</param>
	private static void SetOrRemove(PdfDictionary.DictionaryElements elements, string key, PdfItem? value)
	{
		if (value == null)
		{
			elements.Remove(key);
		}
		else
		{
			elements[key] = value;
		}
	}

	/// <summary>
	/// Writes a text, in Unicode.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The item.</returns>
	private static PdfString Text(string text) => new(text, PdfStringEncoding.Unicode);

	/// <summary>
	/// Writes a date.
	/// </summary>
	/// <param name="date">The date.</param>
	/// <returns>The item.</returns>
	private static PdfString Date(DateTimeOffset date)
	{
		string zone = date.ToString("zzz", CultureInfo.InvariantCulture).Replace(':', '\'');
		return new($"D:{date.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}{zone}'");
	}

	/// <summary>
	/// Writes the three values of a color in a content.
	/// </summary>
	/// <param name="color">The color.</param>
	/// <returns>The values.</returns>
	private static string ColorValues(Color color) => $"{Value(color.Red)} {Value(color.Green)} {Value(color.Blue)}";

	/// <summary>
	/// Writes a number in a content.
	/// </summary>
	/// <param name="value">The number.</param>
	/// <returns>The number.</returns>
	private static string Value(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

	/// <summary>
	/// Writes a point in a content.
	/// </summary>
	/// <param name="content">The content.</param>
	/// <param name="point">The point.</param>
	/// <returns>The same content.</returns>
	private static StringBuilder Add(StringBuilder content, Point point) => content.Append(Value(point.X)).Append(' ').Append(Value(point.Y));
}
