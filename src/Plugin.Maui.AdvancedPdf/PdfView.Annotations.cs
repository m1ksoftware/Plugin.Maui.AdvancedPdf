// --------------------------------------------------------------------------------------------------------------------
// File:        PdfView.Annotations.cs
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

using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Handlers;
using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// The annotations of <see cref="PdfView"/>: read from the document, shown, added and changed by the user or by the app,
/// written in a file.
/// </summary>
public partial class PdfView
{
	/// <summary>
	/// The bindable property of <see cref="AnnotationMode"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationModeProperty =
		BindableProperty.Create(nameof(AnnotationMode), typeof(PdfAnnotationMode), typeof(PdfView), PdfAnnotationMode.None, propertyChanged: (b, _, _) => ((PdfView)b).OnAnnotationModeChanged());

	/// <summary>
	/// The bindable property of <see cref="AnnotationTool"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationToolProperty =
		BindableProperty.Create(nameof(AnnotationTool), typeof(PdfAnnotationTool), typeof(PdfView), PdfAnnotationTool.None, BindingMode.TwoWay, propertyChanged: (b, _, _) => ((PdfView)b).OnAnnotationToolChanged());

	/// <summary>
	/// The bindable property of <see cref="AnnotationColor"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationColorProperty =
		BindableProperty.Create(nameof(AnnotationColor), typeof(Color), typeof(PdfView));

	/// <summary>
	/// The bindable property of <see cref="AnnotationFillColor"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationFillColorProperty =
		BindableProperty.Create(nameof(AnnotationFillColor), typeof(Color), typeof(PdfView));

	/// <summary>
	/// The bindable property of <see cref="AnnotationThickness"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationThicknessProperty =
		BindableProperty.Create(nameof(AnnotationThickness), typeof(double), typeof(PdfView), 2d, coerceValue: (_, value) => Within((double)value, 0.1, 100, 2));

	/// <summary>
	/// The bindable property of <see cref="AnnotationOpacity"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationOpacityProperty =
		BindableProperty.Create(nameof(AnnotationOpacity), typeof(double), typeof(PdfView), 1d, coerceValue: (_, value) => Within((double)value, 0, 1, 1));

	/// <summary>
	/// The bindable property of <see cref="AnnotationFontSize"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationFontSizeProperty =
		BindableProperty.Create(nameof(AnnotationFontSize), typeof(double), typeof(PdfView), 16d, coerceValue: (_, value) => Within((double)value, 1, 500, 16));

	/// <summary>
	/// The bindable property of <see cref="AnnotationAuthor"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationAuthorProperty =
		BindableProperty.Create(nameof(AnnotationAuthor), typeof(string), typeof(PdfView));

	/// <summary>
	/// The bindable property of <see cref="AnnotationTextProvider"/>.
	/// </summary>
	public static readonly BindableProperty AnnotationTextProviderProperty =
		BindableProperty.Create(nameof(AnnotationTextProvider), typeof(Func<PdfAnnotationTextRequest, Task<string?>>), typeof(PdfView));

	/// <summary>
	/// The bindable property of <see cref="SelectedAnnotation"/>.
	/// </summary>
	public static readonly BindableProperty SelectedAnnotationProperty =
		BindableProperty.Create(
			nameof(SelectedAnnotation),
			typeof(PdfAnnotation),
			typeof(PdfView),
			defaultBindingMode: BindingMode.TwoWay,
			coerceValue: (b, value) => value is PdfAnnotation annotation ? ((PdfView)b).Annotations.Find(annotation.Id) : null,
			propertyChanged: (b, _, _) => ((PdfView)b).Editor.Refresh());

	/// <summary>
	/// The time without changes after which the thumbnails are drawn again.
	/// </summary>
	private const int ThumbnailsDelayMilliseconds = 400;

	/// <summary>
	/// One work on the file at a time: read, or written.
	/// </summary>
	private readonly SemaphoreSlim annotationsFile = new(1, 1);

	/// <summary>
	/// The annotations, made when they are used.
	/// </summary>
	private PdfAnnotationCollection? annotations;

	/// <summary>
	/// The editor, made when it is used.
	/// </summary>
	private PdfAnnotationEditor? editor;

	/// <summary>
	/// Whether the thumbnails are going to be drawn again.
	/// </summary>
	private int thumbnailsRequest;

	/// <summary>
	/// Raised when the user touches an annotation, without a tool; <see cref="PageTapped"/> is not raised then.
	/// </summary>
	public event EventHandler<PdfAnnotationTappedEventArgs>? AnnotationTapped;

