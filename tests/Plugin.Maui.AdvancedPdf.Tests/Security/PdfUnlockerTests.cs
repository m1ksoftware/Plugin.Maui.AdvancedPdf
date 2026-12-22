// --------------------------------------------------------------------------------------------------------------------
// File:        PdfUnlockerTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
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

using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;
using Plugin.Maui.AdvancedPdf.Security;

namespace Plugin.Maui.AdvancedPdf.Tests.Security;

/// <summary>
/// Tests of the engines of <see cref="PdfUnlocker"/> (PdfPig and FreePDF, the same cases): the unprotected copy of
/// password protected documents, for every encryption of the standard security handler.
/// </summary>
public sealed class PdfUnlockerTests
{
	/// <summary>
	/// Every encryption opens with the user or the owner password; the copy has the pages and their content, decrypted,
	/// and no encryption.
	/// </summary>
	/// <param name="engine">The engine.</param>
	/// <param name="encryption">The encryption of the document.</param>
	/// <param name="given">The password given.</param>
	[Theory]
	[InlineData("pig", PdfDefaultEncryption.V1, "user")]
	[InlineData("freepdf", PdfDefaultEncryption.V1, "user")]
	[InlineData("pig", PdfDefaultEncryption.V2With40Bits, "user")]
	[InlineData("freepdf", PdfDefaultEncryption.V2With40Bits, "user")]
	[InlineData("pig", PdfDefaultEncryption.V2With128Bits, "user")]
	[InlineData("freepdf", PdfDefaultEncryption.V2With128Bits, "user")]
	[InlineData("pig", PdfDefaultEncryption.V4UsingRC4, "user")]
	[InlineData("freepdf", PdfDefaultEncryption.V4UsingRC4, "user")]
	[InlineData("pig", PdfDefaultEncryption.V4UsingAES, "user")]
	[InlineData("freepdf", PdfDefaultEncryption.V4UsingAES, "user")]
	[InlineData("pig", PdfDefaultEncryption.V5, "user")]
	[InlineData("freepdf", PdfDefaultEncryption.V5, "user")]
	[InlineData("pig", PdfDefaultEncryption.V4UsingAES, "owner")]
	[InlineData("freepdf", PdfDefaultEncryption.V4UsingAES, "owner")]
	[InlineData("pig", PdfDefaultEncryption.V5, "owner")]
	[InlineData("freepdf", PdfDefaultEncryption.V5, "owner")]
	public void Unlocks_EveryEncryption(string engine, PdfDefaultEncryption encryption, string given)
	{
		using MemoryStream source = Document(encryption, "user", "owner");
		using var target = new MemoryStream();

		PdfUnlockResult result = Engine(engine).CopyUnlocked(source, given, target);

		Assert.Equal(new PdfUnlockResult(PdfUnlockStatus.Unlocked, 2), result);
		AssertClearCopy(target);
	}

	/// <summary>
	/// A document protected only by an owner password (empty user password) opens without asking.
	/// </summary>
	/// <param name="engine">The engine.</param>
	/// <param name="encryption">The encryption of the document.</param>
	[Theory]
	[InlineData("pig", PdfDefaultEncryption.V2With128Bits)]
	[InlineData("freepdf", PdfDefaultEncryption.V2With128Bits)]
	[InlineData("pig", PdfDefaultEncryption.V4UsingAES)]
	[InlineData("freepdf", PdfDefaultEncryption.V4UsingAES)]
	[InlineData("pig", PdfDefaultEncryption.V5)]
	[InlineData("freepdf", PdfDefaultEncryption.V5)]
	public void OwnerPasswordOnly_OpensWithoutPassword(string engine, PdfDefaultEncryption encryption)
	{
		using MemoryStream source = Document(encryption, string.Empty, "owner");
		using var target = new MemoryStream();

		Assert.Equal(new PdfUnlockResult(PdfUnlockStatus.Unlocked, 2), Engine(engine).CopyUnlocked(source, null, target));
		AssertClearCopy(target);
	}

	/// <summary>
	/// Without a password the document asks for one; a wrong one is refused; nothing is written.
	/// </summary>
	/// <param name="engine">The engine.</param>
	/// <param name="given">The password given.</param>
	/// <param name="expected">The outcome.</param>
	[Theory]
	[InlineData("pig", null, PdfUnlockStatus.PasswordRequired)]
	[InlineData("freepdf", null, PdfUnlockStatus.PasswordRequired)]
	[InlineData("pig", "wrong", PdfUnlockStatus.WrongPassword)]
	[InlineData("freepdf", "wrong", PdfUnlockStatus.WrongPassword)]
	[InlineData("pig", "", PdfUnlockStatus.WrongPassword)]
	[InlineData("freepdf", "", PdfUnlockStatus.WrongPassword)]
	public void MissingOrWrongPassword(string engine, string? given, PdfUnlockStatus expected)
	{
		using MemoryStream source = Document(PdfDefaultEncryption.V5, "user", "owner");
		using var target = new MemoryStream();

		Assert.Equal(new PdfUnlockResult(expected, 0), Engine(engine).CopyUnlocked(source, given, target));
		Assert.Equal(0, target.Length);
	}

