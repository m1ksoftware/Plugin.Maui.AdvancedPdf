// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationHit.cs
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
/// Finds the annotation under a finger.
/// </summary>
internal static class PdfAnnotationHit
{
	/// <summary>
	/// Finds the annotation at a point, the one on top first.
	/// </summary>
	/// <param name="annotations">The annotations of the page, from the bottom.</param>
	/// <param name="point">The point on the page.</param>
	/// <param name="reach">How far from it the finger touches, in points.</param>
	/// <returns>The annotation, or <see langword="null"/>.</returns>
	public static PdfAnnotation? At(IReadOnlyList<PdfAnnotation> annotations, Point point, double reach)
	{
		for (int i = annotations.Count - 1; i >= 0; i--)
		{
			if (Touches(annotations[i], point, reach))
			{
				return annotations[i];
			}
		}

		return null;
	}

	/// <summary>
	/// Tells whether a finger touches an annotation: its line, or its area when there is something in it.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <param name="point">The point on the page.</param>
	/// <param name="reach">How far from it the finger touches, in points.</param>
	/// <returns><see langword="true"/> when touched.</returns>
	public static bool Touches(PdfAnnotation annotation, Point point, double reach)
	{
		// The area first: a drawing can have many points
		if (!PdfAnnotationArt.Of(annotation).Bounds.Inflate(reach, reach).Contains(point))
		{
			return false;
		}

		double around = reach + (annotation.Thickness / 2);
		switch (annotation.Kind)
		{
			case PdfAnnotationKind.Ink:
				return NearAny(annotation.Strokes, point, around);
			case PdfAnnotationKind.Line or PdfAnnotationKind.Arrow:
				return Near([annotation.Start, annotation.End], point, around);
			case PdfAnnotationKind.Rectangle when annotation.FillColor == null:
				return !annotation.Bounds.Inflate(-around, -around).Contains(point) || Math.Min(annotation.Bounds.Width, annotation.Bounds.Height) <= 2 * around;
			case PdfAnnotationKind.Ellipse:
				Rect area = annotation.Bounds;
				return InEllipse(area.Center, (area.Width / 2) + reach, (area.Height / 2) + reach, point)
					&& (annotation.FillColor != null || !InEllipse(area.Center, (area.Width / 2) - around, (area.Height / 2) - around, point));
			case PdfAnnotationKind.Note or PdfAnnotationKind.FreeText or PdfAnnotationKind.Rectangle:
				return true;
			default:
				// The lines of text are near one another: less margin
				return InAny(annotation.Areas, point, reach / 3);
		}
	}

	/// <summary>
	/// Gives how far a point is from a line.
	/// </summary>
	/// <param name="from">The start of the line.</param>
	/// <param name="to">The end of the line.</param>
	/// <param name="point">The point.</param>
	/// <returns>The distance.</returns>
	public static double DistanceTo(Point from, Point to, Point point) => Math.Sqrt(SquareTo(from, to, point));

	/// <summary>
	/// Gives the square of how far a point is from a line: a long stroke has thousands of them.
	/// </summary>
	/// <param name="from">The start of the line.</param>
	/// <param name="to">The end of the line.</param>
	/// <param name="point">The point.</param>
	/// <returns>The distance by itself.</returns>
	private static double SquareTo(Point from, Point to, Point point)
	{
		(double x, double y) = (to.X - from.X, to.Y - from.Y);
		double length = (x * x) + (y * y);
		double along = length <= 0 ? 0 : Math.Clamp((((point.X - from.X) * x) + ((point.Y - from.Y) * y)) / length, 0, 1);
		(double farX, double farY) = (point.X - from.X - (along * x), point.Y - from.Y - (along * y));
		return (farX * farX) + (farY * farY);
	}

	/// <summary>
	/// Tells whether a point is near one of some strokes.
	/// </summary>
	/// <param name="strokes">The strokes.</param>
	/// <param name="point">The point.</param>
	/// <param name="around">The distance.</param>
	/// <returns><see langword="true"/> when near.</returns>
	private static bool NearAny(IReadOnlyList<IReadOnlyList<Point>> strokes, Point point, double around) => strokes.Any(stroke => Near(stroke, point, around));

	/// <summary>
	/// Tells whether a point is in one of some areas.
	/// </summary>
	/// <param name="areas">The areas.</param>
	/// <param name="point">The point.</param>
	/// <param name="around">How much larger the areas are.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	private static bool InAny(IReadOnlyList<Rect> areas, Point point, double around) => areas.Any(area => area.Inflate(around, around).Contains(point));

	/// <summary>
	/// Tells whether a point is near a stroke.
	/// </summary>
	/// <param name="stroke">The points of the stroke.</param>
	/// <param name="point">The point.</param>
	/// <param name="around">The distance.</param>
	/// <returns><see langword="true"/> when near.</returns>
	private static bool Near(IReadOnlyList<Point> stroke, Point point, double around)
	{
		if (stroke.Count == 1)
		{
			return stroke[0].Distance(point) <= around;
		}

		for (int i = 1; i < stroke.Count; i++)
		{
			if (SquareTo(stroke[i - 1], stroke[i], point) <= around * around)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Tells whether a point is inside an ellipse.
	/// </summary>
	/// <param name="center">Its center.</param>
	/// <param name="width">Half of its width.</param>
	/// <param name="height">Half of its height.</param>
	/// <param name="point">The point.</param>
	/// <returns><see langword="true"/> when inside.</returns>
	private static bool InEllipse(Point center, double width, double height, Point point)
	{
		if (width <= 0 || height <= 0)
		{
			return false;
		}

		(double x, double y) = ((point.X - center.X) / width, (point.Y - center.Y) / height);
		return (x * x) + (y * y) <= 1;
	}
}
