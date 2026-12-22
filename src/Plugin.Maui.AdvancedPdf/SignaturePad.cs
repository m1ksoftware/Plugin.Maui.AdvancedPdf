// --------------------------------------------------------------------------------------------------------------------
// File:        SignaturePad.cs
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

using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf;

/// <summary>
/// A surface to sign with a finger or a pen: the strokes become a <see cref="PdfSignatureInk"/> for the
/// <see cref="PdfSigner"/> (vector, sharp at any size) or a PNG. Optional: an app can use its own pad.
/// </summary>
/// <remarks>
/// <para>
/// Drawn with the graphics of .NET MAUI, the same on every platform: the strokes, a dashed guide line with a cross at its
/// start (<see cref="GuideColor"/>) and a hint below it (<see cref="Placeholder"/>). The library has no texts of its own:
/// the hint and the accessible description (<c>SemanticProperties.Description</c>) are given by the app.
/// </para>
/// <para>
/// <see cref="HasSignature"/> tells when the ink is enough (<see cref="MinimumLength"/>), e.g. to enable the button that
/// confirms. A disabled pad (<c>IsEnabled</c>) shows the strokes and takes no new ones. Values not valid (a pen not
/// positive, a negative minimum length) are ignored, as MAUI does, and the value before stays.
/// </para>
/// </remarks>
public class SignaturePad : GraphicsView
{
	/// <summary>
	/// The bindable property of <see cref="StrokeColor"/>.
	/// </summary>
	public static readonly BindableProperty StrokeColorProperty =
		BindableProperty.Create(nameof(StrokeColor), typeof(Color), typeof(SignaturePad), Colors.Black, propertyChanged: Redraw);

	/// <summary>
	/// The bindable property of <see cref="StrokeWidth"/>.
	/// </summary>
	public static readonly BindableProperty StrokeWidthProperty =
		BindableProperty.Create(nameof(StrokeWidth), typeof(float), typeof(SignaturePad), 3f, validateValue: (_, v) => v is float w && float.IsFinite(w) && w > 0, propertyChanged: Redraw);

	/// <summary>
	/// The bindable property of <see cref="GuideColor"/>.
	/// </summary>
	public static readonly BindableProperty GuideColorProperty =
		BindableProperty.Create(nameof(GuideColor), typeof(Color), typeof(SignaturePad), Color.FromArgb("#D3D0CA"), propertyChanged: Redraw);

	/// <summary>
	/// The bindable property of <see cref="GuidePosition"/>.
	/// </summary>
	public static readonly BindableProperty GuidePositionProperty =
		BindableProperty.Create(nameof(GuidePosition), typeof(double), typeof(SignaturePad), 0.72, validateValue: (_, v) => v is double p && double.IsFinite(p), propertyChanged: Redraw);

	/// <summary>
	/// The bindable property of <see cref="Placeholder"/>.
	/// </summary>
	public static readonly BindableProperty PlaceholderProperty =
		BindableProperty.Create(nameof(Placeholder), typeof(string), typeof(SignaturePad), null, propertyChanged: Redraw);

	/// <summary>
	/// The bindable property of <see cref="PlaceholderColor"/>.
	/// </summary>
	public static readonly BindableProperty PlaceholderColorProperty =
		BindableProperty.Create(nameof(PlaceholderColor), typeof(Color), typeof(SignaturePad), Color.FromArgb("#8A867F"), propertyChanged: Redraw);

	/// <summary>
	/// The bindable property of <see cref="PlaceholderFontSize"/>.
	/// </summary>
	public static readonly BindableProperty PlaceholderFontSizeProperty =
		BindableProperty.Create(nameof(PlaceholderFontSize), typeof(double), typeof(SignaturePad), 13.0, validateValue: (_, v) => v is double f && double.IsFinite(f) && f > 0, propertyChanged: Redraw);

