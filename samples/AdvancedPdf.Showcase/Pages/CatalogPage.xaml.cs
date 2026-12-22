// --------------------------------------------------------------------------------------------------------------------
// File:        CatalogPage.xaml.cs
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

using System.Reflection;
using AdvancedPdf.Showcase.Models;
using Plugin.Maui.AdvancedPdf;

namespace AdvancedPdf.Showcase.Pages;

/// <summary>
/// The catalog of the documents, with the versions of .NET and MAUI the app runs on (the same app is built for .NET 10
/// and .NET 11). The environment variable <c>PDF_DEMO</c> opens a sample at start, by its file without extension
/// (screenshots, e.g. <c>SIMCTL_CHILD_PDF_DEMO=field-guide xcrun simctl launch …</c>); with <c>PDF_DEMO_SIGN</c> set too, the
/// document is signed with a sample signature (<see cref="SignPage.DemoPending"/>).
/// </summary>
public partial class CatalogPage : ContentPage
{
	/// <summary>
	/// Whether the sample of <c>PDF_DEMO</c> was opened.
	/// </summary>
	private bool demoOpened;

	/// <summary>
	/// Initializes a new instance of the <see cref="CatalogPage"/> class.
	/// </summary>
	public CatalogPage()
	{
		InitializeComponent();
		BindingContext = this;
	}

	/// <summary>
	/// Gets the documents.
	/// </summary>
	public IReadOnlyList<SampleDocument> Documents => SampleDocument.All;

	/// <summary>
	/// Gets the versions of .NET and MAUI and the platform.
	/// </summary>
	public string RuntimeInfo
	{
		get
		{
			string maui = typeof(Button).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?";
			return $".NET {Environment.Version} · MAUI {maui} · {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}";
		}
	}

	/// <summary>
	/// Opens the sample asked by <c>PDF_DEMO</c> the first time the catalog appears.
	/// </summary>
	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (this.demoOpened)
		{
			return;
		}

		this.demoOpened = true;
		string? demo = Environment.GetEnvironmentVariable("PDF_DEMO");
		if (SampleDocument.All.FirstOrDefault(document => document.Key == demo && document.Kind != SampleKind.Picker) is { } sample)
		{
			await this.OpenAsync(sample);
		}
	}

	/// <summary>
	/// Copies a sample of the package to the cache, where the viewer opens it by path (again when the app has a newer one).
	/// </summary>
	/// <param name="asset">The file in the package.</param>
	/// <returns>The path of the copy.</returns>
	private static async Task<string> CopySampleAsync(string asset)
	{
		string path = Path.Combine(FileSystem.CacheDirectory, "samples", asset);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		await using Stream source = await FileSystem.OpenAppPackageFileAsync(asset);
		using var buffer = new MemoryStream();
		await source.CopyToAsync(buffer);
		if (!File.Exists(path) || new FileInfo(path).Length != buffer.Length)
		{
			await File.WriteAllBytesAsync(path, buffer.ToArray());
		}

		return path;
	}

	/// <summary>
	/// Opens the tapped document.
	/// </summary>
	/// <param name="sender">The card of the document.</param>
	/// <param name="e">Not used.</param>
	private async void OnDocumentTapped(object? sender, TappedEventArgs e)
	{
		if ((sender as BindableObject)?.BindingContext is SampleDocument document)
		{
			await this.OpenAsync(document);
		}
	}

	/// <summary>
	/// Opens a document in the viewer: a sample, a document of the web, or a PDF picked on the device.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The opening.</returns>
	private async Task OpenAsync(SampleDocument document)
	{
		switch (document.Kind)
		{
			case SampleKind.File:
				string path = await CopySampleAsync(document.Location!);
				await Navigation.PushAsync(new ViewerPage(PdfSource.FromFile(path), document.Title, path));
				break;
			case SampleKind.Terms:
				await Navigation.PushAsync(new ViewerPage(PdfSource.FromAppPackage(document.Location!), document.Title, terms: true));
				break;
			case SampleKind.Web:
				await Navigation.PushAsync(new ViewerPage(PdfSource.FromUri(new Uri(document.Location!)), document.Title));
				break;
			default:
				FileResult? picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Open a PDF", FileTypes = FilePickerFileType.Pdf });
				if (picked?.FullPath is { } file)
				{
					await Navigation.PushAsync(new ViewerPage(PdfSource.FromFile(file), picked.FileName, file));
				}

				break;
		}
	}
}
