// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentView.Annotations.cs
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

using CoreGraphics;
using Foundation;
using PdfKit;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Text;
using UIKit;
using Annotation = Plugin.Maui.AdvancedPdf.Annotations.PdfAnnotation;
using NativeAnnotation = PdfKit.PdfAnnotation;

namespace Plugin.Maui.AdvancedPdf.Platforms.iOS;

/// <summary>
/// The annotations of <see cref="PdfDocumentView"/>: put on the pages of PDFKit in place of the ones it read from the file
/// (<see cref="PdfArtAnnotation"/>), page by page as they come in view; the one in progress and the frame of the one
/// selected are drawn by a view over the pages.
/// </summary>
public sealed partial class PdfDocumentView
{
	/// <summary>
	/// How far a finger touches an annotation, in points of the screen.
	/// </summary>
	private const double FingerReach = 22;

	/// <summary>
	/// The seconds the annotation just made stays over the pages, until PDFKit draws it.
	/// </summary>
	private const double HandOverSeconds = 0.35;

	/// <summary>
	/// The kinds of PDFKit that the library draws instead, with the windows of their texts.
	/// </summary>
	private static readonly HashSet<string> Replaced = new(StringComparer.Ordinal)
	{
		"Highlight", "Underline", "StrikeOut", "Squiggly", "Ink", "Text", "FreeText", "Square", "Circle", "Line", "Popup",
	};

	/// <summary>
	/// The annotations put on the pages of PDFKit, by page (from 1), and the ones they took the place of.
	/// </summary>
	private readonly Dictionary<int, (List<PdfArtAnnotation> Shown, List<NativeAnnotation> Replaced)> annotatedPages = [];

	/// <summary>
	/// The view of the annotation in progress and of the selection.
	/// </summary>
	private AnnotationOverlay? overlay;

	/// <summary>
	/// The recognizer of the gestures on the annotations.
	/// </summary>
	private AnnotationRecognizer? annotationRecognizer;

	/// <summary>
	/// What gives the annotations and takes the gestures on them; <see langword="null"/> when they are not shown.
	/// </summary>
	private PdfAnnotationEditor? editor;

	/// <summary>
	/// The annotations of the view.
	/// </summary>
	private PdfAnnotationCollection? annotations;

	/// <summary>
	/// The annotation of <see cref="annotations"/> dragged now, not drawn by PDFKit.
	/// </summary>
	private string? draggedId;

	/// <summary>
	/// The scroll view that waits for the recognizer of the annotations.
	/// </summary>
	private UIScrollView? waitingScroll;

	/// <summary>
	/// Gets a value indicating whether the annotations are drawn over the pages: PDFKit refuses to change the ones of a
	/// document whose password does not allow it, also when they are only shown.
	/// </summary>
	private bool DrawsOver => this.pdfView.Document is { AllowsCommenting: false };

	/// <summary>
	/// Shows the annotations of an editor and gives it the gestures, or gives the pages back to PDFKit.
	/// </summary>
	/// <param name="next">The editor, or <see langword="null"/>.</param>
	/// <param name="collection">Its annotations.</param>
	/// <param name="closing">Whether the view goes away with its document.</param>
	internal void SetEditor(PdfAnnotationEditor? next, PdfAnnotationCollection? collection, bool closing = false)
	{
		if (!ReferenceEquals(this.editor, next))
		{
			if (this.editor != null)
			{
				this.editor.Cancel();
				this.editor.Changed -= this.OnEditorChanged;
			}

			this.editor = next;
			this.annotations = collection;
			this.draggedId = null;
			this.annotationRecognizer?.Forget();
			if (closing)
			{
				// The document goes away with the view: its pages are not touched
				this.annotatedPages.Clear();
			}
			else if (next == null)
			{
				this.RestoreAnnotations();
			}
			else
			{
				next.Changed += this.OnEditorChanged;
				this.CreateAnnotationViews();
				this.ShowAnnotations();
			}
		}

		this.ApplyAnnotationTool();
		this.OnEditorChanged();
	}

	/// <summary>
	/// The annotations of a page changed.
	/// </summary>
	/// <param name="page">The page, from 1; 0 for every page.</param>
	internal void RefreshAnnotations(int page)
	{
		if (this.editor == null)
		{
			return;
		}

		if (page == 0)
		{
			foreach (int known in this.annotatedPages.Keys.ToList())
			{
				this.PutAnnotations(known);
			}

			this.ShowAnnotations();
		}
		else if (this.annotatedPages.ContainsKey(page) || this.VisiblePageNumbers().Contains(page))
		{
			this.PutAnnotations(page);
		}

		this.RefreshOverlay();
	}

