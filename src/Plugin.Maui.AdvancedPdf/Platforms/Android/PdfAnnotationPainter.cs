// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationPainter.cs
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

using System.Runtime.CompilerServices;
using Android.Graphics;
using Plugin.Maui.AdvancedPdf.Annotations;
using Color = Android.Graphics.Color;
using Paint = Android.Graphics.Paint;
using Path = Android.Graphics.Path;
using RectF = Android.Graphics.RectF;

namespace Plugin.Maui.AdvancedPdf.Platforms.Android;

/// <summary>
/// Android: draws the annotations (<see cref="PdfAnnotationArt"/>) over a page, in the view and in the thumbnails:
/// <c>PdfRenderer</c> does not draw them.
/// </summary>
internal sealed class PdfAnnotationPainter : IDisposable
{
	/// <summary>
	/// The paths already made for Android: a stroke in progress makes only the ones it adds.
	/// </summary>
	private static readonly ConditionalWeakTable<PdfArtPath, Path> MadePaths = [];

	/// <summary>
	/// The texts already measured: how much their letters are widened.
	/// </summary>
	private static readonly ConditionalWeakTable<PdfArtText, StrongBox<float>> MadeTexts = [];

	/// <summary>
	/// The blend of a highlighter on the page as it is.
	/// </summary>
	private static readonly PorterDuffXfermode MultiplyBlend = new(PorterDuff.Mode.Multiply!);

	/// <summary>
	/// The blend of a highlighter on the page inverted.
	/// </summary>
	private static readonly PorterDuffXfermode ScreenBlend = new(PorterDuff.Mode.Screen!);

	/// <summary>
	/// The paint of everything: the ends and the corners of the lines round.
	/// </summary>
	private readonly Paint paint = new(PaintFlags.AntiAlias) { StrokeCap = Paint.Cap.Round, StrokeJoin = Paint.Join.Round };

	/// <summary>
	/// Draws some annotations of a page.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	/// <param name="annotations">The annotations, from the bottom.</param>
	/// <param name="left">The left side of the page on the canvas.</param>
	/// <param name="top">The top side of the page on the canvas.</param>
	/// <param name="scale">The pixels of a point of the page.</param>
	/// <param name="width">The width of the canvas: what is out of it is not drawn.</param>
	/// <param name="height">The height of the canvas.</param>
	/// <param name="night">Whether the colors of the page are inverted.</param>
	public void Draw(Canvas canvas, IReadOnlyList<PdfAnnotation> annotations, float left, float top, float scale, int width, int height, bool night)
	{
		if (annotations.Count == 0 || scale <= 0)
		{
			return;
		}

		var visible = new Microsoft.Maui.Graphics.Rect(-left / scale, -top / scale, width / scale, height / scale);
		int saved = canvas.Save();
		canvas.Translate(left, top);
		canvas.Scale(scale, scale);
		foreach (PdfAnnotation annotation in annotations)
		{
			PdfAnnotationArt art = PdfAnnotationArt.Of(annotation);
			if (!art.Bounds.IntersectsWith(visible))
			{
				continue;
			}

			if (art.Offset.IsEmpty)
			{
				this.Draw(canvas, art, visible, night);
				continue;
			}

			// Dragged: the same paths in another place
			int moved = canvas.Save();
			canvas.Translate((float)art.Offset.X, (float)art.Offset.Y);
			this.Draw(canvas, art, visible.Offset(-art.Offset.X, -art.Offset.Y), night);
			canvas.RestoreToCount(moved);
		}

		canvas.RestoreToCount(saved);
	}

	/// <summary>
	/// Releases the paint.
	/// </summary>
	public void Dispose() => this.paint.Dispose();

	/// <summary>
	/// Draws an annotation.
	/// </summary>
	/// <param name="canvas">The canvas, in points of the page.</param>
	/// <param name="art">How it looks.</param>
	/// <param name="visible">The part of the page in view: the paths out of it are not drawn.</param>
	/// <param name="night">Whether the colors are inverted.</param>
	private void Draw(Canvas canvas, PdfAnnotationArt art, Microsoft.Maui.Graphics.Rect visible, bool night)
	{
		if (art.Multiplies)
		{
			// The color laid on white by its opacity, multiplied with the page: the paper takes it, the text stays dark. On
			// a page inverted, the inverse of the same: the screen of the two inverted
			this.paint.SetXfermode(night ? ScreenBlend : MultiplyBlend);
			foreach (PdfArtPath path in art.Paths)
			{
				this.Draw(canvas, path, visible, color => ToColor(OnWhite(color, art.Opacity), 1, night));
			}

			this.paint.SetXfermode(null);
			return;
		}

		// More things one over the other with an opacity: together, or the ones under would show through
		bool together = art.Opacity < 1 && (art.Paths.Count + art.Texts.Count > 1 || art.Paths.Any(path => path is { Fill: not null, Stroke: not null }));
		int saved = -1;
		if (together)
		{
			Microsoft.Maui.Graphics.Rect bounds = art.Bounds.Offset(-art.Offset.X, -art.Offset.Y);
			using var area = new RectF((float)bounds.Left - 1, (float)bounds.Top - 1, (float)bounds.Right + 1, (float)bounds.Bottom + 1);
			saved = canvas.SaveLayerAlpha(area, (int)Math.Round(art.Opacity * 255));
		}

		double opacity = together ? 1 : art.Opacity;
		foreach (PdfArtPath path in art.Paths)
		{
			this.Draw(canvas, path, visible, color => ToColor(color, opacity, night));
		}

		if (art.Texts.Count > 0)
		{
			this.paint.SetStyle(Paint.Style.Fill);
		}

		foreach (PdfArtText text in art.Texts)
		{
			this.paint.Color = ToColor(text.Color, opacity, night);
			this.paint.TextSize = (float)text.Size;
			this.paint.TextScaleX = MadeTexts.GetValue(text, made => new(WideOf(made))).Value;
			canvas.DrawText(text.Text, (float)text.X, (float)text.Baseline, this.paint);
		}

		if (saved >= 0)
		{
			canvas.RestoreToCount(saved);
		}
	}

