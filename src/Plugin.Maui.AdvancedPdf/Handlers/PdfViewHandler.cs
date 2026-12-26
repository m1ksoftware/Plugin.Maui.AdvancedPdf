// --------------------------------------------------------------------------------------------------------------------
// File:        PdfViewHandler.cs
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
using PlatformDocument = Plugin.Maui.AdvancedPdf.Platforms.Android.AndroidPdfDocument;
using PlatformView = Plugin.Maui.AdvancedPdf.Platforms.Android.PdfDocumentView;
#elif IOS || MACCATALYST
using PlatformDocument = PdfKit.PdfDocument;
using PlatformView = Plugin.Maui.AdvancedPdf.Platforms.iOS.PdfDocumentView;
#elif WINDOWS
using PlatformDocument = Plugin.Maui.AdvancedPdf.Platforms.Windows.WindowsPdfDocument;
using PlatformView = Plugin.Maui.AdvancedPdf.Platforms.Windows.PdfDocumentView;
#else
using PlatformDocument = System.Object;
using PlatformView = System.Object;
#endif
using Microsoft.Maui.Handlers;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Security;

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// The handler of <see cref="PdfView"/>: the document opened by the engine of the system (with the passwords of the app,
/// <see cref="PdfOpenFlow"/>) and shown by a native view.
/// </summary>
/// <remarks>
/// Android: <c>Platforms/Android/PdfDocumentView</c> (pages drawn by <c>PdfRenderer</c>). iOS:
/// <c>Platforms/iOS/PdfDocumentView</c> (PDFKit). A new source cancels the opening in progress.
/// </remarks>
public partial class PdfViewHandler : ViewHandler<PdfView, PlatformView>
{
	/// <summary>
	/// The native view, or null when the handler is not connected to one: <see cref="ViewHandler{TVirtualView, TPlatformView}.PlatformView"/>
	/// throws then (as while the page is removed, or when an asynchronous work ends after it).
	/// </summary>
	internal PlatformView? Native => ((IElementHandler)this).PlatformView as PlatformView;

	/// <summary>
	/// The mapper of the properties of <see cref="PdfView"/>.
	/// </summary>
	public static readonly IPropertyMapper<PdfView, PdfViewHandler> Mapper = new PropertyMapper<PdfView, PdfViewHandler>(ViewMapper)
	{
		[nameof(PdfView.Source)] = MapSource,
		[nameof(PdfView.PageSpacing)] = MapOptions,
		[nameof(PdfView.PagePadding)] = MapOptions,
		[nameof(PdfView.MaxPageWidth)] = MapOptions,
		[nameof(PdfView.MaxZoom)] = MapOptions,
		[nameof(PdfView.DoubleTapZoom)] = MapOptions,
		[nameof(PdfView.PageBackgroundColor)] = MapOptions,
		[nameof(PdfView.SearchHighlightColor)] = MapSearchColors,
		[nameof(PdfView.CurrentSearchHighlightColor)] = MapSearchColors,
		[nameof(PdfView.SelectionColor)] = MapSelectionColor,
		[nameof(PdfView.ZoomMode)] = MapOptions,
		[nameof(PdfView.PageLayout)] = MapOptions,
		[nameof(PdfView.PageSpread)] = MapOptions,
		[nameof(PdfView.PageMode)] = MapOptions,
		[nameof(PdfView.NightMode)] = MapNightMode,
		[nameof(PdfView.AnnotationMode)] = MapAnnotations,
		[nameof(PdfView.AnnotationTool)] = MapAnnotations,
	};

	/// <summary>
	/// The mapper of the commands of <see cref="PdfView"/>.
	/// </summary>
	public static readonly CommandMapper<PdfView, PdfViewHandler> CommandMapper = new(ViewCommandMapper)
	{
		[nameof(PdfView.GoToPage)] = MapGoToPage,
		[nameof(PdfView.Reload)] = MapReload,
		[nameof(PdfView.SearchAsync)] = MapSearch,
		[nameof(PdfView.NextSearchResult)] = (handler, _, _) => handler.MoveSearchResult(1),
		[nameof(PdfView.PreviousSearchResult)] = (handler, _, _) => handler.MoveSearchResult(-1),
		[nameof(PdfView.ClearSearch)] = (handler, _, _) => handler.ClearSearch(),
		[nameof(PdfView.GetOutlineAsync)] = MapGetOutline,
		[nameof(PdfView.ClearSelection)] = (handler, _, _) => handler.ClearSelectionPlatform(),
		[nameof(PdfView.ZoomTo)] = MapZoomTo,
		[nameof(PdfView.GoTo)] = MapGoToPosition,
	};

	/// <summary>
	/// The opening in progress.
	/// </summary>
	private CancellationTokenSource? opening;

