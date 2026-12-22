// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignResult.cs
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
/// How a signature went (<see cref="PdfSigner"/>).
/// </summary>
public sealed class PdfSignResult
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PdfSignResult"/> class.
	/// </summary>
	/// <param name="error">Why the document was not signed, or <see cref="PdfSignError.None"/>.</param>
	/// <param name="target">Where the signature went.</param>
	/// <param name="exception">The error behind <see cref="PdfSignError.Failed"/>.</param>
	internal PdfSignResult(PdfSignError error, PdfSignatureTarget? target = null, Exception? exception = null)
	{
		this.Error = error;
		this.Target = target;
		this.Targets = target == null ? [] : [target];
		this.Exception = exception;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfSignResult"/> class for a document signed in one or more places.
	/// </summary>
	/// <param name="targets">Where the signature went, at least one place.</param>
	/// <param name="fingerprint">The fingerprint of the document before the signature.</param>
	internal PdfSignResult(IReadOnlyList<PdfSignatureTarget> targets, string fingerprint)
	{
		this.Error = PdfSignError.None;
		this.Target = targets[0];
		this.Targets = targets;
		this.DocumentFingerprint = fingerprint;
	}

	/// <summary>
	/// Gets a value indicating whether the document was signed and written.
	/// </summary>
	public bool Succeeded => this.Error == PdfSignError.None;

	/// <summary>
	/// Gets why the document was not signed, or <see cref="PdfSignError.None"/>.
	/// </summary>
	public PdfSignError Error { get; }

	/// <summary>
	/// Gets where the signature went, when signed.
	/// </summary>
	public PdfSignatureTarget? Target { get; }

	/// <summary>
	/// Gets every place the signature went (several with <see cref="IPdfMultiSignaturePlacement"/>, e.g. every signature
	/// field), in order; empty when not signed.
	/// </summary>
	public IReadOnlyList<PdfSignatureTarget> Targets { get; }

	/// <summary>
	/// Gets the fingerprint of the document before the signature (the first 64 bits of its SHA-256, e.g.
	/// <c>3F2A-9C01-77B4-E5D2</c>), the <c>{1}</c> of the texts of the signature; <see langword="null"/> when not signed.
	/// The app can keep it with the record of the signature: anyone with the document that was signed can compute it again.
	/// </summary>
	public string? DocumentFingerprint { get; }

	/// <summary>
	/// Gets the error behind <see cref="PdfSignError.Failed"/> (and the details of the others, when there are), for the
	/// log of the app.
	/// </summary>
	public Exception? Exception { get; }
}

/// <summary>
/// Why a document was not signed (<see cref="PdfSignResult"/>).
/// </summary>
public enum PdfSignError
{
	/// <summary>
	/// Signed.
	/// </summary>
	None,

	/// <summary>
	/// The file is not a PDF document, or it is damaged.
	/// </summary>
	Unreadable,

	/// <summary>
	/// The document is protected and no password was given.
	/// </summary>
	PasswordRequired,

	/// <summary>
	/// The password is wrong.
	/// </summary>
	WrongPassword,

	/// <summary>
	/// The document is protected against changes: it needs the password of the owner, not the one to open it.
	/// </summary>
	OwnerPasswordRequired,

	/// <summary>
	/// The document has a digital signature, which a change would make invalid
	/// (<see cref="PdfSignRequest.AllowInvalidatingDigitalSignatures"/>).
	/// </summary>
	DigitallySigned,

	/// <summary>
	/// The placement found no place (e.g. no empty signature field), or gave an area off the page.
	/// </summary>
	NoPlace,

	/// <summary>
	/// The area is too small for the signature and its texts.
	/// </summary>
	AreaTooSmall,

	/// <summary>
	/// A font of the texts is not available (<see cref="AdvancedPdfOptions.AddFont"/>).
	/// </summary>
	FontMissing,

	/// <summary>
	/// The picture of the signature is not a PNG or a JPEG that can be read.
	/// </summary>
	InvalidImage,

	/// <summary>
	/// Another error (see <see cref="PdfSignResult.Exception"/>), e.g. writing the file.
	/// </summary>
	Failed,

	/// <summary>
	/// The area covers a signature already on the page (<see cref="PdfSignatureDocument.GetSignedAreas"/>): a new
	/// signature would be drawn over it. <see cref="PdfSignRequest.OnOverlap"/> allows it, or replaces the earlier signature.
	/// </summary>
	Overlaps,
}
