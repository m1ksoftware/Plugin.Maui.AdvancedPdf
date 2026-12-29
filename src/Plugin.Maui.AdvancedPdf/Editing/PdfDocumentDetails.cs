// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentDetails.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-29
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

using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// What a document says of itself, and the fields of its form (<see cref="PdfEditor.ReadAsync"/>).
/// </summary>
/// <param name="Error">Why the document was not read; <see cref="PdfEditError.None"/> when it was.</param>
/// <param name="Exception">The exception, when there was one.</param>
public sealed record PdfDocumentDetails(PdfEditError Error, Exception? Exception = null)
{
	/// <summary>
	/// Gets a value indicating whether the document was read.
	/// </summary>
	public bool Succeeded => this.Error == PdfEditError.None;

	/// <summary>
	/// Gets the number of pages.
	/// </summary>
	public int PageCount => this.PageSizes.Count;

	/// <summary>
	/// Gets the size of each page as it is seen, in points: its visible part (the crop box), after its rotation.
	/// </summary>
	public IReadOnlyList<Size> PageSizes { get; init; } = [];

	/// <summary>
	/// Gets the title, the author and the other data; <see langword="null"/> for the ones the document does not have.
	/// </summary>
	public PdfDocumentMetadata Metadata { get; init; } = new();

	/// <summary>
	/// Gets a value indicating whether the document is protected by a password: to open it or only to change it.
	/// </summary>
	public bool IsProtected { get; init; }

	/// <summary>
	/// Gets a value indicating whether the document can be edited with the password given: it is not protected, or the
	/// password is the one of the owner.
	/// </summary>
	public bool CanEdit { get; init; }

	/// <summary>
	/// Gets what the readers may do without the password of the owner.
	/// </summary>
	public PdfPermissions Permissions { get; init; } = PdfPermissions.All;

	/// <summary>
	/// Gets a value indicating whether the document has a digital signature, which an edit makes not valid
	/// (<see cref="PdfEditOptions.AllowInvalidatingDigitalSignatures"/>).
	/// </summary>
	public bool IsDigitallySigned { get; init; }

	/// <summary>
	/// Gets the fields of the form, in its order; none without a form.
	/// </summary>
	public IReadOnlyList<PdfFormFieldInfo> Fields { get; init; } = [];

	/// <summary>
	/// Finds the field at a point of a page, e.g. the one the user touched (<see cref="PdfView.PageTapped"/>).
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="position">The point, in points on the page as seen.</param>
	/// <param name="tolerance">How far from the field the point can be, in points: a finger is not precise.</param>
	/// <returns>The field and its place, the nearest one; <see langword="null"/> when there is none.</returns>
	public PdfFormFieldHit? FieldAt(int page, Point position, double tolerance = 6)
	{
		PdfFormFieldHit? nearest = null;
		double shortest = double.MaxValue;
		foreach (PdfFormFieldInfo field in this.Fields)
		{
			foreach (PdfFormFieldPlace place in field.Places)
			{
				Rect area = place.Area;
				if (place.Page != page || !place.IsVisible || area.Width <= 0 || area.Height <= 0)
				{
					continue;
				}

				double x = Math.Max(0, Math.Max(area.Left - position.X, position.X - area.Right));
				double y = Math.Max(0, Math.Max(area.Top - position.Y, position.Y - area.Bottom));
				double distance = Math.Sqrt((x * x) + (y * y));

				// Of two fields under the finger, the last one is drawn over the other
				if (distance <= tolerance && distance <= shortest)
				{
					(nearest, shortest) = (new(field, place), distance);
				}
			}
		}

		return nearest;
	}
}

/// <summary>
/// The title, the author and the other data of a document.
/// </summary>
public sealed record PdfDocumentMetadata
{
	/// <summary>
	/// Gets the title.
	/// </summary>
	public string? Title { get; init; }

	/// <summary>
	/// Gets who wrote the document.
	/// </summary>
	public string? Author { get; init; }

	/// <summary>
	/// Gets the subject.
	/// </summary>
	public string? Subject { get; init; }

	/// <summary>
	/// Gets the keywords.
	/// </summary>
	public string? Keywords { get; init; }

	/// <summary>
	/// Gets the app the document was made with.
	/// </summary>
	public string? Creator { get; init; }

	/// <summary>
	/// Gets when the document was made.
	/// </summary>
	public DateTimeOffset? CreatedAt { get; init; }

	/// <summary>
	/// Gets when the document was last changed. Only read: an edit writes its own time.
	/// </summary>
	public DateTimeOffset? ModifiedAt { get; init; }
}
