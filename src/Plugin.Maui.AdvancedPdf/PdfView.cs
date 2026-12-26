// --------------------------------------------------------------------------------------------------------------------
// File:        PdfView.cs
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
using Plugin.Maui.AdvancedPdf.Security;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// Shows a PDF document with the engine of the system: PDFKit on iOS, <c>PdfRenderer</c> on Android.
/// The pages one under the other, the zoom with the pinch and the double tap, scrolling and fling. Password protected
/// documents open on every supported version: the password is asked to the app through <see cref="PasswordProvider"/>.
/// </summary>
/// <remarks>
/// The view shows no texts of its own: the app shows its states (<see cref="State"/>, <see cref="Error"/>) and asks the
/// passwords with its own interface. Register the library with <c>UseAdvancedPdf</c> in <c>MauiProgram</c>.
/// </remarks>
public partial class PdfView : View
{
	/// <summary>
	/// The bindable property of <see cref="Source"/>.
	/// </summary>
	public static readonly BindableProperty SourceProperty =
		BindableProperty.Create(nameof(Source), typeof(PdfSource), typeof(PdfView), propertyChanging: (b, _, _) => ((PdfView)b).pendingPosition = null);

	/// <summary>
	/// The bindable property of <see cref="PasswordProvider"/>.
	/// </summary>
	public static readonly BindableProperty PasswordProviderProperty =
		BindableProperty.Create(nameof(PasswordProvider), typeof(Func<PdfPasswordRequest, Task<string?>>), typeof(PdfView));

	/// <summary>
	/// The bindable property of <see cref="PageSpacing"/>.
	/// </summary>
	public static readonly BindableProperty PageSpacingProperty =
		BindableProperty.Create(nameof(PageSpacing), typeof(double), typeof(PdfView), 12d);

	/// <summary>
	/// The bindable property of <see cref="PagePadding"/>.
	/// </summary>
	public static readonly BindableProperty PagePaddingProperty =
		BindableProperty.Create(nameof(PagePadding), typeof(double), typeof(PdfView), 12d);

	/// <summary>
	/// The bindable property of <see cref="MaxPageWidth"/>.
	/// </summary>
	public static readonly BindableProperty MaxPageWidthProperty =
		BindableProperty.Create(nameof(MaxPageWidth), typeof(double), typeof(PdfView), double.PositiveInfinity);

	/// <summary>
	/// The bindable property of <see cref="MaxZoom"/>.
	/// </summary>
	public static readonly BindableProperty MaxZoomProperty =
		BindableProperty.Create(nameof(MaxZoom), typeof(double), typeof(PdfView), 5d);

	/// <summary>
	/// The bindable property of <see cref="DoubleTapZoom"/>.
	/// </summary>
	public static readonly BindableProperty DoubleTapZoomProperty =
		BindableProperty.Create(nameof(DoubleTapZoom), typeof(double), typeof(PdfView), 2.5d);

	/// <summary>
	/// The bindable property of <see cref="PageBackgroundColor"/>.
	/// </summary>
	public static readonly BindableProperty PageBackgroundColorProperty =
		BindableProperty.Create(nameof(PageBackgroundColor), typeof(Color), typeof(PdfView), Colors.White);

	/// <summary>
	/// The bindable property of <see cref="PageDescriptionFormat"/>.
	/// </summary>
	public static readonly BindableProperty PageDescriptionFormatProperty =
		BindableProperty.Create(nameof(PageDescriptionFormat), typeof(string), typeof(PdfView), "Page {0} of {1}");

	/// <summary>
	/// The bindable property of <see cref="SearchHighlightColor"/>.
	/// </summary>
	public static readonly BindableProperty SearchHighlightColorProperty =
		BindableProperty.Create(nameof(SearchHighlightColor), typeof(Color), typeof(PdfView), Color.FromRgba(255, 213, 79, 110));

	/// <summary>
	/// The bindable property of <see cref="CurrentSearchHighlightColor"/>.
	/// </summary>
	public static readonly BindableProperty CurrentSearchHighlightColorProperty =
		BindableProperty.Create(nameof(CurrentSearchHighlightColor), typeof(Color), typeof(PdfView), Color.FromRgba(255, 140, 0, 140));

	/// <summary>
	/// The bindable property of <see cref="SelectionColor"/>.
	/// </summary>
	public static readonly BindableProperty SelectionColorProperty =
		BindableProperty.Create(nameof(SelectionColor), typeof(Color), typeof(PdfView), Color.FromRgba(47, 128, 237, 255));

