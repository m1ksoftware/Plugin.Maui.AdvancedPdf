// --------------------------------------------------------------------------------------------------------------------
// File:        AnnotationEntry.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-26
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

using Plugin.Maui.AdvancedPdf.Annotations;

namespace AdvancedPdf.Showcase.Models;

/// <summary>
/// A row of the list of the annotations.
/// </summary>
/// <param name="Annotation">The annotation.</param>
public sealed record AnnotationEntry(PdfAnnotation Annotation)
{
	/// <summary>
	/// Gets the kind.
	/// </summary>
	public string Title => this.Annotation.Kind.ToString();

	/// <summary>
	/// Gets who wrote it, when, and its text.
	/// </summary>
	public string Details => string.Join(
		" · ",
		new[] { this.Annotation.Author, this.Annotation.ModifiedAt?.LocalDateTime.ToString("g"), this.Annotation.Text.ReplaceLineEndings(" ") }.Where(part => !string.IsNullOrEmpty(part)));
}
