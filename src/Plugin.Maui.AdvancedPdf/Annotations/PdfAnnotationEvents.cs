// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationEvents.cs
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

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// The request of the text of an annotation to the app (<see cref="PdfView.AnnotationTextProvider"/>).
/// </summary>
/// <param name="Kind">The annotation: a note, a text on the page, or the comment of another one.</param>
/// <param name="Page">Its page, from 1.</param>
/// <param name="Text">The text now; empty for a new annotation.</param>
/// <param name="IsNew">Whether the annotation is being added.</param>
public sealed record PdfAnnotationTextRequest(PdfAnnotationKind Kind, int Page, string Text, bool IsNew);

/// <summary>
/// An annotation touched by the user.
/// </summary>
/// <param name="annotation">The annotation.</param>
public sealed class PdfAnnotationTappedEventArgs(PdfAnnotation annotation) : EventArgs
{
	/// <summary>
	/// Gets the annotation.
	/// </summary>
	public PdfAnnotation Annotation { get; } = annotation;

	/// <summary>
	/// Gets or sets a value indicating whether the app did what the touch asks: the view then does not select the
	/// annotation, nor asks its text (<see cref="PdfAnnotationMode.Edit"/>).
	/// </summary>
	public bool Handled { get; set; }
}
