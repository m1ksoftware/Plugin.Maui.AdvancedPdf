// --------------------------------------------------------------------------------------------------------------------
// File:        PdfRenderWorker.cs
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

using Android.Graphics;
using Color = Android.Graphics.Color;

namespace Plugin.Maui.AdvancedPdf.Platforms.Android;

/// <summary>
/// Android: a bitmap to draw.
/// </summary>
/// <param name="Key">What it shows.</param>
/// <param name="Width">The width, in pixels.</param>
/// <param name="Height">The height, in pixels.</param>
/// <param name="Scale">The pixels for one point of the page.</param>
/// <param name="Left">The left side of the bitmap in the scaled page, in pixels.</param>
/// <param name="Top">The top side of the bitmap in the scaled page, in pixels.</param>
internal readonly record struct PdfRenderJob(PdfBitmapKey Key, int Width, int Height, double Scale, double Left, double Top);

/// <summary>
/// Android: draws the bitmaps of a document on a thread of its own, one at a time (the engine is not thread safe), the
/// first of the list asked last: the view gives the bitmaps it misses, in order of importance, at every change, so the
/// bitmaps no longer needed (pages scrolled away) are not drawn.
/// </summary>
/// <param name="document">The document.</param>
/// <param name="pageColor">The color under the pages (the engine draws on transparent pixels).</param>
/// <param name="done">Called on a background thread with each bitmap drawn (the receiver takes it).</param>
internal sealed class PdfRenderWorker(AndroidPdfDocument document, Color pageColor, Action<PdfRenderJob, Bitmap> done) : IDisposable
{
	/// <summary>
	/// The lock of the list.
	/// </summary>
	private readonly object gate = new();

	/// <summary>
	/// The bitmaps to draw, the most important first.
	/// </summary>
	private List<PdfRenderJob> pending = [];

	/// <summary>
	/// Whether the thread is drawing.
	/// </summary>
	private bool running;

	/// <summary>
	/// Whether the worker is stopped.
	/// </summary>
	private bool stopped;

	/// <summary>
	/// Replaces the bitmaps to draw.
	/// </summary>
	/// <param name="jobs">The bitmaps, the most important first.</param>
	public void Request(List<PdfRenderJob> jobs)
	{
		lock (this.gate)
		{
			if (this.stopped)
			{
				return;
			}

			this.pending = jobs;
			if (this.running || jobs.Count == 0)
			{
				return;
			}

			this.running = true;
		}

		_ = Task.Factory.StartNew(this.Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
	}

	/// <summary>
	/// Stops drawing (the bitmap in progress is finished and dropped).
	/// </summary>
	public void Dispose()
	{
		lock (this.gate)
		{
			this.stopped = true;
			this.pending = [];
		}
	}

	/// <summary>
	/// Draws the bitmaps until none is left.
	/// </summary>
	private void Run()
	{
		bool idle = false;
		try
		{
			while (true)
			{
				PdfRenderJob job;
				lock (this.gate)
				{
					if (this.stopped || this.pending.Count == 0)
					{
						// Under the same lock as the check: a request after it starts a new thread
						this.running = false;
						idle = true;
						return;
					}

					job = this.pending[0];
					this.pending.RemoveAt(0);
				}

				Bitmap? bitmap = null;
				try
				{
					bitmap = Bitmap.CreateBitmap(job.Width, job.Height, Bitmap.Config.Argb8888!)!;
					bitmap.EraseColor(pageColor);
					if (!document.Render(job.Key.Page, bitmap, job.Scale, job.Left, job.Top) || this.IsStopped())
					{
						bitmap.Recycle();
						bitmap.Dispose();
						continue;
					}

					done(job, bitmap);
				}
				catch (Exception exception) when (exception is not OutOfMemoryException)
				{
					// Too large for the memory left, a page the engine cannot draw, a view gone: this bitmap is
					// dropped and the others are drawn
					bitmap?.Recycle();
					bitmap?.Dispose();
				}
			}
		}
		finally
		{
			// An error out of the loop: a new request starts the thread again
			if (!idle)
			{
				lock (this.gate)
				{
					this.running = false;
				}
			}
		}
	}

	/// <summary>
	/// Tells whether the worker is stopped.
	/// </summary>
	/// <returns><see langword="true"/> when stopped.</returns>
	private bool IsStopped()
	{
		lock (this.gate)
		{
			return this.stopped;
		}
	}
}
