// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationEditor.cs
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

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// Turns the gestures on the pages of a <see cref="PdfView"/> into annotations: the same on every platform, whose views
/// only give the points of the finger (on the page) and draw what is here (<see cref="ShownOn"/>, <see cref="Selected"/>).
/// </summary>
/// <param name="view">The view.</param>
internal sealed class PdfAnnotationEditor(PdfView view)
{
	/// <summary>
	/// The time within which a new stroke goes on with the drawing of the last one (a word by hand is one drawing).
	/// </summary>
	private const long SameDrawingMilliseconds = 1500;

	/// <summary>
	/// The strokes of a drawing at most: the next one starts another.
	/// </summary>
	private const int MaxStrokes = 300;

	/// <summary>
	/// The points of a drawing from which the next stroke starts another: a stroke added makes all the drawing again.
	/// </summary>
	private const int ManyPoints = 2000;

	/// <summary>
	/// The smallest shape drawn, in points: a smaller one was a touch.
	/// </summary>
	private const double SmallestShape = 4;

	/// <summary>
	/// The space kept between a text and the side of the page.
	/// </summary>
	private const double PageMargin = 8;

	/// <summary>
	/// What a gesture does.
	/// </summary>
	private enum Gesture
	{
		/// <summary>
		/// None in progress.
		/// </summary>
		None,

		/// <summary>
		/// Uses the tool.
		/// </summary>
		Tool,

		/// <summary>
		/// Moves the annotation selected.
		/// </summary>
		MoveSelected,

		/// <summary>
		/// Drags the corner of the annotation selected, or the end of a line.
		/// </summary>
		DragEnd,

		/// <summary>
		/// Drags the start of the line selected.
		/// </summary>
		DragStart,
	}

	/// <summary>
	/// The stroke in progress, or <see langword="null"/>.
	/// </summary>
	private PdfInkStroke? stroke;

	/// <summary>
	/// Whether <see cref="stroke"/> has points not drawn yet.
	/// </summary>
	private bool strokeGrew;

	/// <summary>
	/// Whether more points are coming, to draw all together.
	/// </summary>
	private bool together;

	/// <summary>
	/// The gesture in progress.
	/// </summary>
	private Gesture gesture;

	/// <summary>
	/// The tool of the gesture: the app may change it meanwhile.
	/// </summary>
	private PdfAnnotationTool tool;

	/// <summary>
	/// The page of the gesture.
	/// </summary>
	private int page;

	/// <summary>
	/// Where the gesture started.
	/// </summary>
	private Point start;

	/// <summary>
	/// Where the finger is.
	/// </summary>
	private Point last;

	/// <summary>
	/// How far the finger touches, in points of the page.
	/// </summary>
	private double reach;

	/// <summary>
	/// The last point the eraser passed on in the gesture, or <see langword="null"/>.
	/// </summary>
	private Point? erased;

	/// <summary>
	/// Whether the finger went away from where it started.
	/// </summary>
	private bool moved;

	/// <summary>
	/// The number of the gesture: the text of the page read for another one is dropped.
	/// </summary>
	private int gestureNumber;

	/// <summary>
	/// Gives the areas of the text between two points of the page of the gesture; <see langword="null"/> until it is read.
	/// </summary>
	private Func<Point, Point, IReadOnlyList<Rect>>? textAreas;

	/// <summary>
	/// The reading of the text of the page of the gesture, or <see langword="null"/>.
	/// </summary>
	private Task<Func<Point, Point, IReadOnlyList<Rect>>>? reading;

	/// <summary>
	/// The last drawing made by hand.
	/// </summary>
	private PdfAnnotation? lastDrawing;

	/// <summary>
	/// When <see cref="lastDrawing"/> was made.
	/// </summary>
	private long lastDrawingAt;

	/// <summary>
	/// Raised when what is drawn changed: the annotation in progress, or the one selected.
	/// </summary>
	public event Action? Changed;

	/// <summary>
	/// Gets the annotation in progress: a new one, or the one selected as it is dragged. The points of a stroke are in it
	/// only at the end; how it looks (<see cref="PdfAnnotationArt.Of"/>) follows the finger.
	/// </summary>
	public PdfAnnotation? Draft { get; private set; }