	/// <summary>
	/// The bindable property of <see cref="MinimumLength"/>.
	/// </summary>
	public static readonly BindableProperty MinimumLengthProperty =
		BindableProperty.Create(nameof(MinimumLength), typeof(double), typeof(SignaturePad), 40.0, validateValue: (_, v) => v is double l && double.IsFinite(l) && l >= 0, propertyChanged: (b, _, _) => ((SignaturePad)b).UpdateState());

	/// <summary>
	/// The key of <see cref="IsEmpty"/>. Before the public field that reads it: the static fields start in the order
	/// of the file.
	/// </summary>
	private static readonly BindablePropertyKey IsEmptyPropertyKey =
		BindableProperty.CreateReadOnly(nameof(IsEmpty), typeof(bool), typeof(SignaturePad), true);

	/// <summary>
	/// The key of <see cref="HasSignature"/>.
	/// </summary>
	private static readonly BindablePropertyKey HasSignaturePropertyKey =
		BindableProperty.CreateReadOnly(nameof(HasSignature), typeof(bool), typeof(SignaturePad), false);

	/// <summary>
	/// The bindable property of <see cref="IsEmpty"/>.
	/// </summary>
	public static readonly BindableProperty IsEmptyProperty = IsEmptyPropertyKey.BindableProperty;

	/// <summary>
	/// The bindable property of <see cref="HasSignature"/>.
	/// </summary>
	public static readonly BindableProperty HasSignatureProperty = HasSignaturePropertyKey.BindableProperty;

	/// <summary>
	/// The strokes.
	/// </summary>
	private readonly SignatureStrokes strokes = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="SignaturePad"/> class.
	/// </summary>
	public SignaturePad()
	{
		this.Drawable = new PadDrawable(this);
		this.StartInteraction += this.OnStartInteraction;
		this.DragInteraction += this.OnDragInteraction;
		this.EndInteraction += this.OnEndInteraction;
		this.CancelInteraction += this.OnCancelInteraction;
	}

	/// <summary>
	/// Occurs when a stroke ends, or the strokes change (<see cref="Undo"/>, <see cref="Clear"/>,
	/// <see cref="SetStrokes"/>).
	/// </summary>
	public event EventHandler? StrokesChanged;

	/// <summary>
	/// Gets or sets the color of the pen (default black).
	/// </summary>
	public Color StrokeColor
	{
		get => (Color)GetValue(StrokeColorProperty);
		set => SetValue(StrokeColorProperty, value);
	}

	/// <summary>
	/// Gets or sets the width of the pen, in device independent units (default 3; a positive number).
	/// </summary>
	public float StrokeWidth
	{
		get => (float)GetValue(StrokeWidthProperty);
		set => SetValue(StrokeWidthProperty, value);
	}

	/// <summary>
	/// Gets or sets the color of the guide line and of its cross; <see langword="null"/> or transparent for no guide.
	/// </summary>
	public Color? GuideColor
	{
		get => (Color?)GetValue(GuideColorProperty);
		set => SetValue(GuideColorProperty, value);
	}

	/// <summary>
	/// Gets or sets the height of the guide line, as a part of the height of the pad (default 0.72).
	/// </summary>
	public double GuidePosition
	{
		get => (double)GetValue(GuidePositionProperty);
		set => SetValue(GuidePositionProperty, value);
	}

	/// <summary>
	/// Gets or sets the hint below the guide line (e.g. "Sign above the line"), or <see langword="null"/>.
	/// </summary>
	public string? Placeholder
	{
		get => (string?)GetValue(PlaceholderProperty);
		set => SetValue(PlaceholderProperty, value);
	}

	/// <summary>
	/// Gets or sets the color of the hint.
	/// </summary>
	public Color PlaceholderColor
	{
		get => (Color)GetValue(PlaceholderColorProperty);
		set => SetValue(PlaceholderColorProperty, value);
	}

	/// <summary>
	/// Gets or sets the size of the font of the hint (default 13).
	/// </summary>
	public double PlaceholderFontSize
	{
		get => (double)GetValue(PlaceholderFontSizeProperty);
		set => SetValue(PlaceholderFontSizeProperty, value);
	}

