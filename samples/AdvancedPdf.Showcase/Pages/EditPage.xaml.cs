// --------------------------------------------------------------------------------------------------------------------
// File:        EditPage.xaml.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-29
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

using System.Collections.ObjectModel;
using AdvancedPdf.Showcase.Models;
using Plugin.Maui.AdvancedPdf;
using Plugin.Maui.AdvancedPdf.Editing;
using Plugin.Maui.AdvancedPdf.Signing;

namespace AdvancedPdf.Showcase.Pages;

/// <summary>
/// The pages, the data and the protection of a document, changed by hand (<see cref="PdfEdit"/>): each command writes the
/// file and shows it again; the file before it is kept to go back.
/// </summary>
public partial class EditPage : ContentPage
{
	/// <summary>
	/// The document inserted and merged.
	/// </summary>
	private const string Other = "contract.pdf";

	/// <summary>
	/// The PDF file, changed at each command.
	/// </summary>
	private readonly string path;

	/// <summary>
	/// The file as it was before each command, with its password.
	/// </summary>
	private readonly Stack<(byte[] File, string? Password)> before = new();

	/// <summary>
	/// The password of the owner, once the document is protected here.
	/// </summary>
	private string? password;

	/// <summary>
	/// The pages of the strip, in the order of the document.
	/// </summary>
	private ObservableCollection<PageItem> pages = [];

	/// <summary>
	/// Whether a command is working.
	/// </summary>
	private bool busy;

	/// <summary>
	/// Initializes a new instance of the <see cref="EditPage"/> class.
	/// </summary>
	/// <param name="path">The PDF file.</param>
	/// <param name="title">The title of the page.</param>
	public EditPage(string path, string title)
	{
		InitializeComponent();
		this.path = path;
		Title = title;
		Viewer.PasswordProvider = async request => request.IsRetry || this.password == null
			? await Ask.AskAsync(request.IsRetry ? "Wrong password. Try again." : "The document is protected by a password.", secret: true)
			: this.password;
		Viewer.DocumentLoaded += (_, _) => this.ShowPages();
		this.ShowCommands();
		Viewer.Source = PdfSource.FromFile(path);
	}

	/// <summary>
	/// Gets the pages chosen, from 1.
	/// </summary>
	private int[] Selected => [.. this.pages.Where(page => page.IsSelected).Select(page => page.Number)];

	/// <summary>
	/// The back of Android: closes the panel first.
	/// </summary>
	/// <returns><see langword="true"/> when the page stays.</returns>
	protected override bool OnBackButtonPressed() => Ask.Close(null) || base.OnBackButtonPressed();

	/// <summary>
	/// Shows the pages of the document in the strip, the ones chosen still chosen.
	/// </summary>
	private void ShowPages()
	{
		HashSet<int> selected = [.. this.Selected];
		this.pages = [.. Enumerable.Range(1, Viewer.PageCount).Select(page => new PageItem(page) { IsSelected = selected.Contains(page) })];
		Thumbnails.ItemsSource = this.pages;
		if (this.Selected is [int first, ..])
		{
			Thumbnails.ScrollTo(first - 1, position: ScrollToPosition.MakeVisible, animate: false);
		}

		this.ShowCommands();
	}

	/// <summary>
	/// Enables the commands that have something to work on, and says how many pages are chosen.
	/// </summary>
	private void ShowCommands()
	{
		int count = this.Selected.Length;
		Rotate.IsEnabled = TakeOut.IsEnabled = count > 0;
		Delete.IsEnabled = count > 0 && count < this.pages.Count;
		Before.IsEnabled = count == 1 && !this.pages[0].IsSelected;
		After.IsEnabled = count == 1 && !this.pages[^1].IsSelected;
		UndoItem.IsEnabled = this.before.Count > 0;
		StatusLabel.Text = $"{this.pages.Count} pages · {(count == 0 ? "choose some, or hold one to move it" : $"{count} chosen")}{(this.password != null ? " · protected" : string.Empty)}";
	}

