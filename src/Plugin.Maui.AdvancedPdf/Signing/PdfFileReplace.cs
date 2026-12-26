// --------------------------------------------------------------------------------------------------------------------
// File:        PdfFileReplace.cs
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

#if IOS || MACCATALYST
using Foundation;
#endif

namespace Plugin.Maui.AdvancedPdf.Signing;

/// <summary>
/// A file written through a temporary one next to it: the old one is replaced only when the new one is complete.
/// </summary>
internal static class PdfFileReplace
{
	/// <summary>
	/// Gives the file a path stands for: the links on the way, of the folders too, are followed.
	/// </summary>
	/// <param name="path">The path; the file may not exist yet.</param>
	/// <returns>The full path without links.</returns>
	public static string RealPath(string path)
	{
		string full = Path.GetFullPath(path);
		try
		{
			// Some links at most: a circle of them ends too
			for (int links = 0; links < 40; links++)
			{
				if (FollowFirstLink(full) is not { } next)
				{
					break;
				}

				full = next;
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A folder that cannot be looked at: the path as it is
		}

		return full;
	}

	/// <summary>
	/// Tells whether two paths are of the same file.
	/// </summary>
	/// <param name="one">A path.</param>
	/// <param name="other">The other one.</param>
	/// <returns><see langword="true"/> when they are.</returns>
	public static bool AreSame(string one, string other)
		=> string.Equals(RealPath(one), RealPath(other), OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

	/// <summary>
	/// Gives the name of a temporary file in the folder of another one.
	/// </summary>
	/// <param name="path">The file to replace (<see cref="RealPath"/>).</param>
	/// <returns>The path of the temporary file.</returns>
	public static string TemporaryOf(string path)
		=> Path.Combine(Path.GetDirectoryName(path) ?? Path.GetTempPath(), $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");

	/// <summary>
	/// Makes the temporary file. While it is written nobody else reads it, when it takes the place of a file: that one may
	/// have been closed to the others.
	/// </summary>
	/// <param name="temporary">The temporary file (<see cref="TemporaryOf"/>).</param>
	/// <param name="path">The file to replace, or to make (<see cref="RealPath"/>).</param>
	/// <returns>The file, to write.</returns>
	public static FileStream Create(string temporary, string path)
	{
		var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 81920, Options = FileOptions.Asynchronous };
		if (!OperatingSystem.IsWindows() && File.Exists(path))
		{
			options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}

		return new(temporary, options);
	}

	/// <summary>
	/// Puts the temporary file in the place of the other one, with its permissions.
	/// </summary>
	/// <param name="temporary">The temporary file.</param>
	/// <param name="path">The file to replace, or to make (<see cref="RealPath"/>).</param>
	public static void Replace(string temporary, string path)
	{
		if (!OperatingSystem.IsWindows() && File.Exists(path))
		{
			try
			{
				File.SetUnixFileMode(temporary, File.GetUnixFileMode(path));
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// A disk without permissions (the shared storage of Android)
			}

#if IOS || MACCATALYST
			KeepAttributes(temporary, path);
#endif
		}

		File.Move(temporary, path, true);
	}

#if IOS || MACCATALYST
	/// <summary>
	/// Gives the temporary file what the app asked of the other one: when it can be read, and whether the backups take it.
	/// </summary>
	/// <param name="temporary">The temporary file.</param>
	/// <param name="path">The file to replace.</param>
	private static void KeepAttributes(string temporary, string path)
	{
		if (NSFileManager.DefaultManager.GetAttributes(path)?.ProtectionKey is { } protection)
		{
			NSFileManager.DefaultManager.SetAttributes(new NSFileAttributes { ProtectionKey = protection }, temporary);
		}

		using NSUrl from = NSUrl.FromFilename(path);
		using NSUrl to = NSUrl.FromFilename(temporary);
		if (from.TryGetResource(NSUrl.IsExcludedFromBackupKey, out NSObject excluded) && excluded is NSNumber { BoolValue: true })
		{
			to.SetResource(NSUrl.IsExcludedFromBackupKey, excluded);
		}
	}
#endif

	/// <summary>
	/// Follows the first link of a path.
	/// </summary>
	/// <param name="full">The full path.</param>
	/// <returns>The path with the target of the link in its place; <see langword="null"/> without links.</returns>
	private static string? FollowFirstLink(string full)
	{
		string root = Path.GetPathRoot(full) ?? string.Empty;
		string[] parts = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
		string known = root;
		for (int i = 0; i < parts.Length; i++)
		{
			string next = Path.Combine(known, parts[i]);
			if (new FileInfo(next).LinkTarget is { } target)
			{
				return Path.GetFullPath(Path.Combine([Path.Combine(known, target), .. parts[(i + 1)..]]));
			}

			known = next;
		}

		return null;
	}
}
