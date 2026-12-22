// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPageSpace.cs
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

using Plugin.Maui.AdvancedPdf.Layout;

namespace Plugin.Maui.AdvancedPdf.Text;

/// <summary>
/// Converts the coordinates of the PDF (user space: points from the bottom left corner, before the crop box and the
/// rotation of the page) to the coordinates of the page as the engines draw it (points from the top left corner of the
/// crop box, after the rotation): the space of the highlights of the search and of the selection.
/// </summary>
/// <remarks>
/// The rotation is clockwise, as in the PDF (<c>/Rotate</c>): 0, 90, 180 or 270 degrees; other values count as 0.
/// </remarks>
internal readonly struct PdfPageSpace
{
	/// <summary>
	/// The left side of the crop box, in user space.
	/// </summary>
	private readonly double left;

	/// <summary>
	/// The top side of the crop box, in user space.
	/// </summary>
	private readonly double top;

	/// <summary>
	/// The width of the crop box, before the rotation.
	/// </summary>
	private readonly double width;

	/// <summary>
	/// The height of the crop box, before the rotation.
	/// </summary>
	private readonly double height;

	/// <summary>
	/// The rotation, clockwise: 0, 90, 180 or 270.
	/// </summary>
	private readonly int rotation;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfPageSpace"/> struct.
	/// </summary>
	/// <param name="cropLeft">The left side of the crop box, in user space.</param>
	/// <param name="cropBottom">The bottom side of the crop box, in user space.</param>
	/// <param name="cropRight">The right side of the crop box, in user space.</param>
	/// <param name="cropTop">The top side of the crop box, in user space.</param>
	/// <param name="rotation">The rotation of the page, clockwise.</param>
	public PdfPageSpace(double cropLeft, double cropBottom, double cropRight, double cropTop, int rotation)
	{
		this.left = Math.Min(cropLeft, cropRight);
		this.top = Math.Max(cropBottom, cropTop);
		this.width = Math.Abs(cropRight - cropLeft);
		this.height = Math.Abs(cropTop - cropBottom);
		int normalized = ((rotation % 360) + 360) % 360;
		this.rotation = normalized is 90 or 180 or 270 ? normalized : 0;
	}

	/// <summary>
	/// Gets the size of the page as drawn (width and height swapped by a rotation of 90 or 270 degrees).
	/// </summary>
	public PdfSize DisplaySize => this.rotation is 90 or 270 ? new(this.height, this.width) : new(this.width, this.height);

	/// <summary>
	/// Converts a point of the user space.
	/// </summary>
	/// <param name="x">The horizontal coordinate, in user space.</param>
	/// <param name="y">The vertical coordinate, in user space (upwards).</param>
	/// <returns>The point on the page as drawn, from its top left corner (downwards).</returns>
	public (double X, double Y) ToDisplay(double x, double y)
	{
		// The page not rotated, from its top left corner
		double u = x - this.left;
		double v = this.top - y;
		return this.rotation switch
		{
			90 => (this.height - v, u),
			180 => (this.width - u, this.height - v),
			270 => (v, this.width - u),
			_ => (u, v),
		};
	}

	/// <summary>
	/// Converts a point of the page as drawn back to the user space, the inverse of <see cref="ToDisplay(double, double)"/>.
	/// </summary>
	/// <param name="x">The horizontal coordinate, from the left side of the page as drawn.</param>
	/// <param name="y">The vertical coordinate, from the top side of the page as drawn (downwards).</param>
	/// <returns>The point in user space (upwards).</returns>
	public (double X, double Y) ToUser(double x, double y)
	{
		(double m11, double m12, double m21, double m22, double offsetX, double offsetY) = this.DisplayToUser();
		return ((x * m11) + (y * m21) + offsetX, (x * m12) + (y * m22) + offsetY);
	}

	/// <summary>
	/// Converts a rectangle of the user space.
	/// </summary>
	/// <param name="left">The left side, in user space.</param>
	/// <param name="bottom">The bottom side, in user space.</param>
	/// <param name="right">The right side, in user space.</param>
	/// <param name="top">The top side, in user space.</param>
	/// <returns>The rectangle on the page as drawn.</returns>
	public PdfRect ToDisplay(double left, double bottom, double right, double top)
	{
		(double x1, double y1) = this.ToDisplay(left, bottom);
		(double x2, double y2) = this.ToDisplay(right, top);
		return new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
	}

	/// <summary>
	/// Gives the transformation from the page as drawn to the user space, the inverse of <see cref="ToDisplay(double, double)"/>:
	/// what is drawn in the coordinates of the page as seen appears there, upright, also on rotated pages.
	/// </summary>
	/// <returns>
	/// The matrix: <c>x = X · M11 + Y · M21 + OffsetX</c> and <c>y = X · M12 + Y · M22 + OffsetY</c>, from a point of the
	/// page as drawn (X, Y) to the user space (x, y).
	/// </returns>
	public (double M11, double M12, double M21, double M22, double OffsetX, double OffsetY) DisplayToUser()
	{
		// The inverse of ToDisplay: the page not rotated (u, v) from the page as drawn, then x = left + u, y = top - v
		return this.rotation switch
		{
			90 => (0, 1, 1, 0, this.left, this.top - this.height),
			180 => (-1, 0, 0, 1, this.left + this.width, this.top - this.height),
			270 => (0, -1, -1, 0, this.left + this.width, this.top),
			_ => (1, 0, 0, -1, this.left, this.top),
		};
	}
}
