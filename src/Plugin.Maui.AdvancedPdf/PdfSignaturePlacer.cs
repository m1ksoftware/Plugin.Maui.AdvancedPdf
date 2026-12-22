// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignaturePlacer.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-19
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

using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;
using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// Lets the user place a signature on a page by hand: a box with the signature over a <see cref="PdfView"/>, dragged with
/// the finger (or the mouse) and resized from its corner, while the document scrolls and zooms under it. A tap on a page
/// moves the box there. <see cref="GetTarget"/> gives the area on the page under the box, for
/// <see cref="FixedAreaPlacement"/>.
/// </summary>
/// <remarks>
/// Put it over the viewer, in the same cell of a <c>Grid</c> (it covers the viewer and lets every touch outside the box
/// reach it), and show it only while the user places the signature. The control has no texts: the app shows its own
/// buttons ("Sign here", "Cancel").
/// </remarks>
public class PdfSignaturePlacer : ContentView
{
	/// <summary>
	/// The bindable property of <see cref="Viewer"/>.
	/// </summary>
	public static readonly BindableProperty ViewerProperty =
		BindableProperty.Create(nameof(Viewer), typeof(PdfView), typeof(PdfSignaturePlacer), null, propertyChanged: (b, o, n) => ((PdfSignaturePlacer)b).OnViewerChanged((PdfView?)o, (PdfView?)n));

	/// <summary>
	/// The bindable property of <see cref="Ink"/>.
	/// </summary>
	public static readonly BindableProperty InkProperty =
		BindableProperty.Create(nameof(Ink), typeof(PdfSignatureInk), typeof(PdfSignaturePlacer), null, propertyChanged: (b, _, _) => ((PdfSignaturePlacer)b).OnInkChanged());

	/// <summary>
	/// The bindable property of <see cref="AccentColor"/>.
	/// </summary>
	public static readonly BindableProperty AccentColorProperty =
		BindableProperty.Create(nameof(AccentColor), typeof(Color), typeof(PdfSignaturePlacer), Color.FromRgb(47, 128, 237), propertyChanged: (b, _, _) => ((PdfSignaturePlacer)b).ApplyColors());

	/// <summary>
	/// The bindable property of <see cref="KeepAspectRatio"/>.
	/// </summary>
	public static readonly BindableProperty KeepAspectRatioProperty =
		BindableProperty.Create(nameof(KeepAspectRatio), typeof(bool), typeof(PdfSignaturePlacer), true);

	/// <summary>
	/// The bindable property of <see cref="MinimumBoxWidth"/>.
	/// </summary>
	public static readonly BindableProperty MinimumBoxWidthProperty =
		BindableProperty.Create(nameof(MinimumBoxWidth), typeof(double), typeof(PdfSignaturePlacer), 48d);

	/// <summary>
	/// The bindable property of <see cref="MoveOnTap"/>.
	/// </summary>
	public static readonly BindableProperty MoveOnTapProperty =
		BindableProperty.Create(nameof(MoveOnTap), typeof(bool), typeof(PdfSignaturePlacer), true);

	/// <summary>
	/// The side of the handle that resizes the box.
	/// </summary>
	private const double HandleSize = 26;

	/// <summary>
	/// The layout of the box, transparent to the touches around it.
	/// </summary>
	private readonly AbsoluteLayout surface;

	/// <summary>
	/// The box: the signature with a dashed border.
	/// </summary>
	private readonly Border box;

	/// <summary>
	/// The handle in the bottom right corner.
	/// </summary>
	private readonly Border handle;

	/// <summary>
	/// The signature drawn as strokes.
	/// </summary>
	private readonly GraphicsView strokes;

	/// <summary>
	/// The signature as a picture.
	/// </summary>
	private readonly Image picture;

	/// <summary>
	/// The box, in units of the control.
	/// </summary>
	private Rect area;

	/// <summary>
	/// The box when the finger started moving it.
	/// </summary>
	private Rect started;

