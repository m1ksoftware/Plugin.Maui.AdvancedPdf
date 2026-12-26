// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentView.Annotations.cs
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

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Layout;
using SolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WinColor = Windows.UI.Color;
using WinPath = Microsoft.UI.Xaml.Shapes.Path;
using WinPoint = Windows.Foundation.Point;
using WinRectangle = Microsoft.UI.Xaml.Shapes.Rectangle;

namespace Plugin.Maui.AdvancedPdf.Platforms.Windows;

/// <summary>
/// The annotations of <see cref="PdfDocumentView"/>: shapes of WinUI over the picture of each page, and the gestures of
/// the pointer on them.
/// </summary>
public sealed partial class PdfDocumentView
{
	/// <summary>
	/// How far a finger touches an annotation, in device independent pixels.
	/// </summary>
	private const double FingerReach = 22;

	/// <summary>
	/// How far the mouse and the pen touch.
	/// </summary>
	private const double PointerReach = 10;

	/// <summary>
	/// The opacity of a highlighter: over a picture it cannot darken the page, so it lets the text show through.
	/// </summary>
	private const double HighlighterOpacity = 0.4;

	/// <summary>
	/// The annotation in progress and the frame of the one selected, over every page.
	/// </summary>
	private readonly Canvas annotationLayer = new() { IsHitTestVisible = true };

	/// <summary>
	/// What gives the annotations and takes the gestures on them; <see langword="null"/> when they are not shown.
	/// </summary>
	private PdfAnnotationEditor? editor;

	/// <summary>
	/// The document without the annotations the library draws, or <see langword="null"/> to draw the one of the app.
	/// </summary>
	private WindowsPdfDocument? plain;

	/// <summary>
	/// The page of the gesture on the annotations, from 0; -1 for none.
	/// </summary>
	private int annotatedPage = -1;

	/// <summary>
	/// The pointer of the gesture.
	/// </summary>
	private uint annotatingPointer;

	/// <summary>
	/// Whether the last press was of the annotations, which already did what a tap does.
	/// </summary>
	private bool tookLastPress;

	/// <summary>
	/// The annotation in progress as it is drawn in <see cref="annotationLayer"/>, or <see langword="null"/>.
	/// </summary>
	private PdfAnnotation? drawnDraft;

	/// <summary>
	/// The annotation dragged now: the one under it is hidden.
	/// </summary>
	private string? draggedId;

	/// <summary>
	/// The color of the frame of the annotation selected.
	/// </summary>
	private WinColor selectionColor = WinColor.FromArgb(255, 47, 128, 237);

	/// <summary>
	/// Shows the annotations of an editor and gives it the gestures, or hides them.
	/// </summary>
	/// <param name="next">The editor, or <see langword="null"/>.</param>
	internal void SetEditor(PdfAnnotationEditor? next)
	{
		if (!ReferenceEquals(this.editor, next))
		{
			if (this.editor != null)
			{
				this.editor.Cancel();
				this.editor.Changed -= this.OnEditorChanged;
				this.content.PointerPressed -= this.OnPointerPressed;
				this.content.PointerMoved -= this.OnPointerMoved;
				this.content.PointerReleased -= this.OnPointerReleased;
				this.content.PointerCanceled -= this.OnPointerLost;
				this.content.PointerCaptureLost -= this.OnPointerLost;
			}

			this.annotatedPage = -1;
			this.tookLastPress = false;
			this.editor = next;
			if (next != null)
			{
				next.Changed += this.OnEditorChanged;
				this.content.PointerPressed += this.OnPointerPressed;
				this.content.PointerMoved += this.OnPointerMoved;
				this.content.PointerReleased += this.OnPointerReleased;
				this.content.PointerCanceled += this.OnPointerLost;
				this.content.PointerCaptureLost += this.OnPointerLost;
			}
		}

		// With a tool a finger draws: the scroller does not take it (the wheel and the scroll bars go on)
		foreach (PageVisual visual in this.visuals.Values)
		{
			this.SetManipulation(visual.Root);
		}

		this.SetManipulation(this.content);
		this.RefreshAnnotations(0);
	}

