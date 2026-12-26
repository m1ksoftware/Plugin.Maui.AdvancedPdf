// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationEditorTests.cs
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

using Plugin.Maui.AdvancedPdf.Annotations;

namespace Plugin.Maui.AdvancedPdf.Tests.Annotations;

/// <summary>
/// Tests of the annotations made by hand (<see cref="PdfAnnotationEditor"/>) and of their changes undone
/// (<see cref="PdfAnnotationCollection"/>): the gestures of the native views, without them.
/// </summary>
public class PdfAnnotationEditorTests
{
	/// <summary>
	/// How far the finger touches in the tests.
	/// </summary>
	private const double Reach = 12;

	/// <summary>
	/// The view of the tests: two pages of 600 × 800 points.
	/// </summary>
	private readonly PdfView view = new() { AnnotationMode = PdfAnnotationMode.Edit };

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfAnnotationEditorTests"/> class.
	/// </summary>
	public PdfAnnotationEditorTests()
	{
		this.view.SetLoaded(2);
		this.view.Editor.PageSize = _ => new Size(600, 800);
	}

	/// <summary>
	/// The shapes follow the finger with the style of the view, stay on the page, and a touch draws none.
	/// </summary>
	/// <param name="tool">The tool.</param>
	/// <param name="kind">The annotation it makes.</param>
	[Theory]
	[InlineData(PdfAnnotationTool.Rectangle, PdfAnnotationKind.Rectangle)]
	[InlineData(PdfAnnotationTool.Ellipse, PdfAnnotationKind.Ellipse)]
	[InlineData(PdfAnnotationTool.Line, PdfAnnotationKind.Line)]
	[InlineData(PdfAnnotationTool.Arrow, PdfAnnotationKind.Arrow)]
	public void Shapes_FollowTheFinger(PdfAnnotationTool tool, PdfAnnotationKind kind)
	{
		this.view.AnnotationTool = tool;
		this.view.AnnotationColor = Colors.Purple;
		this.view.AnnotationThickness = 4;

		this.Drag(new(100, 100), new(100, 100));
		Assert.Empty(this.view.Annotations);

		this.Drag(new(500, 300), new(700, 200));
		PdfAnnotation added = Assert.Single(this.view.Annotations);
		Assert.Equal((kind, 1, Colors.Purple, 4d), (added.Kind, added.Page, added.Color, added.Thickness));
		Assert.Equal(new Rect(500, 200, 100, 100), added.Bounds);
		Assert.Null(this.view.Editor.Draft);
	}

	/// <summary>
	/// The strokes made one after the other are one drawing, undone one by one; a second finger drops the one in progress.
	/// </summary>
	[Fact]
	public void Ink_JoinsStrokes_UndoneOneByOne()
	{
		this.view.AnnotationTool = PdfAnnotationTool.Ink;
		this.Drag(new(10, 10), new(50, 50), new(90, 10));
		this.Drag(new(100, 10), new(100, 50));
		Assert.Equal(2, Assert.Single(this.view.Annotations).Strokes.Count);

		Assert.True(this.view.Editor.Begin(1, new(200, 200), Reach));
		this.view.Editor.Move(new(250, 250));
		Assert.NotNull(this.view.Editor.Draft);
		this.view.Editor.Cancel();
		this.view.Editor.End();
		Assert.Equal(2, Assert.Single(this.view.Annotations).Strokes.Count);

		this.view.Annotations.Undo();
		Assert.Single(Assert.Single(this.view.Annotations).Strokes);
		this.view.Annotations.Undo();
		Assert.Empty(this.view.Annotations);
		Assert.False(this.view.Annotations.HasChanges);
	}

	/// <summary>
	/// The text under the finger is marked, also when it is read after the finger left; without text nothing is added.
	/// </summary>
	[Fact]
	public void Markup_WaitsForTheText()
	{
		var reading = new TaskCompletionSource<Func<Point, Point, IReadOnlyList<Rect>>?>();
		this.view.Editor.TextReader = _ => reading.Task;
		this.view.AnnotationTool = PdfAnnotationTool.Underline;
		this.Drag(new(50, 105), new(150, 105));
		Assert.Empty(this.view.Annotations);

		// The user goes on meanwhile
		this.view.AnnotationTool = PdfAnnotationTool.Ink;
		Assert.True(this.view.Editor.Begin(1, new(10, 10), Reach));

		// The continuation runs on another thread: no synchronization context in a test
		reading.SetResult((from, to) => [new Rect(from.X, 100, to.X - from.X, 12)]);
		SpinWait.SpinUntil(() => this.view.Annotations.Count > 0, TimeSpan.FromSeconds(10));
		PdfAnnotation mark = Assert.Single(this.view.Annotations);
		Assert.Equal(PdfAnnotationKind.Underline, mark.Kind);
		Assert.Equal(new Rect(50, 100, 100, 12), Assert.Single(mark.Areas));
		Assert.True(this.view.Editor.IsActive);

		this.view.AnnotationTool = PdfAnnotationTool.Underline;
		this.view.Editor.TextReader = _ => Task.FromResult<Func<Point, Point, IReadOnlyList<Rect>>?>((_, _) => []);
		this.Drag(new(50, 505), new(150, 505));
		Assert.Single(this.view.Annotations);
	}

