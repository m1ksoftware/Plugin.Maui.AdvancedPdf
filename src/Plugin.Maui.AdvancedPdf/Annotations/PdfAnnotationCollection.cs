// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationCollection.cs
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

using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// The annotations of the document of a <see cref="PdfView"/>, with their changes undone and done again. The changes, by
/// the user or by the app, show at once in the view and reach a file with
/// <see cref="PdfView.SaveAnnotationsAsync(string, PdfAnnotationSaveOptions?, CancellationToken)"/>.
/// </summary>
/// <remarks>Used on the main thread. The enumeration goes page by page, each page from the bottom to the top.</remarks>
public sealed class PdfAnnotationCollection : IReadOnlyCollection<PdfAnnotation>, INotifyCollectionChanged, INotifyPropertyChanged
{
	/// <summary>
	/// The changes that can be undone at most.
	/// </summary>
	private const int MaxUndo = 200;

	/// <summary>
	/// The points of the drawings kept to undo the changes at most: each move of a long drawing keeps all of them.
	/// </summary>
	private const long MaxUndoPoints = 2_000_000;

	/// <summary>
	/// The bytes of <see cref="remains"/> at most: past them an annotation comes back without the answers to it.
	/// </summary>
	private const long MaxRemains = 32_000_000;

	/// <summary>
	/// The annotations of each page: the arrays never change, a change replaces the one of its page.
	/// </summary>
	private readonly SortedDictionary<int, PdfAnnotation[]> pages = [];

	/// <summary>
	/// The annotations by <see cref="PdfAnnotation.Id"/>.
	/// </summary>
	private readonly Dictionary<string, PdfAnnotation> byId = new(StringComparer.Ordinal);

	/// <summary>
	/// The changes done, the last one at the end.
	/// </summary>
	private readonly List<Change> done = [];

	/// <summary>
	/// The changes undone, the last one at the end.
	/// </summary>
	private readonly List<Change> undone = [];

	/// <summary>
	/// The annotations as they are in the file shown, by <see cref="PdfAnnotation.Id"/>.
	/// </summary>
	private IReadOnlyDictionary<string, PdfAnnotationOrigin> origins = new Dictionary<string, PdfAnnotationOrigin>();

	/// <summary>
	/// The annotations as they were read from the file, by page.
	/// </summary>
	private readonly Dictionary<int, IReadOnlyList<PdfAnnotationOrigin>> read = [];

	/// <summary>
	/// What the savings took out of the file shown with the annotations removed, by <see cref="PdfAnnotation.Id"/>, as long as
	/// the removal can be undone.
	/// </summary>
	private readonly Dictionary<string, PdfAnnotationRemains> remains = new(StringComparer.Ordinal);

	/// <summary>
	/// The number of the last change made.
	/// </summary>
	private long lastChange;

	/// <summary>
	/// The change the annotations were saved after; 0 for the ones of the file.
	/// </summary>
	private long savedAfter;

	/// <summary>
	/// The change before the first one that can be undone.
	/// </summary>
	private long undoFloor;

	/// <summary>
	/// Raised at every change, as a reset.
	/// </summary>
	public event NotifyCollectionChangedEventHandler? CollectionChanged;

	/// <summary>
	/// Raised when a property may have changed.
	/// </summary>
	public event PropertyChangedEventHandler? PropertyChanged;

	/// <summary>
	/// Raised when the annotations of a page changed (from 1; 0 for every page), before <see cref="CollectionChanged"/>.
	/// </summary>
	internal event Action<int>? PageChanged;

	/// <summary>
	/// Gets how many annotations there are.
	/// </summary>
	public int Count => this.byId.Count;

	/// <summary>
	/// Gets a value indicating whether there is a change to undo.
	/// </summary>
	public bool CanUndo => this.done.Count > 0;

	/// <summary>
	/// Gets a value indicating whether there is a change to do again.
	/// </summary>
	public bool CanRedo => this.undone.Count > 0;

	/// <summary>
	/// Gets a value indicating whether there are changes not saved.
	/// </summary>
	public bool HasChanges => this.Position != this.savedAfter;

