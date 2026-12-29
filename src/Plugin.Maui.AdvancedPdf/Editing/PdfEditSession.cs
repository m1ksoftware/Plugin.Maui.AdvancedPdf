// --------------------------------------------------------------------------------------------------------------------
// File:        PdfEditSession.cs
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

using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// A document while it is edited (<see cref="PdfEdit"/>): the changes of its pages.
/// </summary>
internal sealed class PdfEditSession
{
	/// <summary>
	/// The numbers of the pages, as the document writes them.
	/// </summary>
	private readonly PdfPageLabels labels;

	/// <summary>
	/// The pages deleted.
	/// </summary>
	private readonly PdfRemovedPages removed;

	/// <summary>
	/// Whether the document is new: it takes the data of the first one whose pages are added.
	/// </summary>
	private bool isNew;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfEditSession"/> class.
	/// </summary>
	/// <param name="document">The document, open to be changed.</param>
	/// <param name="options">How it is edited.</param>
	/// <param name="font">The font for the values of the form, prepared, or <see langword="null"/>.</param>
	/// <param name="isNew">Whether the document is a new one.</param>
	/// <param name="cancellation">Stops the edit.</param>
	public PdfEditSession(PdfDocument document, PdfEditOptions options, string? font, bool isNew, CancellationToken cancellation)
	{
		this.Document = document;
		this.Options = options;
		this.Cancellation = cancellation;
		this.isNew = isNew;
		this.labels = new(document);
		this.removed = new(document);
		this.Form = new(document, options, font);
	}

	/// <summary>
	/// Gets the document.
	/// </summary>
	public PdfDocument Document { get; }

	/// <summary>
	/// Gets how the document is edited.
	/// </summary>
	public PdfEditOptions Options { get; }

	/// <summary>
	/// Gets what stops the edit.
	/// </summary>
	public CancellationToken Cancellation { get; }

	/// <summary>
	/// Gets the form.
	/// </summary>
	public PdfFormEditing Form { get; }

	/// <summary>
	/// Gets the fields that got another name.
	/// </summary>
	public List<PdfRenamedField> RenamedFields { get; } = [];

	/// <summary>
	/// Gets the number of pages.
	/// </summary>
	public int PageCount => this.Document.PageCount;

	/// <summary>
	/// Turns pages.
	/// </summary>
	/// <param name="degrees">The degrees, clockwise.</param>
	/// <param name="pages">The pages, from 1; one given twice is turned once.</param>
	public void RotatePages(int degrees, IEnumerable<int> pages)
	{
		foreach (PdfPage page in this.PagesAt(pages.Distinct()))
		{
			// A rotation that is not a multiple of 90 counts as none (PdfPageSpace)
			int current = page.Rotate % 90 == 0 ? page.Rotate % 360 : 0;
			page.Rotate = (((current + (degrees % 360)) % 360) + 360) % 360;
		}
	}

	/// <summary>
	/// Deletes pages.
	/// </summary>
	/// <param name="pages">The pages, from 1.</param>
	public void DeletePages(IEnumerable<int> pages)
	{
		int[] deleted = [.. pages.Distinct().OrderDescending()];
		List<PdfPage> gone = this.PagesAt(deleted);
		foreach (int page in deleted)
		{
			this.Document.Pages.RemoveAt(page - 1);
		}

		this.removed.Add(gone);
		this.Form.Forget();
	}

	/// <summary>
	/// Moves a page.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="to">The page it becomes, from 1.</param>
	public void MovePage(int page, int to)
	{
		this.PagesAt([page, to]);
		this.Document.Pages.MovePage(page - 1, to - 1);
	}

	/// <summary>
	/// Puts the pages in another order.
	/// </summary>
	/// <param name="order">Every page, from 1, in the new order.</param>
	public void ArrangePages(int[] order)
	{
		if (order.Length != this.PageCount || order.Distinct().Count() != order.Length)
		{
			throw new PdfEditException(PdfEditError.PageNotFound);
		}

		this.Arrange(0, this.PagesAt(order));
	}

	/// <summary>
	/// Inserts an empty page.
	/// </summary>
	/// <param name="at">The page it becomes, from 1.</param>
	/// <param name="size">Its size, in points; <see langword="null"/> for the one of the page before it.</param>
	public void InsertBlankPage(int at, Size? size)
	{
		this.CheckPlace(at);
		var pages = new PdfSignatureDocument(this.Document);
		Size actual = size ?? (this.PageCount == 0 ? new(595, 842) : pages.GetPageSize(Math.Max(1, at - 1)));
		PdfItem? unit = size == null && this.PageCount > 0 ? this.Document.Pages[Math.Max(1, at - 1) - 1].Elements["/UserUnit"] : null;
		PdfPage page = this.Document.InsertPage(at - 1);
		if (unit != null)
		{
			// The points of the page before it can be larger
			page.Elements["/UserUnit"] = unit;
		}

		page.Width = XUnit.FromPoint(actual.Width);
		page.Height = XUnit.FromPoint(actual.Height);
	}

	/// <summary>
	/// Makes the form part of the pages.
	/// </summary>
	public void FlattenForm() => this.removed.Add(this.Form.Flatten());