	/// <summary>
	/// The bindable property of <see cref="ZoomMode"/>.
	/// </summary>
	public static readonly BindableProperty ZoomModeProperty =
		BindableProperty.Create(nameof(ZoomMode), typeof(PdfZoomMode), typeof(PdfView), PdfZoomMode.FitWidth);

	/// <summary>
	/// The bindable property of <see cref="PageLayout"/>.
	/// </summary>
	public static readonly BindableProperty PageLayoutProperty =
		BindableProperty.Create(nameof(PageLayout), typeof(PdfPageLayout), typeof(PdfView), PdfPageLayout.Vertical);

	/// <summary>
	/// The bindable property of <see cref="PageSpread"/>.
	/// </summary>
	public static readonly BindableProperty PageSpreadProperty =
		BindableProperty.Create(nameof(PageSpread), typeof(PdfPageSpread), typeof(PdfView), PdfPageSpread.Single);

	/// <summary>
	/// The bindable property of <see cref="PageMode"/>.
	/// </summary>
	public static readonly BindableProperty PageModeProperty =
		BindableProperty.Create(nameof(PageMode), typeof(PdfPageMode), typeof(PdfView), PdfPageMode.Continuous);

	/// <summary>
	/// The bindable property of <see cref="NightMode"/>.
	/// </summary>
	public static readonly BindableProperty NightModeProperty =
		BindableProperty.Create(nameof(NightMode), typeof(bool), typeof(PdfView), false, propertyChanged: (b, _, _) => ((PdfView)b).OnNightModeChanged());

	// The keys of the read-only properties before their public fields, against the order of the members: the static
	// fields are initialized in the order they are written, and the public ones read the keys
	/// <summary>
	/// The bindable property key of <see cref="State"/>.
	/// </summary>
	private static readonly BindablePropertyKey StatePropertyKey =
		BindableProperty.CreateReadOnly(nameof(State), typeof(PdfViewState), typeof(PdfView), PdfViewState.Empty);

	/// <summary>
	/// The bindable property key of <see cref="Error"/>.
	/// </summary>
	private static readonly BindablePropertyKey ErrorPropertyKey =
		BindableProperty.CreateReadOnly(nameof(Error), typeof(PdfLoadError), typeof(PdfView), PdfLoadError.None);

	/// <summary>
	/// The bindable property key of <see cref="PageCount"/>.
	/// </summary>
	private static readonly BindablePropertyKey PageCountPropertyKey =
		BindableProperty.CreateReadOnly(nameof(PageCount), typeof(int), typeof(PdfView), 0);

	/// <summary>
	/// The bindable property key of <see cref="CurrentPage"/>.
	/// </summary>
	private static readonly BindablePropertyKey CurrentPagePropertyKey =
		BindableProperty.CreateReadOnly(nameof(CurrentPage), typeof(int), typeof(PdfView), 0);

	/// <summary>
	/// The bindable property key of <see cref="SelectedText"/>.
	/// </summary>
	private static readonly BindablePropertyKey SelectedTextPropertyKey =
		BindableProperty.CreateReadOnly(nameof(SelectedText), typeof(string), typeof(PdfView), string.Empty);

	/// <summary>
	/// The bindable property key of <see cref="SearchResultCount"/>.
	/// </summary>
	private static readonly BindablePropertyKey SearchResultCountPropertyKey =
		BindableProperty.CreateReadOnly(nameof(SearchResultCount), typeof(int), typeof(PdfView), 0);

	/// <summary>
	/// The bindable property key of <see cref="SearchResultIndex"/>.
	/// </summary>
	private static readonly BindablePropertyKey SearchResultIndexPropertyKey =
		BindableProperty.CreateReadOnly(nameof(SearchResultIndex), typeof(int), typeof(PdfView), 0);

	/// <summary>
	/// The bindable property key of <see cref="Zoom"/>.
	/// </summary>
	private static readonly BindablePropertyKey ZoomPropertyKey =
		BindableProperty.CreateReadOnly(nameof(Zoom), typeof(double), typeof(PdfView), 1d);

	/// <summary>
	/// The bindable property key of <see cref="HasReachedEnd"/>.
	/// </summary>
	private static readonly BindablePropertyKey HasReachedEndPropertyKey =
		BindableProperty.CreateReadOnly(nameof(HasReachedEnd), typeof(bool), typeof(PdfView), false);