	/// <summary>
	/// The source whose file is opened, or <see langword="null"/>.
	/// </summary>
	private PdfSource? fileSource;

	/// <summary>
	/// The file of <see cref="fileSource"/>.
	/// </summary>
	private string? filePath;

	/// <summary>
	/// The search in progress.
	/// </summary>
	private CancellationTokenSource? searching;

	/// <summary>
	/// How many texts the last search found.
	/// </summary>
	private int searchCount;

	/// <summary>
	/// The text found shown now, from 0; -1 for none.
	/// </summary>
	private int searchIndex = -1;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfViewHandler"/> class.
	/// </summary>
	public PdfViewHandler()
		: base(Mapper, CommandMapper)
	{
	}

	/// <summary>
	/// Gets the file of the document shown (the copy of a stream or a download), or <see langword="null"/>: printed and
	/// shared.
	/// </summary>
	internal string? ShownFile => VirtualView?.State == PdfViewState.Loaded ? this.filePath : null;

#if !ANDROID && !IOS && !MACCATALYST && !WINDOWS
	/// <summary>
	/// Gives the position of the view: none outside Android and iOS.
	/// </summary>
	/// <returns><see langword="null"/>.</returns>
	internal PdfViewPosition? GetPosition() => null;

	/// <summary>
	/// Converts a point of the view to a page: none outside the platforms.
	/// </summary>
	/// <param name="point">The point.</param>
	/// <returns><see langword="null"/>.</returns>
	internal PdfPagePoint? ViewToPage(Point point) => null;

	/// <summary>
	/// Converts a point of a page to the view: none outside the platforms.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="position">The point.</param>
	/// <returns><see langword="null"/>.</returns>
	internal Point? PageToView(int page, Point position) => null;

	/// <summary>
	/// Gives the size of a page: none outside Android and iOS.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>Empty.</returns>
	internal Layout.PdfSize GetPageSize(int page) => default;

	/// <summary>
	/// Creates the native view: none outside Android and iOS.
	/// </summary>
	/// <returns>Never returns.</returns>
	/// <exception cref="PlatformNotSupportedException">Always.</exception>
	protected override PlatformView CreatePlatformView() => throw new PlatformNotSupportedException();
#endif

	/// <summary>
	/// Releases the document and stops the opening in progress.
	/// </summary>
	/// <param name="platformView">The native view.</param>
	protected override void DisconnectHandler(PlatformView platformView)
	{
		this.OnDisconnecting(platformView);
		this.searching?.Cancel();
		this.searching = null;
		this.opening?.Cancel();
		this.opening = null;
		this.StopReadingAnnotations();
		this.CloseDocument();
		this.ReleaseSourceFile();
		base.DisconnectHandler(platformView);
	}

	/// <summary>
	/// The document is shown and its state told: what the native view already knows is told too (platform parts).
	/// </summary>
	partial void OnDocumentShown();

	/// <summary>
	/// Stops following the native view (platform parts).
	/// </summary>
	/// <param name="platformView">The native view.</param>
	partial void OnDisconnecting(PlatformView platformView);

	/// <summary>
	/// A new document: opened.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapSource(PdfViewHandler handler, PdfView view) => handler.Open();

	/// <summary>
	/// Searches a text.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	/// <param name="args">The search (<see cref="PdfSearchRequest"/>).</param>
	private static void MapSearch(PdfViewHandler handler, PdfView view, object? args)
	{
		if (args is PdfSearchRequest request)
		{
			handler.Search(request);
		}
	}

	/// <summary>
	/// Reads the outline of the document shown.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	/// <param name="args">Gives the outline (<see cref="TaskCompletionSource{TResult}"/>).</param>
	private static async void MapGetOutline(PdfViewHandler handler, PdfView view, object? args)
	{
		if (args is not TaskCompletionSource<IReadOnlyList<PdfOutlineItem>> completion)
		{
			return;
		}

		try
		{
			completion.TrySetResult(await handler.GetOutlinePlatformAsync());
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// An outline the engine cannot read: none
			completion.TrySetResult([]);
		}
	}

	/// <summary>
	/// Opens the document again.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	/// <param name="args">Nothing.</param>
	private static void MapReload(PdfViewHandler handler, PdfView view, object? args) => handler.Open();

	/// <summary>
	/// Zooms the view.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	/// <param name="args">The zoom (<see cref="PdfZoomRequest"/>).</param>
	private static void MapZoomTo(PdfViewHandler handler, PdfView view, object? args)
	{
		if (args is PdfZoomRequest request)
		{
			handler.ZoomToPlatform(request.Zoom, request.Animated);
		}
	}

	/// <summary>
	/// Shows a position.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	/// <param name="args">The position (<see cref="PdfGoToPositionRequest"/>).</param>
	private static void MapGoToPosition(PdfViewHandler handler, PdfView view, object? args)
	{
		if (args is PdfGoToPositionRequest request)
		{
			handler.GoToPlatform(request.Position, request.Animated);
		}
	}

