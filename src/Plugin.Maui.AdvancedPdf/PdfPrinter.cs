// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPrinter.cs
// Project:     Plugin.Maui.AdvancedPdf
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

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// Prints PDF files with the print dialog of the system: <c>PrintManager</c> on Android, <c>UIPrintInteractionController</c>
/// on iOS. The dialog chooses the printer, the copies and the pages; the file need not be shown (e.g. a signed copy).
/// </summary>
public static partial class PdfPrinter
{
	/// <summary>
	/// Prints a PDF file.
	/// </summary>
	/// <param name="path">The full path of the file.</param>
	/// <param name="jobName">The name of the print job, shown by the system (default the name of the file).</param>
	/// <returns>
	/// <see langword="true"/> when the dialog was shown (Android) or the job was sent (iOS); <see langword="false"/> when
	/// the file is missing, the user cancelled (iOS) or the system cannot print.
	/// </returns>
	/// <remarks>
	/// The system reads the file: a document protected by a password prints only where the system opens it (iOS; Android
	/// 15 and later). Call on the main thread.
	/// </remarks>
	public static Task<bool> PrintAsync(string path, string? jobName = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		if (!File.Exists(path))
		{
			return Task.FromResult(false);
		}

		return PrintPlatformAsync(path, string.IsNullOrWhiteSpace(jobName) ? Path.GetFileName(path) : jobName);
	}

#if !ANDROID && !IOS && !MACCATALYST && !WINDOWS
	/// <summary>
	/// Prints a file: not supported outside Android and iOS.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="jobName">The name of the job.</param>
	/// <returns><see langword="false"/>.</returns>
	private static Task<bool> PrintPlatformAsync(string path, string jobName) => Task.FromResult(false);
#endif
}