	/// <summary>
	/// The bindable property of <see cref="State"/>.
	/// </summary>
	public static readonly BindableProperty StateProperty = StatePropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="Zoom"/>.
	/// </summary>
	public static readonly BindableProperty ZoomProperty = ZoomPropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="HasReachedEnd"/>.
	/// </summary>
	public static readonly BindableProperty HasReachedEndProperty = HasReachedEndPropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="SearchResultCount"/>.
	/// </summary>
	public static readonly BindableProperty SearchResultCountProperty = SearchResultCountPropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="SelectedText"/>.
	/// </summary>
	public static readonly BindableProperty SelectedTextProperty = SelectedTextPropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="SearchResultIndex"/>.
	/// </summary>
	public static readonly BindableProperty SearchResultIndexProperty = SearchResultIndexPropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="Error"/>.
	/// </summary>
	public static readonly BindableProperty ErrorProperty = ErrorPropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="PageCount"/>.
	/// </summary>
	public static readonly BindableProperty PageCountProperty = PageCountPropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="CurrentPage"/>.
	/// </summary>
	public static readonly BindableProperty CurrentPageProperty = CurrentPagePropertyKey.BindableProperty;

	/// <summary>
	/// The followers of <see cref="DocumentChanged"/>, held weakly: the thumbnails of a list do not live as long as the
	/// viewer because of it.
	/// </summary>
	private readonly WeakEventManager documentEvents = new();

	/// <summary>
	/// The position to show once the document is shown (<see cref="GoTo"/> called before), or <see langword="null"/>.
	/// </summary>
	private PdfViewPosition? pendingPosition;

	/// <summary>
	/// Raised when the document is shown.
	/// </summary>
	public event EventHandler<PdfDocumentLoadedEventArgs>? DocumentLoaded;

	/// <summary>
	/// Raised when the document cannot be shown.
	/// </summary>
	public event EventHandler<PdfDocumentFailedEventArgs>? DocumentFailed;

	/// <summary>
	/// Raised when a link to a web address (or to another file) is touched; unless the app sets
	/// <see cref="PdfLinkTappedEventArgs.Handled"/>, the library opens it with the system (only the schemes of
	/// <see cref="AdvancedPdfOptions.OpenLinkSchemes"/>, by default web pages and e-mail). The links to a page of the
	/// document move the view without the event.
	/// </summary>
	public event EventHandler<PdfLinkTappedEventArgs>? LinkTapped;

	/// <summary>
	/// Raised when a page is touched outside its links (one tap, after the time of a double tap), with the point on the
	/// page as seen: e.g. to place a signature where the user touches (<see cref="Signing.FixedAreaPlacement"/>), or to
	/// show or hide the controls of the app.
	/// </summary>
	public event EventHandler<PdfPageTappedEventArgs>? PageTapped;

	/// <summary>
	/// Raised once per document, when the end of its last page is seen (<see cref="HasReachedEnd"/>): e.g. to enable
	/// "Accept" after the terms were read to the end.
	/// </summary>
	public event EventHandler? ReachedEnd;

	/// <summary>
	/// Raised at every change of the state, after it (a document opened or closed): the thumbnails draw again.
	/// </summary>
	internal event EventHandler DocumentChanged
	{
		add => this.documentEvents.AddEventHandler(value);
		remove => this.documentEvents.RemoveEventHandler(value);
	}

	/// <summary>
	/// Gets or sets the document.
	/// </summary>
	public PdfSource? Source
	{
		get => (PdfSource?)GetValue(SourceProperty);
		set => SetValue(SourceProperty, value);
	}

	/// <summary>
	/// Gets or sets what asks the password of a protected document: the app shows its own request and gives the
	/// password, or <see langword="null"/> to stop (the view goes to <see cref="PdfViewState.PasswordRequired"/>). Called on
	/// the main thread; asked again, with <see cref="PdfPasswordRequest.IsRetry"/>, after a wrong password.
	/// </summary>
	public Func<PdfPasswordRequest, Task<string?>>? PasswordProvider
	{
		get => (Func<PdfPasswordRequest, Task<string?>>?)GetValue(PasswordProviderProperty);
		set => SetValue(PasswordProviderProperty, value);
	}

	/// <summary>
	/// Gets or sets the space between two pages (default 12).
	/// </summary>
	public double PageSpacing
	{
		get => (double)GetValue(PageSpacingProperty);
		set => SetValue(PageSpacingProperty, value);
	}

	/// <summary>
	/// Gets or sets the space around the pages (default 12).
	/// </summary>
	public double PagePadding
	{
		get => (double)GetValue(PagePaddingProperty);
		set => SetValue(PagePaddingProperty, value);
	}