	/// <summary>
	/// Puts the annotations on a page that is drawn out of the view (a thumbnail), when they are not there yet.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	internal void PrepareAnnotations(int page)
	{
		if (this.editor != null && !this.annotatedPages.ContainsKey(page))
		{
			this.PutAnnotations(page);
		}
	}

	/// <summary>
	/// Gives the annotations of a page that this view draws and PDFKit does not, because the document is protected.
	/// </summary>
	/// <param name="number">The page, from 1.</param>
	/// <returns>The annotations, from the bottom to the top; none when PDFKit draws them all.</returns>
	internal IReadOnlyList<Annotation> DrawnOver(int number)
	{
		if (!this.DrawsOver || this.editor == null || this.annotations == null || this.PageOf(number) is not { } page)
		{
			return [];
		}

		// The ones as they are in the file are drawn by PDFKit
		HashSet<Annotation> natives = page.DisplaysAnnotations ? new(this.annotations.ReadOn(number).Select(origin => origin.Annotation), ReferenceEqualityComparer.Instance) : [];
		return [.. this.annotations.OnPage(number).Where(annotation => annotation.Id != this.draggedId && !natives.Contains(annotation))];
	}

	/// <summary>
	/// Reads the text of a page once, for a gesture that marks it.
	/// </summary>
	/// <param name="pageNumber">The page, from 1.</param>
	/// <returns>Gives the areas between two points of the page, as <see cref="TextAreas"/>; <see langword="null"/> without the page.</returns>
	internal Func<Point, Point, IReadOnlyList<Rect>>? ReadTextAreas(int pageNumber)
	{
		if (this.PageOf(pageNumber) is not { } page)
		{
			return null;
		}

		string text = page.Text ?? string.Empty;
		return (from, to) => TextAreas(page, text, from, to);
	}

	/// <summary>
	/// Gives the areas of the text between two points of a page.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="text">Its text.</param>
	/// <param name="from">The first point, on the page as seen.</param>
	/// <param name="to">The second point; the same as the first one for the word there.</param>
	/// <returns>One area for each line, from the start of a word to the end of one.</returns>
	private static IReadOnlyList<Rect> TextAreas(PdfPage page, string text, Point from, Point to)
	{
		PdfPageSpace space = SpaceOf(page);
		(double x1, double y1) = space.ToUser(from.X, from.Y);
		(double x2, double y2) = space.ToUser(to.X, to.Y);
		PdfSelection? selection = from == to ? page.SelectWord(new CGPoint(x1, y1)) : page.GetSelection(new CGPoint(x1, y1), new CGPoint(x2, y2));
		if (selection == null || selection.GetNumberOfTextRanges(page) == 0)
		{
			return [];
		}

		// Whole words, as on the other platforms: PDFKit starts from the letter under the finger
		NSRange first = selection.GetRange(0, page);
		NSRange last = selection.GetRange(selection.GetNumberOfTextRanges(page) - 1, page);
		int start = PdfTextSelection.WordAt(text, (int)first.Location).Start;
		int end = Math.Max(PdfTextSelection.WordAt(text, (int)(last.Location + last.Length) - 1).End, (int)(last.Location + last.Length));
		return LinesOf(page.GetSelection(new NSRange(start, end - start)) ?? selection, page, space);
	}

	/// <summary>
	/// Gives the text selected with PDFKit.
	/// </summary>
	/// <returns>Its pages, from 1, with one area for each line.</returns>
	internal IReadOnlyList<(int Page, IReadOnlyList<Rect> Areas)> GetSelectionAreas()
	{
		PdfDocument? document = this.pdfView.Document;
		PdfSelection? selection = this.pdfView.CurrentSelection;
		return document == null || selection == null
			? []
			: [.. selection.Pages.Select(page => ((int)document.GetPageIndex(page) + 1, LinesOf(selection, page, SpaceOf(page))))];
	}

