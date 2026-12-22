// --------------------------------------------------------------------------------------------------------------------
// File:        PdfSourceTests.cs
// Project:     Plugin.Maui.AdvancedPdf.Tests
// Created:     2026-12-19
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

using System.Net;
using Plugin.Maui.AdvancedPdf.Sources;
using Plugin.Maui.AdvancedPdf.Tests.Signing;

namespace Plugin.Maui.AdvancedPdf.Tests.Sources;

/// <summary>
/// Tests of the sources that are not files (<see cref="PdfSource"/>, <see cref="PdfSourceFiles"/>): copied once into a
/// file of the cache, shared by the viewers, deleted with the last one; downloads kept in the cache or not.
/// </summary>
public sealed class PdfSourceTests : IDisposable
{
	/// <summary>
	/// A PDF document.
	/// </summary>
	private static readonly byte[] Pdf = SigningDocuments.Document();

	/// <summary>
	/// The folder of the copies of the test.
	/// </summary>
	private readonly string root = Path.Combine(Path.GetTempPath(), "advanced-pdf-tests", Guid.NewGuid().ToString("N"));

	/// <summary>
	/// Initializes a new instance of the <see cref="PdfSourceTests"/> class: the copies in a folder of the test.
	/// </summary>
	public PdfSourceTests() => PdfSourceFiles.Root = this.root;

	/// <summary>
	/// Deletes the folder of the test.
	/// </summary>
	public void Dispose()
	{
		if (Directory.Exists(this.root))
		{
			Directory.Delete(this.root, recursive: true);
		}
	}

	/// <summary>
	/// Bytes are copied into a file with the name of the document; the file is shared by two viewers and deleted with the
	/// last one.
	/// </summary>
	[Fact]
	public async Task Bytes_CopiedOnceAndDeletedWithTheLastViewer()
	{
		PdfSource source = PdfSource.FromBytes(Pdf, "contract.pdf");

		string first = await source.AcquireFileAsync(TestContext.Current.CancellationToken);
		string second = await source.AcquireFileAsync(TestContext.Current.CancellationToken);

		Assert.Equal(first, second);
		Assert.Equal("contract.pdf", Path.GetFileName(first));
		Assert.Equal(Pdf, await File.ReadAllBytesAsync(first, TestContext.Current.CancellationToken));
		source.ReleaseFile();
		Assert.True(File.Exists(first));
		source.ReleaseFile();
		Assert.False(File.Exists(first));
	}

	/// <summary>
	/// A stream is opened once and disposed; a name with the characters of a path is made safe.
	/// </summary>
	[Fact]
	public async Task Stream_ReadOnceAndDisposed()
	{
		int opened = 0;
		var stream = new TrackedStream(Pdf);
		PdfSource source = PdfSource.FromStream(
			_ =>
			{
				opened++;
				return Task.FromResult<Stream>(stream);
			},
			"../secret/report.pdf");

		string path = await source.AcquireFileAsync(TestContext.Current.CancellationToken);
		await source.AcquireFileAsync(TestContext.Current.CancellationToken);

		Assert.Equal(1, opened);
		Assert.True(stream.Disposed);
		Assert.Equal("report.pdf", Path.GetFileName(path));
		Assert.StartsWith(this.root, path, StringComparison.Ordinal);
		source.ReleaseFile();
		source.ReleaseFile();
	}

	/// <summary>
	/// A stream that fails leaves no file.
	/// </summary>
	[Fact]
	public async Task Stream_FailingLeavesNoFile()
	{
		PdfSource source = PdfSource.FromStream(_ => Task.FromResult<Stream>(new FailingStream()), "broken.pdf");

		await Assert.ThrowsAsync<IOException>(() => source.AcquireFileAsync(TestContext.Current.CancellationToken));

		string copies = Path.Combine(this.root, "advanced-pdf-sources");
		Assert.Empty(Directory.Exists(copies) ? Directory.EnumerateFiles(copies, "*", SearchOption.AllDirectories) : []);
	}

	/// <summary>
	/// The copies left by an earlier run are deleted before the first copy of this one.
	/// </summary>
	[Fact]
	public async Task Copies_OfAnEarlierRunDeleted()
	{
		string old = Path.Combine(this.root, "advanced-pdf-sources", "old-run");
		Directory.CreateDirectory(old);
		await File.WriteAllBytesAsync(Path.Combine(old, "left.pdf"), Pdf, TestContext.Current.CancellationToken);

		PdfSource source = PdfSource.FromBytes(Pdf);
		string path = await source.AcquireFileAsync(TestContext.Current.CancellationToken);

		Assert.False(Directory.Exists(old));
		Assert.True(File.Exists(path));
		Assert.Equal("document.pdf", source.Name);
		source.ReleaseFile();
	}

