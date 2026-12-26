// --------------------------------------------------------------------------------------------------------------------
// File:        PdfViewHandler.Annotations.cs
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

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// The annotations of <see cref="PdfViewHandler"/>: read from the file in the background once the document is shown, then
/// drawn by the native view.
/// </summary>
public partial class PdfViewHandler
{
	/// <summary>
	/// The reading in progress.
	/// </summary>
	private CancellationTokenSource? readingAnnotations;

	/// <summary>
	/// The document whose annotations are read, or are being read (<see cref="PdfAnnotationCollection.Generation"/>).
	/// </summary>
	private int readGeneration = -1;

	/// <summary>
	/// Whether the annotations are shown.
	/// </summary>
	private bool annotationsShown;

	/// <summary>
	/// Gets the password that opened the document shown, or <see langword="null"/>.
	/// </summary>
	internal string? OpeningPassword { get; private set; }

	/// <summary>
	/// Gets the reading of the annotations of the document shown: it never fails.
	/// </summary>
	internal Task AnnotationsRead { get; private set; } = Task.CompletedTask;

	/// <summary>
	/// The annotations of a page changed: drawn again.
	/// </summary>
	/// <param name="page">The page, from 1; 0 for every page.</param>
	internal void OnAnnotationsChanged(int page)
	{
		if (Native != null)
		{
			this.InvalidateAnnotations(page);
		}
	}

	/// <summary>
	/// Applies the mode and the tool of the annotations; the first mode that shows them reads them.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapAnnotations(PdfViewHandler handler, PdfView view)
	{
		handler.ReadAnnotations();
		handler.ApplyAnnotations(view);
		bool shown = view.AnnotationMode != PdfAnnotationMode.None;
		if (shown != handler.annotationsShown)
		{
			handler.annotationsShown = shown;
			handler.OnAnnotationsChanged(0);
		}
	}

	/// <summary>
	/// Draws again the annotations of a page, also in its thumbnails (platform parts).
	/// </summary>
	/// <param name="page">The page, from 1; 0 for every page.</param>
	partial void InvalidateAnnotations(int page);

	/// <summary>
	/// Applies the mode and the tool to the native view (platform parts).
	/// </summary>
	/// <param name="view">The view.</param>
	partial void ApplyAnnotations(PdfView view);

	/// <summary>
	/// The file has annotations, now drawn by the library (platform parts).
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="password">The password that opened it.</param>
	/// <param name="cancellation">Canceled when the document is no longer shown.</param>
	partial void OnAnnotationsRead(string path, string? password, CancellationToken cancellation);

	/// <summary>
	/// Reads the annotations of the document shown, once, when the view shows them.
	/// </summary>
	private void ReadAnnotations()
	{
		if (VirtualView is not { AnnotationMode: not PdfAnnotationMode.None } view || this.ShownFile is not { } path || this.readGeneration == view.Annotations.Generation)
		{
			return;
		}

		this.readingAnnotations?.Cancel();
		this.readingAnnotations = new();
		this.readGeneration = view.Annotations.Generation;
		this.AnnotationsRead = this.ReadAnnotationsAsync(view, path, this.OpeningPassword, this.readGeneration, this.readingAnnotations.Token);
	}

	/// <summary>
	/// Reads the annotations of a file and gives them to the view, when it still shows the document.
	/// </summary>
	/// <param name="view">The view.</param>
	/// <param name="path">The file.</param>
	/// <param name="password">The password that opened it.</param>
	/// <param name="generation">The document.</param>
	/// <param name="cancellation">Stops the reading.</param>
	/// <returns>The reading.</returns>
	private async Task ReadAnnotationsAsync(PdfView view, string path, string? password, int generation, CancellationToken cancellation)
	{
		try
		{
			// FreePDF holds the whole file in memory, as the reading of the text
			if (new FileInfo(path).Length > AdvancedPdfOptions.Current.MaxTextFileSize)
			{
				return;
			}

			await view.ReadAnnotationsAsync(
				async () =>
				{
					List<PdfAnnotationOrigin> read = await PdfAnnotationFile.ReadOriginsAsync(path, password, cancellation);
					if (!cancellation.IsCancellationRequested && generation == view.Annotations.Generation)
					{
						view.Annotations.Load(read);
						if (read.Count > 0)
						{
							this.OnAnnotationsRead(path, password, cancellation);
						}
					}
				},
				cancellation);
		}
		catch (Exception exception) when (exception is OperationCanceledException or IOException or UnauthorizedAccessException)
		{
			// Another document, or a file no longer there: no annotations
		}
	}

	/// <summary>
	/// The document is no longer shown.
	/// </summary>
	private void StopReadingAnnotations()
	{
		this.readingAnnotations?.Cancel();
		this.readingAnnotations = null;
		this.readGeneration = -1;
		this.OpeningPassword = null;
		this.AnnotationsRead = Task.CompletedTask;
	}

#if !ANDROID && !IOS && !MACCATALYST && !WINDOWS
	/// <summary>
	/// Gives the areas of the text selected: none outside the platforms.
	/// </summary>
	/// <returns>None.</returns>
	internal IReadOnlyList<(int Page, IReadOnlyList<Rect> Areas)> GetSelectionAreas() => [];
#endif
}