	/// <summary>
	/// Gets or sets the widest a page is shown when it fits the view, e.g. on tablets (default: the width of the view).
	/// </summary>
	public double MaxPageWidth
	{
		get => (double)GetValue(MaxPageWidthProperty);
		set => SetValue(MaxPageWidthProperty, value);
	}

	/// <summary>
	/// Gets or sets the largest zoom, from the pages fitted (default 5).
	/// </summary>
	public double MaxZoom
	{
		get => (double)GetValue(MaxZoomProperty);
		set => SetValue(MaxZoomProperty, value);
	}

	/// <summary>
	/// Gets or sets the zoom of a double tap (default 2.5); a second double tap goes back to the pages fitted. On iOS the
	/// double tap of PDFKit.
	/// </summary>
	public double DoubleTapZoom
	{
		get => (double)GetValue(DoubleTapZoomProperty);
		set => SetValue(DoubleTapZoomProperty, value);
	}

	/// <summary>
	/// Gets or sets the color under the pages, for the documents with transparent pages (default white).
	/// </summary>
	public Color PageBackgroundColor
	{
		get => (Color)GetValue(PageBackgroundColorProperty);
		set => SetValue(PageBackgroundColorProperty, value);
	}

	/// <summary>
	/// Gets or sets what the screen readers say of the view: a format with the page ({0}) and the pages ({1}) (default
	/// "Page {0} of {1}").
	/// </summary>
	public string PageDescriptionFormat
	{
		get => (string)GetValue(PageDescriptionFormatProperty);
		set => SetValue(PageDescriptionFormatProperty, value);
	}

	/// <summary>
	/// Gets or sets the color of the texts found by <see cref="SearchAsync"/> (default a light yellow).
	/// </summary>
	public Color SearchHighlightColor
	{
		get => (Color)GetValue(SearchHighlightColorProperty);
		set => SetValue(SearchHighlightColorProperty, value);
	}

	/// <summary>
	/// Gets or sets the color of the text found shown now (default an orange).
	/// </summary>
	public Color CurrentSearchHighlightColor
	{
		get => (Color)GetValue(CurrentSearchHighlightColorProperty);
		set => SetValue(CurrentSearchHighlightColorProperty, value);
	}

	/// <summary>
	/// Gets or sets the color of the selection of the text and of its handles on Android (the selection is drawn with it
	/// at a third of its opacity); iOS uses the selection of PDFKit.
	/// </summary>
	public Color SelectionColor
	{
		get => (Color)GetValue(SelectionColorProperty);
		set => SetValue(SelectionColorProperty, value);
	}

	/// <summary>
	/// Gets or sets what the pages fit at zoom 1: the width of the view (default), or the whole page. A double tap goes
	/// back to it.
	/// </summary>
	public PdfZoomMode ZoomMode
	{
		get => (PdfZoomMode)GetValue(ZoomModeProperty);
		set => SetValue(ZoomModeProperty, value);
	}

	/// <summary>
	/// Gets or sets the direction of the pages: one under the other (default), or one beside the other, scrolled
	/// sideways. <see cref="ZoomMode"/> keeps its meaning: the pages fit the width of the view, or the whole view.
	/// </summary>
	public PdfPageLayout PageLayout
	{
		get => (PdfPageLayout)GetValue(PageLayoutProperty);
		set => SetValue(PageLayoutProperty, value);
	}

	/// <summary>
	/// Gets or sets how many pages are shown side by side: one (default), two (1-2, 3-4), or two as in a printed book
	/// (the cover on its own, then 2-3, 4-5). The two pages of a spread fit the view together.
	/// </summary>
	public PdfPageSpread PageSpread
	{
		get => (PdfPageSpread)GetValue(PageSpreadProperty);
		set => SetValue(PageSpreadProperty, value);
	}

	/// <summary>
	/// Gets or sets how the view moves from page to page (a pair of pages with <see cref="PageSpread"/>): all the pages
	/// scrolled freely (default); one page at a time, settled on by a swipe; only the current page, turned by a swipe or
	/// by the app; or only the current page, turned only by the app. <see cref="PdfPageMode.Snap"/> shows each page whole;
	/// with only the current page shown, <see cref="ZoomMode"/> fits each page on its own (the width, or the whole page).
	/// </summary>
	public PdfPageMode PageMode
	{
		get => (PdfPageMode)GetValue(PageModeProperty);
		set => SetValue(PageModeProperty, value);
	}