	/// <summary>
	/// Gets the annotations of the document shown: the ones of the file, read after the document is shown when
	/// <see cref="AnnotationMode"/> is not <see cref="PdfAnnotationMode.None"/>, and the ones added. Another document (or the
	/// same one opened again) starts again from its file: save the changes before.
	/// </summary>
	public PdfAnnotationCollection Annotations
	{
		get
		{
			if (this.annotations == null)
			{
				this.annotations = new();
				this.annotations.PageChanged += this.OnAnnotationsChanged;
				this.annotations.Reset(PageCount);
			}

			return this.annotations;
		}
	}

	/// <summary>
	/// Gets or sets what the view does with the annotations: nothing (default), shows them, or lets the user change them.
	/// </summary>
	public PdfAnnotationMode AnnotationMode
	{
		get => (PdfAnnotationMode)GetValue(AnnotationModeProperty);
		set => SetValue(AnnotationModeProperty, value);
	}

	/// <summary>
	/// Gets or sets what a finger does on the pages in <see cref="PdfAnnotationMode.Edit"/>: draws, marks the text,
	/// erases, or (default) scrolls the pages and selects the annotations.
	/// </summary>
	public PdfAnnotationTool AnnotationTool
	{
		get => (PdfAnnotationTool)GetValue(AnnotationToolProperty);
		set => SetValue(AnnotationToolProperty, value);
	}

	/// <summary>
	/// Gets or sets the color of the new annotations; <see langword="null"/> (default) for the one of each kind
	/// (<see cref="PdfAnnotation.DefaultColor"/>).
	/// </summary>
	public Color? AnnotationColor
	{
		get => (Color?)GetValue(AnnotationColorProperty);
		set => SetValue(AnnotationColorProperty, value);
	}

	/// <summary>
	/// Gets or sets the color inside the new rectangles, ellipses and texts; <see langword="null"/> (default) for none.
	/// </summary>
	public Color? AnnotationFillColor
	{
		get => (Color?)GetValue(AnnotationFillColorProperty);
		set => SetValue(AnnotationFillColorProperty, value);
	}

	/// <summary>
	/// Gets or sets the width of the lines of the new drawings and shapes, in points (default 2).
	/// </summary>
	public double AnnotationThickness
	{
		get => (double)GetValue(AnnotationThicknessProperty);
		set => SetValue(AnnotationThicknessProperty, value);
	}

	/// <summary>
	/// Gets or sets the opacity of the new annotations, from 0 to 1 (default).
	/// </summary>
	public double AnnotationOpacity
	{
		get => (double)GetValue(AnnotationOpacityProperty);
		set => SetValue(AnnotationOpacityProperty, value);
	}

	/// <summary>
	/// Gets or sets the size of the new texts on the page, in points (default 16).
	/// </summary>
	public double AnnotationFontSize
	{
		get => (double)GetValue(AnnotationFontSizeProperty);
		set => SetValue(AnnotationFontSizeProperty, value);
	}

	/// <summary>
	/// Gets or sets who writes the new annotations, saved with them; <see langword="null"/> (default) for nobody.
	/// </summary>
	public string? AnnotationAuthor
	{
		get => (string?)GetValue(AnnotationAuthorProperty);
		set => SetValue(AnnotationAuthorProperty, value);
	}

	/// <summary>
	/// Gets or sets what asks a text: the app shows its own request and gives the text, or <see langword="null"/> to stop.
	/// Called on the main thread for a new note or a new text on the page, and to change one (a touch on the one already
	/// selected, <see cref="EditAnnotationTextAsync"/>). Without it a note is added empty, and a text on the page is not added.
	/// </summary>
	public Func<PdfAnnotationTextRequest, Task<string?>>? AnnotationTextProvider
	{
		get => (Func<PdfAnnotationTextRequest, Task<string?>>?)GetValue(AnnotationTextProviderProperty);
		set => SetValue(AnnotationTextProviderProperty, value);
	}

	/// <summary>
	/// Gets or sets the annotation selected, shown with a frame in <see cref="PdfAnnotationMode.Edit"/>: the user moves and
	/// resizes it. It follows the changes of the annotation; an annotation not in <see cref="Annotations"/> selects none.
	/// </summary>
	public PdfAnnotation? SelectedAnnotation
	{
		get => (PdfAnnotation?)GetValue(SelectedAnnotationProperty);
		set => SetValue(SelectedAnnotationProperty, value);
	}

	/// <summary>
	/// Gets what turns the gestures into annotations.
	/// </summary>
	internal PdfAnnotationEditor Editor => this.editor ??= new(this);

