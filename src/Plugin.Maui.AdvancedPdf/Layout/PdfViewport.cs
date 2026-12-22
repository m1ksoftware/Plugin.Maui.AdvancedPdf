// --------------------------------------------------------------------------------------------------------------------
// File:        PdfViewport.cs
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
/// What the view shows of the content: the zoom and the top left corner of the view in the zoomed content. A content
/// narrower or shorter than the view is centred in it; otherwise the view never goes past the content. Units of the
/// view; the content is the <see cref="PdfDocumentLayout"/> at zoom 1.
/// </summary>
/// <param name="Zoom">The zoom, 1 when the pages fit the width.</param>
/// <param name="OffsetX">The left side of the view in the zoomed content (negative when centred).</param>
/// <param name="OffsetY">The top side of the view in the zoomed content (negative when centred).</param>
internal readonly record struct PdfViewport(double Zoom, double OffsetX, double OffsetY)
{
	/// <summary>
	/// Gets the start: zoom 1, at the top.
	/// </summary>
	public static PdfViewport Start { get; } = new(1, 0, 0);

	/// <summary>
	/// Keeps the zoom within its limits and the view within the content.
	/// </summary>
	/// <param name="content">The size of the content at zoom 1.</param>
	/// <param name="view">The size of the view.</param>
	/// <param name="minZoom">The smallest zoom.</param>
	/// <param name="maxZoom">The largest zoom.</param>
	/// <returns>The viewport within the limits.</returns>
	public PdfViewport Clamped(PdfSize content, PdfSize view, double minZoom, double maxZoom)
	{
		double zoom = Math.Clamp(this.Zoom, minZoom, Math.Max(minZoom, maxZoom));
		return new(zoom, Axis(this.OffsetX, content.Width * zoom, view.Width), Axis(this.OffsetY, content.Height * zoom, view.Height));
	}

	/// <summary>
	/// Zooms around a point of the view, which stays under the fingers.
	/// </summary>
	/// <param name="zoom">The new zoom.</param>
	/// <param name="focusX">The point, from the left of the view.</param>
	/// <param name="focusY">The point, from the top of the view.</param>
	/// <returns>The viewport, not clamped.</returns>
	public PdfViewport ZoomAt(double zoom, double focusX, double focusY)
	{
		double ratio = this.Zoom > 0 ? zoom / this.Zoom : 1;
		return new(zoom, ((this.OffsetX + focusX) * ratio) - focusX, ((this.OffsetY + focusY) * ratio) - focusY);
	}

	/// <summary>
	/// Moves the view.
	/// </summary>
	/// <param name="dx">The move to the right.</param>
	/// <param name="dy">The move down.</param>
	/// <returns>The viewport, not clamped.</returns>
	public PdfViewport ScrollBy(double dx, double dy) => this with { OffsetX = this.OffsetX + dx, OffsetY = this.OffsetY + dy };

	/// <summary>
	/// Gives the part of the content shown, at zoom 1.
	/// </summary>
	/// <param name="view">The size of the view.</param>
	/// <returns>The rectangle of the content.</returns>
	public PdfRect VisibleContent(PdfSize view)
		=> this.Zoom > 0 ? new(this.OffsetX / this.Zoom, this.OffsetY / this.Zoom, view.Width / this.Zoom, view.Height / this.Zoom) : default;

	/// <summary>
	/// Gives where a rectangle of the content is in the view.
	/// </summary>
	/// <param name="content">The rectangle, at zoom 1.</param>
	/// <returns>The rectangle in the view.</returns>
	public PdfRect ToView(PdfRect content) => content.Transform(this.Zoom, this.OffsetX, this.OffsetY);

	/// <summary>
	/// The zoom of a double tap: zoomed in on the point from the fitted pages, back to them otherwise.
	/// </summary>
	/// <param name="focusX">The point, from the left of the view.</param>
	/// <param name="focusY">The point, from the top of the view.</param>
	/// <param name="zoomIn">The zoom of the double tap.</param>
	/// <returns>The viewport, not clamped.</returns>
	public PdfViewport DoubleTapped(double focusX, double focusY, double zoomIn)
		=> ZoomAt(this.Zoom < (1 + zoomIn) / 2 ? zoomIn : 1, focusX, focusY);

	/// <summary>
	/// Clamps one direction: centred when the content is smaller than the view, within the content otherwise.
	/// </summary>
	/// <param name="offset">The offset.</param>
	/// <param name="content">The zoomed content in this direction.</param>
	/// <param name="view">The view in this direction.</param>
	/// <returns>The offset.</returns>
	private static double Axis(double offset, double content, double view)
		=> content <= view ? -(view - content) / 2 : Math.Clamp(offset, 0, content - view);
}
