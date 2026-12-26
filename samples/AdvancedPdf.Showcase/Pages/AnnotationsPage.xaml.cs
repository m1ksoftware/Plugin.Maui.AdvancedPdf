// --------------------------------------------------------------------------------------------------------------------
// File:        AnnotationsPage.xaml.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-26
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
using Plugin.Maui.AdvancedPdf.Annotations;

namespace AdvancedPdf.Showcase.Pages;

/// <summary>
/// The annotations of a document, by hand: a tool for each kind, the color, the fill, the thickness and the opacity of the
/// new ones and of the one selected, undo and redo, the text asked in the page, the text selected marked, the list, the
/// document saved in place or shared as a copy.
/// </summary>
public partial class AnnotationsPage : ContentPage
{
	/// <summary>
	/// The colors offered.
	/// </summary>
	private static readonly Color[] Palette = [.. new[] { "#FFD54A", "#E5484D", "#2F6BFF", "#22A06B", "#8E4EC6", "#FF8A3D", "#1C1B29", "#FFFFFF" }.Select(Color.FromArgb)];

	/// <summary>
	/// The PDF file, changed by "Save".
	/// </summary>
	private readonly string path;

	/// <summary>
	/// The file "Start over" goes back to, or <see langword="null"/> without one.
	/// </summary>
	private readonly string? original;

	/// <summary>
	/// The tools of the bar.
	/// </summary>
	private readonly IReadOnlyList<AnnotationToolItem> tools = AnnotationToolItem.CreateAll();

	/// <summary>
	/// Whether the palette is for the inside of the shapes and not for their lines.
	/// </summary>
	private bool filling;

	/// <summary>
	/// The text asked now, or <see langword="null"/>.
	/// </summary>
	private TaskCompletionSource<string?>? text;

	/// <summary>
	/// Whether the text asked is a password.
	/// </summary>
	private bool asksPassword;

	/// <summary>
	/// Whether the sliders are moved by the page, to show the style of the annotation selected.
	/// </summary>
	private bool showingStyle;

	/// <summary>
	/// Whether the user already chose to leave without saving.
	/// </summary>
	private bool leaving;

	/// <summary>
	/// Whether there are changes saved in a copy only: for the viewer they are saved, but not in the file shown.
	/// </summary>
	private bool onlyInCopy;

	/// <summary>
	/// Initializes a new instance of the <see cref="AnnotationsPage"/> class.
	/// </summary>
	/// <param name="path">The PDF file.</param>
	/// <param name="title">The title of the page.</param>
	public AnnotationsPage(string path, string title)
	{
		InitializeComponent();
		this.path = path;
		this.original = SampleFiles.OriginalOf(path);
		Title = title;

		BindableLayout.SetItemsSource(Tools, this.tools);
		this.BuildSwatches();
		Viewer.AnnotationTextProvider = this.AskTextAsync;
		Viewer.PasswordProvider = request => this.AskAsync(request.IsRetry ? "Wrong password. Try again." : "The document is protected by a password.", string.Empty, true);
		Viewer.PropertyChanged += this.OnViewerChanged;
		Viewer.AnnotationTapped += this.OnAnnotationTapped;
		Viewer.Annotations.PropertyChanged += (_, _) => this.ShowCommands();
		this.UseTool(this.tools[0]);
		this.ShowStyle();
		this.ShowCommands();
		Viewer.Source = PdfSource.FromFile(path);
	}

	/// <summary>
	/// Gets the field of the text asked.
	/// </summary>
	private InputView TextField => this.asksPassword ? PasswordEntry : TextEditor;

	/// <summary>
	/// Gets a value indicating whether the file shown misses some changes.
	/// </summary>
	private bool HasUnsaved => this.onlyInCopy || Viewer.Annotations.HasChanges;

	/// <summary>
	/// The back of Android: closes the panel shown first, then asks for the changes not saved.
	/// </summary>
	/// <returns><see langword="true"/> when the page stays.</returns>
	protected override bool OnBackButtonPressed()
	{
		if (this.text != null)
		{
			this.CloseText(null);
			return true;
		}

		if (ListPanel.IsVisible)
		{
			ListPanel.IsVisible = false;
			return true;
		}

		if (this.HasUnsaved && !this.leaving)
		{
			this.LeaveAsync();
			return true;
		}

		return base.OnBackButtonPressed();
	}