	/// <summary>
	/// Gives the lines of a selection on a page.
	/// </summary>
	/// <param name="selection">The selection.</param>
	/// <param name="page">The page.</param>
	/// <param name="space">The space of the page.</param>
	/// <returns>One area for each line, on the page as seen.</returns>
	private static IReadOnlyList<Rect> LinesOf(PdfSelection selection, PdfPage page, PdfPageSpace space)
		=>
		[
			.. selection.SelectionsByLine()
				.Where(line => line.Pages.Any(other => other.Handle == page.Handle))
				.Select(line => line.GetBoundsForPage(page))
				.Where(bounds => bounds.Width > 0 && bounds.Height > 0)
				.Select(bounds => space.ToDisplay(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom))
				.Select(area => new Rect(area.X, area.Y, area.Width, area.Height)),
		];

	/// <summary>
	/// Gives the kind of an annotation of PDFKit, by its name: some kinds have no value in the bindings.
	/// </summary>
	/// <param name="native">The annotation.</param>
	/// <returns>The kind, as in the PDF.</returns>
	private static string TypeOf(NativeAnnotation native) => native.ValueForKey(new NSString("type"))?.ToString()?.TrimStart('/') ?? string.Empty;

	/// <summary>
	/// Gives the annotations of PDFKit that the library read too, and draws: one it could not read stays of PDFKit.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="places">The places of the ones read, in the order of the file.</param>
	/// <returns>The annotations.</returns>
	private static List<NativeAnnotation> ReadToo(PdfPage page, IReadOnlyList<int> places)
	{
		NativeAnnotation[] all = [.. page.Annotations.Where(native => native is not PdfArtAnnotation)];
		if (places.All(place => place < all.Length && Replaced.Contains(TypeOf(all[place]))))
		{
			// The notes on the notes go with them
			return [.. all.Where((native, i) => places.Contains(i) || TypeOf(native) == "Popup")];
		}

		// Another order than the one of the file: all of the kinds the library draws
		return [.. all.Where(native => Replaced.Contains(TypeOf(native)))];
	}

	/// <summary>
	/// Takes an annotation off a page.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <param name="annotation">The annotation.</param>
	private static void Remove(PdfPage page, NativeAnnotation annotation)
	{
		// Hidden first: PDFKit goes on showing what it drew of an annotation no longer on the page
		annotation.ShouldDisplay = false;
		page.RemoveAnnotation(annotation);
	}

	/// <summary>
	/// Gives a page of the document.
	/// </summary>
	/// <param name="number">The page, from 1.</param>
	/// <returns>The page, or <see langword="null"/>.</returns>
	private PdfPage? PageOf(int number)
		=> this.pdfView.Document is { } document && number >= 1 && number <= (int)document.PageCount ? document.GetPage(number - 1) : null;

	/// <summary>
	/// Tells whether PDFKit must not draw the annotations of a page: one of the file was changed or removed. A page with
	/// something else to show (a field, a stamp) keeps them all, also as they were.
	/// </summary>
	/// <param name="number">The page, from 1.</param>
	/// <param name="page">The page.</param>
	/// <returns><see langword="true"/> to hide them.</returns>
	private bool HidesNatives(int number, PdfPage page)
		=> this.annotations != null
			&& this.annotations.ReadOn(number).Any(origin => origin.Annotation.Id == this.draggedId || !ReferenceEquals(this.annotations.Find(origin.Annotation.Id), origin.Annotation))
			&& page.Annotations.All(native => TypeOf(native) is var type && (type == "Link" || Replaced.Contains(type)));

	/// <summary>
	/// Gives the pages in view.
	/// </summary>
	/// <returns>The pages, from 1.</returns>
	private List<int> VisiblePageNumbers()
		=> this.pdfView.Document is { } document ? [.. this.pdfView.VisiblePages.Select(page => (int)document.GetPageIndex(page) + 1)] : [];

	/// <summary>
	/// Puts the annotations on the pages that came in view.
	/// </summary>
	private void ShowAnnotations()
	{
		if (this.editor == null || this.measuring)
		{
			return;
		}

		foreach (int page in this.VisiblePageNumbers())
		{
			this.PrepareAnnotations(page);
		}
	}