	/// <summary>
	/// Draws the pages from another copy of the document, without its annotations.
	/// </summary>
	/// <param name="next">The copy (the caller keeps it and closes it), or <see langword="null"/>.</param>
	internal void SetPlainDocument(WindowsPdfDocument? next)
	{
		if (ReferenceEquals(this.plain, next))
		{
			return;
		}

		// The pictures stay until the new ones are drawn
		this.plain = next;
		this.generation++;
		foreach (PageVisual visual in this.visuals.Values)
		{
			visual.RenderedWidth = 0;
		}

		this.StartRendering();
	}

	/// <summary>
	/// Sets the color of the frame of the annotation selected.
	/// </summary>
	/// <param name="color">The color.</param>
	internal void SetSelectionColor(WinColor color)
	{
		this.selectionColor = color;
		this.OnEditorChanged();
	}

	/// <summary>
	/// Draws the annotations of a page again.
	/// </summary>
	/// <param name="page">The page, from 1; 0 for every page.</param>
	internal void RefreshAnnotations(int page)
	{
		foreach ((int index, PageVisual visual) in this.visuals)
		{
			if (page == 0 || page == index + 1)
			{
				this.DrawAnnotations(index, visual);
			}
		}

		this.OnEditorChanged();
	}

	/// <summary>
	/// Gives how far a finger touches on a page.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="finger">Whether it is a finger; otherwise the mouse or a pen.</param>
	/// <returns>The distance, in points of the page.</returns>
	internal double ReachOn(int page, bool finger = true)
	{
		double scale = (this.layout?.PageScale(page) ?? 0) * this.Zoom;
		double reach = finger ? FingerReach : PointerReach;
		return scale > 0 ? reach / scale : reach;
	}

	/// <summary>
	/// Makes an annotation of shapes and texts.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <param name="night">Whether the colors of the pages are inverted.</param>
	/// <returns>The shapes, in points of the page as seen.</returns>
	private static Canvas ShapesOf(PdfAnnotation annotation, bool night)
	{
		PdfAnnotationArt art = PdfAnnotationArt.Of(annotation);
		var shapes = new Canvas { Tag = annotation.Id, Opacity = art.Opacity * (art.Multiplies ? HighlighterOpacity : 1) };
		foreach (PdfArtPath path in art.Paths)
		{
			shapes.Children.Add(ShapeOf(path, night));
		}

		foreach (PdfArtText text in art.Texts)
		{
			// Arial is as wide as Helvetica, the font of the file
			var words = new TextBlock { Text = text.Text, FontSize = text.Size, FontFamily = new FontFamily("Arial"), Foreground = BrushOf(text.Color, night), TextWrapping = TextWrapping.NoWrap };
			words.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
			Canvas.SetLeft(words, text.X);
			Canvas.SetTop(words, text.Baseline - words.BaselineOffset);
			shapes.Children.Add(words);
		}

		return shapes;
	}

	/// <summary>
	/// Makes the shape of a path.
	/// </summary>
	/// <param name="path">The path.</param>
	/// <param name="night">Whether the colors of the pages are inverted.</param>
	/// <returns>The shape.</returns>
	private static WinPath ShapeOf(PdfArtPath path, bool night) => new()
	{
		Data = GeometryOf(path.Steps),
		Fill = path.Fill is { Alpha: > 0 } fill ? BrushOf(fill, night) : null,
		Stroke = path is { Stroke.Alpha: > 0, Width: > 0 } ? BrushOf(path.Stroke!, night) : null,
		StrokeThickness = path.Width,
		StrokeStartLineCap = PenLineCap.Round,
		StrokeEndLineCap = PenLineCap.Round,
		StrokeLineJoin = PenLineJoin.Round,
	};

