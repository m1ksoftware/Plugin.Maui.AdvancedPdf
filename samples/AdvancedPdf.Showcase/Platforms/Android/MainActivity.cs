// --------------------------------------------------------------------------------------------------------------------
// File:        MainActivity.cs
// Project:     AdvancedPdf.Showcase
// Created:     2026-12-20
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

using Android.App;
using Android.Content.PM;

namespace AdvancedPdf.Showcase;

/// <summary>
/// The Android activity of the app.
/// </summary>
/// <remarks>
/// No <c>EdgeToEdge.Enable</c> here: MAUI 10 and later already lay the app out edge-to-edge (safe areas,
/// <c>SafeAreaEdges</c>), and called again after <c>base.OnCreate</c> it makes MAUI 11.0.0 crash at start in Shell
/// ("No view found for id … for fragment ShellItemWrapperFragment").
/// </remarks>
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
}
