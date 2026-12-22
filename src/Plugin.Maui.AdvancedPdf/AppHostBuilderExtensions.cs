// --------------------------------------------------------------------------------------------------------------------
// File:        AppHostBuilderExtensions.cs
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

using Plugin.Maui.AdvancedPdf.Handlers;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// Registers the library in a .NET MAUI app.
/// </summary>
public static class AppHostBuilderExtensions
{
	/// <summary>
	/// Registers the handlers of the library and the fonts of the signatures (<see cref="AdvancedPdfOptions.AddFont"/>): call
	/// it in <c>MauiProgram.CreateMauiApp</c>, before drawing any text with FreePDF.
	/// </summary>
	/// <param name="builder">The builder of the app.</param>
	/// <param name="configure">Sets the options of the library, or <see langword="null"/> for the defaults.</param>
	/// <returns>The same builder.</returns>
	public static MauiAppBuilder UseAdvancedPdf(this MauiAppBuilder builder, Action<AdvancedPdfOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		var options = new AdvancedPdfOptions();
		configure?.Invoke(options);
		AdvancedPdfOptions.Use(options);

		// The fonts of the signatures: the resolver of FreePDF is set before any text is drawn (it cannot change later)
		if (options.Fonts.Count > 0)
		{
			Signing.PdfSignatureFonts.Install();
		}

		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<PdfView, PdfViewHandler>();
			handlers.AddHandler<PdfThumbnail, PdfThumbnailHandler>();
		});
		return builder;
	}
}