	/// <summary>
	/// Makes a page of PDFKit show the annotations as they are now, but the one dragged: only what changed is put again.
	/// </summary>
	/// <param name="number">The page, from 1.</param>
	private void PutAnnotations(int number)
	{
		if (this.annotations == null || this.PageOf(number) is not { } page)
		{
			return;
		}

		if (this.DrawsOver)
		{
			// Nothing to put there: this view draws, over a page without the annotations of PDFKit when one of them changed
			this.annotatedPages[number] = ([], []);
			bool natives = !this.HidesNatives(number, page);
			if (page.DisplaysAnnotations != natives)
			{
				page.DisplaysAnnotations = natives;
			}

			return;
		}

		if (!this.annotatedPages.TryGetValue(number, out (List<PdfArtAnnotation> Shown, List<NativeAnnotation> Replaced) state))
		{
			state = ([], []);
			this.annotatedPages[number] = state;
		}

		// The ones PDFKit read, once the library read them too: a file it cannot read keeps those of PDFKit
		if (state.Replaced.Count == 0 && this.annotations.ReadOn(number) is { Count: > 0 } read)
		{
			foreach (NativeAnnotation native in ReadToo(page, [.. read.Select(origin => origin.Index)]))
			{
				Remove(page, native);
				state.Replaced.Add(native);
			}
		}

		PdfPageSpace space = SpaceOf(page);
		Rect seen = new(0, 0, space.DisplaySize.Width, space.DisplaySize.Height);
		List<Annotation> wanted = [.. this.annotations.OnPage(number).Where(annotation => annotation.Id != this.draggedId && PdfAnnotationArt.Of(annotation).Bounds.IntersectsWith(seen))];

		// Only the ones that went away and the new ones: the others stay as they are drawn
		var kept = new HashSet<Annotation>(wanted, ReferenceEqualityComparer.Instance);
		var known = new Dictionary<Annotation, PdfArtAnnotation>(ReferenceEqualityComparer.Instance);
		foreach (PdfArtAnnotation shown in state.Shown)
		{
			if (kept.Contains(shown.Source))
			{
				known[shown.Source] = shown;
			}
			else
			{
				Remove(page, shown);
			}
		}

		// PDFKit puts each one over the others: the ones that must stay over it follow, when they touch it
		state.Shown.Clear();
		List<Rect> raised = [];
		foreach (Annotation annotation in wanted)
		{
			Rect area = PdfAnnotationArt.Of(annotation).Bounds;
			PdfArtAnnotation? shown = known.GetValueOrDefault(annotation);
			if (shown == null || raised.Exists(area.IntersectsWith))
			{
				if (shown != null)
				{
					Remove(page, shown);
				}

				shown = new PdfArtAnnotation(annotation, space);
				page.AddAnnotation(shown);
				raised.Add(area);
			}

			state.Shown.Add(shown);
		}
	}

	/// <summary>
	/// Gives the pages back to PDFKit, with the annotations it read.
	/// </summary>
	private void RestoreAnnotations()
	{
		foreach ((int number, (List<PdfArtAnnotation> shown, List<NativeAnnotation> replaced)) in this.annotatedPages)
		{
			if (this.PageOf(number) is not { } page)
			{
				continue;
			}

			if (!page.DisplaysAnnotations)
			{
				page.DisplaysAnnotations = true;
			}

			shown.ForEach(annotation => Remove(page, annotation));
			foreach (NativeAnnotation native in replaced)
			{
				native.ShouldDisplay = true;
				page.AddAnnotation(native);
			}
		}

		this.annotatedPages.Clear();
	}

	/// <summary>
	/// Makes the view over the pages and the recognizer, the first time.
	/// </summary>
	private void CreateAnnotationViews()
	{
		if (this.overlay != null)
		{
			return;
		}

		this.overlay = new AnnotationOverlay(this) { Frame = Bounds };
		InsertSubviewBelow(this.overlay, this.nightOverlay);
		this.annotationRecognizer = new AnnotationRecognizer(this);
		AddGestureRecognizer(this.annotationRecognizer);
	}

	/// <summary>
	/// With a tool one finger is of the annotations: two fingers scroll, and PDFKit does not select its text nor follow its
	/// links.
	/// </summary>
	private void ApplyAnnotationTool()
	{
		bool tool = this.editor?.HasTool == true;
		if (tool)
		{
			this.pdfView.ClearSelection();
		}

		if (this.pdfView.DocumentView is { } pages)
		{
			pages.UserInteractionEnabled = !tool;
		}

		// One page at a time: the fingers that scroll also turn the page
		foreach (UISwipeGestureRecognizer swipe in this.pageSwipes)
		{
			swipe.NumberOfTouchesRequired = tool ? 2u : 1u;
		}

		if (this.FindScrollView() is { } scroll)
		{
			scroll.PanGestureRecognizer.MinimumNumberOfTouches = tool ? 2u : 1u;
			if (this.annotationRecognizer != null && !ReferenceEquals(this.waitingScroll, scroll))
			{
				// The scrolling waits for the annotations, which refuse at once a touch that is not theirs
				this.waitingScroll = scroll;
				scroll.PanGestureRecognizer.RequireGestureRecognizerToFail(this.annotationRecognizer);
			}
		}
	}

