// --------------------------------------------------------------------------------------------------------------------
// File:        PdfArtAnnotation.cs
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
using CoreText;
using Foundation;
using PdfKit;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Text;
using UIKit;
using Annotation = Plugin.Maui.AdvancedPdf.Annotations.PdfAnnotation;
using NativeAnnotation = PdfKit.PdfAnnotation;

namespace Plugin.Maui.AdvancedPdf.Platforms.iOS;

/// <summary>
/// iOS: an annotation of the library on a page of PDFKit, which draws it with the page (also in the thumbnails) through
/// <see cref="Draw(PdfDisplayBox, CGContext)"/>. A highlighter is one of PDFKit: it draws the others apart from the page,
/// where they cannot darken it, and would hide the text.
/// </summary>
internal sealed class PdfArtAnnotation : NativeAnnotation
{
	/// <summary>
	/// The space of the page.
	/// </summary>
	private readonly PdfPageSpace space;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfArtAnnotation"/> class.
	/// </summary>
	/// <param name="source">The annotation.</param>
	/// <param name="space">The space of its page.</param>
	public PdfArtAnnotation(Annotation source, PdfPageSpace space)
		: base(BoundsOf(source, space), new NSString(source.Kind == PdfAnnotationKind.Highlight ? "Highlight" : "Stamp"), null)
	{
		this.Source = source;
		this.space = space;
		if (source.Kind == PdfAnnotationKind.Highlight)
		{
			this.Color = UIColor.FromRGBA(source.Color.Red, source.Color.Green, source.Color.Blue, (float)(source.Opacity * source.Color.Alpha));
			this.QuadrilateralPoints = [.. source.Areas.SelectMany(this.CornersOf)];
		}
	}

	/// <summary>
	/// Gets the annotation.
	/// </summary>
	public Annotation Source { get; }

	/// <summary>
	/// Draws an annotation.
	/// </summary>
	/// <param name="context">The context, in points of the page as seen: from the top left corner, downwards.</param>
	/// <param name="annotation">The annotation.</param>
	/// <param name="overPage">Whether the page is in the context: over another view a highlighter cannot darken it.</param>
	public static void Draw(CGContext context, Annotation annotation, bool overPage)
	{
		PdfAnnotationArt art = PdfAnnotationArt.Of(annotation);
		CGRect clip = context.GetClipBoundingBox();
		var drawn = new Rect(clip.X, clip.Y, clip.Width, clip.Height);
		if (!art.Bounds.IntersectsWith(drawn))
		{
			return;
		}

		context.SaveState();

		// The layer below is as large as this: one as large as the screen for each annotation takes too long
		Rect area = art.Bounds.Inflate(1, 1);
		context.ClipToRect(new CGRect(area.X, area.Y, area.Width, area.Height));
		context.TranslateCTM((nfloat)art.Offset.X, (nfloat)art.Offset.Y);
		drawn = drawn.Offset(-art.Offset.X, -art.Offset.Y);
		context.SetLineCap(CGLineCap.Round);
		context.SetLineJoin(CGLineJoin.Round);
		context.SetAlpha((nfloat)(art.Multiplies && !overPage ? art.Opacity * 0.45 : art.Opacity));
		if (art.Multiplies && overPage)
		{
			context.SetBlendMode(CGBlendMode.Multiply);
		}

		// One drawing: what is under does not show through what is over it
		context.BeginTransparencyLayer();
		foreach (PdfArtPath path in art.Paths.Where(path => path.Area.IntersectsWith(drawn)))
		{
			Draw(context, path);
		}

		foreach (PdfArtText text in art.Texts)
		{
			Draw(context, text);
		}

		context.EndTransparencyLayer();
		context.RestoreState();
	}

	/// <summary>
	/// Draws the annotation on its page, on the thread of PDFKit.
	/// </summary>
	/// <param name="box">The box of the page shown.</param>
	/// <param name="context">The context, of the page or of the annotation alone.</param>
	public override void Draw(PdfDisplayBox box, CGContext context)
	{
		if (this.Source.Kind == PdfAnnotationKind.Highlight)
		{
			base.Draw(box, context);
			return;
		}

		(double m11, double m12, double m21, double m22, double x, double y) = this.space.DisplayToUser();
		if (this.Page is not { } page)
		{
			return;
		}

		context.SaveState();
		this.ToPage(context, page);
		context.ConcatCTM(new CGAffineTransform((nfloat)m11, (nfloat)m12, (nfloat)m21, (nfloat)m22, (nfloat)x, (nfloat)y));
		Draw(context, this.Source, true);
		context.RestoreState();
	}

