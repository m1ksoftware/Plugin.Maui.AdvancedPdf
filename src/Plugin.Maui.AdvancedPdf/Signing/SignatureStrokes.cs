// --------------------------------------------------------------------------------------------------------------------
// File:        SignatureStrokes.cs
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
/// The strokes drawn on a <see cref="SignaturePad"/>: the points of each stroke (the ones too close to the previous one
/// left out) and the length of the ink.
/// </summary>
internal sealed class SignatureStrokes
{
	/// <summary>
	/// The strokes, the last one the stroke in progress while drawing.
	/// </summary>
	private readonly List<List<PointF>> strokes = [];

	/// <summary>
	/// The length of each stroke.
	/// </summary>
	private readonly List<double> lengths = [];

	/// <summary>
	/// Whether a stroke is in progress.
	/// </summary>
	private bool drawing;

	/// <summary>
	/// Gets the strokes, the stroke in progress included.
	/// </summary>
	public IReadOnlyList<IReadOnlyList<PointF>> Strokes => this.strokes;

	/// <summary>
	/// Gets the number of strokes.
	/// </summary>
	public int Count => this.strokes.Count;

	/// <summary>
	/// Gets the length of the ink: the sum of the lengths of the strokes (a dot counts as nothing).
	/// </summary>
	public double Length => this.lengths.Sum();

	/// <summary>
	/// Gets or sets the smallest distance between two points of a stroke (default 1): the closer ones are left out.
	/// </summary>
	public float MinimumDistance { get; set; } = 1;

	/// <summary>
	/// Starts a stroke.
	/// </summary>
	/// <param name="point">The first point.</param>
	public void Begin(PointF point)
	{
		this.strokes.Add([point]);
		this.lengths.Add(0);
		this.drawing = true;
	}

	/// <summary>
	/// Continues the stroke in progress.
	/// </summary>
	/// <param name="point">The point.</param>
	/// <returns><see langword="true"/> when the point was added.</returns>
	public bool Add(PointF point)
	{
		if (!this.drawing)
		{
			return false;
		}

		List<PointF> stroke = this.strokes[^1];
		double distance = Distance(stroke[^1], point);
		if (distance < this.MinimumDistance)
		{
			return false;
		}

		stroke.Add(point);
		this.lengths[^1] += distance;
		return true;
	}

	/// <summary>
	/// Ends the stroke in progress.
	/// </summary>
	/// <param name="point">The last point, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when a stroke was in progress.</returns>
	public bool End(PointF? point = null)
	{
		if (!this.drawing)
		{
			return false;
		}

		if (point is PointF last)
		{
			this.Add(last);
		}

		this.drawing = false;
		return true;
	}

	/// <summary>
	/// Removes the last stroke.
	/// </summary>
	/// <returns><see langword="true"/> when there was one.</returns>
	public bool Undo()
	{
		if (this.strokes.Count == 0)
		{
			return false;
		}

		this.strokes.RemoveAt(this.strokes.Count - 1);
		this.lengths.RemoveAt(this.lengths.Count - 1);
		this.drawing = false;
		return true;
	}

	/// <summary>
	/// Removes every stroke.
	/// </summary>
	public void Clear()
	{
		this.strokes.Clear();
		this.lengths.Clear();
		this.drawing = false;
	}

	/// <summary>
	/// Replaces the strokes (e.g. a signature kept while the page was rebuilt).
	/// </summary>
	/// <param name="strokes">The strokes.</param>
	public void Set(IEnumerable<IEnumerable<PointF>> strokes)
	{
		this.Clear();
		foreach (IEnumerable<PointF> stroke in strokes)
		{
			List<PointF> points = [.. stroke];
			if (points.Count == 0)
			{
				continue;
			}

			double length = 0;
			for (int i = 1; i < points.Count; i++)
			{
				length += Distance(points[i - 1], points[i]);
			}

			this.strokes.Add(points);
			this.lengths.Add(length);
		}
	}

	/// <summary>
	/// Gives a copy of the strokes.
	/// </summary>
	/// <returns>The strokes.</returns>
	public IReadOnlyList<IReadOnlyList<PointF>> Copy() => [.. this.strokes.Select(s => (IReadOnlyList<PointF>)s.ToArray())];

	/// <summary>
	/// Gives the distance between two points.
	/// </summary>
	/// <param name="first">The first point.</param>
	/// <param name="second">The second point.</param>
	/// <returns>The distance.</returns>
	private static double Distance(PointF first, PointF second)
	{
		double dx = second.X - first.X;
		double dy = second.Y - first.Y;
		return Math.Sqrt((dx * dx) + (dy * dy));
	}
}
