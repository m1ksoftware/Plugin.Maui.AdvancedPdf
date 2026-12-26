// --------------------------------------------------------------------------------------------------------------------
// File:        AnnotationToolItem.cs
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
/// A tool of the annotations page: its name, its icon, and whether it is the one in use.
/// </summary>
/// <param name="tool">The tool of the library.</param>
/// <param name="title">The name.</param>
/// <param name="icon">The icon.</param>
/// <param name="hint">What to do with it.</param>
public sealed class AnnotationToolItem(PdfAnnotationTool tool, string title, string icon, string hint) : BindableObject
{
	/// <summary>
	/// The bindable property of <see cref="IsCurrent"/>.
	/// </summary>
	public static readonly BindableProperty IsCurrentProperty = BindableProperty.Create(nameof(IsCurrent), typeof(bool), typeof(AnnotationToolItem), false);

	/// <summary>
	/// Gets every tool, in the order of the bar.
	/// </summary>
	/// <returns>The tools.</returns>
	public static IReadOnlyList<AnnotationToolItem> CreateAll() => (AnnotationToolItem[])
	[
		new(PdfAnnotationTool.None, "Select", "icon_hand.png", "Tap an annotation to select it: drag it, or its corner. One finger scrolls."),
		new(PdfAnnotationTool.Highlight, "Highlight", "icon_highlight.png", "Drag over the text to highlight it."),
		new(PdfAnnotationTool.Underline, "Underline", "icon_underline.png", "Drag over the text to underline it."),
		new(PdfAnnotationTool.StrikeOut, "Strikeout", "icon_strikeout.png", "Drag over the text to strike it out."),
		new(PdfAnnotationTool.Squiggly, "Squiggly", "icon_squiggly.png", "Drag over the text to mark it with a wavy line."),
		new(PdfAnnotationTool.Ink, "Ink", "icon_ink.png", "Draw by hand. Close strokes make one drawing."),
		new(PdfAnnotationTool.Note, "Note", "icon_note.png", "Tap where the note goes."),
		new(PdfAnnotationTool.FreeText, "Text", "icon_text.png", "Tap where the text goes, or drag its box."),
		new(PdfAnnotationTool.Rectangle, "Rectangle", "icon_rectangle.png", "Drag from corner to corner."),
		new(PdfAnnotationTool.Ellipse, "Ellipse", "icon_ellipse.png", "Drag from corner to corner."),
		new(PdfAnnotationTool.Line, "Line", "icon_line.png", "Drag from one end to the other."),
		new(PdfAnnotationTool.Arrow, "Arrow", "icon_arrow.png", "Drag towards what the arrow points to."),
		new(PdfAnnotationTool.Eraser, "Eraser", "icon_eraser.png", "Tap an annotation, or drag over several."),
	];

	/// <summary>
	/// Gets the tool of the library.
	/// </summary>
	public PdfAnnotationTool Tool { get; } = tool;

	/// <summary>
	/// Gets the name.
	/// </summary>
	public string Title { get; } = title;

	/// <summary>
	/// Gets the icon.
	/// </summary>
	public string Icon { get; } = icon;

	/// <summary>
	/// Gets what to do with it.
	/// </summary>
	public string Hint { get; } = hint;

	/// <summary>
	/// Gets or sets a value indicating whether it is the tool in use.
	/// </summary>
	public bool IsCurrent
	{
		get => (bool)GetValue(IsCurrentProperty);
		set => SetValue(IsCurrentProperty, value);
	}
}
