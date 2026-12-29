// --------------------------------------------------------------------------------------------------------------------
// File:        PdfMetadataEditing.cs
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

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using PdfSharp.Pdf;
using Plugin.Maui.AdvancedPdf.Annotations;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// Reads and writes the title, the author and the other data of a document: the dictionary of the document
/// (<c>/Info</c>) and, when there is one, the XMP packet that says the same (<c>/Metadata</c>) and that many readers prefer.
/// </summary>
internal static class PdfMetadataEditing
{
	/// <summary>
	/// The longest XMP packet changed, in bytes; a longer one is as one that cannot be read.
	/// </summary>
	private const int MaxPacket = 4 * 1024 * 1024;

	/// <summary>
	/// The deepest packet changed, its most elements and attributes, and its most names of vocabularies. The work grows with
	/// their products: beyond, a small file could take minutes.
	/// </summary>
	private const int MaxDepth = 64, MaxNodes = 20_000, MaxNamespaces = 500;

	/// <summary>
	/// The names of the XMP packet.
	/// </summary>
	private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#", Dc = "http://purl.org/dc/elements/1.1/", Pdf = "http://ns.adobe.com/pdf/1.3/", Xmp = "http://ns.adobe.com/xap/1.0/";

	/// <summary>
	/// Reads the data.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The data; <see langword="null"/> for the ones the document does not have.</returns>
	public static PdfDocumentMetadata Read(PdfDocument document)
	{
		PdfDocumentInformation info = document.Info;
		return new()
		{
			Title = Text("/Title"),
			Author = Text("/Author"),
			Subject = Text("/Subject"),
			Keywords = Text("/Keywords"),
			Creator = Text("/Creator"),
			CreatedAt = Date("/CreationDate"),
			ModifiedAt = Date("/ModDate"),
		};

		string? Text(string key) => PdfAnnotationReader.Text(info, key) is { Length: > 0 } text ? text : null;

		DateTimeOffset? Date(string key) => PdfAnnotationReader.Resolve(info.Elements[key]) switch
		{
			PdfDate date => date.Value,
			_ => PdfAnnotationReader.DateOf(PdfAnnotationReader.Text(info, key)),
		};
	}

	/// <summary>
	/// Writes the data.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="metadata">The data: <see langword="null"/> leaves a value as it is, an empty text removes it.</param>
	public static void Write(PdfDocument document, PdfDocumentMetadata metadata)
	{
		PdfDocumentInformation info = document.Info;
		Set("/Title", metadata.Title);
		Set("/Author", metadata.Author);
		Set("/Subject", metadata.Subject);
		Set("/Keywords", metadata.Keywords);
		Set("/Creator", metadata.Creator);
		if (metadata.CreatedAt is { } created)
		{
			info.CreationDate = created;
		}

		WritePacket(document, metadata);

		void Set(string key, string? value)
		{
			if (value?.Length > 0)
			{
				info.Elements[key] = new PdfString(value, PdfStringEncoding.Unicode);
			}
			else if (value != null)
			{
				info.Elements.Remove(key);
			}
		}
	}

	/// <summary>
	/// Tells that the document changed, before it is written.
	/// </summary>
	/// <param name="document">The document.</param>
	public static void Finish(PdfDocument document)
	{
		if (!document.Info.Elements.ContainsKey("/Creator"))
		{
			// Without it FreePDF would say it is the app the document was made with
			document.Info.Elements["/Creator"] = new PdfString(string.Empty);
		}

		WritePacket(document, null);
	}

	/// <summary>
	/// Writes the data in the XMP packet, when the document has one. What else it says stays; one that cannot be read is
	/// removed, because it would say the old data.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="metadata">The data; <see langword="null"/> to tell only that the document changed: a packet that cannot be read stays then.</param>
	private static void WritePacket(PdfDocument document, PdfDocumentMetadata? metadata)
	{
		PdfDictionary.DictionaryElements catalog = document.Internals.Catalog.Elements;
		if (PdfAnnotationReader.Resolve(catalog["/Metadata"]) is not PdfDictionary { Stream: not null } packet)
		{
			return;
		}

		try
		{
			var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxPacket };
			byte[] bytes = PdfPageResources.Decode(packet, MaxPacket) ?? throw new XmlException("The packet is too long, or cannot be decoded.");
			Check(XmlReader.Create(new MemoryStream(bytes), settings));
			using XmlReader reader = XmlReader.Create(new MemoryStream(bytes), settings);
			XDocument xml = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
			XElement[] descriptions = [.. xml.Descendants(Rdf + "RDF").Elements(Rdf + "Description")];
			if (descriptions.Length == 0)
			{
				if (metadata != null)
				{
					catalog.Remove("/Metadata");
				}

				return;
			}

			Set(Dc + "title", metadata?.Title, text => new XElement(Rdf + "Alt", new XElement(Rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), text)));
			Set(Dc + "creator", metadata?.Author, text => new XElement(Rdf + "Seq", new XElement(Rdf + "li", text)));
			Set(Dc + "description", metadata?.Subject, text => new XElement(Rdf + "Alt", new XElement(Rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), text)));
			Set(Pdf + "Keywords", metadata?.Keywords, text => text);
			Set(Xmp + "CreatorTool", metadata?.Creator, text => text);
			Set(Xmp + "CreateDate", metadata?.CreatedAt?.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture), text => text);
			Set(Xmp + "ModifyDate", DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture), text => text);

			// The library that writes the document is told by the document itself
			Set(Pdf + "Producer", string.Empty, text => text);

			using var output = new MemoryStream();
			using (XmlWriter writer = XmlWriter.Create(output, new XmlWriterSettings { OmitXmlDeclaration = true, Encoding = new System.Text.UTF8Encoding(false) }))
			{
				xml.Save(writer);
			}

			packet.Elements.Remove("/Filter");
			packet.Elements.Remove("/DecodeParms");
			packet.Stream.Value = output.ToArray();

			void Set(XName name, string? value, Func<string, object> write)
			{
				if (value == null)
				{
					return;
				}

				// The value can be an element or an attribute, in any of the descriptions
				foreach (XElement description in descriptions)
				{
					description.Elements(name).Remove();
					description.Attributes(name).Remove();
				}

				string text = string.Concat(value.EnumerateRunes().Where(rune => rune.Value > 0xFFFF || XmlConvert.IsXmlChar((char)rune.Value)));
				if (text.Length > 0)
				{
					descriptions[0].Add(new XElement(name, write(text)));
				}
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			if (metadata != null)
			{
				catalog.Remove("/Metadata");
			}
		}
	}

	/// <summary>
	/// Checks that a packet is one a program would write, before it is read as a whole.
	/// </summary>
	/// <param name="reader">The packet.</param>
	/// <exception cref="XmlException">It is not.</exception>
	private static void Check(XmlReader reader)
	{
		using (reader)
		{
			int nodes = 0, namespaces = 0;
			while (reader.Read())
			{
				if (reader.NodeType != XmlNodeType.Element)
				{
					continue;
				}

				nodes += 1 + reader.AttributeCount;
				for (bool more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
				{
					namespaces += reader.Prefix == "xmlns" || reader.Name == "xmlns" ? 1 : 0;
				}

				if (reader.Depth > MaxDepth || nodes > MaxNodes || namespaces > MaxNamespaces)
				{
					throw new XmlException("The packet is too complex.");
				}
			}
		}
	}
}
