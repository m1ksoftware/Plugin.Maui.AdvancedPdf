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
/// Windows part of <see cref="PdfPrinter"/>: the file opened by the PDF app of the system (Edge by default), which prints
/// it with the print dialog of Windows.
/// </summary>
public static partial class PdfPrinter
{
	/// <summary>
	/// Opens a file in the PDF app of the system, from which the user prints it.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="jobName">Not used: the app names the job.</param>
	/// <returns><see langword="true"/> when the file was opened.</returns>
	private static async Task<bool> PrintPlatformAsync(string path, string jobName)
	{
		try
		{
			return await Launcher.Default.OpenAsync(new OpenFileRequest(jobName, new ReadOnlyFile(path, "application/pdf")));
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return false;
		}
	}
}
