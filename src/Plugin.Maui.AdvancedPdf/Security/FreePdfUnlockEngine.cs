// --------------------------------------------------------------------------------------------------------------------
// File:        FreePdfUnlockEngine.cs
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

namespace Plugin.Maui.AdvancedPdf.Security;

/// <summary>
/// The unprotected copy made with FreePDF (MIT, the continuation of PDFsharp 6.2.4 by io7; same API): the document
/// opened for import with the password, its pages imported in a new document. Editing the original instead would need
/// the owner password, which the readers of a document usually do not have.
/// </summary>
internal sealed class FreePdfUnlockEngine : IPdfUnlockEngine
{
	/// <inheritdoc/>
	public PdfUnlockResult CopyUnlocked(Stream source, string? password, Stream target)
	{
		bool asked = false;
		PdfDocument? document;
		try
		{
			// The provider is asked only when the empty password does not open the document
			document = PdfReader.Open(source, PdfDocumentOpenMode.Import, args =>
			{
				if (asked || password == null)
				{
					args.Abort = true;
					return;
				}

				asked = true;
				args.Password = password;
			});
		}
		catch (PdfReaderException) when (asked)
		{
			return new(PdfUnlockStatus.WrongPassword, 0);
		}
		catch (Exception exception) when (exception is PdfReaderException or InvalidOperationException or NotSupportedException or IOException or FormatException)
		{
			return new(PdfUnlockStatus.Unreadable, 0);
		}

		if (document == null)
		{
			// Aborted: no password, or the password given was refused and asked again
			return new(asked ? PdfUnlockStatus.WrongPassword : PdfUnlockStatus.PasswordRequired, 0);
		}

		using (document)
		using (var copy = new PdfDocument())
		{
			foreach (PdfPage page in document.Pages)
			{
				copy.AddPage(page);
			}

			// The count before saving: a saved document cannot be read anymore
			int pages = copy.PageCount;
			copy.Save(target, false);
			return new(PdfUnlockStatus.Unlocked, pages);
		}
	}
}
