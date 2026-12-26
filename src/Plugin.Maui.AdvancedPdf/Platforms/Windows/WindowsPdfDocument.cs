// --------------------------------------------------------------------------------------------------------------------
// File:        WindowsPdfDocument.cs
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

using Plugin.Maui.AdvancedPdf.Layout;
using Plugin.Maui.AdvancedPdf.Security;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;
using WinPdfDocument = Windows.Data.Pdf.PdfDocument;
using WinPdfPageRenderOptions = Windows.Data.Pdf.PdfPageRenderOptions;

namespace Plugin.Maui.AdvancedPdf.Platforms.Windows;

/// <summary>
/// Windows: a document opened by the engine of the system (<c>Windows.Data.Pdf</c>), which also opens the documents
/// protected by a password. The pages are drawn as pixels (BGRA, premultiplied) one at a time; the text, the links and
/// the outline are read by PdfPig, as on Android.
/// </summary>
internal sealed class WindowsPdfDocument : IDisposable
{
	/// <summary>
	/// The error of <c>Windows.Data.Pdf</c> for a missing or wrong password (ERROR_WRONG_PASSWORD).
	/// </summary>
	private const int WrongPasswordResult = unchecked((int)0x8007052B);

	/// <summary>
	/// The points of a device independent pixel of Windows (1/96 inch): the sizes of <c>Windows.Data.Pdf</c> are in them.
	/// </summary>
	private const double PointsPerDip = 72d / 96d;

	/// <summary>
	/// One drawing at a time: the engine is not used by two at once.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// The document of the engine.
	/// </summary>
	private readonly WinPdfDocument document;

	/// <summary>
	/// The size of each page as seen, in points.
	/// </summary>
	private readonly PdfSize[] sizes;

	/// <summary>
	/// Whether the document is closed.
	/// </summary>
	private bool closed;

	/// <summary>
	/// The document in memory, for one that is not a file.
	/// </summary>
	private IRandomAccessStream? memory;

	/// <summary>
	/// Initializes a new instance of the <see cref="WindowsPdfDocument"/> class.
	/// </summary>
	/// <param name="document">The document of the engine.</param>
	/// <param name="path">The file.</param>
	/// <param name="password">The password that opened it, or <see langword="null"/>.</param>
	private WindowsPdfDocument(WinPdfDocument document, string path, string? password)
	{
		this.document = document;
		this.Path = path;
		this.Password = password;
		this.sizes = new PdfSize[(int)document.PageCount];
		for (uint i = 0; i < document.PageCount; i++)
		{
			using var page = document.GetPage(i);
			this.sizes[i] = new PdfSize(page.Size.Width * PointsPerDip, page.Size.Height * PointsPerDip);
		}
	}

	/// <summary>
	/// Gets the pages.
	/// </summary>
	public int PageCount => this.sizes.Length;

	/// <summary>
	/// Gets the size of each page as seen (crop box and rotation), in points.
	/// </summary>
	public IReadOnlyList<PdfSize> PageSizes => this.sizes;

	/// <summary>
	/// Gets the file, also read by PdfPig for the text.
	/// </summary>
	public string Path { get; }

	/// <summary>
	/// Gets the password that opened the document, or <see langword="null"/>.
	/// </summary>
	public string? Password { get; }

	/// <summary>
	/// Opens a document with a password, or without.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Stops before opening.</param>
	/// <returns>The document, or why it is not open.</returns>
	public static async Task<PdfOpenResult<WindowsPdfDocument>> OpenAsync(string path, string? password, CancellationToken cancellationToken)
	{
		if (!File.Exists(path))
		{
			return new(PdfOpenStatus.FileNotFound);
		}

		cancellationToken.ThrowIfCancellationRequested();
		try
		{
			StorageFile file = await StorageFile.GetFileFromPathAsync(System.IO.Path.GetFullPath(path));
			WinPdfDocument opened = password == null
				? await WinPdfDocument.LoadFromFileAsync(file)
				: await WinPdfDocument.LoadFromFileAsync(file, password);
			return new(PdfOpenStatus.Opened, new WindowsPdfDocument(opened, path, password));
		}
		catch (Exception exception) when (exception.HResult == WrongPasswordResult)
		{
			return new(password == null ? PdfOpenStatus.NeedsPassword : PdfOpenStatus.WrongPassword);
		}
		catch (FileNotFoundException exception)
		{
			return new(PdfOpenStatus.FileNotFound, null, exception);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return new(PdfOpenStatus.Unreadable, null, exception);
		}
	}

