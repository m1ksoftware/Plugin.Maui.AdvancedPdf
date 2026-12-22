// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSigner.cs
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

using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// Signs PDF documents with a handwritten signature: the signature (<see cref="PdfSignatureInk"/>) goes where a placement
/// chooses (<see cref="IPdfSignaturePlacement"/>), with its texts, and the signed document is written with the protection
/// asked (<see cref="PdfOutputSecurity"/>).
/// </summary>
/// <remarks>
/// <para>
/// The work runs on a background thread, with FreePDF. The signature becomes content of the page: it is not a digital
/// signature, and it does not prove who signed nor that the document was not changed later.
/// </para>
/// <para>
/// A protected document is changed only with the password of its owner (<see cref="PdfSignRequest.Password"/>): the one
/// to open it is not enough (<see cref="PdfSignError.OwnerPasswordRequired"/>).
/// </para>
/// <para>
/// The signed document is written again as a whole: a document with a digital signature is refused
/// (<see cref="PdfSignError.DigitallySigned"/>), because its signature would stop being valid, unless the request allows it.
/// </para>
/// </remarks>
public static class PdfSigner
{
	/// <summary>
	/// Signs a document from a stream to another.
	/// </summary>
	/// <param name="request">What to sign with and how.</param>
	/// <param name="input">The document, read from its position to its end (any stream).</param>
	/// <param name="output">
	/// Receives the signed document from its position (any writable stream, also not seekable), only when signed: nothing
	/// is written on a failure.
	/// </param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static Task<PdfSignResult> SignAsync(PdfSignRequest request, Stream input, Stream output, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(output);
		if (!output.CanWrite)
		{
			throw new ArgumentException("The output stream is not writable.", nameof(output));
		}