	/// <summary>
	/// Gets or sets a value indicating whether the pages are shown with their colors inverted (light text on a dark page),
	/// for reading in the dark; the thumbnails of the view follow it.
	/// </summary>
	public bool NightMode
	{
		get => (bool)GetValue(NightModeProperty);
		set => SetValue(NightModeProperty, value);
	}

	/// <summary>
	/// Gets what the view shows.
	/// </summary>
	public PdfViewState State => (PdfViewState)GetValue(StateProperty);

	/// <summary>
	/// Gets the zoom of the view: 1 for the pages fitted (<see cref="ZoomMode"/>), up to <see cref="MaxZoom"/>. Changed by
	/// the fingers and by <see cref="ZoomTo"/>.
	/// </summary>
	public double Zoom => (double)GetValue(ZoomProperty);

	/// <summary>
	/// Gets a value indicating whether the end of the last page was seen since the document was shown
	/// (<see cref="ReachedEnd"/>); a document shorter than the view has reached it at once.
	/// </summary>
	public bool HasReachedEnd => (bool)GetValue(HasReachedEndProperty);

	/// <summary>
	/// Gets the text selected by the user (a long press on a word, then the handles), or empty. The menu of the system
	/// copies it.
	/// </summary>
	public string SelectedText => (string)GetValue(SelectedTextProperty);

	/// <summary>
	/// Gets how many times the text of the last search was found; 0 without search.
	/// </summary>
	public int SearchResultCount => (int)GetValue(SearchResultCountProperty);

	/// <summary>
	/// Gets the text found shown now, from 1; 0 without results.
	/// </summary>
	public int SearchResultIndex => (int)GetValue(SearchResultIndexProperty);

	/// <summary>
	/// Gets why the document cannot be shown, when <see cref="State"/> is <see cref="PdfViewState.Failed"/>.
	/// </summary>
	public PdfLoadError Error => (PdfLoadError)GetValue(ErrorProperty);

	/// <summary>
	/// Gets the pages of the document, 0 when none is shown.
	/// </summary>
	public int PageCount => (int)GetValue(PageCountProperty);

	/// <summary>
	/// Gets the page in the middle of the view, from 1; 0 when no document is shown.
	/// </summary>
	public int CurrentPage => (int)GetValue(CurrentPageProperty);

	/// <summary>
	/// Shows a page at the top of the view.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="animated">Whether the view scrolls to it.</param>
	public void GoToPage(int page, bool animated = false) => Handler?.Invoke(nameof(GoToPage), new PdfGoToPageRequest(page, animated));

	/// <summary>
	/// Zooms the view around its middle.
	/// </summary>
	/// <param name="zoom">The zoom: 1 for the pages fitted (<see cref="ZoomMode"/>), up to <see cref="MaxZoom"/>.</param>
	/// <param name="animated">Whether the zoom changes with an animation (Android; PDFKit has none).</param>
	public void ZoomTo(double zoom, bool animated = false)
	{
		if (double.IsFinite(zoom) && zoom > 0)
		{
			Handler?.Invoke(nameof(ZoomTo), new PdfZoomRequest(zoom, animated));
		}
	}

	/// <summary>
	/// Gives where the view is in the document, to restore it later with <see cref="GoTo"/> (e.g. saved with
	/// <see cref="PdfViewPosition.ToString"/> when the page of the app disappears).
	/// </summary>
	/// <returns>The position, or <see langword="null"/> when no document is shown.</returns>
	public PdfViewPosition? GetPosition()
		=> State == PdfViewState.Loaded && Handler is PdfViewHandler handler ? handler.GetPosition() : null;

	/// <summary>
	/// Shows a position given by <see cref="GetPosition"/>. Called before the document is shown (right after setting
	/// <see cref="Source"/>), the position is shown as soon as it is; a new source, or a document that fails, discards it.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <param name="animated">Whether the view moves there with an animation (Android).</param>
	public void GoTo(PdfViewPosition position, bool animated = false)
	{
		ArgumentNullException.ThrowIfNull(position);
		if (State == PdfViewState.Loaded && Handler != null)
		{
			this.pendingPosition = null;
			Handler.Invoke(nameof(GoTo), new PdfGoToPositionRequest(position, animated));
		}
		else
		{
			this.pendingPosition = position;
		}
	}

