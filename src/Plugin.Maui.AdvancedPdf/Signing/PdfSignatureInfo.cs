// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureInfo.cs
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

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// A signature made by this library in a document, as recorded in its page (<c>/PieceInfo</c>): where it is, when and
/// by whom it was made. Read with <see cref="PdfSigner.GetSignaturesAsync"/> or
/// <see cref="PdfSignatureDocument.GetSignatures"/>; removed with <see cref="PdfSigner.RemoveSignaturesAsync"/> or
/// replaced with <see cref="ExistingSignaturesPlacement"/>.
/// </summary>
/// <param name="Id">The identifier of the signature in the document.</param>
/// <param name="Page">The page, from 1.</param>
/// <param name="Area">The area, in points on the page as seen.</param>
public sealed record PdfSignatureInfo(string Id, int Page, Rect Area)
{
	/// <summary>
	/// Gets when the document was signed (<see cref="PdfSignRequest.SignedAt"/>), or <see langword="null"/> when the app
	/// did not ask to record it (<see cref="PdfSignRequest.RecordSignedAt"/>).
	/// </summary>
	public DateTimeOffset? SignedAt { get; init; }

	/// <summary>
	/// Gets the name of the signer given by the app (<see cref="PdfSignRequest.SignerName"/>), or <see langword="null"/>
	/// when it gave none.
	/// </summary>
	public string? SignerName { get; init; }

	/// <summary>
	/// Gets the reason of the signature given by the app (<see cref="PdfSignRequest.Reason"/>), or <see langword="null"/>.
	/// </summary>
	public string? Reason { get; init; }

	/// <summary>
	/// Gets where the document was signed, as given by the app (<see cref="PdfSignRequest.Location"/>), or
	/// <see langword="null"/>.
	/// </summary>
	public string? Location { get; init; }

	/// <summary>
	/// Gets the full name of the signature field signed, or <see langword="null"/> when the signature was not in a field.
	/// </summary>
	public string? FieldName { get; init; }

	/// <summary>
	/// Gets the fingerprint of the document before this signature (<see cref="PdfSignResult.DocumentFingerprint"/>).
	/// </summary>
	public string? DocumentFingerprint { get; init; }
}

/// <summary>
/// What happens when the area of a new signature covers a signature already on the page
/// (<see cref="PdfSignRequest.OnOverlap"/>).
/// </summary>
public enum PdfSignatureOverlap
{
	/// <summary>
	/// The signature is not made: <see cref="PdfSignError.Overlaps"/> (default; <see cref="FallbackPlacement"/> tries its
	/// next placement).
	/// </summary>
	Refuse,

	/// <summary>
	/// The new signature is drawn over the earlier one.
	/// </summary>
	Allow,

	/// <summary>
	/// The earlier signatures of this library under the area are removed, and the new one takes their place (a signature
	/// done again). A field with a digital signature is never removed: it is refused.
	/// </summary>
	Replace,
}