	/// <summary>
	/// Marks the text selected by the user (<see cref="SelectedText"/>), with the color of the new annotations, and removes
	/// the selection.
	/// </summary>
	/// <param name="kind">How the text is marked: a highlight, an underline, a strikeout or a wavy underline.</param>
	/// <returns>The annotations, one for each page; none without a selection.</returns>
	/// <exception cref="ArgumentException">The kind does not mark a text.</exception>
	public IReadOnlyList<PdfAnnotation> AnnotateSelection(PdfAnnotationKind kind)
	{
		if (kind > PdfAnnotationKind.Squiggly)
		{
			throw new ArgumentException("The kind does not mark a text.", nameof(kind));
		}

		if (State != PdfViewState.Loaded || Handler is not PdfViewHandler handler)
		{
			return [];
		}

		PdfAnnotation[] marks =
		[
			.. handler.GetSelectionAreas()
				.Select(page => (page.Page, Areas: page.Areas.Where(area => area.Width > 0 && area.Height > 0).ToArray()))
				.Where(page => page.Areas.Length > 0)
				.Select(page => this.Editor.Styled(PdfAnnotation.Markup(kind, page.Page, page.Areas))),
		];
		if (marks.Length == 0)
		{
			return [];
		}

		IReadOnlyList<PdfAnnotation> added = this.Annotations.AddRange(marks);
		this.ClearSelection();
		return added;
	}

	/// <summary>
	/// Asks a new text for an annotation through <see cref="AnnotationTextProvider"/>: the text of a note or of a text on the
	/// page, the comment of another one.
	/// </summary>
	/// <param name="annotation">The annotation, one of <see cref="Annotations"/>.</param>
	/// <returns><see langword="true"/> when the text changed.</returns>
	public Task<bool> EditAnnotationTextAsync(PdfAnnotation annotation)
	{
		ArgumentNullException.ThrowIfNull(annotation);
		return this.Annotations.Find(annotation.Id) is { } current ? this.Editor.EditTextAsync(current) : Task.FromResult(false);
	}

	/// <summary>
	/// Writes the document shown with its annotations in a file; the other PDF readers show and change them. The file can be
	/// the one shown: it is replaced only when everything was written.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="options">How they are written, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellation">Stops before the file is written.</param>
	/// <returns>How it went.</returns>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	/// <remarks>Called on the main thread; the work runs on another one, and the user can go on meanwhile.</remarks>
	public Task<PdfAnnotationSaveResult> SaveAnnotationsAsync(string path, PdfAnnotationSaveOptions? options = null, CancellationToken cancellation = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		return this.SaveAnnotationsAsync(
			async (shown, changes, asked) =>
			{
				if (changes.IsEmpty)
				{
					return (await PdfAnnotationFile.CopyAsync(shown, path, cancellation), null);
				}

				(PdfAnnotationSaveResult result, List<PdfAnnotationOrigin> written) = await PdfAnnotationFile.SaveAsync(shown, path, _ => changes, asked, cancellation);

				// Written over the file shown: the next changes start from it
				return (result, PdfFileReplace.AreSame(path, shown) ? written : null);
			},
			options,
			cancellation);
	}

