// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignRequest.cs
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
/// What to sign with and how (<see cref="PdfSigner"/>): the signature, where it goes, how it looks, the protection of the
/// signed document.
/// </summary>
/// <param name="ink">The signature.</param>
/// <param name="placement">Where the signature goes.</param>
public sealed class PdfSignRequest(PdfSignatureInk ink, IPdfSignaturePlacement placement)
{
	/// <summary>
	/// Gets the signature.
	/// </summary>
	public PdfSignatureInk Ink { get; } = ink ?? throw new ArgumentNullException(nameof(ink));

	/// <summary>
	/// Gets where the signature goes.
	/// </summary>
	public IPdfSignaturePlacement Placement { get; } = placement ?? throw new ArgumentNullException(nameof(placement));

	/// <summary>
	/// Gets or sets how the signature looks (default: the signature alone, filling its area).
	/// </summary>
	public PdfSignatureAppearance Appearance { get; set; } = new();

	/// <summary>
	/// Gets or sets the protection of the signed document (default <see cref="PdfOutputSecurity.Unchanged"/>).
	/// </summary>
	public PdfOutputSecurity Security { get; set; } = PdfOutputSecurity.Unchanged;

	/// <summary>
	/// Gets or sets the password of the owner of a protected document (a document is changed only with it); <see langword="null"/>
	/// for a document without protection.
	/// </summary>
	public string? Password { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether a document with a digital signature is signed anyway (default
	/// <see langword="false"/>: <see cref="PdfSignError.DigitallySigned"/>). The document is written again as a whole, so
	/// its digital signatures stop being valid.
	/// </summary>
	public bool AllowInvalidatingDigitalSignatures { get; set; }

	/// <summary>
	/// Gets or sets what happens when the area covers a signature already on the page: refused
	/// (<see cref="PdfSignError.Overlaps"/>, default), so signing a signed document again never covers an earlier signature;
	/// allowed; or the earlier signature replaced.
	/// </summary>
	public PdfSignatureOverlap OnOverlap { get; set; }

	/// <summary>
	/// Gets or sets the name of the signer, recorded with the signature (<see cref="PdfSignatureInfo.SignerName"/>) and the
	/// <c>{2}</c> of the texts of the signature; <see langword="null"/> (default) for none: nothing is recorded.
	/// </summary>
	/// <remarks>
	/// The details of the signer are optional and recorded only when the app gives them: <see cref="SignerName"/>,
	/// <see cref="Reason"/>, <see cref="Location"/> and the time (<see cref="RecordSignedAt"/>). Whether they are also
	/// written on the page is up to the texts of <see cref="Appearance"/>. Every signature records only its identifier, its
	/// area and the fingerprint of the document, which the library needs to avoid, replace and remove signatures.
	/// </remarks>
	public string? SignerName { get; set; }

	/// <summary>
	/// Gets or sets the reason of the signature (e.g. "Approval"), recorded with it; <see langword="null"/> (default) for
	/// none: nothing is recorded.
	/// </summary>
	public string? Reason { get; set; }

	/// <summary>
	/// Gets or sets where the document is signed (e.g. a city), recorded with the signature; <see langword="null"/>
	/// (default) for none: nothing is recorded.
	/// </summary>
	public string? Location { get; set; }

	/// <summary>
	/// Gets or sets the time of the signature, for the texts (<see cref="PdfSignatureText"/>) and the record when
	/// <see cref="RecordSignedAt"/>; <see langword="null"/> (default) for now.
	/// </summary>
	public DateTimeOffset? SignedAt { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the time of the signature is recorded with it
	/// (<see cref="PdfSignatureInfo.SignedAt"/>); not by default. The texts of the signature show it anyway when they
	/// use <c>{0}</c>.
	/// </summary>
	public bool RecordSignedAt { get; set; }
}