	/// <summary>
	/// Inserts pages of another document.
	/// </summary>
	/// <param name="at">The page the first one becomes, from 1.</param>
	/// <param name="source">The document and its pages.</param>
	public void InsertPages(int at, PdfPageSource source)
	{
		this.CheckPlace(at);
		try
		{
			using PdfDocument other = PdfEditor.OpenToRead(source.Path, source.Password);
			if (!other.SecuritySettings.HasFullPermission)
			{
				throw new PdfEditException(PdfEditError.OwnerPasswordRequired);
			}

			if (!this.Options.AllowInvalidatingDigitalSignatures && new PdfSignatureDocument(other).HasDigitalSignature())
			{
				throw new PdfEditException(PdfEditError.DigitallySigned);
			}

			int[] wanted = [.. source.Pages?.Distinct() ?? Enumerable.Range(1, other.PageCount)];
			if (wanted.Any(page => page < 1 || page > other.PageCount))
			{
				throw new PdfEditException(PdfEditError.PageNotFound);
			}

			if (this.isNew)
			{
				PdfMetadataEditing.Write(this.Document, PdfMetadataEditing.Read(other));
				this.isNew = false;
			}

			if (wanted.Length == 0)
			{
				return;
			}

			// All the pages from the first to the last together, so what leads from one to another stays; then the ones in
			// between that are not wanted are deleted
			int first = wanted.Min(), count = this.PageCount;
			bool named = source.KeepOutline && source.OutlineTitle != null;
			int entries = named ? this.Document.Outlines.Count : 0;
			PdfPageImportResult taken = this.Document.AppendPages(other, first - 1, wanted.Max() - first + 1, new PdfPageImportOptions { KeepBookmarks = source.KeepOutline, BookmarkTitle = source.OutlineTitle });
			this.Document.Version = Math.Max(this.Document.Version, other.Version);
			PdfLayers.Copy(other, this.Document, Enumerable.Range(0, taken.Pages.Count).Select(i => (other.Pages[first - 1 + i], taken.Pages[i])), this.Cancellation);
			foreach (PdfPage page in taken.Pages)
			{
				// The structure for the screen readers did not come with them: the numbers would be of parts of this document
				page.Elements.Remove("/StructParents");
				foreach (PdfDictionary annotation in (PdfAnnotationReader.Resolve(page.Elements["/Annots"]) as PdfArray)?.Elements.Select(PdfAnnotationReader.Resolve).OfType<PdfDictionary>() ?? [])
				{
					annotation.Elements.Remove("/StructParent");
				}
			}

			List<PdfPage> pages = [.. wanted.Select(page => taken.Pages[page - first])];
			if (named && this.Document.Outlines.Count > entries)
			{
				// The entry made for the document opens the first page inserted, not the first one of the document
				this.Document.Outlines[^1].DestinationPage = pages[0];
			}

			if (wanted.Length < other.PageCount)
			{
				// The pages can have come with the images of the others
				var resources = new PdfPageResources(this.Document);
				pages.ForEach(resources.Suspect);
				resources.Clean(pages, this.Cancellation);
			}

			var kept = wanted.ToHashSet();
			this.DeletePages([.. Enumerable.Range(0, taken.Pages.Count).Where(index => !kept.Contains(first + index)).Select(index => count + index + 1)]);
			this.Arrange(at - 1, pages);
			this.Form.Forget();
			if (taken.RenamedFields.Count > 0)
			{
				// The ones of the pages in between are not there any more
				HashSet<string> names = [.. new PdfSignatureDocument(this.Document).Fields.Select(field => field.Name)];
				this.RenamedFields.AddRange(taken.RenamedFields.Where(renamed => names.Contains(renamed.Value)).Select(renamed => new PdfRenamedField(source.Path, renamed.Key, renamed.Value)));
			}
		}
		catch (PdfEditException exception)
		{
			throw new PdfEditException(exception.Error, exception.InnerException) { SourcePath = source.Path, FieldName = exception.FieldName };
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
		{
			throw new PdfEditException(PdfEditError.Failed, exception) { SourcePath = source.Path };
		}
	}

	/// <summary>
	/// Makes the changes of the document that follow from the ones of the pages, before it is written.
	/// </summary>
	public void Finish()
	{
		if (this.PageCount == 0)
		{
			throw new PdfEditException(PdfEditError.NoPagesLeft);
		}

		this.removed.Clean(this.Cancellation);
		this.labels.Update();
		PdfMetadataEditing.Finish(this.Document);
	}

	/// <summary>
	/// Moves pages one after the other from a place.
	/// </summary>
	/// <param name="index">The index of the first one.</param>
	/// <param name="pages">The pages, of the document and from that place on.</param>
	private void Arrange(int index, List<PdfPage> pages)
	{
		List<PdfPage> current = [.. this.Document.Pages.Cast<PdfPage>().Skip(index)];
		for (int i = 0; i < pages.Count; i++)
		{
			if (ReferenceEquals(current[i], pages[i]))
			{
				continue;
			}

			this.Cancellation.ThrowIfCancellationRequested();
			int from = current.IndexOf(pages[i], i + 1);
			this.Document.Pages.MovePage(index + from, index + i);
			current.RemoveAt(from);
			current.Insert(i, pages[i]);
		}
	}

	/// <summary>
	/// Gives pages of the document.
	/// </summary>
	/// <param name="pages">The pages, from 1.</param>
	/// <returns>The pages of FreePDF.</returns>
	private List<PdfPage> PagesAt(IEnumerable<int> pages)
		=> [.. pages.Select(page => page >= 1 && page <= this.PageCount ? this.Document.Pages[page - 1] : throw new PdfEditException(PdfEditError.PageNotFound))];

	/// <summary>
	/// Checks where a page is inserted.
	/// </summary>
	/// <param name="at">The page it becomes, from 1.</param>
	private void CheckPlace(int at)
	{
		if (at < 1 || at > this.PageCount + 1)
		{
			throw new PdfEditException(PdfEditError.PageNotFound);
		}
	}
}