	/// <summary>
	/// The annotation in progress or the selection changed.
	/// </summary>
	private void OnEditorChanged()
	{
		string? dragged = this.editor?.Draft is { } draft && this.annotations?.Find(draft.Id) != null ? draft.Id : null;
		if (dragged != this.draggedId)
		{
			string? before = this.draggedId;
			this.draggedId = dragged;
			if (this.annotations?.Find(dragged ?? before!) is { } changed)
			{
				this.PutAnnotations(changed.Page);
			}
		}

		this.RefreshOverlay();
	}

	/// <summary>
	/// Draws again the view over the pages, when there is something on it.
	/// </summary>
	private void RefreshOverlay() => this.overlay?.Refresh(this.editor?.Draft, this.editor?.Selected, this.editor?.LastMade);

	/// <summary>
	/// The pages moved under the view of the annotations.
	/// </summary>
	private void OnAnnotationsScrolled()
	{
		if (this.editor != null)
		{
			this.ShowAnnotations();
			this.RefreshOverlay();
		}
	}

	/// <summary>
	/// The view of the annotation in progress and of the frame of the one selected: transparent, and not touched.
	/// </summary>
	private sealed class AnnotationOverlay : UIView
	{
		/// <summary>
		/// The native view.
		/// </summary>
		private readonly WeakReference<PdfDocumentView> owner;

		/// <summary>
		/// The annotation in progress.
		/// </summary>
		private Annotation? draft;

		/// <summary>
		/// The annotation selected.
		/// </summary>
		private Annotation? selected;

		/// <summary>
		/// The annotation just made, until PDFKit draws it.
		/// </summary>
		private Annotation? handedOver;

		/// <summary>
		/// The drawing dragged as a picture, with its paths and its size in the view: only its place changes.
		/// </summary>
		private (IReadOnlyList<PdfArtPath> Paths, CGSize Size, UIImage Image)? picture;

		/// <summary>
		/// Initializes a new instance of the <see cref="AnnotationOverlay"/> class.
		/// </summary>
		/// <param name="owner">The native view.</param>
		public AnnotationOverlay(PdfDocumentView owner)
		{
			this.owner = new(owner);
			BackgroundColor = UIColor.Clear;
			Opaque = false;
			UserInteractionEnabled = false;
			ContentMode = UIViewContentMode.Redraw;
			Hidden = true;
		}

		/// <summary>
		/// Shows an annotation in progress and the frame of the one selected.
		/// </summary>
		/// <param name="next">The annotation in progress, or <see langword="null"/>.</param>
		/// <param name="framed">The annotation selected, or <see langword="null"/>.</param>
		/// <param name="made">What the last gesture made, or <see langword="null"/>.</param>
		public void Refresh(Annotation? next, Annotation? framed, Annotation? made)
		{
			this.owner.TryGetTarget(out PdfDocumentView? view);
			if (this.draft != null && next == null && made != null && view?.DrawsOver != true)
			{
				this.handedOver = made;
				NSTimer.CreateScheduledTimer(HandOverSeconds, _ =>
				{
					if (ReferenceEquals(this.handedOver, made))
					{
						this.handedOver = null;
						this.Refresh(this.draft, this.selected, null);
					}
				});
			}

			// A stroke in progress only grows: the rest of the view stays as it is drawn
			Rect? grown = this.draft != null && next?.Id == this.draft.Id && !ReferenceEquals(next, this.draft) && framed == null && this.selected == null && !Hidden
				? PdfAnnotationArt.Of(next).ChangesFrom(PdfAnnotationArt.Of(this.draft))
				: null;
			this.draft = next;
			this.selected = framed;
			if (next == null)
			{
				this.picture?.Image.Dispose();
				this.picture = null;
			}

			if (this.handedOver != null && view?.annotations?.Find(this.handedOver.Id) == null)
			{
				// Dropped, not made
				this.handedOver = null;
			}

			Hidden = this.draft == null && this.selected == null && this.handedOver == null && (view is not { DrawsOver: true, editor: not null } || view.annotations is not { Count: > 0 });
			if (Hidden)
			{
				return;
			}

			if (grown is { } area && view?.PageTransform(next!.Page) is { } onPage)
			{
				SetNeedsDisplayInRect(onPage.TransformRect(new CGRect(area.X, area.Y, area.Width, area.Height)).Inset(-2, -2));
			}
			else
			{
				SetNeedsDisplay();
			}
		}

