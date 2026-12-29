# Plugin.Maui.AdvancedPdf

A PDF viewer and toolkit for .NET MAUI (Android 7.0+, iOS 15+, Mac Catalyst 15+; Windows 10+ in preview) that uses the
PDF engines built into the systems: PDFKit on iOS and Mac, `PdfRenderer` on Android, `Windows.Data.Pdf` on Windows. It
adds no PDFium, Skia or WebView, and needs no license key.

- **Viewer** (`PdfView`): smooth scrolling, pinch and double-tap zoom with sharp tiles, fit the width or the whole page,
  zoom and saved positions, pages vertical or horizontal, two side by side or as a book, one page at a time or only the current page, night mode,
  print and share, states and errors to bind to, TalkBack and VoiceOver.
- **Any source**: file, stream, bytes, app package, or a web address with headers and an offline cache.
- **Events for your logic**: `PageTapped` in page coordinates (sign where the user taps) and `ReachedEnd` (read to accept).
- **Password-protected files on every Android version**, through `PasswordProvider`: native on Android 15+ (and 11–14
  with the SDK extension), and a decrypted temporary copy on older versions.
- **Search, text selection, outline and links** on Android 7–16 and iOS.
- **Thumbnails** (`PdfThumbnail`) in any layout, virtualized in a `CollectionView`.
- **Annotations**: highlight, underline, strikeout, ink, notes, free text and shapes, with undo and an eraser, saved in the
  file as standard PDF annotations that other readers show and change.
- **Editing** (`PdfEditor`): turn, delete, reorder and insert pages, merge and split documents, fill and flatten forms, change
  passwords and metadata, on files and streams, without a viewer.
- **Handwritten signatures** (`PdfSigner`): vector strokes or images, placed on a new page, in a signature field, on an
  annotation, in a fixed area, in every signature field at once, in a box the user drags on the page
  (`PdfSignaturePlacer`) or by a rule of your own; an optional seal with the fingerprint of the document. Optional label and time of signing, and protected output
  (AES-256 and permissions).
- **SignaturePad**: an optional pad with undo, a guide line and a minimum length.
- **PdfDocumentReader**: page count, language and text of a document without showing it.

```csharp
builder.UseMauiApp<App>().UseAdvancedPdf();
```

```xml
<pdf:PdfView x:Name="Viewer" MaxPageWidth="900" />
```

```csharp
Viewer.PasswordProvider = request => AskPasswordAsync(request.DocumentName, request.IsRetry);
Viewer.Source = PdfSource.FromFile(path);
```

Documentation, screenshots and the showcase app: https://github.com/m1ksoftware/Plugin.Maui.AdvancedPdf

License: Apache 2.0. Free for any app, open or closed source, commercial or not.
