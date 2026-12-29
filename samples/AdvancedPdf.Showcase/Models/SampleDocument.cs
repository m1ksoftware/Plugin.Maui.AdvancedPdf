// --------------------------------------------------------------------------------------------------------------------
// File:        SampleDocument.cs
// Project:     AdvancedPdf.Showcase
// Created:     2026-12-11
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

namespace AdvancedPdf.Showcase.Models;

/// <summary>
/// How a document of the catalog is opened.
/// </summary>
public enum SampleKind
{
	/// <summary>
	/// A sample of the package, opened as a file (it can be signed and annotated, <see cref="SampleFiles"/>).
	/// </summary>
	File,

	/// <summary>
	/// A sample of the package opened to write annotations: the ones saved are found again.
	/// </summary>
	Annotations,

	/// <summary>
	/// A sample of the package opened to change its pages, its data and its protection.
	/// </summary>
	Pages,

	/// <summary>
	/// A sample of the package with a form to fill.
	/// </summary>
	Form,

	/// <summary>
	/// A sample of the package opened with <c>PdfSource.FromAppPackage</c>, with "Accept" enabled at the end of the
	/// document (<c>PdfView.ReachedEnd</c>).
	/// </summary>
	Terms,

	/// <summary>
	/// A document on the web, downloaded with <c>PdfSource.FromUri</c> and kept in the cache.
	/// </summary>
	Web,

	/// <summary>
	/// A PDF of the device, chosen with the picker of the system.
	/// </summary>
	Picker,
}

/// <summary>
/// A document of the catalog.
/// </summary>
/// <param name="Key">The name of the document for <c>PDF_DEMO</c>.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">What it shows.</param>
/// <param name="Tag">The feature shown, in a word or two.</param>
/// <param name="Kind">How it is opened.</param>
/// <param name="Location">The file in the package, or the web address; none for the picker.</param>
public sealed record SampleDocument(string Key, string Title, string Description, string Tag, SampleKind Kind, string? Location = null)
{
	/// <summary>
	/// Gets the documents, in the order of the catalog.
	/// </summary>
	public static IReadOnlyList<SampleDocument> All { get; } = (SampleDocument[])
	[
		new("field-guide", "Field guide", "12 pages with an outline, links and a landscape page. Search \"feeder\", long press a word, open the thumbnails; the menu has the night mode, the fit of the whole page, share and print.", "Viewer · Search · Night mode", SampleKind.File, "field-guide.pdf"),
		new("field-guide-protected", "Password protected", "The same guide, protected: \"sample\" opens it, a wrong password is asked again. Its annotations are saved with the password of the owner, \"owner\".", "PasswordProvider", SampleKind.File, "field-guide-protected.pdf"),
		new("field-guide-owner", "Owner password only", "Encrypted with an owner password only, as many signed documents: it opens without asking, on every Android version. The password of the owner, to sign it or to save its annotations, is \"owner\".", "Encryption", SampleKind.File, "field-guide-owner.pdf"),
		new("contract", "Contract to sign", "3 pages with an empty signature field on each: Sign → \"Every signature field\" signs them all at once, with the seal of the document if you like.", "AllSignatureFieldsPlacement · Seal", SampleKind.File, "contract.pdf"),
		new("annotations", "Annotations", "Every kind, already in the page and to try by hand: highlight, underline, strikeout, ink, notes, text, shapes, eraser. Color, fill, undo; saved in the document for every PDF reader.", "AnnotationMode · SaveAnnotationsAsync", SampleKind.Annotations, "annotations.pdf"),
		new("pages", "Edit pages", "Turn, delete, move by dragging, insert empty pages or another document, take pages out, merge. Then the title and the author, and a password with its permissions. Every step can be undone.", "PdfEdit · PdfEditor", SampleKind.Pages, "field-guide.pdf"),
		new("form", "Fill a form", "Touch a field to write in it, check it or choose an option; the menu fills it with an example, clears it, lists its fields and makes it part of the pages.", "FillField · FlattenForm", SampleKind.Form, "form.pdf"),
		new("terms", "Terms to accept", "\"Accept\" unlocks only when the end of the document is seen. Opened straight from the app package, without copying it.", "ReachedEnd · FromAppPackage", SampleKind.Terms, "field-guide.pdf"),
		new("web", "From the web", "A 14 page paper downloaded and kept in the cache: the second time it opens without network. It reopens where you left it.", "FromUri · Position", SampleKind.Web, "https://raw.githubusercontent.com/mozilla/pdf.js/master/web/compressed.tracemonkey-pldi-09.pdf"),
		new("picker", "Open a PDF…", "Any PDF of the device or of the cloud drives, with the picker of the system.", "FilePicker", SampleKind.Picker),
	];
}
