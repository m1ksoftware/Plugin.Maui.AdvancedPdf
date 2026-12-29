// --------------------------------------------------------------------------------------------------------------------
// File:        FormPage.xaml.cs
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

using System.Globalization;
using AdvancedPdf.Showcase.Models;
using Plugin.Maui.AdvancedPdf;
using Plugin.Maui.AdvancedPdf.Editing;

namespace AdvancedPdf.Showcase.Pages;

/// <summary>
/// The form of a document, filled by touching it: <see cref="PdfView.PageTapped"/> gives the point,
/// <see cref="PdfDocumentDetails.FieldAt"/> the field, <see cref="PdfEdit.FillField(string, string?)"/> writes its value.
/// </summary>
public partial class FormPage : ContentPage
{
	/// <summary>
	/// The PDF file, changed at each value.
	/// </summary>
	private readonly string path;

	/// <summary>
	/// The document as it is now: its fields and their values.
	/// </summary>
	private PdfDocumentDetails? details;

	/// <summary>
	/// Whether a value is asked or written.
	/// </summary>
	private bool busy;

	/// <summary>
	/// Initializes a new instance of the <see cref="FormPage"/> class.
	/// </summary>
	/// <param name="path">The PDF file.</param>
	/// <param name="title">The title of the page.</param>
	public FormPage(string path, string title)
	{
		InitializeComponent();
		this.path = path;
		Title = title;
		Viewer.Source = PdfSource.FromFile(path);
		_ = this.ReadAsync();
	}

	/// <summary>
	/// The back of Android: closes what is open first.
	/// </summary>
	/// <returns><see langword="true"/> when the page stays.</returns>
	protected override bool OnBackButtonPressed()
	{
		if (Ask.Close(null))
		{
			return true;
		}

		if (FieldPanel.IsVisible)
		{
			FieldPanel.IsVisible = false;
			return true;
		}

		return base.OnBackButtonPressed();
	}

	/// <summary>
	/// Reads the fields and says how many there are to fill.
	/// </summary>
	/// <returns>The reading.</returns>
	private async Task ReadAsync()
	{
		this.details = await PdfEditor.ReadAsync(this.path);
		PdfFormFieldInfo[] fields = [.. this.details.Fields.Where(field => field.Kind is not (PdfFormFieldKind.Signature or PdfFormFieldKind.PushButton))];
		int required = fields.Count(field => field.IsRequired && field.Value == null);
		HintLabel.Text = !this.details.Succeeded ? $"The form cannot be read: {this.details.Error}"
			: fields.Length == 0 ? "The form is part of the pages now: no fields"
			: $"{fields.Count(field => field.Value != null)} of {fields.Length} fields filled · {(required == 0 ? "nothing required is missing" : $"{required} required")}";
		FieldList.ItemsSource = this.details.Fields;
	}

	/// <summary>
	/// Changes the field touched.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">The point.</param>
	private async void OnPageTapped(object? sender, PdfPageTappedEventArgs e)
	{
		if (this.details?.FieldAt(e.Page, e.Position) is { } hit)
		{
			await this.ChangeAsync(hit.Field, hit.Place.Option);
		}
	}

	/// <summary>
	/// Changes the field tapped in the list.
	/// </summary>
	/// <param name="sender">The field.</param>
	/// <param name="e">Not used.</param>
	private async void OnFieldTapped(object? sender, TappedEventArgs e)
	{
		if ((sender as BindableObject)?.BindingContext is PdfFormFieldInfo field)
		{
			FieldPanel.IsVisible = false;
			if (field.Places.Count > 0)
			{
				Viewer.GoToPage(field.Places[0].Page);
			}

			await this.ChangeAsync(field, null);
		}
	}