	/// <summary>
	/// Gets or sets the length of ink that makes a signature, in device independent units (default 40): a tap or a short
	/// line by mistake is not one.
	/// </summary>
	public double MinimumLength
	{
		get => (double)GetValue(MinimumLengthProperty);
		set => SetValue(MinimumLengthProperty, value);
	}

	/// <summary>
	/// Gets a value indicating whether the pad has no strokes.
	/// </summary>
	public bool IsEmpty => (bool)GetValue(IsEmptyProperty);

	/// <summary>
	/// Gets a value indicating whether the ink is enough for a signature (<see cref="MinimumLength"/>).
	/// </summary>
	public bool HasSignature => (bool)GetValue(HasSignatureProperty);

	/// <summary>
	/// Gets the strokes, each one the points in order, in device independent units from the top left corner of the pad.
	/// </summary>
	public IReadOnlyList<IReadOnlyList<PointF>> Strokes => this.strokes.Copy();

	/// <summary>
	/// Removes the last stroke.
	/// </summary>
	public void Undo()
	{
		if (this.strokes.Undo())
		{
			this.OnStrokesChanged();
		}
	}

	/// <summary>
	/// Removes every stroke.
	/// </summary>
	public void Clear()
	{
		if (this.strokes.Count > 0)
		{
			this.strokes.Clear();
			this.OnStrokesChanged();
		}
	}

	/// <summary>
	/// Shows strokes kept before (e.g. while the page was rebuilt after a rotation), in place of the current ones.
	/// </summary>
	/// <param name="strokes">The strokes, as given by <see cref="Strokes"/>.</param>
	public void SetStrokes(IEnumerable<IEnumerable<PointF>> strokes)
	{
		ArgumentNullException.ThrowIfNull(strokes);
		this.strokes.Set(strokes);
		this.OnStrokesChanged();
	}

	/// <summary>
	/// Shows a signature kept before (e.g. <see cref="PdfSignatureInk.FromJson"/>), fitted in the pad with its shape, with
	/// its pen: the user can sign with it again, or clear it and draw another one.
	/// </summary>
	/// <param name="ink">The signature, of strokes.</param>
	/// <exception cref="ArgumentException">The signature is a picture: the pad holds strokes.</exception>
	public void SetInk(PdfSignatureInk ink)
	{
		ArgumentNullException.ThrowIfNull(ink);
		if (ink.IsImage)
		{
			throw new ArgumentException("The pad shows strokes, not pictures.", nameof(ink));
		}

		StrokeWidth = ink.StrokeWidth;
		StrokeColor = ink.StrokeColor;
		RectF bounds = ink.StrokeBounds();
		float width = (float)Width;
		float height = (float)Height;
		if (width <= 0 || height <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
		{
			this.SetStrokes(ink.Strokes);
			return;
		}

		// Fitted in the pad, above the guide line, with a margin
		float scale = Math.Min(1, Math.Min(width * 0.9f / bounds.Width, height * 0.8f / bounds.Height));
		float left = (width - (bounds.Width * scale)) / 2;
		float top = Math.Max(0, ((float)(height * Math.Clamp(GuidePosition, 0.1, 0.95)) - (bounds.Height * scale)) * 0.9f);
		this.SetStrokes(ink.Strokes.Select(stroke => stroke.Select(p => new PointF(left + ((p.X - bounds.X) * scale), top + ((p.Y - bounds.Y) * scale)))));
	}

	/// <summary>
	/// Gives the signature for the <see cref="PdfSigner"/>: the strokes with the pen of the pad.
	/// </summary>
	/// <returns>The signature, or <see langword="null"/> when the pad is empty.</returns>
	public PdfSignatureInk? ToInk()
		=> this.strokes.Count == 0 ? null : PdfSignatureInk.FromStrokes(this.strokes.Copy(), this.StrokeWidth, this.StrokeColor);

	/// <summary>
	/// Gives the signature as a PNG with a transparent background: the area of the strokes only, without the guide and the
	/// hint.
	/// </summary>
	/// <param name="scale">The pixels per device independent unit (default 3).</param>
	/// <param name="padding">The space around the strokes, in device independent units (default 4).</param>
	/// <returns>The bytes of the PNG, or <see langword="null"/> when the pad is empty.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The scale is not positive, or the padding is negative.</exception>
	/// <exception cref="PlatformNotSupportedException">Not on Android or iOS.</exception>
	public Task<byte[]?> ToPngAsync(float scale = 3, float padding = 4)
	{
		if (!float.IsFinite(scale) || scale <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be a positive number.");
		}

		if (!float.IsFinite(padding) || padding < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(padding), padding, "The padding must be a number not negative.");
		}

		if (this.strokes.Count == 0)
		{
			return Task.FromResult<byte[]?>(null);
		}

#if ANDROID || IOS || MACCATALYST || WINDOWS
		RectF bounds = PdfSignatureInk.FromStrokes(this.strokes.Copy(), this.StrokeWidth).StrokeBounds();
		bounds = bounds.Inflate(padding, padding);
		int width = Math.Max(1, (int)Math.Ceiling(bounds.Width * scale));
		int height = Math.Max(1, (int)Math.Ceiling(bounds.Height * scale));
		using var context = new Microsoft.Maui.Graphics.Platform.PlatformBitmapExportService().CreateContext(width, height, 1);
		ICanvas canvas = context.Canvas;
		canvas.Scale(scale, scale);
		canvas.Translate(-bounds.X, -bounds.Y);
		this.DrawStrokes(canvas);
		using var stream = new MemoryStream();
		context.Image.Save(stream, ImageFormat.Png);
		return Task.FromResult<byte[]?>(stream.ToArray());
#else
		throw new PlatformNotSupportedException("The PNG of the signature is made on Android, iOS, Mac Catalyst and Windows.");
#endif
	}

