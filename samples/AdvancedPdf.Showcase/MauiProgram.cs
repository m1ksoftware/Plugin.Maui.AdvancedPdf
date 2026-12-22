// --------------------------------------------------------------------------------------------------------------------
// File:        MauiProgram.cs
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

namespace AdvancedPdf.Showcase;

/// <summary>
/// Creates the app.
/// </summary>
public static class MauiProgram
{
	/// <summary>
	/// Creates the app, with the handlers of the PDF library and the font of the texts of the signatures.
	/// </summary>
	/// <returns>The app.</returns>
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.UseAdvancedPdf(options => options.AddFont("OpenSans", () => FileSystem.OpenAppPackageFileAsync("Fonts/OpenSans-Regular.ttf")));

		return builder.Build();
	}
}