	/// <summary>
	/// Whether the box was placed (otherwise it is centred at the first size).
	/// </summary>
	private bool placed;

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfSignaturePlacer"/> class.
	/// </summary>
	public PdfSignaturePlacer()
	{
		this.strokes = new GraphicsView { Drawable = new InkDrawable(this), InputTransparent = true, BackgroundColor = Colors.Transparent };
		this.picture = new Image { Aspect = Aspect.AspectFit, InputTransparent = true, IsVisible = false };
		this.box = new Border
		{
			StrokeThickness = 1.5,
			StrokeDashArray = [5, 3],
			StrokeShape = new RoundRectangle { CornerRadius = 4 },
			Padding = 0,
			Content = new Grid { Children = { this.strokes, this.picture } },
		};
		this.handle = new Border
		{
			WidthRequest = HandleSize,
			HeightRequest = HandleSize,
			StrokeThickness = 2,
			Stroke = Colors.White,
			StrokeShape = new Ellipse(),
		};
		SemanticProperties.SetDescription(this.box, "Signature");

		var move = new PanGestureRecognizer();
		move.PanUpdated += this.OnMove;
		this.box.GestureRecognizers.Add(move);
		var resize = new PanGestureRecognizer();
		resize.PanUpdated += this.OnResize;
		this.handle.GestureRecognizers.Add(resize);

		this.surface = new AbsoluteLayout { InputTransparent = true, CascadeInputTransparent = false, Children = { this.box, this.handle } };
		Content = this.surface;
		InputTransparent = true;
		CascadeInputTransparent = false;
		this.ApplyColors();
	}

	/// <summary>
	/// Raised when the user moves or resizes the box.
	/// </summary>
	public event EventHandler? AreaChanged;

	/// <summary>
	/// Gets or sets the viewer under the control.
	/// </summary>
	public PdfView? Viewer
	{
		get => (PdfView?)GetValue(ViewerProperty);
		set => SetValue(ViewerProperty, value);
	}

	/// <summary>
	/// Gets or sets the signature shown in the box (e.g. <see cref="SignaturePad.ToInk"/>); its shape gives the shape of
	/// the box.
	/// </summary>
	public PdfSignatureInk? Ink
	{
		get => (PdfSignatureInk?)GetValue(InkProperty);
		set => SetValue(InkProperty, value);
	}

	/// <summary>
	/// Gets or sets the color of the border and of the handle (default a blue).
	/// </summary>
	public Color AccentColor
	{
		get => (Color)GetValue(AccentColorProperty);
		set => SetValue(AccentColorProperty, value);
	}

	/// <summary>
	/// Gets or sets a value indicating whether the box keeps the shape of the signature when resized (default).
	/// </summary>
	public bool KeepAspectRatio
	{
		get => (bool)GetValue(KeepAspectRatioProperty);
		set => SetValue(KeepAspectRatioProperty, value);
	}

	/// <summary>
	/// Gets or sets the narrowest the box can be made, in units of the view (default 48).
	/// </summary>
	public double MinimumBoxWidth
	{
		get => (double)GetValue(MinimumBoxWidthProperty);
		set => SetValue(MinimumBoxWidthProperty, value);
	}

	/// <summary>
	/// Gets or sets a value indicating whether a tap on a page moves the box there (default).
	/// </summary>
	public bool MoveOnTap
	{
		get => (bool)GetValue(MoveOnTapProperty);
		set => SetValue(MoveOnTapProperty, value);
	}

	/// <summary>
	/// Gets or sets the box, in units of the control (from its top left corner): to place it from code, or to read it.
	/// </summary>
	public Rect BoxBounds
	{
		get => this.area;
		set
		{
			this.placed = true;
			this.SetArea(value);
		}
	}

	/// <summary>
	/// Gives the area under the box on the page under its middle, for <see cref="FixedAreaPlacement"/>: in points on the
	/// page as seen, kept within the page.
	/// </summary>
	/// <returns>The page and the area; <see langword="null"/> without document, or when the box is not over a page.</returns>
	public PdfSignatureTarget? GetTarget()
	{
		PdfView? viewer = Viewer;
		if (viewer == null || this.area.Width <= 0)
		{
			return null;
		}

		// The box in the units of the viewer (the control covers it, possibly from another corner)
		Point offset = this.OffsetToViewer(viewer);
		Rect inViewer = new(this.area.X + offset.X, this.area.Y + offset.Y, this.area.Width, this.area.Height);
		if (viewer.ViewToPage(inViewer.Center) is not { } middle)
		{
			return null;
		}

		// The page in the view: its corner and its scale (the pages are upright in the view)
		if (viewer.PageToView(middle.Page, Point.Zero) is not { } origin || viewer.PageToView(middle.Page, new Point(1000, 0)) is not { } across)
		{
			return null;
		}

		double scale = (across.X - origin.X) / 1000;
		Size page = viewer.GetPageSize(middle.Page);
		if (scale <= 0 || page.Width <= 0)
		{
			return null;
		}

		var onPage = new Rect((inViewer.X - origin.X) / scale, (inViewer.Y - origin.Y) / scale, inViewer.Width / scale, inViewer.Height / scale);
		Rect inside = onPage.Intersect(new Rect(0, 0, page.Width, page.Height));
		return inside.Width >= 1 && inside.Height >= 1 ? new PdfSignatureTarget(middle.Page, inside) : null;
	}

