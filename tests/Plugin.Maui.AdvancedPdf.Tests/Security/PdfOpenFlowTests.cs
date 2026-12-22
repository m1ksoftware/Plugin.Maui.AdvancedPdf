// --------------------------------------------------------------------------------------------------------------------
// File:        PdfOpenFlowTests.cs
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

using Plugin.Maui.AdvancedPdf.Security;

namespace Plugin.Maui.AdvancedPdf.Tests.Security;

/// <summary>
/// Tests of <see cref="PdfOpenFlow"/>: opening without a password first, then with the passwords of the app.
/// </summary>
public sealed class PdfOpenFlowTests
{
	/// <summary>
	/// The document of the tests.
	/// </summary>
	private static readonly object Document = new();

	/// <summary>
	/// A document without password opens at once, without asking.
	/// </summary>
	/// <returns>A task that completes when the test ends.</returns>
	[Fact]
	public async Task NoPassword_OpensWithoutAsking()
	{
		var asked = new List<(int, bool)>();

		PdfOpenResult<object> result = await PdfOpenFlow.OpenAsync(Engine(null), Ask(asked, "x"), TestContext.Current.CancellationToken);

		Assert.Equal((PdfOpenStatus.Opened, Document), (result.Status, result.Document));
		Assert.Empty(asked);
	}

	/// <summary>
	/// A protected document asks the password; a wrong one is asked again, telling it was wrong; the right one opens it.
	/// </summary>
	/// <returns>A task that completes when the test ends.</returns>
	[Fact]
	public async Task WrongThenRight_AskedAgain()
	{
		var asked = new List<(int, bool)>();

		PdfOpenResult<object> result = await PdfOpenFlow.OpenAsync(Engine("secret"), Ask(asked, "no", "nope", "secret"), TestContext.Current.CancellationToken);

		Assert.Equal((PdfOpenStatus.Opened, Document), (result.Status, result.Document));
		Assert.Equal([(1, false), (2, true), (3, true)], asked);
	}

	/// <summary>
	/// The app gives no password: the flow stops, telling it.
	/// </summary>
	/// <returns>A task that completes when the test ends.</returns>
	[Fact]
	public async Task NoPasswordGiven_Stops()
	{
		var asked = new List<(int, bool)>();

		PdfOpenResult<object> result = await PdfOpenFlow.OpenAsync(Engine("secret"), Ask(asked, "no", null), TestContext.Current.CancellationToken);

		Assert.Equal(PdfOpenStatus.PasswordNotGiven, result.Status);
		Assert.Equal([(1, false), (2, true)], asked);
	}

	/// <summary>
	/// An engine that does not tell a wrong password from a missing one: the second request still says it was wrong.
	/// </summary>
	/// <returns>A task that completes when the test ends.</returns>
	[Fact]
	public async Task EngineWithoutWrongPassword_AskedAsWrong()
	{
		var asked = new List<(int, bool)>();
		Func<string?, CancellationToken, Task<PdfOpenResult<object>>> engine = (password, _) => Task.FromResult(password == "secret"
			? new PdfOpenResult<object>(PdfOpenStatus.Opened, Document)
			: new PdfOpenResult<object>(PdfOpenStatus.NeedsPassword));

		PdfOpenResult<object> result = await PdfOpenFlow.OpenAsync(engine, Ask(asked, "no", "secret"), TestContext.Current.CancellationToken);

		Assert.Equal(PdfOpenStatus.Opened, result.Status);
		Assert.Equal([(1, false), (2, true)], asked);
	}

	/// <summary>
	/// The errors of the file end the flow without asking.
	/// </summary>
	/// <param name="missing">Whether the file is missing (otherwise unreadable).</param>
	/// <returns>A task that completes when the test ends.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task FileErrors_NotAsked(bool missing)
	{
		PdfOpenStatus status = missing ? PdfOpenStatus.FileNotFound : PdfOpenStatus.Unreadable;
		var asked = new List<(int, bool)>();
		var error = new IOException("engine");

		PdfOpenResult<object> result = await PdfOpenFlow.OpenAsync((_, _) => Task.FromResult(new PdfOpenResult<object>(status, null, error)), Ask(asked, "x"), TestContext.Current.CancellationToken);

		Assert.Equal((status, error), (result.Status, result.Exception));
		Assert.Empty(asked);
	}

	/// <summary>
	/// A new document while the password is asked: the flow stops.
	/// </summary>
	/// <returns>A task that completes when the test ends.</returns>
	[Fact]
	public async Task Cancelled_WhileAsking()
	{
		using var cancellation = new CancellationTokenSource();
		Func<int, bool, Task<string?>> ask = (_, _) =>
		{
			cancellation.Cancel();
			return Task.FromResult<string?>("secret");
		};

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PdfOpenFlow.OpenAsync(Engine("secret"), ask, cancellation.Token));
	}

	/// <summary>
	/// An engine with a password (or none).
	/// </summary>
	/// <param name="password">The password of the document, or <see langword="null"/>.</param>
	/// <returns>The engine.</returns>
	private static Func<string?, CancellationToken, Task<PdfOpenResult<object>>> Engine(string? password)
		=> (given, _) => Task.FromResult(password == null || given == password
			? new PdfOpenResult<object>(PdfOpenStatus.Opened, Document)
			: new PdfOpenResult<object>(given == null ? PdfOpenStatus.NeedsPassword : PdfOpenStatus.WrongPassword));

	/// <summary>
	/// An app that gives some passwords, one per request, and records the requests.
	/// </summary>
	/// <param name="asked">The requests: attempt and whether the previous one was wrong.</param>
	/// <param name="passwords">The passwords given.</param>
	/// <returns>The provider.</returns>
	private static Func<int, bool, Task<string?>> Ask(List<(int, bool)> asked, params string?[] passwords)
		=> (attempt, retry) =>
		{
			asked.Add((attempt, retry));
			return Task.FromResult(attempt <= passwords.Length ? passwords[attempt - 1] : null);
		};
}
