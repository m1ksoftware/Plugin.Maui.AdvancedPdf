// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentLease.cs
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

namespace Plugin.Maui.AdvancedPdf.Handlers;

/// <summary>
/// A document of an engine used by work on background threads (search, outline, thumbnails): closed by the view at
/// once, it is disposed only when the last work in progress ends, never under it.
/// </summary>
/// <typeparam name="T">The document.</typeparam>
/// <param name="document">The document.</param>
internal sealed class PdfDocumentLease<T>(T document)
	where T : class, IDisposable
{
	/// <summary>
	/// The lock of the counts.
	/// </summary>
	private readonly object gate = new();

	/// <summary>
	/// The works using the document now.
	/// </summary>
	private int users;

	/// <summary>
	/// Whether the view closed the document.
	/// </summary>
	private bool closed;

	/// <summary>
	/// Gets the document; use it only between <see cref="TryAcquire"/> and <see cref="Release"/>.
	/// </summary>
	public T Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

	/// <summary>
	/// Starts a work on the document.
	/// </summary>
	/// <returns><see langword="false"/> when the document is closed: the work does not start.</returns>
	public bool TryAcquire()
	{
		lock (this.gate)
		{
			if (this.closed)
			{
				return false;
			}

			this.users++;
			return true;
		}
	}

	/// <summary>
	/// Ends a work started with <see cref="TryAcquire"/>: the last one after the closing disposes the document.
	/// </summary>
	public void Release()
	{
		bool dispose;
		lock (this.gate)
		{
			this.users = Math.Max(0, this.users - 1);
			dispose = this.closed && this.users == 0;
		}

		if (dispose)
		{
			this.Document.Dispose();
		}
	}

	/// <summary>
	/// Closes the document: disposed now, or by the last work in progress.
	/// </summary>
	public void Close()
	{
		bool dispose;
		lock (this.gate)
		{
			if (this.closed)
			{
				return;
			}

			this.closed = true;
			dispose = this.users == 0;
		}

		if (dispose)
		{
			this.Document.Dispose();
		}
	}
}
