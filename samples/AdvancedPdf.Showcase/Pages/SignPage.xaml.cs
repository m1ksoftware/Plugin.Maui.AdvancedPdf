// --------------------------------------------------------------------------------------------------------------------
// File:        SignPage.xaml.cs
// Project:     AdvancedPdf.Showcase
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

using Plugin.Maui.AdvancedPdf;
using Plugin.Maui.AdvancedPdf.Signing;

namespace AdvancedPdf.Showcase.Pages;

/// <summary>
/// Signs a document with the <see cref="SignaturePad"/> and the <see cref="PdfSigner"/> of the library: on a new page, on
/// the page shown, or in the signature field of the document; with a label and the date, and optionally protected by a
/// password of the owner; or where the user touched the page (<see cref="PdfView.PageTapped"/>). The signed copy opens in a
/// new viewer, on the signed page.
/// </summary>
public partial class SignPage : ContentPage
{
	/// <summary>
	/// The password of the owner of the signed documents of the showcase, the same as the protected samples.
	/// </summary>
	private const string OwnerPassword = "owner";

	/// <summary>
	/// The places offered, in the order of the picker.
	/// </summary>
	private static readonly string[] Places =
	[
		"New page at the end",
		"Bottom of the page shown",
		"Signature field, or a new page",
		"Every signature field, or a new page",
		"Initials on every page but the last",
		"In place of the earlier signatures",
	];

	/// <summary>
	/// The key of the signature kept (<see cref="PdfSignatureInk.ToJson"/>) in the preferences.
	/// </summary>
	private const string SavedSignatureKey = "saved-signature";

	/// <summary>
	/// The key of the name of the signer in the preferences.
	/// </summary>
	private const string SignerNameKey = "signer-name";

	/// <summary>
	/// The document.
	/// </summary>
	private readonly string path;

	/// <summary>
	/// Whether the signature of <c>PDF_DEMO_SIGN</c> is still to do.
	/// </summary>
	private static bool demoPending = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PDF_DEMO_SIGN"));

	/// <summary>
	/// The title of the document.
	/// </summary>
	private readonly string title;

	/// <summary>
	/// The page shown in the viewer, from 1.
	/// </summary>
	private readonly int page;

	/// <summary>
	/// Receives the signature drawn, when the page only asks for it (the viewer places it); otherwise <see langword="null"/>.
	/// </summary>
	private readonly Func<PdfSignatureInk, Task>? inkReady;

	/// <summary>
	/// Initializes a new instance of the <see cref="SignPage"/> class.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <param name="title">The title of the document.</param>
	/// <param name="page">The page shown in the viewer, from 1.</param>
	/// <param name="inkReady">
	/// Receives the signature drawn and the page closes, without signing (the viewer places it on the page by hand); or
	/// <see langword="null"/> to sign here.
	/// </param>
	public SignPage(string path, string title, int page, Func<PdfSignatureInk, Task>? inkReady = null)
	{
		InitializeComponent();
		this.path = path;
		this.title = title;
		this.page = Math.Max(1, page);
		this.inkReady = inkReady;
		PlacementPicker.ItemsSource = Places;
		PlacementPicker.SelectedIndex = 0;
		NameEntry.Text = Preferences.Default.Get(SignerNameKey, string.Empty);

		// The signature kept the last time, shown in the pad once it has its size
		if (Preferences.Default.Get<string?>(SavedSignatureKey, null) is { Length: > 0 } saved)
		{
			RememberSwitch.IsToggled = true;
			RememberLabel.Text = "Remember this signature (the saved one is shown)";
			Pad.SizeChanged += LoadSaved;
			void LoadSaved(object? sender, EventArgs e)
			{
				if (Pad.Width <= 0 || !Pad.IsEmpty)
				{
					return;
				}

				Pad.SizeChanged -= LoadSaved;
				try
				{
					Pad.SetInk(PdfSignatureInk.FromJson(saved));
				}
				catch (FormatException)
				{
					Preferences.Default.Remove(SavedSignatureKey);
				}
			}
		}

		if (inkReady != null)
		{
			// Only the pad: where and how is chosen on the page
			PlacementRow.IsVisible = TextsRow.IsVisible = SealRow.IsVisible = ProtectRow.IsVisible = NameBox.IsVisible = DateRow.IsVisible = false;
			SignButton.Text = "Place on the page";
		}
	}

