// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureDocument.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-19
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
using Plugin.Maui.AdvancedPdf.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// The document being signed, as a placement (<see cref="IPdfSignaturePlacement"/>) sees it: its pages, the fields of
/// its form and the annotations of its pages, with their areas on the pages as they are seen; it can add a page and
/// remove a field or an annotation.
/// </summary>
public sealed class PdfSignatureDocument
{
	/// <summary>
	/// The document of FreePDF.
	/// </summary>
	private readonly PdfDocument document;

	/// <summary>
	/// The deepest tree of fields read (a malformed file may have a loop).
	/// </summary>
	private const int MaxDepth = 32;

	/// <summary>
	/// The longest full name of a field, and the most places of fields read.
	/// </summary>
	private const int MaxName = 4096, MaxPlaces = 100_000;

	/// <summary>
	/// The name of the data of the library in the page-piece dictionaries of the pages.
	/// </summary>
	private const string PieceName = "/PluginMauiAdvancedPdf";

	/// <summary>
	/// The fields, read when first asked; <see langword="null"/> again after a change.
	/// </summary>
	private List<PdfFormField>? fields;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfSignatureDocument"/> class.
	/// </summary>
	/// <param name="document">The document of FreePDF, open to be changed.</param>
	internal PdfSignatureDocument(PdfDocument document)
	{
		this.document = document;
	}

	/// <summary>
	/// Gets the number of pages.
	/// </summary>
	public int PageCount => this.document.PageCount;

	/// <summary>
	/// Gets the fields of the form, one per page where each is shown, in the order of the form.
	/// </summary>
	public IReadOnlyList<PdfFormField> Fields => this.fields ??= this.ReadFields();

	/// <summary>
	/// Gives the size of a page as it is seen: its visible part (the crop box), after its rotation.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The size, in points.</returns>
	/// <exception cref="ArgumentOutOfRangeException">There is no such page.</exception>
	public Size GetPageSize(int page)
	{
		PdfSize size = SpaceOf(this.PageAt(page)).DisplaySize;
		return new(size.Width, size.Height);
	}

	/// <summary>
	/// Gives the annotations of a page.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The annotations, in the order of the page.</returns>
	/// <exception cref="ArgumentOutOfRangeException">There is no such page.</exception>
	public IReadOnlyList<PdfPageAnnotation> GetAnnotations(int page)
	{
		PdfPage pdfPage = this.PageAt(page);
		PdfPageSpace space = SpaceOf(pdfPage);
		List<PdfPageAnnotation> annotations = [];
		PdfArray? items = pdfPage.Elements.GetArray("/Annots");
		for (int i = 0; i < (items?.Elements.Count ?? 0); i++)
		{
			if (Resolve(items!.Elements[i]) is PdfDictionary annotation)
			{
				annotations.Add(new(
					page,
					annotation.Elements.GetName("/Subtype").TrimStart('/'),
					annotation.Elements.GetString("/NM"),
					annotation.Elements.GetString("/Contents"),
					AreaOf(annotation, space),
					annotation));
			}
		}

		return annotations;
	}

	/// <summary>
	/// Adds a page at the end, empty.
	/// </summary>
	/// <param name="size">The size of the page, in points.</param>
	/// <returns>The new page, from 1.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The size is not positive.</exception>
	public int AddPage(Size size)
	{
		if (!(size.Width > 0) || !(size.Height > 0) || double.IsInfinity(size.Width) || double.IsInfinity(size.Height))
		{
			throw new ArgumentOutOfRangeException(nameof(size), size, "The size of a page must be positive.");
		}

		PdfPage page = this.document.AddPage();
		page.Width = XUnit.FromPoint(size.Width);
		page.Height = XUnit.FromPoint(size.Height);
		return this.document.PageCount;
	}

	/// <summary>
	/// Removes a field from the form and from every page where it is shown (its parents too, when left without fields):
	/// what is drawn in its place stays as content of the page.
	/// </summary>
	/// <param name="field">The field, from <see cref="Fields"/>.</param>
	public void RemoveField(PdfFormField field)
	{
		ArgumentNullException.ThrowIfNull(field);
		List<PdfDictionary> widgets = WidgetsOf(field.Field, 0);
		foreach (PdfPage page in this.document.Pages)
		{
			PdfArray? annotations = page.Elements.GetArray("/Annots");
			foreach (PdfDictionary widget in widgets)
			{
				RemoveFrom(annotations, widget);
			}
		}

		PdfDictionary current = field.Field;
		for (int depth = 0; depth <= MaxDepth; depth++)
		{
			PdfDictionary? parent = current.Elements.GetDictionary("/Parent");
			PdfArray? siblings = parent != null ? parent.Elements.GetArray("/Kids") : this.FormFields();
			RemoveFrom(siblings, current);
			if (parent == null || (siblings?.Elements.Count ?? 0) > 0)
			{
				break;
			}

			current = parent;
		}

		this.fields = null;
	}