	/// <summary>
	/// Puts the box back in the middle of the view, at its first size.
	/// </summary>
	public void Reset()
	{
		this.placed = false;
		this.PlaceFirst();
	}

	/// <summary>
	/// A new size: the box is placed the first time, and kept within the control.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	protected override void OnSizeAllocated(double width, double height)
	{
		base.OnSizeAllocated(width, height);
		if (this.placed)
		{
			this.SetArea(this.area);
		}
		else
		{
			this.PlaceFirst();
		}
	}

	/// <summary>
	/// Gives the shape of the signature: width on height.
	/// </summary>
	/// <returns>The ratio; 2 without signature.</returns>
	private double InkRatio()
	{
		PdfSignatureInk? ink = Ink;
		if (ink == null)
		{
			return 2;
		}

		if (!ink.IsImage)
		{
			RectF bounds = ink.StrokeBounds();
			return bounds.Height > 0 && bounds.Width > 0 ? Math.Clamp(bounds.Width / bounds.Height, 0.5, 8) : 2;
		}

		return 2;
	}

	/// <summary>
	/// Places the box in the middle of the control, at half its width (at most 260).
	/// </summary>
	private void PlaceFirst()
	{
		if (Width <= 0 || Height <= 0)
		{
			return;
		}

		double width = Math.Min(260, Math.Max(MinimumBoxWidth, Width * 0.5));
		double height = width / this.InkRatio();
		this.SetArea(new Rect((Width - width) / 2, (Height - height) / 2, width, height));
	}

	/// <summary>
	/// Moves the box, within the control.
	/// </summary>
	/// <param name="next">The box.</param>
	private void SetArea(Rect next)
	{
		double width = Math.Clamp(next.Width, Math.Min(MinimumBoxWidth, Math.Max(1, Width)), Math.Max(MinimumBoxWidth, Width));
		double height = Math.Clamp(next.Height, 16, Math.Max(16, Height));
		double x = Math.Clamp(next.X, 0, Math.Max(0, Width - width));
		double y = Math.Clamp(next.Y, 0, Math.Max(0, Height - height));
		this.area = new Rect(x, y, width, height);
		AbsoluteLayout.SetLayoutBounds(this.box, this.area);
		AbsoluteLayout.SetLayoutFlags(this.box, AbsoluteLayoutFlags.None);
		AbsoluteLayout.SetLayoutBounds(this.handle, new Rect(this.area.Right - (HandleSize / 2), this.area.Bottom - (HandleSize / 2), HandleSize, HandleSize));
		this.strokes.Invalidate();
	}

	/// <summary>
	/// The finger moves the box.
	/// </summary>
	/// <param name="sender">The recognizer.</param>
	/// <param name="e">The movement.</param>
	private void OnMove(object? sender, PanUpdatedEventArgs e)
	{
		switch (e.StatusType)
		{
			case GestureStatus.Started:
				this.started = this.area;
				break;
			case GestureStatus.Running:
				this.placed = true;
				this.SetArea(this.started.Offset(e.TotalX, e.TotalY));
				break;
			case GestureStatus.Completed:
				AreaChanged?.Invoke(this, EventArgs.Empty);
				break;
		}
	}

	/// <summary>
	/// The finger resizes the box from its corner (keeping the shape of the signature when asked).
	/// </summary>
	/// <param name="sender">The recognizer.</param>
	/// <param name="e">The movement.</param>
	private void OnResize(object? sender, PanUpdatedEventArgs e)
	{
		switch (e.StatusType)
		{
			case GestureStatus.Started:
				this.started = this.area;
				break;
			case GestureStatus.Running:
				this.placed = true;
				double width = Math.Max(MinimumBoxWidth, this.started.Width + e.TotalX);
				double height = KeepAspectRatio ? width / Math.Max(0.01, this.started.Width / this.started.Height) : Math.Max(16, this.started.Height + e.TotalY);
				this.SetArea(new Rect(this.started.X, this.started.Y, width, height));
				break;
			case GestureStatus.Completed:
				AreaChanged?.Invoke(this, EventArgs.Empty);
				break;
		}
	}