	/// <summary>
	/// A file of the package is opened by the app package of MAUI and copied.
	/// </summary>
	[Fact]
	public async Task AppPackage_CopiedFromThePackage()
	{
		Func<string, Task<Stream>> previous = PdfSourceFiles.OpenAppPackageFile;
		string? asked = null;
		PdfSourceFiles.OpenAppPackageFile = name =>
		{
			asked = name;
			return Task.FromResult<Stream>(new MemoryStream(Pdf));
		};
		try
		{
			PdfSource source = PdfSource.FromAppPackage("docs/guide.pdf");
			string path = await source.AcquireFileAsync(TestContext.Current.CancellationToken);

			Assert.Equal("docs/guide.pdf", asked);
			Assert.Equal("guide.pdf", source.Name);
			Assert.Equal(Pdf, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
			source.ReleaseFile();
			Assert.False(File.Exists(path));
		}
		finally
		{
			PdfSourceFiles.OpenAppPackageFile = previous;
		}
	}

	/// <summary>
	/// A download kept in the cache is downloaded once, with the headers of the request, and survives the viewers.
	/// </summary>
	[Fact]
	public async Task Uri_CachedDownloadedOnceWithHeaders()
	{
		var server = new FakeServer(HttpStatusCode.OK, Pdf);
		using var client = new HttpClient(server);
		var uri = new Uri("https://example.com/files/terms%20v2.pdf?lang=it");
		var headers = new Dictionary<string, string> { ["Authorization"] = "Bearer token" };

		PdfSource source = PdfSource.FromUri(uri, headers, cache: true, client);
		string path = await source.AcquireFileAsync(TestContext.Current.CancellationToken);
		source.ReleaseFile();
		PdfSource again = PdfSource.FromUri(uri, headers, cache: true, client);
		string second = await again.AcquireFileAsync(TestContext.Current.CancellationToken);

		Assert.Equal("terms v2.pdf", source.Name);
		Assert.Equal("terms v2.pdf", Path.GetFileName(path));
		Assert.Equal(1, server.Requests);
		Assert.Equal("Bearer token", server.LastAuthorization);
		Assert.Equal(path, second);
		Assert.True(File.Exists(path));
		Assert.Equal(Pdf, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));

		// Another user (other headers): another file
		PdfSource other = PdfSource.FromUri(uri, new Dictionary<string, string> { ["Authorization"] = "Bearer other" }, cache: true, client);
		Assert.NotEqual(path, await other.AcquireFileAsync(TestContext.Current.CancellationToken));
		Assert.Equal(2, server.Requests);
	}

	/// <summary>
	/// A download not kept is deleted with the last viewer.
	/// </summary>
	[Fact]
	public async Task Uri_NotCachedDeletedWithTheLastViewer()
	{
		using var client = new HttpClient(new FakeServer(HttpStatusCode.OK, Pdf));
		PdfSource source = PdfSource.FromUri(new Uri("https://example.com/download"), cache: false, client: client);

		string path = await source.AcquireFileAsync(TestContext.Current.CancellationToken);

		Assert.Equal("download.pdf", Path.GetFileName(path));
		source.ReleaseFile();
		Assert.False(File.Exists(path));
	}