		return SignAsync(request, input, output, false, cancellation);
	}

	/// <summary>
	/// Signs a document from a file to another (or to the same file): the signed document is written to a temporary file
	/// first, so a file is never left half written.
	/// </summary>
	/// <param name="request">What to sign with and how.</param>
	/// <param name="inputPath">The document.</param>
	/// <param name="outputPath">The signed document; replaced when it exists, only when signed.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	/// <exception cref="OperationCanceledException">Canceled.</exception>
	public static async Task<PdfSignResult> SignAsync(PdfSignRequest request, string inputPath, string outputPath, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrEmpty(inputPath);
		ArgumentException.ThrowIfNullOrEmpty(outputPath);

		string folder = Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? Path.GetTempPath();
		string temporary = Path.Combine(folder, $".{Path.GetFileName(outputPath)}.{Guid.NewGuid():N}.tmp");
		try
		{
			PdfSignResult result;
			try
			{
				await using var input = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
				await using var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);

				// The temporary file is deleted on a failure: FreePDF writes into it directly
				result = await SignAsync(request, input, output, true, cancellation).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				return new(PdfSignError.Failed, null, exception);
			}

			if (result.Succeeded)
			{
				File.Move(temporary, outputPath, true);
			}

			return result;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new(PdfSignError.Failed, null, exception);
		}
		finally
		{
			TryDelete(temporary);
		}
	}

	/// <summary>
	/// Reads the signatures of this library in a document (<see cref="PdfSignatureInfo"/>): where, when, by whom.
	/// </summary>
	/// <param name="path">The document.</param>
	/// <param name="password">The password to open it, when protected; <see langword="null"/> otherwise.</param>
	/// <param name="cancellation">Stops before reading.</param>
	/// <returns>The signatures, page by page; none when the document has none or cannot be opened.</returns>
	public static Task<IReadOnlyList<PdfSignatureInfo>> GetSignaturesAsync(string path, string? password = null, CancellationToken cancellation = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		return Task.Run<IReadOnlyList<PdfSignatureInfo>>(
			() =>
			{
				try
				{
					using PdfDocument document = PdfReader.Open(path, password, PdfDocumentOpenMode.Import, args => args.Abort = true);
					return document == null ? [] : new PdfSignatureDocument(document).GetSignatures();
				}
				catch (Exception exception) when (exception is not OutOfMemoryException)
				{
					return [];
				}
			},
			cancellation);
	}

	/// <summary>
	/// Removes signatures of this library from a document (their drawings and their records; nothing else of the pages),
	/// writing the result to another file or to the same one, through a temporary file.
	/// </summary>
	/// <param name="inputPath">The document.</param>
	/// <param name="outputPath">The document without the signatures; replaced when it exists, only when done.</param>
	/// <param name="which">Which signatures are removed (e.g. <c>s =&gt; s.Page == 3</c>); <see langword="null"/> for all.</param>
	/// <param name="password">The password of the owner of a protected document, which stays protected as it is.</param>
	/// <param name="allowInvalidatingDigitalSignatures">Whether a document with a digital signature may be written again (which invalidates it).</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>
	/// How it went: <see cref="PdfSignResult.Targets"/> are the places freed; <see cref="PdfSignError.NoPlace"/> when no
	/// signature matched; the errors of the passwords as when signing.
	/// </returns>
	public static async Task<PdfSignResult> RemoveSignaturesAsync(string inputPath, string outputPath, Func<PdfSignatureInfo, bool>? which = null, string? password = null, bool allowInvalidatingDigitalSignatures = false, CancellationToken cancellation = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(inputPath);
		ArgumentException.ThrowIfNullOrEmpty(outputPath);
		string folder = Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? Path.GetTempPath();
		string temporary = Path.Combine(folder, $".{Path.GetFileName(outputPath)}.{Guid.NewGuid():N}.tmp");
		try
		{
			PdfSignResult result = await Task.Run(
				() =>
				{
					using var input = new MemoryStream(File.ReadAllBytes(inputPath));
					string fingerprint = Fingerprint(input);
					var (document, error, exception) = Open(input, password, PdfOutputSecurity.Unchanged);
					if (document == null)
					{
						return new PdfSignResult(error, null, exception);
					}

					using (document)
					{
						var signing = new PdfSignatureDocument(document);
						if (!allowInvalidatingDigitalSignatures && signing.Fields.Any(f => f.IsSignature && f.IsSigned))
						{
							return new PdfSignResult(PdfSignError.DigitallySigned);
						}

						List<PdfSignatureInfo> removed = [.. signing.GetSignatures().Where(s => which?.Invoke(s) ?? true)];
						if (removed.Count == 0)
						{
							return new PdfSignResult(PdfSignError.NoPlace);
						}

						foreach (PdfSignatureInfo signature in removed)
						{
							signing.RemoveSignature(signature);
						}

						cancellation.ThrowIfCancellationRequested();
						document.Save(temporary);
						return new PdfSignResult([.. removed.Select(s => new PdfSignatureTarget(s.Page, s.Area) { FieldName = s.FieldName })], fingerprint);
					}
				},
				cancellation).ConfigureAwait(false);
			if (result.Succeeded)
			{
				File.Move(temporary, outputPath, true);
			}

			return result;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new(PdfSignError.Failed, null, exception);
		}
		finally
		{
			TryDelete(temporary);
		}
	}

	/// <summary>
	/// Signs a document, on the calling thread.
	/// </summary>
	/// <param name="request">What to sign with and how.</param>
	/// <param name="input">The document, seekable, from its start.</param>
	/// <param name="output">Receives the signed document, seekable, from its start.</param>
	/// <param name="labelFont">The font of the text above, prepared.</param>
	/// <param name="captionFont">The font of the text below, prepared.</param>
	/// <param name="sealFont">The font of the text across the signature, prepared.</param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	internal static PdfSignResult Sign(PdfSignRequest request, Stream input, Stream output, string? labelFont, string? captionFont, string? sealFont, CancellationToken cancellation)
	{
		// The fingerprint of the document as it is before the signature: the {1} of the texts
		string fingerprint = Fingerprint(input);
		var (document, error, exception) = Open(input, request);
		if (document == null)
		{
			return new(error, null, exception);
		}

		using (document)
		{
			try
			{
				var signing = new PdfSignatureDocument(document);
				if (!request.AllowInvalidatingDigitalSignatures && signing.Fields.Any(f => f.IsSignature && f.IsSigned))
				{
					return new(PdfSignError.DigitallySigned);
				}

				// One place, or several signed together (every signature field)
				IReadOnlyList<PdfSignatureTarget> targets = request.Placement is IPdfMultiSignaturePlacement multiple
					? multiple.PlaceAll(signing)
					: request.Placement.Place(signing) is { } single ? [single] : [];
				if (targets.Count == 0)
				{
					return new(PdfSignError.NoPlace);
				}

				var drawn = new List<PdfSignatureTarget>();
				DateTimeOffset signedAt = request.SignedAt ?? DateTimeOffset.Now;
				foreach (PdfSignatureTarget target in targets)
				{
					if (target.Page < 1 || target.Page > signing.PageCount)
					{
						return new(PdfSignError.NoPlace, target);
					}

					Rect area = target.Area;
					if (!double.IsFinite(area.X) || !double.IsFinite(area.Y) || !double.IsFinite(area.Width) || !double.IsFinite(area.Height))
					{
						return new(PdfSignError.NoPlace, target);
					}

					if (!(area.Width > 0) || !(area.Height > 0))
					{
						return new(PdfSignError.AreaTooSmall, target);
					}

					// An area off the page would be signed where nobody sees it
					Size page = signing.GetPageSize(target.Page);
					if (area.Right <= 0 || area.Bottom <= 0 || area.X >= page.Width || area.Y >= page.Height)
					{
						return new(PdfSignError.NoPlace, target);
					}

					// Never over another signature of this pass; over an earlier one only when allowed, or in its place
					if (drawn.Any(d => d.Page == target.Page && PdfSignatureDocument.Overlap(d.Area, area)))
					{
						return new(PdfSignError.Overlaps, target);
					}

					if (request.OnOverlap == PdfSignatureOverlap.Replace)
					{
						foreach (PdfSignatureInfo earlier in signing.GetSignatures().Where(e => e.Page == target.Page && PdfSignatureDocument.Overlap(e.Area, area)).ToList())
						{
							signing.RemoveSignature(earlier);
						}
					}

					if (request.OnOverlap != PdfSignatureOverlap.Allow && signing.IsAreaSigned(target.Page, area))
					{
						// What is left under the area: a signature of the same pass, or a field with a digital signature
						return new(PdfSignError.Overlaps, target);
					}

					error = PdfSignatureRenderer.Draw(signing.PageAt(target.Page), target.Area, request, signedAt, labelFont, captionFont, sealFont, fingerprint);
					if (error != PdfSignError.None)
					{
						return new(error, target);
					}

					signing.RecordSignature(target, request, signedAt, fingerprint);
					drawn.Add(target);
				}

				ApplySecurity(document, request.Security ?? PdfOutputSecurity.Unchanged);
				cancellation.ThrowIfCancellationRequested();
				document.Save(output, false);
				return new(targets, fingerprint);
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception failure) when (failure is not OutOfMemoryException)
			{
				return new(PdfSignError.Failed, null, failure);
			}
		}
	}

	/// <summary>
	/// Signs a document from a stream to another: the fonts prepared, the input from its start, the output written
	/// directly or through a copy.
	/// </summary>
	/// <param name="request">What to sign with and how.</param>
	/// <param name="input">The document, read from its position.</param>
	/// <param name="output">Receives the signed document.</param>
	/// <param name="direct">
	/// Whether FreePDF writes into the output itself (an empty file at its start, deleted by the caller on a failure).
	/// </param>
	/// <param name="cancellation">Stops before the document is written.</param>
	/// <returns>How it went.</returns>
	private static async Task<PdfSignResult> SignAsync(PdfSignRequest request, Stream input, Stream output, bool direct, CancellationToken cancellation)
	{
		PdfSignatureAppearance appearance = request.Appearance ?? new();
		AdvancedPdfOptions options = AdvancedPdfOptions.Current;
		string? labelFont;
		string? captionFont;
		string? sealFont;
		try
		{
			labelFont = appearance.Label == null ? null : await PdfSignatureFonts.PrepareAsync(appearance.Label.FontFamily ?? appearance.FontFamily, options, cancellation).ConfigureAwait(false);
			captionFont = appearance.Caption == null ? null : await PdfSignatureFonts.PrepareAsync(appearance.Caption.FontFamily ?? appearance.FontFamily, options, cancellation).ConfigureAwait(false);
			sealFont = appearance.Seal == null ? null : await PdfSignatureFonts.PrepareAsync(appearance.Seal.FontFamily ?? appearance.FontFamily, options, cancellation).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
		{
			return new(PdfSignError.FontMissing, null, exception);
		}

		if ((appearance.Label != null && labelFont == null) || (appearance.Caption != null && captionFont == null) || (appearance.Seal != null && sealFont == null))
		{
			return new(PdfSignError.FontMissing);
		}

		// FreePDF reads a document from the start of a seekable stream: any other one is copied first
		Stream source = input;
		if (!input.CanSeek || input.Position != 0)
		{
			source = new MemoryStream();
			try
			{
				await input.CopyToAsync(source, cancellation).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
			{
				return new(PdfSignError.Failed, null, exception);
			}

			source.Position = 0;
		}

		PdfSignResult result;
		MemoryStream? signed = null;
		try
		{
			// FreePDF writes from the start of a seekable stream: any output but the temporary file receives a copy, only
			// when signed
			signed = direct ? null : new MemoryStream();
			result = await Task.Run(() => Sign(request, source, signed ?? output, labelFont, captionFont, sealFont, cancellation), cancellation).ConfigureAwait(false);
			if (direct && result.Succeeded)
			{
				output.Seek(0, SeekOrigin.End);
			}
			else if (signed != null && result.Succeeded)
			{
				signed.Position = 0;
				await signed.CopyToAsync(output, cancellation).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			return new(PdfSignError.Failed, null, exception);
		}
		finally
		{
			signed?.Dispose();
			if (!ReferenceEquals(source, input))
			{
				await source.DisposeAsync().ConfigureAwait(false);
			}
		}

		return result;
	}

	/// <summary>
	/// Opens the document to be changed.
	/// </summary>
	/// <param name="source">The document, seekable, from its start.</param>
	/// <param name="request">The request, with the password and the protection asked.</param>
	/// <returns>The document, or why it could not be opened.</returns>
	private static (PdfDocument? Document, PdfSignError Error, Exception? Exception) Open(Stream source, PdfSignRequest request)
		=> Open(source, request.Password, request.Security ?? PdfOutputSecurity.Unchanged);

	/// <summary>
	/// Opens the document to be changed, with the password of its owner when it is protected.
	/// </summary>
	/// <param name="source">The document, seekable, from its start.</param>
	/// <param name="password">The password, or <see langword="null"/>.</param>
	/// <param name="security">The protection of the output (unchanged keeps the encryption).</param>
	/// <returns>The document, or why it is not open.</returns>
	private static (PdfDocument? Document, PdfSignError Error, Exception? Exception) Open(Stream source, string? password, PdfOutputSecurity security)
	{
		var readerOptions = new PdfReaderOptions
		{
			// The protection of the document stays as it is unless another one is asked
			DoNotResetEncryption = security.Mode == PdfOutputSecurityMode.Unchanged,
		};

		try
		{
			// The provider is asked when the password is missing, wrong, or not the one of the owner
			PdfDocument? document = PdfReader.Open(source, password, PdfDocumentOpenMode.Modify, args => args.Abort = true, readerOptions);
			if (document != null)
			{
				return (document, PdfSignError.None, null);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return (null, PdfSignError.Failed, exception);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return (null, PdfSignError.Unreadable, exception);
		}

		// Which password is missing: a document that opens for reading needs the one of the owner
		try
		{
			source.Position = 0;
			using PdfDocument readable = PdfReader.Open(source, password, PdfDocumentOpenMode.Import, args => args.Abort = true);
			if (readable != null)
			{
				return (null, PdfSignError.OwnerPasswordRequired, null);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return (null, PdfSignError.Unreadable, exception);
		}

		return (null, password == null ? PdfSignError.PasswordRequired : PdfSignError.WrongPassword, null);
	}

	/// <summary>
	/// Sets the protection of the signed document.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="security">The protection.</param>
	private static void ApplySecurity(PdfDocument document, PdfOutputSecurity security)
	{
		switch (security.Mode)
		{
			case PdfOutputSecurityMode.Unprotected:
				document.SecurityHandler.SetEncryptionToNoneAndResetPasswords();
				break;

			case PdfOutputSecurityMode.Protected:
				document.SecurityHandler.SetEncryption(security.Encryption == PdfEncryption.Aes128 ? PdfDefaultEncryption.V4UsingAES : PdfDefaultEncryption.V5);
				PdfSecuritySettings settings = document.SecuritySettings;
				settings.OwnerPassword = security.OwnerPassword!;
				if (security.UserPassword != null)
				{
					settings.UserPassword = security.UserPassword;
				}

				PdfPermissions permissions = security.Permissions;
				settings.PermitPrint = permissions.HasFlag(PdfPermissions.Print);
				settings.PermitFullQualityPrint = permissions.HasFlag(PdfPermissions.PrintHighQuality);
				settings.PermitModifyDocument = permissions.HasFlag(PdfPermissions.Modify);
				settings.PermitExtractContent = permissions.HasFlag(PdfPermissions.CopyContent);
				settings.PermitAnnotations = permissions.HasFlag(PdfPermissions.Annotate);
				settings.PermitFormsFill = permissions.HasFlag(PdfPermissions.FillForms);
				settings.PermitAssembleDocument = permissions.HasFlag(PdfPermissions.Assemble);
				break;
		}
	}

	/// <summary>
	/// Gives the fingerprint of a document: the first 64 bits of the SHA-256 of its bytes, in four groups of hexadecimal
	/// digits. The stream is read from its start and put back there.
	/// </summary>
	/// <param name="input">The document, seekable.</param>
	/// <returns>The fingerprint, e.g. <c>3F2A-9C01-77B4-E5D2</c>.</returns>
	private static string Fingerprint(Stream input)
	{
		long start = input.Position;
		byte[] hash = System.Security.Cryptography.SHA256.HashData(input);
		input.Position = start;
		string hex = Convert.ToHexString(hash, 0, 8);
		return $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}-{hex[12..]}";
	}

	/// <summary>
	/// Deletes a file, when there.
	/// </summary>
	/// <param name="path">The file.</param>
	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A temporary file left in the folder of the output: harmless
		}
	}
}
