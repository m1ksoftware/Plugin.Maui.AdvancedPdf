// --------------------------------------------------------------------------------------------------------------------
// File:        PdfAnnotationFile.cs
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

using System.Globalization;
using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf.Annotations;

/// <summary>
/// Why the annotations were not written.
/// </summary>
public enum PdfAnnotationError
{
	/// <summary>
	/// They were written.
	/// </summary>
	None,

	/// <summary>
	/// No document is shown.
	/// </summary>
	NoDocument,

	/// <summary>
	/// The file is not a PDF document, or it is damaged.
	/// </summary>
	Unreadable,

	/// <summary>
	/// The document needs a password.
	/// </summary>
	PasswordRequired,

	/// <summary>
	/// The password is wrong.
	/// </summary>
	WrongPassword,

	/// <summary>
	/// The password opens the document but does not allow to change it: the one of the owner is needed
	/// (<see cref="PdfAnnotationSaveOptions.Password"/>).
	/// </summary>
	OwnerPasswordRequired,

	/// <summary>
	/// The document has a digital signature, which would stop being valid
	/// (<see cref="PdfAnnotationSaveOptions.AllowInvalidatingDigitalSignatures"/>).
	/// </summary>
	DigitallySigned,

	/// <summary>
	/// The file is no longer the one the annotations were read from.
	/// </summary>
	FileChanged,

	/// <summary>
	/// The file could not be written (<see cref="PdfAnnotationSaveResult.Exception"/>).
	/// </summary>
	Failed,
}

/// <summary>
/// How the annotations are written.
/// </summary>
public sealed record PdfAnnotationSaveOptions
{
	/// <summary>
	/// Gets the password of the owner of a protected document, which stays protected as it is. By default the one that
	/// opened the document in the view.
	/// </summary>
	public string? Password { get; init; }

	/// <summary>
	/// Gets a value indicating whether a document with a digital signature may be written, which makes the signature not
	/// valid (default <see langword="false"/>).
	/// </summary>
	public bool AllowInvalidatingDigitalSignatures { get; init; }

	/// <summary>
	/// Writes the options as a text, without the password: it could end in a log.
	/// </summary>
	/// <param name="builder">Receives the text.</param>
	/// <returns><see langword="true"/>: there is something to write.</returns>
	private bool PrintMembers(StringBuilder builder)
	{
		builder.Append(CultureInfo.InvariantCulture, $"{nameof(this.Password)} = {(this.Password == null ? "none" : "***")}, {nameof(this.AllowInvalidatingDigitalSignatures)} = {this.AllowInvalidatingDigitalSignatures}");
		return true;
	}
}

/// <summary>
/// How the writing of the annotations went.
/// </summary>
/// <param name="Error">Why they were not written; <see cref="PdfAnnotationError.None"/> when they were.</param>
/// <param name="Exception">The exception, when there was one.</param>
public sealed record PdfAnnotationSaveResult(PdfAnnotationError Error, Exception? Exception = null)
{
	/// <summary>
	/// Gets a value indicating whether the annotations were written.
	/// </summary>
	public bool Succeeded => this.Error == PdfAnnotationError.None;

	/// <summary>
	/// Gets a value indicating whether a text with letters out of the Latin alphabets was written without how it looks, because
	/// the app registered no font (<see cref="AdvancedPdfOptions.AddFont"/>): this library shows it, some readers may not.
	/// </summary>
	public bool LacksFont { get; init; }
}

/// <summary>
/// Reads and writes the annotations of a PDF file without a view.
/// </summary>
/// <remarks>
/// The work runs on a background thread, with FreePDF. The document is written again as a whole; its content, its fields
/// and the annotations not changed stay as they are. The first 2,000 annotations of a page and 10,000 of a document are
/// read, as long as they have less than 200,000 points of drawing on a page and 1,000,000 in the document; more of them are
/// not of a document made to be read.
/// </remarks>
public static class PdfAnnotationFile
{
	/// <summary>
	/// Reads the annotations of a document.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <param name="password">The password to open it, when protected; <see langword="null"/> otherwise.</param>
	/// <param name="cancellation">Stops the reading.</param>
	/// <returns>The annotations, page by page; none when the document has none or cannot be opened.</returns>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static async Task<IReadOnlyList<PdfAnnotation>> ReadAsync(string path, string? password = null, CancellationToken cancellation = default)
		=> [.. (await ReadOriginsAsync(path, password, cancellation).ConfigureAwait(false)).Select(origin => origin.Annotation)];