	/// <summary>
	/// Converts a point of the view (in its units, from its top left corner) to a point of the page under it: e.g. to
	/// place a signature or a stamp of the app where something was drawn over the viewer.
	/// </summary>
	/// <param name="point">The point of the view.</param>
	/// <returns>The page under the point (the nearest one in the space between pages) and the point on it; <see langword="null"/> without document.</returns>
	public PdfPagePoint? ViewToPage(Point point)
		=> State == PdfViewState.Loaded && Handler is PdfViewHandler handler ? handler.ViewToPage(point) : null;

	/// <summary>
	/// Converts a point of a page to a point of the view, the inverse of <see cref="ViewToPage"/>: e.g. to draw over the
	/// viewer something that belongs to a page (it moves with the scrolling and the zoom).
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="position">The point on the page, in points from its top left corner as seen.</param>
	/// <returns>The point of the view (outside the view when the point is not in view); <see langword="null"/> without document.</returns>
	public Point? PageToView(int page, Point position)
		=> State == PdfViewState.Loaded && Handler is PdfViewHandler handler ? handler.PageToView(page, position) : null;

	/// <summary>
	/// Prints the document shown with the print dialog of the system.
	/// </summary>
	/// <param name="jobName">The name of the print job (default the name of the document).</param>
	/// <returns><see langword="false"/> without document or when the dialog could not be shown.</returns>
	/// <remarks>The system prints the file: a document protected by a password prints only where the system opens it.</remarks>
	public Task<bool> PrintAsync(string? jobName = null)
		=> State == PdfViewState.Loaded && (Handler as PdfViewHandler)?.ShownFile is { } path
			? PdfPrinter.PrintAsync(path, jobName ?? Source?.Name)
			: Task.FromResult(false);

	/// <summary>
	/// Shares the file of the document shown with the share sheet of the system (mail, messages, files, other apps).
	/// </summary>
	/// <param name="title">The title of the share sheet, where the system shows one (default the name of the document).</param>
	/// <returns><see langword="false"/> without document.</returns>
	public async Task<bool> ShareAsync(string? title = null)
	{
		if (State != PdfViewState.Loaded || (Handler as PdfViewHandler)?.ShownFile is not { } path)
		{
			return false;
		}

		await Share.Default.RequestAsync(new ShareFileRequest(title ?? Source?.Name ?? string.Empty, new ShareFile(path, "application/pdf")));
		return true;
	}

	/// <summary>
	/// Opens the document again, e.g. to ask again the password after <see cref="PdfViewState.PasswordRequired"/>.
	/// </summary>
	public void Reload() => Handler?.Invoke(nameof(Reload));

	/// <summary>
	/// Searches a text in the document, without regard to upper and lower case and to accents, highlights every
	/// occurrence and shows the first one. A new search replaces the one in progress, whose task is cancelled.
	/// </summary>
	/// <param name="text">The text; empty clears the search.</param>
	/// <returns>How many times the text was found.</returns>
	public Task<int> SearchAsync(string text)
	{
		if (Handler == null || State != PdfViewState.Loaded)
		{
			return Task.FromResult(0);
		}

		var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		Handler.Invoke(nameof(SearchAsync), new PdfSearchRequest(text ?? string.Empty, completion));
		return completion.Task;
	}

	/// <summary>
	/// Reads the outline of the document (its bookmarks): the entries of the first level, each one with the ones under it.
	/// </summary>
	/// <returns>The entries; none when the document has no outline (or none is shown).</returns>
	public Task<IReadOnlyList<PdfOutlineItem>> GetOutlineAsync()
	{
		if (Handler == null || State != PdfViewState.Loaded)
		{
			return Task.FromResult<IReadOnlyList<PdfOutlineItem>>([]);
		}

		var completion = new TaskCompletionSource<IReadOnlyList<PdfOutlineItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
		Handler.Invoke(nameof(GetOutlineAsync), completion);
		return completion.Task;
	}

	/// <summary>
	/// Shows the next text found (after the last one, the first).
	/// </summary>
	public void NextSearchResult() => Handler?.Invoke(nameof(NextSearchResult));

	/// <summary>
	/// Shows the previous text found (before the first one, the last).
	/// </summary>
	public void PreviousSearchResult() => Handler?.Invoke(nameof(PreviousSearchResult));

	/// <summary>
	/// Removes the highlights of the search.
	/// </summary>
	public void ClearSearch() => Handler?.Invoke(nameof(ClearSearch));

	/// <summary>
	/// Removes the selection of the text.
	/// </summary>
	public void ClearSelection() => Handler?.Invoke(nameof(ClearSelection));