	/// <summary>
	/// Gets the pages of the document shown; 0 when not known.
	/// </summary>
	internal int PageCount { get; private set; }

	/// <summary>
	/// Gets a number that changes with the document: a work started on another document is dropped.
	/// </summary>
	internal int Generation { get; private set; }

	/// <summary>
	/// Gets the change the annotations are after.
	/// </summary>
	private long Position => this.done.Count > 0 ? this.done[^1].Number : this.undoFloor;

	/// <summary>
	/// Gives the annotations of a page, from the bottom to the top.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The annotations, as they are now: later changes do not show in the list.</returns>
	public IReadOnlyList<PdfAnnotation> OnPage(int page) => this.pages.TryGetValue(page, out PdfAnnotation[]? list) ? list : [];

	/// <summary>
	/// Finds an annotation.
	/// </summary>
	/// <param name="id">Its <see cref="PdfAnnotation.Id"/>.</param>
	/// <returns>The annotation as it is now, or <see langword="null"/>.</returns>
	public PdfAnnotation? Find(string id) => id != null && this.byId.TryGetValue(id, out PdfAnnotation? found) ? found : null;

	/// <summary>
	/// Adds an annotation over the others of its page.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The annotation added, with its time.</returns>
	/// <exception cref="ArgumentException">It is already there, its values are not valid or its page is not in the document.</exception>
	public PdfAnnotation Add(PdfAnnotation annotation) => this.AddRange([annotation])[0];

	/// <summary>
	/// Adds some annotations, undone together.
	/// </summary>
	/// <param name="annotations">The annotations.</param>
	/// <returns>The annotations added, with their time.</returns>
	/// <exception cref="ArgumentException">One is already there, its values are not valid or its page is not in the document.</exception>
	public IReadOnlyList<PdfAnnotation> AddRange(IEnumerable<PdfAnnotation> annotations)
	{
		ArgumentNullException.ThrowIfNull(annotations);
		var added = new List<PdfAnnotation>();
		var ids = new HashSet<string>(StringComparer.Ordinal);
		foreach (PdfAnnotation annotation in annotations)
		{
			PdfAnnotation next = this.Accepted(annotation);
			if (this.byId.ContainsKey(next.Id) || !ids.Add(next.Id))
			{
				throw new ArgumentException("The annotation is already in the document: Update changes it.", nameof(annotations));
			}

			added.Add(next with { ModifiedAt = next.ModifiedAt ?? DateTimeOffset.Now });
		}

		this.Do([.. added.Select(annotation => new Step(null, annotation, int.MaxValue))]);
		return added;
	}

	/// <summary>
	/// Changes an annotation: the one with the same <see cref="PdfAnnotation.Id"/> is replaced.
	/// </summary>
	/// <param name="annotation">The annotation, changed.</param>
	/// <returns>The annotation as it is now, with the time of the change.</returns>
	/// <exception cref="ArgumentException">It is not there, or its values are not valid.</exception>
	public PdfAnnotation Update(PdfAnnotation annotation)
	{
		PdfAnnotation next = this.Accepted(annotation);
		if (!this.byId.TryGetValue(next.Id, out PdfAnnotation? current))
		{
			throw new ArgumentException("The annotation is not in the document: Add adds it.", nameof(annotation));
		}

		if (ReferenceEquals(current, next))
		{
			return current;
		}

		next = next with { ModifiedAt = DateTimeOffset.Now };
		this.Do([new Step(current, next, this.IndexOf(current))]);
		return next;
	}

	/// <summary>
	/// Removes an annotation.
	/// </summary>
	/// <param name="annotation">The annotation, also as it was before a change.</param>
	/// <returns><see langword="true"/> when it was there.</returns>
	public bool Remove(PdfAnnotation annotation)
	{
		ArgumentNullException.ThrowIfNull(annotation);
		if (!this.byId.TryGetValue(annotation.Id, out PdfAnnotation? current))
		{
			return false;
		}

		this.Do([new Step(current, null, this.IndexOf(current))]);
		return true;
	}