	/// <summary>
	/// Gets the annotation with the selection around it, as it is shown now; <see langword="null"/> without one.
	/// </summary>
	public PdfAnnotation? Selected
		=> view.AnnotationMode != PdfAnnotationMode.Edit || view.SelectedAnnotation is not { } selected ? null : this.Draft?.Id == selected.Id ? this.Draft : selected;

	/// <summary>
	/// Gets the annotation the last gesture made or changed, as it is in the collection; <see langword="null"/> when it was
	/// dropped. A view that draws the pages later than the gestures keeps it in sight meanwhile.
	/// </summary>
	public PdfAnnotation? LastMade { get; private set; }

	/// <summary>
	/// Gets a value indicating whether one finger uses a tool.
	/// </summary>
	public bool HasTool => view.AnnotationMode == PdfAnnotationMode.Edit && view.AnnotationTool != PdfAnnotationTool.None && view.State == PdfViewState.Loaded;

	/// <summary>
	/// Gets a value indicating whether a gesture is in progress.
	/// </summary>
	public bool IsActive => this.gesture != Gesture.None;

	/// <summary>
	/// Gets or sets what reads the text of a page (from 1) and gives the areas of the text between two of its points, one
	/// for each line; <see langword="null"/> on the platforms without text.
	/// </summary>
	public Func<int, Task<Func<Point, Point, IReadOnlyList<Rect>>?>>? TextReader { get; set; }

	/// <summary>
	/// Gets or sets what gives the size of a page (from 1).
	/// </summary>
	public Func<int, Size> PageSize { get; set; } = view.GetPageSize;

	/// <summary>
	/// Gives the points of the annotation selected that the user can drag.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The points on the page: the ends of a line, the bottom right corner of the others; none when it is not resized.</returns>
	public static IReadOnlyList<Point> HandlesOf(PdfAnnotation annotation)
	{
		if (!annotation.CanResize)
		{
			return [];
		}

		Rect bounds = annotation.Bounds;
		Point offset = PdfAnnotationArt.Of(annotation).Offset;
		return annotation.Kind is PdfAnnotationKind.Line or PdfAnnotationKind.Arrow ? [annotation.End, annotation.Start] : [new Point(bounds.Right + offset.X, bounds.Bottom + offset.Y)];
	}

	/// <summary>
	/// Gives the annotations of a page, without the one in progress.
	/// </summary>
	/// <param name="onPage">The page, from 1.</param>
	/// <returns>The annotations, from the bottom to the top.</returns>
	public IReadOnlyList<PdfAnnotation> StoredOn(int onPage) => view.AnnotationMode == PdfAnnotationMode.None ? [] : view.Annotations.OnPage(onPage);

	/// <summary>
	/// Gives the annotations to draw on a page, with the one in progress.
	/// </summary>
	/// <param name="onPage">The page, from 1.</param>
	/// <returns>The annotations, from the bottom to the top.</returns>
	public IReadOnlyList<PdfAnnotation> ShownOn(int onPage)
	{
		IReadOnlyList<PdfAnnotation> list = this.StoredOn(onPage);
		return this.Draft is not { } draft || draft.Page != onPage
			? list
			: list.Any(annotation => annotation.Id == draft.Id) ? [.. list.Select(annotation => annotation.Id == draft.Id ? draft : annotation)] : [.. list, draft];
	}

	/// <summary>
	/// A finger touches a page.
	/// </summary>
	/// <param name="onPage">The page, from 1.</param>
	/// <param name="point">The point on the page.</param>
	/// <param name="fingerReach">How far the finger touches, in points of the page.</param>
	/// <returns><see langword="true"/> when the gesture is of the annotations; otherwise it scrolls the pages.</returns>
	public bool Begin(int onPage, Point point, double fingerReach)
	{
		this.Cancel();
		if (view.AnnotationMode != PdfAnnotationMode.Edit || view.State != PdfViewState.Loaded || onPage < 1)
		{
			return false;
		}

		this.gesture = this.HasTool ? Gesture.Tool : this.GestureOnSelected(onPage, point, fingerReach);
		if (this.gesture == Gesture.None)
		{
			return false;
		}

		this.tool = view.AnnotationTool;
		this.page = onPage;
		this.start = this.last = this.gesture == Gesture.Tool ? this.OnPage(point) : point;
		this.reach = fingerReach;
		this.erased = null;
		this.moved = false;
		if (this.gesture == Gesture.Tool)
		{
			this.gestureNumber++;
			if (this.tool != PdfAnnotationTool.Eraser)
			{
				this.Use(this.start);
			}

			if (KindOf(this.tool) is { } kind && IsMarkup(kind))
			{
				this.ReadText(this.gestureNumber);
			}
		}

		return true;
	}

