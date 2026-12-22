// --------------------------------------------------------------------------------------------------------------------
// File:        App.xaml.cs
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

namespace AdvancedPdf.Showcase;

/// <summary>
/// The app: light theme, the catalog of the demos in a shell.
/// </summary>
public partial class App : Application
{
	/// <summary>
	/// Initializes a new instance of the <see cref="App"/> class.
	/// </summary>
	public App()
	{
		InitializeComponent();
		UserAppTheme = AppTheme.Light;
	}

	/// <summary>
	/// Creates the window of the app.
	/// </summary>
	/// <param name="activationState">The activation state.</param>
	/// <returns>The window.</returns>
	protected override Window CreateWindow(IActivationState? activationState) => new(new AppShell());
}