	/// <summary>
	/// Writes the document shown with its annotations in a stream, only when everything was written.
	/// </summary>
	/// <param name="output">Receives the document, from its position; it is not closed.</param>
	/// <param name="options">How they are written, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellation">Stops before the stream is written.</param>
	/// <returns>How it went.</returns>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public Task<PdfAnnotationSaveResult> SaveAnnotationsAsync(Stream output, PdfAnnotationSaveOptions? options = null, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(output);
		return this.SaveAnnotationsAsync(
			async (shown, changes, asked) => (changes.IsEmpty
				? await PdfAnnotationFile.CopyAsync(shown, output, cancellation)
				: await PdfAnnotationFile.SaveAsync(shown, output, _ => changes, asked, cancellation), null),
			options,
			cancellation);
	}

	/// <summary>
	/// Reads the annotations of the file, not while they are written there.
	/// </summary>
	/// <param name="read">Reads them and gives them to <see cref="Annotations"/>.</param>
	/// <param name="cancellation">Stops the wait.</param>
	/// <returns>The reading.</returns>
	internal async Task ReadAnnotationsAsync(Func<Task> read, CancellationToken cancellation)
	{
		await this.annotationsFile.WaitAsync(cancellation);
		try
		{
			await read();
		}
		finally
		{
			this.annotationsFile.Release();
		}
	}

	/// <summary>
	/// Asks a text to the app.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The text, or <see langword="null"/> when the app gives none.</returns>
	internal async Task<string?> RequestAnnotationTextAsync(PdfAnnotationTextRequest request)
	{
		if (AnnotationTextProvider is not { } provider)
		{
			// Nobody to ask: an empty note, to fill with Annotations.Update
			return request is { Kind: PdfAnnotationKind.Note, IsNew: true } ? string.Empty : null;
		}

		try
		{
			return await provider(request);
		}
		catch (OperationCanceledException)
		{
			return null;
		}
	}

	/// <summary>
	/// An annotation was touched.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns><see langword="true"/> when the app did the rest.</returns>
	internal bool OnAnnotationTapped(PdfAnnotation annotation)
	{
		var args = new PdfAnnotationTappedEventArgs(annotation);
		AnnotationTapped?.Invoke(this, args);
		return args.Handled;
	}

	/// <summary>
	/// Gives a value within its limits.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="least">The smallest one.</param>
	/// <param name="most">The largest one.</param>
	/// <param name="missing">The one for a value that is not a number.</param>
	/// <returns>The value.</returns>
	private static double Within(double value, double least, double most, double missing) => double.IsNaN(value) ? missing : Math.Clamp(value, least, most);

	/// <summary>
	/// Writes the annotations: waits for the ones of the file, then for the writing in progress.
	/// </summary>
	/// <param name="save">Writes some changes of the file shown; gives how it went and, when that file was replaced, its annotations.</param>
	/// <param name="options">The options of the app.</param>
	/// <param name="cancellation">Stops the wait.</param>
	/// <returns>How it went.</returns>
	private async Task<PdfAnnotationSaveResult> SaveAnnotationsAsync(Func<string, PdfAnnotationChanges, PdfAnnotationSaveOptions, Task<(PdfAnnotationSaveResult Result, List<PdfAnnotationOrigin>? Shown)>> save, PdfAnnotationSaveOptions? options, CancellationToken cancellation)
	{
		if (State != PdfViewState.Loaded || Handler is not PdfViewHandler handler)
		{
			return new(PdfAnnotationError.NoDocument);
		}

		int generation = this.Annotations.Generation;

		// Also when the app failed in an event of the reading: the annotations are there
		await handler.AnnotationsRead.WaitAsync(cancellation).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
		cancellation.ThrowIfCancellationRequested();
		await this.annotationsFile.WaitAsync(cancellation);
		try
		{
			// Another document meanwhile, or the view gone
			if (generation != this.Annotations.Generation || handler.ShownFile is not { } shown)
			{
				return new(PdfAnnotationError.NoDocument);
			}

			PdfAnnotationSaveOptions asked = options ?? new();
			PdfAnnotationChanges changes = this.Annotations.GetChanges();
			(PdfAnnotationSaveResult result, List<PdfAnnotationOrigin>? replaced) = await save(shown, changes, asked with { Password = asked.Password ?? handler.OpeningPassword });
			if (result.Succeeded && generation == this.Annotations.Generation)
			{
				this.Annotations.SetSaved(changes, replaced);
			}

			return result;
		}
		finally
		{
			this.annotationsFile.Release();
		}
	}

	/// <summary>
	/// Another mode, or another tool: what was in progress stops, and nothing is selected.
	/// </summary>
	private void OnAnnotationToolChanged()
	{
		this.Editor.Cancel();
		SelectedAnnotation = null;
		this.Editor.Refresh();
	}

	/// <summary>
	/// Another mode: the annotations show or hide, also in the thumbnails.
	/// </summary>
	private void OnAnnotationModeChanged()
	{
		this.OnAnnotationToolChanged();
		this.RefreshThumbnails();
	}

	/// <summary>
	/// The annotations of a page changed: the selection follows its annotation, the page is drawn again, then the thumbnails.
	/// </summary>
	/// <param name="page">The page, from 1; 0 for every page.</param>
	private void OnAnnotationsChanged(int page)
	{
		if (SelectedAnnotation is { } selected && !ReferenceEquals(this.Annotations.Find(selected.Id), selected))
		{
			SelectedAnnotation = this.Annotations.Find(selected.Id);
		}

		(Handler as PdfViewHandler)?.OnAnnotationsChanged(page);
		if (AnnotationMode != PdfAnnotationMode.None && State == PdfViewState.Loaded)
		{
			this.RefreshThumbnails();
		}
	}

	/// <summary>
	/// Draws the thumbnails again when the changes stop for a moment.
	/// </summary>
	private async void RefreshThumbnails()
	{
		int request = ++this.thumbnailsRequest;
		await Task.Delay(ThumbnailsDelayMilliseconds);
		if (request == this.thumbnailsRequest && State == PdfViewState.Loaded)
		{
			this.documentEvents.HandleEvent(this, EventArgs.Empty, nameof(DocumentChanged));
		}
	}

	/// <summary>
	/// Another document, or none: its annotations start again.
	/// </summary>
	/// <param name="pageCount">Its pages.</param>
	private void ResetAnnotations(int pageCount)
	{
		this.editor?.Cancel();
		this.annotations?.Reset(pageCount);
	}
}