	/// <summary>
	/// Gives the size of a page as it is shown (its rotation applied), e.g. to lay out the thumbnails.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The size, in points (1/72 inch); <see cref="Size.Zero"/> without document or for a page not in it.</returns>
	public Size GetPageSize(int page)
	{
		if (State != PdfViewState.Loaded || Handler is not PdfViewHandler handler)
		{
			return Size.Zero;
		}

		Layout.PdfSize size = handler.GetPageSize(page);
		return new Size(size.Width, size.Height);
	}

	/// <summary>
	/// Asks the password to the app.
	/// </summary>
	/// <param name="attempt">The attempt, from 1.</param>
	/// <param name="isRetry">Whether the previous password was wrong.</param>
	/// <returns>The password, or <see langword="null"/> when the app gives none.</returns>
	internal async Task<string?> RequestPasswordAsync(int attempt, bool isRetry)
	{
		Func<PdfPasswordRequest, Task<string?>>? provider = PasswordProvider;
		if (provider == null)
		{
			return null;
		}

		var request = new PdfPasswordRequest(Source?.Name ?? string.Empty, attempt, isRetry);
		return await Dispatcher.DispatchAsync(() => provider(request)).ConfigureAwait(false);
	}

	/// <summary>
	/// The night mode changed: the thumbnails follow it.
	/// </summary>
	private void OnNightModeChanged() => this.documentEvents.HandleEvent(this, EventArgs.Empty, nameof(DocumentChanged));

	/// <summary>
	/// The document is being opened.
	/// </summary>
	internal void SetLoading() => this.SetState(PdfViewState.Loading, PdfLoadError.None, 0);

	/// <summary>
	/// No document.
	/// </summary>
	internal void SetEmpty() => this.SetState(PdfViewState.Empty, PdfLoadError.None, 0);

	/// <summary>
	/// The document needs a password that the app did not give.
	/// </summary>
	internal void SetPasswordRequired() => this.SetState(PdfViewState.PasswordRequired, PdfLoadError.None, 0);

	/// <summary>
	/// The document is shown.
	/// </summary>
	/// <param name="pageCount">Its pages.</param>
	internal void SetLoaded(int pageCount)
	{
		this.SetState(PdfViewState.Loaded, PdfLoadError.None, pageCount);
		SetValue(CurrentPagePropertyKey, pageCount > 0 ? 1 : 0);
		DocumentLoaded?.Invoke(this, new(pageCount));
		if (this.pendingPosition is { } position && State == PdfViewState.Loaded)
		{
			this.GoTo(position);
		}
	}

	/// <summary>
	/// The zoom of the view changed.
	/// </summary>
	/// <param name="zoom">The zoom, 1 for the pages fitted.</param>
	internal void SetZoom(double zoom)
	{
		if (Math.Abs(zoom - Zoom) > 0.0005)
		{
			SetValue(ZoomPropertyKey, zoom);
		}
	}

