// --------------------------------------------------------------------------------------------------------------------
// File:        AskPanel.xaml.cs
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

namespace AdvancedPdf.Showcase.Pages;

/// <summary>
/// Asks a text or a password over a page: the library has no dialogs of its own.
/// </summary>
public partial class AskPanel : ContentView
{
	/// <summary>
	/// The text asked now, or <see langword="null"/>.
	/// </summary>
	private TaskCompletionSource<string?>? asked;

	/// <summary>
	/// Initializes a new instance of the <see cref="AskPanel"/> class.
	/// </summary>
	public AskPanel()
	{
		InitializeComponent();
	}

	/// <summary>
	/// Gets the field in use.
	/// </summary>
	private InputView Field => LinesEditor.IsVisible ? LinesEditor : LineEntry;

	/// <summary>
	/// Asks a text.
	/// </summary>
	/// <param name="title">What is asked.</param>
	/// <param name="value">The text there is now.</param>
	/// <param name="lines">Whether the text can have more lines.</param>
	/// <param name="secret">Whether it is a password.</param>
	/// <param name="maxLength">The most characters, or <see langword="null"/>.</param>
	/// <returns>The text, or <see langword="null"/> when the user gives none.</returns>
	public Task<string?> AskAsync(string title, string? value = null, bool lines = false, bool secret = false, int? maxLength = null)
	{
		this.Close(null);
		this.asked = new();
		TitleLabel.Text = title;
		LinesEditor.IsVisible = lines;
		LineEntry.IsVisible = !lines;
		LineEntry.IsPassword = secret;
		this.Field.MaxLength = maxLength ?? int.MaxValue;
		this.Field.Text = value ?? string.Empty;
		IsVisible = true;
		this.Field.Focus();
		return this.asked.Task;
	}

	/// <summary>
	/// Closes the panel, e.g. with the back of Android.
	/// </summary>
	/// <param name="given">The text, or <see langword="null"/> for none.</param>
	/// <returns><see langword="true"/> when it was open.</returns>
	public bool Close(string? given)
	{
		if (this.asked is not { } open)
		{
			return false;
		}

		// Before the panel goes: a hidden field keeps the keyboard open on Android
		_ = this.Field.HideSoftInputAsync(CancellationToken.None);
		this.Field.Unfocus();
		IsVisible = false;
		this.asked = null;
		open.TrySetResult(given);
		return true;
	}

	/// <summary>
	/// Gives the text.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnOkClicked(object? sender, EventArgs e) => this.Close(this.Field.Text ?? string.Empty);

	/// <summary>
	/// Gives no text.
	/// </summary>
	/// <param name="sender">Not used.</param>
	/// <param name="e">Not used.</param>
	private void OnCancelClicked(object? sender, EventArgs e) => this.Close(null);
}
