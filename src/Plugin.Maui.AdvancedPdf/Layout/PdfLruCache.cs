// --------------------------------------------------------------------------------------------------------------------
// File:        PdfLruCache.cs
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
/// A cache of the values used last, within a number of bytes (the thumbnails of the pages): the values used least
/// recently go first. Safe from more threads (thumbnails drawn on a background thread, read on the main one).
/// </summary>
/// <typeparam name="TKey">The key.</typeparam>
/// <typeparam name="TValue">The value.</typeparam>
/// <param name="capacity">The bytes the values can take.</param>
/// <param name="sizeOf">Gives the bytes of a value.</param>
internal sealed class PdfLruCache<TKey, TValue>(long capacity, Func<TValue, long> sizeOf)
	where TKey : notnull
{
	/// <summary>
	/// The lock of the cache.
	/// </summary>
	private readonly object gate = new();

	/// <summary>
	/// The values, the one used last first.
	/// </summary>
	private readonly LinkedList<(TKey Key, TValue Value, long Size)> order = new();

	/// <summary>
	/// The values by key.
	/// </summary>
	private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value, long Size)>> entries = [];

	/// <summary>
	/// Gives the bytes of a value.
	/// </summary>
	private readonly Func<TValue, long> sizeOf = sizeOf ?? throw new ArgumentNullException(nameof(sizeOf));

	/// <summary>
	/// The bytes taken now.
	/// </summary>
	private long size;

	/// <summary>
	/// Gets the bytes taken now.
	/// </summary>
	public long Size
	{
		get
		{
			lock (this.gate)
			{
				return this.size;
			}
		}
	}

	/// <summary>
	/// Gets the values kept.
	/// </summary>
	public int Count
	{
		get
		{
			lock (this.gate)
			{
				return this.entries.Count;
			}
		}
	}

	/// <summary>
	/// Gives a value, which becomes the one used last.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value, when kept.</param>
	/// <returns><see langword="true"/> when kept.</returns>
	public bool TryGet(TKey key, out TValue value)
	{
		lock (this.gate)
		{
			if (this.entries.TryGetValue(key, out LinkedListNode<(TKey Key, TValue Value, long Size)>? node))
			{
				this.order.Remove(node);
				this.order.AddFirst(node);
				value = node.Value.Value;
				return true;
			}
		}

		value = default!;
		return false;
	}

	/// <summary>
	/// Keeps a value (it replaces the one of the same key); the values used least recently go until the bytes are within
	/// the capacity. A value larger than the whole capacity is not kept.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="value">The value.</param>
	public void Add(TKey key, TValue value)
	{
		long bytes = Math.Max(0, this.sizeOf(value));
		lock (this.gate)
		{
			this.RemoveEntry(key);
			if (bytes > capacity)
			{
				return;
			}

			this.entries[key] = this.order.AddFirst((key, value, bytes));
			this.size += bytes;
			while (this.size > capacity && this.order.Last != null)
			{
				this.RemoveEntry(this.order.Last.Value.Key);
			}
		}
	}

	/// <summary>
	/// Removes every value (another document).
	/// </summary>
	public void Clear()
	{
		lock (this.gate)
		{
			this.entries.Clear();
			this.order.Clear();
			this.size = 0;
		}
	}

	/// <summary>
	/// Removes the values that changed (the thumbnails of a page with new annotations).
	/// </summary>
	/// <param name="which">Which keys are removed.</param>
	public void RemoveWhere(Func<TKey, bool> which)
	{
		ArgumentNullException.ThrowIfNull(which);
		lock (this.gate)
		{
			foreach (TKey key in this.entries.Keys.Where(which).ToList())
			{
				this.RemoveEntry(key);
			}
		}
	}

	/// <summary>
	/// Removes a value, under the lock.
	/// </summary>
	/// <param name="key">The key.</param>
	private void RemoveEntry(TKey key)
	{
		if (this.entries.Remove(key, out LinkedListNode<(TKey Key, TValue Value, long Size)>? node))
		{
			this.order.Remove(node);
			this.size -= node.Value.Size;
		}
	}
}
