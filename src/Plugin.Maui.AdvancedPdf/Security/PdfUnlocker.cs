// --------------------------------------------------------------------------------------------------------------------
// File:        PdfUnlocker.cs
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
/// The outcome of <see cref="PdfUnlocker.CopyUnlocked"/>.
/// </summary>
public enum PdfUnlockStatus
{
	/// <summary>
	/// The unprotected copy was written.
	/// </summary>
	Unlocked,

	/// <summary>
	/// The document needs a password, and none was given.
	/// </summary>
	PasswordRequired,

	/// <summary>
	/// The password given is neither the user nor the owner password.
	/// </summary>
	WrongPassword,

	/// <summary>
	/// The file cannot be read (damaged, not a PDF, or an encryption that is not supported).
	/// </summary>
	Unreadable,
}

/// <summary>
/// The outcome of <see cref="PdfUnlocker.CopyUnlocked"/>.
/// </summary>
/// <param name="Status">What happened.</param>
/// <param name="PageCount">The pages of the copy, 0 when nothing was written.</param>
public readonly record struct PdfUnlockResult(PdfUnlockStatus Status, int PageCount);

/// <summary>
/// Makes an unprotected copy of a password protected document, for the PDF engines that cannot open it with its password
/// (Android before 15 without the SDK extension 13). The copy has the same pages; the
/// outline, the forms and the links to other pages of the document are not copied (they are read from the original).
/// </summary>
/// <remarks>
/// The document is opened for reading with the password (the user or the owner one: RC4 40 and 128 bit, AES 128 and 256
/// bit) and its pages are copied in a new document without encryption. The empty password is tried first, so the
/// documents protected only by an owner password (permissions) open without asking. The work is done by an engine
/// (<see cref="IPdfUnlockEngine"/>): PdfPig by default, FreePDF as the alternative.
/// </remarks>
public static class PdfUnlocker
{
	/// <summary>
	/// Gets or sets the engine that makes the copies.
	/// </summary>
	internal static IPdfUnlockEngine Engine { get; set; } = new PdfPigUnlockEngine();

	/// <summary>
	/// Writes an unprotected copy of a document.
	/// </summary>
	/// <param name="source">The document (readable and seekable; left open).</param>
	/// <param name="password">The password, or <see langword="null"/> to try only the empty one.</param>
	/// <param name="target">Where the copy is written (left open).</param>
	/// <returns>The outcome and the pages of the copy.</returns>
	public static PdfUnlockResult CopyUnlocked(Stream source, string? password, Stream target)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);
		return Engine.CopyUnlocked(source, password, target);
	}
}