	/// <summary>
	/// The page shows: it follows the ways back that are not the button of Android.
	/// </summary>
	protected override void OnAppearing()
	{
		base.OnAppearing();
		Shell.Current.Navigating += this.OnNavigating;
	}

	/// <summary>
	/// The page is left.
	/// </summary>
	protected override void OnDisappearing()
	{
		Shell.Current.Navigating -= this.OnNavigating;
		base.OnDisappearing();
	}

	/// <summary>
	/// The arrow in the bar: asks for the changes not saved.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Where the app goes.</param>
	private void OnNavigating(object? sender, ShellNavigatingEventArgs e)
	{
		if (e is { CanCancel: true, Source: ShellNavigationSource.Pop } && this.HasUnsaved && !this.leaving)
		{
			e.Cancel();
			this.LeaveAsync();
		}
	}

	/// <summary>
	/// Asks before the changes are lost.
	/// </summary>
	private async void LeaveAsync()
	{
		string? chosen = await DisplayActionSheetAsync("Save the annotations?", "Cancel", null, "Save", "Discard");
		if (chosen == "Discard" || (chosen == "Save" && await this.SaveAsync()))
		{
			this.leaving = true;
			await Navigation.PopAsync();
		}
	}

	/// <summary>
	/// Follows the viewer: its state, the annotation selected, the text selected, the tool.
	/// </summary>
	/// <param name="sender">The viewer.</param>
	/// <param name="e">The property changed.</param>
	private void OnViewerChanged(object? sender, PropertyChangedEventArgs e)
	{
		switch (e.PropertyName)
		{
			case nameof(PdfView.State):
				MessageLabel.IsVisible = Viewer.State != PdfViewState.Loaded;
				MessageLabel.Text = Viewer.State is PdfViewState.Failed or PdfViewState.PasswordRequired ? "The document cannot be shown." : "Opening the document…";
				Thumbnails.ItemsSource = Enumerable.Range(1, Viewer.PageCount).Select(page => new PageItem(page)).ToList();
				break;
			case nameof(PdfView.SelectedText):
				SelectionBar.IsVisible = Viewer.SelectedText.Length > 0;
				SelectionLabel.Text = $"“{Viewer.SelectedText}”";
				break;
			case nameof(PdfView.SelectedAnnotation):
				this.ShowSelected();
				break;
		}
	}

	/// <summary>
	/// Reads the note, or the comment, of the annotation touched when the annotations are only shown.
	/// </summary>
	/// <param name="sender">The viewer.</param>
	/// <param name="e">The annotation.</param>
	private async void OnAnnotationTapped(object? sender, PdfAnnotationTappedEventArgs e)
	{
		if (Viewer.AnnotationMode == PdfAnnotationMode.View && e.Annotation.Text.Length > 0)
		{
			await DisplayAlertAsync(e.Annotation.Author ?? e.Annotation.Kind.ToString(), e.Annotation.Text, "OK");
		}
	}

	/// <summary>
	/// Enables the commands that have something to do.
	/// </summary>
	private void ShowCommands()
	{
		UndoItem.IsEnabled = Viewer.Annotations.CanUndo;
		RedoItem.IsEnabled = Viewer.Annotations.CanRedo;
		SaveItem.IsEnabled = this.HasUnsaved;
	}

	/// <summary>
	/// Shows the annotation selected, and its style.
	/// </summary>
	private void ShowSelected()
	{
		PdfAnnotation? selected = Viewer.SelectedAnnotation;
		AnnotationBar.IsVisible = selected != null;
		if (selected != null)
		{
			string details = new AnnotationEntry(selected).Details;
			AnnotationLabel.Text = details.Length > 0 ? $"{selected.Kind} · {details}" : selected.Kind.ToString();
		}

		this.ShowStyle();
	}