	/// <summary>
	/// The finger moves.
	/// </summary>
	/// <param name="point">The point on the page of the gesture, also outside it.</param>
	public void Move(Point point)
	{
		if (this.gesture == Gesture.None)
		{
			return;
		}

		if (this.gesture == Gesture.Tool)
		{
			point = this.OnPage(point);
		}

		// A finger never stays still: the annotation selected starts to move after a while, and so does the eraser, which
		// must not remove what the first of two fingers touches
		bool waits = this.gesture != Gesture.Tool || this.tool == PdfAnnotationTool.Eraser;
		if (!this.moved && point.Distance(this.start) < (waits ? this.reach / 4 : 0.01))
		{
			return;
		}

		this.moved = true;
		if (this.gesture == Gesture.Tool)
		{
			this.Use(point);
		}
		else if (view.SelectedAnnotation is { } selected)
		{
			try
			{
				this.Drag(selected, point);
			}
			catch (ArgumentException)
			{
				// Out of any page, for an annotation of a wrong size: it stays where it was
			}
		}
	}

	/// <summary>
	/// The finger moves through some points, told together by the system: drawn once.
	/// </summary>
	/// <param name="points">The points on the page of the gesture, also outside it.</param>
	public void MoveThrough(IReadOnlyList<Point> points)
	{
		ArgumentNullException.ThrowIfNull(points);
		if (points.Count > 1 && (this.gesture != Gesture.Tool || this.tool is not (PdfAnnotationTool.Ink or PdfAnnotationTool.Eraser)))
		{
			// Only where the finger is counts
			points = [points[^1]];
		}

		this.together = true;
		try
		{
			foreach (Point point in points)
			{
				this.Move(point);
			}
		}
		finally
		{
			this.together = false;
		}

		this.ShowStroke();
	}

	/// <summary>
	/// The finger leaves: what it drew is added, or the annotation selected changed.
	/// </summary>
	public void End()
	{
		Gesture ended = this.gesture;
		PdfAnnotation? draft = this.Draft;
		this.gesture = Gesture.None;
		if (ended == Gesture.None)
		{
			return;
		}

		if (ended != Gesture.Tool)
		{
			this.Draft = null;
			if (draft != null && view.Annotations.Find(draft.Id) is { } current)
			{
				if (PdfAnnotationArt.Of(draft).Offset is { IsEmpty: false } offset)
				{
					// Until now only how it looks was moved
					draft = current.MovedBy(offset.X, offset.Y);
				}

				this.LastMade = draft;
				this.LastMade = view.Annotations.Update(draft);
			}
			else if (!this.moved)
			{
				this.Tap(this.page, this.start, this.reach);
			}

			this.Changed?.Invoke();
			return;
		}

		switch (this.tool)
		{
			case PdfAnnotationTool.Note or PdfAnnotationTool.FreeText:
				this.AddText(this.tool == PdfAnnotationTool.Note, this.page, this.start, draft?.Bounds ?? Rect.Zero);
				break;
			case PdfAnnotationTool.Ink when draft != null:
				this.AddStroke(draft with { Strokes = [this.stroke?.Points ?? draft.Strokes[0]] });
				this.LastMade = this.lastDrawing;
				break;
			case PdfAnnotationTool.Eraser:
				if (!this.moved)
				{
					this.Erase(this.start, this.start);
				}

				break;
			default:
				if (KindOf(this.tool) is { } kind && IsMarkup(kind) && this.textAreas == null && this.reading != null)
				{
					this.MarkLater(this.Styled(new PdfAnnotation(kind, this.page)), this.reading, this.start, this.last);
					this.gestureNumber++;
					return;
				}

				if (draft != null && (draft.IsMarkup || Math.Max(draft.Bounds.Width, draft.Bounds.Height) >= SmallestShape))
				{
					this.LastMade = view.Annotations.Add(draft);
				}

				break;
		}

		this.Draft = null;
		this.Changed?.Invoke();
	}