	/// <summary>
	/// A document without protection is copied as it is.
	/// </summary>
	/// <param name="engine">The engine.</param>
	[Theory]
	[InlineData("pig")]
	[InlineData("freepdf")]
	public void NotProtected_Copied(string engine)
	{
		using MemoryStream source = Document(null, null, null);
		using var target = new MemoryStream();

		Assert.Equal(new PdfUnlockResult(PdfUnlockStatus.Unlocked, 2), Engine(engine).CopyUnlocked(source, null, target));
		AssertClearCopy(target);
	}

	/// <summary>
	/// A file that is not a PDF is unreadable; the streams stay open.
	/// </summary>
	/// <param name="engine">The engine.</param>
	[Theory]
	[InlineData("pig")]
	[InlineData("freepdf")]
	public void NotAPdf_Unreadable(string engine)
	{
		using var source = new MemoryStream("this is not a PDF file at all"u8.ToArray());
		using var target = new MemoryStream();

		Assert.Equal(new PdfUnlockResult(PdfUnlockStatus.Unreadable, 0), Engine(engine).CopyUnlocked(source, "user", target));
		Assert.True(source.CanRead && target.CanWrite);
	}

	/// <summary>
	/// The default engine of <see cref="PdfUnlocker"/> is PdfPig.
	/// </summary>
	[Fact]
	public void DefaultEngine_PdfPig() => Assert.IsType<PdfPigUnlockEngine>(PdfUnlocker.Engine);

	/// <summary>
	/// Gives an engine.
	/// </summary>
	/// <param name="name">"pig" (PdfPig) or "freepdf" (FreePDF).</param>
	/// <returns>The engine.</returns>
	private static IPdfUnlockEngine Engine(string name) => name == "pig" ? new PdfPigUnlockEngine() : new FreePdfUnlockEngine();

	/// <summary>
	/// Makes a document of two pages, the first with an orange rectangle, protected or not.
	/// </summary>
	/// <param name="encryption">The encryption, or <see langword="null"/> for none.</param>
	/// <param name="user">The user password.</param>
	/// <param name="owner">The owner password.</param>
	/// <returns>The document, at its start.</returns>
	private static MemoryStream Document(PdfDefaultEncryption? encryption, string? user, string? owner)
	{
		using var document = new PdfDocument();
		PdfPage first = document.AddPage();
		document.AddPage();
		using (XGraphics graphics = XGraphics.FromPdfPage(first))
		{
			graphics.DrawRectangle(XBrushes.Orange, 50, 50, 200, 100);
		}

		if (encryption is { } chosen)
		{
			document.SecurityHandler.SetEncryption(chosen);
			document.SecuritySettings.UserPassword = user ?? string.Empty;
			document.SecuritySettings.OwnerPassword = owner ?? string.Empty;
		}

		var stream = new MemoryStream();
		document.Save(stream, false);
		stream.Position = 0;
		return stream;
	}

	/// <summary>
	/// Checks that a copy has no encryption, two pages, and the rectangle of the first page readable.
	/// </summary>
	/// <param name="copy">The copy.</param>
	private static void AssertClearCopy(MemoryStream copy)
	{
		Assert.DoesNotContain("/Encrypt", System.Text.Encoding.Latin1.GetString(copy.ToArray()), StringComparison.Ordinal);
		copy.Position = 0;
		using PdfDocument document = PdfReader.Open(copy, PdfDocumentOpenMode.Import);
		Assert.Equal(2, document.PageCount);
		CSequence content = ContentReader.ReadContent(document.Pages[0]);
		Assert.Contains(Operators(content), name => name == "re");
	}

	/// <summary>
	/// Lists the operators of a content, also inside the nested sequences.
	/// </summary>
	/// <param name="sequence">The content.</param>
	/// <returns>The names of the operators.</returns>
	private static IEnumerable<string> Operators(CSequence sequence)
	{
		foreach (CObject item in sequence)
		{
			if (item is COperator op)
			{
				yield return op.Name;
			}
			else if (item is CSequence nested)
			{
				foreach (string name in Operators(nested))
				{
					yield return name;
				}
			}
		}
	}
}