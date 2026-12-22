// --------------------------------------------------------------------------------------------------------------------
// File:        PdfGeometry.cs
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

namespace Plugin.Maui.AdvancedPdf.Layout;

/// <summary>
/// A size, in PDF points or in units of the view.
/// </summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal readonly record struct PdfSize(double Width, double Height);

/// <summary>
/// A rectangle, in units of the content or of the view.
/// </summary>
/// <param name="X">The left side.</param>
/// <param name="Y">The top side.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal readonly record struct PdfRect(double X, double Y, double Width, double Height)
{
	/// <summary>
	/// Gets the right side.
	/// </summary>
	public double Right => this.X + this.Width;

	/// <summary>
	/// Gets the bottom side.
	/// </summary>
	public double Bottom => this.Y + this.Height;

	/// <summary>
	/// Tells whether two rectangles overlap (touching sides do not).
	/// </summary>
	/// <param name="other">The other rectangle.</param>
	/// <returns><see langword="true"/> when they overlap.</returns>
	public bool Intersects(PdfRect other) => this.X < other.Right && other.X < this.Right && this.Y < other.Bottom && other.Y < this.Bottom;

	/// <summary>
	/// Gives the part shared with another rectangle.
	/// </summary>
	/// <param name="other">The other rectangle.</param>
	/// <returns>The intersection, or an empty rectangle when they do not overlap.</returns>
	public PdfRect Intersect(PdfRect other)
	{
		double left = Math.Max(this.X, other.X);
		double top = Math.Max(this.Y, other.Y);
		double right = Math.Min(this.Right, other.Right);
		double bottom = Math.Min(this.Bottom, other.Bottom);
		return right > left && bottom > top ? new(left, top, right - left, bottom - top) : default;
	}

	/// <summary>
	/// Scales the rectangle and moves it.
	/// </summary>
	/// <param name="scale">The scale.</param>
	/// <param name="offsetX">What is taken from the left side after scaling.</param>
	/// <param name="offsetY">What is taken from the top side after scaling.</param>
	/// <returns>The rectangle.</returns>
	public PdfRect Transform(double scale, double offsetX, double offsetY)
		=> new((this.X * scale) - offsetX, (this.Y * scale) - offsetY, this.Width * scale, this.Height * scale);
}