	/// <summary>
	/// Removes an annotation from its page, with its pop-up. The widget of a form field removes its field
	/// (<see cref="RemoveField"/>), so the form is not left with a field shown nowhere.
	/// </summary>
	/// <param name="annotation">The annotation, from <see cref="GetAnnotations"/>.</param>
	public void RemoveAnnotation(PdfPageAnnotation annotation)
	{
		ArgumentNullException.ThrowIfNull(annotation);
		if (annotation.Subtype == "Widget" && this.Fields.FirstOrDefault(f => Same(f.Widget, annotation.Dictionary)) is PdfFormField field)
		{
			this.RemoveField(field);
			return;
		}

		PdfArray? annotations = this.PageAt(annotation.Page).Elements.GetArray("/Annots");
		RemoveFrom(annotations, annotation.Dictionary);
		if (annotation.Dictionary.Elements.GetDictionary("/Popup") is PdfDictionary popup)
		{
			RemoveFrom(annotations, popup);
		}

		this.fields = null;
	}

	/// <summary>
	/// Gives the signatures of this library in the document, page by page, as recorded in the pages (<c>/PieceInfo</c>):
	/// where, when, by whom.
	/// </summary>
	/// <returns>The signatures.</returns>
	public IReadOnlyList<PdfSignatureInfo> GetSignatures()
	{
		List<PdfSignatureInfo> signatures = [];
		for (int page = 1; page <= this.PageCount; page++)
		{
			signatures.AddRange(this.ReadRecords(page).Select(record => record.Info));
		}

		return signatures;
	}

	/// <summary>
	/// Gives the areas already signed on a page, in points on the page as seen: the signatures of this library
	/// (<see cref="GetSignatures"/>) and the signature fields with a digital signature. Signatures drawn by other tools
	/// are content of the page and are not known.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The areas.</returns>
	public IReadOnlyList<Rect> GetSignedAreas(int page)
	{
		List<Rect> areas = [.. this.ReadRecords(page).Select(record => record.Info.Area)];
		areas.AddRange(this.Fields.Where(f => f.IsSignature && f.IsSigned && f.Page == page && f.Area.Width > 0).Select(f => f.Area));
		return areas;
	}

	/// <summary>
	/// Tells whether an area covers a signature already on its page (<see cref="GetSignedAreas"/>): a new signature there
	/// would be drawn over it. Areas that only touch do not overlap.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="area">The area, in points on the page as seen.</param>
	/// <returns><see langword="true"/> when the area overlaps a signature.</returns>
	public bool IsAreaSigned(int page, Rect area) => page >= 1 && page <= this.PageCount && this.GetSignedAreas(page).Any(signed => Overlap(signed, area));

	/// <summary>
	/// Removes a signature of this library from its page: its drawing (the content it added to the page, nothing else of
	/// the page) and its record. The document is changed only when written by the signer.
	/// </summary>
	/// <param name="signature">The signature, from <see cref="GetSignatures"/>.</param>
	/// <returns><see langword="true"/> when the signature was found and removed.</returns>
	public bool RemoveSignature(PdfSignatureInfo signature)
	{
		ArgumentNullException.ThrowIfNull(signature);
		if (signature.Page < 1 || signature.Page > this.PageCount)
		{
			return false;
		}

		PdfPage page = this.PageAt(signature.Page);
		PdfArray? list = SignatureList(page);
		bool removed = false;
		for (int i = (list?.Elements.Count ?? 0) - 1; i >= 0; i--)
		{
			if (Resolve(list!.Elements[i]) is PdfDictionary record && record.Elements.GetString("/Id") == signature.Id)
			{
				list.Elements.RemoveAt(i);
				removed = true;
			}
		}

		// The content stream of the drawing, marked with the identifier when it was signed: one of a list, or the only
		// stream of the page (a list of one is written as the stream itself)
		byte[] marker = Marker(signature.Id);
		PdfItem? item = page.Elements["/Contents"];
		if (Resolve(item) is PdfArray contents)
		{
			for (int i = contents.Elements.Count - 1; i >= 0; i--)
			{
				if (IsMarked(contents.Elements[i], marker))
				{
					contents.Elements.RemoveAt(i);
					removed = true;
				}
			}
		}
		else if (item != null && IsMarked(item, marker))
		{
			page.Elements.Remove("/Contents");
			removed = true;
		}

		return removed;
	}