	/// <summary>
	/// Removes every annotation, undone together.
	/// </summary>
	public void Clear()
	{
		if (this.Count > 0)
		{
			// From the top of each page, so that every one goes back to its place
			this.Do([.. this.pages.Values.SelectMany(list => list.Select((annotation, index) => new Step(annotation, null, index)).Reverse())]);
		}
	}

	/// <summary>
	/// Undoes the last change.
	/// </summary>
	/// <returns><see langword="true"/> when there was one.</returns>
	public bool Undo()
	{
		if (!this.CanUndo)
		{
			return false;
		}

		Change change = this.done[^1];
		this.done.RemoveAt(this.done.Count - 1);
		this.undone.Add(change);
		this.Apply([.. change.Steps.Reverse().Select(step => new Step(step.After, step.Before, step.Index))]);
		return true;
	}

	/// <summary>
	/// Does again the last change undone.
	/// </summary>
	/// <returns><see langword="true"/> when there was one.</returns>
	public bool Redo()
	{
		if (!this.CanRedo)
		{
			return false;
		}

		Change change = this.undone[^1];
		this.undone.RemoveAt(this.undone.Count - 1);
		this.done.Add(change);
		this.Apply(change.Steps);
		return true;
	}

	/// <summary>
	/// Gives the annotations.
	/// </summary>
	/// <returns>The enumerator.</returns>
	public IEnumerator<PdfAnnotation> GetEnumerator() => this.pages.Values.ToArray().SelectMany(list => list).GetEnumerator();

	/// <summary>
	/// Gives the annotations.
	/// </summary>
	/// <returns>The enumerator.</returns>
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

	/// <summary>
	/// Starts again for another document, without annotations and without changes.
	/// </summary>
	/// <param name="pageCount">Its pages, or 0.</param>
	internal void Reset(int pageCount)
	{
		bool empty = this.Count == 0 && !this.CanUndo && !this.CanRedo;
		this.Generation++;
		this.PageCount = pageCount;
		this.pages.Clear();
		this.byId.Clear();
		this.done.Clear();
		this.undone.Clear();
		this.origins = new Dictionary<string, PdfAnnotationOrigin>();
		this.read.Clear();
		this.remains.Clear();
		this.undoFloor = this.savedAfter = this.lastChange;
		if (!empty)
		{
			this.Tell([0]);
		}
	}

	/// <summary>
	/// Takes the annotations read from the file, under the ones the app added meanwhile: not a change. The ones the app
	/// already saved there stay as they are here.
	/// </summary>
	/// <param name="origins">The annotations, in the order of the file.</param>
	internal void Load(IReadOnlyList<PdfAnnotationOrigin> origins)
	{
		var found = new Dictionary<string, PdfAnnotationOrigin>(StringComparer.Ordinal);
		HashSet<string> names = [.. origins.Select(origin => origin.Annotation.Id), .. this.byId.Keys];
		foreach (IGrouping<int, PdfAnnotationOrigin> page in origins.Select(Named).Where(origin => origin.Annotation.Page <= this.PageCount).GroupBy(origin => origin.Annotation.Page))
		{
			this.read[page.Key] = [.. page];
			List<PdfAnnotationOrigin> list = [];
			foreach (PdfAnnotationOrigin origin in page)
			{
				// Saved by the app before the reading, then maybe changed or removed: what the app has counts
				string id = origin.Annotation.Id;
				PdfAnnotationOrigin? saved = this.origins.GetValueOrDefault(id);
				if (found.TryAdd(id, saved == null ? origin : origin with { Annotation = saved.Annotation }) && saved == null && !this.byId.ContainsKey(id))
				{
					list.Add(origin);
				}
			}

			foreach (PdfAnnotationOrigin origin in list)
			{
				this.byId[origin.Annotation.Id] = origin.Annotation;
			}

			this.pages[page.Key] = [.. list.Select(origin => origin.Annotation), .. this.OnPage(page.Key)];
		}

		this.origins = found;
		if (found.Count > 0)
		{
			this.Tell([0]);
		}

		// The app can add an annotation of another file: one here with its name, but in another place, is not the same
		PdfAnnotationOrigin Named(PdfAnnotationOrigin origin)
		{
			string id = origin.Annotation.Id;
			if (this.origins.ContainsKey(id) || !this.byId.TryGetValue(id, out PdfAnnotation? added) || IsOf(added, origin))
			{
				return origin;
			}

			while (!names.Add(id))
			{
				id += "'";
			}

			return origin with { Annotation = origin.Annotation with { Id = id } };
		}
	}