	/// <summary>
	/// A note and a text ask their words to the app: added within the page; not added when the app gives none.
	/// </summary>
	[Fact]
	public void Texts_AskedToTheApp()
	{
		string? answer = null;
		this.view.AnnotationTextProvider = request => Task.FromResult(request.IsNew ? answer : request.Text + "!");
		this.view.AnnotationTool = PdfAnnotationTool.Note;
		this.Drag(new Point(595, 795));
		Assert.Empty(this.view.Annotations);

		answer = "A text long enough to need more than a line near the side of the page";
		this.Drag(new Point(595, 795));
		this.view.AnnotationTool = PdfAnnotationTool.FreeText;
		this.Drag(new Point(550, 790));
		Assert.Equal([PdfAnnotationKind.Note, PdfAnnotationKind.FreeText], this.view.Annotations.Select(a => a.Kind));
		Assert.All(this.view.Annotations, a => Assert.True(new Rect(0, 0, 600, 800).Contains(a.Bounds), $"{a.Kind} {a.Bounds}"));

		// Touched once it is selected, touched again its text is asked
		this.view.AnnotationTool = PdfAnnotationTool.None;
		PdfAnnotation text = this.view.Annotations.Last();
		this.view.Editor.Tap(1, text.Bounds.Center, Reach);
		Assert.Same(text, this.view.SelectedAnnotation);
		this.Drag(text.Bounds.Center);
		Assert.Equal(answer + "!", this.view.SelectedAnnotation!.Text);
	}

	/// <summary>
	/// The annotation selected is moved within the page and resized by its corner, the selection follows it; elsewhere the
	/// finger scrolls the pages, as on a locked one.
	/// </summary>
	[Fact]
	public void Selected_MovedAndResized()
	{
		PdfAnnotation shape = this.view.Annotations.Add(PdfAnnotation.Rectangle(1, new(100, 100, 80, 40)) with { FillColor = Colors.Red });
		Assert.False(this.view.Editor.Begin(1, new(140, 120), Reach));

		Assert.True(this.view.Editor.Tap(1, new(140, 120), Reach));
		this.Drag(new(140, 120), new(150, 125), new(-500, 170));
		Assert.Equal(new Rect(0, 150, 80, 40), this.view.SelectedAnnotation!.Bounds);

		this.Drag(new(82, 191), new(102, 201));
		Assert.Equal(new Rect(0, 150, 100, 50), Assert.Single(this.view.Annotations).Bounds);
		Assert.Same(this.view.Annotations.First(), this.view.SelectedAnnotation);
		Assert.False(this.view.Editor.Begin(1, new(400, 400), Reach));

		this.view.Annotations.Undo();
		this.view.Annotations.Undo();
		Assert.Equal(shape, this.view.SelectedAnnotation);
		this.view.Annotations.Update(shape with { IsLocked = true });
		Assert.False(this.view.Editor.Begin(1, new(140, 120), Reach));
		this.view.Annotations.Clear();
		Assert.Null(this.view.SelectedAnnotation);
	}

	/// <summary>
	/// The eraser removes what the finger crosses, also between two of its points, not the locked annotations nor a shape
	/// crossed only in its empty middle.
	/// </summary>
	[Fact]
	public void Eraser_RemovesWhatItCrosses()
	{
		this.view.Annotations.AddRange(
		[
			PdfAnnotation.Line(1, new(100, 0), new(100, 200)),
			PdfAnnotation.Line(1, new(200, 0), new(200, 200)) with { IsLocked = true },
			PdfAnnotation.Rectangle(1, new(20, 50, 700, 400)),
			PdfAnnotation.Line(2, new(100, 0), new(100, 200)),
		]);
		this.view.AnnotationTool = PdfAnnotationTool.Eraser;
		this.Drag(new(60, 100), new(300, 100));
		Assert.Equal([200d, 20d, 100d], this.view.Annotations.Select(a => a.Bounds.X));
	}