	/// <summary>
	/// Drops the gesture in progress: a second finger, or the system took the touches.
	/// </summary>
	public void Cancel()
	{
		// The text read for the gesture is dropped too
		this.gestureNumber++;
		this.gesture = Gesture.None;
		this.stroke = null;
		this.strokeGrew = false;
		this.textAreas = null;
		this.reading = null;
		this.LastMade = null;
		if (this.Draft != null)
		{
			this.Draft = null;
			this.Changed?.Invoke();
		}
	}

	/// <summary>
	/// A touch on a page without tool: the annotation there is told to the app and, in <see cref="PdfAnnotationMode.Edit"/>,
	/// selected; the text of the one already selected is asked.
	/// </summary>
	/// <param name="onPage">The page, from 1.</param>
	/// <param name="point">The point on the page.</param>
	/// <param name="fingerReach">How far the finger touches, in points of the page.</param>
	/// <returns><see langword="true"/> when an annotation was touched.</returns>
	public bool Tap(int onPage, Point point, double fingerReach)
	{
		if (view.AnnotationMode == PdfAnnotationMode.None || view.State != PdfViewState.Loaded)
		{
			return false;
		}

		// Less than the finger: a touch between two annotations, or on a link near one, is not of them
		PdfAnnotation? touched = PdfAnnotationHit.At(view.Annotations.OnPage(onPage), point, fingerReach / 3);
		if (touched == null)
		{
			view.SelectedAnnotation = null;
			return false;
		}

		bool handled = view.OnAnnotationTapped(touched);
		if (handled || view.AnnotationMode != PdfAnnotationMode.Edit)
		{
			return true;
		}

		if (view.SelectedAnnotation?.Id != touched.Id)
		{
			view.SelectedAnnotation = view.Annotations.Find(touched.Id);
		}
		else if (touched is { IsLocked: false, Kind: PdfAnnotationKind.Note or PdfAnnotationKind.FreeText })
		{
			_ = this.EditTextAsync(touched);
		}

		return true;
	}

	/// <summary>
	/// Asks a new text for an annotation.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns><see langword="true"/> when the text changed.</returns>
	public async Task<bool> EditTextAsync(PdfAnnotation annotation)
	{
		int generation = view.Annotations.Generation;
		string? text = await view.RequestAnnotationTextAsync(new(annotation.Kind, annotation.Page, annotation.Text, false));
		if (text == null || generation != view.Annotations.Generation || view.Annotations.Find(annotation.Id) is not { } current || text == current.Text)
		{
			return false;
		}

		PdfAnnotation next = current with { Text = text };
		if (current.Kind == PdfAnnotationKind.FreeText)
		{
			// A text on one line stays on one while the page has room; a text on more lines keeps its width
			Rect bounds = current.Bounds;
			bool oneLine = PdfAnnotationText.Lines(current.Text, current.FontSize, bounds.Width - (2 * PdfAnnotationText.Padding)).Count <= 1;
			Size size = PdfAnnotationText.SizeOf(text, current.FontSize, oneLine ? this.WidthFrom(current.Page, bounds.X) : bounds.Width);
			next = next with { Bounds = new(bounds.X, bounds.Y, oneLine ? size.Width : bounds.Width, size.Height) };
		}

		view.Annotations.Update(next);
		return true;
	}

	/// <summary>
	/// Tells that what is drawn changed.
	/// </summary>
	public void Refresh() => this.Changed?.Invoke();

