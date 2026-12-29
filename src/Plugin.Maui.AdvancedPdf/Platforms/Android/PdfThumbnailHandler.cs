// --------------------------------------------------------------------------------------------------------------------
// File:        PdfThumbnailHandler.cs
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

using Android.Graphics;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Platforms.Android;

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// Android part of <see cref="PdfThumbnailHandler"/>: a <see cref="PdfThumbnailImageView"/> with a bitmap as large as the
/// view in pixels.
/// </summary>
public partial class PdfThumbnailHandler
{
	/// <summary>
	/// Creates the native view.
	/// </summary>
	/// <returns>The view.</returns>
	protected override PdfThumbnailImageView CreatePlatformView() => new(Context);

	/// <summary>
	/// Follows the size of the native view.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	protected override void ConnectHandler(PdfThumbnailImageView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.BoxChanged += this.Render;
	}

	/// <summary>
	/// Stops following the native view and lets its bitmap go.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	partial void OnDisconnecting(PdfThumbnailImageView platformView)
	{
		platformView.BoxChanged -= this.Render;
		if (platformView.Handle != 0)
		{
			platformView.SetImageBitmap(null);
		}
	}

	/// <summary>
	/// Shows the thumbnail of the cache, or nothing while it is drawn; nothing without document, page or size.
	/// </summary>
	private void RenderPlatform()
	{
		PdfThumbnailImageView? view = Native;
		PdfThumbnail? thumbnail = VirtualView;
		if (view == null || thumbnail == null)
		{
			return;
		}

		PdfViewHandler? source = thumbnail.Viewer?.Handler as PdfViewHandler;
		int page = thumbnail.Page;
		(int width, int height) = source == null ? (0, 0) : PdfThumbnailLayout.Fit(source.GetPageSize(page), view.Width, view.Height);
		if (source == null || width == 0)
		{
			view.SetImageBitmap(null);
			return;
		}

		// The night mode of the viewer
		if (thumbnail.Viewer?.NightMode == true)
		{
			view.SetColorFilter(PdfDocumentView.CreateInvertFilter());
		}
		else
		{
			view.ClearColorFilter();
		}

		Bitmap? cached = source.GetCachedThumbnail(page, width, height);
		view.SetImageBitmap(cached);
		if (cached == null)
		{
			var cancellation = new CancellationTokenSource();
			this.rendering = cancellation;
			this.RenderAsync(source, page, width, height, cancellation);
		}
	}

	/// <summary>
	/// Draws the thumbnail on a background thread and shows it, unless another page was asked meanwhile.
	/// </summary>
	/// <param name="source">The handler of the viewer.</param>
	/// <param name="page">The page, from 1.</param>
	/// <param name="width">The width, in pixels.</param>
	/// <param name="height">The height, in pixels.</param>
	/// <param name="cancellation">Stops the drawing.</param>
	private async void RenderAsync(PdfViewHandler source, int page, int width, int height, CancellationTokenSource cancellation)
	{
		try
		{
			Bitmap? bitmap = await source.RenderThumbnailAsync(page, width, height, cancellation.Token);
			if (ReferenceEquals(this.rendering, cancellation) && !cancellation.IsCancellationRequested)
			{
				this.rendering = null;
				Native?.SetImageBitmap(bitmap);
			}
		}
		catch (OperationCanceledException)
		{
			// Another page was asked, or the thumbnail is gone
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A page the engine cannot draw: the thumbnail stays empty
		}
		finally
		{
			// Also after a failure: the next drawing cancels only one still in progress
			if (ReferenceEquals(this.rendering, cancellation))
			{
				this.rendering = null;
			}

			cancellation.Dispose();
		}
	}
}