	/// <summary>
	/// An error of the server fails the download and keeps nothing in the cache.
	/// </summary>
	[Fact]
	public async Task Uri_ErrorOfTheServerKeepsNothing()
	{
		using var client = new HttpClient(new FakeServer(HttpStatusCode.NotFound, []));
		PdfSource source = PdfSource.FromUri(new Uri("https://example.com/missing.pdf"), client: client);

		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => source.AcquireFileAsync(TestContext.Current.CancellationToken));

		Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
		string downloads = Path.Combine(this.root, "advanced-pdf-downloads");
		Assert.Empty(Directory.Exists(downloads) ? Directory.EnumerateFiles(downloads) : []);
	}

	/// <summary>
	/// A stream already open can be read once: its copy is kept as long as the source, so the source shows again after
	/// every viewer released it.
	/// </summary>
	[Fact]
	public async Task RawStream_ShownAgainAfterRelease()
	{
		PdfSource source = PdfSource.FromStream(new MemoryStream(Pdf), "once.pdf");

		string first = await source.AcquireFileAsync(TestContext.Current.CancellationToken);
		source.ReleaseFile();
		string second = await source.AcquireFileAsync(TestContext.Current.CancellationToken);

		Assert.Equal(first, second);
		Assert.True(File.Exists(second));
		source.ReleaseFile();
	}

	/// <summary>
	/// A function that opens the stream is called again when the copy was deleted.
	/// </summary>
	[Fact]
	public async Task StreamFunction_OpenedAgainAfterRelease()
	{
		int opened = 0;
		PdfSource source = PdfSource.FromStream(_ =>
		{
			opened++;
			return Task.FromResult<Stream>(new MemoryStream(Pdf));
		});

		string first = await source.AcquireFileAsync(TestContext.Current.CancellationToken);
		source.ReleaseFile();
		Assert.False(File.Exists(first));
		string second = await source.AcquireFileAsync(TestContext.Current.CancellationToken);

		Assert.Equal(2, opened);
		Assert.True(File.Exists(second));
		source.ReleaseFile();
	}

	/// <summary>
	/// A page that is not a PDF (a captive portal answering 200) is refused and not kept, also when not cached.
	/// </summary>
	/// <param name="cache">Whether the download is kept.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Uri_NotAPdfRefused(bool cache)
	{
		using var client = new HttpClient(new FakeServer(HttpStatusCode.OK, "<html>Sign in to the Wi-Fi</html>"u8.ToArray()));
		PdfSource source = PdfSource.FromUri(new Uri("https://example.com/terms.pdf"), cache: cache, client: client);

		await Assert.ThrowsAsync<InvalidDataException>(() => source.AcquireFileAsync(TestContext.Current.CancellationToken));

		Assert.Empty(Directory.EnumerateFiles(this.root, "*.pdf", SearchOption.AllDirectories));
	}

	/// <summary>
	/// A body shorter than its declared length is not kept.
	/// </summary>
	[Fact]
	public async Task Uri_CutShortNotKept()
	{
		using var client = new HttpClient(new FakeServer(HttpStatusCode.OK, Pdf, declaredLength: Pdf.Length + 100));
		PdfSource source = PdfSource.FromUri(new Uri("https://example.com/terms.pdf"), client: client);

		await Assert.ThrowsAsync<IOException>(() => source.AcquireFileAsync(TestContext.Current.CancellationToken));

		Assert.Empty(Directory.EnumerateFiles(this.root, "*", SearchOption.AllDirectories));
	}

	/// <summary>
	/// A download kept is downloaded again after it was invalidated (not opened as a PDF) or the cache was cleared.
	/// </summary>
	[Fact]
	public async Task Uri_InvalidatedAndClearedDownloadedAgain()
	{
		var server = new FakeServer(HttpStatusCode.OK, Pdf);
		using var client = new HttpClient(server);
		PdfSource source = PdfSource.FromUri(new Uri("https://example.com/terms.pdf"), client: client);

		string path = await source.AcquireFileAsync(TestContext.Current.CancellationToken);
		source.ReleaseFile();
		source.InvalidateFile();
		Assert.False(File.Exists(path));
		await source.AcquireFileAsync(TestContext.Current.CancellationToken);
		source.ReleaseFile();
		PdfSource.ClearDownloadCache();
		Assert.False(File.Exists(path));
		await source.AcquireFileAsync(TestContext.Current.CancellationToken);

		Assert.Equal(3, server.Requests);
		source.ReleaseFile();
	}

	/// <summary>
	/// A file address is a file; other schemes are refused.
	/// </summary>
	[Fact]
	public void Uri_FileIsAFileOtherSchemesRefused()
	{
		string file = Path.Combine(Path.GetTempPath(), "local.pdf");

		Assert.Equal(file, Assert.IsType<FilePdfSource>(PdfSource.FromUri(new Uri(file))).Path);
		Assert.Throws<ArgumentException>(() => PdfSource.FromUri(new Uri("ftp://example.com/a.pdf")));
		Assert.Throws<ArgumentException>(() => PdfSource.FromUri(new Uri("a.pdf", UriKind.Relative)));
	}

	/// <summary>
	/// A stream that tells when it is disposed.
	/// </summary>
	/// <param name="bytes">The content.</param>
	private sealed class TrackedStream(byte[] bytes) : MemoryStream(bytes)
	{
		/// <summary>
		/// Gets a value indicating whether the stream was disposed.
		/// </summary>
		public bool Disposed { get; private set; }

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			Disposed = true;
			base.Dispose(disposing);
		}
	}

	/// <summary>
	/// A stream that fails after the first bytes.
	/// </summary>
	private sealed class FailingStream : MemoryStream
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="FailingStream"/> class.
		/// </summary>
		public FailingStream()
			: base(new byte[16])
		{
		}

		/// <inheritdoc/>
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
			=> Position > 0 ? throw new IOException("The connection was lost.") : base.ReadAsync(buffer[..Math.Min(8, buffer.Length)], cancellationToken);

		/// <inheritdoc/>
		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
			=> this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	/// <summary>
	/// A server that answers every request the same way, and counts them.
	/// </summary>
	/// <param name="status">The status of the answers.</param>
	/// <param name="content">The content of the answers.</param>
	/// <param name="declaredLength">The length declared by the answers, when not the real one.</param>
	private sealed class FakeServer(HttpStatusCode status, byte[] content, long? declaredLength = null) : HttpMessageHandler
	{
		/// <summary>
		/// Gets how many requests were made.
		/// </summary>
		public int Requests { get; private set; }

		/// <summary>
		/// Gets the authorization of the last request.
		/// </summary>
		public string? LastAuthorization { get; private set; }

		/// <inheritdoc/>
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Requests++;
			LastAuthorization = request.Headers.Authorization?.ToString();
			var body = new ByteArrayContent(content);
			if (declaredLength is long length)
			{
				body.Headers.ContentLength = length;
			}

			return Task.FromResult(new HttpResponseMessage(status) { Content = body });
		}
	}
}