	/// <summary>
	/// Chooses a page, or leaves it, and shows it.
	/// </summary>
	/// <param name="sender">The page.</param>
	/// <param name="e">Not used.</param>
	private void OnThumbnailTapped(object? sender, TappedEventArgs e)
	{
		if ((sender as BindableObject)?.BindingContext is PageItem page)
		{
			page.IsSelected = !page.IsSelected;
			Viewer.GoToPage(page.Number);
			this.ShowCommands();
		}
	}

	/// <summary>
	/// Writes a change in the file and shows it again.
	/// </summary>
	/// <param name="edit">The change.</param>
	/// <param name="page">The page to show, or <see langword="null"/> for the one shown.</param>
	/// <param name="choose">Gives the pages to choose from how many the document has now, or <see langword="null"/> to leave the ones chosen.</param>
	/// <param name="newPassword">The password of the owner after the change; <see langword="null"/> when it stays, empty for none.</param>
	/// <returns><see langword="true"/> when written.</returns>
	private async Task<bool> ApplyAsync(PdfEdit edit, int? page = null, Func<int, IEnumerable<int>>? choose = null, string? newPassword = null)
	{
		if (this.busy)
		{
			return false;
		}

		this.busy = true;
		try
		{
			byte[] file = await File.ReadAllBytesAsync(this.path);
			await this.AskPasswordAsync();
			PdfEditResult result = await PdfEditor.ApplyAsync(edit, this.path, this.path, new() { Password = this.password });
			if (!result.Succeeded)
			{
				// A wrong password is asked again the next time
				this.password = result is { SourcePath: null, Error: PdfEditError.WrongPassword or PdfEditError.OwnerPasswordRequired } ? null : this.password;
				await DisplayAlertAsync("The document was not changed", $"{result.Error}\n{result.Exception?.Message}", "OK");
				return false;
			}

			this.before.Push((file, this.password));
			this.password = newPassword == null ? this.password : newPassword.Length > 0 ? newPassword : null;
			if (choose != null)
			{
				this.Choose(choose(result.PageCount));
			}

			this.ShowAgain(page);
			return true;
		}
		finally
		{
			this.busy = false;
		}
	}

	/// <summary>
	/// Asks the password of the owner, when the document has one not known yet.
	/// </summary>
	/// <returns>The question.</returns>
	private async Task AskPasswordAsync()
	{
		if (this.password == null && (await PdfEditor.ReadAsync(this.path)) is { IsProtected: true } or { Error: PdfEditError.PasswordRequired })
		{
			this.password = await Ask.AskAsync("The password of the owner?", secret: true);
		}
	}

	/// <summary>
	/// Shows the file as it is now.
	/// </summary>
	/// <param name="page">The page to show, or <see langword="null"/> for the one shown.</param>
	private void ShowAgain(int? page)
	{
		PdfViewPosition? position = Viewer.GetPosition();
		Viewer.Reload();
		if (page is { } asked)
		{
			Viewer.GoTo(new PdfViewPosition(asked, 0, -10, position?.Zoom ?? 1));
		}
		else if (position is { } last)
		{
			Viewer.GoTo(last);
		}
	}

	/// <summary>
	/// Chooses other pages, before the document that has them is shown.
	/// </summary>
	/// <param name="chosen">The pages, from 1.</param>
	private void Choose(params IEnumerable<int> chosen)
		=> this.pages = [.. chosen.Select(page => new PageItem(page) { IsSelected = true })];

	/// <summary>
	/// Turns the pages chosen.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnRotateClicked(object? sender, EventArgs e) => await this.ApplyAsync(new PdfEdit().RotatePages(90, this.Selected), this.Selected[0]);

	/// <summary>
	/// Deletes the pages chosen.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnDeleteClicked(object? sender, EventArgs e)
	{
		int[] deleted = this.Selected;
		await this.ApplyAsync(new PdfEdit().DeletePages(deleted), Math.Min(deleted[0], this.pages.Count - deleted.Length), _ => []);
	}

	/// <summary>
	/// Moves the page chosen before the one before it.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnBeforeClicked(object? sender, EventArgs e) => await this.MoveAsync(-1);