		/// <summary>
		/// Draws the annotations.
		/// </summary>
		/// <param name="rect">The area to draw.</param>
		public override void Draw(CGRect rect)
		{
			if (UIGraphics.GetCurrentContext() is not { } context || !this.owner.TryGetTarget(out PdfDocumentView? view))
			{
				return;
			}

			foreach (int page in view.DrawsOver ? view.VisiblePageNumbers() : [])
			{
				if (view.DrawnOver(page) is { Count: > 0 } drawn && view.PageTransform(page) is { } onPage)
				{
					context.SaveState();
					context.ConcatCTM(onPage);
					foreach (Annotation annotation in drawn)
					{
						PdfArtAnnotation.Draw(context, annotation, false);
					}

					context.RestoreState();
				}
			}

			foreach (Annotation? annotation in new[] { this.handedOver, this.draft })
			{
				if (annotation != null && view.PageTransform(annotation.Page) is { } transform)
				{
					if (this.DrawPicture(annotation, transform))
					{
						continue;
					}

					context.SaveState();
					context.ConcatCTM(transform);
					PdfArtAnnotation.Draw(context, annotation, false);
					context.RestoreState();
				}
			}

			if (this.selected == null || view.PageTransform(this.selected.Page) is not { } toView)
			{
				return;
			}

			Rect area = PdfAnnotationArt.Of(this.selected).Bounds;
			CGRect frame = toView.TransformRect(new CGRect(area.X, area.Y, area.Width, area.Height)).Inset(-3, -3);
			UIColor color = view.annotationSelectionColor;
			color.SetStroke();
			using UIBezierPath border = UIBezierPath.FromRoundedRect(frame, 3);
			border.LineWidth = 1.5f;
			border.Stroke();
			foreach (Point handle in PdfAnnotationEditor.HandlesOf(this.selected))
			{
				CGPoint center = toView.TransformPoint(new CGPoint(handle.X, handle.Y));
				UIColor.White.SetFill();
				UIBezierPath.FromOval(new CGRect(center.X - 7, center.Y - 7, 14, 14)).Fill();
				color.SetFill();
				UIBezierPath.FromOval(new CGRect(center.X - 5, center.Y - 5, 10, 10)).Fill();
			}
		}

		/// <summary>
		/// Draws a drawing dragged from a picture of it: a long one would take too long at each movement.
		/// </summary>
		/// <param name="annotation">The annotation.</param>
		/// <param name="transform">The transformation from its page to the view.</param>
		/// <returns><see langword="false"/> when it is not dragged, or is too large for a picture.</returns>
		private bool DrawPicture(Annotation annotation, CGAffineTransform transform)
		{
			PdfAnnotationArt art = PdfAnnotationArt.Of(annotation);
			if (art.Offset.IsEmpty)
			{
				return false;
			}

			CGRect frame = transform.TransformRect(new CGRect(art.Bounds.X, art.Bounds.Y, art.Bounds.Width, art.Bounds.Height)).Inset(-2, -2);
			if (frame.Width * frame.Height > 2 * Bounds.Width * Bounds.Height)
			{
				return false;
			}

			if (this.picture is not { } made || !ReferenceEquals(made.Paths, art.Paths) || Math.Abs((double)(made.Size.Width - frame.Width)) > 0.1 || Math.Abs((double)(made.Size.Height - frame.Height)) > 0.1)
			{
				this.picture?.Image.Dispose();
				using var renderer = new UIGraphicsImageRenderer(frame.Size);
				made = (art.Paths, frame.Size, renderer.CreateImage(to =>
				{
					to.CGContext.TranslateCTM(-frame.X, -frame.Y);
					to.CGContext.ConcatCTM(transform);
					PdfArtAnnotation.Draw(to.CGContext, annotation, false);
				}));
				this.picture = made;
			}

			made.Image.Draw(frame.Location);
			return true;
		}
	}

	/// <summary>
	/// The color of the frame of the annotation selected.
	/// </summary>
	private UIColor annotationSelectionColor = UIColor.FromRGB(47, 128, 237);

