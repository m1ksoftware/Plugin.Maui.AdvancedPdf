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

using Foundation;
using UIKit;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// iOS part of <see cref="PdfPrinter"/>: <c>UIPrintInteractionController</c> with the file.
/// </summary>
public static partial class PdfPrinter
{
	/// <summary>
	/// Shows the print dialog of the system for a file.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="jobName">The name of the job.</param>
	/// <returns><see langword="true"/> when the job was sent.</returns>
	private static Task<bool> PrintPlatformAsync(string path, string jobName)
	{
		NSUrl url = NSUrl.FromFilename(path);
		if (!UIPrintInteractionController.CanPrint(url))
		{
			return Task.FromResult(false);
		}

		UIPrintInfo info = UIPrintInfo.PrintInfo;
		info.JobName = jobName;
		info.OutputType = UIPrintInfoOutputType.General;

		UIPrintInteractionController controller = UIPrintInteractionController.SharedPrintController;
		controller.PrintInfo = info;
		controller.PrintingItem = url;
		var completion = new TaskCompletionSource<bool>();
		if (!controller.Present(true, (_, completed, error) => completion.TrySetResult(completed && error == null)))
		{
			// Not shown (another print dialog is open): the handler would never be called
			return Task.FromResult(false);
		}

		return completion.Task;
	}
}