	/// <summary>
	/// Makes an annotation with the style asked by the app.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The annotation with its style.</returns>
	public PdfAnnotation Styled(PdfAnnotation annotation)
	{
		bool shape = annotation.Kind is PdfAnnotationKind.Rectangle or PdfAnnotationKind.Ellipse;
		return annotation with
		{
			Color = view.AnnotationColor ?? PdfAnnotation.DefaultColor(annotation.Kind),
			FillColor = shape || annotation.Kind == PdfAnnotationKind.FreeText ? view.AnnotationFillColor : null,
			Opacity = annotation.Kind == PdfAnnotationKind.Note ? 1 : view.AnnotationOpacity,
			Thickness = annotation.IsMarkup || annotation.Kind is PdfAnnotationKind.Note or PdfAnnotationKind.FreeText ? 0 : view.AnnotationThickness,
			FontSize = view.AnnotationFontSize,
			Author = string.IsNullOrEmpty(view.AnnotationAuthor) ? null : view.AnnotationAuthor,
		};
	}

	/// <summary>
	/// Gives the kind of annotation a tool makes.
	/// </summary>
	/// <param name="tool">The tool.</param>
	/// <returns>The kind, or <see langword="null"/>.</returns>
	private static PdfAnnotationKind? KindOf(PdfAnnotationTool tool)
		=> tool is PdfAnnotationTool.None or PdfAnnotationTool.Eraser ? null : (PdfAnnotationKind)((int)tool - 1);

	/// <summary>
	/// Tells whether a kind marks a text.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	private static bool IsMarkup(PdfAnnotationKind kind) => kind <= PdfAnnotationKind.Squiggly;

	/// <summary>
	/// Gives what a finger does on the annotation selected.
	/// </summary>
	/// <param name="onPage">The page, from 1.</param>
	/// <param name="point">The point on the page.</param>
	/// <param name="fingerReach">How far the finger touches.</param>
	/// <returns>The gesture, or none when the finger is elsewhere.</returns>
	private Gesture GestureOnSelected(int onPage, Point point, double fingerReach)
	{
		if (view.SelectedAnnotation is not { CanMove: true } selected || selected.Page != onPage)
		{
			return Gesture.None;
		}

		IReadOnlyList<Point> handles = HandlesOf(selected);
		int nearest = handles.Count == 2 && handles[1].Distance(point) < handles[0].Distance(point) ? 1 : 0;
		if (handles.Count > 0 && handles[nearest].Distance(point) <= fingerReach)
		{
			return nearest == 0 ? Gesture.DragEnd : Gesture.DragStart;
		}

		return PdfAnnotationArt.Of(selected).Bounds.Inflate(fingerReach / 3, fingerReach / 3).Contains(point) ? Gesture.MoveSelected : Gesture.None;
	}

	/// <summary>
	/// Uses the tool at a point.
	/// </summary>
	/// <param name="point">The point on the page.</param>
	private void Use(Point point)
	{
		Point from = this.last;
		this.last = point;
		Rect box = new(Math.Min(this.start.X, point.X), Math.Min(this.start.Y, point.Y), Math.Abs(point.X - this.start.X), Math.Abs(point.Y - this.start.Y));
		switch (this.tool)
		{
			case PdfAnnotationTool.Eraser:
				this.Erase(from, point);
				return;
			case PdfAnnotationTool.Note:
				return;
			case PdfAnnotationTool.Ink:
				if (this.stroke == null)
				{
					this.Draft = this.Styled(new PdfAnnotation(PdfAnnotationKind.Ink, this.page) { Strokes = [[point]] });
					this.stroke = new(PdfAnnotationArt.Opaque(this.Draft.Color)!, this.Draft.Thickness, this.reach);
				}

				this.strokeGrew |= this.stroke.Add(point);
				if (!this.together)
				{
					this.ShowStroke();
				}

				return;
			case PdfAnnotationTool.FreeText:
				// The box of the text while it is drawn
				if (Math.Max(box.Width, box.Height) >= SmallestShape)
				{
					this.Draft = new PdfAnnotation(PdfAnnotationKind.FreeText, this.page) { Bounds = box, Color = Colors.Gray, Thickness = 0.75 };
					this.Changed?.Invoke();
				}

				return;
			case PdfAnnotationTool.Rectangle or PdfAnnotationTool.Ellipse:
				this.SetDraft(new PdfAnnotation(KindOf(this.tool)!.Value, this.page) { Bounds = box });
				return;
			case PdfAnnotationTool.Line or PdfAnnotationTool.Arrow:
				this.SetDraft(new PdfAnnotation(KindOf(this.tool)!.Value, this.page) { Start = this.start, End = point });
				return;
			default:
				this.MarkText();
				return;
		}
	}

