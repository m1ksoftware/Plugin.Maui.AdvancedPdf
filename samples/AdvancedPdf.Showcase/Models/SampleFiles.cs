// --------------------------------------------------------------------------------------------------------------------
// File:        SampleFiles.cs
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

namespace AdvancedPdf.Showcase.Models;

/// <summary>
/// The samples of the package as files: the viewer opens them by path and the annotations are saved in them. They stay with
/// the data of the app: the system can empty its cache at any time, also while a document is open.
/// </summary>
internal static class SampleFiles
{
	/// <summary>
	/// The folder of the samples as they are in the package.
	/// </summary>
	private static readonly string Originals = Path.Combine(FileSystem.AppDataDirectory, "samples");

	/// <summary>
	/// The folder of the samples that are opened, and changed.
	/// </summary>
	private static readonly string Documents = Path.Combine(FileSystem.AppDataDirectory, "documents");

	/// <summary>
	/// Gives the file of a sample, with the changes saved in it; a new one when the app has another version of the sample.
	/// </summary>
	/// <param name="asset">The file in the package.</param>
	/// <param name="name">The name of the file, for a sample opened in more than one way; <see langword="null"/> for the one of the package.</param>
	/// <returns>The path of the file.</returns>
	public static async Task<string> OpenAsync(string asset, string? name = null)
	{
		string original = Path.Combine(Originals, name ?? asset), document = Path.Combine(Documents, name ?? asset);
		await using Stream source = await FileSystem.OpenAppPackageFileAsync(asset);
		using var buffer = new MemoryStream();
		await source.CopyToAsync(buffer);
		byte[] content = buffer.ToArray();
		Directory.CreateDirectory(Originals);
		Directory.CreateDirectory(Documents);
		if (!File.Exists(original) || !(await File.ReadAllBytesAsync(original)).SequenceEqual(content))
		{
			File.Delete(document);
			await File.WriteAllBytesAsync(original, content);
		}

		if (!File.Exists(document))
		{
			File.Copy(original, document);
		}

		return document;
	}

	/// <summary>
	/// Gives the sample a file was made from.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <returns>The sample as it is in the package, or <see langword="null"/> for another document.</returns>
	public static string? OriginalOf(string path)
		=> Path.GetDirectoryName(path) == Documents && Path.Combine(Originals, Path.GetFileName(path)) is { } original && File.Exists(original) ? original : null;
}
