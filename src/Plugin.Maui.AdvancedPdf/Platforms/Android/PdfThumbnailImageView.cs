// --------------------------------------------------------------------------------------------------------------------
// File:        PdfThumbnailImageView.cs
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

using Android.Content;
using Android.Widget;

namespace Plugin.Maui.AdvancedPdf.Platforms.Android;

/// <summary>
/// Android: the native view of <see cref="PdfThumbnail"/>, an image centered in its box that tells when the box changes
/// (the bitmap is drawn at the size of the view).
/// </summary>
public sealed class PdfThumbnailImageView : ImageView
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PdfThumbnailImageView"/> class.
	/// </summary>
	/// <param name="context">The context.</param>
	public PdfThumbnailImageView(Context context)
		: base(context)
	{
		SetScaleType(ScaleType.FitCenter!);

		// A picture of a page: the app describes the thumbnail (e.g. with the number of the page) when it wants
		ImportantForAccessibility = global::Android.Views.ImportantForAccessibility.No;
	}

	/// <summary>
	/// Raised after the size of the view changed, out of the layout pass.
	/// </summary>
	public event Action? BoxChanged;

	/// <summary>
	/// The size changed: the thumbnail is drawn again after the layout.
	/// </summary>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <param name="oldw">The previous width.</param>
	/// <param name="oldh">The previous height.</param>
	protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
	{
		base.OnSizeChanged(w, h, oldw, oldh);
		Post(() => BoxChanged?.Invoke());
	}
}