	/// <summary>
	/// Uses a tool.
	/// </summary>
	/// <param name="item">The tool.</param>
	private void UseTool(AnnotationToolItem item)
	{
		foreach (AnnotationToolItem other in this.tools)
		{
			other.IsCurrent = ReferenceEquals(other, item);
		}

		Viewer.AnnotationTool = item.Tool;
		HintLabel.Text = item.Hint;
	}

	/// <summary>
	/// Uses the tool tapped.
	/// </summary>
	/// <param name="sender">The tool.</param>
	/// <param name="e">Not used.</param>
	private void OnToolTapped(object? sender, TappedEventArgs e)
	{
		if ((sender as BindableObject)?.BindingContext is AnnotationToolItem item)
		{
			this.UseTool(item);
		}
	}

	/// <summary>
	/// Makes the palette: the first one is the color of each kind, or no fill.
	/// </summary>
	private void BuildSwatches()
	{
		foreach (Color? color in (Color?[])[null, .. Palette])
		{
			var swatch = new Border
			{
				WidthRequest = 32,
				HeightRequest = 32,
				StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
				BackgroundColor = color ?? Colors.White,
				BindingContext = color,
				Content = color == null ? new Label { FontSize = 11, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center } : null,
			};
			SemanticProperties.SetDescription(swatch, color?.ToHex() ?? "Default color");
			var tap = new TapGestureRecognizer();
			tap.Tapped += (_, _) => this.UseColor(color);
			swatch.GestureRecognizers.Add(tap);
			Swatches.Add(swatch);
		}
	}

	/// <summary>
	/// Uses a color for the new annotations, and gives it to the one selected.
	/// </summary>
	/// <param name="color">The color, or <see langword="null"/> for the one of each kind (no fill inside the shapes).</param>
	private void UseColor(Color? color)
	{
		if (this.filling)
		{
			Viewer.AnnotationFillColor = color;
		}
		else
		{
			Viewer.AnnotationColor = color;
		}

		if (Viewer.SelectedAnnotation is { } selected)
		{
			Viewer.Annotations.Update(this.filling ? selected with { FillColor = color } : selected with { Color = color ?? PdfAnnotation.DefaultColor(selected.Kind) });
		}

		this.ShowStyle();
	}

	/// <summary>
	/// Shows the style of the annotation selected, or the one of the new annotations.
	/// </summary>
	private void ShowStyle()
	{
		PdfAnnotation? selected = Viewer.SelectedAnnotation;
		Color? used = this.filling
			? selected != null ? selected.FillColor : Viewer.AnnotationFillColor
			: selected != null ? selected.Color : Viewer.AnnotationColor;
		foreach (Border swatch in Swatches.Children.OfType<Border>())
		{
			var color = swatch.BindingContext as Color;
			bool current = color?.ToHex() == used?.ToHex();
			swatch.Stroke = (Color)Application.Current!.Resources[current ? "Primary" : "Line"];
			swatch.StrokeThickness = current ? 3 : 1;
			if (swatch.Content is Label label)
			{
				label.Text = this.filling ? "None" : "Auto";
			}
		}

		this.showingStyle = true;
		ThicknessSlider.Value = selected?.Thickness ?? Viewer.AnnotationThickness;
		OpacitySlider.Value = selected?.Opacity ?? Viewer.AnnotationOpacity;
		this.showingStyle = false;
		this.ShowStyleValues();
	}

	/// <summary>
	/// Shows the values of the sliders.
	/// </summary>
	private void ShowStyleValues()
	{
		ThicknessLabel.Text = $"{ThicknessSlider.Value:0.#} pt";
		OpacityLabel.Text = $"{OpacitySlider.Value:P0}";
	}

	/// <summary>
	/// The palette goes from the lines to the inside of the shapes, and back.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnColorTargetClicked(object? sender, EventArgs e)
	{
		this.filling = !this.filling;
		ColorTargetButton.Text = this.filling ? "Fill" : "Color";
		this.ShowStyle();
	}

	/// <summary>
	/// Another thickness for the new annotations.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">The thickness.</param>
	private void OnThicknessChanged(object? sender, ValueChangedEventArgs e)
	{
		if (!this.showingStyle)
		{
			Viewer.AnnotationThickness = Math.Round(e.NewValue * 2) / 2;
			this.ShowStyleValues();
		}
	}