	/// <summary>
	/// Sets the color of the frame of the annotation selected.
	/// </summary>
	/// <param name="color">The color.</param>
	internal void SetSelectionColor(UIColor color)
	{
		this.annotationSelectionColor = color;
		this.RefreshOverlay();
	}

	/// <summary>
	/// Gives the transformation from a page as seen to the view.
	/// </summary>
	/// <param name="number">The page, from 1.</param>
	/// <returns>The transformation, or <see langword="null"/> without the page.</returns>
	private CGAffineTransform? PageTransform(int number)
	{
		// From two points far enough not to lose digits
		const double far = 1000;
		if (this.PageOf(number) is not { } page || !this.pdfView.VisiblePages.Any(shown => shown.Handle == page.Handle) || this.PageToView(number, 0, 0) is not { } origin || this.PageToView(number, far, 0) is not { } right || this.PageToView(number, 0, far) is not { } down)
		{
			return null;
		}

		return new CGAffineTransform(
			(nfloat)((right.X - origin.X) / far),
			(nfloat)((right.Y - origin.Y) / far),
			(nfloat)((down.X - origin.X) / far),
			(nfloat)((down.Y - origin.Y) / far),
			(nfloat)origin.X,
			(nfloat)origin.Y);
	}

	/// <summary>
	/// The gestures on the annotations: one finger annotates, or drags the annotation selected; a second finger stops it, and
	/// the two scroll and zoom.
	/// </summary>
	private sealed class AnnotationRecognizer : UIGestureRecognizer
	{
		/// <summary>
		/// The native view.
		/// </summary>
		private readonly WeakReference<PdfDocumentView> owner;

		/// <summary>
		/// The finger that annotates.
		/// </summary>
		private UITouch? finger;

		/// <summary>
		/// The page of the gesture, from 1.
		/// </summary>
		private int page;

		/// <summary>
		/// Initializes a new instance of the <see cref="AnnotationRecognizer"/> class.
		/// </summary>
		/// <param name="owner">The native view.</param>
		public AnnotationRecognizer(PdfDocumentView owner)
		{
			this.owner = new(owner);
			DelaysTouchesEnded = false;
		}

		/// <summary>
		/// Gets a value indicating whether the last touch was of the annotations, which already did what a tap does.
		/// </summary>
		public bool TookLastTouch { get; private set; }

		/// <summary>
		/// A finger touches the view.
		/// </summary>
		/// <param name="touches">The new touches.</param>
		/// <param name="evt">All the touches.</param>
		public override void TouchesBegan(NSSet touches, UIEvent evt)
		{
			base.TouchesBegan(touches, evt);
			if (this.finger == null)
			{
				this.TookLastTouch = false;
			}

			if (!this.owner.TryGetTarget(out PdfDocumentView? view) || view.editor is not { } editor)
			{
				State = UIGestureRecognizerState.Failed;
				return;
			}

			bool secondary = OperatingSystem.IsIOSVersionAtLeast(13, 4) && (evt.ButtonMask & UIEventButtonMask.Secondary) != 0;
			if (this.finger != null || secondary || touches.Count > 1 || touches.AnyObject is not UITouch touch)
			{
				this.Drop(editor);
				return;
			}

			CGPoint location = touch.LocationInView(view.pdfView);
			(int touchedPage, double x, double y) = view.ViewToPage(location.X, location.Y) ?? default;
			this.TookLastTouch = view.PageOf(touchedPage) is { } touched && IsOn(SpaceOf(touched).DisplaySize, x, y) && editor.Begin(touchedPage, new(x, y), view.Reach);
			if (!this.TookLastTouch)
			{
				State = UIGestureRecognizerState.Failed;
				return;
			}

			this.finger = touch;
			this.page = touchedPage;

			// Dragging the annotation selected stops the scrolling now. With a tool the scrolling waits for two fingers: the
			// gesture is told at its end, so that the second finger can still scroll
			if (!editor.HasTool)
			{
				State = UIGestureRecognizerState.Began;
			}
		}

		/// <summary>
		/// The finger moves: also its points between two frames.
		/// </summary>
		/// <param name="touches">The touches.</param>
		/// <param name="evt">The event.</param>
		public override void TouchesMoved(NSSet touches, UIEvent evt)
		{
			base.TouchesMoved(touches, evt);
			if (this.finger == null || !touches.Contains(this.finger) || !this.owner.TryGetTarget(out PdfDocumentView? view) || view.editor is not { } editor)
			{
				return;
			}

			this.Move(view, editor, evt.GetCoalescedTouches(this.finger) ?? [this.finger]);

			if (State is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed)
			{
				State = UIGestureRecognizerState.Changed;
			}
		}

