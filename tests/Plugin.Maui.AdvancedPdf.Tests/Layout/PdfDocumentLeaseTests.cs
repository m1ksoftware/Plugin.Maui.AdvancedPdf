// --------------------------------------------------------------------------------------------------------------------
// File:        PdfDocumentLeaseTests.cs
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

using Plugin.Maui.AdvancedPdf.Handlers;

namespace Plugin.Maui.AdvancedPdf.Tests.Layout;

/// <summary>
/// Tests of <see cref="PdfDocumentLease{T}"/> (a document closed while a work on a background thread still uses it) and of
/// the schemes of the links the viewer opens by itself.
/// </summary>
public sealed class PdfDocumentLeaseTests
{
	/// <summary>
	/// Closed without works: disposed at once, and no work starts on it.
	/// </summary>
	[Fact]
	public void Close_WithoutWork_DisposesAtOnce()
	{
		var document = new Document();
		var lease = new PdfDocumentLease<Document>(document);

		lease.Close();
		lease.Close();

		Assert.Equal(1, document.Disposals);
		Assert.False(lease.TryAcquire());
	}

	/// <summary>
	/// Closed while two works use it: disposed by the last one, once.
	/// </summary>
	[Fact]
	public void Close_DuringWork_DisposedByTheLast()
	{
		var document = new Document();
		var lease = new PdfDocumentLease<Document>(document);
		Assert.True(lease.TryAcquire());
		Assert.True(lease.TryAcquire());

		lease.Close();
		Assert.Equal(0, document.Disposals);
		lease.Release();
		Assert.Equal(0, document.Disposals);
		lease.Release();

		Assert.Equal(1, document.Disposals);
	}

	/// <summary>
	/// The links opened by the viewer: web pages and e-mail, not the other schemes a document can hold.
	/// </summary>
	[Fact]
	public void Links_OnlyTheSafeSchemes()
	{
		Assert.True(PdfView.OpensByItself(new Uri("https://example.com/manual")));
		Assert.True(PdfView.OpensByItself(new Uri("HTTP://example.com")));
		Assert.True(PdfView.OpensByItself(new Uri("mailto:someone@example.com")));
		Assert.False(PdfView.OpensByItself(new Uri("tel:+390000000")));
		Assert.False(PdfView.OpensByItself(new Uri("file:///etc/hosts")));
		Assert.False(PdfView.OpensByItself(new Uri("intent://scan/#Intent;scheme=zxing;end")));
	}

	/// <summary>
	/// A document that counts its disposals.
	/// </summary>
	private sealed class Document : IDisposable
	{
		/// <summary>
		/// Gets how many times it was disposed.
		/// </summary>
		public int Disposals { get; private set; }

		/// <summary>
		/// Counts a disposal.
		/// </summary>
		public void Dispose() => this.Disposals++;
	}
}
