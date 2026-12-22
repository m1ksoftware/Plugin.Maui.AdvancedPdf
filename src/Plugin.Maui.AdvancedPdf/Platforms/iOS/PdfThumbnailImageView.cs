// --------------------------------------------------------------------------------------------------------------------
// File:        PdfThumbnailImageView.cs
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

using CoreGraphics;
using UIKit;

namespace Plugin.Maui.AdvancedPdf.Platforms.iOS;

/// <summary>
/// iOS: the native view of <see cref="PdfThumbnail"/>, an image centered in its box that tells when the box changes (the
/// image is drawn at the size of the view).
/// </summary>
public sealed class PdfThumbnailImageView : UIImageView
{
	/// <summary>
	/// The size of the last layout.
	/// </summary>
	private CGSize laidOut;

	/// <summary>
	/// Inverts the colors of the picture (night mode).
	/// </summary>
	private readonly UIView nightOverlay;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfThumbnailImageView"/> class.
	/// </summary>
	public PdfThumbnailImageView()
	{
		ContentMode = UIViewContentMode.ScaleAspectFit;
		ClipsToBounds = true;
		this.nightOverlay = PdfDocumentView.CreateNightOverlay();
		AddSubview(this.nightOverlay);
	}

	/// <summary>
	/// Gets or sets a value indicating whether the colors of the thumbnail are inverted (the night mode of the viewer).
	/// </summary>
	public bool Inverted
	{
		get => !this.nightOverlay.Hidden;
		set => this.nightOverlay.Hidden = !value;
	}

	/// <summary>
	/// Raised after the size of the view changed.
	/// </summary>
	public event Action? BoxChanged;

	/// <summary>
	/// Gets the pixels for one point of the screen of the view: from its traits, or the screen of its window, or 2 (the
	/// screens of today) before it is in a window.
	/// </summary>
	public double PixelScale => TraitCollection.DisplayScale > 0 ? TraitCollection.DisplayScale : Window?.WindowScene?.Screen.Scale ?? 2;

	/// <summary>
	/// Lays out the view: a new size draws the thumbnail again.
	/// </summary>
	public override void LayoutSubviews()
	{
		base.LayoutSubviews();
		this.nightOverlay.Frame = this.ImageFrame();
		if (Bounds.Size != this.laidOut)
		{
			this.laidOut = Bounds.Size;
			BoxChanged?.Invoke();
		}
	}

	/// <summary>
	/// A new picture: the inverting view follows it.
	/// </summary>
	public override UIImage? Image
	{
		get => base.Image;
		set
		{
			base.Image = value;
			this.nightOverlay.Frame = this.ImageFrame();
		}
	}

	/// <summary>
	/// Gives the part of the view the picture fills (it keeps its shape), so only the page is inverted.
	/// </summary>
	/// <returns>The frame of the picture; empty without picture.</returns>
	private CGRect ImageFrame()
	{
		CGSize size = base.Image?.Size ?? CGSize.Empty;
		if (size.Width <= 0 || size.Height <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
		{
			return CGRect.Empty;
		}

		nfloat scale = nfloat.Min(Bounds.Width / size.Width, Bounds.Height / size.Height);
		nfloat width = size.Width * scale;
		nfloat height = size.Height * scale;
		return new CGRect((Bounds.Width - width) / 2, (Bounds.Height - height) / 2, width, height);
	}
}