	/// <summary>
	/// Shows the stroke in progress with its last points.
	/// </summary>
	private void ShowStroke()
	{
		if (this.strokeGrew && this.stroke != null && this.Draft != null)
		{
			// Another annotation, for the views that keep what they drew
			this.strokeGrew = false;
			this.Draft = this.Draft with { };
			PdfAnnotationArt.Set(this.Draft, this.stroke);
			this.Changed?.Invoke();
		}
	}

	/// <summary>
	/// Shows an annotation in progress.
	/// </summary>
	/// <param name="annotation">The annotation, without its style.</param>
	private void SetDraft(PdfAnnotation annotation)
	{
		this.Draft = this.Styled(annotation);
		this.Changed?.Invoke();
	}

	/// <summary>
	/// Marks the text between the start of the gesture and the finger, once it is read.
	/// </summary>
	private void MarkText()
	{
		if (this.textAreas == null || KindOf(this.tool) is not { } kind)
		{
			return;
		}

		IReadOnlyList<Rect> areas = AreasOf(this.textAreas, this.start, this.last);
		if (areas.Count > 0)
		{
			this.SetDraft(new PdfAnnotation(kind, this.page) { Areas = areas });
		}
		else if (this.Draft != null)
		{
			this.Draft = null;
			this.Changed?.Invoke();
		}
	}

	/// <summary>
	/// Reads the text of the page of the gesture, then marks it under the finger.
	/// </summary>
	/// <param name="number">The number of the gesture.</param>
	private async void ReadText(int number)
	{
		this.reading = this.ReadTextAsync(this.page);
		Func<Point, Point, IReadOnlyList<Rect>> areas = await this.reading;
		if (number == this.gestureNumber)
		{
			this.textAreas = areas;
			this.MarkText();
		}
	}

	/// <summary>
	/// Reads the text of a page.
	/// </summary>
	/// <param name="onPage">The page, from 1.</param>
	/// <returns>Gives the areas between two points of the page; none for a page without text.</returns>
	private async Task<Func<Point, Point, IReadOnlyList<Rect>>> ReadTextAsync(int onPage)
	{
		Func<Point, Point, IReadOnlyList<Rect>>? areas = null;
		if (this.TextReader != null)
		{
			try
			{
				areas = await this.TextReader(onPage);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// A page whose text cannot be read: nothing to mark
			}
		}

		return areas ?? ((_, _) => []);
	}

	/// <summary>
	/// Marks a text when it is read: the finger already left, and the user can go on with something else meanwhile.
	/// </summary>
	/// <param name="mark">The annotation, without its areas.</param>
	/// <param name="text">The reading.</param>
	/// <param name="from">Where the gesture started.</param>
	/// <param name="to">Where it ended.</param>
	private async void MarkLater(PdfAnnotation mark, Task<Func<Point, Point, IReadOnlyList<Rect>>> text, Point from, Point to)
	{
		int generation = view.Annotations.Generation;
		IReadOnlyList<Rect> areas = AreasOf(await text, from, to);
		if (areas.Count > 0 && generation == view.Annotations.Generation)
		{
			view.Annotations.Add(mark with { Areas = areas });
		}
	}

	/// <summary>
	/// Gives the areas of a text to mark.
	/// </summary>
	/// <param name="text">Gives the areas between two points.</param>
	/// <param name="from">The first point.</param>
	/// <param name="to">The second point.</param>
	/// <returns>The areas that can be seen.</returns>
	private static IReadOnlyList<Rect> AreasOf(Func<Point, Point, IReadOnlyList<Rect>> text, Point from, Point to) => [.. text(from, to).Where(area => area.Width > 0 && area.Height > 0)];