	/// <summary>
	/// Tells whether two areas overlap by more than half a point.
	/// </summary>
	/// <param name="first">An area.</param>
	/// <param name="second">The other area.</param>
	/// <returns><see langword="true"/> when they overlap.</returns>
	internal static bool Overlap(Rect first, Rect second)
		=> Math.Min(first.Right, second.Right) - Math.Max(first.Left, second.Left) > 0.5
			&& Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Top, second.Top) > 0.5;

	/// <summary>
	/// Records a signature just drawn: its content stream (the last one of the page) marked with a new identifier, and its
	/// data in the page-piece dictionary of the page, so it can be listed, avoided, removed or replaced later.
	/// </summary>
	/// <param name="target">Where it was drawn.</param>
	/// <param name="request">The request (signer, reason, place, time).</param>
	/// <param name="signedAt">The time of the signature.</param>
	/// <param name="fingerprint">The fingerprint of the document before the signature.</param>
	/// <returns>The signature recorded.</returns>
	internal PdfSignatureInfo RecordSignature(PdfSignatureTarget target, PdfSignRequest request, DateTimeOffset signedAt, string fingerprint)
	{
		string id = Guid.NewGuid().ToString("N")[..16];
		PdfPage page = this.PageAt(target.Page);

		// The drawing: FreePDF appended it as the last content stream of the page (the only one of an empty page)
		PdfItem? contents = Resolve(page.Elements["/Contents"]);
		PdfItem? last = contents is PdfArray streams && streams.Elements.Count > 0 ? streams.Elements[^1] : contents;
		if (Resolve(last) is PdfDictionary stream && stream.Stream?.UnfilteredValue is { } bytes)
		{
			byte[] marker = Marker(id);
			byte[] end = "\nEMC\n"u8.ToArray();
			byte[] marked = new byte[marker.Length + bytes.Length + end.Length];
			marker.CopyTo(marked, 0);
			bytes.CopyTo(marked, marker.Length);
			end.CopyTo(marked, marker.Length + bytes.Length);
			stream.Elements.Remove("/Filter");
			stream.Elements.Remove("/DecodeParms");
			stream.Stream.Value = marked;
		}

		Rect area = target.Area;
		var record = new PdfDictionary(this.document);
		record.Elements["/Id"] = new PdfString(id);
		record.Elements["/Rect"] = new PdfArray(this.document, new PdfReal(Math.Round(area.X, 2)), new PdfReal(Math.Round(area.Y, 2)), new PdfReal(Math.Round(area.Width, 2)), new PdfReal(Math.Round(area.Height, 2)));
		if (request.RecordSignedAt)
		{
			record.Elements["/SignedAt"] = new PdfString(signedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
		}

		record.Elements["/Fingerprint"] = new PdfString(fingerprint);
		SetText(record, "/Name", request.SignerName);
		SetText(record, "/Reason", request.Reason);
		SetText(record, "/Location", request.Location);
		SetText(record, "/Field", target.FieldName);

		PdfDictionary pieces = page.Elements.GetDictionary("/PieceInfo") ?? new PdfDictionary(this.document);
		PdfDictionary ours = pieces.Elements.GetDictionary(PieceName) ?? new PdfDictionary(this.document);
		PdfDictionary data = ours.Elements.GetDictionary("/Private") ?? new PdfDictionary(this.document);
		PdfArray list = data.Elements.GetArray("/Signatures") ?? new PdfArray(this.document);
		list.Elements.Add(record);
		data.Elements["/Signatures"] = list;
		ours.Elements["/Private"] = data;
		ours.Elements["/LastModified"] = new PdfDate(DateTimeOffset.Now);
		pieces.Elements[PieceName] = ours;
		page.Elements["/PieceInfo"] = pieces;
		return ReadRecord(record, target.Page) ?? new PdfSignatureInfo(id, target.Page, area);
	}

	/// <summary>
	/// Gives the list of the signatures recorded in a page, or <see langword="null"/>.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <returns>The list.</returns>
	private static PdfArray? SignatureList(PdfPage page)
		=> page.Elements.GetDictionary("/PieceInfo")?.Elements.GetDictionary(PieceName)?.Elements.GetDictionary("/Private")?.Elements.GetArray("/Signatures");

	/// <summary>
	/// Reads the signatures recorded in a page.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The records.</returns>
	private IEnumerable<(PdfSignatureInfo Info, PdfDictionary Record)> ReadRecords(int page)
	{
		PdfArray? list = SignatureList(this.PageAt(page));
		for (int i = 0; i < (list?.Elements.Count ?? 0); i++)
		{
			if (Resolve(list!.Elements[i]) is PdfDictionary record && ReadRecord(record, page) is { } info)
			{
				yield return (info, record);
			}
		}
	}

	/// <summary>
	/// Reads a record of a signature.
	/// </summary>
	/// <param name="record">The record.</param>
	/// <param name="page">Its page, from 1.</param>
	/// <returns>The signature, or <see langword="null"/> when the record is not valid.</returns>
	private static PdfSignatureInfo? ReadRecord(PdfDictionary record, int page)
	{
		if (Resolve(record.Elements["/Rect"]) is not PdfArray rect || rect.Elements.Count != 4)
		{
			return null;
		}

		double[] values = [.. Enumerable.Range(0, 4).Select(j => Number(rect.Elements[j]))];
		if (!values.All(double.IsFinite) || values[2] <= 0 || values[3] <= 0)
		{
			return null;
		}

		return new PdfSignatureInfo(record.Elements.GetString("/Id"), page, new Rect(values[0], values[1], values[2], values[3]))
		{
			SignedAt = DateTimeOffset.TryParse(record.Elements.GetString("/SignedAt"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTimeOffset at) ? at : null,
			SignerName = Text(record, "/Name"),
			Reason = Text(record, "/Reason"),
			Location = Text(record, "/Location"),
			FieldName = Text(record, "/Field"),
			DocumentFingerprint = Text(record, "/Fingerprint"),
		};
	}

	/// <summary>
	/// Writes a text of a record, in Unicode, when there is one.
	/// </summary>
	/// <param name="record">The record.</param>
	/// <param name="key">The key.</param>
	/// <param name="value">The text, or <see langword="null"/>.</param>
	private static void SetText(PdfDictionary record, string key, string? value)
	{
		if (!string.IsNullOrEmpty(value))
		{
			record.Elements[key] = new PdfString(value, PdfStringEncoding.Unicode);
		}
	}

	/// <summary>
	/// Reads a text of a record.
	/// </summary>
	/// <param name="record">The record.</param>
	/// <param name="key">The key.</param>
	/// <returns>The text, or <see langword="null"/> when missing.</returns>
	private static string? Text(PdfDictionary record, string key)
		=> record.Elements.ContainsKey(key) && record.Elements.GetString(key) is { Length: > 0 } value ? value : null;

	/// <summary>
	/// Gives the start of the content stream of a signature: a marked content with its identifier.
	/// </summary>
	/// <param name="id">The identifier.</param>
	/// <returns>The bytes.</returns>
	private static byte[] Marker(string id) => System.Text.Encoding.ASCII.GetBytes($"/PluginMauiAdvancedPdf <</Id ({id})>> BDC\n");

	/// <summary>
	/// Tells whether an item is a content stream that starts with a marker.
	/// </summary>
	/// <param name="item">The item (a stream, or a reference to it).</param>
	/// <param name="marker">The marker.</param>
	/// <returns><see langword="true"/> when it is the stream of the marker.</returns>
	private static bool IsMarked(PdfItem item, byte[] marker)
		=> Resolve(item) is PdfDictionary stream && stream.Stream?.UnfilteredValue is { } bytes && StartsWithMarker(bytes, marker);

	/// <summary>
	/// Tells whether a content stream starts with a marker, spaces aside.
	/// </summary>
	/// <param name="bytes">The content.</param>
	/// <param name="marker">The marker.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	private static bool StartsWithMarker(byte[] bytes, byte[] marker)
	{
		int start = 0;
		while (start < bytes.Length && bytes[start] is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t')
		{
			start++;
		}

		return bytes.AsSpan(start).StartsWith(marker);
	}

	/// <summary>
	/// Reads a number of an array.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns>The number, or not a number.</returns>
	private static double Number(PdfItem item) => Resolve(item) switch
	{
		PdfReal real => real.Value,
		PdfInteger integer => integer.Value,
		_ => double.NaN,
	};

	/// <summary>
	/// Gives a page of FreePDF.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The page.</returns>
	/// <exception cref="ArgumentOutOfRangeException">There is no such page.</exception>
	internal PdfPage PageAt(int page)
	{
		if (page < 1 || page > this.document.PageCount)
		{
			throw new ArgumentOutOfRangeException(nameof(page), page, $"The document has {this.document.PageCount} pages.");
		}

		return this.document.Pages[page - 1];
	}

	/// <summary>
	/// Gives the space of a page: from the user space of the PDF to the page as it is seen.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <returns>The space.</returns>
	internal static PdfPageSpace SpaceOf(PdfPage page)
	{
		// The visible part is the crop box within the media box (FreePDF gives the crop box as it is written)
		PdfRectangle media = page.MediaBox;
		PdfRectangle crop = page.EffectiveCropBoxReadOnly;
		double mediaLeft = Math.Min(media.X1, media.X2), mediaRight = Math.Max(media.X1, media.X2);
		double mediaBottom = Math.Min(media.Y1, media.Y2), mediaTop = Math.Max(media.Y1, media.Y2);
		double left = Math.Clamp(Math.Min(crop.X1, crop.X2), mediaLeft, mediaRight);
		double right = Math.Clamp(Math.Max(crop.X1, crop.X2), mediaLeft, mediaRight);
		double bottom = Math.Clamp(Math.Min(crop.Y1, crop.Y2), mediaBottom, mediaTop);
		double top = Math.Clamp(Math.Max(crop.Y1, crop.Y2), mediaBottom, mediaTop);
		if (right - left <= 0 || top - bottom <= 0)
		{
			(left, bottom, right, top) = (mediaLeft, mediaBottom, mediaRight, mediaTop);
		}

		return new(left, bottom, right, top, page.Rotate);
	}

	/// <summary>
	/// Gives the object an item stands for (the object of a reference).
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns>The object.</returns>
	private static PdfItem? Resolve(PdfItem? item) => item is PdfReference reference ? reference.Value : item;

	/// <summary>
	/// Tells whether two dictionaries are the same object of the file (FreePDF can replace the instance of an object
	/// with a typed one, so the indirect objects are compared by number).
	/// </summary>
	/// <param name="first">The first dictionary.</param>
	/// <param name="second">The second dictionary.</param>
	/// <returns><see langword="true"/> for the same object.</returns>
	private static bool Same(PdfItem? first, PdfDictionary second)
	{
		if (first is PdfReference reference)
		{
			return second.Reference != null && reference.ObjectID == second.Reference.ObjectID;
		}

		return first is PdfDictionary dictionary
			&& (ReferenceEquals(dictionary, second) || (dictionary.Reference != null && second.Reference != null && dictionary.Reference.ObjectID == second.Reference.ObjectID));
	}

	/// <summary>
	/// Removes an object from an array, by reference or as a direct object.
	/// </summary>
	/// <param name="array">The array, or <see langword="null"/>.</param>
	/// <param name="item">The object.</param>
	private static void RemoveFrom(PdfArray? array, PdfDictionary item)
	{
		for (int i = (array?.Elements.Count ?? 0) - 1; i >= 0; i--)
		{
			if (Same(array!.Elements[i], item))
			{
				array.Elements.RemoveAt(i);
			}
		}
	}

	/// <summary>
	/// Gives the area of an annotation (its <c>/Rect</c>) on the page as it is seen.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <param name="space">The space of its page.</param>
	/// <returns>The area; empty without a rectangle.</returns>
	private static Rect AreaOf(PdfDictionary annotation, PdfPageSpace space)
	{
		if (!annotation.Elements.TryGetRectangle("/Rect", out PdfRectangle? rect) || rect == null)
		{
			return Rect.Zero;
		}

		PdfRect area = space.ToDisplay(rect.X1, rect.Y1, rect.X2, rect.Y2);
		return new(area.X, area.Y, area.Width, area.Height);
	}

	/// <summary>
	/// Gives the widgets of a field: its kids without a name, or the field itself when merged with its widget.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="depth">The depth in the tree (a malformed file may have a loop).</param>
	/// <returns>The widgets.</returns>
	private static List<PdfDictionary> WidgetsOf(PdfDictionary field, int depth)
	{
		List<PdfDictionary> widgets = [];
		PdfArray? kids = field.Elements.GetArray("/Kids");
		if (depth > MaxDepth)
		{
			return widgets;
		}

		if (kids == null)
		{
			widgets.Add(field);
			return widgets;
		}

		for (int i = 0; i < kids.Elements.Count; i++)
		{
			if (Resolve(kids.Elements[i]) is PdfDictionary kid)
			{
				// A kid with a name is a field of its own, with its widgets
				widgets.AddRange(kid.Elements.ContainsKey("/T") ? WidgetsOf(kid, depth + 1) : [kid]);
			}
		}

		return widgets;
	}

	/// <summary>
	/// Tells whether the document has a digital signature, which stops being valid when the document is written again: also
	/// one without a place on the pages, one missing from the form, or one of who certified the document.
	/// </summary>
	/// <returns><see langword="true"/> when it has.</returns>
	internal bool HasDigitalSignature()
	{
		// The second flag of the form asks to only add to the file. The first one is no sign: there can be empty fields
		PdfDictionary.DictionaryElements catalog = this.document.Internals.Catalog.Elements;
		var form = Resolve(catalog["/AcroForm"]) as PdfDictionary;
		if (Resolve(catalog["/Perms"]) is PdfDictionary { Elements.Count: > 0 } || (form != null && Resolve(form.Elements["/SigFlags"]) is PdfInteger flags && (flags.Value & 2) != 0))
		{
			return true;
		}

		HashSet<PdfItem> known = new(ReferenceEqualityComparer.Instance), lists = new(ReferenceEqualityComparer.Instance);
		var waiting = new Stack<(PdfDictionary Field, bool IsSignature, bool HasValue)>();
		Add(form?.Elements["/Fields"], false, false);
		if (Look())
		{
			return true;
		}

		// After the form: there the fields shown on the pages take what is of their parents
		for (int i = 0; i < this.document.PageCount; i++)
		{
			Add(this.document.Pages[i].Elements["/Annots"], false, false);
		}

		return Look();

		bool Look()
		{
			while (waiting.TryPop(out (PdfDictionary Field, bool IsSignature, bool HasValue) next))
			{
				// The kind and the value of a field are of its kids too
				PdfDictionary.DictionaryElements elements = next.Field.Elements;
				bool signature = Resolve(elements["/FT"]) switch { PdfName kind => kind.Value == "/Sig", PdfNameObject kind => kind.Value == "/Sig", _ => next.IsSignature };
				var signed = Resolve(elements["/V"]) as PdfDictionary;
				bool value = next.HasValue || signed != null;
				if ((signature && value) || (signed != null && (signed.Elements.ContainsKey("/ByteRange") || Resolve(signed.Elements["/Type"]) is PdfName { Value: "/Sig" or "/DocTimeStamp" })))
				{
					return true;
				}

				Add(elements["/Kids"], signature, value);
				if (Resolve(elements["/Parent"]) is PdfDictionary parent && known.Add(parent))
				{
					// A field shown on a page, whose parent the form does not have
					waiting.Push((parent, false, false));
				}
			}

			return false;
		}

		void Add(PdfItem? list, bool signature, bool value)
		{
			// A malformed file can have the same list for all its pages
			foreach (PdfDictionary field in Resolve(list) is PdfArray fields && lists.Add(fields) ? fields.Elements.Select(Resolve).OfType<PdfDictionary>() : [])
			{
				if (known.Add(field))
				{
					waiting.Push((field, signature, value));
				}
			}
		}
	}

	/// <summary>
	/// Gives the fields at the root of the form.
	/// </summary>
	/// <returns>The array, or <see langword="null"/> without a form.</returns>
	private PdfArray? FormFields() => this.document.Internals.Catalog.Elements.GetDictionary("/AcroForm")?.Elements.GetArray("/Fields");

	/// <summary>
	/// Reads the fields of the form, with the pages that show them.
	/// </summary>
	/// <returns>The fields.</returns>
	private List<PdfFormField> ReadFields()
	{
		List<PdfFormField> result = [];
		PdfArray? roots = this.FormFields();
		if (roots == null)
		{
			return result;
		}

		// The page of each widget: from the annotations of the pages (the /P of a widget is optional)
		Dictionary<int, int> pageOfObject = [], numberOfPage = [];
		var lists = new HashSet<PdfArray>(ReferenceEqualityComparer.Instance);
		for (int i = 0; i < this.document.PageCount; i++)
		{
			PdfPage page = this.document.Pages[i];
			if (page.Reference != null)
			{
				numberOfPage.TryAdd(page.Reference.ObjectID.ObjectNumber, i + 1);
			}

			PdfArray? annotations = page.Elements.GetArray("/Annots") is { } list && lists.Add(list) ? list : null;
			for (int j = 0; j < (annotations?.Elements.Count ?? 0); j++)
			{
				if (annotations!.Elements[j] is PdfReference reference)
				{
					pageOfObject.TryAdd(reference.ObjectID.ObjectNumber, i + 1);
				}
			}
		}

		var known = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
		for (int i = 0; i < roots.Elements.Count; i++)
		{
			if (Resolve(roots.Elements[i]) is PdfDictionary root)
			{
				this.AddFields(root, string.Empty, string.Empty, false, (pageOfObject, numberOfPage), result, known, 0);
			}
		}

		return result;
	}

	/// <summary>
	/// Adds a field and its kids.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="parentName">The full name of its parent.</param>
	/// <param name="parentKind">The kind inherited from its parents.</param>
	/// <param name="parentSigned">Whether a parent has a value.</param>
	/// <param name="pages">The page of the annotations and of the pages themselves, by number of object.</param>
	/// <param name="result">The fields.</param>
	/// <param name="known">The fields already read: a malformed file may have a loop, or a field more than once.</param>
	/// <param name="depth">The depth in the tree.</param>
	private void AddFields(PdfDictionary field, string parentName, string parentKind, bool parentSigned, (Dictionary<int, int> OfObject, Dictionary<int, int> Numbers) pages, List<PdfFormField> result, HashSet<PdfDictionary> known, int depth)
	{
		if (depth > MaxDepth || result.Count >= MaxPlaces || !known.Add(field))
		{
			return;
		}

		string partial = field.Elements.GetString("/T");
		string name = parentName.Length == 0 ? partial : partial.Length == 0 ? parentName : $"{parentName}.{partial}";
		if (name.Length > MaxName)
		{
			// Each of its kids would have a copy of it: a small file would take gigabytes
			return;
		}

		string kind = field.Elements.ContainsKey("/FT") ? field.Elements.GetName("/FT").TrimStart('/') : parentKind;
		bool signed = parentSigned || (field.Elements.ContainsKey("/V") && Resolve(field.Elements["/V"]) is not (null or PdfNull));

		PdfArray? kids = field.Elements.GetArray("/Kids");
		if (kids == null || kids.Elements.Count == 0)
		{
			this.AddWidget(field, field, name, kind, signed, pages, result);
			return;
		}

		for (int i = 0; i < kids.Elements.Count && result.Count < MaxPlaces; i++)
		{
			if (Resolve(kids.Elements[i]) is not PdfDictionary kid)
			{
				continue;
			}

			if (kid.Elements.ContainsKey("/T"))
			{
				this.AddFields(kid, name, kind, signed, pages, result, known, depth + 1);
			}
			else
			{
				this.AddWidget(field, kid, name, kind, signed, pages, result);
			}
		}
	}

	/// <summary>
	/// Adds a widget of a field.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="widget">The widget.</param>
	/// <param name="name">The full name of the field.</param>
	/// <param name="kind">The kind of the field.</param>
	/// <param name="signed">Whether the field has a value.</param>
	/// <param name="pages">The page of the annotations and of the pages themselves, by number of object.</param>
	/// <param name="result">The fields.</param>
	private void AddWidget(PdfDictionary field, PdfDictionary widget, string name, string kind, bool signed, (Dictionary<int, int> OfObject, Dictionary<int, int> Numbers) pages, List<PdfFormField> result)
	{
		int page = 0;
		if (widget.Reference != null)
		{
			pages.OfObject.TryGetValue(widget.Reference.ObjectID.ObjectNumber, out page);
		}

		if (page == 0 && widget.Elements["/P"] is PdfReference pageReference)
		{
			pages.Numbers.TryGetValue(pageReference.ObjectID.ObjectNumber, out page);
		}

		Rect area = page > 0 ? AreaOf(widget, SpaceOf(this.document.Pages[page - 1])) : Rect.Zero;
		result.Add(new(name, kind, signed, page, area, field, widget));
	}
}