	/// <summary>
	/// Moves the page chosen after the next one.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnAfterClicked(object? sender, EventArgs e) => await this.MoveAsync(1);

	/// <summary>
	/// Moves the page chosen.
	/// </summary>
	/// <param name="by">By how many places.</param>
	/// <returns>The move.</returns>
	private async Task MoveAsync(int by)
	{
		int page = this.Selected[0];
		await this.ApplyAsync(new PdfEdit().MovePage(page, page + by), page + by, _ => [page + by]);
	}

	/// <summary>
	/// Puts the pages in the order given by dragging them.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnReorderCompleted(object? sender, EventArgs e)
	{
		int[] order = [.. this.pages.Select(page => page.Number)];
		if (order.SequenceEqual(order.Order()))
		{
			return;
		}

		int[] chosen = [.. this.pages.Index().Where(page => page.Item.IsSelected).Select(page => page.Index + 1)];
		if (!await this.ApplyAsync(new PdfEdit().ArrangePages(order), choose: _ => chosen))
		{
			this.ShowPages();
		}
	}

	/// <summary>
	/// Inserts an empty page after the last one chosen, or at the end.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnBlankClicked(object? sender, EventArgs e)
	{
		int at = this.Selected.LastOrDefault(this.pages.Count) + 1;
		await this.ApplyAsync(new PdfEdit().InsertBlankPage(at), at, _ => [at]);
	}

	/// <summary>
	/// Inserts another document after the last page chosen, or at the end: the sample, or one of the device.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnInsertClicked(object? sender, EventArgs e)
	{
		if (await this.PickAsync("Insert") is { } other)
		{
			int at = this.Selected.LastOrDefault(this.pages.Count) + 1, count = this.pages.Count;
			await this.ApplyAsync(new PdfEdit().InsertPages(at, other), at, now => Enumerable.Range(at, now - count));
		}
	}

	/// <summary>
	/// Makes a document of the pages chosen.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnTakeOutClicked(object? sender, EventArgs e)
		=> await this.MergeAsync("Pages.pdf", new PdfPageSource(this.path) { Password = this.password, Pages = this.Selected });

	/// <summary>
	/// Makes a new document of this one and another.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnMergeClicked(object? sender, EventArgs e)
	{
		if (await this.PickAsync("Merge with") is { } other)
		{
			await this.MergeAsync("Merged.pdf", new PdfPageSource(this.path) { Password = this.password, OutlineTitle = "First document" }, other with { OutlineTitle = "Second document" });
		}
	}

	/// <summary>
	/// Makes a new document and opens it in the viewer, from where it can be shared.
	/// </summary>
	/// <param name="name">Its name.</param>
	/// <param name="sources">Its pages.</param>
	/// <returns>The work.</returns>
	private async Task MergeAsync(string name, params PdfPageSource[] sources)
	{
		string output = Path.Combine(FileSystem.CacheDirectory, name);
		PdfEditResult result = await PdfEditor.MergeAsync(sources, output);
		if (result.Succeeded)
		{
			await Navigation.PushAsync(new ViewerPage(PdfSource.FromFile(output), name, output));
		}
		else
		{
			await DisplayAlertAsync("The document was not made", $"{result.Error} {Path.GetFileName(result.SourcePath)}\n{result.Exception?.Message}", "OK");
		}
	}

