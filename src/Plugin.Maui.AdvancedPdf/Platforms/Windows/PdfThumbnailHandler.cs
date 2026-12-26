// --------------------------------------------------------------------------------------------------------------------
// File:        PdfThumbnailHandler.cs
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

using Microsoft.UI.Xaml.Media.Imaging;
using Plugin.Maui.AdvancedPdf.Layout;
using WinImage = Microsoft.UI.Xaml.Controls.Image;

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// Windows part of <see cref="PdfThumbnailHandler"/>: a WinUI <see cref="WinImage"/> with a picture drawn by the viewer.
/// </summary>
public partial class PdfThumbnailHandler
{
	/// <summary>
	/// Creates the native view.
	/// </summary>
	/// <returns>The picture.</returns>
	protected override WinImage CreatePlatformView() => new() { Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform };

	/// <summary>
	/// Follows the size of the picture.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	protected override void ConnectHandler(WinImage platformView)
	{
		base.ConnectHandler(platformView);
		platformView.SizeChanged += this.OnBoxChanged;
	}

	/// <summary>
	/// Stops following the picture.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	partial void OnDisconnecting(WinImage platformView)
	{
		platformView.SizeChanged -= this.OnBoxChanged;
		platformView.Source = null;
	}

	/// <summary>
	/// A new size: drawn again.
	/// </summary>
	/// <param name="sender">The picture.</param>
	/// <param name="e">The sizes.</param>
	private void OnBoxChanged(object sender, Microsoft.UI.Xaml.SizeChangedEventArgs e) => this.Render();

	/// <summary>
	/// Shows the thumbnail of the cache, or draws it.
	/// </summary>
	private void RenderPlatform()
	{
		WinImage? view = Native;
		PdfThumbnail? thumbnail = VirtualView;
		if (view == null || thumbnail == null)
		{
			return;
		}

		PdfViewHandler? source = thumbnail.Viewer?.Handler as PdfViewHandler;
		int page = thumbnail.Page;
		double scale = view.XamlRoot?.RasterizationScale ?? 1;
		(int width, int height) = source == null ? (0, 0) : PdfThumbnailLayout.Fit(source.GetPageSize(page), view.ActualWidth * scale, view.ActualHeight * scale);
		if (source == null || width == 0)
		{
			view.Source = null;
			return;
		}

		WriteableBitmap? cached = source.GetCachedThumbnail(page, width, height);
		view.Source = cached;
		if (cached == null)
		{
			var cancellation = new CancellationTokenSource();
			this.rendering = cancellation;
			this.RenderAsync(source, page, width, height, cancellation);
		}
	}

	/// <summary>
	/// Draws the thumbnail and shows it, unless another page was asked meanwhile.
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
			WriteableBitmap? bitmap = await source.RenderThumbnailAsync(page, width, height, cancellation.Token);
			if (ReferenceEquals(this.rendering, cancellation) && !cancellation.IsCancellationRequested && Native != null)
			{
				this.rendering = null;
				Native.Source = bitmap;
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
