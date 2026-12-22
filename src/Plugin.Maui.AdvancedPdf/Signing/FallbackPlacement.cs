// --------------------------------------------------------------------------------------------------------------------
// File:        FallbackPlacement.cs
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
/// Tries placements in order and uses the first one that finds a place: e.g. the signature field of the document, or a
/// new page when the document has none. A place that covers a signature already on the page counts as none, so signing a
/// signed document again moves on (e.g. to a new page) instead of covering the earlier signature.
/// </summary>
public sealed class FallbackPlacement : IPdfMultiSignaturePlacement
{
	/// <summary>
	/// The placements, in order.
	/// </summary>
	private readonly IPdfSignaturePlacement[] placements;

	/// <summary>
	/// Initializes a new instance of the <see cref="FallbackPlacement"/> class.
	/// </summary>
	/// <param name="placements">The placements, in order.</param>
	/// <exception cref="ArgumentException">There is no placement.</exception>
	public FallbackPlacement(params IPdfSignaturePlacement[] placements)
	{
		ArgumentNullException.ThrowIfNull(placements);
		if (placements.Length == 0 || placements.Any(p => p == null))
		{
			throw new ArgumentException("At least one placement, none missing, is needed.", nameof(placements));
		}

		this.placements = [.. placements];
	}

	/// <summary>
	/// Gives the area of the first placement that finds one.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area, or <see langword="null"/> when no placement finds one.</returns>
	public PdfSignatureTarget? Place(PdfSignatureDocument document)
	{
		foreach (IPdfSignaturePlacement placement in this.placements)
		{
			// A place already signed counts as none: the next placement is tried
			if (placement.Place(document) is PdfSignatureTarget target && !document.IsAreaSigned(target.Page, target.Area))
			{
				return target;
			}
		}

		return null;
	}

	/// <summary>
	/// Gives the areas of the first placement that finds any: all of them for a placement of several areas
	/// (<see cref="IPdfMultiSignaturePlacement"/>), otherwise the one of <see cref="IPdfSignaturePlacement.Place"/>.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The areas; none when no placement finds a place.</returns>
	public IReadOnlyList<PdfSignatureTarget> PlaceAll(PdfSignatureDocument document)
	{
		foreach (IPdfSignaturePlacement placement in this.placements)
		{
			if (placement is IPdfMultiSignaturePlacement multiple)
			{
				IReadOnlyList<PdfSignatureTarget> targets = multiple.PlaceAll(document);
				if (targets.Count > 0 && !targets.Any(t => document.IsAreaSigned(t.Page, t.Area)))
				{
					return targets;
				}
			}
			else if (placement.Place(document) is PdfSignatureTarget target && !document.IsAreaSigned(target.Page, target.Area))
			{
				return [target];
			}
		}

		return [];
	}
}
