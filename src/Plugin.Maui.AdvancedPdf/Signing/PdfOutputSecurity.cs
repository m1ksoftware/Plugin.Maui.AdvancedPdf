// --------------------------------------------------------------------------------------------------------------------
// File:        PdfOutputSecurity.cs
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

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// What happens to the protection of a signed document: kept as it was (default), removed, or a new one with passwords
/// and permissions.
/// </summary>
/// <remarks>
/// A password of the owner with permissions asks the readers not to change the document, but any tool can ignore it:
/// it does not prove that the document was not changed after the signature (a digital signature does).
/// </remarks>
public sealed class PdfOutputSecurity
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PdfOutputSecurity"/> class.
	/// </summary>
	/// <param name="mode">What happens to the protection.</param>
	/// <param name="ownerPassword">The password of the owner.</param>
	/// <param name="userPassword">The password to open the document.</param>
	/// <param name="permissions">What the readers may do.</param>
	/// <param name="encryption">The encryption.</param>
	private PdfOutputSecurity(PdfOutputSecurityMode mode, string? ownerPassword, string? userPassword, PdfPermissions permissions, PdfEncryption encryption)
	{
		this.Mode = mode;
		this.OwnerPassword = ownerPassword;
		this.UserPassword = userPassword;
		this.Permissions = permissions;
		this.Encryption = encryption;
	}

	/// <summary>
	/// Gets the protection of the document kept as it was: none for a document without, the same passwords and
	/// permissions for a protected one (opened with the password of the owner).
	/// </summary>
	public static PdfOutputSecurity Unchanged { get; } = new(PdfOutputSecurityMode.Unchanged, null, null, PdfPermissions.All, PdfEncryption.Aes256);

	/// <summary>
	/// Gets no protection: the signed document opens and changes without passwords.
	/// </summary>
	public static PdfOutputSecurity Unprotected { get; } = new(PdfOutputSecurityMode.Unprotected, null, null, PdfPermissions.All, PdfEncryption.Aes256);

	/// <summary>
	/// Gets what happens to the protection.
	/// </summary>
	public PdfOutputSecurityMode Mode { get; }

	/// <summary>
	/// Gets the password of the owner, for <see cref="PdfOutputSecurityMode.Protected"/>.
	/// </summary>
	public string? OwnerPassword { get; }

	/// <summary>
	/// Gets the password to open the document, or <see langword="null"/> when it opens without one.
	/// </summary>
	public string? UserPassword { get; }

	/// <summary>
	/// Gets what the readers may do without the password of the owner.
	/// </summary>
	public PdfPermissions Permissions { get; }

	/// <summary>
	/// Gets the encryption.
	/// </summary>
	public PdfEncryption Encryption { get; }

	/// <summary>
	/// Creates a new protection.
	/// </summary>
	/// <param name="ownerPassword">The password of the owner, who may do everything.</param>
	/// <param name="permissions">What the readers may do without it (e.g. <see cref="PdfPermissions.Print"/>).</param>
	/// <param name="userPassword">The password to open the document; <see langword="null"/> (default) to open it without one.</param>
	/// <param name="encryption">The encryption (default <see cref="PdfEncryption.Aes256"/>).</param>
	/// <returns>The protection.</returns>
	/// <exception cref="ArgumentException">
	/// The password of the owner is empty, or the same as the one to open the document (which would give every permission).
	/// </exception>
	public static PdfOutputSecurity Protect(string ownerPassword, PdfPermissions permissions, string? userPassword = null, PdfEncryption encryption = PdfEncryption.Aes256)
	{
		ArgumentException.ThrowIfNullOrEmpty(ownerPassword);
		if (string.Equals(ownerPassword, userPassword, StringComparison.Ordinal))
		{
			throw new ArgumentException("The password of the owner must differ from the one to open the document.", nameof(userPassword));
		}

		return new(PdfOutputSecurityMode.Protected, ownerPassword, string.IsNullOrEmpty(userPassword) ? null : userPassword, permissions, encryption);
	}
}

/// <summary>
/// What happens to the protection of a signed document (<see cref="PdfOutputSecurity"/>).
/// </summary>
public enum PdfOutputSecurityMode
{
	/// <summary>
	/// Kept as it was.
	/// </summary>
	Unchanged,

	/// <summary>
	/// Removed.
	/// </summary>
	Unprotected,

	/// <summary>
	/// A new protection, with passwords and permissions.
	/// </summary>
	Protected,
}

/// <summary>
/// What the readers of a protected document may do without the password of the owner (<see cref="PdfOutputSecurity"/>).
/// </summary>
[Flags]
public enum PdfPermissions
{
	/// <summary>
	/// Nothing but reading.
	/// </summary>
	None = 0,

	/// <summary>
	/// Print (at low quality, without <see cref="PrintHighQuality"/>).
	/// </summary>
	Print = 1,

	/// <summary>
	/// Print at full quality (with <see cref="Print"/>).
	/// </summary>
	PrintHighQuality = 2,

	/// <summary>
	/// Change the content.
	/// </summary>
	Modify = 4,

	/// <summary>
	/// Copy the text and the pictures.
	/// </summary>
	CopyContent = 8,

	/// <summary>
	/// Add or change annotations (comments) and fill the form.
	/// </summary>
	Annotate = 16,

	/// <summary>
	/// Fill the form.
	/// </summary>
	FillForms = 32,

	/// <summary>
	/// Insert, rotate or delete pages, and change the outline.
	/// </summary>
	Assemble = 64,

	/// <summary>
	/// Everything.
	/// </summary>
	All = Print | PrintHighQuality | Modify | CopyContent | Annotate | FillForms | Assemble,
}

/// <summary>
/// The encryption of a protected document (<see cref="PdfOutputSecurity"/>).
/// </summary>
public enum PdfEncryption
{
	/// <summary>
	/// AES with 256 bits keys (PDF 2.0): the strongest, read by the current readers (PDFKit, PdfRenderer, Acrobat).
	/// </summary>
	Aes256,

	/// <summary>
	/// AES with 128 bits keys (PDF 1.6), for older readers.
	/// </summary>
	Aes128,
}