	/// <summary>
	/// A tap on a page: the box goes there, centred on the finger.
	/// </summary>
	/// <param name="sender">The viewer.</param>
	/// <param name="e">The page and the point.</param>
	private void OnPageTapped(object? sender, PdfPageTappedEventArgs e)
	{
		if (!MoveOnTap || !IsVisible || Viewer?.PageToView(e.Page, e.Position) is not { } point)
		{
			return;
		}

		Point offset = this.OffsetToViewer(Viewer);
		this.placed = true;
		this.SetArea(new Rect(point.X - offset.X - (this.area.Width / 2), point.Y - offset.Y - (this.area.Height / 2), this.area.Width, this.area.Height));
		AreaChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Gives where the control starts in the viewer: none when both fill the same cell.
	/// </summary>
	/// <param name="viewer">The viewer.</param>
	/// <returns>The offset from the control to the viewer.</returns>
	private Point OffsetToViewer(PdfView viewer)
		=> ReferenceEquals(viewer.Parent, Parent) ? new Point(Bounds.X - viewer.Bounds.X, Bounds.Y - viewer.Bounds.Y) : Point.Zero;

	/// <summary>
	/// Follows the taps of the viewer.
	/// </summary>
	/// <param name="previous">The previous viewer.</param>
	/// <param name="viewer">The viewer.</param>
	private void OnViewerChanged(PdfView? previous, PdfView? viewer)
	{
		if (previous != null)
		{
			previous.PageTapped -= this.OnPageTapped;
		}

		if (viewer != null)
		{
			viewer.PageTapped += this.OnPageTapped;
		}
	}

	/// <summary>
	/// A new signature: drawn, and the box takes its shape.
	/// </summary>
	private void OnInkChanged()
	{
		PdfSignatureInk? ink = Ink;
		this.picture.IsVisible = ink?.IsImage == true;
		this.strokes.IsVisible = ink?.IsImage != true;
		if (ink?.IsImage == true)
		{
			byte[] bytes = ink.Image.ToArray();
			this.picture.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
		}
		else
		{
			this.picture.Source = null;
		}

		if (this.area.Width > 0)
		{
			this.SetArea(new Rect(this.area.X, this.area.Y, this.area.Width, this.area.Width / this.InkRatio()));
		}

		this.strokes.Invalidate();
	}

	/// <summary>
	/// Applies the color to the border, the handle and the light fill of the box.
	/// </summary>
	private void ApplyColors()
	{
		Color accent = AccentColor ?? Colors.CornflowerBlue;
		this.box.Stroke = accent;
		this.box.BackgroundColor = accent.WithAlpha(0.08f);
		this.handle.BackgroundColor = accent;
	}

	/// <summary>
	/// Draws the strokes of the signature fitted in the box, keeping their shape.
	/// </summary>
	/// <param name="owner">The control.</param>
	private sealed class InkDrawable(PdfSignaturePlacer owner) : IDrawable
	{
		/// <summary>
		/// Draws the strokes.
		/// </summary>
		/// <param name="canvas">The canvas.</param>
		/// <param name="dirtyRect">The area of the view.</param>
		public void Draw(ICanvas canvas, RectF dirtyRect)
		{
			PdfSignatureInk? ink = owner.Ink;
			if (ink == null || ink.IsImage || ink.Strokes.Count == 0)
			{
				return;
			}

			RectF bounds = ink.StrokeBounds();
			float width = Math.Max(1, bounds.Width);
			float height = Math.Max(1, bounds.Height);
			float scale = Math.Min(dirtyRect.Width / width, dirtyRect.Height / height);
			canvas.SaveState();
			canvas.Translate(dirtyRect.X + ((dirtyRect.Width - (width * scale)) / 2), dirtyRect.Y + ((dirtyRect.Height - (height * scale)) / 2));
			canvas.Scale(scale, scale);
			canvas.Translate(-bounds.X, -bounds.Y);
			canvas.StrokeColor = ink.StrokeColor;
			canvas.FillColor = ink.StrokeColor;
			canvas.StrokeSize = ink.StrokeWidth;
			canvas.StrokeLineCap = LineCap.Round;
			canvas.StrokeLineJoin = LineJoin.Round;
			foreach (IReadOnlyList<PointF> stroke in ink.Strokes)
			{
				if (stroke.Count == 1)
				{
					canvas.FillCircle(stroke[0], ink.StrokeWidth / 2);
					continue;
				}

				var path = new PathF(stroke[0]);
				for (int i = 1; i < stroke.Count - 1; i++)
				{
					path.QuadTo(stroke[i], new PointF((stroke[i].X + stroke[i + 1].X) / 2, (stroke[i].Y + stroke[i + 1].Y) / 2));
				}

				path.LineTo(stroke[^1]);
				canvas.DrawPath(path);
			}

			canvas.RestoreState();
		}
	}
}
