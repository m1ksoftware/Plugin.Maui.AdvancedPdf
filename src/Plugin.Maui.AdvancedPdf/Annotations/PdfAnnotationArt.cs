// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationArt.cs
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

using System.Runtime.CompilerServices;

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// A step of a path.
/// </summary>
internal enum PdfArtVerb
{
	/// <summary>
	/// Goes to a point without drawing.
	/// </summary>
	Move,

	/// <summary>
	/// A line to a point.
	/// </summary>
	Line,

	/// <summary>
	/// A curve to a point, with two control points.
	/// </summary>
	Curve,

	/// <summary>
	/// Back to the start of the part.
	/// </summary>
	Close,
}

/// <summary>
/// A step of a path with its points.
/// </summary>
/// <param name="Verb">The step.</param>
/// <param name="Point">Where it goes.</param>
/// <param name="Control1">The first control point of a curve.</param>
/// <param name="Control2">The second control point of a curve.</param>
internal readonly record struct PdfArtStep(PdfArtVerb Verb, Point Point = default, Point Control1 = default, Point Control2 = default);

/// <summary>
/// A path, filled and drawn.
/// </summary>
/// <param name="Steps">Its steps.</param>
/// <param name="Fill">The color inside, or <see langword="null"/>.</param>
/// <param name="Stroke">The color of the line, or <see langword="null"/>.</param>
/// <param name="Width">The width of the line.</param>
internal sealed record PdfArtPath(IReadOnlyList<PdfArtStep> Steps, Color? Fill, Color? Stroke = null, double Width = 0)
{
	/// <summary>
	/// The area drawn, once it is measured.
	/// </summary>
	private Rect? area;

	/// <summary>
	/// Gets the area drawn, the width of the line included; empty without steps.
	/// </summary>
	public Rect Area => this.area ??= this.Measure();

	/// <summary>
	/// Measures the area drawn.
	/// </summary>
	/// <returns>The area.</returns>
	private Rect Measure()
	{
		// The corners of a line go past half of its width: rounded everywhere, so they do not
		double around = this.Stroke == null ? 0 : this.Width / 2;
		double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
		void Add(Point point)
		{
			left = Math.Min(left, point.X - around);
			top = Math.Min(top, point.Y - around);
			right = Math.Max(right, point.X + around);
			bottom = Math.Max(bottom, point.Y + around);
		}

		foreach (PdfArtStep step in this.Steps)
		{
			if (step.Verb == PdfArtVerb.Close)
			{
				continue;
			}

			Add(step.Point);
			if (step.Verb == PdfArtVerb.Curve)
			{
				Add(step.Control1);
				Add(step.Control2);
			}
		}

		return right < left ? Rect.Zero : new(left, top, right - left, bottom - top);
	}
}

/// <summary>
/// A line of text.
/// </summary>
/// <param name="Text">The text.</param>
/// <param name="X">Its left side.</param>
/// <param name="Baseline">The line under its letters.</param>
/// <param name="Size">The size of the font.</param>
/// <param name="Color">The color.</param>
internal sealed record PdfArtText(string Text, double X, double Baseline, double Size, Color Color);

/// <summary>
/// How an annotation looks: paths and lines of text, in points on the page as seen. Android, iOS, Windows and the PDF file
/// draw the same ones, each with its own tools.
/// </summary>
internal sealed class PdfAnnotationArt
{
	/// <summary>
	/// The control points of a quarter of a circle.
	/// </summary>
	private const double Quarter = 0.5522847498;

	/// <summary>
	/// The steps of a piece of a stroke: a long one is drawn in pieces, each a path.
	/// </summary>
	public const int PieceSteps = 64;

	/// <summary>
	/// The waves drawn at most for an annotation: the lines of text left have a straight line.
	/// </summary>
	private const int MaxWaves = 50_000;

