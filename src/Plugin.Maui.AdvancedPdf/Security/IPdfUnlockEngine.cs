// --------------------------------------------------------------------------------------------------------------------
// File:        IPdfUnlockEngine.cs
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

namespace Plugin.Maui.AdvancedPdf.Security;

/// <summary>
/// An engine that makes the unprotected copy of a document (<see cref="PdfUnlocker"/>): the library depends on a PDF
/// library only through it, so the engine can change without touching the rest.
/// </summary>
internal interface IPdfUnlockEngine
{
	/// <summary>
	/// Writes an unprotected copy of a document: the empty password first, then the one given.
	/// </summary>
	/// <param name="source">The document (readable and seekable; left open).</param>
	/// <param name="password">The password, or <see langword="null"/> to try only the empty one.</param>
	/// <param name="target">Where the copy is written (left open; when not unlocked it may hold a part of the copy, which
	/// the caller deletes).</param>
	/// <returns>The outcome and the pages of the copy.</returns>
	PdfUnlockResult CopyUnlocked(Stream source, string? password, Stream target);
}
