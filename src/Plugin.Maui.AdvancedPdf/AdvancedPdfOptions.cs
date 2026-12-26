// --------------------------------------------------------------------------------------------------------------------
// File:        AdvancedPdfOptions.cs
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
/// The options of the library, set with <see cref="AppHostBuilderExtensions.UseAdvancedPdf"/>.
/// </summary>
public sealed class AdvancedPdfOptions
{
	/// <summary>
	/// Gets or sets the largest password protected file that is unlocked by the library on the Android versions without
	/// the native support (Android before 15 without the SDK extension 13): the copy reads the whole file (default 64 MB).
	/// Larger files fail with <see cref="PdfLoadError.TooLarge"/>.
	/// </summary>
	public long MaxUnlockFileSize { get; set; } = 64L * 1024 * 1024;

	/// <summary>
	/// Gets or sets how long the library waits for the unprotected copy of a file (default 30 seconds); a longer copy
	/// fails with <see cref="PdfLoadError.TooLarge"/>.
	/// </summary>
	public TimeSpan UnlockTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets or sets the largest file whose text the library reads with PdfPig on Android (default 64 MB), for the search,
	/// the links, the selection and the outline: the reader keeps the file in memory. On Android 15+ the search and the
	/// links of larger files come from the engine of the system (ignoring case but not accents), without selection or
	/// outline; before Android 15 larger files have no text. iOS and Mac Catalyst use PDFKit, without limit. On every
	/// platform it is also the largest file whose annotations are read.
	/// </summary>
	public long MaxTextFileSize { get; set; } = 64L * 1024 * 1024;

	/// <summary>
	/// Gets or sets the memory the thumbnails of a viewer can take (<see cref="PdfThumbnail"/>; default 8 MB, e.g. 60
	/// thumbnails 180 × 255 pixels): the ones seen least recently go first, and are drawn again when needed.
	/// </summary>
	public long ThumbnailCacheSize { get; set; } = 8L * 1024 * 1024;

	/// <summary>
	/// Gets or sets the schemes of the links the viewer opens by itself when the app does not handle
	/// <see cref="PdfView.LinkTapped"/> (default <c>http</c>, <c>https</c>, <c>mailto</c>). A document can hold any address
	/// (<c>tel:</c>, <c>intent:</c>, <c>file:</c>, the schemes of other apps): the others reach only the app.
	/// </summary>
	public IReadOnlyCollection<string> OpenLinkSchemes { get; set; } = ["http", "https", "mailto"];

	/// <summary>
	/// Gets the options in use.
	/// </summary>
	internal static AdvancedPdfOptions Current { get; private set; } = new();

	/// <summary>
	/// Gets the fonts for the texts of the signatures, by name of family.
	/// </summary>
	internal Dictionary<string, Func<Task<Stream>>> Fonts { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Gets the first font registered, the default of the texts of the signatures.
	/// </summary>
	internal string? DefaultFont { get; private set; }

	/// <summary>
	/// Registers a font for the texts of the signatures (<see cref="Signing.PdfSignatureText"/>): a TrueType or OpenType
	/// file, read once when first used and embedded in the signed documents (only the letters used). The library has no
	/// fonts of its own; the first one registered is the default, also for the annotations with letters that Helvetica
	/// does not have.
	/// </summary>
	/// <param name="family">The name the texts use for it.</param>
	/// <param name="open">Opens the file, e.g. <c>() =&gt; FileSystem.OpenAppPackageFileAsync("OpenSans-Regular.ttf")</c>.</param>
	/// <returns>The same options.</returns>
	public AdvancedPdfOptions AddFont(string family, Func<Task<Stream>> open)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(family);
		ArgumentNullException.ThrowIfNull(open);
		this.Fonts[family] = open;
		this.DefaultFont ??= family;
		return this;
	}

	/// <summary>
	/// Uses new options.
	/// </summary>
	/// <param name="options">The options.</param>
	internal static void Use(AdvancedPdfOptions options) => Current = options ?? throw new ArgumentNullException(nameof(options));
}