	/// <summary>
	/// Opens a document held in memory.
	/// </summary>
	/// <param name="bytes">The document.</param>
	/// <param name="path">The file it comes from.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <returns>The document, or <see langword="null"/> when the engine does not open it.</returns>
	public static async Task<WindowsPdfDocument?> OpenAsync(byte[] bytes, string path, string? password)
	{
		try
		{
			// The engine reads the stream as long as it is open
			IRandomAccessStream stream = new MemoryStream(bytes, false).AsRandomAccessStream();
			WinPdfDocument opened = password == null
				? await WinPdfDocument.LoadFromStreamAsync(stream)
				: await WinPdfDocument.LoadFromStreamAsync(stream, password);
			return new WindowsPdfDocument(opened, path, password) { memory = stream };
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return null;
		}
	}

	/// <summary>
	/// Draws a whole page at a width in pixels.
	/// </summary>
	/// <param name="index">The page, from 0.</param>
	/// <param name="width">The width, in pixels (the height follows the shape of the page).</param>
	/// <param name="background">The color under the page.</param>
	/// <param name="inverted">Whether the colors are inverted (night mode).</param>
	/// <param name="cancellationToken">Stops before drawing.</param>
	/// <returns>The pixels (BGRA, premultiplied) and their size; <see langword="null"/> when closed or not drawn.</returns>
	public async Task<(byte[] Pixels, int Width, int Height)?> RenderAsync(int index, int width, global::Windows.UI.Color background, bool inverted, CancellationToken cancellationToken)
	{
		if (index < 0 || index >= this.sizes.Length || width < 1)
		{
			return null;
		}

		await this.gate.WaitAsync(cancellationToken);
		try
		{
			if (this.closed)
			{
				return null;
			}

			using var page = this.document.GetPage((uint)index);
			using var stream = new InMemoryRandomAccessStream();
			var options = new WinPdfPageRenderOptions
			{
				DestinationWidth = (uint)width,
				DestinationHeight = (uint)Math.Max(1, Math.Round(width * this.sizes[index].Height / this.sizes[index].Width)),
				BackgroundColor = background,
				BitmapEncoderId = BitmapEncoder.BmpEncoderId,
			};
			await page.RenderToStreamAsync(stream, options);
			BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
			PixelDataProvider data = await decoder.GetPixelDataAsync(
				BitmapPixelFormat.Bgra8,
				BitmapAlphaMode.Premultiplied,
				new BitmapTransform(),
				ExifOrientationMode.IgnoreExifOrientation,
				ColorManagementMode.DoNotColorManage);
			byte[] pixels = data.DetachPixelData();
			if (inverted)
			{
				Invert(pixels);
			}

			return (pixels, (int)decoder.PixelWidth, (int)decoder.PixelHeight);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
		{
			// A page the engine cannot draw: left empty
			return null;
		}
		finally
		{
			this.gate.Release();
		}
	}

	/// <summary>
	/// Closes the document, after the drawing in progress.
	/// </summary>
	public void Dispose()
	{
		this.gate.Wait();
		try
		{
			this.closed = true;
			this.memory?.Dispose();
			this.memory = null;
		}
		finally
		{
			this.gate.Release();
		}
	}

	/// <summary>
	/// Inverts the colors of premultiplied BGRA pixels, keeping their transparency.
	/// </summary>
	/// <param name="pixels">The pixels.</param>
	internal static void Invert(byte[] pixels)
	{
		for (int i = 0; i + 3 < pixels.Length; i += 4)
		{
			byte alpha = pixels[i + 3];
			pixels[i] = (byte)(alpha - pixels[i]);
			pixels[i + 1] = (byte)(alpha - pixels[i + 1]);
			pixels[i + 2] = (byte)(alpha - pixels[i + 2]);
		}
	}
}