	/// <summary>
	/// Another opacity for the new annotations.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">The opacity.</param>
	private void OnOpacityChanged(object? sender, ValueChangedEventArgs e)
	{
		if (!this.showingStyle)
		{
			Viewer.AnnotationOpacity = Math.Round(e.NewValue, 2);
			this.ShowStyleValues();
		}
	}

	/// <summary>
	/// A slider was released: the annotation selected takes the style, as one change to undo.
	/// </summary>
	/// <param name="sender">The slider.</param>
	/// <param name="e">Not used.</param>
	private void OnStyleDragCompleted(object? sender, EventArgs e)
	{
		if (Viewer.SelectedAnnotation is { } selected)
		{
			// Of the slider, which may have only been touched: the style of the new annotations can be another one
			bool thickness = ReferenceEquals(sender, ThicknessSlider);
			PdfAnnotation changed = thickness
				? selected with { Thickness = Math.Round(ThicknessSlider.Value * 2) / 2 }
				: selected with { Opacity = Math.Round(OpacitySlider.Value, 2) };
			if (thickness
				? Math.Abs(changed.Thickness - Math.Clamp(selected.Thickness, ThicknessSlider.Minimum, ThicknessSlider.Maximum)) > 0.25
				: Math.Abs(changed.Opacity - Math.Clamp(selected.Opacity, OpacitySlider.Minimum, OpacitySlider.Maximum)) > 0.005)
			{
				Viewer.Annotations.Update(changed);
			}
		}
	}

	/// <summary>
	/// Takes back the last change.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnUndoClicked(object? sender, EventArgs e) => Viewer.Annotations.Undo();

	/// <summary>
	/// Makes again the last change taken back.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnRedoClicked(object? sender, EventArgs e) => Viewer.Annotations.Redo();

	/// <summary>
	/// Saves the annotations in the file shown.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnSaveClicked(object? sender, EventArgs e)
	{
		if (await this.SaveAsync())
		{
			HintLabel.Text = "Saved in the document: any PDF reader shows the annotations.";
		}
	}

	/// <summary>
	/// Saves the annotations in the file shown.
	/// </summary>
	/// <returns><see langword="true"/> when they are saved.</returns>
	private async Task<bool> SaveAsync()
	{
		PdfAnnotationSaveResult result = await this.SaveAsync(this.path);
		if (result.Succeeded)
		{
			this.onlyInCopy = false;
			this.ShowCommands();
		}
		else if (!IsUpToUser(result.Error))
		{
			await DisplayAlertAsync("Annotations", $"The document could not be saved ({result.Error}).", "OK");
		}

		return result.Succeeded;
	}

	/// <summary>
	/// Saves the annotations in a file; asks the password of the owner of a protected document until it is right, and before
	/// the digital signatures of a document are made invalid.
	/// </summary>
	/// <param name="file">The file.</param>
	/// <returns>How it went; a password still missing, or a signature, when the user does not go on.</returns>
	private async Task<PdfAnnotationSaveResult> SaveAsync(string file)
	{
		var options = new PdfAnnotationSaveOptions();
		PdfAnnotationSaveResult result = await Viewer.SaveAnnotationsAsync(file, options);
		while (result.Error is PdfAnnotationError.OwnerPasswordRequired or PdfAnnotationError.WrongPassword
			&& await this.AskAsync(result.Error == PdfAnnotationError.WrongPassword ? "Wrong password. Try again." : "Only the owner can change this document: the password?", string.Empty, true) is { } password)
		{
			options = options with { Password = password };
			result = await Viewer.SaveAnnotationsAsync(file, options);
		}

		if (result.Error == PdfAnnotationError.DigitallySigned
			&& await DisplayAlertAsync("Digital signature", "The document has a digital signature, no longer valid in the file written now.", "Go on", "Cancel"))
		{
			result = await Viewer.SaveAnnotationsAsync(file, options with { AllowInvalidatingDigitalSignatures = true });
		}

		return result;
	}