	/// <summary>
	/// Gives the annotations of a page read from the file, also when they were removed later.
	/// </summary>
	/// <param name="page">The page, from 1.</param>
	/// <returns>The annotations as they were then; none when nothing was read.</returns>
	internal IReadOnlyList<PdfAnnotationOrigin> ReadOn(int page) => this.read.GetValueOrDefault(page) ?? [];

	/// <summary>
	/// Gives what changed from the file shown, to write it.
	/// </summary>
	/// <returns>The changes.</returns>
	internal PdfAnnotationChanges GetChanges()
	{
		var written = new List<(PdfAnnotation Annotation, PdfAnnotationOrigin? Origin)>();
		var above = new Dictionary<string, PdfAnnotationOrigin>(StringComparer.Ordinal);
		foreach (PdfAnnotation[] list in this.pages.Values)
		{
			// From the top: the one of the file over each of the others
			int first = written.Count;
			PdfAnnotationOrigin? next = null;
			foreach (PdfAnnotation annotation in list.Reverse())
			{
				PdfAnnotationOrigin? origin = this.origins.GetValueOrDefault(annotation.Id) is { } known && IsOf(annotation, known) ? known : null;
				if (origin == null || !ReferenceEquals(origin.Annotation, annotation))
				{
					written.Add((annotation, origin));
				}

				if (origin == null && next != null)
				{
					above[annotation.Id] = next;
				}

				next = origin ?? next;
			}

			written.Reverse(first, written.Count - first);
		}

		return new(written, [.. this.origins.Values.Where(origin => !this.byId.TryGetValue(origin.Annotation.Id, out PdfAnnotation? now) || !IsOf(now, origin))], [.. this.origins.Values.Where(origin => this.byId.TryGetValue(origin.Annotation.Id, out PdfAnnotation? now) && ReferenceEquals(now, origin.Annotation))], this.Position, this.PageCount)
		{
			Above = above,
			Taken = [],
			Remains = written.Where(item => item.Origin == null && this.remains.ContainsKey(item.Annotation.Id)).ToDictionary(item => item.Annotation.Id, item => this.remains[item.Annotation.Id], StringComparer.Ordinal),
		};
	}

	/// <summary>
	/// Tells whether an annotation is the one of the file with its name, maybe changed: its kind and its page never change.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <param name="origin">The one of the file.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	private static bool IsOf(PdfAnnotation annotation, PdfAnnotationOrigin origin) => annotation.Kind == origin.Annotation.Kind && annotation.Page == origin.Annotation.Page;

	/// <summary>
	/// The changes given by <see cref="GetChanges"/> are in a file.
	/// </summary>
	/// <param name="changes">The changes.</param>
	/// <param name="saved">The annotations as they are in the file now, when it is the one shown; <see langword="null"/> for another file.</param>
	internal void SetSaved(PdfAnnotationChanges changes, IEnumerable<PdfAnnotationOrigin>? saved)
	{
		this.savedAfter = changes.Position;
		if (saved != null)
		{
			this.origins = saved.ToDictionary(origin => origin.Annotation.Id, StringComparer.Ordinal);
			this.KeepRemains(changes.Taken ?? []);
		}

		this.PropertyChanged?.Invoke(this, new(nameof(this.HasChanges)));
	}

