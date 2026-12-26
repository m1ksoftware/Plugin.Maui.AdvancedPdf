// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotation.cs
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
/// An annotation on a page: a text marked, a drawing, a note, a text, a shape. It never changes: a change makes a copy
/// (<c>annotation with { Color = Colors.Red }</c>, <see cref="MovedBy"/>, <see cref="ResizedTo"/>) that takes its place
/// with <see cref="PdfAnnotationCollection.Update"/>.
/// </summary>
/// <remarks>
/// The coordinates are in points (1/72 inch) from the top left corner of the page as seen, as those of
/// <see cref="PdfPagePoint"/> and of <see cref="PdfPageTappedEventArgs.Position"/>.
/// </remarks>
public sealed record PdfAnnotation
{
	/// <summary>
	/// The side of the icon of a note.
	/// </summary>
	internal const double NoteSize = 20;

	/// <summary>
	/// The smallest side a shape is resized to.
	/// </summary>
	internal const double MinimumSide = 8;

	/// <summary>
	/// The largest coordinate accepted: a PDF page is at most 14,400 points, larger ones are errors.
	/// </summary>
	internal const double MaxCoordinate = 1_000_000;

	/// <summary>
	/// The place of a rectangle, an ellipse, a text or a note.
	/// </summary>
	private readonly Rect box;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfAnnotation"/> class.
	/// </summary>
	/// <param name="kind">What it is.</param>
	/// <param name="page">The page, from 1.</param>
	internal PdfAnnotation(PdfAnnotationKind kind, int page)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
		this.Kind = kind;
		this.Page = page;
		this.Color = DefaultColor(kind);
		this.Thickness = kind is PdfAnnotationKind.Ink or PdfAnnotationKind.Rectangle or PdfAnnotationKind.Ellipse or PdfAnnotationKind.Line or PdfAnnotationKind.Arrow ? 2 : 0;
	}

	/// <summary>
	/// Gets what tells the annotation from the others of the document: written in the file, or the place in the file of an
	/// annotation without a name.
	/// </summary>
	public string Id { get; internal init; } = Guid.NewGuid().ToString("N");

	/// <summary>
	/// Gets what the annotation is.
	/// </summary>
	public PdfAnnotationKind Kind { get; }

	/// <summary>
	/// Gets the page, from 1.
	/// </summary>
	public int Page { get; internal init; }

	/// <summary>
	/// Gets the place of the annotation on the page.
	/// </summary>
	public Rect Bounds
	{
		get => this.Kind switch
		{
			PdfAnnotationKind.Highlight or PdfAnnotationKind.Underline or PdfAnnotationKind.StrikeOut or PdfAnnotationKind.Squiggly => Union(this.Areas),
			PdfAnnotationKind.Ink => Around(this.Strokes.SelectMany(stroke => stroke)),
			PdfAnnotationKind.Line or PdfAnnotationKind.Arrow => Around([this.Start, this.End]),
			_ => this.box,
		};
		internal init => this.box = value;
	}

	/// <summary>
	/// Gets the texts marked, one area for each line; empty for the other kinds.
	/// </summary>
	public IReadOnlyList<Rect> Areas { get; internal init; } = [];

	/// <summary>
	/// Gets the strokes of a drawing, each one the points of the pen; empty for the other kinds.
	/// </summary>
	public IReadOnlyList<IReadOnlyList<Point>> Strokes { get; internal init; } = [];

	/// <summary>
	/// Gets where a line or an arrow starts.
	/// </summary>
	public Point Start { get; internal init; }

	/// <summary>
	/// Gets where a line ends, or where an arrow points.
	/// </summary>
	public Point End { get; internal init; }

	/// <summary>
	/// Gets the color: of the mark, the pen, the border, the icon, the text of a <see cref="PdfAnnotationKind.FreeText"/>.
	/// The transparency is <see cref="Opacity"/>, the one of the color is not used.
	/// </summary>
	public Color Color { get; init; }

	/// <summary>
	/// Gets the color inside a rectangle, an ellipse or a text; <see langword="null"/> (default) for none.
	/// </summary>
	public Color? FillColor { get; init; }

	/// <summary>
	/// Gets the opacity, from 0 to 1 (default).
	/// </summary>
	public double Opacity { get; init; } = 1;

	/// <summary>
	/// Gets the width of the lines, in points: 2 by default for the drawings and the shapes. 0 is a shape without border, a
	/// text without a frame (default), or, for a text marked, a width that follows the size of the text (default).
	/// </summary>
	public double Thickness { get; init; }

	/// <summary>
	/// Gets the size of the text of a <see cref="PdfAnnotationKind.FreeText"/>, in points (default 16).
	/// </summary>
	public double FontSize { get; init; } = 16;

	/// <summary>
	/// Gets the text: written on the page for a <see cref="PdfAnnotationKind.FreeText"/>, a comment for the others.
	/// </summary>
	public string Text { get; init; } = string.Empty;

	/// <summary>
	/// Gets who wrote the annotation, or <see langword="null"/>.
	/// </summary>
	public string? Author { get; init; }

	/// <summary>
	/// Gets when the annotation was made or changed last, or <see langword="null"/> when the file does not tell.
	/// </summary>
	public DateTimeOffset? ModifiedAt { get; init; }

	/// <summary>
	/// Gets a value indicating whether the file asks not to change the annotation: the user cannot move or erase it.
	/// </summary>
	public bool IsLocked { get; init; }

	/// <summary>
	/// Gets a value indicating whether the annotation marks a text.
	/// </summary>
	internal bool IsMarkup => this.Kind is PdfAnnotationKind.Highlight or PdfAnnotationKind.Underline or PdfAnnotationKind.StrikeOut or PdfAnnotationKind.Squiggly;

	/// <summary>
	/// Gets a value indicating whether the user can drag the annotation (the marks stay on their text).
	/// </summary>
	internal bool CanMove => !this.IsMarkup && !this.IsLocked;

	/// <summary>
	/// Gets a value indicating whether the user can resize the annotation.
	/// </summary>
	internal bool CanResize => this.CanMove && this.Kind != PdfAnnotationKind.Note;

	/// <summary>
	/// Marks a text: a highlight, an underline, a strikeout or a wavy underline.
	/// </summary>
	/// <param name="kind">How the text is marked.</param>
	/// <param name="page">The page, from 1.</param>
	/// <param name="areas">The text, one area for each line.</param>
	/// <returns>The annotation.</returns>
	/// <exception cref="ArgumentException">The kind does not mark a text, or there is no area.</exception>
	public static PdfAnnotation Markup(PdfAnnotationKind kind, int page, IEnumerable<Rect> areas)
	{
		ArgumentNullException.ThrowIfNull(areas);
		var annotation = new PdfAnnotation(kind, page) { Areas = [.. areas.Where(area => area.Width > 0 && area.Height > 0)] };
		return !annotation.IsMarkup
			? throw new ArgumentException("The kind does not mark a text.", nameof(kind))
			: annotation.Areas.Count == 0 ? throw new ArgumentException("There is no area to mark.", nameof(areas)) : annotation.Checked();
	}

	/// <summary>
	/// Makes a drawing by hand.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="strokes">The strokes, each one the points of the pen in order (a single point is a dot).</param>
	/// <returns>The annotation.</returns>
	/// <exception cref="ArgumentException">There is no point.</exception>
	public static PdfAnnotation Ink(int page, IEnumerable<IEnumerable<Point>> strokes)
	{
		ArgumentNullException.ThrowIfNull(strokes);
		IReadOnlyList<Point>[] copy = [.. strokes.Select(stroke => (IReadOnlyList<Point>)[.. stroke]).Where(stroke => stroke.Count > 0)];
		return copy.Length == 0
			? throw new ArgumentException("The drawing has no stroke.", nameof(strokes))
			: new PdfAnnotation(PdfAnnotationKind.Ink, page) { Strokes = copy }.Checked();
	}

	/// <summary>
	/// Makes a sticky note.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="position">The top left corner of its icon (20 × 20 points).</param>
	/// <param name="text">The text.</param>
	/// <returns>The annotation.</returns>
	public static PdfAnnotation Note(int page, Point position, string text)
		=> new PdfAnnotation(PdfAnnotationKind.Note, page) { Bounds = new(position.X, position.Y, NoteSize, NoteSize), Text = text ?? string.Empty }.Checked();

	/// <summary>
	/// Writes a text on the page, on more lines when it does not fit the width of its area.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="bounds">The area; a text longer than the area goes on under it.</param>
	/// <param name="text">The text.</param>
	/// <returns>The annotation.</returns>
	public static PdfAnnotation FreeText(int page, Rect bounds, string text)
		=> new PdfAnnotation(PdfAnnotationKind.FreeText, page) { Bounds = bounds, Text = text ?? string.Empty }.Checked();

	/// <summary>
	/// Draws a rectangle.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="bounds">The rectangle, its border included.</param>
	/// <returns>The annotation.</returns>
	public static PdfAnnotation Rectangle(int page, Rect bounds)
		=> new PdfAnnotation(PdfAnnotationKind.Rectangle, page) { Bounds = bounds }.Checked();

	/// <summary>
	/// Draws an ellipse.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="bounds">The rectangle around it, its border included.</param>
	/// <returns>The annotation.</returns>
	public static PdfAnnotation Ellipse(int page, Rect bounds)
		=> new PdfAnnotation(PdfAnnotationKind.Ellipse, page) { Bounds = bounds }.Checked();

	/// <summary>
	/// Draws a line, or an arrow.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <param name="start">Where it starts.</param>
	/// <param name="end">Where it ends: the point of the arrow.</param>
	/// <param name="arrow">Whether it is an arrow.</param>
	/// <returns>The annotation.</returns>
	public static PdfAnnotation Line(int page, Point start, Point end, bool arrow = false)
		=> new PdfAnnotation(arrow ? PdfAnnotationKind.Arrow : PdfAnnotationKind.Line, page) { Start = start, End = end }.Checked();

	/// <summary>
	/// Gives the color of a kind when none is asked.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <returns>The color.</returns>
	public static Color DefaultColor(PdfAnnotationKind kind) => kind switch
	{
		PdfAnnotationKind.Highlight => Color.FromRgb(255, 235, 59),
		PdfAnnotationKind.Underline => Color.FromRgb(46, 125, 50),
		PdfAnnotationKind.Ink => Color.FromRgb(21, 101, 192),
		PdfAnnotationKind.Note => Color.FromRgb(255, 193, 7),
		PdfAnnotationKind.FreeText => Color.FromRgb(0, 0, 0),
		_ => Color.FromRgb(229, 57, 53),
	};

	/// <summary>
	/// Gives a copy of the annotation moved on its page.
	/// </summary>
	/// <param name="x">The distance to the right, in points.</param>
	/// <param name="y">The distance down, in points.</param>
	/// <returns>The copy.</returns>
	public PdfAnnotation MovedBy(double x, double y)
		=> (this with
		{
			Bounds = this.box.Offset(x, y),
			Areas = [.. this.Areas.Select(area => area.Offset(x, y))],
			Strokes = [.. this.Strokes.Select(stroke => (IReadOnlyList<Point>)[.. stroke.Select(point => point.Offset(x, y))])],
			Start = this.Start.Offset(x, y),
			End = this.End.Offset(x, y),
		}).Checked();

	/// <summary>
	/// Gives a copy of the annotation in another area of its page: a drawing, a line and the areas of a text marked are
	/// scaled into it, a text is written again on its lines. The icon of a note only moves.
	/// </summary>
	/// <param name="bounds">The area.</param>
	/// <returns>The copy.</returns>
	public PdfAnnotation ResizedTo(Rect bounds)
	{
		Rect from = this.Bounds;
		double scaleX = from.Width > 0 ? bounds.Width / from.Width : 1;
		double scaleY = from.Height > 0 ? bounds.Height / from.Height : 1;
		Point Scale(Point point) => new(bounds.X + ((point.X - from.X) * scaleX), bounds.Y + ((point.Y - from.Y) * scaleY));
		return (this with
		{
			Bounds = this.Kind == PdfAnnotationKind.Note ? new(bounds.X, bounds.Y, from.Width, from.Height) : bounds,
			Areas = [.. this.Areas.Select(area => new Rect(Scale(area.Location), new Size(area.Width * scaleX, area.Height * scaleY)))],
			Strokes = [.. this.Strokes.Select(stroke => (IReadOnlyList<Point>)[.. stroke.Select(Scale)])],
			Start = Scale(this.Start),
			End = Scale(this.End),
		}).Checked();
	}

	/// <summary>
	/// Checks the values of the annotation, before it is shown or written: numbers of a page, not negative sizes.
	/// </summary>
	/// <returns>The same annotation.</returns>
	/// <exception cref="ArgumentException">A value is not valid.</exception>
	internal PdfAnnotation Checked()
	{
		static bool Valid(double value) => double.IsFinite(value) && Math.Abs(value) <= MaxCoordinate;
		static bool ValidPoint(Point point) => Valid(point.X) && Valid(point.Y);
		static bool ValidRect(Rect rect) => Valid(rect.X) && Valid(rect.Y) && Valid(rect.Width) && Valid(rect.Height) && rect.Width >= 0 && rect.Height >= 0;
		if (!ValidRect(this.box) || !this.Areas.All(ValidRect) || !this.Strokes.All(stroke => stroke.All(ValidPoint)) || !ValidPoint(this.Start) || !ValidPoint(this.End))
		{
			throw new ArgumentException("The place of the annotation is not valid.");
		}

		if (!(this.Opacity is >= 0 and <= 1) || !(this.Thickness is >= 0 and <= 1000) || !(this.FontSize is > 0 and <= 1000))
		{
			throw new ArgumentException("The opacity goes from 0 to 1, the thickness from 0 to 1000, the size of the text up to 1000.");
		}

		static bool ValidColor(Color? color) => color == null || (float.IsFinite(color.Red) && float.IsFinite(color.Green) && float.IsFinite(color.Blue) && float.IsFinite(color.Alpha));
		if (!ValidColor(this.Color) || !ValidColor(this.FillColor))
		{
			throw new ArgumentException("A color of the annotation is not valid.");
		}

		return this.Color == null || this.Text == null ? throw new ArgumentException("The annotation needs a color and a text (also empty).") : this;
	}

	/// <summary>
	/// Gives the area around some rectangles.
	/// </summary>
	/// <param name="areas">The rectangles.</param>
	/// <returns>The area; empty without rectangles.</returns>
	private static Rect Union(IReadOnlyList<Rect> areas)
		=> Around(areas.SelectMany(area => new[] { area.Location, new Point(area.Right, area.Bottom) }));

	/// <summary>
	/// Gives the area around some points.
	/// </summary>
	/// <param name="points">The points.</param>
	/// <returns>The area; empty without points.</returns>
	private static Rect Around(IEnumerable<Point> points)
	{
		double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
		foreach (Point point in points)
		{
			left = Math.Min(left, point.X);
			top = Math.Min(top, point.Y);
			right = Math.Max(right, point.X);
			bottom = Math.Max(bottom, point.Y);
		}

		return right < left ? Rect.Zero : new(left, top, right - left, bottom - top);
	}
}