	/// <summary>
	/// Asks the value of a field and writes it: a check box changes at once, as a button of a group.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="option">The button touched, or <see langword="null"/>.</param>
	/// <returns>The change.</returns>
	private async Task ChangeAsync(PdfFormFieldInfo field, string? option)
	{
		if (this.busy)
		{
			return;
		}

		this.busy = true;
		try
		{
			string title = field.Description ?? field.Name;
			if (field.IsReadOnly || field.Kind is PdfFormFieldKind.Signature or PdfFormFieldKind.PushButton or PdfFormFieldKind.Unknown)
			{
				HintLabel.Text = field.Kind == PdfFormFieldKind.Signature ? "A signature: see \"Contract to sign\"" : $"{title} cannot be changed";
				return;
			}

			var edit = new PdfEdit();
			if (field.Kind == PdfFormFieldKind.CheckBox)
			{
				edit.FillField(field.Name, !field.IsChecked);
			}
			else if (field.Kind == PdfFormFieldKind.RadioButtons && option != null)
			{
				edit.FillField(field.Name, option);
			}
			else if (field.Kind == PdfFormFieldKind.Text)
			{
				if (await Ask.AskAsync(title, field.Value, field.IsMultiline, field.IsPassword, field.MaxLength) is not { } text)
				{
					return;
				}

				edit.FillField(field.Name, text);
			}
			else
			{
				const string Clear = "Clear";
				string? chosen = await DisplayActionSheetAsync(title, "Cancel", Clear, [.. field.Options.Select(item => item.Text)]);
				if (chosen is null or "Cancel")
				{
					return;
				}

				edit.FillField(field.Name, chosen == Clear ? null : field.Options.First(item => item.Text == chosen).Value);
			}

			await this.ApplyAsync(edit);
		}
		finally
		{
			this.busy = false;
		}
	}

	/// <summary>
	/// Writes a change in the file and shows it again, where it was.
	/// </summary>
	/// <param name="edit">The change.</param>
	/// <returns>The writing.</returns>
	private async Task ApplyAsync(PdfEdit edit)
	{
		PdfEditResult result = await PdfEditor.ApplyAsync(edit, this.path, this.path);
		if (!result.Succeeded)
		{
			await DisplayAlertAsync("The form was not changed", $"{result.Error} {result.FieldName}\n{result.Exception?.Message}", "OK");
			return;
		}

		await this.ShowAgainAsync();
		if (result.LacksAppearance)
		{
			HintLabel.Text = "The value is saved, but the app has no font with its letters";
		}
	}

	/// <summary>
	/// Shows the file as it is now, in the same position.
	/// </summary>
	/// <returns>The reading of the fields.</returns>
	private Task ShowAgainAsync()
	{
		PdfViewPosition? position = Viewer.GetPosition();
		Viewer.Reload();
		if (position is { } last)
		{
			Viewer.GoTo(last);
		}

		return this.ReadAsync();
	}

	/// <summary>
	/// Opens the list of the fields.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnFieldsClicked(object? sender, EventArgs e) => FieldPanel.IsVisible = !FieldPanel.IsVisible;

	/// <summary>
	/// Closes the list of the fields.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnFieldScrimTapped(object? sender, TappedEventArgs e) => FieldPanel.IsVisible = false;

	/// <summary>
	/// The other commands: the whole form filled, cleared or made part of the pages, the file shared, the sample again.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private async void OnMoreClicked(object? sender, EventArgs e)
	{
		const string Example = "Fill with an example";
		const string Clear = "Clear the form";
		const string Flatten = "Make it part of the pages";
		const string Send = "Share…";
		const string Restart = "Start over from the sample";
		switch (await DisplayActionSheetAsync(null, "Cancel", null, Example, Clear, Flatten, Send, Restart))
		{
			case Example:
				// The letters out of the font of the form are drawn with the one of the app (Ł)
				await this.ApplyAsync(new PdfEdit()
					.FillFields(new Dictionary<string, string?>
					{
						["name"] = "Zofia Łukasiewicz",
						["member"] = "204817",
						["email"] = "zofia@example.com",
						["country"] = "Italy",
						["workshop"] = "photography",
						["languages"] = "French",
						["notes"] = "I arrive on Friday evening.\nCan I leave the tripod at the hut?",
						["date"] = DateTime.Today.ToString("d MMMM yyyy", CultureInfo.CurrentCulture),
					})
					.FillField("binoculars", true)
					.FillField("lunch", true)
					.FillField("accepted", true));
				break;
			case Clear when this.details is { } now:
				await this.ApplyAsync(new PdfEdit().FillFields(now.Fields
					.Where(field => !field.IsReadOnly && field.Kind is not (PdfFormFieldKind.Signature or PdfFormFieldKind.PushButton or PdfFormFieldKind.Unknown))
					.Select(field => new KeyValuePair<string, string?>(field.Name, null))));
				break;
			case Flatten:
				await this.ApplyAsync(new PdfEdit().FlattenForm());
				break;
			case Send:
				await Share.Default.RequestAsync(new ShareFileRequest(Title, new ShareFile(this.path, "application/pdf")));
				break;
			case Restart when SampleFiles.OriginalOf(this.path) is { } original:
				File.Copy(original, this.path, true);
				await this.ShowAgainAsync();
				break;
		}
	}
}
