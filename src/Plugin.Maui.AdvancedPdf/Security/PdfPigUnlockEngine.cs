// --------------------------------------------------------------------------------------------------------------------
// File:        PdfPigUnlockEngine.cs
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

using UglyToad.PdfPig;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Writer;

namespace Plugin.Maui.AdvancedPdf.Security;

/// <summary>
/// The unprotected copy made with PdfPig (Apache 2.0): the document opened with the password, its pages copied by a
/// <see cref="PdfDocumentBuilder"/> that writes directly to the target, without encryption.
/// </summary>
internal sealed class PdfPigUnlockEngine : IPdfUnlockEngine
{
	/// <inheritdoc/>
	public PdfUnlockResult CopyUnlocked(Stream source, string? password, Stream target)
	{
		var options = new ParsingOptions
		{
			UseLenientParsing = true,
			SkipMissingFonts = true,
			Passwords = password == null ? [string.Empty] : [string.Empty, password],
		};

		PdfDocument document;
		try
		{
			document = PdfDocument.Open(source, options);
		}
		catch (PdfDocumentEncryptedException)
		{
			return new(password == null ? PdfUnlockStatus.PasswordRequired : PdfUnlockStatus.WrongPassword, 0);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Not a PDF, damaged, or an encryption that is not supported
			return new(PdfUnlockStatus.Unreadable, 0);
		}

		using (document)
		{
			try
			{
				using var builder = new PdfDocumentBuilder(target, false, PdfWriterType.Default, 1.7);
				for (int page = 1; page <= document.NumberOfPages; page++)
				{
					builder.AddPage(document, page);
				}

				builder.Build();
				return new(PdfUnlockStatus.Unlocked, document.NumberOfPages);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				return new(PdfUnlockStatus.Unreadable, 0);
			}
		}
	}
}
