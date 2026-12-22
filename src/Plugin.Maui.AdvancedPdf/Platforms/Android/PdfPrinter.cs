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

using Android.OS;
using Android.Print;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// Android part of <see cref="PdfPrinter"/>: <c>PrintManager</c> with an adapter that gives the file as it is.
/// </summary>
public static partial class PdfPrinter
{
	/// <summary>
	/// Shows the print dialog of the system for a file.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="jobName">The name of the job.</param>
	/// <returns><see langword="true"/> when the dialog was shown.</returns>
	private static Task<bool> PrintPlatformAsync(string path, string jobName)
	{
		if (Platform.CurrentActivity is not { } activity || activity.GetSystemService(global::Android.Content.Context.PrintService) is not PrintManager manager)
		{
			return Task.FromResult(false);
		}

		try
		{
			manager.Print(jobName, new FileAdapter(path, jobName), new PrintAttributes.Builder().Build());
			return Task.FromResult(true);
		}
		catch (Exception exception) when (exception is Java.Lang.IllegalStateException or Java.Lang.IllegalArgumentException)
		{
			// The activity is finishing, or the system cannot print now
			return Task.FromResult(false);
		}
	}

	/// <summary>
	/// Gives a PDF file to the print system as it is: the system lays its pages out.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="name">The name of the document.</param>
	private sealed class FileAdapter(string path, string name) : PrintDocumentAdapter
	{
		/// <summary>
		/// Tells the system the kind of document; the pages are counted by the system.
		/// </summary>
		/// <param name="oldAttributes">The previous attributes.</param>
		/// <param name="newAttributes">The new attributes.</param>
		/// <param name="cancellationSignal">The cancellation.</param>
		/// <param name="callback">The answer.</param>
		/// <param name="extras">Not used.</param>
		public override void OnLayout(PrintAttributes? oldAttributes, PrintAttributes? newAttributes, CancellationSignal? cancellationSignal, LayoutResultCallback? callback, Bundle? extras)
		{
			if (cancellationSignal?.IsCanceled == true)
			{
				callback?.OnLayoutCancelled();
				return;
			}

			PrintDocumentInfo info = new PrintDocumentInfo.Builder(name)
				.SetContentType(PrintContentType.Document)!
				.SetPageCount(PrintDocumentInfo.PageCountUnknown)!
				.Build()!;
			callback?.OnLayoutFinished(info, !Equals(oldAttributes, newAttributes));
		}

		/// <summary>
		/// Copies the file to the destination of the system, off the main thread.
		/// </summary>
		/// <param name="pages">The pages asked (the whole file is given).</param>
		/// <param name="destination">The destination.</param>
		/// <param name="cancellationSignal">The cancellation.</param>
		/// <param name="callback">The answer.</param>
		public override void OnWrite(PageRange[]? pages, ParcelFileDescriptor? destination, CancellationSignal? cancellationSignal, WriteResultCallback? callback)
		{
			if (destination == null)
			{
				callback?.OnWriteFailed((string?)null);
				return;
			}

			// Called on the main thread: the file is copied on another one (the callbacks accept any thread)
			_ = Task.Run(() =>
			{
				try
				{
					using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
					using var output = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(destination.Fd, ownsHandle: false), FileAccess.Write);
					byte[] buffer = new byte[81920];
					int read;
					while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
					{
						if (cancellationSignal?.IsCanceled == true)
						{
							callback?.OnWriteCancelled();
							return;
						}

						output.Write(buffer, 0, read);
					}

					callback?.OnWriteFinished([PageRange.AllPages!]);
				}
				catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
				{
					callback?.OnWriteFailed(exception.Message);
				}
			});
		}
	}
}