	/// <summary>
	/// Draws the strokes with the pen of the pad: curves through the middle of each segment, a dot for a single point.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	internal void DrawStrokes(ICanvas canvas)
	{
		canvas.StrokeColor = this.StrokeColor;
		canvas.FillColor = this.StrokeColor;
		canvas.StrokeSize = this.StrokeWidth;
		canvas.StrokeLineCap = LineCap.Round;
		canvas.StrokeLineJoin = LineJoin.Round;
		foreach (IReadOnlyList<PointF> stroke in this.strokes.Strokes)
		{
			if (stroke.Count == 1)
			{
				canvas.FillCircle(stroke[0], this.StrokeWidth / 2);
				continue;
			}

			var path = new PathF(stroke[0]);
			for (int i = 1; i < stroke.Count - 1; i++)
			{
				var middle = new PointF((stroke[i].X + stroke[i + 1].X) / 2, (stroke[i].Y + stroke[i + 1].Y) / 2);
				path.QuadTo(stroke[i], middle);
			}

			path.LineTo(stroke[^1]);
			canvas.DrawPath(path);
		}
	}

	/// <summary>
	/// Draws the guide line, its cross and the hint.
	/// </summary>
	/// <param name="canvas">The canvas.</param>
	/// <param name="area">The area of the pad.</param>
	internal void DrawGuide(ICanvas canvas, RectF area)
	{
		float inset = Math.Min(48, area.Width * 0.08f);
		float y = area.Top + (float)(area.Height * Math.Clamp(this.GuidePosition, 0.1, 0.95));
		if (this.GuideColor is Color guide && guide.Alpha > 0)
		{
			canvas.StrokeColor = guide;
			canvas.StrokeSize = 1.5f;
			canvas.StrokeDashPattern = [6, 4];
			canvas.DrawLine(area.Left + inset, y, area.Right - inset, y);
			canvas.StrokeDashPattern = null;

			// The cross at the start of the line
			float size = 7;
			float x = area.Left + (inset / 2);
			canvas.DrawLine(x - (size / 2), y - size - 3, x + (size / 2), y - 3);
			canvas.DrawLine(x - (size / 2), y - 3, x + (size / 2), y - size - 3);
		}

		if (!string.IsNullOrEmpty(this.Placeholder))
		{
			canvas.FontColor = this.PlaceholderColor;
			canvas.FontSize = (float)this.PlaceholderFontSize;
			canvas.DrawString(this.Placeholder, area.Left, y + 6, area.Width, Math.Max(0, area.Bottom - y - 6), HorizontalAlignment.Center, VerticalAlignment.Center);
		}
	}