	/// <summary>
	/// Gets a value indicating whether the environment variable <c>PDF_DEMO_SIGN</c> asks for a signature not done yet: the
	/// viewer opens this page, which draws a sample signature and signs by itself (checks on simulators without a finger).
	/// </summary>
	public static bool DemoPending => demoPending;

	/// <summary>
	/// Signs by itself for <c>PDF_DEMO_SIGN</c>, once; with <c>PDF_DEMO_SIGN=draw</c> only draws the sample signature.
	/// </summary>
	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (!demoPending)
		{
			return;
		}

		demoPending = false;
		Pad.SetStrokes(SampleSignature());

		// PDF_DEMO_SIGN_PLACE: the place, by its position in the list; PDF_DEMO_SIGN_SEAL: the seal
		if (int.TryParse(Environment.GetEnvironmentVariable("PDF_DEMO_SIGN_PLACE"), out int place) && place >= 0 && place < Places.Length)
		{
			PlacementPicker.SelectedIndex = place;
		}

		SealSwitch.IsToggled = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PDF_DEMO_SIGN_SEAL"));

		// PDF_DEMO_SIGN=draw: the signature drawn and left in the pad (screenshots of the pad)
		if (Environment.GetEnvironmentVariable("PDF_DEMO_SIGN") != "draw")
		{
			this.OnSignClicked(this, EventArgs.Empty);
		}
	}

	/// <summary>
	/// Gives a sample handwritten signature for the demo: a slanted cursive line of loops, the first one taller, and a
	/// flourish under it.
	/// </summary>
	/// <returns>The strokes, in the units of the pad.</returns>
	internal static List<List<PointF>> SampleSignature()
	{
		var loops = new List<PointF>();
		for (double t = -1.2; t <= 9.5 * Math.PI; t += 0.12)
		{
			double height = t < 2 * Math.PI ? 38 : 22 - (t / 3);
			double x = 40 + (9 * t) - (13 * Math.Sin(t));
			double y = 92 - (height * (1 - Math.Cos(t)) / 2);
			loops.Add(new PointF((float)(x + ((92 - y) * 0.35)), (float)y));
		}

		var flourish = new List<PointF>();
		for (double s = 0; s <= 1; s += 0.04)
		{
			flourish.Add(new PointF((float)(36 + (290 * s)), (float)(126 - (14 * s) + (12 * Math.Sin(Math.PI * s)))));
		}

		return [loops, flourish];
	}

	/// <summary>
	/// The strokes changed: "Sign" enabled with enough ink.
	/// </summary>
	/// <param name="sender">The pad.</param>
	/// <param name="e">Nothing.</param>
	private void OnStrokesChanged(object? sender, EventArgs e) => SignButton.IsEnabled = Pad.HasSignature;

	/// <summary>
	/// "Undo": the last stroke goes.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Nothing.</param>
	private void OnUndoClicked(object? sender, EventArgs e) => Pad.Undo();

	/// <summary>
	/// "Clear": every stroke goes.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Nothing.</param>
	private void OnClearClicked(object? sender, EventArgs e) => Pad.Clear();

	/// <summary>
	/// "Sign": the signed copy is written in the cache and opened.
	/// </summary>
	/// <param name="sender">The button.</param>
	/// <param name="e">Nothing.</param>
	private async void OnSignClicked(object? sender, EventArgs e)
	{
		if (Pad.ToInk() is not PdfSignatureInk ink)
		{
			return;
		}

		// The signature kept for the next time, or forgotten (an app keeps it as personal data, e.g. in a secure storage)
		if (RememberSwitch.IsToggled)
		{
			Preferences.Default.Set(SavedSignatureKey, ink.ToJson());
		}
		else
		{
			Preferences.Default.Remove(SavedSignatureKey);
		}

		if (this.inkReady != null)
		{
			await Navigation.PopAsync();
			await this.inkReady(ink);
			return;
		}

		var request = new PdfSignRequest(ink, this.Placement())
		{
			Password = string.IsNullOrEmpty(PasswordEntry.Text) ? null : PasswordEntry.Text,
			// Recorded only when given
			SignerName = string.IsNullOrWhiteSpace(NameEntry.Text) ? null : NameEntry.Text.Trim(),
			Location = string.IsNullOrWhiteSpace(LocationEntry.Text) ? null : LocationEntry.Text.Trim(),
			RecordSignedAt = RecordDateSwitch.IsToggled,
			Security = ProtectSwitch.IsToggled
				? PdfOutputSecurity.Protect(OwnerPassword, PdfPermissions.Print | PdfPermissions.PrintHighQuality)
				: PdfOutputSecurity.Unchanged,
		};
		// Initials: only the strokes, the corner of a page is small
		if (TextsSwitch.IsToggled && PlacementPicker.SelectedIndex != 4)
		{
			request.Appearance = new PdfSignatureAppearance
			{
				Label = new PdfSignatureText("Signature:"),
				Caption = new PdfSignatureText(string.IsNullOrWhiteSpace(NameEntry.Text) ? "Signed on {0:d} at {0:t}" : "Signed by {2} on {0:d} at {0:t}") { FontSize = 9 },
			};
		}

		// The seal: the date and the fingerprint of the document across the signature, translucent
		if (SealSwitch.IsToggled)
		{
			request.Appearance.Seal = new PdfSignatureText("{0:d} · {1}") { FontSize = 8, Color = Color.FromRgba(200, 30, 30, 110) };
		}

		Preferences.Default.Set(SignerNameKey, NameEntry.Text ?? string.Empty);
		string output = Path.Combine(FileSystem.CacheDirectory, $"signed-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");
		this.SetBusy(true);
		PdfSignResult result = await PdfSigner.SignAsync(request, this.path, output);
		this.SetBusy(false);

		if (!result.Succeeded)
		{
			PasswordBox.IsVisible = result.Error is PdfSignError.PasswordRequired or PdfSignError.WrongPassword or PdfSignError.OwnerPasswordRequired;
			ErrorLabel.IsVisible = true;
			ErrorLabel.Text = result.Error switch
			{
				PdfSignError.PasswordRequired or PdfSignError.OwnerPasswordRequired => "The document is protected: it can be signed only with the password of its owner.",
				PdfSignError.WrongPassword => "The password is wrong.",
				PdfSignError.NoPlace => "The document has no place for the signature.",
				PdfSignError.Overlaps => "There is already a signature there: choose another place, or \"In place of the earlier signatures\".",
				PdfSignError.AreaTooSmall => "The area is too small for the signature.",
				PdfSignError.FontMissing => "The font of the texts is missing.",
				_ => "The document could not be signed.",
			};
			return;
		}

		// The signed copy opens on the signed page (a position given before the document is shown)
		int signedPage = result.Target?.Page ?? 1;
		await Navigation.PushAsync(new ViewerPage(PdfSource.FromFile(output), $"Signed · {this.title}", output, start: new PdfViewPosition(signedPage, 0, -12, 1)));
		Navigation.RemovePage(this);
	}

	/// <summary>
	/// Gives the placement chosen.
	/// </summary>
	/// <returns>The placement.</returns>
	private IPdfSignaturePlacement Placement() => PlacementPicker.SelectedIndex switch
	{
		1 => new BottomOfPagePlacement(this.page),
		2 => new FallbackPlacement(new SignatureFieldPlacement(), new AppendPagePlacement()),
		3 => new FallbackPlacement(new AllSignatureFieldsPlacement(), new AppendPagePlacement()),
		4 => new EveryPagePlacement { Pages = (page, count) => page < count || count == 1 },
		5 => new ExistingSignaturesPlacement(),
		_ => new AppendPagePlacement(),
	};

	/// <summary>
	/// Shows the work in progress.
	/// </summary>
	/// <param name="busy">Whether signing.</param>
	private void SetBusy(bool busy)
	{
		Busy.IsVisible = busy;
		Busy.IsRunning = busy;
		SignButton.IsEnabled = !busy && Pad.HasSignature;
		Pad.IsEnabled = !busy;
		ErrorLabel.IsVisible = false;
	}

	/// <summary>
	/// A placement of the app (any rule works): the bottom right corner of a page, from its size as seen.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	private sealed class BottomOfPagePlacement(int page) : IPdfSignaturePlacement
	{
		/// <summary>
		/// Gives the area in the bottom right corner of the page.
		/// </summary>
		/// <param name="document">The document being signed.</param>
		/// <returns>The area, or <see langword="null"/> without the page.</returns>
		public PdfSignatureTarget? Place(PdfSignatureDocument document)
		{
			if (page > document.PageCount)
			{
				return null;
			}

			Size size = document.GetPageSize(page);
			return new(page, new Rect(size.Width - 236, size.Height - 126, 200, 90));
		}
	}
}