	/// <summary>
	/// Adds annotations to a document, writing the result to another file or to the same one, through a temporary file. One
	/// that its page already has (<see cref="PdfAnnotation.Id"/>) is replaced.
	/// </summary>
	/// <param name="inputPath">The document.</param>
	/// <param name="outputPath">The document with the annotations; replaced when it exists, only when written.</param>
	/// <param name="annotations">The annotations.</param>
	/// <param name="options">How they are written, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	/// <exception cref="ArgumentException">The values of an annotation are not valid.</exception>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static async Task<PdfAnnotationSaveResult> AddAsync(string inputPath, string outputPath, IEnumerable<PdfAnnotation> annotations, PdfAnnotationSaveOptions? options = null, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(annotations);
		PdfAnnotation[] added = [.. annotations.Select(annotation => annotation.Checked()).GroupBy(annotation => (annotation.Page, annotation.Id)).Select(same => same.Last())];
		return (await SaveAsync(inputPath, outputPath, _ => new([.. added.Select(annotation => (annotation, (PdfAnnotationOrigin?)null))], [], [], 0, 0), options, cancellation).ConfigureAwait(false)).Result;
	}

	/// <summary>
	/// Removes annotations from a document (with their pop-ups and the answers to them), writing the result to another file
	/// or to the same one, through a temporary file.
	/// </summary>
	/// <param name="inputPath">The document.</param>
	/// <param name="outputPath">The document without the annotations; replaced when it exists, only when written.</param>
	/// <param name="which">Which annotations are removed; <see langword="null"/> for all the ones the library reads.</param>
	/// <param name="options">How the document is written, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static async Task<PdfAnnotationSaveResult> RemoveAsync(string inputPath, string outputPath, Func<PdfAnnotation, bool>? which = null, PdfAnnotationSaveOptions? options = null, CancellationToken cancellation = default)
		=> (await SaveAsync(inputPath, outputPath, document => new([], [.. PdfAnnotationReader.Read(document, cancellation).Where(origin => which?.Invoke(origin.Annotation) ?? true)], [], 0, 0), options, cancellation).ConfigureAwait(false)).Result;

	/// <summary>
	/// Reads the annotations of a document, with their places in the file.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <param name="cancellation">Stops the reading.</param>
	/// <returns>The annotations; none when the document cannot be opened.</returns>
	internal static Task<List<PdfAnnotationOrigin>> ReadOriginsAsync(string path, string? password, CancellationToken cancellation)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		return Task.Run(
			() =>
			{
				try
				{
					using var input = new MemoryStream(File.ReadAllBytes(path));
					using PdfDocument? document = PdfReader.Open(input, password, PdfDocumentOpenMode.Import, args => args.Abort = true);
					return document == null ? [] : PdfAnnotationReader.Read(document, cancellation);
				}
				catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
				{
					return [];
				}
			},
			cancellation);
	}

	/// <summary>
	/// Makes a copy of a document without the annotations the library shows, for an engine that would draw them again.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <param name="password">The password that opened it, or <see langword="null"/>.</param>
	/// <param name="cancellation">Stops before the copy is made.</param>
	/// <returns>The copy, protected as the document; <see langword="null"/> when there is nothing to remove, or it cannot be.</returns>
	internal static Task<byte[]?> CopyWithoutAnnotationsAsync(string path, string? password, CancellationToken cancellation)
		=> Task.Run<byte[]?>(
			() =>
			{
				try
				{
					using var input = new MemoryStream(File.ReadAllBytes(path));
					using PdfDocument? document = PdfSigner.Open(input, password, PdfOutputSecurity.Unchanged).Document;
					List<PdfAnnotationOrigin> shown = document == null ? [] : PdfAnnotationReader.Read(document, cancellation);
					if (shown.Count == 0)
					{
						return null;
					}

					new PdfAnnotationWriter(document!, null).RemoveShown(shown);
					cancellation.ThrowIfCancellationRequested();
					using var copy = new MemoryStream();
					document!.Save(copy, false);
					return copy.ToArray();
				}
				catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
				{
					return null;
				}
			},
			cancellation);

	/// <summary>
	/// Writes changes of the annotations of a document to a file, through a temporary file next to it.
	/// </summary>
	/// <param name="inputPath">The document.</param>
	/// <param name="outputPath">The document changed.</param>
	/// <param name="changes">Gives the changes, from the document.</param>
	/// <param name="options">How they are written.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went, and the annotations with their places in the file written.</returns>
	internal static async Task<(PdfAnnotationSaveResult Result, List<PdfAnnotationOrigin> Written)> SaveAsync(string inputPath, string outputPath, Func<PdfDocument, PdfAnnotationChanges> changes, PdfAnnotationSaveOptions? options, CancellationToken cancellation)
	{
		ArgumentException.ThrowIfNullOrEmpty(inputPath);
		ArgumentException.ThrowIfNullOrEmpty(outputPath);
		string output = PdfFileReplace.RealPath(outputPath);
		string temporary = PdfFileReplace.TemporaryOf(output);
		try
		{
			(PdfAnnotationSaveResult result, List<PdfAnnotationOrigin> written) = await SaveAsync(
				inputPath,
				document =>
				{
					using FileStream file = PdfFileReplace.Create(temporary, output);
					document.Save(file, false);
				},
				changes,
				options,
				cancellation).ConfigureAwait(false);
			if (result.Succeeded)
			{
				PdfFileReplace.Replace(temporary, output);
			}

			return (result, written);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return (new(PdfAnnotationError.Failed, exception), []);
		}
		finally
		{
			PdfSigner.TryDelete(temporary);
		}
	}

	/// <summary>
	/// Copies a document whose annotations did not change, through a temporary file: nothing is written again.
	/// </summary>
	/// <param name="inputPath">The document.</param>
	/// <param name="outputPath">The copy.</param>
	/// <param name="cancellation">Stops the copy.</param>
	/// <returns>How it went.</returns>
	internal static async Task<PdfAnnotationSaveResult> CopyAsync(string inputPath, string outputPath, CancellationToken cancellation)
	{
		string output = PdfFileReplace.RealPath(outputPath);
		if (PdfFileReplace.AreSame(inputPath, output))
		{
			return new(PdfAnnotationError.None);
		}

		string temporary = PdfFileReplace.TemporaryOf(output);
		try
		{
			using (FileStream written = PdfFileReplace.Create(temporary, output))
			{
				PdfAnnotationSaveResult result = await CopyAsync(inputPath, written, cancellation).ConfigureAwait(false);
				if (!result.Succeeded)
				{
					return result;
				}
			}

			PdfFileReplace.Replace(temporary, output);
			return new(PdfAnnotationError.None);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new(PdfAnnotationError.Failed, exception);
		}
		finally
		{
			PdfSigner.TryDelete(temporary);
		}
	}

	/// <summary>
	/// Copies a document whose annotations did not change to a stream.
	/// </summary>
	/// <param name="inputPath">The document.</param>
	/// <param name="output">Receives the document, from its position.</param>
	/// <param name="cancellation">Stops the copy.</param>
	/// <returns>How it went.</returns>
	internal static async Task<PdfAnnotationSaveResult> CopyAsync(string inputPath, Stream output, CancellationToken cancellation)
	{
		try
		{
			using FileStream input = File.OpenRead(inputPath);
			await input.CopyToAsync(output, cancellation).ConfigureAwait(false);
			return new(PdfAnnotationError.None);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ObjectDisposedException)
		{
			return new(PdfAnnotationError.Failed, exception);
		}
	}

	/// <summary>
	/// Writes changes of the annotations of a document to a stream, only when everything went well.
	/// </summary>
	/// <param name="inputPath">The document.</param>
	/// <param name="output">Receives the document changed, from its position.</param>
	/// <param name="changes">Gives the changes, from the document.</param>
	/// <param name="options">How they are written.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	internal static async Task<PdfAnnotationSaveResult> SaveAsync(string inputPath, Stream output, Func<PdfDocument, PdfAnnotationChanges> changes, PdfAnnotationSaveOptions? options, CancellationToken cancellation)
	{
		// As large as the document from the start: growing, it would take twice as much
		using var written = new MemoryStream();
		(PdfAnnotationSaveResult result, _) = await SaveAsync(
			inputPath,
			document =>
			{
				written.Capacity = (int)Math.Min(int.MaxValue / 2, new FileInfo(inputPath).Length + 65536);
				document.Save(written, false);
			},
			changes,
			options,
			cancellation).ConfigureAwait(false);
		if (!result.Succeeded)
		{
			return result;
		}

		try
		{
			// From here on it is written whole
			cancellation.ThrowIfCancellationRequested();
			written.Position = 0;
			await written.CopyToAsync(output, CancellationToken.None).ConfigureAwait(false);
			return result;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ObjectDisposedException)
		{
			return new(PdfAnnotationError.Failed, exception);
		}
	}

	/// <summary>
	/// Opens a document, changes its annotations and writes it, on a background thread.
	/// </summary>
	/// <param name="inputPath">The document.</param>
	/// <param name="write">Writes the document changed.</param>
	/// <param name="changes">Gives the changes, from the document.</param>
	/// <param name="options">How they are written.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went, and the annotations with their places in the document written.</returns>
	private static async Task<(PdfAnnotationSaveResult Result, List<PdfAnnotationOrigin> Written)> SaveAsync(string inputPath, Action<PdfDocument> write, Func<PdfDocument, PdfAnnotationChanges> changes, PdfAnnotationSaveOptions? options, CancellationToken cancellation)
	{
		options ??= new();
		string? font;
		try
		{
			// For the texts out of the alphabets of the fonts every reader has; without a font of the app they are told
			font = await PdfSignatureFonts.PrepareAsync(null, AdvancedPdfOptions.Current, cancellation).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
		{
			font = null;
		}

		return await Task.Run<(PdfAnnotationSaveResult, List<PdfAnnotationOrigin>)>(
			() =>
			{
				try
				{
					using var input = new MemoryStream(File.ReadAllBytes(inputPath));
					(PdfDocument? document, PdfSignError error, Exception? exception) = PdfSigner.Open(input, options.Password, PdfOutputSecurity.Unchanged);
					if (document == null)
					{
						return (new(ErrorOf(error), exception), []);
					}

					using (document)
					{
						if (!options.AllowInvalidatingDigitalSignatures && new PdfSignatureDocument(document).HasDigitalSignature())
						{
							return (new(PdfAnnotationError.DigitallySigned), []);
						}

						PdfAnnotationChanges asked = changes(document);
						if (asked.Written.Any(item => item.Annotation.Page > document.PageCount))
						{
							return (new(PdfAnnotationError.Failed, new ArgumentException($"The document has {document.PageCount} pages.")), []);
						}

						var writer = new PdfAnnotationWriter(document, font);
						if (writer.Write(asked) is not { } places)
						{
							return (new(PdfAnnotationError.FileChanged), []);
						}

						cancellation.ThrowIfCancellationRequested();
						write(document);
						return (new(PdfAnnotationError.None) { LacksFont = writer.LacksFont }, places());
					}
				}
				catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
				{
					return (new(PdfAnnotationError.Failed, exception), []);
				}
			},
			cancellation).ConfigureAwait(false);
	}

	/// <summary>
	/// Gives the error of the annotations for one of the opening of a document.
	/// </summary>
	/// <param name="error">The error.</param>
	/// <returns>The error of the annotations.</returns>
	private static PdfAnnotationError ErrorOf(PdfSignError error) => error switch
	{
		PdfSignError.Unreadable => PdfAnnotationError.Unreadable,
		PdfSignError.PasswordRequired => PdfAnnotationError.PasswordRequired,
		PdfSignError.WrongPassword => PdfAnnotationError.WrongPassword,
		PdfSignError.OwnerPasswordRequired => PdfAnnotationError.OwnerPasswordRequired,
		_ => PdfAnnotationError.Failed,
	};
}