	/// <summary>
	/// Tells whether a file was not written because the user did not go on.
	/// </summary>
	/// <param name="error">Why it was not.</param>
	/// <returns><see langword="true"/> when there is nothing to tell.</returns>
	private static bool IsUpToUser(PdfAnnotationError error)
		=> error is PdfAnnotationError.DigitallySigned or PdfAnnotationError.OwnerPasswordRequired or PdfAnnotationError.WrongPassword;

	/// <summary>
	/// Marks the text selected.
	/// </summary>
	/// <param name="sender">The button, with the kind.</param>
	/// <param name="e">Not used.</param>
	private void OnMarkSelectionClicked(object? sender, EventArgs e)
	{
		if (Enum.TryParse((sender as ImageButton)?.CommandParameter as string, out PdfAnnotationKind kind))
		{
			Viewer.AnnotateSelection(kind);
		}
	}

	/// <summary>
	/// Asks another text for the annotation selected: the comment, for the ones that show no text.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnEditTextClicked(object? sender, EventArgs e)
	{
		if (Viewer.SelectedAnnotation is { } selected)
		{
			await Viewer.EditAnnotationTextAsync(selected);
		}
	}

	/// <summary>
	/// Removes the annotation selected.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnDeleteClicked(object? sender, EventArgs e)
	{
		if (Viewer.SelectedAnnotation is { } selected)
		{
			Viewer.Annotations.Remove(selected);
		}
	}

	/// <summary>
	/// The menu: the list, the thumbnails, reading only, every annotation removed, a copy shared, the sample as it was.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnMoreClicked(object? sender, EventArgs e)
	{
		const string List = "List of the annotations…";
		const string Clear = "Remove every annotation";
		const string Share = "Share a copy…";
		const string Restart = "Start over from the sample";
		string strip = Thumbnails.IsVisible ? "Hide the thumbnails" : "Show the thumbnails";
		string mode = Viewer.AnnotationMode switch
		{
			PdfAnnotationMode.Edit => "Read only (View)",
			PdfAnnotationMode.View => "As the system draws them (None)",
			_ => "Edit the annotations (Edit)",
		};
		string[] actions = this.original != null ? [List, strip, mode, Clear, Share, Restart] : [List, strip, mode, Clear, Share];
		string? chosen = await DisplayActionSheetAsync("Annotations", "Cancel", null, actions);
		if (chosen == List)
		{
			this.ShowList();
		}
		else if (chosen == strip)
		{
			Thumbnails.IsVisible = !Thumbnails.IsVisible;
		}
		else if (chosen == mode)
		{
			this.UseNextMode();
		}
		else if (chosen == Clear)
		{
			Viewer.Annotations.Clear();
		}
		else if (chosen == Share)
		{
			await this.ShareCopyAsync();
		}
		else if (chosen == Restart && this.original != null)
		{
			File.Copy(this.original, this.path, overwrite: true);
			this.onlyInCopy = false;
			Viewer.Source = PdfSource.FromFile(this.path);
		}
	}

	/// <summary>
	/// Goes from editing to reading only, to no annotations, and back to editing.
	/// </summary>
	private void UseNextMode()
	{
		Viewer.AnnotationMode = Viewer.AnnotationMode switch
		{
			PdfAnnotationMode.Edit => PdfAnnotationMode.View,
			PdfAnnotationMode.View => PdfAnnotationMode.None,
			_ => PdfAnnotationMode.Edit,
		};
		bool editing = Viewer.AnnotationMode == PdfAnnotationMode.Edit;
		ToolPanel.IsVisible = editing;
		if (editing)
		{
			this.UseTool(this.tools[0]);
		}
		else
		{
			HintLabel.Text = Viewer.AnnotationMode == PdfAnnotationMode.View ? "The annotations are shown, not changed." : "What the engine of the system draws: on Android no annotations.";
		}
	}

	/// <summary>
	/// Writes a copy with the annotations and gives it to the share sheet; the document shown does not change.
	/// </summary>
	/// <returns>The sharing.</returns>
	private async Task ShareCopyAsync()
	{
		string copy = Path.Combine(FileSystem.CacheDirectory, Path.GetFileNameWithoutExtension(this.path) + "-annotated.pdf");
		bool unsaved = this.HasUnsaved;
		PdfAnnotationSaveResult result = await this.SaveAsync(copy);
		if (result.Succeeded)
		{
			this.onlyInCopy = unsaved;
			this.ShowCommands();
			await Share.Default.RequestAsync(new ShareFileRequest(Title, new ShareFile(copy, "application/pdf")));
		}
		else if (!IsUpToUser(result.Error))
		{
			await DisplayAlertAsync("Annotations", $"The copy could not be written ({result.Error}).", "OK");
		}
	}