	/// <summary>
	/// Gives the area of an annotation in the space of its page.
	/// </summary>
	/// <param name="source">The annotation.</param>
	/// <param name="space">The space.</param>
	/// <returns>The area.</returns>
	private static CGRect BoundsOf(Annotation source, PdfPageSpace space)
	{
		// Never larger than the page: PDFKit draws it on a layer of this size
		Rect area = PdfAnnotationArt.Of(source).Bounds.Inflate(1, 1).Intersect(new(0, 0, space.DisplaySize.Width, space.DisplaySize.Height));
		(double x1, double y1) = space.ToUser(area.Left, area.Top);
		(double x2, double y2) = space.ToUser(area.Right, area.Bottom);
		return new CGRect(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
	}

	/// <summary>
	/// Puts a context in the space of the page. PDFKit gives two of them: the one of a page as seen (the thumbnails), to turn
	/// as the page, or the one of a layer as large as the annotation (the pages in the view), which PDFKit turns itself: there
	/// only the origin of the page is missing.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <param name="page">The page.</param>
	private void ToPage(CGContext context, PdfPage page)
	{
		CGPoint origin = page.GetBoundsForBox(PdfDisplayBox.Crop).Location;
		CGRect clip = context.GetClipBoundingBox();
		CGRect layer = this.Bounds;
		layer.Offset(-origin.X, -origin.Y);
		if (Near(clip.Left, layer.Left) && Near(clip.Top, layer.Top) && Near(clip.Right, layer.Right) && Near(clip.Bottom, layer.Bottom))
		{
			context.TranslateCTM(-origin.X, -origin.Y);
		}
		else
		{
			page.TransformContext(context, PdfDisplayBox.Crop);
		}

		// The layer is made of whole pixels
		static bool Near(nfloat a, nfloat b) => Math.Abs((double)(a - b)) < 3;
	}

	/// <summary>
	/// Gives the corners of an area as PDFKit wants them: from the origin of the annotation, the upper ones first.
	/// </summary>
	/// <param name="area">The area, on the page as seen.</param>
	/// <returns>The four corners.</returns>
	private IEnumerable<CGPoint> CornersOf(Rect area)
	{
		CGPoint origin = this.Bounds.Location;
		return new[] { new Point(area.Left, area.Top), new Point(area.Right, area.Top), new Point(area.Left, area.Bottom), new Point(area.Right, area.Bottom) }.Select(corner =>
		{
			(double x, double y) = this.space.ToUser(corner.X, corner.Y);
			return new CGPoint(x - origin.X, y - origin.Y);
		});
	}

	/// <summary>
	/// Draws a path.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <param name="path">The path.</param>
	private static void Draw(CGContext context, PdfArtPath path)
	{
		bool fills = path.Fill is { Alpha: > 0 };
		bool strokes = path is { Stroke.Alpha: > 0, Width: > 0 };
		if (!fills && !strokes)
		{
			return;
		}

		context.BeginPath();
		foreach (PdfArtStep step in path.Steps)
		{
			switch (step.Verb)
			{
				case PdfArtVerb.Move:
					context.MoveTo((nfloat)step.Point.X, (nfloat)step.Point.Y);
					break;
				case PdfArtVerb.Line:
					context.AddLineToPoint((nfloat)step.Point.X, (nfloat)step.Point.Y);
					break;
				case PdfArtVerb.Curve:
					context.AddCurveToPoint((nfloat)step.Control1.X, (nfloat)step.Control1.Y, (nfloat)step.Control2.X, (nfloat)step.Control2.Y, (nfloat)step.Point.X, (nfloat)step.Point.Y);
					break;
				default:
					context.ClosePath();
					break;
			}
		}

		if (fills)
		{
			context.SetFillColor(path.Fill!.Red, path.Fill.Green, path.Fill.Blue, 1);
		}

		if (strokes)
		{
			context.SetStrokeColor(path.Stroke!.Red, path.Stroke.Green, path.Stroke.Blue, 1);
			context.SetLineWidth((nfloat)path.Width);
		}

		context.DrawPath(fills && strokes ? CGPathDrawingMode.FillStroke : fills ? CGPathDrawingMode.Fill : CGPathDrawingMode.Stroke);
	}

	/// <summary>
	/// Draws a line of text with Helvetica, and the fonts of the system for the letters it does not have.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <param name="text">The text.</param>
	private static void Draw(CGContext context, PdfArtText text)
	{
		using var font = new CTFont("Helvetica", (nfloat)text.Size);
		using var color = new CGColor(text.Color.Red, text.Color.Green, text.Color.Blue, 1);
		using var words = new NSAttributedString(text.Text, new CTStringAttributes { Font = font, ForegroundColor = color });
		using var line = new CTLine(words);

		// As wide as in the file, also with the letters of another font
		double width = line.GetTypographicBounds(out _, out _, out _);
		double wide = width <= 0 ? 1 : Math.Clamp(PdfAnnotationText.Measure(text.Text, text.Size) / width, 0.5, 1.5);

		// The context goes down: the letters are turned up again
		context.SaveState();
		context.TranslateCTM((nfloat)text.X, (nfloat)text.Baseline);
		context.ScaleCTM((nfloat)wide, -1);
		context.TextMatrix = CGAffineTransform.MakeIdentity();
		context.TextPosition = CGPoint.Empty;
		line.Draw(context);
		context.RestoreState();
	}
}
