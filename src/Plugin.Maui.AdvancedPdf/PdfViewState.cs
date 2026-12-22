// --------------------------------------------------------------------------------------------------------------------
// File:        PdfViewState.cs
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

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// What a <see cref="PdfView"/> shows.
/// </summary>
public enum PdfViewState
{
	/// <summary>
	/// No document.
	/// </summary>
	Empty,

	/// <summary>
	/// The document is being opened.
	/// </summary>
	Loading,

	/// <summary>
	/// The document needs a password and none was given (no <see cref="PdfView.PasswordProvider"/>, or the request was
	/// cancelled). <see cref="PdfView.Reload"/> asks again.
	/// </summary>
	PasswordRequired,

	/// <summary>
	/// The document is shown.
	/// </summary>
	Loaded,

	/// <summary>
	/// The document cannot be shown: <see cref="PdfView.Error"/> tells why.
	/// </summary>
	Failed,
}

/// <summary>
/// Why a <see cref="PdfView"/> cannot show its document.
/// </summary>
public enum PdfLoadError
{
	/// <summary>
	/// No error.
	/// </summary>
	None,

	/// <summary>
	/// The file does not exist or cannot be opened.
	/// </summary>
	FileNotFound,

	/// <summary>
	/// The file is not a PDF document, or it is damaged.
	/// </summary>
	Unreadable,

	/// <summary>
	/// The password protected file is too large, or too slow, to be unlocked by the library on this Android version
	/// (<see cref="AdvancedPdfOptions"/>): another app may open it.
	/// </summary>
	TooLarge,

	/// <summary>
	/// The document could not be read from its source: a download that failed (no network, an error of the server), or
	/// a stream that failed (<see cref="PdfDocumentFailedEventArgs.Exception"/> tells why).
	/// </summary>
	SourceUnavailable,
}

/// <summary>
/// What a <see cref="PdfView"/> fits in the view at zoom 1 (<see cref="PdfView.ZoomMode"/>).
/// </summary>
public enum PdfZoomMode
{
	/// <summary>
	/// The pages fill the width of the view (at most <see cref="PdfView.MaxPageWidth"/>): reading documents.
	/// </summary>
	FitWidth,

	/// <summary>
	/// Every page is seen whole, its width and its height in the view: slides, drawings, pages turned one by one.
	/// </summary>
	FitPage,
}

/// <summary>
/// The direction in which a <see cref="PdfView"/> lays out its pages (<see cref="PdfView.PageLayout"/>).
/// </summary>
public enum PdfPageLayout
{
	/// <summary>
	/// The pages one under the other, scrolled up and down: reading documents.
	/// </summary>
	Vertical,

	/// <summary>
	/// The pages one beside the other, from left to right, scrolled sideways: presentations, catalogues, magazines.
	/// </summary>
	Horizontal,
}

/// <summary>
/// How many pages a <see cref="PdfView"/> shows side by side (<see cref="PdfView.PageSpread"/>).
/// </summary>
public enum PdfPageSpread
{
	/// <summary>
	/// One page at a time.
	/// </summary>
	Single,

	/// <summary>
	/// Two pages side by side: 1-2, 3-4, 5-6. A last page on its own stays on the left.
	/// </summary>
	TwoPages,

	/// <summary>
	/// Two pages side by side as in a printed book: the first page (the cover) on its own on the right, then 2-3, 4-5,
	/// so the even pages are on the left.
	/// </summary>
	Book,
}

/// <summary>
/// How a <see cref="PdfView"/> moves from page to page (<see cref="PdfView.PageMode"/>). Every mode works with
/// <see cref="PdfView.PageLayout"/> and <see cref="PdfView.PageSpread"/>: a "page" is a pair of pages with two side by side.
/// </summary>
public enum PdfPageMode
{
	/// <summary>
	/// All the pages one after the other, scrolled freely (default).
	/// </summary>
	Continuous,

	/// <summary>
	/// One page at a time: a swipe settles on the next or the previous page, each seen whole (whatever
	/// <see cref="PdfView.ZoomMode"/>). When zoomed in, the fingers move freely, also to the pages around.
	/// </summary>
	Snap,

	/// <summary>
	/// Only the current page is shown, fitted as <see cref="PdfView.ZoomMode"/> asks (each page on its own): a swipe turns
	/// to the next or the previous one; a page longer than the view, or zoomed in, is scrolled within and turned by a
	/// swipe at its edge. The thumbnails, the outline, the links, the search and the app change it too.
	/// </summary>
	SinglePage,

	/// <summary>
	/// Only the current page is shown, fitted as <see cref="PdfView.ZoomMode"/> asks (each page on its own), and only the
	/// app changes it (<see cref="PdfView.GoToPage"/>, thumbnails, outline, links, search): swipes do not turn the page,
	/// and the fingers move only within it. For forms, contracts and guided presentations.
	/// </summary>
	SinglePageNoSwipe,
}

/// <summary>
/// A touch on a page of a <see cref="PdfView"/> (<see cref="PdfView.PageTapped"/>), outside the links.
/// </summary>
/// <param name="page">The page, from 1.</param>
/// <param name="position">The point, in points on the page as seen (crop box and rotation applied).</param>
public sealed class PdfPageTappedEventArgs(int page, Point position) : EventArgs
{
	/// <summary>
	/// Gets the page, from 1.
	/// </summary>
	public int Page { get; } = page;

	/// <summary>
	/// Gets the point touched, in points (1/72 inch) from the top left corner of the page as seen: the space of
	/// <see cref="Signing.PdfSignatureTarget.Area"/>, so a signature can be placed where the user touches.
	/// </summary>
	public Point Position { get; } = position;
}

/// <summary>
/// A request of the password of a document, made by a <see cref="PdfView"/> to its
/// <see cref="PdfView.PasswordProvider"/>.
/// </summary>
/// <param name="DocumentName">The name of the document.</param>
/// <param name="Attempt">The attempt, from 1.</param>
/// <param name="IsRetry">Whether the previous password was wrong.</param>
public sealed record PdfPasswordRequest(string DocumentName, int Attempt, bool IsRetry);

/// <summary>
/// The arguments of <see cref="PdfView.DocumentLoaded"/>.
/// </summary>
/// <param name="pageCount">The pages of the document.</param>
public sealed class PdfDocumentLoadedEventArgs(int pageCount) : EventArgs
{
	/// <summary>
	/// Gets the pages of the document.
	/// </summary>
	public int PageCount { get; } = pageCount;
}

/// <summary>
/// The arguments of <see cref="PdfView.DocumentFailed"/>.
/// </summary>
/// <param name="error">Why the document cannot be shown.</param>
/// <param name="exception">The exception of the engine, when there is one.</param>
public sealed class PdfDocumentFailedEventArgs(PdfLoadError error, Exception? exception) : EventArgs
{
	/// <summary>
	/// Gets why the document cannot be shown.
	/// </summary>
	public PdfLoadError Error { get; } = error;

	/// <summary>
	/// Gets the exception of the engine, when there is one.
	/// </summary>
	public Exception? Exception { get; } = exception;
}
