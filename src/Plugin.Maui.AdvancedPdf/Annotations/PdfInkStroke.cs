// --------------------------------------------------------------------------------------------------------------------
// File:        PdfInkStroke.cs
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
/// The stroke the finger is drawing: how it looks grows by pieces that never change, and only the last one is made again
/// with each point. A long stroke is as fast to draw as a short one.
/// </summary>
/// <param name="color">The color.</param>
/// <param name="thickness">The width of the line.</param>
/// <param name="reach">How far the finger touches, in points of the page: a measure of the pixels of the screen.</param>
internal sealed class PdfInkStroke(Color color, double thickness, double reach)
{
	/// <summary>
	/// The cosine of the angle from which the stroke turns: the points around a turn are kept, or it would be rounded.
	/// </summary>
	private const double TurnCosine = 0.866;

	/// <summary>
	/// The points of the stroke, but the last ones.
	/// </summary>
	private readonly List<Point> points = [];

	/// <summary>
	/// The points after <see cref="points"/>: only the last one is of the stroke, while the others are on the line to it.
	/// </summary>
	private readonly List<Point> waiting = [];

	/// <summary>
	/// The pieces that no longer change.
	/// </summary>
	private readonly List<PdfArtPath> pieces = [];

	/// <summary>
	/// The steps after <see cref="pieces"/>.
	/// </summary>
	private List<PdfArtStep> steps = [];

	/// <summary>
	/// The area of <see cref="pieces"/>.
	/// </summary>
	private Rect area;

	/// <summary>
	/// Whether the stroke turned at its last point: the next one is kept too.
	/// </summary>
	private bool turned;

	/// <summary>
	/// Gets the points of the stroke.
	/// </summary>
	public IReadOnlyList<Point> Points => this.waiting.Count == 0 ? [.. this.points] : [.. this.points, this.waiting[^1]];

	/// <summary>
	/// Adds a point.
	/// </summary>
	/// <param name="point">The point.</param>
	/// <returns><see langword="false"/> when it is too near the last one to be seen.</returns>
	public bool Add(Point point)
	{
		if (this.points.Count == 0)
		{
			this.points.Add(point);
			this.steps.Add(new(PdfArtVerb.Move, point));
			return true;
		}

		// A point for each pixel: closer ones only weigh
		Point last = this.waiting.Count > 0 ? this.waiting[^1] : this.points[^1];
		if (last.Distance(point) < reach / 66)
		{
			return false;
		}

		if (this.waiting.Count > 0 && (this.turned || !this.IsOnLineTo(point)))
		{
			this.turned = Turns(this.points[^1], last, point);
			if (this.turned && this.waiting.Count > 1)
			{
				this.Keep(this.waiting[^2]);
			}

			this.Keep(last);
			this.waiting.Clear();
		}

		this.waiting.Add(point);
		return true;
	}

	/// <summary>
	/// Gives how the stroke looks now: the same as the drawing made of its <see cref="Points"/>.
	/// </summary>
	/// <returns>The paths, the pieces that did not change the same ones as before; and the area drawn.</returns>
	public (IReadOnlyList<PdfArtPath> Paths, Rect Area) Look()
	{
		PdfArtPath end = this.waiting.Count == 0
			? new(PdfAnnotationArt.Dot(this.points[0], thickness), color)
			: new([.. this.steps, .. this.points.Count > 1 ? [PdfAnnotationArt.Curve(this.steps[^1].Point, this.points[^1], this.waiting[^1])] : Array.Empty<PdfArtStep>(), new(PdfArtVerb.Line, this.waiting[^1])], null, color, thickness);
		return ([.. this.pieces, end], this.pieces.Count == 0 ? end.Area : this.area.Union(end.Area));
	}

	/// <summary>
	/// Tells whether the stroke changes direction at a point.
	/// </summary>
	/// <param name="from">The point before.</param>
	/// <param name="at">The point.</param>
	/// <param name="to">The point after.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	private static bool Turns(Point from, Point at, Point to)
	{
		(double x1, double y1, double x2, double y2) = (at.X - from.X, at.Y - from.Y, to.X - at.X, to.Y - at.Y);
		return (x1 * x2) + (y1 * y2) < TurnCosine * from.Distance(at) * at.Distance(to);
	}

	/// <summary>
	/// Tells whether the points waiting can be left out: a short line from the last point kept passes over them.
	/// </summary>
	/// <param name="point">The end of the line.</param>
	/// <returns><see langword="true"/> when they can.</returns>
	private bool IsOnLineTo(Point point)
	{
		Point from = this.points[^1];
		return from.Distance(point) <= reach / 4 && this.waiting.TrueForAll(other => PdfAnnotationHit.DistanceTo(from, point, other) <= reach / 200);
	}

	/// <summary>
	/// Adds a point that stays, and the curve up to it.
	/// </summary>
	/// <param name="point">The point.</param>
	private void Keep(Point point)
	{
		if (this.points.Count > 1)
		{
			PdfArtStep curve = PdfAnnotationArt.Curve(this.steps[^1].Point, this.points[^1], point);
			this.steps.Add(curve);
			if (this.steps.Count > PdfAnnotationArt.PieceSteps)
			{
				var piece = new PdfArtPath(this.steps, null, color, thickness);
				this.area = this.pieces.Count == 0 ? piece.Area : this.area.Union(piece.Area);
				this.pieces.Add(piece);
				this.steps = [new(PdfArtVerb.Move, curve.Point)];
			}
		}

		this.points.Add(point);
	}
}
