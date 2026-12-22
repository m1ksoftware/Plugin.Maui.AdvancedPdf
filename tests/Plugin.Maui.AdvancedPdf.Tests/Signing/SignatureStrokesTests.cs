// --------------------------------------------------------------------------------------------------------------------
// File:        SignatureStrokesTests.cs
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

using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf.Tests.Signing;

/// <summary>
/// Tests of the strokes of the signature pad (<see cref="SignatureStrokes"/>).
/// </summary>
public sealed class SignatureStrokesTests
{
	/// <summary>
	/// A stroke keeps its points, the ones too close to the previous left out, and its length; a point after the end is
	/// not taken.
	/// </summary>
	[Fact]
	public void Stroke_PointsAndLength()
	{
		var strokes = new SignatureStrokes();

		strokes.Begin(new(0, 0));
		Assert.True(strokes.Add(new(3, 4)));
		Assert.False(strokes.Add(new(3.5f, 4)));
		Assert.True(strokes.End(new(3, 10)));
		Assert.False(strokes.Add(new(50, 50)));
		Assert.False(strokes.End());

		Assert.Equal([new PointF(0, 0), new PointF(3, 4), new PointF(3, 10)], strokes.Strokes[0]);
		Assert.Equal(11, strokes.Length, 6);
	}

	/// <summary>
	/// Undo removes the last stroke, clear all of them; a dot counts as no length; strokes set again keep their length.
	/// </summary>
	[Fact]
	public void UndoClearAndSet()
	{
		var strokes = new SignatureStrokes();
		strokes.Begin(new(0, 0));
		strokes.End(new(10, 0));
		strokes.Begin(new(20, 20));
		strokes.End();

		Assert.Equal(2, strokes.Count);
		Assert.Equal(10, strokes.Length, 6);
		Assert.True(strokes.Undo());
		Assert.Equal(1, strokes.Count);
		strokes.Clear();
		Assert.False(strokes.Undo());

		strokes.Set([[new(0, 0), new(0, 5)], [], [new(1, 1)]]);
		IReadOnlyList<IReadOnlyList<PointF>> copy = strokes.Copy();

		Assert.Equal(2, copy.Count);
		Assert.Equal(5, strokes.Length, 6);
		strokes.Clear();
		Assert.Equal(2, copy.Count);
	}
}
