// --------------------------------------------------------------------------------------------------------------------
// File:        PdfThumbnail.cs
// Project:     Plugin.Maui.AdvancedPdf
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

using Plugin.Maui.AdvancedPdf.Handlers;
using Plugin.Maui.AdvancedPdf.Layout;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// A thumbnail of a page of the document shown by a <see cref="PdfView"/>: drawn by the engine of the system at the size of
/// the thumbnail, on a background thread, and kept in a cache of the viewer (<see cref="AdvancedPdfOptions.ThumbnailCacheSize"/>).
/// </summary>
/// <remarks>
/// <para>
/// One page per control, so the app lays them out as it wants: a strip, a grid, a list. In a <c>CollectionView</c> only
/// the visible pages are drawn, and a recycled cell with another <see cref="Page"/> shows it (from the cache when there).
/// </para>
/// <para>
/// Without a size asked by the app the thumbnail takes the width it gets and the height of the page at that width
/// (<see cref="DefaultWidth"/> when the width is free). It follows the viewer: a new document draws it again. It has no
/// texts of its own and no touch: the app adds them (e.g. the number of the page, a tap that calls
/// <see cref="PdfView.GoToPage"/>).
/// </para>
/// </remarks>
public class PdfThumbnail : View
{
	/// <summary>
	/// The width of a thumbnail with neither constraints nor requests.
	/// </summary>
	public const double DefaultWidth = 120;

	/// <summary>
	/// The bindable property of <see cref="Viewer"/>.
	/// </summary>
	public static readonly BindableProperty ViewerProperty =
		BindableProperty.Create(nameof(Viewer), typeof(PdfView), typeof(PdfThumbnail), null, propertyChanged: (b, o, n) => ((PdfThumbnail)b).OnViewerChanged((PdfView?)o, (PdfView?)n));

	/// <summary>
	/// The bindable property of <see cref="Page"/>.
	/// </summary>
	public static readonly BindableProperty PageProperty =
		BindableProperty.Create(nameof(Page), typeof(int), typeof(PdfThumbnail), 0, propertyChanged: (b, _, _) => ((PdfThumbnail)b).InvalidateMeasure());

	/// <summary>
	/// Gets or sets the viewer whose document is drawn.
	/// </summary>
	public PdfView? Viewer
	{
		get => (PdfView?)GetValue(ViewerProperty);
		set => SetValue(ViewerProperty, value);
	}

	/// <summary>
	/// Gets or sets the page, from 1; 0 for none.
	/// </summary>
	public int Page
	{
		get => (int)GetValue(PageProperty);
		set => SetValue(PageProperty, value);
	}

	/// <summary>
	/// Measures the thumbnail: with the shape of its page (A4 portrait while the document opens).
	/// </summary>
	/// <param name="widthConstraint">The width available.</param>
	/// <param name="heightConstraint">The height available.</param>
	/// <returns>The size, margins included.</returns>
	protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
	{
		Thickness margin = Margin;
		Size page = Viewer?.GetPageSize(Page) ?? Size.Zero;
		PdfSize size = PdfThumbnailLayout.Measure(
			new PdfSize(page.Width, page.Height),
			widthConstraint - margin.HorizontalThickness,
			heightConstraint - margin.VerticalThickness,
			WidthRequest,
			HeightRequest,
			DefaultWidth);
		return new Size(size.Width + margin.HorizontalThickness, size.Height + margin.VerticalThickness);
	}

	/// <summary>
	/// Another viewer: the thumbnail follows its documents.
	/// </summary>
	/// <param name="previous">The previous viewer.</param>
	/// <param name="viewer">The new viewer.</param>
	private void OnViewerChanged(PdfView? previous, PdfView? viewer)
	{
		if (previous != null)
		{
			previous.DocumentChanged -= this.OnDocumentChanged;
		}

		if (viewer != null)
		{
			viewer.DocumentChanged += this.OnDocumentChanged;
		}

		InvalidateMeasure();
	}

	/// <summary>
	/// The viewer opened another document, or closed it: the thumbnail is measured and drawn again.
	/// </summary>
	/// <param name="sender">The viewer.</param>
	/// <param name="e">Nothing.</param>
	private void OnDocumentChanged(object? sender, EventArgs e)
	{
		InvalidateMeasure();
		(Handler as PdfThumbnailHandler)?.Render();
	}
}