	/// <summary>
	/// The app that handles a touch stops the selection; in <see cref="PdfAnnotationMode.View"/> the touch is only told.
	/// </summary>
	[Fact]
	public void Tap_ToldToTheApp()
	{
		this.view.Annotations.Add(PdfAnnotation.Note(1, new(100, 100), "Hello"));
		List<string> touched = [];
		bool handled = true;
		this.view.AnnotationTapped += (_, e) =>
		{
			touched.Add(e.Annotation.Text);
			e.Handled = handled;
		};
		Assert.True(this.view.Editor.Tap(1, new(110, 110), Reach));
		Assert.Null(this.view.SelectedAnnotation);

		handled = false;
		this.view.AnnotationMode = PdfAnnotationMode.View;
		Assert.True(this.view.Editor.Tap(1, new(110, 110), Reach));
		Assert.Null(this.view.SelectedAnnotation);
		Assert.False(this.view.Editor.Tap(1, new(300, 300), Reach));
		Assert.Equal(["Hello", "Hello"], touched);
	}

	/// <summary>
	/// The changes undone and done again bring back each annotation in its place; a new document starts again.
	/// </summary>
	[Fact]
	public void Undo_BringsBackTheOrder()
	{
		PdfAnnotationCollection annotations = this.view.Annotations;
		PdfAnnotation[] added = [.. annotations.AddRange(Enumerable.Range(0, 4).Select(i => PdfAnnotation.Note(1 + (i / 3), new(i, 0), $"{i}")))];
		annotations.Remove(added[1]);
		annotations.Clear();
		Assert.True(annotations.Undo() && annotations.Undo());
		Assert.Equal(added, annotations);
		Assert.True(annotations.Redo());
		Assert.Equal(["0", "2", "3"], annotations.Select(a => a.Text));

		Assert.Throws<ArgumentException>(() => annotations.Add(PdfAnnotation.Note(3, new(0, 0), "No such page")));
		Assert.Throws<ArgumentException>(() => annotations.Update(added[0] with { Opacity = double.NaN }));
		this.view.SetLoading();
		Assert.True(annotations is { Count: 0, CanUndo: false, CanRedo: false, HasChanges: false });
	}

	/// <summary>
	/// The points told together draw the stroke once; what a gesture made is told to the views that draw later.
	/// </summary>
	[Fact]
	public void PointsTogether_DrawnOnce()
	{
		int drawn = 0;
		this.view.AnnotationTool = PdfAnnotationTool.Ink;
		Assert.True(this.view.Editor.Begin(1, new(10, 10), Reach));
		this.view.Editor.Changed += () => drawn++;
		this.view.Editor.MoveThrough([.. Enumerable.Range(1, 50).Select(i => new Point(10 + (5 * i), 10))]);
		Assert.Equal(1, drawn);

		this.view.Editor.End();
		Assert.Same(Assert.Single(this.view.Annotations), this.view.Editor.LastMade);
		this.view.Editor.Begin(1, new(10, 100), Reach);
		this.view.Editor.Cancel();
		Assert.Null(this.view.Editor.LastMade);
	}

	/// <summary>
	/// A long stroke grows by its end: what is already drawn is not made again, and at the end the drawing is the one seen
	/// under the finger. The points on a line are left out, the corners are not.
	/// </summary>
	[Fact]
	public void LongStroke_OnlyItsEndIsDrawnAgain()
	{
		// A spiral, then a corner
		Point[] finger =
		[
			.. Enumerable.Range(0, 4000).Select(i => new Point(300 + ((20 + (i * 0.05)) * Math.Cos(i * 0.01)), 300 + ((20 + (i * 0.05)) * Math.Sin(i * 0.01)))),
			.. Enumerable.Range(0, 200).Select(i => new Point(10 + i, 700)), .. Enumerable.Range(1, 100).Select(i => new Point(209, 700 - i)),
		];
		this.view.AnnotationTool = PdfAnnotationTool.Ink;
		Assert.True(this.view.Editor.Begin(1, finger[0], Reach));
		PdfAnnotationArt before = PdfAnnotationArt.Of(this.view.Editor.Draft!);
		int made = 0;
		foreach (Point point in finger.Skip(1))
		{
			this.view.Editor.Move(point);
			PdfAnnotationArt art = PdfAnnotationArt.Of(this.view.Editor.Draft!);
			made += art.Paths.Skip(art.SharedWith(before)).Sum(path => path.Steps.Count);
			before = art;
		}

		Assert.InRange(made, 1, finger.Length * 70);
		this.view.Editor.End();
		PdfAnnotation drawing = Assert.Single(this.view.Annotations);
		IReadOnlyList<Point> stroke = Assert.Single(drawing.Strokes);
		Assert.InRange(stroke.Count, 100, finger.Length * 3 / 4);
		Assert.All(finger, point => Assert.InRange(Enumerable.Range(1, stroke.Count - 1).Min(i => PdfAnnotationHit.DistanceTo(stroke[i - 1], stroke[i], point)), 0, Reach / 24));
		int corner = stroke.ToList().IndexOf(new(209, 700));
		Assert.InRange(stroke[corner - 1].Distance(stroke[corner + 1]), 1, 3);

		IReadOnlyList<PdfArtPath> whole = PdfAnnotationArt.Of(drawing).Paths;
		Assert.All(whole, path => Assert.InRange(path.Steps.Count, 2, 2 * PdfAnnotationArt.PieceSteps));
		Assert.Equal(whole.SelectMany(path => path.Steps), before.Paths.SelectMany(path => path.Steps));
	}