	/// <summary>
	/// Keeps what a saving took out of the file, and forgets what is back there or can no longer come back.
	/// </summary>
	/// <param name="taken">What was taken out.</param>
	private void KeepRemains(IEnumerable<PdfAnnotationRemains> taken)
	{
		HashSet<string> undoable = [.. this.done.Concat(this.undone).SelectMany(change => change.Steps).Select(step => (step.Before ?? step.After)!.Id)];

		// The last ones first: they are the first to be undone
		PdfAnnotationRemains[] all = [.. taken, .. this.remains.Values];
		this.remains.Clear();
		long weight = 0;
		foreach (PdfAnnotationRemains item in all)
		{
			string id = item.Annotation.Id;
			if (!this.origins.ContainsKey(id) && undoable.Contains(id) && weight + item.Weight <= MaxRemains && this.remains.TryAdd(id, item))
			{
				weight += item.Weight;
			}
		}
	}

	/// <summary>
	/// Checks an annotation given by the app.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The same annotation.</returns>
	private PdfAnnotation Accepted(PdfAnnotation annotation)
	{
		ArgumentNullException.ThrowIfNull(annotation);
		return this.PageCount > 0 && annotation.Page > this.PageCount
			? throw new ArgumentException($"The document has {this.PageCount} pages.", nameof(annotation))
			: annotation.Checked();
	}

	/// <summary>
	/// Gives the place of an annotation on its page.
	/// </summary>
	/// <param name="annotation">The annotation.</param>
	/// <returns>The place, from 0 at the bottom.</returns>
	private int IndexOf(PdfAnnotation annotation) => Array.FindIndex(this.pages[annotation.Page], other => other.Id == annotation.Id);

	/// <summary>
	/// Makes a change that can be undone.
	/// </summary>
	/// <param name="steps">Its steps.</param>
	private void Do(IReadOnlyList<Step> steps)
	{
		if (steps.Count == 0)
		{
			return;
		}

		this.undone.Clear();
		this.done.Add(new(++this.lastChange, steps, steps.Sum(PointsOf)));
		long points = this.done.Sum(change => change.Points);
		while (this.done.Count > MaxUndo || (points > MaxUndoPoints && this.done.Count > 1))
		{
			points -= this.done[0].Points;
			this.undoFloor = this.done[0].Number;
			this.done.RemoveAt(0);
		}

		this.Apply(steps);
	}

	/// <summary>
	/// Counts the points a step keeps in memory: the ones of the strokes that are not also of the annotation before.
	/// </summary>
	/// <param name="step">The step.</param>
	/// <returns>The points.</returns>
	private static long PointsOf(Step step)
	{
		IReadOnlyList<IReadOnlyList<Point>> kept = (step.After ?? step.Before)!.Strokes;
		IReadOnlyList<IReadOnlyList<Point>> before = step.After == null ? [] : step.Before?.Strokes ?? [];
		return ReferenceEquals(kept, before) ? 0 : kept.Where((stroke, i) => i >= before.Count || !ReferenceEquals(stroke, before[i])).Sum(stroke => (long)stroke.Count);
	}

	/// <summary>
	/// Applies the steps of a change and tells it.
	/// </summary>
	/// <param name="steps">The steps.</param>
	private void Apply(IReadOnlyList<Step> steps)
	{
		var changed = new SortedSet<int>();
		foreach (IGrouping<int, Step> page in steps.Where(step => step.Before != null && step.After?.Page != step.Before.Page).GroupBy(step => step.Before!.Page))
		{
			// Removed together: a page with many annotations cleared at once is copied once
			HashSet<string> removed = [.. page.Select(step => step.Before!.Id)];
			PdfAnnotation[] left = [.. this.pages[page.Key].Where(annotation => !removed.Contains(annotation.Id))];
			if (left.Length == 0)
			{
				this.pages.Remove(page.Key);
			}
			else
			{
				this.pages[page.Key] = left;
			}

			this.Forget(removed);
			changed.Add(page.Key);
		}

		foreach (IGrouping<int, Step> page in steps.Where(step => step.After != null).GroupBy(step => step.After!.Page))
		{
			List<PdfAnnotation> list = [.. this.OnPage(page.Key)];
			foreach (Step step in page)
			{
				if (step.Before?.Page == page.Key)
				{
					list[list.FindIndex(annotation => annotation.Id == step.After!.Id)] = step.After!;
				}
				else
				{
					list.Insert(Math.Min(step.Index, list.Count), step.After!);
				}

				this.byId[step.After!.Id] = step.After;
			}

			this.pages[page.Key] = [.. list];
			changed.Add(page.Key);
		}

		foreach (Step step in steps.Where(step => step.Before != null))
		{
			// Kept to undo the change, but no longer drawn
			PdfAnnotationArt.Forget(step.Before!);
		}

		this.Tell(changed);
	}

