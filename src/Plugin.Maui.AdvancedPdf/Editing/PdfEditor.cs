// --------------------------------------------------------------------------------------------------------------------
// File:        PdfEditor.cs
// Project:     Plugin.Maui.AdvancedPdf
// Created:     2026-12-29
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

using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;
using Plugin.Maui.AdvancedPdf.Annotations;
using Plugin.Maui.AdvancedPdf.Signing;

namespace Plugin.Maui.AdvancedPdf.Editing;

/// <summary>
/// Edits PDF documents: turns, deletes, moves and inserts pages, merges documents, fills and flattens forms, changes the
/// protection and the data of the document (<see cref="PdfEdit"/>). No view is needed.
/// </summary>
/// <remarks>
/// <para>
/// The work runs on a background thread, with FreePDF. The document is written again as a whole, once for all the changes; a
/// view that shows the file shows the changes after <see cref="PdfView.Reload"/>.
/// </para>
/// <para>
/// A protected document is edited only with the password of its owner: the one to open it is not enough
/// (<see cref="PdfEditError.OwnerPasswordRequired"/>), also to take its pages.
/// </para>
/// </remarks>
public static class PdfEditor
{
	/// <summary>
	/// Edits a document from a file to another (or to the same file), through a temporary file: a file is never left half
	/// written.
	/// </summary>
	/// <param name="edit">The changes.</param>
	/// <param name="inputPath">The document.</param>
	/// <param name="outputPath">The document edited; replaced when it exists, only when written.</param>
	/// <param name="options">How the document is edited, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static Task<PdfEditResult> ApplyAsync(PdfEdit edit, string inputPath, string outputPath, PdfEditOptions? options = null, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(edit);
		ArgumentException.ThrowIfNullOrEmpty(inputPath);
		ArgumentException.ThrowIfNullOrEmpty(outputPath);
		return WriteFileAsync(outputPath, write => RunAsync(() => new MemoryStream(File.ReadAllBytes(inputPath)), edit.Copy(), write, options ?? new(), cancellation));
	}

	/// <summary>
	/// Edits a document from a stream to another.
	/// </summary>
	/// <param name="edit">The changes.</param>
	/// <param name="input">The document, read from its position to its end (any stream).</param>
	/// <param name="output">Receives the document edited from its position (any writable stream), only when it went well.</param>
	/// <param name="options">How the document is edited, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static async Task<PdfEditResult> ApplyAsync(PdfEdit edit, Stream input, Stream output, PdfEditOptions? options = null, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(edit);
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(output);
		if (!output.CanWrite)
		{
			throw new ArgumentException("The output stream is not writable.", nameof(output));
		}

		PdfEdit asked = edit.Copy();
		try
		{
			// FreePDF reads a document from the start of a seekable stream: any other one is copied first
			Stream source = input;
			if (!input.CanSeek || input.Position != 0)
			{
				source = input.CanSeek ? new MemoryStream(CapacityFor(input.Length - input.Position)) : new MemoryStream();
				await input.CopyToAsync(source, cancellation).ConfigureAwait(false);
				source.Position = 0;
			}

			using var written = new MemoryStream();
			PdfEditResult result = await RunAsync(
				() => source,
				asked,
				document =>
				{
					// As large as the document from the start: growing, it would take twice as much
					written.Capacity = CapacityFor(source.Length + 65536);
					document.Save(written, false);
				},
				options ?? new(),
				cancellation).ConfigureAwait(false);
			if (result.Succeeded)
			{
				// From here on it is written whole
				cancellation.ThrowIfCancellationRequested();
				if (ReferenceEquals(source, input))
				{
					input.Seek(0, SeekOrigin.End);
				}

				written.Position = 0;
				await written.CopyToAsync(output, CancellationToken.None).ConfigureAwait(false);
			}

			return result;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
		{
			return new(PdfEditError.Failed, exception);
		}
	}

	/// <summary>
	/// Gives the size of a buffer.
	/// </summary>
	/// <param name="length">The bytes it should hold.</param>
	/// <returns>The size: a buffer that must be larger grows.</returns>
	private static int CapacityFor(long length) => (int)Math.Clamp(length, 0, int.MaxValue / 2);

	/// <summary>
	/// Makes a new document with the pages of others, one after the other: with their annotations, their fields, their links
	/// and their outlines. With one document and some of its pages, it takes them out to a document of their own.
	/// </summary>
	/// <param name="documents">The documents and their pages, in order; a path for a whole document.</param>
	/// <param name="outputPath">The new document, which can be one of them; replaced when it exists, only when written.</param>
	/// <param name="edit">Changes of the new document (e.g. its protection), or <see langword="null"/> for none.</param>
	/// <param name="options">How it is made, or <see langword="null"/> for the defaults; the passwords are of each document (<see cref="PdfPageSource.Password"/>).</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	/// <remarks>
	/// The new document has the title, the author and the other data of the first one, and no protection unless
	/// <paramref name="edit"/> asks for it, also when the others are protected. What belongs to a document as a whole is not
	/// taken: the files attached, the numbers of the pages, the structure for the screen readers. To keep them, add the
	/// others to the first document (<see cref="PdfEdit.AppendPages"/>).
	/// </remarks>
	/// <exception cref="ArgumentException">There are no documents.</exception>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static Task<PdfEditResult> MergeAsync(IEnumerable<PdfPageSource> documents, string outputPath, PdfEdit? edit = null, PdfEditOptions? options = null, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(documents);
		ArgumentException.ThrowIfNullOrEmpty(outputPath);
		var merge = new PdfEdit();
		foreach (PdfPageSource source in documents)
		{
			merge.AppendPages(source);
		}

		if (merge.Count == 0)
		{
			throw new ArgumentException("There are no documents to merge.", nameof(documents));
		}

		PdfEdit all = merge.With(edit);
		return WriteFileAsync(outputPath, write => RunAsync(null, all, write, options ?? new(), cancellation));
	}

	/// <summary>
	/// Reads what a document says of itself and the fields of its form.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <param name="password">The password to open it, when protected (with the one of the owner, <see cref="PdfDocumentDetails.CanEdit"/>).</param>
	/// <param name="cancellation">Stops the reading.</param>
	/// <returns>The data; with an error when the document cannot be read.</returns>
	/// <remarks>
	/// The first 10,000 fields are read, and a text of a field up to 50,000 characters.
	/// </remarks>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static Task<PdfDocumentDetails> ReadAsync(string path, string? password = null, CancellationToken cancellation = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		return Task.Run(
			() =>
			{
				try
				{
					using PdfDocument document = OpenToRead(path, password, true);
					PdfSecuritySettings security = document.SecuritySettings;
					var pages = new PdfSignatureDocument(document);
					return new PdfDocumentDetails(PdfEditError.None)
					{
						PageSizes = [.. Enumerable.Range(1, document.PageCount).Select(pages.GetPageSize)],
						Metadata = PdfMetadataEditing.Read(document),
						IsProtected = security.IsEncrypted,
						CanEdit = security.HasFullPermission,
						Permissions = security.IsEncrypted ? PermissionsOf(security) : PdfPermissions.All,
						IsDigitallySigned = pages.HasDigitalSignature(),
						Fields = PdfFormReader.Read(document, cancellation),
					};
				}
				catch (PdfEditException exception)
				{
					return new PdfDocumentDetails(exception.Error, exception.InnerException);
				}
				catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
				{
					return new PdfDocumentDetails(PdfEditError.Unreadable, exception);
				}
			},
			cancellation);
	}

	/// <summary>
	/// Opens a document to read it, or to take its pages.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <param name="keepSecurity">Whether the document tells how it is protected; its pages are taken without the protection.</param>
	/// <returns>The document.</returns>
	/// <exception cref="PdfEditException">It cannot be opened.</exception>
	internal static PdfDocument OpenToRead(string path, string? password, bool keepSecurity = false)
	{
		try
		{
			// The bytes are of the document as long as it is used: FreePDF reads the streams from them
			var input = new MemoryStream(File.ReadAllBytes(path));
			return PdfReader.Open(input, password, PdfDocumentOpenMode.Import, args => args.Abort = true, new PdfReaderOptions { DoNotResetEncryption = keepSecurity })
				?? throw new PdfEditException(password == null ? PdfEditError.PasswordRequired : PdfEditError.WrongPassword);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new PdfEditException(PdfEditError.Failed, exception);
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or PdfEditException))
		{
			throw new PdfEditException(PdfEditError.Unreadable, exception);
		}
	}

	/// <summary>
	/// Writes a document to a file, through a temporary file next to it.
	/// </summary>
	/// <param name="outputPath">The file.</param>
	/// <param name="run">Makes the document and writes it with what it receives.</param>
	/// <returns>How it went.</returns>
	private static async Task<PdfEditResult> WriteFileAsync(string outputPath, Func<Action<PdfDocument>, Task<PdfEditResult>> run)
	{
		string output = PdfFileReplace.RealPath(outputPath);
		string temporary = PdfFileReplace.TemporaryOf(output);
		try
		{
			PdfEditResult result = await run(document =>
			{
				using FileStream file = PdfFileReplace.Create(temporary, output);
				document.Save(file, false);
			}).ConfigureAwait(false);
			if (result.Succeeded)
			{
				PdfFileReplace.Replace(temporary, output);
			}

			return result;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new(PdfEditError.Failed, exception);
		}
		finally
		{
			PdfSigner.TryDelete(temporary);
		}
	}

	/// <summary>
	/// Opens a document, changes it and writes it, on a background thread.
	/// </summary>
	/// <param name="open">Gives the document, seekable, from its start; <see langword="null"/> for a new one.</param>
	/// <param name="edit">The changes.</param>
	/// <param name="write">Writes the document edited.</param>
	/// <param name="options">How it is edited.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	private static async Task<PdfEditResult> RunAsync(Func<Stream>? open, PdfEdit edit, Action<PdfDocument> write, PdfEditOptions options, CancellationToken cancellation)
	{
		string? font;
		try
		{
			font = await PdfSignatureFonts.PrepareAsync(options.FontFamily, AdvancedPdfOptions.Current, cancellation).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
		{
			// Told only when a value needs it
			font = null;
		}

		return await Task.Run(
			() =>
			{
				try
				{
					// A stream of memory, or the one of who asked, who closes it
					Stream? input = open?.Invoke();
					using PdfDocument document = input == null ? new PdfDocument() : OpenToEdit(input, edit.Security, options);
					var session = new PdfEditSession(document, options, font, input == null, cancellation);
					edit.Apply(session);
					session.Finish();
					PdfSigner.ApplySecurity(document, edit.Security);
					cancellation.ThrowIfCancellationRequested();

					// FreePDF does not answer any more about a document it wrote
					int pages = document.PageCount;
					write(document);
					return new PdfEditResult(PdfEditError.None) { PageCount = pages, RenamedFields = session.RenamedFields, LacksAppearance = session.Form.LacksAppearance };
				}
				catch (PdfEditException exception)
				{
					return new PdfEditResult(exception.Error, exception.InnerException) { SourcePath = exception.SourcePath, FieldName = exception.FieldName };
				}
				catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
				{
					return new PdfEditResult(PdfEditError.Failed, exception);
				}
			},
			cancellation).ConfigureAwait(false);
	}

	/// <summary>
	/// Opens the document to edit.
	/// </summary>
	/// <param name="input">The document.</param>
	/// <param name="security">The protection asked.</param>
	/// <param name="options">The options, with the password.</param>
	/// <returns>The document.</returns>
	/// <exception cref="PdfEditException">It cannot be edited.</exception>
	private static PdfDocument OpenToEdit(Stream input, PdfOutputSecurity security, PdfEditOptions options)
	{
		(PdfDocument? document, PdfSignError error, Exception? exception) = PdfSigner.Open(input, options.Password, security);
		if (document == null)
		{
			throw new PdfEditException(
				error switch
				{
					PdfSignError.Unreadable => PdfEditError.Unreadable,
					PdfSignError.PasswordRequired => PdfEditError.PasswordRequired,
					PdfSignError.WrongPassword => PdfEditError.WrongPassword,
					PdfSignError.OwnerPasswordRequired => PdfEditError.OwnerPasswordRequired,
					_ => PdfEditError.Failed,
				},
				exception);
		}

		if (!options.AllowInvalidatingDigitalSignatures && new PdfSignatureDocument(document).HasDigitalSignature())
		{
			document.Dispose();
			throw new PdfEditException(PdfEditError.DigitallySigned);
		}

		return document;
	}

	/// <summary>
	/// Gives what the readers may do.
	/// </summary>
	/// <param name="security">The protection.</param>
	/// <returns>The permissions.</returns>
	private static PdfPermissions PermissionsOf(PdfSecuritySettings security)
		=> (security.PermitPrint ? PdfPermissions.Print : 0)
			| (security.PermitFullQualityPrint ? PdfPermissions.PrintHighQuality : 0)
			| (security.PermitModifyDocument ? PdfPermissions.Modify : 0)
			| (security.PermitExtractContent ? PdfPermissions.CopyContent : 0)
			| (security.PermitAnnotations ? PdfPermissions.Annotate : 0)
			| (security.PermitFormsFill ? PdfPermissions.FillForms : 0)
			| (security.PermitAssembleDocument ? PdfPermissions.Assemble : 0);
}

/// <summary>
/// Stops an edit that cannot be done.
/// </summary>
/// <param name="error">Why.</param>
/// <param name="inner">The exception, when there was one.</param>
internal sealed class PdfEditException(PdfEditError error, Exception? inner = null) : Exception(error.ToString(), inner)
{
	/// <summary>
	/// Gets why the edit cannot be done.
	/// </summary>
	public PdfEditError Error { get; } = error;

	/// <summary>
	/// Gets the document whose pages cannot be taken, or <see langword="null"/>.
	/// </summary>
	public string? SourcePath { get; init; }

	/// <summary>
	/// Gets the field that cannot be filled, or <see langword="null"/>.
	/// </summary>
	public string? FieldName { get; init; }
}