	/// <summary>
	/// A drawing dragged is the same one in another place until the finger leaves: then its points are there too.
	/// </summary>
	[Fact]
	public void DrawingDragged_MovesAtTheEnd()
	{
		PdfAnnotation drawing = this.view.Annotations.Add(PdfAnnotation.Ink(1, [[new(100, 100), new(140, 130), new(180, 100)]]));
		this.view.SelectedAnnotation = drawing;
		Assert.True(this.view.Editor.Begin(1, new(140, 110), Reach));
		this.view.Editor.MoveThrough([new(150, 130), new(160, 160)]);
		PdfAnnotationArt dragged = PdfAnnotationArt.Of(this.view.Editor.Draft!);
		Assert.Same(PdfAnnotationArt.Of(drawing).Paths, dragged.Paths);
		Assert.Equal(PdfAnnotationArt.Of(drawing).Bounds.Offset(20, 50), dragged.Bounds);
		Assert.Equal([new Point(200, 180)], PdfAnnotationEditor.HandlesOf(this.view.Editor.Draft!));

		this.view.Editor.End();
		PdfAnnotation moved = Assert.Single(this.view.Annotations);
		Assert.Equal([new(120, 150), new(160, 180), new(200, 150)], moved.Strokes[0]);
		Assert.Equal(dragged.Bounds, PdfAnnotationArt.Of(moved).Bounds);
		Assert.True(PdfAnnotationArt.Of(moved).Offset.IsEmpty);
	}

	/// <summary>
	/// The values a file or an app can give wrong: a color that is not a number is refused, an annotation of a size out of
	/// any page does not stop the finger, a long text marked is a few paths.
	/// </summary>
	[Fact]
	public void WrongOrLargeValues_DoNoHarm()
	{
		Assert.Throws<ArgumentException>(() => this.view.Annotations.Add(PdfAnnotation.Note(1, new(0, 0), "x") with { Color = new Color(float.NaN, 0, 0) }));

		this.view.SelectedAnnotation = this.view.Annotations.Add(PdfAnnotation.Rectangle(1, new(-999_900, 0, 1_000_000, 100)));
		Assert.True(this.view.Editor.Begin(1, new(60, 50), Reach));
		this.view.Editor.Move(new Point(-60, 50));
		this.view.Editor.End();

		var lines = PdfAnnotation.Markup(PdfAnnotationKind.Squiggly, 1, Enumerable.Range(0, 5000).Select(i => new Rect(0, i, 10_000, 14)));
		Assert.InRange(Assert.Single(PdfAnnotationArt.Of(lines).Paths).Steps.Count, 5000, 100_000);
	}

	/// <summary>
	/// A text breaks between its words within the width asked, a word too long for a line inside it.
	/// </summary>
	[Fact]
	public void Text_BreaksBetweenWords()
	{
		Assert.Equal(["one two", "three", "", "four"], PdfAnnotationText.Lines("one two three\n\nfour", 10, PdfAnnotationText.Measure("one two t", 10)));
		List<string> pieces = PdfAnnotationText.Lines(new string('m', 30), 10, 100);
		Assert.True(pieces.Count > 2 && string.Concat(pieces) == new string('m', 30) && pieces.All(piece => PdfAnnotationText.Measure(piece, 10) <= 100));
	}

	/// <summary>
	/// Makes a gesture on the first page.
	/// </summary>
	/// <param name="points">Its points; one for a touch.</param>
	private void Drag(params Point[] points)
	{
		Assert.True(this.view.Editor.Begin(1, points[0], Reach));
		foreach (Point point in points.Skip(1))
		{
			this.view.Editor.Move(point);
		}

		this.view.Editor.End();
	}
}
