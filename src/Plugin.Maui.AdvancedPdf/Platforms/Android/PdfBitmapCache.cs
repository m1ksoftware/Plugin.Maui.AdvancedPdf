// --------------------------------------------------------------------------------------------------------------------
// File:        PdfBitmapCache.cs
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

using Android.Graphics;

namespace Plugin.Maui.AdvancedPdf.Platforms.Android;

/// <summary>
/// Android: what a bitmap of the view shows: a whole page at a resolution (<see cref="Level"/> 0), or a tile of a page at
/// a zoom (<see cref="Level"/> is the width of the zoomed page in pixels).
/// </summary>
/// <param name="Page">The page, from 0.</param>
/// <param name="Level">0 for the whole page; otherwise the width of the zoomed page, in pixels.</param>
/// <param name="Column">The column of the tile.</param>
/// <param name="Row">The row of the tile.</param>
internal readonly record struct PdfBitmapKey(int Page, int Level, int Column, int Row)
{
	/// <summary>
	/// Gets a value indicating whether the bitmap is a whole page.
	/// </summary>
	public bool IsWholePage => this.Level == 0;

	/// <summary>
	/// The key of a whole page.
	/// </summary>
	/// <param name="page">The page, from 0.</param>
	/// <returns>The key.</returns>
	public static PdfBitmapKey WholePage(int page) => new(page, 0, 0, 0);
}

/// <summary>
/// Android: the bitmaps of the pages, the least recently used released first when their memory goes past the budget.
/// Used only on the main thread (drawing and results of the worker), so a bitmap is never recycled while drawn.
/// </summary>
/// <param name="budgetBytes">The memory of the bitmaps kept.</param>
internal sealed class PdfBitmapCache(long budgetBytes) : IDisposable
{
	/// <summary>
	/// The bitmaps, by key.
	/// </summary>
	private readonly Dictionary<PdfBitmapKey, LinkedListNode<(PdfBitmapKey Key, Bitmap Bitmap)>> entries = [];

	/// <summary>
	/// The bitmaps from the most to the least recently used.
	/// </summary>
	private readonly LinkedList<(PdfBitmapKey Key, Bitmap Bitmap)> order = new();

	/// <summary>
	/// The memory of the bitmaps kept.
	/// </summary>
	private long bytes;

	/// <summary>
	/// Gets the keys of the bitmaps kept.
	/// </summary>
	public IEnumerable<PdfBitmapKey> Keys => this.entries.Keys;

	/// <summary>
	/// Tells whether a bitmap is kept.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <returns><see langword="true"/> when kept.</returns>
	public bool Contains(PdfBitmapKey key) => this.entries.ContainsKey(key);

	/// <summary>
	/// Gives a bitmap and marks it as used.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <returns>The bitmap, or <see langword="null"/>.</returns>
	public Bitmap? Get(PdfBitmapKey key)
	{
		if (!this.entries.TryGetValue(key, out LinkedListNode<(PdfBitmapKey Key, Bitmap Bitmap)>? node))
		{
			return null;
		}

		this.order.Remove(node);
		this.order.AddFirst(node);
		return node.Value.Bitmap;
	}

	/// <summary>
	/// Keeps a bitmap, releasing the least recently used ones beyond the budget (never the one just added).
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="bitmap">The bitmap.</param>
	public void Put(PdfBitmapKey key, Bitmap bitmap)
	{
		this.Remove(key);
		LinkedListNode<(PdfBitmapKey Key, Bitmap Bitmap)> node = this.order.AddFirst((key, bitmap));
		this.entries[key] = node;
		this.bytes += bitmap.ByteCount;
		while (this.bytes > budgetBytes && this.order.Last != null && this.order.Last != node)
		{
			this.Remove(this.order.Last.Value.Key);
		}
	}

	/// <summary>
	/// Releases a bitmap.
	/// </summary>
	/// <param name="key">The key.</param>
	public void Remove(PdfBitmapKey key)
	{
		if (!this.entries.Remove(key, out LinkedListNode<(PdfBitmapKey Key, Bitmap Bitmap)>? node))
		{
			return;
		}

		this.order.Remove(node);
		this.bytes -= node.Value.Bitmap.ByteCount;
		node.Value.Bitmap.Recycle();
		node.Value.Bitmap.Dispose();
	}

	/// <summary>
	/// Releases the bitmaps that a rule chooses.
	/// </summary>
	/// <param name="remove">Whether a bitmap goes.</param>
	public void RemoveWhere(Func<PdfBitmapKey, bool> remove)
	{
		foreach (PdfBitmapKey key in this.entries.Keys.Where(remove).ToList())
		{
			this.Remove(key);
		}
	}

	/// <summary>
	/// Releases all the bitmaps.
	/// </summary>
	public void Clear() => this.RemoveWhere(_ => true);

	/// <summary>
	/// Releases all the bitmaps.
	/// </summary>
	public void Dispose() => this.Clear();
}
