// --------------------------------------------------------------------------------------------------------------------
// File:        ViewerPage.xaml.cs
// Project:     AdvancedPdf.Showcase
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

using System.ComponentModel;
using AdvancedPdf.Showcase.Models;
using Plugin.Maui.AdvancedPdf;
using Plugin.Maui.AdvancedPdf.Signing;

namespace AdvancedPdf.Showcase.Pages;

/// <summary>
/// A document in the <see cref="PdfView"/> of the library, with every feature wired to an interface of the app: the
/// states (opening, password not given, failure), the password asked in the page, the search with "2 of 7", the strip of
/// the thumbnails, the outline, the links asked before opening, the text selected and the signature
/// (<see cref="SignPage"/>); the night mode, the fit of the whole page, the zoom, signing where the page is touched,
/// share and print in the menu; the position kept between two openings; "Accept" at the end of the terms.
/// </summary>
public partial class ViewerPage : ContentPage
{
	/// <summary>
	/// How long the search waits after the last key.
	/// </summary>
	private static readonly TimeSpan SearchPause = TimeSpan.FromMilliseconds(350);

	/// <summary>
	/// Whether the demo of the environment variables was applied (once per run of the app).
	/// </summary>
	private static bool demoApplied;

	/// <summary>
	/// The PDF file, to sign it; <see langword="null"/> for a document that is not a file of the app.
	/// </summary>
	private readonly string? path;

	/// <summary>
	/// The key of the position of the document in the preferences.
	/// </summary>
	private readonly string positionKey;

	/// <summary>
	/// The signature being placed by hand, or <see langword="null"/>.
	/// </summary>
	private PdfSignatureInk? placing;

	/// <summary>
	/// The password asked now, or <see langword="null"/>.
	/// </summary>
	private TaskCompletionSource<string?>? password;

	/// <summary>
	/// The last password given, for the document opened again; <see langword="null"/> without one.
	/// </summary>
	private string? given;

	/// <summary>
	/// When the file was written, as it is shown; <see langword="null"/> before another page is over this one.
	/// </summary>
	private DateTime? shownAt;

	/// <summary>
	/// The pause of the search in progress.
	/// </summary>
	private CancellationTokenSource? searchPause;

	/// <summary>
	/// The text searched last.
	/// </summary>
	private string searched = string.Empty;

	/// <summary>
	/// The pages of the strip of the thumbnails.
	/// </summary>
	private List<PageItem> pages = [];

	/// <summary>
	/// The page highlighted in the strip, or <see langword="null"/>.
	/// </summary>
	private PageItem? current;

	/// <summary>
	/// Initializes a new instance of the <see cref="ViewerPage"/> class.
	/// </summary>
	/// <param name="source">The document.</param>
	/// <param name="title">The title of the page.</param>
	/// <param name="path">The file of the document, to sign it; <see langword="null"/> when it is not a file of the app.</param>
	/// <param name="terms">Whether the document is terms to accept: "Accept" is enabled at its end.</param>
	/// <param name="start">Where the document opens; by default where the user left it.</param>
	public ViewerPage(PdfSource source, string title, string? path = null, bool terms = false, PdfViewPosition? start = null)
	{
		InitializeComponent();
		this.path = path;
		this.positionKey = "position:" + (path ?? (source as UriPdfSource)?.Uri.AbsoluteUri ?? source.Name);
		Title = title;
		TermsBar.IsVisible = terms;
		if (path == null)
		{
			ToolbarItems.Remove(SignItem);
		}

		Viewer.PasswordProvider = this.AskPasswordAsync;
		Viewer.LinkTapped += this.OnLinkTapped;
		Viewer.PropertyChanged += this.OnViewerChanged;
		Viewer.Source = source;

		// Given before the document is shown: the view goes there as soon as it is
		if (start != null)
		{
			Viewer.GoTo(start);
		}
		else if (PdfViewPosition.TryParse(Preferences.Default.Get<string?>(this.positionKey, null), out PdfViewPosition? saved))
		{
			Viewer.GoTo(saved);
		}
	}

