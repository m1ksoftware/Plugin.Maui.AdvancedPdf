// --------------------------------------------------------------------------------------------------------------------
// File:        AnnotationPlacement.cs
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
/// Places the signature in the area of an annotation chosen by a rule (e.g. a rectangle named "signature" drawn by who
/// prepared the document): the first one that matches, from the first page. The widgets of the form fields are left out:
/// a signature field is placed with <see cref="SignatureFieldPlacement"/>.
/// </summary>
/// <param name="match">The rule: <see langword="true"/> for the annotation that marks the place.</param>
public sealed class AnnotationPlacement(Func<PdfPageAnnotation, bool> match) : IPdfSignaturePlacement
{
	/// <summary>
	/// The rule.
	/// </summary>
	private readonly Func<PdfPageAnnotation, bool> match = match ?? throw new ArgumentNullException(nameof(match));

	/// <summary>
	/// Gets or sets a value indicating whether the annotation is removed after the signature is drawn in its area (default
	/// <see langword="true"/>).
	/// </summary>
	public bool RemoveAnnotation { get; set; } = true;

	/// <summary>
	/// Creates the placement in the annotation with a name (<see cref="PdfPageAnnotation.Name"/>).
	/// </summary>
	/// <param name="name">The name, compared ignoring the case.</param>
	/// <returns>The placement.</returns>
	public static AnnotationPlacement WithName(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		return new(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Creates the placement in the annotation with a text (<see cref="PdfPageAnnotation.Contents"/>).
	/// </summary>
	/// <param name="contents">The text, compared ignoring the case and the spaces around it.</param>
	/// <returns>The placement.</returns>
	public static AnnotationPlacement WithContents(string contents)
	{
		ArgumentNullException.ThrowIfNull(contents);
		string wanted = contents.Trim();
		return new(a => string.Equals(a.Contents.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Finds the annotation and gives its area.
	/// </summary>
	/// <param name="document">The document being signed.</param>
	/// <returns>The area of the annotation, or <see langword="null"/> when none matches.</returns>
	public PdfSignatureTarget? Place(PdfSignatureDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);
		for (int page = 1; page <= document.PageCount; page++)
		{
			foreach (PdfPageAnnotation annotation in document.GetAnnotations(page))
			{
				if (annotation.Subtype == "Widget" || annotation.Area.Width <= 0 || annotation.Area.Height <= 0 || !this.match(annotation))
				{
					continue;
				}

				if (this.RemoveAnnotation)
				{
					document.RemoveAnnotation(annotation);
				}

				return new(page, annotation.Area);
			}
		}

		return null;
	}
}