	/// <summary>
	/// Releases the file of the source shown: a copy is deleted when no viewer uses it.
	/// </summary>
	private void ReleaseSourceFile()
	{
		PdfSource? released = this.fileSource;
		this.fileSource = null;
		this.filePath = null;
		released?.ReleaseFile();
	}

	/// <summary>
	/// Searches a text: the search in progress is cancelled, the results are highlighted and the first one shown.
	/// </summary>
	/// <param name="request">The search.</param>
	private async void Search(PdfSearchRequest request)
	{
		this.searching?.Cancel();
		var cancellation = new CancellationTokenSource();
		this.searching = cancellation;
		if (string.IsNullOrWhiteSpace(request.Text))
		{
			this.ClearSearch();
			request.Completion.TrySetResult(0);
			return;
		}

		try
		{
			int count = await this.SearchPlatformAsync(request.Text, cancellation.Token);
			if (!ReferenceEquals(this.searching, cancellation) || cancellation.IsCancellationRequested)
			{
				request.Completion.TrySetCanceled();
				return;
			}

			this.searchCount = count;
			this.searchIndex = count > 0 ? 0 : -1;
			this.ShowSearchResult(this.searchIndex);
			VirtualView?.SetSearchState(count, this.searchIndex + 1);
			request.Completion.TrySetResult(count);
		}
		catch (OperationCanceledException)
		{
			request.Completion.TrySetCanceled();
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A text the engine cannot read: nothing found (the highlights removed only if no newer search replaced it)
			if (ReferenceEquals(this.searching, cancellation))
			{
				this.ClearSearch();
			}

			request.Completion.TrySetResult(0);
		}
	}

	/// <summary>
	/// Shows the next or the previous text found, going round.
	/// </summary>
	/// <param name="step">1 for the next one, -1 for the previous one.</param>
	private void MoveSearchResult(int step)
	{
		if (this.searchCount == 0)
		{
			return;
		}

		this.searchIndex = (((this.searchIndex + step) % this.searchCount) + this.searchCount) % this.searchCount;
		this.ShowSearchResult(this.searchIndex);
		VirtualView?.SetSearchState(this.searchCount, this.searchIndex + 1);
	}

	/// <summary>
	/// Removes the search: the one in progress stops, the highlights go.
	/// </summary>
	private void ClearSearch()
	{
		this.searching?.Cancel();
		this.searching = null;
		this.searchCount = 0;
		this.searchIndex = -1;
		this.ClearSearchPlatform();
		VirtualView?.SetSearchState(0, 0);
	}

	/// <summary>
	/// Opens the document of the view, asking its password when it needs one, and shows it.
	/// </summary>
	private async void Open()
	{
		this.ClearSearch();
		this.opening?.Cancel();
		var cancellation = new CancellationTokenSource();
		this.opening = cancellation;
		this.StopReadingAnnotations();
		this.CloseDocument();

		PdfView? view = VirtualView;
		if (view == null)
		{
			return;
		}

		if (view.Source is not { } source)
		{
			this.ReleaseSourceFile();
			view.SetEmpty();
			return;
		}

		view.SetLoading();

		// The file of the source: the same one on a reload (a stream is read once), otherwise copied or downloaded now
		string path;
		if (ReferenceEquals(source, this.fileSource) && this.filePath != null)
		{
			path = this.filePath;
		}
		else
		{
			this.ReleaseSourceFile();
			try
			{
				path = await source.AcquireFileAsync(cancellation.Token);
			}
			catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
			{
				return;
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// No network, an error of the server, a stream that failed (also a timeout of the download)
				if (ReferenceEquals(this.opening, cancellation) && !cancellation.IsCancellationRequested)
				{
					VirtualView?.SetFailed(PdfLoadError.SourceUnavailable, exception);
				}

				return;
			}

			if (cancellation.IsCancellationRequested || !ReferenceEquals(this.opening, cancellation))
			{
				source.ReleaseFile();
				return;
			}

			this.fileSource = source;
			this.filePath = path;
		}

		string? opened = null;
		PdfOpenResult<PlatformDocument> result;
		try
		{
			result = await PdfOpenFlow.OpenAsync<PlatformDocument>(
				(password, token) =>
				{
					opened = password;
					return this.OpenPlatformAsync(path, password, token);
				},
				view.RequestPasswordAsync,
				cancellation.Token);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception exception)
		{
			// An engine that fails in a way not foreseen: the document is unreadable, the app goes on
			result = new PdfOpenResult<PlatformDocument>(PdfOpenStatus.Unreadable, null, exception);
		}

		// Back on the main thread: a newer source may have replaced this one
		if (cancellation.IsCancellationRequested || !ReferenceEquals(this.opening, cancellation) || VirtualView == null)
		{
			ReleaseDocument(result.Document);
			return;
		}

		if (result.Status == PdfOpenStatus.Opened && result.Document != null)
		{
			int pages;
			try
			{
				pages = this.ShowDocument(result.Document);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// The file gone between the opening and the showing, or its text index not created: not shown
				this.CloseDocument();
				VirtualView.SetNotOpened(new PdfOpenResult<PlatformDocument>(PdfOpenStatus.Unreadable, null, exception));
				return;
			}

			this.OpeningPassword = opened;
			VirtualView.SetLoaded(pages);
			this.OnDocumentShown();
			this.ReadAnnotations();
			if (VirtualView is { AnnotationMode: not PdfAnnotationMode.None } shown)
			{
				// A tool works on a document shown: the one given before is applied now
				this.ApplyAnnotations(shown);
			}
		}
		else
		{
			// A file that is not a PDF (a download changed, cut short): the next opening gets the source again
			if (result.Status == PdfOpenStatus.Unreadable && this.fileSource is { } unreadable)
			{
				this.ReleaseSourceFile();
				unreadable.InvalidateFile();
			}

			VirtualView.SetNotOpened(result);
		}
	}

#if !ANDROID && !IOS && !MACCATALYST && !WINDOWS
	/// <summary>
	/// Applies the options: nothing outside Android and iOS.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapOptions(PdfViewHandler handler, PdfView view)
	{
	}