		/// <summary>
		/// The finger leaves.
		/// </summary>
		/// <param name="touches">The touches.</param>
		/// <param name="evt">The event.</param>
		public override void TouchesEnded(NSSet touches, UIEvent evt)
		{
			base.TouchesEnded(touches, evt);
			if (this.finger == null || !touches.Contains(this.finger))
			{
				return;
			}

			if (this.owner.TryGetTarget(out PdfDocumentView? view) && view.editor is { } editor)
			{
				this.Move(view, editor, [this.finger]);
				this.finger = null;
				editor.End();
			}

			this.finger = null;
			State = UIGestureRecognizerState.Ended;
		}

		/// <summary>
		/// The system took the touches.
		/// </summary>
		/// <param name="touches">The touches.</param>
		/// <param name="evt">The event.</param>
		public override void TouchesCancelled(NSSet touches, UIEvent evt)
		{
			base.TouchesCancelled(touches, evt);
			this.Drop(this.owner.TryGetTarget(out PdfDocumentView? view) ? view.editor : null);
		}

		/// <summary>
		/// Ready for another gesture; the one still in progress was stopped by the system.
		/// </summary>
		public override void Reset()
		{
			base.Reset();
			if (this.finger != null)
			{
				this.finger = null;
				if (this.owner.TryGetTarget(out PdfDocumentView? view))
				{
					view.editor?.Cancel();
				}
			}
		}

		/// <summary>
		/// Another editor, or none: the last touch says nothing of the next one.
		/// </summary>
		public void Forget() => this.TookLastTouch = false;

		/// <summary>
		/// With a tool, what scrolls or closes around the view (a sheet, a page swiped back, a list) waits: the finger draws.
		/// </summary>
		/// <param name="otherGestureRecognizer">The other recognizer.</param>
		/// <returns><see langword="true"/> when it waits.</returns>
		public override bool ShouldBeRequiredToFailByGestureRecognizer(UIGestureRecognizer otherGestureRecognizer)
			=> otherGestureRecognizer is UIPanGestureRecognizer { View: { } around } && this.owner.TryGetTarget(out PdfDocumentView? view)
				&& view.editor?.HasTool == true && !ReferenceEquals(around, view) && view.IsDescendantOfView(around);

		/// <summary>
		/// Tells whether a point is on a page.
		/// </summary>
		/// <param name="size">The size of the page.</param>
		/// <param name="x">The horizontal coordinate.</param>
		/// <param name="y">The vertical coordinate.</param>
		/// <returns><see langword="true"/> when it is.</returns>
		private static bool IsOn(PdfSize size, double x, double y) => x >= 0 && y >= 0 && x <= size.Width && y <= size.Height;

		/// <summary>
		/// Gives some points of the finger to the annotations.
		/// </summary>
		/// <param name="view">The native view.</param>
		/// <param name="editor">The editor.</param>
		/// <param name="touches">The points.</param>
		private void Move(PdfDocumentView view, PdfAnnotationEditor editor, UITouch[] touches)
		{
			if (view.PageOf(this.page) is not { } touched)
			{
				return;
			}

			PdfPageSpace space = SpaceOf(touched);
			editor.MoveThrough([
				.. touches.Select(touch =>
				{
					CGPoint point = view.pdfView.ConvertPointToPage(touch.GetPreciseLocation(view.pdfView), touched);
					(double x, double y) = space.ToDisplay(point.X, point.Y);
					return new Point(x, y);
				}),
			]);
		}

		/// <summary>
		/// Drops the gesture in progress.
		/// </summary>
		/// <param name="editor">The editor.</param>
		private void Drop(PdfAnnotationEditor? editor)
		{
			if (this.finger != null)
			{
				this.finger = null;
				editor?.Cancel();
			}

			State = State is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed ? UIGestureRecognizerState.Cancelled : UIGestureRecognizerState.Failed;
		}
	}

	/// <summary>
	/// Gets how far a finger touches, in points of the pages.
	/// </summary>
	private double Reach => this.pdfView.ScaleFactor > 0 ? FingerReach / this.pdfView.ScaleFactor : FingerReach;
}
