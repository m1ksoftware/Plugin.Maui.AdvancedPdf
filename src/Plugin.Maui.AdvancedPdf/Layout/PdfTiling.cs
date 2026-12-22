// --------------------------------------------------------------------------------------------------------------------
// File:        PdfTiling.cs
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
/// A square of a zoomed page, drawn on its own when the page is too large to be drawn whole (Android).
/// </summary>
/// <param name="Page">The page, from 0.</param>
/// <param name="Column">The column of the tile in the page.</param>
/// <param name="Row">The row of the tile in the page.</param>
/// <param name="Bounds">The tile in the zoomed page, in pixels from its top left corner (smaller at the right and bottom
/// sides).</param>
internal readonly record struct PdfTile(int Page, int Column, int Row, PdfRect Bounds);

/// <summary>
/// The tiles of the zoomed pages: when zoomed, only the squares of the pages in the view
/// are drawn, at the resolution of the zoom, over the whole page drawn at the resolution of zoom 1.
/// </summary>
internal static class PdfTiling
{
	/// <summary>
	/// Gives the tiles of a page that are in the view.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <param name="pageInView">The page in the view, in pixels.</param>
	/// <param name="view">The view, in pixels (from 0, 0).</param>
	/// <param name="tileSize">The side of a tile, in pixels.</param>
	/// <returns>The tiles, row by row.</returns>
	public static List<PdfTile> Visible(int page, PdfRect pageInView, PdfRect view, double tileSize)
	{
		var tiles = new List<PdfTile>();
		PdfRect shown = pageInView.Intersect(view);
		if (tileSize <= 0 || shown.Width <= 0 || shown.Height <= 0)
		{
			return tiles;
		}

		// The shown part, in the coordinates of the page
		double left = shown.X - pageInView.X;
		double top = shown.Y - pageInView.Y;
		int firstColumn = (int)Math.Floor(left / tileSize);
		int lastColumn = (int)Math.Ceiling((left + shown.Width) / tileSize) - 1;
		int firstRow = (int)Math.Floor(top / tileSize);
		int lastRow = (int)Math.Ceiling((top + shown.Height) / tileSize) - 1;
		for (int row = firstRow; row <= lastRow; row++)
		{
			for (int column = firstColumn; column <= lastColumn; column++)
			{
				double x = column * tileSize;
				double y = row * tileSize;
				var bounds = new PdfRect(x, y, Math.Min(tileSize, pageInView.Width - x), Math.Min(tileSize, pageInView.Height - y));
				if (bounds.Width > 0 && bounds.Height > 0)
				{
					tiles.Add(new(page, column, row, bounds));
				}
			}
		}

		return tiles;
	}
}