	/// <summary>
	/// Makes the outline of a path.
	/// </summary>
	/// <param name="steps">Its steps.</param>
	/// <returns>The outline.</returns>
	private static PathGeometry GeometryOf(IReadOnlyList<PdfArtStep> steps)
	{
		static WinPoint At(Microsoft.Maui.Graphics.Point point) => new(point.X, point.Y);
		var geometry = new PathGeometry { FillRule = FillRule.Nonzero };
		PathFigure? figure = null;
		foreach (PdfArtStep step in steps)
		{
			if (step.Verb == PdfArtVerb.Move || figure == null)
			{
				figure = new PathFigure { StartPoint = At(step.Point) };
				geometry.Figures.Add(figure);
			}
			else if (step.Verb == PdfArtVerb.Line)
			{
				figure.Segments.Add(new LineSegment { Point = At(step.Point) });
			}
			else if (step.Verb == PdfArtVerb.Curve)
			{
				figure.Segments.Add(new BezierSegment { Point1 = At(step.Control1), Point2 = At(step.Control2), Point3 = At(step.Point) });
			}
			else
			{
				figure.IsClosed = true;
			}
		}

		return geometry;
	}

	/// <summary>
	/// Makes a brush.
	/// </summary>
	/// <param name="color">The color.</param>
	/// <param name="night">Whether it is inverted, as the pages.</param>
	/// <returns>The brush.</returns>
	private static SolidColorBrush BrushOf(Microsoft.Maui.Graphics.Color color, bool night)
	{
		var plain = WinColor.FromArgb(255, (byte)Math.Round(color.Red * 255), (byte)Math.Round(color.Green * 255), (byte)Math.Round(color.Blue * 255));
		return new(night ? Inverted(plain) : plain);
	}

	/// <summary>
	/// Draws the annotations of a page.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="visual">Its picture.</param>
	private void DrawAnnotations(int page, PageVisual visual)
	{
		if (this.layout == null || this.editor == null || visual.IsNight != this.nightMode)
		{
			visual.Annotations.Children.Clear();
			visual.Drawn.Clear();
			visual.IsNight = this.nightMode;
		}

		if (this.layout == null || this.editor == null)
		{
			return;
		}

		double scale = this.layout.PageScale(page);
		visual.Annotations.RenderTransform = new ScaleTransform { ScaleX = scale, ScaleY = scale };

		// Only the ones that went away and the new ones: a page written by hand has thousands of lines
		IReadOnlyList<PdfAnnotation> wanted = this.editor.StoredOn(page + 1);
		var kept = new HashSet<PdfAnnotation>(wanted, ReferenceEqualityComparer.Instance);
		for (int i = visual.Drawn.Count - 1; i >= 0; i--)
		{
			if (!kept.Contains(visual.Drawn[i]))
			{
				visual.Annotations.Children.RemoveAt(i);
				visual.Drawn.RemoveAt(i);
			}
		}

		for (int i = 0; i < wanted.Count; i++)
		{
			if (i < visual.Drawn.Count && ReferenceEquals(visual.Drawn[i], wanted[i]))
			{
				continue;
			}

			Canvas shapes = ShapesOf(wanted[i], this.nightMode);
			shapes.Visibility = wanted[i].Id == this.draggedId ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
			visual.Annotations.Children.Insert(i, shapes);
			visual.Drawn.Insert(i, wanted[i]);
		}
	}

	/// <summary>
	/// The annotation in progress or the selection changed: drawn over the pages.
	/// </summary>
	private void OnEditorChanged()
	{
		PdfAnnotation? draft = this.editor?.Draft;
		if (draft?.Id != this.draggedId)
		{
			this.draggedId = draft?.Id;
			foreach (Canvas shapes in this.visuals.Values.SelectMany(visual => visual.Annotations.Children.OfType<Canvas>()))
			{
				shapes.Visibility = this.draggedId != null && Equals(shapes.Tag, this.draggedId) ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
			}
		}

		PdfAnnotation? selected = this.editor?.Selected;
		if (draft != null && selected == null && this.GrowDraft(draft))
		{
			return;
		}

		// A drawing dragged is the same one in another place
		Canvas? dragged = draft != null && this.drawnDraft is { } before && !ReferenceEquals(before, draft) && ReferenceEquals(PdfAnnotationArt.Of(before).Paths, PdfAnnotationArt.Of(draft).Paths) && this.annotationLayer.Children.Count > 0
			? this.annotationLayer.Children[0] as Canvas
			: null;
		this.drawnDraft = null;
		this.annotationLayer.Children.Clear();
		if (this.layout == null || (draft == null && selected == null))
		{
			this.content.Children.Remove(this.annotationLayer);
			return;
		}

		// Over every page: the pages come and go under it
		if (this.content.Children.Count == 0 || !ReferenceEquals(this.content.Children[^1], this.annotationLayer))
		{
			this.content.Children.Remove(this.annotationLayer);
			this.content.Children.Add(this.annotationLayer);
		}

		if (draft != null && draft.Page <= this.layout.PageCount)
		{
			Canvas shapes = dragged ?? ShapesOf(draft, this.nightMode);
			Microsoft.Maui.Graphics.Point offset = PdfAnnotationArt.Of(draft).Offset;
			double scale = this.layout.PageScale(draft.Page - 1);
			PdfRect bounds = this.layout.PageBounds(draft.Page - 1);
			shapes.RenderTransform = new ScaleTransform { ScaleX = scale, ScaleY = scale };
			shapes.IsHitTestVisible = false;
			Canvas.SetLeft(shapes, bounds.X + (offset.X * scale));
			Canvas.SetTop(shapes, bounds.Y + (offset.Y * scale));
			this.annotationLayer.Children.Add(shapes);
			this.drawnDraft = draft;
		}

		if (selected != null && selected.Page <= this.layout.PageCount)
		{
			this.DrawFrame(selected);
		}
	}