	/// <summary>
	/// Forgets some annotations.
	/// </summary>
	/// <param name="ids">Their names.</param>
	private void Forget(IEnumerable<string> ids)
	{
		foreach (string id in ids)
		{
			this.byId.Remove(id);
		}
	}

	/// <summary>
	/// Tells the pages changed.
	/// </summary>
	/// <param name="changed">The pages, 0 for every page.</param>
	private void Tell(IEnumerable<int> changed)
	{
		foreach (int page in changed)
		{
			this.PageChanged?.Invoke(page);
		}

		this.CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));

		// Every property of the collection
		this.PropertyChanged?.Invoke(this, new(string.Empty));
	}

	/// <summary>
	/// A step of a change: an annotation added (nothing before), changed, or removed (nothing after).
	/// </summary>
	/// <param name="Before">The annotation before.</param>
	/// <param name="After">The annotation after.</param>
	/// <param name="Index">Its place on the page, from 0 at the bottom.</param>
	private readonly record struct Step(PdfAnnotation? Before, PdfAnnotation? After, int Index);

	/// <summary>
	/// A change that is undone as a whole.
	/// </summary>
	/// <param name="Number">Its number.</param>
	/// <param name="Steps">Its steps.</param>
	/// <param name="Points">The points of the drawings it keeps in memory.</param>
	private sealed record Change(long Number, IReadOnlyList<Step> Steps, long Points);
}

/// <summary>
/// An annotation as it is in a file.
/// </summary>
/// <param name="Annotation">The annotation.</param>
/// <param name="Index">Its place in the <c>/Annots</c> of its page, from 0.</param>
/// <param name="Mark">What tells that the file is still the one read (<see cref="PdfAnnotationReader.MarkOf"/>).</param>
internal sealed record PdfAnnotationOrigin(PdfAnnotation Annotation, int Index, string Mark);

/// <summary>
/// What to write in a file.
/// </summary>
/// <param name="Written">The annotations added (without origin) and changed.</param>
/// <param name="Removed">The annotations of the file removed.</param>
/// <param name="Kept">The annotations of the file not changed.</param>
/// <param name="Position">The change of the collection they come from.</param>
/// <param name="PageCount">The pages of the document they are for; 0 when not known.</param>
internal sealed record PdfAnnotationChanges(IReadOnlyList<(PdfAnnotation Annotation, PdfAnnotationOrigin? Origin)> Written, IReadOnlyList<PdfAnnotationOrigin> Removed, IReadOnlyList<PdfAnnotationOrigin> Kept, long Position, int PageCount)
{
	/// <summary>
	/// Gets a value indicating whether there is nothing to write.
	/// </summary>
	public bool IsEmpty => this.Written.Count == 0 && this.Removed.Count == 0;

	/// <summary>
	/// Gets the annotation of the file over some of the ones added, by <see cref="PdfAnnotation.Id"/>: one that comes back
	/// goes under it. The others go over all of them.
	/// </summary>
	public IReadOnlyDictionary<string, PdfAnnotationOrigin>? Above { get; init; }

	/// <summary>
	/// Gets where the writer puts what it takes out of the file with <see cref="Removed"/>; <see langword="null"/> when nobody
	/// needs it.
	/// </summary>
	public List<PdfAnnotationRemains>? Taken { get; init; }

	/// <summary>
	/// Gets what was taken out before with some of <see cref="Written"/>, by <see cref="PdfAnnotation.Id"/>.
	/// </summary>
	public IReadOnlyDictionary<string, PdfAnnotationRemains>? Remains { get; init; }
}
