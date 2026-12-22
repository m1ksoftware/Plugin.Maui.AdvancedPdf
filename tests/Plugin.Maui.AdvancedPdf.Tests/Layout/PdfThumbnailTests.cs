// --------------------------------------------------------------------------------------------------------------------
// File:        PdfThumbnailTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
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

namespace Plugin.Maui.AdvancedPdf.Tests.Layout;

/// <summary>
/// Tests of the thumbnails of the pages: their size (<see cref="PdfThumbnailLayout"/>) and their cache
/// (<see cref="PdfLruCache{TKey, TValue}"/>).
/// </summary>
public sealed class PdfThumbnailTests
{
	/// <summary>
	/// An A4 page portrait, in points.
	/// </summary>
	private static readonly PdfSize A4 = new(595, 842);

	/// <summary>
	/// The size asked to the layout: the width it gets and the height of the page; the height when the width is free or the
	/// page too high; the sizes asked by the app; a page not known yet as A4.
	/// </summary>
	[Fact]
	public void Measure_ShapeOfThePage()
	{
		AssertNear(new PdfSize(100, 141.51), PdfThumbnailLayout.Measure(A4, 100, double.PositiveInfinity, -1, -1, 120));
		AssertNear(new PdfSize(842, 595), PdfThumbnailLayout.Measure(new PdfSize(842, 595), 842, double.PositiveInfinity, -1, -1, 120));
		AssertNear(new PdfSize(141.33, 200), PdfThumbnailLayout.Measure(A4, double.PositiveInfinity, 200, -1, -1, 120));
		AssertNear(new PdfSize(70.67, 100), PdfThumbnailLayout.Measure(A4, 300, 100, -1, -1, 120));
		AssertNear(new PdfSize(120, 169.81), PdfThumbnailLayout.Measure(A4, double.PositiveInfinity, double.PositiveInfinity, -1, -1, 120));
		AssertNear(new PdfSize(80, 113.21), PdfThumbnailLayout.Measure(A4, 300, 300, 80, -1, 120));
		AssertNear(new PdfSize(50, 60), PdfThumbnailLayout.Measure(A4, 300, 300, 50, 60, 120));
		AssertNear(new PdfSize(100, 141.51), PdfThumbnailLayout.Measure(default, 100, double.PositiveInfinity, -1, -1, 120));
	}

	/// <summary>
	/// The bitmap in a box: as large as it fits with the shape of the page, in whole pixels; nothing for an empty box.
	/// </summary>
	[Fact]
	public void Fit_InTheBox()
	{
		Assert.Equal((300, 424), PdfThumbnailLayout.Fit(A4, 300, 424));
		Assert.Equal((300, 425), PdfThumbnailLayout.Fit(A4, 300, 1000));
		Assert.Equal((141, 200), PdfThumbnailLayout.Fit(A4, 300, 200));
		Assert.Equal((300, 212), PdfThumbnailLayout.Fit(new PdfSize(842, 595), 300, 1000));
		Assert.Equal((0, 0), PdfThumbnailLayout.Fit(A4, 0, 200));
		Assert.Equal((0, 0), PdfThumbnailLayout.Fit(default, 300, 200));
	}

	/// <summary>
	/// The cache keeps the values within its bytes: the ones used least recently go first, a value read becomes the last
	/// one used, a value too large is not kept, the same key replaces the value, and clearing removes everything.
	/// </summary>
	[Fact]
	public void Cache_LeastRecentlyUsedGoFirst()
	{
		var cache = new PdfLruCache<int, string>(10, value => value.Length);

		cache.Add(1, "aaaa");
		cache.Add(2, "bbbb");
		Assert.True(cache.TryGet(1, out _));
		cache.Add(3, "cccc");

		Assert.False(cache.TryGet(2, out _));
		Assert.True(cache.TryGet(1, out string first));
		Assert.Equal("aaaa", first);
		Assert.Equal((2, 8L), (cache.Count, cache.Size));

		cache.Add(1, "a");
		Assert.Equal((2, 5L), (cache.Count, cache.Size));
		cache.Add(4, "too large value");
		Assert.False(cache.TryGet(4, out _));
		Assert.Equal(2, cache.Count);

		cache.Clear();
		Assert.Equal((0, 0L), (cache.Count, cache.Size));
		Assert.False(cache.TryGet(1, out _));
	}

	/// <summary>
	/// Checks a size within a hundredth.
	/// </summary>
	/// <param name="expected">The size expected.</param>
	/// <param name="actual">The size.</param>
	private static void AssertNear(PdfSize expected, PdfSize actual)
	{
		Assert.Equal(expected.Width, actual.Width, 0.01);
		Assert.Equal(expected.Height, actual.Height, 0.01);
	}
}