	/// <summary>
	/// Draws a path.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	/// <param name="drawn">The path.</param>
	/// <param name="visible">The part of the page in view.</param>
	/// <param name="toColor">Gives a color as it is drawn.</param>
	private void Draw(Canvas canvas, PdfArtPath drawn, Microsoft.Maui.Graphics.Rect visible, Func<Microsoft.Maui.Graphics.Color, Color> toColor)
	{
		if (!drawn.Area.IntersectsWith(visible))
		{
			return;
		}

		Path path = MadePaths.GetValue(drawn, made => ToPath(made.Steps));
		if (drawn.Fill is { Alpha: > 0 } fill)
		{
			this.paint.SetStyle(Paint.Style.Fill);
			this.paint.Color = toColor(fill);
			canvas.DrawPath(path, this.paint);
		}

		if (drawn is { Stroke: { Alpha: > 0 } stroke, Width: > 0 })
		{
			this.paint.SetStyle(Paint.Style.Stroke);
			this.paint.StrokeWidth = (float)drawn.Width;
			this.paint.Color = toColor(stroke);
			canvas.DrawPath(path, this.paint);
		}
	}

	/// <summary>
	/// Gives a color on white paper.
	/// </summary>
	/// <param name="color">The color.</param>
	/// <param name="opacity">Its opacity.</param>
	/// <returns>The color seen.</returns>
	private static Microsoft.Maui.Graphics.Color OnWhite(Microsoft.Maui.Graphics.Color color, double opacity)
	{
		float part = (float)opacity;
		return new(1 - ((1 - color.Red) * part), 1 - ((1 - color.Green) * part), 1 - ((1 - color.Blue) * part));
	}

	/// <summary>
	/// Gives a color of Android.
	/// </summary>
	/// <param name="color">The color.</param>
	/// <param name="opacity">Its opacity.</param>
	/// <param name="inverted">Whether it is inverted, as its page.</param>
	/// <returns>The color.</returns>
	private static Color ToColor(Microsoft.Maui.Graphics.Color color, double opacity, bool inverted)
	{
		int Part(float value) => (int)Math.Round((inverted ? 1 - value : value) * 255);
		return Color.Argb((int)Math.Round(opacity * 255), Part(color.Red), Part(color.Green), Part(color.Blue));
	}

	/// <summary>
	/// Gives how much the letters of a text are widened: the font of the system has other widths, and each line is as wide as
	/// in the file.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The scale.</returns>
	private static float WideOf(PdfArtText text)
	{
		using var measure = new Paint(PaintFlags.AntiAlias) { TextSize = (float)text.Size };
		float width = measure.MeasureText(text.Text);
		return width <= 0 ? 1 : Math.Clamp((float)(PdfAnnotationText.Measure(text.Text, text.Size) / width), 0.5f, 1.5f);
	}

	/// <summary>
	/// Makes a path.
	/// </summary>
	/// <param name="steps">Its steps.</param>
	/// <returns>The path.</returns>
	private static Path ToPath(IReadOnlyList<PdfArtStep> steps)
	{
		var path = new Path();
		foreach (PdfArtStep step in steps)
		{
			switch (step.Verb)
			{
				case PdfArtVerb.Move:
					path.MoveTo((float)step.Point.X, (float)step.Point.Y);
					break;
				case PdfArtVerb.Line:
					path.LineTo((float)step.Point.X, (float)step.Point.Y);
					break;
				case PdfArtVerb.Curve:
					path.CubicTo((float)step.Control1.X, (float)step.Control1.Y, (float)step.Control2.X, (float)step.Control2.Y, (float)step.Point.X, (float)step.Point.Y);
					break;
				default:
					path.Close();
					break;
			}
		}

		return path;
	}
}