	/// <summary>
	/// A property of the drawing changed: drawn again.
	/// </summary>
	/// <param name="bindable">The pad.</param>
	/// <param name="oldValue">The old value.</param>
	/// <param name="newValue">The new value.</param>
	private static void Redraw(BindableObject bindable, object oldValue, object newValue) => ((SignaturePad)bindable).Invalidate();

	/// <summary>
	/// A finger touched the pad: a stroke starts.
	/// </summary>
	/// <param name="sender">The pad.</param>
	/// <param name="e">The touches.</param>
	private void OnStartInteraction(object? sender, TouchEventArgs e)
	{
		if (!this.IsEnabled || e.Touches.Length == 0)
		{
			return;
		}

		this.strokes.Begin(e.Touches[0]);
		this.Invalidate();
	}

	/// <summary>
	/// The finger moved: the stroke continues.
	/// </summary>
	/// <param name="sender">The pad.</param>
	/// <param name="e">The touches.</param>
	private void OnDragInteraction(object? sender, TouchEventArgs e)
	{
		if (e.Touches.Length > 0 && this.strokes.Add(e.Touches[0]))
		{
			this.Invalidate();
		}
	}

	/// <summary>
	/// The finger left the pad: the stroke ends.
	/// </summary>
	/// <param name="sender">The pad.</param>
	/// <param name="e">The touches.</param>
	private void OnEndInteraction(object? sender, TouchEventArgs e)
	{
		if (this.strokes.End(e.Touches.Length > 0 && e.IsInsideBounds ? e.Touches[0] : null))
		{
			this.OnStrokesChanged();
		}
	}

	/// <summary>
	/// The touch was taken by the system (e.g. a gesture of the page): the stroke ends where it was.
	/// </summary>
	/// <param name="sender">The pad.</param>
	/// <param name="e">Nothing.</param>
	private void OnCancelInteraction(object? sender, EventArgs e)
	{
		if (this.strokes.End())
		{
			this.OnStrokesChanged();
		}
	}

	/// <summary>
	/// The strokes changed: the state, the drawing and the event.
	/// </summary>
	private void OnStrokesChanged()
	{
		this.UpdateState();
		this.Invalidate();
		this.StrokesChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Updates <see cref="IsEmpty"/> and <see cref="HasSignature"/>.
	/// </summary>
	private void UpdateState()
	{
		this.SetValue(IsEmptyPropertyKey, this.strokes.Count == 0);
		this.SetValue(HasSignaturePropertyKey, this.strokes.Count > 0 && this.strokes.Length >= Math.Max(0, this.MinimumLength));
	}

	/// <summary>
	/// Draws the pad: the guide below, the strokes above.
	/// </summary>
	/// <param name="pad">The pad.</param>
	private sealed class PadDrawable(SignaturePad pad) : IDrawable
	{
		/// <summary>
		/// Draws the pad.
		/// </summary>
		/// <param name="canvas">The canvas.</param>
		/// <param name="dirtyRect">The area to draw.</param>
		public void Draw(ICanvas canvas, RectF dirtyRect)
		{
			canvas.SaveState();
			pad.DrawGuide(canvas, new RectF(0, 0, (float)pad.Width, (float)pad.Height));
			pad.DrawStrokes(canvas);
			canvas.RestoreState();
		}
	}
}
