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

#if ANDROID
using PlatformView = Plugin.Maui.AdvancedPdf.Platforms.Android.PdfThumbnailImageView;
#elif IOS || MACCATALYST
using PlatformView = Plugin.Maui.AdvancedPdf.Platforms.iOS.PdfThumbnailImageView;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.Image;
#else
using PlatformView = System.Object;
#endif
using Microsoft.Maui.Handlers;

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// The handler of <see cref="PdfThumbnail"/>: a native image view with the page drawn by the handler of the viewer
/// (<see cref="PdfViewHandler"/>, which keeps the cache), at the size of the view in pixels.
/// </summary>
/// <remarks>
/// A new page, viewer, document or size draws it again; the drawing in progress for the previous one is cancelled, so a
/// list scrolled fast draws only the thumbnails where it stops.
/// </remarks>
public partial class PdfThumbnailHandler : ViewHandler<PdfThumbnail, PlatformView>
{
	/// <summary>
	/// The native view, or null when the handler is not connected to one: <see cref="ViewHandler{TVirtualView, TPlatformView}.PlatformView"/>
	/// throws then (as while the page is removed, or when an asynchronous work ends after it). Null also when Android has
	/// already destroyed it: a cell a list no longer uses still hears of the documents of the viewer.
	/// </summary>
#if ANDROID
	internal PlatformView? Native => ((IElementHandler)this).PlatformView is PlatformView { Handle: not 0 } view ? view : null;
#else
	internal PlatformView? Native => ((IElementHandler)this).PlatformView as PlatformView;
#endif

	/// <summary>
	/// The mapper of the properties of <see cref="PdfThumbnail"/>.
	/// </summary>
	public static readonly IPropertyMapper<PdfThumbnail, PdfThumbnailHandler> Mapper = new PropertyMapper<PdfThumbnail, PdfThumbnailHandler>(ViewMapper)
	{
		[nameof(PdfThumbnail.Viewer)] = MapPage,
		[nameof(PdfThumbnail.Page)] = MapPage,
	};

	/// <summary>
	/// The drawing in progress.
	/// </summary>
	private CancellationTokenSource? rendering;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfThumbnailHandler"/> class.
	/// </summary>
	public PdfThumbnailHandler()
		: base(Mapper)
	{
	}

	/// <summary>
	/// Draws the thumbnail again: from the cache of the viewer at once, otherwise on a background thread.
	/// </summary>
	internal void Render()
	{
		this.rendering?.Cancel();
		this.rendering = null;
		this.RenderPlatform();
	}

	/// <summary>
	/// Stops the drawing in progress and lets the native view go.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	protected override void DisconnectHandler(PlatformView platformView)
	{
		this.rendering?.Cancel();
		this.rendering = null;
		this.OnDisconnecting(platformView);
		base.DisconnectHandler(platformView);
	}

#if !ANDROID && !IOS && !MACCATALYST && !WINDOWS
	/// <summary>
	/// Creates the native view: none outside Android and iOS.
	/// </summary>
	/// <returns>Never returns.</returns>
	/// <exception cref="PlatformNotSupportedException">Always.</exception>
	protected override PlatformView CreatePlatformView() => throw new PlatformNotSupportedException();
#endif

	/// <summary>
	/// Another page or viewer: the thumbnail is drawn again.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="thumbnail">The thumbnail.</param>
	private static void MapPage(PdfThumbnailHandler handler, PdfThumbnail thumbnail) => handler.Render();

	/// <summary>
	/// Stops following the native view (platform parts).
	/// </summary>
	/// <param name="platformView">The native view.</param>
	partial void OnDisconnecting(PlatformView platformView);

#if !ANDROID && !IOS && !MACCATALYST && !WINDOWS
	/// <summary>
	/// Draws the thumbnail: nothing outside Android and iOS.
	/// </summary>
	private void RenderPlatform()
	{
	}
#endif
}