	/// <summary>
	/// Shows a page: nothing outside Android and iOS.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	/// <param name="args">The page.</param>
	private static void MapGoToPage(PdfViewHandler handler, PdfView view, object? args)
	{
	}

	/// <summary>
	/// Releases a document that is not shown: nothing outside Android and iOS.
	/// </summary>
	/// <param name="document">The document.</param>
	private static void ReleaseDocument(PlatformDocument? document)
	{
	}

	/// <summary>
	/// Opens a document: not supported outside Android and iOS.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="password">The password.</param>
	/// <param name="cancellationToken">Not used.</param>
	/// <returns>Unreadable.</returns>
	private Task<PdfOpenResult<PlatformDocument>> OpenPlatformAsync(string path, string? password, CancellationToken cancellationToken)
		=> Task.FromResult(new PdfOpenResult<PlatformDocument>(PdfOpenStatus.Unreadable));

	/// <summary>
	/// Shows a document: nothing outside Android and iOS.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>No pages.</returns>
	private int ShowDocument(PlatformDocument document) => 0;

	/// <summary>
	/// Closes the document shown: nothing outside Android and iOS.
	/// </summary>
	private void CloseDocument()
	{
	}

	/// <summary>
	/// Applies the colors of the search: nothing outside Android and iOS.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapSearchColors(PdfViewHandler handler, PdfView view)
	{
	}

	/// <summary>
	/// Searches a text: nothing outside Android and iOS.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="cancellationToken">Not used.</param>
	/// <returns>No results.</returns>
	private Task<int> SearchPlatformAsync(string text, CancellationToken cancellationToken) => Task.FromResult(0);

	/// <summary>
	/// Shows a text found: nothing outside Android and iOS.
	/// </summary>
	/// <param name="index">The text, from 0.</param>
	private void ShowSearchResult(int index)
	{
	}

	/// <summary>
	/// Removes the highlights: nothing outside Android and iOS.
	/// </summary>
	private void ClearSearchPlatform()
	{
	}

	/// <summary>
	/// Applies the color of the selection: nothing outside Android and iOS.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapSelectionColor(PdfViewHandler handler, PdfView view)
	{
	}

	/// <summary>
	/// Removes the selection: nothing outside Android and iOS.
	/// </summary>
	private void ClearSelectionPlatform()
	{
	}

	/// <summary>
	/// Applies the night mode: nothing outside Android and iOS.
	/// </summary>
	/// <param name="handler">The handler.</param>
	/// <param name="view">The view.</param>
	private static void MapNightMode(PdfViewHandler handler, PdfView view)
	{
	}

	/// <summary>
	/// Zooms the view: nothing outside Android and iOS.
	/// </summary>
	/// <param name="zoom">The zoom.</param>
	/// <param name="animated">Whether animated.</param>
	private void ZoomToPlatform(double zoom, bool animated)
	{
	}

	/// <summary>
	/// Shows a position: nothing outside Android and iOS.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <param name="animated">Whether animated.</param>
	private void GoToPlatform(PdfViewPosition position, bool animated)
	{
	}

	/// <summary>
	/// Reads the outline: none outside Android and iOS.
	/// </summary>
	/// <returns>No entries.</returns>
	private Task<IReadOnlyList<PdfOutlineItem>> GetOutlinePlatformAsync() => Task.FromResult<IReadOnlyList<PdfOutlineItem>>([]);
#endif
}