	/// <summary>
	/// Drags the annotation selected.
	/// </summary>
	/// <param name="selected">The annotation, as it was at the start.</param>
	/// <param name="point">The finger.</param>
	private void Drag(PdfAnnotation selected, Point point)
	{
		Size size = this.PageSize(this.page);
		Rect bounds = selected.Bounds;
		if (this.gesture == Gesture.MoveSelected)
		{
			double x = Within(point.X - this.start.X, bounds.Left, bounds.Right, size.Width);
			double y = Within(point.Y - this.start.Y, bounds.Top, bounds.Bottom, size.Height);
			if (selected.Kind == PdfAnnotationKind.Ink)
			{
				// Its points only at the end: they can be thousands. Its handle follows how it looks
				if (Math.Max(Math.Max(Math.Abs(bounds.Left + x), Math.Abs(bounds.Right + x)), Math.Max(Math.Abs(bounds.Top + y), Math.Abs(bounds.Bottom + y))) > PdfAnnotation.MaxCoordinate)
				{
					return;
				}

				this.Draft = selected with { };
				PdfAnnotationArt.SetMoved(this.Draft, selected, x, y);
			}
			else
			{
				this.Draft = selected.MovedBy(x, y);
			}
		}
		else if (selected.Kind is PdfAnnotationKind.Line or PdfAnnotationKind.Arrow)
		{
			Point end = this.OnPage(point);
			this.Draft = this.gesture == Gesture.DragEnd ? selected with { End = end } : selected with { Start = end };
		}
		else
		{
			// The corner follows the finger, from where it was touched
			double least = Math.Min(PdfAnnotation.MinimumSide, size.Width > 0 ? size.Width : PdfAnnotation.MinimumSide);
			Point corner = this.OnPage(new(bounds.Right + point.X - this.start.X, bounds.Bottom + point.Y - this.start.Y));
			double width = Math.Max(least, corner.X - bounds.X), height = Math.Max(least, corner.Y - bounds.Y);
			if (selected.Kind == PdfAnnotationKind.FreeText)
			{
				// Never lower than its lines
				width = Math.Max(width, selected.FontSize + (2 * PdfAnnotationText.Padding));
				height = Math.Max(height, PdfAnnotationText.SizeOf(selected.Text, selected.FontSize, width).Height);
			}

			this.Draft = selected.ResizedTo(new(bounds.X, bounds.Y, width, height));
		}

		this.Changed?.Invoke();
	}

	/// <summary>
	/// Keeps a movement within the page.
	/// </summary>
	/// <param name="distance">The movement.</param>
	/// <param name="from">The first side of the annotation.</param>
	/// <param name="to">The last side of the annotation.</param>
	/// <param name="page">The side of the page; 0 when not known.</param>
	/// <returns>The movement.</returns>
	private static double Within(double distance, double from, double to, double page)
		=> page <= 0 || to - from > page ? distance : Math.Clamp(distance, Math.Min(0, -from), Math.Max(0, page - to));

	/// <summary>
	/// Gives a point within the page of the gesture.
	/// </summary>
	/// <param name="point">The point.</param>
	/// <returns>The nearest point on the page.</returns>
	private Point OnPage(Point point)
	{
		Size size = this.PageSize(this.page);
		return size.Width <= 0 || size.Height <= 0 ? point : new(Math.Clamp(point.X, 0, size.Width), Math.Clamp(point.Y, 0, size.Height));
	}

	/// <summary>
	/// Removes the annotations under the finger, from a point to another.
	/// </summary>
	/// <param name="from">Where the finger was.</param>
	/// <param name="to">Where it is.</param>
	private void Erase(Point from, Point to)
	{
		// The finger touches less than its reach: what is near is not removed
		double around = this.reach / 3;
		int steps = Math.Clamp((int)Math.Ceiling(from.Distance(to) / Math.Max(around, 0.1)), 1, 100);
		for (int i = 0; i <= steps; i++)
		{
			Point point = new(from.X + ((to.X - from.X) * i / steps), from.Y + ((to.Y - from.Y) * i / steps));
			if (i == 0 && point == this.erased)
			{
				// Where the last movement ended
				continue;
			}

			this.erased = point;
			foreach (PdfAnnotation annotation in view.Annotations.OnPage(this.page))
			{
				if (!annotation.IsLocked && PdfAnnotationHit.Touches(annotation, point, around))
				{
					view.Annotations.Remove(annotation);
				}
			}
		}
	}