	/// <summary>
	/// Draws what a stroke in progress added since it was drawn: the shapes before stay as they are.
	/// </summary>
	/// <param name="draft">The annotation in progress.</param>
	/// <returns><see langword="false"/> when it is to draw as a whole.</returns>
	private bool GrowDraft(PdfAnnotation draft)
	{
		// The same one again is the view that changed: its zoom, its colors
		if (this.drawnDraft is not { } before || before.Id != draft.Id || ReferenceEquals(before, draft)
			|| this.annotationLayer.Children.Count != 1 || this.annotationLayer.Children[0] is not Canvas shapes)
		{
			return false;
		}

		PdfAnnotationArt art = PdfAnnotationArt.Of(draft);
		int shared = art.SharedWith(PdfAnnotationArt.Of(before));
		if (shared == 0)
		{
			return false;
		}

		while (shapes.Children.Count > shared)
		{
			shapes.Children.RemoveAt(shapes.Children.Count - 1);
		}

		foreach (PdfArtPath path in art.Paths.Skip(shared))
		{
			shapes.Children.Add(ShapeOf(path, this.nightMode));
		}

		this.drawnDraft = draft;
		return true;
	}

	/// <summary>
	/// Draws the frame and the handles of the annotation selected.
	/// </summary>
	/// <param name="selected">The annotation.</param>
	private void DrawFrame(PdfAnnotation selected)
	{
		// As thick at every zoom
		double unit = 1 / this.Zoom;
		var brush = new SolidColorBrush(this.selectionColor);
		Microsoft.Maui.Graphics.Rect area = PdfAnnotationArt.Of(selected).Bounds;
		(double left, double top) = this.layout!.ContentPoint(selected.Page - 1, area.Left, area.Top);
		(double right, double bottom) = this.layout.ContentPoint(selected.Page - 1, area.Right, area.Bottom);
		double margin = 3 * unit;
		this.Place(
			new WinRectangle
			{
				Width = right - left + (2 * margin),
				Height = bottom - top + (2 * margin),
				Stroke = brush,
				StrokeThickness = 1.5 * unit,
				RadiusX = margin,
				RadiusY = margin,
				Fill = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
			},
			left - margin,
			top - margin);
		foreach (Microsoft.Maui.Graphics.Point handle in PdfAnnotationEditor.HandlesOf(selected))
		{
			(double x, double y) = this.layout.ContentPoint(selected.Page - 1, handle.X, handle.Y);
			double radius = 7 * unit;
			this.Place(new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 2 * radius, Height = 2 * radius, Fill = brush, Stroke = new SolidColorBrush(Microsoft.UI.Colors.White), StrokeThickness = 2 * unit }, x - radius, y - radius);
		}
	}

	/// <summary>
	/// Puts a part of the frame over the pages: a finger on it drags the annotation, and does not scroll.
	/// </summary>
	/// <param name="shape">The part.</param>
	/// <param name="x">Its left side, in the content.</param>
	/// <param name="y">Its top side, in the content.</param>
	private void Place(Microsoft.UI.Xaml.Shapes.Shape shape, double x, double y)
	{
		shape.ManipulationMode = ManipulationModes.None;
		Canvas.SetLeft(shape, x);
		Canvas.SetTop(shape, y);
		this.annotationLayer.Children.Add(shape);
	}

	/// <summary>
	/// Lets the scroller take a finger on an element, or not.
	/// </summary>
	/// <param name="element">The element.</param>
	private void SetManipulation(UIElement element) => element.ManipulationMode = this.editor?.HasTool == true ? ManipulationModes.None : ManipulationModes.System;

	/// <summary>
	/// The pointer presses: a tool, or the annotation selected.
	/// </summary>
	/// <param name="sender">The content.</param>
	/// <param name="e">The pointer.</param>
	private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
	{
		this.tookLastPress = false;
		if (this.editor == null || this.layout == null || this.document == null)
		{
			return;
		}

		if (this.annotatedPage >= 0)
		{
			// Another finger: the gesture is dropped
			this.annotatedPage = -1;
			this.editor.Cancel();
			return;
		}

		Microsoft.UI.Input.PointerPoint pointer = e.GetCurrentPoint(this.content);
		bool finger = e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Touch;
		if (!finger && !pointer.Properties.IsLeftButtonPressed)
		{
			return;
		}

		int page = this.layout.PageAt(pointer.Position.X, pointer.Position.Y);
		if (page < 0)
		{
			return;
		}

		Microsoft.Maui.Graphics.Point point = this.PointOn(page, pointer.Position);
		PdfSize size = this.document.PageSizes[page];
		if (point.X < 0 || point.Y < 0 || point.X > size.Width || point.Y > size.Height || !this.editor.Begin(page + 1, point, this.ReachOn(page, finger)))
		{
			return;
		}

		this.tookLastPress = true;
		this.annotatedPage = page;
		this.annotatingPointer = e.Pointer.PointerId;
		this.content.CapturePointer(e.Pointer);
		e.Handled = true;
	}

	/// <summary>
	/// The pointer moves: also its points between two frames.
	/// </summary>
	/// <param name="sender">The content.</param>
	/// <param name="e">The pointer.</param>
	private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
	{
		if (this.annotatedPage < 0 || e.Pointer.PointerId != this.annotatingPointer)
		{
			return;
		}

		// In the order of their time: the system gives the last one first
		int page = this.annotatedPage;
		this.editor?.MoveThrough([.. e.GetIntermediatePoints(this.content).OrderBy(point => point.Timestamp).Select(point => this.PointOn(page, point.Position))]);

		e.Handled = true;
	}

	/// <summary>
	/// The pointer leaves.
	/// </summary>
	/// <param name="sender">The content.</param>
	/// <param name="e">The pointer.</param>
	private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
	{
		if (this.annotatedPage < 0 || e.Pointer.PointerId != this.annotatingPointer)
		{
			return;
		}

		this.editor?.Move(this.PointOn(this.annotatedPage, e.GetCurrentPoint(this.content).Position));
		if (this.annotatedPage < 0)
		{
			// The app stopped the gesture meanwhile
			return;
		}

		this.annotatedPage = -1;
		this.content.ReleasePointerCapture(e.Pointer);
		this.editor?.End();
		e.Handled = true;
	}

	/// <summary>
	/// The system took the pointer: the gesture is dropped.
	/// </summary>
	/// <param name="sender">The content.</param>
	/// <param name="e">The pointer.</param>
	private void OnPointerLost(object sender, PointerRoutedEventArgs e)
	{
		if (this.annotatedPage >= 0 && e.Pointer.PointerId == this.annotatingPointer)
		{
			this.annotatedPage = -1;
			this.editor?.Cancel();
		}
	}

	/// <summary>
	/// Gives a point of the content on a page.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="position">The point of the content.</param>
	/// <returns>The point, in points from the top left corner of the page.</returns>
	private Microsoft.Maui.Graphics.Point PointOn(int page, WinPoint position)
	{
		PdfRect bounds = this.layout!.PageBounds(page);
		double scale = this.layout.PageScale(page);
		return scale > 0 ? new((position.X - bounds.X) / scale, (position.Y - bounds.Y) / scale) : default;
	}
}