	/// <summary>
	/// The page comes back: a document annotated meanwhile is shown as it is now, where it was.
	/// </summary>
	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (this.path != null && this.shownAt is { } before && File.GetLastWriteTimeUtc(this.path) != before)
		{
			PdfViewPosition? position = Viewer.GetPosition();
			Viewer.Reload();
			if (position != null)
			{
				Viewer.GoTo(position);
			}
		}
	}

	/// <summary>
	/// The page goes: the position is kept for the next opening.
	/// </summary>
	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		this.shownAt = this.path == null ? null : File.GetLastWriteTimeUtc(this.path);
		if (Viewer.GetPosition() is { } position)
		{
			Preferences.Default.Set(this.positionKey, position.ToString());
		}
	}

	/// <summary>
	/// The back of Android: closes the panel of the outline first, then the search.
	/// </summary>
	/// <returns><see langword="true"/> when a panel was closed.</returns>
	protected override bool OnBackButtonPressed()
	{
		if (OutlinePanel.IsVisible)
		{
			OutlinePanel.IsVisible = false;
			return true;
		}

		if (SearchBar.IsVisible)
		{
			this.CloseSearch();
			return true;
		}

		if (this.placing != null)
		{
			this.StopPlacing();
			return true;
		}

		return base.OnBackButtonPressed();
	}

	/// <summary>
	/// Follows the viewer: its state, the page shown, the results of the search, the text selected.
	/// </summary>
	/// <param name="sender">The viewer.</param>
	/// <param name="e">The property changed.</param>
	private void OnViewerChanged(object? sender, PropertyChangedEventArgs e)
	{
		switch (e.PropertyName)
		{
			case nameof(PdfView.State):
				this.ShowState();
				break;
			case nameof(PdfView.CurrentPage) or nameof(PdfView.Zoom):
				this.ShowPage();
				break;
			case nameof(PdfView.HasReachedEnd):
				AcceptButton.IsEnabled = Viewer.HasReachedEnd;
				TermsLabel.Text = Viewer.HasReachedEnd ? "You read the whole document." : "Read to the end to accept.";
				break;
			case nameof(PdfView.SearchResultCount) or nameof(PdfView.SearchResultIndex):
				this.ShowSearchCount();
				break;
			case nameof(PdfView.SelectedText):
				SelectionBar.IsVisible = Viewer.SelectedText.Length > 0;
				SelectionLabel.Text = $"“{Viewer.SelectedText}”";
				break;
		}
	}

	/// <summary>
	/// Shows the state of the document: the spinner, the message of a password not given or of a failure, the pages.
	/// </summary>
	private void ShowState()
	{
		PdfViewState state = Viewer.State;
		LoadingPanel.IsVisible = state == PdfViewState.Loading;
		MessagePanel.IsVisible = state is PdfViewState.PasswordRequired or PdfViewState.Failed;
		MessageButton.IsVisible = state == PdfViewState.PasswordRequired;
		if (state == PdfViewState.PasswordRequired)
		{
			MessageTitle.Text = "Protected document";
			MessageText.Text = "The document needs a password to be opened.";
		}
		else if (state == PdfViewState.Failed)
		{
			MessageTitle.Text = "The document cannot be shown";
			MessageText.Text = Viewer.Error switch
			{
				PdfLoadError.FileNotFound => "The file is no longer on the device.",
				PdfLoadError.TooLarge => "The file is too large to be unlocked on this Android version.",
				PdfLoadError.SourceUnavailable => "The document could not be downloaded. Check the connection and try again.",
				_ => "The file is damaged, or it is not a PDF document.",
			};
		}

		this.pages = state == PdfViewState.Loaded ? [.. Enumerable.Range(1, Viewer.PageCount).Select(page => new PageItem(page))] : [];
		this.current = null;
		Thumbnails.ItemsSource = this.pages;
		OutlineList.ItemsSource = null;
		this.ShowPage();

		// PDF_DEMO_SIGN: the signature page opens by itself, once (screenshots and checks on simulators)
		if (state == PdfViewState.Loaded && SignPage.DemoPending)
		{
			this.OnSignClicked(this, EventArgs.Empty);
		}
		else if (state == PdfViewState.Loaded && !demoApplied)
		{
			demoApplied = true;
			this.ApplyDemo();
		}
	}

	/// <summary>
	/// Shows a feature by itself, for screenshots and checks on simulators, from environment variables:
	/// <c>PDF_DEMO_PAGE</c> (a page), <c>PDF_DEMO_SEARCH</c> (a text searched), <c>PDF_DEMO_PAGES</c> (the strip of the
	/// thumbnails), <c>PDF_DEMO_OUTLINE</c> (the panel of the outline), <c>PDF_DEMO_NIGHT</c> (the night mode),
	/// <c>PDF_DEMO_FIT=page</c> (the whole page), <c>PDF_DEMO_LAYOUT=horizontal</c>, <c>PDF_DEMO_SPREAD=two|book</c> and
	/// <c>PDF_DEMO_MODE=snap|single|single-noswipe</c> (the arrangement of the pages), <c>PDF_DEMO_ZOOM</c> (a zoom), <c>PDF_DEMO_PLACE</c> (the signature
	/// placed by hand, with <c>PDF_DEMO_PLACE_BOX</c> and <c>PDF_DEMO_PLACE_SIGN</c>), <c>PDF_DEMO_POSITION</c> (a position, the one read back on the console) and
	/// <c>PDF_DEMO_SHOT</c> (the window saved to a PNG file); e.g.
	/// <c>SIMCTL_CHILD_PDF_DEMO=field-guide SIMCTL_CHILD_PDF_DEMO_SEARCH=feeder xcrun simctl launch …</c>.
	/// </summary>
	private async void ApplyDemo()
	{
		if (int.TryParse(Environment.GetEnvironmentVariable("PDF_DEMO_PAGE"), out int page))
		{
			// After the first layout, when the pages have their places
			await Task.Delay(500);
			Viewer.GoToPage(page);
		}

		if (Environment.GetEnvironmentVariable("PDF_DEMO_SEARCH") is { Length: > 0 } text)
		{
			SearchBar.IsVisible = true;
			SearchEntry.Text = text;
		}

		if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PDF_DEMO_PAGES")))
		{
			this.OnPagesClicked(this, EventArgs.Empty);
		}

		if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PDF_DEMO_OUTLINE")))
		{
			this.OnOutlineClicked(this, EventArgs.Empty);
		}

		if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PDF_DEMO_NIGHT")))
		{
			Viewer.NightMode = true;
		}

		if (Environment.GetEnvironmentVariable("PDF_DEMO_FIT") == "page")
		{
			Viewer.ZoomMode = PdfZoomMode.FitPage;
		}

		// PDF_DEMO_LAYOUT=horizontal, PDF_DEMO_SPREAD=two|book, PDF_DEMO_MODE=snap|single|single-noswipe: the arrangement
		// of the pages
		if (Environment.GetEnvironmentVariable("PDF_DEMO_LAYOUT") == "horizontal")
		{
			Viewer.PageLayout = PdfPageLayout.Horizontal;
		}

		Viewer.PageSpread = Environment.GetEnvironmentVariable("PDF_DEMO_SPREAD") switch
		{
			"two" => PdfPageSpread.TwoPages,
			"book" => PdfPageSpread.Book,
			_ => Viewer.PageSpread,
		};
		Viewer.PageMode = Environment.GetEnvironmentVariable("PDF_DEMO_MODE") switch
		{
			"snap" => PdfPageMode.Snap,
			"single" => PdfPageMode.SinglePage,
			"single-noswipe" => PdfPageMode.SinglePageNoSwipe,
			_ => Viewer.PageMode,
		};

		if (double.TryParse(Environment.GetEnvironmentVariable("PDF_DEMO_ZOOM"), System.Globalization.CultureInfo.InvariantCulture, out double zoom))
		{
			await Task.Delay(300);
			Viewer.ZoomTo(zoom);
		}

		// PDF_DEMO_PLACE: the sample signature placed by hand; PDF_DEMO_PLACE_BOX="x,y,width,height" moves the box,
		// PDF_DEMO_PLACE_SIGN signs where it is
		if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PDF_DEMO_PLACE")))
		{
			this.StartPlacing(PdfSignatureInk.FromStrokes(SignPage.SampleSignature(), 3, Color.FromArgb("#1C1B29")));
			await Task.Delay(500);
			double[] box = (Environment.GetEnvironmentVariable("PDF_DEMO_PLACE_BOX") ?? string.Empty)
				.Split(',', StringSplitOptions.RemoveEmptyEntries)
				.Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture))
				.ToArray();
			if (box.Length == 4)
			{
				Placer.BoxBounds = new Rect(box[0], box[1], box[2], box[3]);
			}

			this.ShowPlaceTarget();
			if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PDF_DEMO_PLACE_SIGN")))
			{
				this.OnPlaceSignClicked(this, EventArgs.Empty);
			}
		}

		// PDF_DEMO_SHOT: the window saved as a picture once the demo is shown (desktops, where the terminal cannot capture)
		if (Environment.GetEnvironmentVariable("PDF_DEMO_SHOT") is { Length: > 0 } shot)
		{
			_ = this.SaveShotAsync(shot);
		}

		// A position shown, then the one read back written to the console (a check of GoTo and GetPosition)
		if (PdfViewPosition.TryParse(Environment.GetEnvironmentVariable("PDF_DEMO_POSITION"), out PdfViewPosition? position))
		{
			Viewer.GoTo(position);
			await Task.Delay(1000);
			Console.WriteLine($"PDF_DEMO position asked {position}, shown {Viewer.GetPosition()}, zoom {Viewer.Zoom:0.##}, end {Viewer.HasReachedEnd}");
		}
	}

	/// <summary>
	/// Shows the page in the middle of the view: "3 / 12", and its thumbnail highlighted.
	/// </summary>
	private void ShowPage()
	{
		int page = Viewer.CurrentPage;
		PagePill.IsVisible = page > 0;
		double zoom = Viewer.Zoom;
		PageLabel.Text = Math.Abs(zoom - 1) < 0.01 ? $"{page} / {Viewer.PageCount}" : $"{page} / {Viewer.PageCount} · {zoom:P0}";
		PageItem? item = page > 0 && page <= this.pages.Count ? this.pages[page - 1] : null;
		if (!ReferenceEquals(item, this.current))
		{
			this.current?.IsCurrent = false;
			this.current = item;
			item?.IsCurrent = true;
		}
	}

	/// <summary>
	/// Shows "2 of 7", or "No results".
	/// </summary>
	private void ShowSearchCount()
		=> SearchCount.Text = this.searched.Length == 0
			? string.Empty
			: Viewer.SearchResultCount == 0 ? "No results" : $"{Viewer.SearchResultIndex} of {Viewer.SearchResultCount}";

	/// <summary>
	/// Asks the password in the page; after a wrong one, again with the error.
	/// </summary>
	/// <param name="request">The document and the attempt.</param>
	/// <returns>The password, or <see langword="null"/> when cancelled.</returns>
	private Task<string?> AskPasswordAsync(PdfPasswordRequest request)
	{
		if (!request.IsRetry && this.given != null)
		{
			return Task.FromResult<string?>(this.given);
		}

		this.password?.TrySetResult(null);
		this.password = new TaskCompletionSource<string?>();

		// Shown first: a text given to a hidden label is measured on one line
		PasswordPanel.IsVisible = true;
		PasswordMessage.Text = request.IsRetry
			? "Wrong password. Try again."
			: $"“{request.DocumentName}” is protected by a password.";
		PasswordEntry.Text = string.Empty;
		PasswordEntry.Focus();
		return this.password.Task;
	}

	/// <summary>
	/// Closes the panel of the password with an answer.
	/// </summary>
	/// <param name="value">The password, or <see langword="null"/> when cancelled.</param>
	private void AnswerPassword(string? value)
	{
		// The keyboard goes with the panel (unfocusing the field alone leaves it open on Android)
		_ = PasswordEntry.HideSoftInputAsync(CancellationToken.None);
		PasswordEntry.Unfocus();
		PasswordPanel.IsVisible = false;
		this.given = value;
		this.password?.TrySetResult(value);
		this.password = null;
	}

	/// <summary>
	/// "Open": the password typed.
	/// </summary>
	/// <param name="sender">The button or the field.</param>
	/// <param name="e">Not used.</param>
	private void OnPasswordOpenClicked(object? sender, EventArgs e) => this.AnswerPassword(PasswordEntry.Text ?? string.Empty);

	/// <summary>
	/// "Cancel": no password; the viewer shows the state of the password not given.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Not used.</param>
	private void OnPasswordCancelClicked(object? sender, EventArgs e) => this.AnswerPassword(null);

	/// <summary>
	/// "Enter the password": the document is opened again, which asks it.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Not used.</param>
	private void OnEnterPasswordClicked(object? sender, EventArgs e) => Viewer.Reload();

	/// <summary>
	/// A link to a web address: the app asks before opening it (<see cref="PdfLinkTappedEventArgs.Handled"/>).
	/// </summary>
	/// <param name="sender">The viewer.</param>
	/// <param name="e">The address.</param>
	private async void OnLinkTapped(object? sender, PdfLinkTappedEventArgs e)
	{
		e.Handled = true;
		if (await DisplayAlertAsync("Open the link?", e.Uri.ToString(), "Open", "Cancel"))
		{
			await Launcher.Default.TryOpenAsync(e.Uri);
		}
	}

	/// <summary>
	/// The magnifier: the bar of the search opens, or closes.
	/// </summary>
	/// <param name="sender">The item of the toolbar.</param>
	/// <param name="e">Not used.</param>
	private void OnSearchClicked(object? sender, EventArgs e)
	{
		if (SearchBar.IsVisible)
		{
			this.CloseSearch();
			return;
		}

		SearchBar.IsVisible = true;
		SearchEntry.Focus();
	}

	/// <summary>
	/// A key: the text is searched after a pause, so a word written fast is searched once.
	/// </summary>
	/// <param name="sender">The field.</param>
	/// <param name="e">The text.</param>
	private async void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
	{
		this.searchPause?.Cancel();
		var pause = new CancellationTokenSource();
		this.searchPause = pause;
		try
		{
			await Task.Delay(SearchPause, pause.Token);
			await this.SearchAsync();
		}
		catch (OperationCanceledException)
		{
			// Another key, or a newer search
		}
	}

	/// <summary>
	/// The Search key: the text at once.
	/// </summary>
	/// <param name="sender">The field.</param>
	/// <param name="e">Not used.</param>
	private async void OnSearchCompleted(object? sender, EventArgs e)
	{
		this.searchPause?.Cancel();
		try
		{
			await this.SearchAsync();
		}
		catch (OperationCanceledException)
		{
			// A newer search replaced this one
		}
	}

	/// <summary>
	/// Searches the text of the field, when it changed; the count comes through the properties of the viewer.
	/// </summary>
	/// <returns>The search.</returns>
	private async Task SearchAsync()
	{
		string text = (SearchEntry.Text ?? string.Empty).Trim();
		if (text == this.searched)
		{
			return;
		}

		this.searched = text;
		if (text.Length == 0)
		{
			Viewer.ClearSearch();
		}
		else
		{
			await Viewer.SearchAsync(text);
		}

		this.ShowSearchCount();
	}

	/// <summary>
	/// The previous result.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Not used.</param>
	private void OnPreviousResultClicked(object? sender, EventArgs e) => Viewer.PreviousSearchResult();

	/// <summary>
	/// The next result.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Not used.</param>
	private void OnNextResultClicked(object? sender, EventArgs e) => Viewer.NextSearchResult();

	/// <summary>
	/// Closes the search.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Not used.</param>
	private void OnCloseSearchClicked(object? sender, EventArgs e) => this.CloseSearch();

	/// <summary>
	/// Closes the bar of the search: the text and the highlights go.
	/// </summary>
	private void CloseSearch()
	{
		this.searchPause?.Cancel();
		_ = SearchEntry.HideSoftInputAsync(CancellationToken.None);
		SearchEntry.Unfocus();
		SearchEntry.Text = string.Empty;
		this.searched = string.Empty;
		Viewer.ClearSearch();
		SearchCount.Text = string.Empty;
		SearchBar.IsVisible = false;
	}

	/// <summary>
	/// The pages: the strip of the thumbnails opens (at the page shown), or closes.
	/// </summary>
	/// <param name="sender">The item of the toolbar.</param>
	/// <param name="e">Not used.</param>
	private void OnPagesClicked(object? sender, EventArgs e)
	{
		Thumbnails.IsVisible = !Thumbnails.IsVisible && this.pages.Count > 0;
		if (Thumbnails.IsVisible && this.current != null)
		{
			Dispatcher.Dispatch(() => Thumbnails.ScrollTo(this.current, position: ScrollToPosition.Center, animate: false));
		}
	}

	/// <summary>
	/// A thumbnail: its page at the top of the view.
	/// </summary>
	/// <param name="sender">The cell.</param>
	/// <param name="e">Not used.</param>
	private void OnThumbnailTapped(object? sender, TappedEventArgs e)
	{
		if ((sender as BindableObject)?.BindingContext is PageItem item)
		{
			Viewer.GoToPage(item.Number, animated: true);
		}
	}

	/// <summary>
	/// The outline: read the first time, in a panel over the document.
	/// </summary>
	/// <param name="sender">The item of the toolbar.</param>
	/// <param name="e">Not used.</param>
	private async void OnOutlineClicked(object? sender, EventArgs e)
	{
		if (Viewer.State != PdfViewState.Loaded)
		{
			return;
		}

		if (OutlineList.ItemsSource == null)
		{
			var entries = new List<OutlineEntry>();
			void Add(IEnumerable<PdfOutlineItem> items, int level)
			{
				foreach (PdfOutlineItem item in items)
				{
					entries.Add(new OutlineEntry(item.Title, item.Page, level));
					Add(item.Children, level + 1);
				}
			}

			Add(await Viewer.GetOutlineAsync(), 0);
			OutlineList.ItemsSource = entries;
		}

		OutlinePanel.IsVisible = true;
	}

	/// <summary>
	/// An entry of the outline: its page, or its web address; the panel closes.
	/// </summary>
	/// <param name="sender">The row.</param>
	/// <param name="e">Not used.</param>
	private void OnOutlineEntryTapped(object? sender, TappedEventArgs e)
	{
		if ((sender as BindableObject)?.BindingContext is OutlineEntry { Page: > 0 } entry)
		{
			OutlinePanel.IsVisible = false;
			Viewer.GoToPage(entry.Page, animated: true);
		}
	}

	/// <summary>
	/// A tap out of the panel of the outline closes it.
	/// </summary>
	/// <param name="sender">The scrim.</param>
	/// <param name="e">Not used.</param>
	private void OnOutlineScrimTapped(object? sender, TappedEventArgs e) => OutlinePanel.IsVisible = false;

	/// <summary>
	/// "Copy": the text selected to the clipboard, and the selection goes.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Not used.</param>
	private async void OnCopyClicked(object? sender, EventArgs e)
	{
		await Clipboard.Default.SetTextAsync(Viewer.SelectedText);
		Viewer.ClearSelection();
	}

	/// <summary>
	/// "Clear": the selection goes.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Not used.</param>
	private void OnClearSelectionClicked(object? sender, EventArgs e) => Viewer.ClearSelection();

	/// <summary>
	/// Saves the window as a PNG file after the pages are drawn (<c>PDF_DEMO_SHOT</c>).
	/// </summary>
	/// <param name="path">The file.</param>
	/// <returns>The saving.</returns>
	private async Task SaveShotAsync(string path)
	{
		await Task.Delay(3000);
		if (await Screenshot.Default.CaptureAsync() is { } picture)
		{
			await using Stream source = await picture.OpenReadAsync(ScreenshotFormat.Png);
			// A bare name goes to the cache of the app (inside the sandbox of the Mac)
			path = Path.IsPathRooted(path) ? path : Path.Combine(FileSystem.CacheDirectory, path);
			await using FileStream target = File.Create(path);
			await source.CopyToAsync(target);
			Console.WriteLine($"PDF_DEMO shot saved to {path}");
		}
	}

	/// <summary>
	/// "Sign": the signature pad, for the document shown and its current page.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Nothing.</param>
	private async void OnSignClicked(object? sender, EventArgs e)
	{
		if (Viewer.State == PdfViewState.Loaded && this.path != null)
		{
			await Navigation.PushAsync(new SignPage(this.path, Title, Viewer.CurrentPage));
		}
	}

	/// <summary>
	/// The menu: night mode, fit, arrangement of the pages, zoom, signing where touched, share, print.
	/// </summary>
	/// <param name="sender">The item of the toolbar.</param>
	/// <param name="e">Nothing.</param>
	private async void OnMoreClicked(object? sender, EventArgs e)
	{
		if (Viewer.State != PdfViewState.Loaded)
		{
			return;
		}

		string night = Viewer.NightMode ? "Night mode: off" : "Night mode: on";
		string fit = Viewer.ZoomMode == PdfZoomMode.FitWidth ? "Fit the whole page" : "Fit the width";
		string zoom = Viewer.Zoom > 1.01 ? "Zoom: fitted" : "Zoom: 200%";
		const string Arrange = "Page layout…";
		const string Place = "Place a signature on the page…";
		const string Signatures = "Signatures in this document…";
		const string Annotate = "Annotate…";
		const string Share = "Share…";
		const string Print = "Print…";
		string[] actions = this.path != null ? [night, fit, Arrange, zoom, Annotate, Place, Signatures, Share, Print] : [night, fit, Arrange, zoom, Share, Print];
		string? chosen = await DisplayActionSheetAsync(Title, "Cancel", null, actions);
		if (chosen == night)
		{
			Viewer.NightMode = !Viewer.NightMode;
		}
		else if (chosen == fit)
		{
			Viewer.ZoomMode = Viewer.ZoomMode == PdfZoomMode.FitWidth ? PdfZoomMode.FitPage : PdfZoomMode.FitWidth;
		}
		else if (chosen == Arrange)
		{
			await this.ChooseArrangementAsync();
		}
		else if (chosen == zoom)
		{
			Viewer.ZoomTo(Viewer.Zoom > 1.01 ? 1 : 2, animated: true);
		}
		else if (chosen == Annotate && this.path != null)
		{
			await Navigation.PushAsync(new AnnotationsPage(this.path, Title));
		}
		else if (chosen == Place && this.path != null)
		{
			// The pad first; then the signature is placed on the page by hand
			await Navigation.PushAsync(new SignPage(this.path, Title, Viewer.CurrentPage, ink =>
			{
				this.StartPlacing(ink);
				return Task.CompletedTask;
			}));
		}
		else if (chosen == Signatures && this.path != null)
		{
			await this.ShowSignaturesAsync(this.path);
		}
		else if (chosen == Share)
		{
			await Viewer.ShareAsync();
		}
		else if (chosen == Print && !await Viewer.PrintAsync())
		{
			await DisplayAlertAsync("Print", "This device cannot print the document.", "OK");
		}
	}

	/// <summary>
	/// The arrangement of the pages: their direction, how many side by side, and how the view moves from page to page.
	/// </summary>
	/// <returns>The choice.</returns>
	private async Task ChooseArrangementAsync()
	{
		static string Mark(bool on, string text) => on ? "✓ " + text : text;

		string vertical = Mark(Viewer.PageLayout == PdfPageLayout.Vertical, "Pages one under the other");
		string horizontal = Mark(Viewer.PageLayout == PdfPageLayout.Horizontal, "Pages one beside the other");
		string single = Mark(Viewer.PageSpread == PdfPageSpread.Single, "One page at a time");
		string two = Mark(Viewer.PageSpread == PdfPageSpread.TwoPages, "Two pages side by side");
		string book = Mark(Viewer.PageSpread == PdfPageSpread.Book, "Two pages, as a book");
		string continuous = Mark(Viewer.PageMode == PdfPageMode.Continuous, "Scroll all the pages");
		string snap = Mark(Viewer.PageMode == PdfPageMode.Snap, "One page at a time, by swiping");
		string only = Mark(Viewer.PageMode == PdfPageMode.SinglePage, "Only the current page, swipe to turn");
		string fixedPage = Mark(Viewer.PageMode == PdfPageMode.SinglePageNoSwipe, "Only the current page, no swipe");
		string? chosen = await DisplayActionSheetAsync("Page layout", "Cancel", null, vertical, horizontal, single, two, book, continuous, snap, only, fixedPage);
		if (chosen == vertical)
		{
			Viewer.PageLayout = PdfPageLayout.Vertical;
		}
		else if (chosen == horizontal)
		{
			Viewer.PageLayout = PdfPageLayout.Horizontal;
		}
		else if (chosen == single)
		{
			Viewer.PageSpread = PdfPageSpread.Single;
		}
		else if (chosen == two)
		{
			Viewer.PageSpread = PdfPageSpread.TwoPages;
		}
		else if (chosen == book)
		{
			Viewer.PageSpread = PdfPageSpread.Book;
		}
		else if (chosen == continuous)
		{
			Viewer.PageMode = PdfPageMode.Continuous;
		}
		else if (chosen == snap)
		{
			Viewer.PageMode = PdfPageMode.Snap;
		}
		else if (chosen == only)
		{
			Viewer.PageMode = PdfPageMode.SinglePage;
		}
		else if (chosen == fixedPage)
		{
			Viewer.PageMode = PdfPageMode.SinglePageNoSwipe;
		}
	}

	/// <summary>
	/// Lists the signatures of the library in the document (who, when, where), and removes the one chosen into a new copy.
	/// </summary>
	/// <param name="file">The document.</param>
	/// <returns>The listing.</returns>
	private async Task ShowSignaturesAsync(string file)
	{
		IReadOnlyList<PdfSignatureInfo> signatures = await PdfSigner.GetSignaturesAsync(file);
		if (signatures.Count == 0)
		{
			await DisplayAlertAsync("Signatures", "This document has no signatures made with the library.", "OK");
			return;
		}

		// The details are optional: only those recorded are shown
		string[] rows =
		[
			.. signatures.Select((s, i) => string.Join(
				" · ",
				new[] { $"{i + 1}. Page {s.Page}", s.SignerName, s.Location, s.SignedAt?.LocalDateTime.ToString("g"), s.FieldName != null ? $"field {s.FieldName}" : null }
					.Where(part => !string.IsNullOrEmpty(part)))),
		];
		string? chosen = await DisplayActionSheetAsync("Remove a signature", "Cancel", null, rows);
		int index = Array.IndexOf(rows, chosen);
		if (index < 0 || !await DisplayAlertAsync("Remove the signature?", $"{rows[index]}\nFingerprint of the document then: {signatures[index].DocumentFingerprint}", "Remove", "Cancel"))
		{
			return;
		}

		string output = Path.Combine(FileSystem.CacheDirectory, $"unsigned-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");
		string id = signatures[index].Id;
		PdfSignResult result = await PdfSigner.RemoveSignaturesAsync(file, output, s => s.Id == id);
		if (!result.Succeeded)
		{
			await DisplayAlertAsync("Signatures", $"The signature could not be removed ({result.Error}).", "OK");
			return;
		}

		await Navigation.PushAsync(new ViewerPage(PdfSource.FromFile(output), $"Without signature · {Title}", output, start: new PdfViewPosition(signatures[index].Page, 0, Math.Max(0, signatures[index].Area.Y - 120), 1)));
	}

	/// <summary>
	/// Shows the box of the signature over the viewer, with the bar to sign.
	/// </summary>
	/// <param name="ink">The signature.</param>
	private void StartPlacing(PdfSignatureInk ink)
	{
		this.placing = ink;
		Placer.Ink = ink;
		Placer.Reset();
		Placer.IsVisible = true;
		PlaceBanner.IsVisible = true;
		PlaceBar.IsVisible = true;
		Placer.AreaChanged -= this.OnPlacerAreaChanged;
		Placer.AreaChanged += this.OnPlacerAreaChanged;
		this.ShowPlaceTarget();
	}

	/// <summary>
	/// Hides the box and the bar.
	/// </summary>
	private void StopPlacing()
	{
		this.placing = null;
		Placer.IsVisible = false;
		PlaceBanner.IsVisible = false;
		PlaceBar.IsVisible = false;
	}

	/// <summary>
	/// The box moved: the page under it is shown in the bar.
	/// </summary>
	/// <param name="sender">The placer.</param>
	/// <param name="e">Nothing.</param>
	private void OnPlacerAreaChanged(object? sender, EventArgs e) => this.ShowPlaceTarget();

	/// <summary>
	/// Shows where the signature would go: "Page 3".
	/// </summary>
	private void ShowPlaceTarget()
	{
		PdfSignatureTarget? target = Placer.GetTarget();
		PlaceLabel.Text = target == null ? "Move the signature over a page." : $"Page {target.Page}";
	}

	/// <summary>
	/// "Cancel": no signature.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Nothing.</param>
	private void OnPlaceCancelClicked(object? sender, EventArgs e) => this.StopPlacing();

	/// <summary>
	/// "Sign here": the signature in the area under the box (<see cref="FixedAreaPlacement"/>), the signed copy opened on
	/// its page.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Nothing.</param>
	private async void OnPlaceSignClicked(object? sender, EventArgs e)
	{
		if (this.placing is not { } ink || this.path == null)
		{
			return;
		}

		if (Placer.GetTarget() is not { } target)
		{
			await DisplayAlertAsync("Sign", "Move the signature over a page first.", "OK");
			return;
		}

		PlaceSignButton.IsEnabled = false;
		string output = Path.Combine(FileSystem.CacheDirectory, $"signed-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");
		var request = new PdfSignRequest(ink, new FixedAreaPlacement(target.Page, target.Area))
		{
			Appearance = new PdfSignatureAppearance { Padding = new Thickness(0) },
		};
		PdfSignResult result = await PdfSigner.SignAsync(request, this.path, output);
		PlaceSignButton.IsEnabled = true;
		if (!result.Succeeded)
		{
			string message = result.Error == PdfSignError.Overlaps
				? "There is already a signature there: move the box to a free place."
				: $"The document could not be signed ({result.Error}).";
			await DisplayAlertAsync("Sign", message, "OK");
			return;
		}

		Console.WriteLine($"PDF_DEMO placed on page {target.Page} at {target.Area}");
		this.StopPlacing();
		await Navigation.PushAsync(new ViewerPage(PdfSource.FromFile(output), $"Signed · {Title}", output, start: new PdfViewPosition(target.Page, 0, Math.Max(0, target.Area.Y - 120), 1)));
	}

	/// <summary>
	/// "Accept": the terms were read to the end.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Nothing.</param>
	private async void OnAcceptClicked(object? sender, EventArgs e)
	{
		await DisplayAlertAsync("Accepted", "Thank you: the whole document was read before accepting.", "OK");
		await Navigation.PopAsync();
	}
}
