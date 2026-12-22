// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureFonts.cs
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

using System.Collections.Concurrent;
using PdfSharp.Fonts;

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// The fonts of the texts of the signatures, for FreePDF: the ones registered by the app
/// (<see cref="AdvancedPdfOptions.AddFont"/>), read once and kept.
/// </summary>
/// <remarks>
/// FreePDF has one font resolver and one fallback resolver for the whole app, which cannot change once used. The library
/// is always the fallback, set at start (<see cref="AppHostBuilderExtensions.UseAdvancedPdf"/>), before any text: the
/// resolver of the app, if any, keeps the first word, and without one FreePDF still finds the fonts installed on the
/// system after the fallback (its own resolver would hide them). An app with a fallback resolver of its own gets the
/// registered fonts only through it.
/// </remarks>
internal sealed class PdfSignatureFonts : IFontResolver
{
	/// <summary>
	/// The start of the names of the faces of the library, apart from those of the app.
	/// </summary>
	private const string FacePrefix = "AdvancedPdf:";

	/// <summary>
	/// The resolver of the library.
	/// </summary>
	private static readonly PdfSignatureFonts Instance = new();

	/// <summary>
	/// The lock of the installation.
	/// </summary>
	private static readonly object InstallGate = new();

	/// <summary>
	/// The fonts read, by name of family.
	/// </summary>
	private readonly ConcurrentDictionary<string, byte[]> faces = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Whether the installation was tried.
	/// </summary>
	private static bool installed;

	/// <summary>
	/// Why the resolver of the library could not be set (the fonts of FreePDF were already used), or <see langword="null"/>.
	/// </summary>
	private static Exception? installError;

	/// <summary>
	/// Prepares a font: reads it when registered and not read yet, and sets the resolver in FreePDF.
	/// </summary>
	/// <param name="family">The family; <see langword="null"/> for the first one registered.</param>
	/// <param name="options">The options, with the fonts registered.</param>
	/// <param name="cancellation">Stops reading.</param>
	/// <returns>The family to ask FreePDF for, or <see langword="null"/> when there is none.</returns>
	public static async Task<string?> PrepareAsync(string? family, AdvancedPdfOptions options, CancellationToken cancellation)
	{
		family ??= options.DefaultFont;
		if (family == null)
		{
			return null;
		}

		Install();
		if (!Instance.faces.ContainsKey(family) && options.Fonts.TryGetValue(family, out Func<Task<Stream>>? open))
		{
			if (installError != null)
			{
				throw new InvalidOperationException("The library could not set its fallback font resolver of FreePDF (call UseAdvancedPdf before drawing any text with FreePDF; an app with its own fallback resolver serves the fonts itself).", installError);
			}

			await using Stream stream = await open().ConfigureAwait(false)
				?? throw new InvalidOperationException($"The font '{family}' could not be opened.");
			using var bytes = new MemoryStream();
			await stream.CopyToAsync(bytes, cancellation).ConfigureAwait(false);
			Instance.faces.TryAdd(family, bytes.ToArray());
		}

		return family;
	}

	/// <summary>
	/// Gives the face of a family, when the library has it (bold and italic simulated).
	/// </summary>
	/// <param name="familyName">The family.</param>
	/// <param name="bold">Whether bold.</param>
	/// <param name="italic">Whether italic.</param>
	/// <returns>The face, or <see langword="null"/> for a family the library does not have (FreePDF goes on).</returns>
	public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
		=> this.faces.ContainsKey(familyName) ? new FontResolverInfo(FacePrefix + familyName, bold, italic) : null;

	/// <summary>
	/// Gives the bytes of a face.
	/// </summary>
	/// <param name="faceName">The face, from <see cref="ResolveTypeface"/>.</param>
	/// <returns>The bytes of the font, or <see langword="null"/>.</returns>
	public byte[]? GetFont(string faceName)
		=> faceName.StartsWith(FacePrefix, StringComparison.Ordinal) && this.faces.TryGetValue(faceName[FacePrefix.Length..], out byte[]? bytes) ? bytes : null;

	/// <summary>
	/// Sets the resolver of the library in FreePDF as the fallback resolver, once.
	/// </summary>
	internal static void Install()
	{
		lock (InstallGate)
		{
			if (installed)
			{
				return;
			}

			try
			{
				if (GlobalFontSettings.FallbackFontResolver == null)
				{
					GlobalFontSettings.FallbackFontResolver = Instance;
				}
				else if (GlobalFontSettings.FallbackFontResolver != Instance)
				{
					installError = new InvalidOperationException("The app has its own fallback font resolver of FreePDF.");
				}
			}
			catch (InvalidOperationException exception)
			{
				// The fonts of FreePDF are already in use: the registered fonts cannot be served (PrepareAsync tells why)
				installError = exception;
			}

			installed = true;
		}
	}
}
