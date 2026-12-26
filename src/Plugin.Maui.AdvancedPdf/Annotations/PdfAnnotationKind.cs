// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationKind.cs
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
/// What an annotation is.
/// </summary>
public enum PdfAnnotationKind
{
	/// <summary>
	/// A text marked with a color, as with a highlighter.
	/// </summary>
	Highlight,

	/// <summary>
	/// A text underlined.
	/// </summary>
	Underline,

	/// <summary>
	/// A text struck out.
	/// </summary>
	StrikeOut,

	/// <summary>
	/// A text underlined with a wavy line.
	/// </summary>
	Squiggly,

	/// <summary>
	/// A drawing by hand.
	/// </summary>
	Ink,

	/// <summary>
	/// A sticky note: an icon on the page, with a text shown by the app.
	/// </summary>
	Note,

	/// <summary>
	/// A text written on the page.
	/// </summary>
	FreeText,

	/// <summary>
	/// A rectangle.
	/// </summary>
	Rectangle,

	/// <summary>
	/// An ellipse.
	/// </summary>
	Ellipse,

	/// <summary>
	/// A line.
	/// </summary>
	Line,

	/// <summary>
	/// A line with an arrow at its end.
	/// </summary>
	Arrow,
}

/// <summary>
/// What a finger (or the mouse, or a pen) does on the pages of a <see cref="PdfView"/> in
/// <see cref="PdfAnnotationMode.Edit"/>. With a tool, one finger annotates and two fingers move and zoom the pages.
/// </summary>
public enum PdfAnnotationTool
{
	/// <summary>
	/// No tool: the pages scroll, a tap selects an annotation, the selected one is dragged and resized.
	/// </summary>
	None,

	/// <summary>
	/// Highlights the text under the finger.
	/// </summary>
	Highlight,

	/// <summary>
	/// Underlines the text under the finger.
	/// </summary>
	Underline,

	/// <summary>
	/// Strikes out the text under the finger.
	/// </summary>
	StrikeOut,

	/// <summary>
	/// Underlines the text under the finger with a wavy line.
	/// </summary>
	Squiggly,

	/// <summary>
	/// Draws by hand.
	/// </summary>
	Ink,

	/// <summary>
	/// Puts a sticky note where the finger touches.
	/// </summary>
	Note,

	/// <summary>
	/// Writes a text where the finger touches, or in the box it draws.
	/// </summary>
	FreeText,

	/// <summary>
	/// Draws a rectangle.
	/// </summary>
	Rectangle,

	/// <summary>
	/// Draws an ellipse.
	/// </summary>
	Ellipse,

	/// <summary>
	/// Draws a line.
	/// </summary>
	Line,

	/// <summary>
	/// Draws an arrow, which points where the finger leaves.
	/// </summary>
	Arrow,

	/// <summary>
	/// Removes the annotations the finger touches.
	/// </summary>
	Eraser,
}

/// <summary>
/// What a <see cref="PdfView"/> does with the annotations.
/// </summary>
public enum PdfAnnotationMode
{
	/// <summary>
	/// Nothing (default): the document is not read for them. The annotations of the file are shown only where the engine of
	/// the system draws them (iOS and Mac Catalyst).
	/// </summary>
	None,

	/// <summary>
	/// The annotations are read and shown on every platform; the user cannot change them.
	/// </summary>
	View,

	/// <summary>
	/// The annotations are read and shown, and the user adds and changes them (<see cref="PdfAnnotationTool"/>).
	/// </summary>
	Edit,
}