	/// <summary>
	/// Adds a stroke: to the last drawing when it was made just now with the same pen, otherwise as a new one.
	/// </summary>
	/// <param name="draft">The stroke.</param>
	private void AddStroke(PdfAnnotation draft)
	{
		this.stroke = null;
		long now = Environment.TickCount64;
		bool goesOn = this.lastDrawing is { } drawing && ReferenceEquals(view.Annotations.Find(drawing.Id), drawing)
			&& now - this.lastDrawingAt < SameDrawingMilliseconds && drawing.Page == draft.Page
			&& drawing.Strokes.Count < MaxStrokes && drawing.Strokes.Sum(stroke => stroke.Count) < ManyPoints
			&& drawing.Color.Equals(draft.Color) && drawing.Thickness.Equals(draft.Thickness) && drawing.Opacity.Equals(draft.Opacity);
		this.lastDrawing = goesOn
			? view.Annotations.Update(this.lastDrawing! with { Strokes = [.. this.lastDrawing.Strokes, .. draft.Strokes] })
			: view.Annotations.Add(draft);
		this.lastDrawingAt = now;
	}

	/// <summary>
	/// Asks the text of a new note, or of a new text on the page, and adds it.
	/// </summary>
	/// <param name="note">Whether it is a note.</param>
	/// <param name="onPage">The page, from 1.</param>
	/// <param name="point">Where the finger touched.</param>
	/// <param name="box">The box drawn; empty for a touch.</param>
	private async void AddText(bool note, int onPage, Point point, Rect box)
	{
		int generation = view.Annotations.Generation;
		Size size = this.PageSize(onPage);
		PdfAnnotationKind kind = note ? PdfAnnotationKind.Note : PdfAnnotationKind.FreeText;
		PdfAnnotation annotation = this.Styled(new PdfAnnotation(kind, onPage));
		string? text = await view.RequestAnnotationTextAsync(new(kind, onPage, string.Empty, true));
		if (text == null || (!note && string.IsNullOrWhiteSpace(text)) || generation != view.Annotations.Generation)
		{
			return;
		}

		if (note)
		{
			// The finger in the middle of the icon, all of it on the page
			const double side = PdfAnnotation.NoteSize;
			double x = point.X - (side / 2), y = point.Y - (side / 2);
			box = new(Math.Clamp(x, 0, Math.Max(0, size.Width > 0 ? size.Width - side : x)), Math.Clamp(y, 0, Math.Max(0, size.Height > 0 ? size.Height - side : y)), side, side);
		}
		else
		{
			double fontSize = annotation.FontSize;
			if (box.Width < fontSize * 2)
			{
				// Near the right side of the page the text starts before the finger
				double x = size.Width > 0 ? Math.Max(0, Math.Min(point.X, size.Width - PageMargin - Math.Min(size.Width / 3, PdfAnnotationText.SizeOf(text, fontSize, size.Width).Width))) : point.X;
				box = new(x, point.Y, 0, 0);
			}

			Size needed = PdfAnnotationText.SizeOf(text, fontSize, box.Width > 0 ? box.Width : this.WidthFrom(onPage, box.X));
			box = new(box.X, box.Y, box.Width > 0 ? box.Width : needed.Width, Math.Max(box.Height, needed.Height));
			if (size.Height > 0 && box.Bottom > size.Height)
			{
				box = box with { Y = Math.Max(0, size.Height - box.Height) };
			}
		}

		view.Annotations.Add(annotation with { Bounds = box, Text = text });
	}

	/// <summary>
	/// Gives the room for a text up to the right side of the page.
	/// </summary>
	/// <param name="onPage">The page, from 1.</param>
	/// <param name="x">Where the text starts.</param>
	/// <returns>The width.</returns>
	private double WidthFrom(int onPage, double x)
	{
		Size size = this.PageSize(onPage);
		return size.Width > 0 ? Math.Max(PdfAnnotation.MinimumSide * 3, size.Width - PageMargin - x) : 300;
	}
}
