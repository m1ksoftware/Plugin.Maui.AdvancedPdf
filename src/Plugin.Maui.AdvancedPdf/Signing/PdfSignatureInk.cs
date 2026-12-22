// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSignatureInk.cs
// Project:     Plugin.Maui.AdvancedPdf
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

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// A handwritten signature, as data: a picture (PNG or JPEG) or the strokes of the pen. Where it comes from is up to the
/// app: the <see cref="SignaturePad"/> of the library, a pad of the app (e.g. the <c>DrawingView</c> of the .NET MAUI
/// Community Toolkit), a stored signature.
/// </summary>
/// <remarks>
/// The strokes are drawn as vector paths: sharp at any zoom and smaller than a picture. Their coordinates are those of the
/// pad (any unit, downwards): the signature keeps their shape and is scaled into its area, the width of the pen with it.
/// </remarks>
public sealed class PdfSignatureInk
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PdfSignatureInk"/> class.
	/// </summary>
	/// <param name="image">The picture, or empty.</param>
	/// <param name="strokes">The strokes, or empty.</param>
	/// <param name="strokeWidth">The width of the pen, in the unit of the strokes.</param>
	/// <param name="strokeColor">The color of the pen.</param>
	private PdfSignatureInk(ReadOnlyMemory<byte> image, IReadOnlyList<IReadOnlyList<PointF>> strokes, float strokeWidth, Color strokeColor)
	{
		this.Image = image;
		this.Strokes = strokes;
		this.StrokeWidth = strokeWidth;
		this.StrokeColor = strokeColor;
	}

	/// <summary>
	/// Gets the picture (PNG or JPEG); empty for a signature made of strokes.
	/// </summary>
	public ReadOnlyMemory<byte> Image { get; }

	/// <summary>
	/// Gets the strokes, each one the points of the pen in order; empty for a picture.
	/// </summary>
	public IReadOnlyList<IReadOnlyList<PointF>> Strokes { get; }

	/// <summary>
	/// Gets the width of the pen, in the unit of the strokes.
	/// </summary>
	public float StrokeWidth { get; }

	/// <summary>
	/// Gets the color of the pen.
	/// </summary>
	public Color StrokeColor { get; }

	/// <summary>
	/// Gets a value indicating whether the signature is a picture.
	/// </summary>
	public bool IsImage => !this.Image.IsEmpty;

	/// <summary>
	/// Creates a signature from a picture: PNG (also with transparency) or JPEG, upright (the orientation written by a
	/// camera in a JPEG is not applied).
	/// </summary>
	/// <param name="image">The bytes of the picture.</param>
	/// <returns>The signature.</returns>
	/// <exception cref="ArgumentException">The picture is empty.</exception>
	public static PdfSignatureInk FromImage(byte[] image)
	{
		ArgumentNullException.ThrowIfNull(image);
		if (image.Length == 0)
		{
			throw new ArgumentException("The picture of the signature is empty.", nameof(image));
		}

		return new(image.ToArray(), [], 0, Colors.Black);
	}

	/// <summary>
	/// Creates a signature from the strokes of a pen.
	/// </summary>
	/// <param name="strokes">The strokes, each one the points of the pen in order (a single point is a dot).</param>
	/// <param name="strokeWidth">The width of the pen, in the unit of the points (default 3).</param>
	/// <param name="strokeColor">The color of the pen (default black).</param>
	/// <returns>The signature.</returns>
	/// <exception cref="ArgumentException">There is no point, or the width is not positive.</exception>
	public static PdfSignatureInk FromStrokes(IEnumerable<IEnumerable<PointF>> strokes, float strokeWidth = 3, Color? strokeColor = null)
	{
		ArgumentNullException.ThrowIfNull(strokes);
		if (!(strokeWidth > 0) || float.IsInfinity(strokeWidth))
		{
			throw new ArgumentException("The width of the pen must be positive.", nameof(strokeWidth));
		}

		List<IReadOnlyList<PointF>> copy = [];
		foreach (IEnumerable<PointF>? stroke in strokes)
		{
			PointF[] points = stroke?.Where(p => float.IsFinite(p.X) && float.IsFinite(p.Y)).ToArray() ?? [];
			if (points.Length > 0)
			{
				copy.Add(points);
			}
		}

		if (copy.Count == 0)
		{
			throw new ArgumentException("The signature has no stroke.", nameof(strokes));
		}

		return new(ReadOnlyMemory<byte>.Empty, copy, strokeWidth, strokeColor ?? Colors.Black);
	}

	/// <summary>
	/// Gives the signature as a compact JSON text, to keep it (e.g. in the preferences or the account of the user) and
	/// sign again without drawing it: the strokes with the width and the color of the pen, or the picture in base 64.
	/// </summary>
	/// <returns>The text, read back by <see cref="FromJson"/>.</returns>
	/// <remarks>The text is the signature of the user: keep it as the app keeps other personal data (e.g. in a secure storage).</remarks>
	public string ToJson()
	{
		using var buffer = new MemoryStream();
		using (var writer = new Utf8JsonWriter(buffer))
		{
			writer.WriteStartObject();
			writer.WriteNumber("v", 1);
			if (this.IsImage)
			{
				writer.WriteString("image", Convert.ToBase64String(this.Image.Span));
			}
			else
			{
				writer.WriteNumber("strokeWidth", Math.Round(this.StrokeWidth, 2));
				writer.WriteString("strokeColor", this.StrokeColor.ToArgbHex(includeAlpha: true));
				writer.WriteStartArray("strokes");
				foreach (IReadOnlyList<PointF> stroke in this.Strokes)
				{
					writer.WriteStartArray();
					foreach (PointF point in stroke)
					{
						writer.WriteNumberValue(Math.Round(point.X, 1));
						writer.WriteNumberValue(Math.Round(point.Y, 1));
					}

					writer.WriteEndArray();
				}

				writer.WriteEndArray();
			}

			writer.WriteEndObject();
		}

		return Encoding.UTF8.GetString(buffer.ToArray());
	}

	/// <summary>
	/// Reads a signature kept with <see cref="ToJson"/>.
	/// </summary>
	/// <param name="json">The text.</param>
	/// <returns>The signature.</returns>
	/// <exception cref="FormatException">The text is not a signature.</exception>
	public static PdfSignatureInk FromJson(string json)
	{
		ArgumentNullException.ThrowIfNull(json);
		try
		{
			using JsonDocument document = JsonDocument.Parse(json);
			JsonElement root = document.RootElement;
			if (root.TryGetProperty("image", out JsonElement image))
			{
				return FromImage(Convert.FromBase64String(image.GetString() ?? string.Empty));
			}

			var strokes = new List<List<PointF>>();
			foreach (JsonElement stroke in root.GetProperty("strokes").EnumerateArray())
			{
				double[] values = [.. stroke.EnumerateArray().Select(v => v.GetDouble())];
				if (values.Length % 2 != 0)
				{
					throw new FormatException("A stroke has an odd number of coordinates.");
				}

				strokes.Add([.. Enumerable.Range(0, values.Length / 2).Select(i => new PointF((float)values[2 * i], (float)values[(2 * i) + 1]))]);
			}

			float width = root.TryGetProperty("strokeWidth", out JsonElement w) ? (float)w.GetDouble() : 3;
			Color? color = root.TryGetProperty("strokeColor", out JsonElement c) && c.GetString() is { Length: > 0 } hex ? Color.FromArgb(hex) : null;
			return FromStrokes(strokes, width, color);
		}
		catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException)
		{
			throw new FormatException("The text is not a signature kept by PdfSignatureInk.ToJson.", exception);
		}
	}

	/// <summary>
	/// Gives the area covered by the strokes, the width of the pen included.
	/// </summary>
	/// <returns>The area, in the unit of the strokes; empty for a picture.</returns>
	internal RectF StrokeBounds()
	{
		if (this.Strokes.Count == 0)
		{
			return RectF.Zero;
		}

		float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
		foreach (IReadOnlyList<PointF> stroke in this.Strokes)
		{
			foreach (PointF point in stroke)
			{
				left = Math.Min(left, point.X);
				top = Math.Min(top, point.Y);
				right = Math.Max(right, point.X);
				bottom = Math.Max(bottom, point.Y);
			}
		}

		float half = this.StrokeWidth / 2;
		return new(left - half, top - half, right - left + this.StrokeWidth, bottom - top + this.StrokeWidth);
	}
}