	/// <summary>
	/// The arts already made: an annotation never changes, so neither does how it looks.
	/// </summary>
	private static readonly ConditionalWeakTable<PdfAnnotation, PdfAnnotationArt> Made = [];

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfAnnotationArt"/> class.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	private PdfAnnotationArt(PdfAnnotation annotation)
	{
		// The file has no transparency in a color: the opacity is the one of the annotation
		annotation = annotation with { Color = Opaque(annotation.Color)!, FillColor = Opaque(annotation.FillColor) };
		this.Opacity = annotation.Opacity;
		this.Multiplies = annotation.Kind == PdfAnnotationKind.Highlight;
		this.Paths = annotation.Kind switch
		{
			PdfAnnotationKind.Highlight => [Highlight(annotation)],
			PdfAnnotationKind.Underline => Lines(annotation, 0.93),
			PdfAnnotationKind.StrikeOut => Lines(annotation, 0.58),
			PdfAnnotationKind.Squiggly => Waves(annotation),
			PdfAnnotationKind.Ink => Ink(annotation),
			PdfAnnotationKind.Note => Note(annotation),
			PdfAnnotationKind.FreeText or PdfAnnotationKind.Rectangle => Shape(annotation, Rectangle),
			PdfAnnotationKind.Ellipse => Shape(annotation, Ellipse),
			_ => Line(annotation),
		};
		this.Texts = annotation.Kind == PdfAnnotationKind.FreeText ? FreeText(annotation) : [];
		this.Bounds = this.Measure(annotation.Bounds);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfAnnotationArt"/> class for an annotation dragged.
	/// </summary>
	/// <param name="art">How it looked where it was.</param>
	/// <param name="x">The distance to the right.</param>
	/// <param name="y">The distance down.</param>
	private PdfAnnotationArt(PdfAnnotationArt art, double x, double y)
	{
		this.Paths = art.Paths;
		this.Texts = art.Texts;
		this.Opacity = art.Opacity;
		this.Multiplies = art.Multiplies;
		this.Offset = new(x, y);
		this.Bounds = art.Bounds.Offset(x, y);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfAnnotationArt"/> class for a stroke in progress.
	/// </summary>
	/// <param name="annotation">The annotation, for its style.</param>
	/// <param name="stroke">The stroke.</param>
	private PdfAnnotationArt(PdfAnnotation annotation, PdfInkStroke stroke)
	{
		this.Opacity = annotation.Opacity;
		(this.Paths, this.Bounds) = stroke.Look();
		this.Texts = [];
	}

	/// <summary>
	/// Gets the paths, the first ones under the others.
	/// </summary>
	public IReadOnlyList<PdfArtPath> Paths { get; }

	/// <summary>
	/// Gets the texts, over the paths.
	/// </summary>
	public IReadOnlyList<PdfArtText> Texts { get; }

	/// <summary>
	/// Gets the opacity of everything.
	/// </summary>
	public double Opacity { get; }

	/// <summary>
	/// Gets a value indicating whether the colors darken the page as a highlighter does, instead of covering it.
	/// </summary>
	public bool Multiplies { get; }

	/// <summary>
	/// Gets the area drawn, the width of the lines included.
	/// </summary>
	public Rect Bounds { get; }

	/// <summary>
	/// Gets how far from their place the paths and the texts are drawn: not zero only while the annotation is dragged
	/// (<see cref="SetMoved"/>).
	/// </summary>
	public Point Offset { get; }

	/// <summary>
	/// Gives how an annotation looks.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The art.</returns>
	public static PdfAnnotationArt Of(PdfAnnotation annotation) => Made.GetValue(annotation, made => new(made));

	/// <summary>
	/// Makes an annotation look as the stroke in progress: <see cref="Of"/> gives it, without making all of it again.
	/// </summary>
	/// <param name="annotation">The annotation, not shown yet.</param>
	/// <param name="stroke">The stroke.</param>
	public static void Set(PdfAnnotation annotation, PdfInkStroke stroke) => Made.AddOrUpdate(annotation, new(annotation, stroke));

	/// <summary>
	/// Makes an annotation look as another one moved: the paths are the same ones, already drawn.
	/// </summary>
	/// <param name="annotation">The annotation, dragged.</param>
	/// <param name="from">The annotation where it was.</param>
	/// <param name="x">The distance to the right.</param>
	/// <param name="y">The distance down.</param>
	public static void SetMoved(PdfAnnotation annotation, PdfAnnotation from, double x, double y) => Made.AddOrUpdate(annotation, new(Of(from), x, y));

	/// <summary>
	/// Forgets how an annotation looks: it is made again when needed.
	/// </summary>
	/// <param name="annotation">The annotation, no longer shown.</param>
	public static void Forget(PdfAnnotation annotation) => Made.Remove(annotation);

	/// <summary>
	/// Gives the waves drawn under some lines of text, more or less.
	/// </summary>
	/// <param name="areas">The lines of text.</param>
	/// <returns>How many.</returns>
	public static int WavesOf(IReadOnlyList<Rect> areas) => (int)Math.Min(MaxWaves, areas.Sum(area => Math.Min(1000, area.Width / Math.Max(1, WidthOf(area) * 1.8))));

	/// <summary>
	/// Gives how many of the first paths are the same ones of another art, already drawn: a stroke in progress only grows.
	/// </summary>
	/// <param name="other">The other art.</param>
	/// <returns>How many; 0 when the rest is not drawn in the same way.</returns>
	public int SharedWith(PdfAnnotationArt other)
	{
		int shared = 0;
		if (this.Multiplies == other.Multiplies && this.Opacity.Equals(other.Opacity) && this.Offset == other.Offset && this.Texts.Count == 0 && other.Texts.Count == 0)
		{
			while (shared < this.Paths.Count && shared < other.Paths.Count && ReferenceEquals(this.Paths[shared], other.Paths[shared]))
			{
				shared++;
			}
		}

		return shared;
	}

	/// <summary>
	/// Gives the area to draw again after another art of the same annotation.
	/// </summary>
	/// <param name="before">The art drawn.</param>
	/// <returns>The area.</returns>
	public Rect ChangesFrom(PdfAnnotationArt before)
	{
		int shared = this.SharedWith(before);
		return shared == 0
			? this.Bounds.Union(before.Bounds)
			: before.Paths.Skip(shared).Concat(this.Paths.Skip(shared)).Select(path => path.Area).Aggregate(this.Paths[shared - 1].Area, (area, other) => area.Union(other));
	}

	/// <summary>
	/// Gives a dot of a drawing.
	/// </summary>
	/// <param name="point">The point.</param>
	/// <param name="thickness">The width of the lines of the drawing.</param>
	/// <returns>The steps, to fill.</returns>
	public static PdfArtStep[] Dot(Point point, double thickness) => Ellipse(new(point.X - (thickness / 2), point.Y - (thickness / 2), thickness, thickness));

	/// <summary>
	/// Gives the curve of a stroke pulled by one of its points: it ends halfway to the next one.
	/// </summary>
	/// <param name="from">Where the curve before ended.</param>
	/// <param name="pull">The point.</param>
	/// <param name="next">The point after.</param>
	/// <returns>The step.</returns>
	public static PdfArtStep Curve(Point from, Point pull, Point next)
	{
		Point to = Between(pull, next, 0.5);
		return new(PdfArtVerb.Curve, to, Between(from, pull, 2d / 3), Between(to, pull, 2d / 3));
	}

	/// <summary>
	/// Gives a color without its transparency; one that does not show at all stays so.
	/// </summary>
	/// <param name="color">The color, or <see langword="null"/>.</param>
	/// <returns>The color.</returns>
	public static Color? Opaque(Color? color) => color is { Alpha: > 0 and < 1 } ? color.WithAlpha(1f) : color;

	/// <summary>
	/// The marks of a highlighter, in one path: where two lines touch, the color is not darker.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The path.</returns>
	private static PdfArtPath Highlight(PdfAnnotation annotation)
		=> new([.. annotation.Areas.SelectMany(Rectangle)], annotation.Color);

	/// <summary>
	/// A line across each line of text.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <param name="height">Where the line is, from 0 at the top of the text to 1 at its bottom.</param>
	/// <returns>The paths.</returns>
	private static IReadOnlyList<PdfArtPath> Lines(PdfAnnotation annotation, double height)
		=> ByWidth(annotation, (area, _, steps) =>
		{
			double y = area.Top + (area.Height * height);
			steps.Add(new(PdfArtVerb.Move, new(area.Left, y)));
			steps.Add(new(PdfArtVerb.Line, new(area.Right, y)));
		});

	/// <summary>
	/// A wavy line under each line of text.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The paths.</returns>
	private static IReadOnlyList<PdfArtPath> Waves(PdfAnnotation annotation)
	{
		int left = MaxWaves;
		return ByWidth(annotation, (area, width, steps) =>
		{
			// At most a thousand waves, also for an area of a wrong size
			double step = Math.Max(Math.Max(width * 1.8, 1), area.Width / 1000);
			double middle = area.Bottom - (area.Height * 0.06);
			steps.Add(new(PdfArtVerb.Move, new(area.Left, middle)));
			if (left <= 0)
			{
				steps.Add(new(PdfArtVerb.Line, new(area.Right, middle)));
				return;
			}

			bool up = true;
			for (double x = area.Left + step; x <= area.Right; x += step, up = !up, left--)
			{
				steps.Add(new(PdfArtVerb.Line, new(x, up ? middle - (step * 0.8) : middle)));
			}
		});
	}

	/// <summary>
	/// Draws something for each line of text, in one path for each width of the line: a text of the same size is one path,
	/// however long it is.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <param name="draw">Adds the steps of a line of text, given its area and the width of the line.</param>
	/// <returns>The paths.</returns>
	private static IReadOnlyList<PdfArtPath> ByWidth(PdfAnnotation annotation, Action<Rect, double, List<PdfArtStep>> draw)
	{
		var paths = new Dictionary<double, List<PdfArtStep>>();
		foreach (Rect area in annotation.Areas)
		{
			double width = WidthOf(annotation, area);
			if (!paths.TryGetValue(width, out List<PdfArtStep>? steps))
			{
				paths[width] = steps = [];
			}

			draw(area, width, steps);
		}

		return [.. paths.Select(path => new PdfArtPath(path.Value, null, annotation.Color, path.Key))];
	}

	/// <summary>
	/// The strokes of a drawing, smoothed: each point pulls the curve, which passes between two points. The dots are filled.
	/// A long stroke is in pieces, as while it was drawn: iOS takes seconds for a path that crosses itself many times.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The paths.</returns>
	private static List<PdfArtPath> Ink(PdfAnnotation annotation)
	{
		List<PdfArtPath> paths = [];
		List<PdfArtStep> lines = [];
		List<PdfArtStep> dots = [];
		foreach (IReadOnlyList<Point> stroke in annotation.Strokes)
		{
			if (stroke.Count == 1 || stroke.All(point => point == stroke[0]))
			{
				dots.AddRange(Dot(stroke[0], annotation.Thickness));
				continue;
			}

			lines.Add(new(PdfArtVerb.Move, stroke[0]));
			for (int i = 1; i < stroke.Count - 1; i++)
			{
				lines.Add(Curve(lines[^1].Point, stroke[i], stroke[i + 1]));
				if (lines.Count > PieceSteps)
				{
					Point end = lines[^1].Point;
					EndPiece();
					lines.Add(new(PdfArtVerb.Move, end));
				}
			}

			lines.Add(new(PdfArtVerb.Line, stroke[^1]));
			if (lines.Count > PieceSteps)
			{
				EndPiece();
			}
		}

		if (lines.Count > 0)
		{
			EndPiece();
		}

		if (dots.Count > 0)
		{
			paths.Add(new(dots, annotation.Color));
		}

		return paths;

		void EndPiece()
		{
			paths.Add(new([.. lines], null, annotation.Color, annotation.Thickness));
			lines.Clear();
		}
	}

	/// <summary>
	/// The icon of a note: a sheet of its color with some lines.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The paths.</returns>
	private static PdfArtPath[] Note(PdfAnnotation annotation)
	{
		Rect area = annotation.Bounds;
		double unit = Math.Min(area.Width, area.Height) / 20;
		Color dark = Color.FromRgb(annotation.Color.Red * 0.45f, annotation.Color.Green * 0.45f, annotation.Color.Blue * 0.45f);
		Point At(double x, double y) => new(area.X + (x * unit), area.Y + (y * unit));

		// A sheet with its bottom right corner folded
		PdfArtStep[] sheet =
		[
			new(PdfArtVerb.Move, At(1, 1)), new(PdfArtVerb.Line, At(19, 1)), new(PdfArtVerb.Line, At(19, 13)),
			new(PdfArtVerb.Line, At(13, 19)), new(PdfArtVerb.Line, At(1, 19)), new(PdfArtVerb.Close),
		];
		PdfArtStep[] fold = [new(PdfArtVerb.Move, At(19, 13)), new(PdfArtVerb.Line, At(13, 13)), new(PdfArtVerb.Line, At(13, 19)), new(PdfArtVerb.Close)];
		PdfArtStep[] text =
		[
			new(PdfArtVerb.Move, At(4.5, 5.5)), new(PdfArtVerb.Line, At(15.5, 5.5)),
			new(PdfArtVerb.Move, At(4.5, 9)), new(PdfArtVerb.Line, At(15.5, 9)),
			new(PdfArtVerb.Move, At(4.5, 12.5)), new(PdfArtVerb.Line, At(10, 12.5)),
		];
		return [new(sheet, annotation.Color, dark, unit), new(fold, dark), new(text, null, dark, 1.2 * unit)];
	}

	/// <summary>
	/// A shape with its border inside its area.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <param name="outline">Gives the outline of an area.</param>
	/// <returns>The path, or none without border and fill.</returns>
	private static PdfArtPath[] Shape(PdfAnnotation annotation, Func<Rect, PdfArtStep[]> outline)
	{
		if (annotation.Thickness <= 0 && annotation.FillColor == null)
		{
			return [];
		}

		Rect area = annotation.Bounds;
		double width = Math.Min(annotation.Thickness, Math.Min(area.Width, area.Height));
		Rect inside = new(area.X + (width / 2), area.Y + (width / 2), Math.Max(0, area.Width - width), Math.Max(0, area.Height - width));
		return [new(outline(inside), annotation.FillColor, width > 0 ? annotation.Color : null, width)];
	}

	/// <summary>
	/// The lines of a text.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The texts.</returns>
	private static PdfArtText[] FreeText(PdfAnnotation annotation)
	{
		Rect area = annotation.Bounds;
		double size = annotation.FontSize;
		double left = area.X + PdfAnnotationText.Padding;

		// The letters in the middle of their line: the capitals of Helvetica are 0.72 of its size
		double first = area.Y + PdfAnnotationText.Padding + (size * 0.94);
		return
		[
			.. PdfAnnotationText.Lines(annotation.Text, size, area.Width - (2 * PdfAnnotationText.Padding))
				.Select((line, i) => new PdfArtText(line, left, first + (i * size * PdfAnnotationText.LineHeight), size, annotation.Color))
				.Where(line => line.Text.Length > 0),
		];
	}

	/// <summary>
	/// A line, or an arrow: its head filled, the line up to it.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The paths.</returns>
	private static PdfArtPath[] Line(PdfAnnotation annotation)
	{
		(Point start, Point end) = (annotation.Start, annotation.End);
		double length = start.Distance(end);
		double width = annotation.Thickness;
		if (annotation.Kind == PdfAnnotationKind.Line || length <= 0)
		{
			return [new([new(PdfArtVerb.Move, start), new(PdfArtVerb.Line, end)], null, annotation.Color, width)];
		}

		double head = Math.Min(length, Math.Max(9, width * 4.5));
		(double x, double y) = ((end.X - start.X) / length, (end.Y - start.Y) / length);
		Point neck = new(end.X - (x * head), end.Y - (y * head));
		double half = head * 0.42;
		PdfArtStep[] point =
		[
			new(PdfArtVerb.Move, end), new(PdfArtVerb.Line, new(neck.X - (y * half), neck.Y + (x * half))),
			new(PdfArtVerb.Line, new(neck.X + (y * half), neck.Y - (x * half))), new(PdfArtVerb.Close),
		];

		// The line enters the head a little: no gap between the two
		Point last = new(neck.X + (x * head * 0.2), neck.Y + (y * head * 0.2));
		return [new([new(PdfArtVerb.Move, start), new(PdfArtVerb.Line, last)], null, annotation.Color, width), new(point, annotation.Color)];
	}

	/// <summary>
	/// The outline of a rectangle.
	/// </summary>
	/// <param name="area">The rectangle.</param>
	/// <returns>The steps.</returns>
	private static PdfArtStep[] Rectangle(Rect area)
		=>
		[
			new(PdfArtVerb.Move, new(area.Left, area.Top)), new(PdfArtVerb.Line, new(area.Right, area.Top)),
			new(PdfArtVerb.Line, new(area.Right, area.Bottom)), new(PdfArtVerb.Line, new(area.Left, area.Bottom)), new(PdfArtVerb.Close),
		];

	/// <summary>
	/// The outline of an ellipse.
	/// </summary>
	/// <param name="area">The rectangle around it.</param>
	/// <returns>The steps.</returns>
	private static PdfArtStep[] Ellipse(Rect area)
	{
		(double x, double y) = (area.Center.X, area.Center.Y);
		(double w, double h) = (area.Width / 2, area.Height / 2);
		(double cw, double ch) = (w * Quarter, h * Quarter);
		return
		[
			new(PdfArtVerb.Move, new(x + w, y)),
			new(PdfArtVerb.Curve, new(x, y + h), new(x + w, y + ch), new(x + cw, y + h)),
			new(PdfArtVerb.Curve, new(x - w, y), new(x - cw, y + h), new(x - w, y + ch)),
			new(PdfArtVerb.Curve, new(x, y - h), new(x - w, y - ch), new(x - cw, y - h)),
			new(PdfArtVerb.Curve, new(x + w, y), new(x + cw, y - h), new(x + w, y - ch)),
			new(PdfArtVerb.Close),
		];
	}

	/// <summary>
	/// Gives the width of the line of a text marked: the one asked, or one that follows the size of the text.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <param name="area">The line of text.</param>
	/// <returns>The width.</returns>
	private static double WidthOf(PdfAnnotation annotation, Rect area)
		=> annotation.Thickness > 0 ? annotation.Thickness : WidthOf(area);

	/// <summary>
	/// Gives a width that follows the size of a text.
	/// </summary>
	/// <param name="area">The line of text.</param>
	/// <returns>The width.</returns>
	private static double WidthOf(Rect area) => Math.Round(Math.Clamp(area.Height / 14, 0.6, 6), 1);

	/// <summary>
	/// Gives a point between two others.
	/// </summary>
	/// <param name="from">The first point.</param>
	/// <param name="to">The second point.</param>
	/// <param name="part">How far from the first one, from 0 to 1.</param>
	/// <returns>The point.</returns>
	private static Point Between(Point from, Point to, double part) => new(from.X + ((to.X - from.X) * part), from.Y + ((to.Y - from.Y) * part));

	/// <summary>
	/// Measures the area drawn.
	/// </summary>
	/// <param name="area">The place of the annotation, drawn or not.</param>
	/// <returns>The area.</returns>
	private Rect Measure(Rect area)
	{
		foreach (PdfArtPath path in this.Paths.Where(path => path.Steps.Count > 0))
		{
			area = area.Union(path.Area);
		}

		foreach (PdfArtText text in this.Texts)
		{
			area = area.Union(new(text.X, text.Baseline - text.Size, PdfAnnotationText.Measure(text.Text, text.Size), text.Size * 1.3));
		}

		return area;
	}
}