	/// <summary>
	/// Shows the list of the annotations.
	/// </summary>
	private void ShowList()
	{
		ListTitle.Text = $"{Viewer.Annotations.Count} annotations";
		AnnotationList.ItemsSource = Viewer.Annotations.Select(annotation => new AnnotationEntry(annotation)).ToList();
		ListPanel.IsVisible = true;
	}

	/// <summary>
	/// Closes the list.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnListScrimTapped(object? sender, TappedEventArgs e) => ListPanel.IsVisible = false;

	/// <summary>
	/// Shows the annotation tapped in the list, and selects it.
	/// </summary>
	/// <param name="sender">The row.</param>
	/// <param name="e">Not used.</param>
	private void OnEntryTapped(object? sender, TappedEventArgs e)
	{
		if ((sender as BindableObject)?.BindingContext is not AnnotationEntry entry)
		{
			return;
		}

		ListPanel.IsVisible = false;
		if (Viewer.AnnotationMode == PdfAnnotationMode.Edit)
		{
			this.UseTool(this.tools[0]);
			Viewer.SelectedAnnotation = entry.Annotation;
		}

		Viewer.GoToPage(entry.Annotation.Page);
	}

	/// <summary>
	/// Shows the page of the thumbnail tapped.
	/// </summary>
	/// <param name="sender">The thumbnail.</param>
	/// <param name="e">Not used.</param>
	private void OnThumbnailTapped(object? sender, TappedEventArgs e)
	{
		if ((sender as BindableObject)?.BindingContext is PageItem item)
		{
			Viewer.GoToPage(item.Number);
		}
	}

	/// <summary>
	/// Asks a text in the page (<see cref="PdfView.AnnotationTextProvider"/>).
	/// </summary>
	/// <param name="request">What the text is for.</param>
	/// <returns>The text, or <see langword="null"/> when the user gives none.</returns>
	private Task<string?> AskTextAsync(PdfAnnotationTextRequest request)
		=> this.AskAsync(
			request.Kind switch
			{
				PdfAnnotationKind.Note => "Note",
				PdfAnnotationKind.FreeText => "Text on the page",
				_ => "Comment",
			},
			request.Text,
			false);

	/// <summary>
	/// Asks a text, or a password, in the panel of the page.
	/// </summary>
	/// <param name="title">What is asked.</param>
	/// <param name="value">The text there is now.</param>
	/// <param name="secret">Whether it is a password.</param>
	/// <returns>The text, or <see langword="null"/> when the user gives none.</returns>
	private Task<string?> AskAsync(string title, string value, bool secret)
	{
		this.CloseText(null);
		this.text = new();
		this.asksPassword = secret;
		TextTitle.Text = title;
		TextFrame.IsVisible = !secret;
		PasswordFrame.IsVisible = secret;
		InputView field = this.TextField;
		field.Text = value;
		TextPanel.IsVisible = true;
		field.Focus();
		return this.text.Task;
	}

	/// <summary>
	/// Closes the request of the text.
	/// </summary>
	/// <param name="given">The text, or <see langword="null"/> for none.</param>
	private void CloseText(string? given)
	{
		// Before the panel goes: a hidden field keeps the keyboard open on Android
		_ = this.TextField.HideSoftInputAsync(CancellationToken.None);
		this.TextField.Unfocus();
		TextPanel.IsVisible = false;
		TaskCompletionSource<string?>? asked = this.text;
		this.text = null;
		asked?.TrySetResult(given);
	}

	/// <summary>
	/// Gives the text.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnTextOkClicked(object? sender, EventArgs e) => this.CloseText(this.TextField.Text ?? string.Empty);

	/// <summary>
	/// Gives no text.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnTextCancelClicked(object? sender, EventArgs e) => this.CloseText(null);
}
