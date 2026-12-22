// --------------------------------------------------------------------------------------------------------------------
// File:        PdfOpenFlow.cs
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

namespace Plugin.Maui.AdvancedPdf.Security;

/// <summary>
/// The outcome of one attempt to open a document.
/// </summary>
internal enum PdfOpenStatus
{
	/// <summary>
	/// The document is open.
	/// </summary>
	Opened,

	/// <summary>
	/// The document needs a password (none was given).
	/// </summary>
	NeedsPassword,

	/// <summary>
	/// The password given is wrong.
	/// </summary>
	WrongPassword,

	/// <summary>
	/// The file does not exist or cannot be opened.
	/// </summary>
	FileNotFound,

	/// <summary>
	/// The file is not a PDF document, or it is damaged.
	/// </summary>
	Unreadable,

	/// <summary>
	/// The password was asked and not given.
	/// </summary>
	PasswordNotGiven,

	/// <summary>
	/// The protected file is too large, or too slow, to be unlocked by the library.
	/// </summary>
	TooLarge,
}

/// <summary>
/// One attempt to open a document, or the outcome of <see cref="PdfOpenFlow.OpenAsync{T}"/>.
/// </summary>
/// <typeparam name="T">The document of the engine.</typeparam>
/// <param name="Status">What happened.</param>
/// <param name="Document">The document, when <see cref="PdfOpenStatus.Opened"/>.</param>
/// <param name="Exception">The exception of the engine, when there is one.</param>
internal readonly record struct PdfOpenResult<T>(PdfOpenStatus Status, T? Document = default, Exception? Exception = null)
	where T : class;

/// <summary>
/// Opens a document asking its password when it needs one, the same on every platform:
/// first without a password (documents protected only by an owner password open so), then with the passwords of the
/// app, asked again after a wrong one, until the app gives none.
/// </summary>
internal static class PdfOpenFlow
{
	/// <summary>
	/// Opens a document.
	/// </summary>
	/// <typeparam name="T">The document of the engine.</typeparam>
	/// <param name="open">Opens the document with a password (<see langword="null"/>: without), off the main thread when it
	/// is slow.</param>
	/// <param name="askPassword">Asks the password: the attempt (from 1) and whether the previous one was wrong; the
	/// password, or <see langword="null"/> when the app gives none.</param>
	/// <param name="cancellationToken">Stops between the attempts (a new document, the view closed).</param>
	/// <returns>The outcome: opened, or why not (<see cref="PdfOpenStatus.PasswordNotGiven"/> when the app gave no
	/// password).</returns>
	public static async Task<PdfOpenResult<T>> OpenAsync<T>(
		Func<string?, CancellationToken, Task<PdfOpenResult<T>>> open,
		Func<int, bool, Task<string?>> askPassword,
		CancellationToken cancellationToken)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(open);
		ArgumentNullException.ThrowIfNull(askPassword);

		PdfOpenResult<T> result = await open(null, cancellationToken).ConfigureAwait(false);
		int attempt = 0;
		while (result.Status is PdfOpenStatus.NeedsPassword or PdfOpenStatus.WrongPassword)
		{
			cancellationToken.ThrowIfCancellationRequested();
			attempt++;
			string? password = await askPassword(attempt, result.Status == PdfOpenStatus.WrongPassword).ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();
			if (password == null)
			{
				return new(PdfOpenStatus.PasswordNotGiven);
			}

			result = await open(password, cancellationToken).ConfigureAwait(false);
			if (result.Status == PdfOpenStatus.NeedsPassword)
			{
				// An engine that does not tell a wrong password from a missing one
				result = result with { Status = PdfOpenStatus.WrongPassword };
			}
		}

		return result;
	}
}