	/// <summary>
	/// Asks for another document.
	/// </summary>
	/// <param name="title">What it is for.</param>
	/// <returns>The document, or <see langword="null"/>.</returns>
	private async Task<PdfPageSource?> PickAsync(string title)
	{
		const string Sample = "The contract of the showcase";
		const string Device = "A PDF of the device…";
		string? chosen = await DisplayActionSheetAsync(title, "Cancel", null, Sample, Device);
		string? file = chosen == Sample ? await SampleFiles.OpenAsync(Other)
			: chosen == Device ? (await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = title, FileTypes = FilePickerFileType.Pdf }))?.FullPath
			: null;
		if (file == null)
		{
			return null;
		}

		// A protected document is asked its password before it is used
		PdfDocumentDetails details = await PdfEditor.ReadAsync(file);
		string? secret = details.Error == PdfEditError.PasswordRequired || details is { Succeeded: true, CanEdit: false } ? await Ask.AskAsync("The password of the owner?", secret: true) : null;
		return new(file) { Password = secret };
	}

	/// <summary>
	/// Changes the title and the author.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnDetailsClicked(object? sender, EventArgs e)
	{
		await this.AskPasswordAsync();
		PdfDocumentDetails details = await PdfEditor.ReadAsync(this.path, this.password);
		if (!details.Succeeded)
		{
			this.password = null;
			await DisplayAlertAsync("The document cannot be read", $"{details.Error}\n{details.Exception?.Message}", "OK");
			return;
		}

		// What was not touched stays as it is: null leaves it, an empty text removes it
		PdfDocumentMetadata now = details.Metadata;
		if (await Ask.AskAsync("Title of the document", now.Title) is { } title
			&& await Ask.AskAsync("Author", now.Author) is { } author
			&& await this.ApplyAsync(new PdfEdit().SetMetadata(new() { Title = title == (now.Title ?? string.Empty) ? null : title, Author = author == (now.Author ?? string.Empty) ? null : author })))
		{
			PdfDocumentMetadata written = (await PdfEditor.ReadAsync(this.path, this.password)).Metadata;
			await DisplayAlertAsync("Written in the document", $"Title: {written.Title ?? "none"}\nAuthor: {written.Author ?? "none"}\nMade with: {written.Creator ?? "unknown"}\nChanged: {written.ModifiedAt:g}", "OK");
		}
	}

	/// <summary>
	/// Changes the protection.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnProtectClicked(object? sender, EventArgs e)
	{
		const string Open = "Ask a password to open it";
		const string Change = "Only ask not to change it";
		const string Remove = "Remove the protection";
		string? chosen = await DisplayActionSheetAsync("Protection", "Cancel", null, Open, Change, Remove);
		if (chosen == Remove)
		{
			await this.ApplyAsync(new PdfEdit().SetSecurity(PdfOutputSecurity.Unprotected), newPassword: string.Empty);
			return;
		}

		if (chosen is not (Open or Change))
		{
			return;
		}

		string? user = chosen == Open ? await Ask.AskAsync("Password to open it", secret: true) : null;
		if (chosen == Open && string.IsNullOrEmpty(user))
		{
			return;
		}

		string? owner = await Ask.AskAsync("Password of the owner, to change it", secret: true);
		if (string.IsNullOrEmpty(owner))
		{
			return;
		}

		if (owner == user)
		{
			await DisplayAlertAsync("Protection", "The two passwords must be different.", "OK");
			return;
		}

		await this.ApplyAsync(new PdfEdit().SetSecurity(PdfOutputSecurity.Protect(owner, PdfPermissions.Print | PdfPermissions.PrintHighQuality, user)), newPassword: owner);
	}

	/// <summary>
	/// Goes back to the file before the last command.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnUndoClicked(object? sender, EventArgs e)
	{
		if (!this.busy && this.before.TryPop(out (byte[] File, string? Password) last))
		{
			await File.WriteAllBytesAsync(this.path, last.File);
			this.password = last.Password;
			this.Choose();
			this.ShowAgain(null);
		}
	}

	/// <summary>
	/// The other commands: the file shared, the sample again.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnMoreClicked(object? sender, EventArgs e)
	{
		const string Send = "Share…";
		const string Restart = "Start over from the sample";
		string? chosen = await DisplayActionSheetAsync(null, "Cancel", null, Send, Restart);
		if (chosen == Send)
		{
			await Share.Default.RequestAsync(new ShareFileRequest(Title, new ShareFile(this.path, "application/pdf")));
		}
		else if (chosen == Restart && SampleFiles.OriginalOf(this.path) is { } original)
		{
			File.Copy(original, this.path, true);
			this.password = null;
			this.before.Clear();
			this.Choose();
			this.ShowAgain(1);
		}
	}
}