	/// <summary>
	/// The end of the last page is seen: told once per document.
	/// </summary>
	internal void SetReachedEnd()
	{
		if (!HasReachedEnd && State == PdfViewState.Loaded)
		{
			SetValue(HasReachedEndPropertyKey, true);
			ReachedEnd?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <summary>
	/// A page was touched outside its links.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="position">The point, in points on the page as seen.</param>
	internal void OnPageTapped(int page, Point position) => PageTapped?.Invoke(this, new PdfPageTappedEventArgs(page, position));

	/// <summary>
	/// The document cannot be shown.
	/// </summary>
	/// <param name="error">Why.</param>
	/// <param name="exception">The exception of the engine, when there is one.</param>
	internal void SetFailed(PdfLoadError error, Exception? exception)
	{
		this.pendingPosition = null;
		this.SetState(PdfViewState.Failed, error, 0);
		DocumentFailed?.Invoke(this, new(error, exception));
	}

	/// <summary>
	/// The page in the middle of the view changed.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	internal void SetCurrentPage(int page) => SetValue(CurrentPagePropertyKey, page);

	/// <summary>
	/// A link to a web address was touched: the app is told, and the system opens it unless the app handled it or its
	/// scheme is not allowed.
	/// </summary>
	/// <param name="uri">The address.</param>
	internal async void OnLinkTapped(Uri uri)
	{
		var args = new PdfLinkTappedEventArgs(uri);
		LinkTapped?.Invoke(this, args);
		if (args.Handled || !OpensByItself(uri))
		{
			return;
		}

		try
		{
			await Launcher.Default.OpenAsync(uri);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// No app opens the address: nothing to do
		}
	}

	/// <summary>
	/// Tells whether the viewer opens a link by itself when the app does not handle it: only the schemes of
	/// <see cref="AdvancedPdfOptions.OpenLinkSchemes"/>, not any address a document holds.
	/// </summary>
	/// <param name="uri">The address.</param>
	/// <returns><see langword="true"/> when its scheme is allowed.</returns>
	internal static bool OpensByItself(Uri uri)
		=> uri.IsAbsoluteUri && (AdvancedPdfOptions.Current.OpenLinkSchemes ?? []).Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// The selection of the text changed.
	/// </summary>
	/// <param name="text">The text selected, or empty.</param>
	internal void SetSelectedText(string text) => SetValue(SelectedTextPropertyKey, text ?? string.Empty);

	/// <summary>
	/// The results of the search changed.
	/// </summary>
	/// <param name="count">How many texts were found.</param>
	/// <param name="index">The text shown, from 1 (0: none).</param>
	internal void SetSearchState(int count, int index)
	{
		SetValue(SearchResultCountPropertyKey, count);
		SetValue(SearchResultIndexPropertyKey, index);
	}

	/// <summary>
	/// Gives the description for the screen readers.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="pageCount">The pages.</param>
	/// <returns>The description.</returns>
	internal string DescribePage(int page, int pageCount)
	{
		try
		{
			return string.Format(System.Globalization.CultureInfo.CurrentCulture, PageDescriptionFormat ?? string.Empty, page, pageCount);
		}
		catch (FormatException)
		{
			return $"{page} / {pageCount}";
		}
	}

	/// <summary>
	/// Maps the outcome of the opening flow to the state of the view.
	/// </summary>
	/// <typeparam name="T">The document of the engine.</typeparam>
	/// <param name="result">The outcome, not opened.</param>
	internal void SetNotOpened<T>(PdfOpenResult<T> result)
		where T : class
	{
		switch (result.Status)
		{
			case PdfOpenStatus.PasswordNotGiven:
				SetPasswordRequired();
				break;
			case PdfOpenStatus.FileNotFound:
				SetFailed(PdfLoadError.FileNotFound, result.Exception);
				break;
			case PdfOpenStatus.TooLarge:
				SetFailed(PdfLoadError.TooLarge, result.Exception);
				break;
			default:
				SetFailed(PdfLoadError.Unreadable, result.Exception);
				break;
		}
	}

	/// <summary>
	/// Sets the error, the pages and the state together; the current page goes back to none. The state last, so who
	/// follows it reads the error and the pages of the new state.
	/// </summary>
	/// <param name="state">The state.</param>
	/// <param name="error">The error.</param>
	/// <param name="pageCount">The pages.</param>
	private void SetState(PdfViewState state, PdfLoadError error, int pageCount)
	{
		SetValue(ErrorPropertyKey, error);
		SetValue(PageCountPropertyKey, pageCount);
		SetValue(CurrentPagePropertyKey, 0);
		SetValue(ZoomPropertyKey, 1d);
		SetValue(HasReachedEndPropertyKey, false);
		this.SetSearchState(0, 0);
		this.SetSelectedText(string.Empty);
		this.ResetAnnotations(pageCount);
		SetValue(StatePropertyKey, state);
		this.documentEvents.HandleEvent(this, EventArgs.Empty, nameof(DocumentChanged));
	}
}

/// <summary>
/// The arguments of the command <see cref="PdfView.GoToPage"/> for the handlers.
/// </summary>
/// <param name="Page">The page, from 1.</param>
/// <param name="Animated">Whether the view scrolls to it.</param>
internal sealed record PdfGoToPageRequest(int Page, bool Animated);

/// <summary>
/// The arguments of the command <see cref="PdfView.ZoomTo"/> for the handlers.
/// </summary>
/// <param name="Zoom">The zoom, 1 for the pages fitted.</param>
/// <param name="Animated">Whether the zoom is animated.</param>
internal sealed record PdfZoomRequest(double Zoom, bool Animated);

/// <summary>
/// The arguments of the command <see cref="PdfView.GoTo"/> for the handlers.
/// </summary>
/// <param name="Position">The position.</param>
/// <param name="Animated">Whether the view moves there with an animation.</param>
internal sealed record PdfGoToPositionRequest(PdfViewPosition Position, bool Animated);

/// <summary>
/// The arguments of the command <see cref="PdfView.SearchAsync"/> for the handlers.
/// </summary>
/// <param name="Text">The text to search.</param>
/// <param name="Completion">Gives how many times the text was found.</param>
internal sealed record PdfSearchRequest(string Text, TaskCompletionSource<int> Completion);
