<p align="center">
  <img src="docs/assets/banner.png" alt="Plugin.Maui.AdvancedPdf: native PDF viewing and signing for .NET MAUI, free and open source" width="100%">
</p>

<div align="center">

[![NuGet](https://img.shields.io/nuget/vpre/Plugin.Maui.AdvancedPdf.svg?label=NuGet&color=5B5BF7)](https://www.nuget.org/packages/Plugin.Maui.AdvancedPdf/)
[![Downloads](https://img.shields.io/nuget/dt/Plugin.Maui.AdvancedPdf.svg?label=Downloads&color=5B5BF7)](https://www.nuget.org/packages/Plugin.Maui.AdvancedPdf/)
[![CI](https://github.com/m1ksoftware/Plugin.Maui.AdvancedPdf/actions/workflows/ci.yml/badge.svg)](https://github.com/m1ksoftware/Plugin.Maui.AdvancedPdf/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-10%20%7C%2011-512BD4)
![Platforms](https://img.shields.io/badge/platforms-Android%20%7C%20iOS%20%7C%20Mac%20Catalyst-3D3AC4)
![Windows](https://img.shields.io/badge/Windows-preview-FFB020)
[![License: Apache 2.0](https://img.shields.io/badge/license-Apache%202.0-22A06B.svg)](https://github.com/m1ksoftware/Plugin.Maui.AdvancedPdf/blob/main/LICENSE)

</div>

<p align="center">
  <b>A PDF viewer and toolkit for .NET MAUI that uses the PDF engines already built into the system.</b><br>
  Pages are drawn by PDFKit on iOS and Mac, <code>PdfRenderer</code> on Android and <code>Windows.Data.Pdf</code> on Windows (preview). The library adds what the systems lack: password-protected
  files, search, text selection, links and outline on <b>every Android version from 7.0</b>, documents from files,
  streams, the app package or the web, night mode, saved positions, printing, <b>annotations</b> saved in the file,
  <b>editing</b> of pages and forms, and a complete <b>handwritten signature</b> workflow: drag the signature onto the page, or sign every signature field at once. There is no PDFium,
  Skia or WebView inside, and no license key.
</p>

---

## Contents

- [Why AdvancedPdf](#why-advancedpdf)
- [Screenshots](#screenshots)
- [Features](#features)
- [Getting started and documentation](#getting-started-and-documentation)
- [Platform support](#platform-support)
- [Showcase app](#showcase-app)
- [Roadmap](#roadmap)
- [Support the project](#support-the-project)
- [License](#license)

## Why AdvancedPdf

- **Native rendering, small footprint.** Pages are drawn by PDFKit on iOS and Mac Catalyst, `PdfRenderer` on Android and
  `Windows.Data.Pdf` on Windows (preview). These are the engines the systems use themselves, so text is sharp, scrolling is smooth and there is no PDF engine to bundle. Other libraries
  add native PDFium builds (about 16 MB on Android), Skia, or a WebView running pdf.js.
- **Password-protected PDFs on every Android version.** Android only opens them natively from Android 15, or from 11 with a
  Play system update. On older devices AdvancedPdf decrypts a temporary copy in the app's private storage, the same way
  the commercial suites do. RC4, AES-128 and AES-256 are supported, with the user or the owner password. Most free
  viewers stop at Android 15 or crash on these files.
- **Text everywhere.** Search (ignoring case and accents), text selection with handles and the system "Copy" menu,
  links and the outline work on Android 7 to 16 and on iOS. On older Android versions the text is read with
  [PdfPig](https://github.com/UglyToad/PdfPig).
- **A complete viewer, not just pages.** Open a file, a stream, bytes, a file of the app package or a web address (with
  your headers and an offline cache). Fit the width or the whole page, zoom from code, save the reading position and
  restore it, switch to night mode, print and share. React to taps in page coordinates and to the end of the document.
- **Annotations that stay in the document.** Highlight, underline, strike out, draw, write notes and texts, add shapes, with
  undo and an eraser. They are standard PDF annotations: other readers show and change them, and the ones already in the
  file can be moved, changed and removed.
- **Editing without a server.** Turn, delete, reorder and insert pages, merge documents, fill and flatten forms, change
  passwords and metadata, in the app and on every platform. Deleted pages leave nothing behind in the file.
- **Handwritten signatures.** Signing is more than pasting an image. The signature is data (pen strokes drawn as vector
  curves, or a PNG/JPEG) and a **placement rule** decides where it goes: a new page, an empty signature field, an
  annotation, a fixed area, every signature field at once, a box the user drags and resizes on the page, or your own
  logic. You can add a label and the time of
  signing, and protect the output with AES-256 and permissions.
- **No texts of its own, fully localizable.** The library shows no strings. The states, errors and password prompts are
  data that your app turns into its own UI, in your language and design.
- **Built for production.** It virtualizes pages, renders tiles for sharp zoom and limits bitmap memory. It supports
  TalkBack and VoiceOver, keeps the reading position on rotation, and is safe with hostile files (size limits and
  timeouts). It is covered by more than 200 unit tests.
- **Free, with no strings attached.** Apache 2.0, with no registration, license key or revenue limit. The dependencies are
  permissively licensed: PdfPig (Apache 2.0) and FreePDF, the MIT continuation of PDFsharp. This library does not use
  PDFsharp itself, which is AGPL from version 6.5.

## Screenshots

<p align="center">
  <img src="docs/assets/screenshots/gallery.png" alt="Search, thumbnails, outline, signature pad and a signed copy in the showcase app" width="100%">
</p>

<details>
<summary>Night mode, terms to accept, tablet</summary>
<p align="center">
  <img src="docs/assets/screenshots/iphone-night.png" alt="Night mode: pages and thumbnails with inverted colors" width="260">
  <img src="docs/assets/screenshots/iphone-terms.png" alt="Terms read to the end: Accept enabled by ReachedEnd" width="260">
  <img src="docs/assets/screenshots/ipad-thumbnails.png" alt="The viewer with the thumbnail strip on an iPad" width="390">
</p>
</details>

## Features

### Viewer: `PdfView`

- Smooth vertical scrolling with fling, pinch zoom around the fingers, and an animated double tap to zoom (`MaxZoom`,
  `DoubleTapZoom`).
- Android: whole pages at screen resolution, sharp tiles while zoomed, drawn on a background thread within a memory
  budget. iOS: PDFKit.
- **Documents from anywhere**: a file, a stream, bytes, a file of the app package, or a web address downloaded with
  your headers and optionally kept in the cache (`PdfSource.FromFile`, `FromStream`, `FromBytes`, `FromAppPackage`,
  `FromUri`). Copies are private, and they are deleted when no viewer shows them.
- Pages fitted to the width up to `MaxPageWidth`, which suits tablets, or **whole pages** (`ZoomMode = FitPage`) for
  slides and drawings. Mixed page sizes, landscape and rotated pages, and crop boxes are all handled.
- **Zoom and position**: a bindable `Zoom`, and `ZoomTo(zoom, animated)`. `GetPosition()` and `GoTo(position)` reopen
  a document where the user left it: the position is a small string to save. The reading position is also kept when
  the width changes (rotation, split screen).
- **Page layout**: pages one under the other or one beside the other (`PageLayout`), one or two side by side, also as a
  book with the cover on its own (`PageSpread`).
- **Page modes** (`PageMode`): all the pages scrolled freely, one page at a time with a swipe, or only the current page
  on screen, turned by a swipe or only by the app (thumbnails, outline, buttons of its own).
- **Night mode**: `NightMode` inverts the colors of the pages and of their thumbnails.
- **Coordinates**: `ViewToPage(point)` and `PageToView(page, point)` convert between the view and the pages, for tools of
  your own drawn over the viewer.
- **Events for your logic**: `PageTapped` gives the page and the point in page coordinates (the same coordinates the
  signer uses), and `ReachedEnd`/`HasReachedEnd` tell when the end of the document was seen (for "read to accept" flows).
- **Print and share**: `PrintAsync()` opens the system print dialog, and `ShareAsync()` opens the share sheet.
  `PdfPrinter` prints any file, for example a signed copy, without showing it.
- `State` (`Empty`, `Loading`, `PasswordRequired`, `Loaded`, `Failed`), `Error`, `PageCount`, `CurrentPage`,
  `GoToPage(page, animated)`, `Reload()`, and the `DocumentLoaded` and `DocumentFailed` events. Everything is bindable.
- Appearance: `PageSpacing`, `PagePadding`, `PageBackgroundColor`, `SearchHighlightColor`, `CurrentSearchHighlightColor`,
  `SelectionColor`.
- Accessibility: TalkBack moves one page at a time and announces the page (`PageDescriptionFormat`, e.g. "Page {0} of {1}").
  VoiceOver comes from PDFKit and also reads the text.

### Password-protected documents

- `PasswordProvider` asks your app for the password, with the document name, the attempt number and whether it is a
  retry. Your app shows its own dialog and can stop after as many attempts as it wants.
- The empty password is tried first. Documents protected only by an owner password (common for signed contracts) open
  without asking.
- Android 15+ and 11–14 with the SDK extension use the native password support. Older versions use a decrypted
  temporary copy, which is deleted on close, on failure, and at the next start if the app was killed. The password is
  never stored or logged.
- Hostile files are guarded by `MaxUnlockFileSize` (64 MB) and `UnlockTimeout` (30 s); beyond them the load fails with
  `PdfLoadError.TooLarge`.

### Text, search and navigation

- **Search**: `SearchAsync`, `NextSearchResult`, `PreviousSearchResult`, `ClearSearch`, `SearchResultCount`,
  `SearchResultIndex`. It ignores case and accents and finds words across line breaks. The current result is centered
  and highlighted.
- **Selection**: on Android a long press selects a word (with haptic feedback), two handles adjust the range, and the
  system floating menu offers Copy and Select all. On iOS it uses the PDFKit selection. The selected text is available
  as `SelectedText`, and `ClearSelection()` removes it.
- **Outline**: `GetOutlineAsync()` returns the bookmarks as a tree (`PdfOutlineItem`: title, page, web address, children).
- **Links**: links to other pages move the view. Web links raise `LinkTapped`, so the app can confirm or handle them. By
  default only `http`, `https` and `mailto` links are opened (`OpenLinkSchemes`).
- **Very large or unusual files on Android 15+**: when PdfPig cannot read a file (larger than `MaxTextFileSize`, or
  malformed), search and links come from the system engine.

### Thumbnails: `PdfThumbnail`

- One control per page, so you choose the layout: a strip, a grid or a list. In a `CollectionView` only the visible
  thumbnails are drawn, and a recycled cell cancels its pending render.
- Thumbnails are drawn on a background thread at the control's pixel size and kept in an LRU cache shared with the
  viewer (`ThumbnailCacheSize`, 8 MB).
- `PdfView.GetPageSize(page)` gives the page shape for your layout before anything is drawn.

### Annotations

- **Every common kind**: highlight, underline, strikeout, wavy underline, ink, sticky notes, free text, rectangles,
  ellipses, lines and arrows (`AnnotationMode = Edit` and `AnnotationTool`). The markup tools follow the words under the
  finger, and `AnnotateSelection` marks the selected text.
- **Editing**: select, move, resize, erase, change the text and the style (color, fill, thickness, opacity), undo and
  redo. With a tool, two fingers still scroll and zoom.
- **Saved in the file** (`SaveAnnotationsAsync`): standard annotations with their appearance, on rotated and cropped pages
  too. Only what changed is written; the protection of the document is kept, and a digitally signed document is refused
  unless you allow it.
- **Your own UI**: no toolbar and no dialogs inside. The style is bindable, and `AnnotationTextProvider` asks your app for
  the texts.
- **From code**: `Annotations` is an observable collection of immutable records, and `PdfAnnotationFile` reads, adds and
  removes the annotations of a file without showing it.

### Editing: `PdfEditor`

- **Pages**: turn, delete, move, put in a new order, insert empty pages or pages of another document. The outline, the links,
  the form and the page numbers follow, and nothing of a deleted page stays in the file.
- **Merge and split** (`MergeAsync`): a new document from the pages of others, with their annotations, fields, links and
  outlines. Fields with the same name are renamed and listed.
- **Forms**: read the fields with their options and places, fill text fields, check boxes, radio buttons and lists, and
  flatten the form into the pages. `FieldAt` tells the field the user touched, and your app asks the value its own way.
- **Passwords and metadata**: protect a document, change or remove its protection, and change its title, author, subject
  and keywords.
- All the changes of a `PdfEdit` are written together, or none: a file is never left half written. Protected documents
  stay protected, and a digitally signed one is refused unless you allow it.

### Handwritten signatures: `PdfSigner`

- **Input** (`PdfSignatureInk`): pen strokes, written as smooth vector curves scaled with the pen width, or a PNG/JPEG
  with transparency.
- **Placement** (`IPdfSignaturePlacement`):

  | Placement | Where the signature goes |
  | --- | --- |
  | `AppendPagePlacement` | A new page at the end, with configurable size, area, alignment and margins |
  | `SignatureFieldPlacement` | An empty AcroForm signature field, by name or the first free one. The field is removed afterwards by default |
  | `AnnotationPlacement` | The rectangle of an annotation chosen by a predicate, by `/NM` name or by contents |
  | `FixedAreaPlacement` | A page and a rectangle you give, e.g. around the point the user tapped (`PdfView.PageTapped`) |
  | `AllSignatureFieldsPlacement` | **Every** empty signature field, in one pass (e.g. one per page; a field shown on several pages is signed on each), with an optional filter |
  | `EveryPagePlacement` | The same corner of every page, e.g. the **initials** on each page of a contract (with a filter of the pages, such as all but the last) |
  | `ExistingSignaturesPlacement` | **In place of earlier signatures** made with the library, which are removed first: a signature done again, also in a field signed before |
  | `FallbackPlacement` | The first of several rules that finds a place, e.g. the fields, else a new page |
  | your own class | Any rule, written against `PdfSignatureDocument`: pages as seen, form fields, annotations, adding pages. No PDF types are exposed |

- **Appearance** (`PdfSignatureAppearance`): a label above and a caption below, each with font, size, color and
  alignment. The caption can include the time of signing (`"Signed on {0:d} at {0:t}"`), with a culture. Text shrinks
  to fit the area, and padding and spacing are configurable.
- **Placing by hand** (`PdfSignaturePlacer`): a box with the signature over the viewer, dragged and resized by the user
  while the document scrolls and zooms underneath. A tap on a page moves it there, and `GetTarget()` gives the area for
  `FixedAreaPlacement`.
- **Seal and fingerprint**: `Appearance.Seal` writes a translucent text across the signature, such as the date and the
  fingerprint of the document (`{1}`, the first 64 bits of its SHA-256, also in `PdfSignResult.DocumentFingerprint`).
  It ties the signature to the document and makes a clean copy of it harder to cut out.
- **Output security** (`PdfOutputSecurity`): keep the input's protection, remove it, or protect the output with an owner
  and user password, `PdfPermissions`, and AES-256 or AES-128.
- **Robust**:
  - Coordinates are on the page as you see it, so signatures stay upright on rotated and cropped pages.
  - A file is never left half-written, even when signing a file onto itself.
  - Any stream works, including streams that cannot seek.
  - A document that already has a digital signature is refused unless you allow invalidating it.
  - Failures are reported as `PdfSignError` values: `PasswordRequired`, `WrongPassword`, `OwnerPasswordRequired`,
    `DigitallySigned`, `NoPlace`, `AreaTooSmall`, `FontMissing`, `InvalidImage`, `Unreadable`, `Overlaps`, `Failed`.
  - **Never over another signature**: signing a signed document again refuses an area that covers an earlier
    signature (`PdfSignError.Overlaps`), `FallbackPlacement` moves on to its next placement, and `OnOverlap` can
    allow it or replace the earlier signature instead.
- **Signature records**: each signature is recorded in its page with its area, field and document fingerprint, and,
  **only if the app gives them**, the signer, reason, location and time (`SignerName`, `Reason`, `Location`,
  `RecordSignedAt` of the request, all off by default; the name is also the `{2}` of the texts).
  `PdfSigner.GetSignaturesAsync` lists them, and `PdfSigner.RemoveSignaturesAsync` removes the ones you choose. It
  removes only their drawings, nothing else of the page.
- **Saved signature**: `PdfSignatureInk.ToJson()` and `FromJson()` keep a signature so the user can sign again without
  drawing it, and `SignaturePad.SetInk` shows it in the pad again.
- **Fonts**: register them once with `AddFont`. They are embedded as subsets, and system fonts keep working.

### Signature pad: `SignaturePad` (optional)

- Configurable pen color and width, a dashed guide line with a cross, a placeholder, and `MinimumLength` to reject
  accidental taps.
- `Undo`, `Clear`, `SetStrokes`, `Strokes`, `IsEmpty`, `HasSignature` and `StrokesChanged`.
- `ToInk()` gives the strokes to the signer, and `ToPngAsync()` exports an image.
- It draws with MAUI Graphics, so it looks the same on every platform. You can also use your own pad.

### Reading a document without showing it: `PdfDocumentReader`

- The page count, the declared language (`/Lang`) and the text of the first pages, on every platform, with an optional
  password. Use it to index documents, to write the signature texts in the document's language, or to feed a summary.


## Getting started and documentation

**Requirements:** .NET 10 (LTS) or .NET 11 with MAUI; Android 7.0 (API 24), iOS 15, Mac Catalyst 15 or Windows 10 1809
(preview) and later.

```sh
dotnet add package Plugin.Maui.AdvancedPdf --prerelease
```

```csharp
// MauiProgram.cs
builder.UseMauiApp<App>().UseAdvancedPdf();
```

```xml
<pdf:PdfView x:Name="Viewer" MaxPageWidth="900" />
```

```csharp
Viewer.Source = PdfSource.FromFile(path);
```

### 📖 [Read the full guide](docs/GUIDE.md)

The guide covers the installation and every feature, with examples:

- [Getting started](docs/GUIDE.md#1-getting-started)
- [The viewer: properties, methods and events](docs/GUIDE.md#2-the-viewer)
- [Document sources](docs/GUIDE.md#3-document-sources)
- [Page layout: horizontal, two pages, page modes](docs/GUIDE.md#6-page-layout)
- [Password-protected documents](docs/GUIDE.md#4-password-protected-documents)
- [Search, selection, outline and links](docs/GUIDE.md#11-search)
- [Thumbnails](docs/GUIDE.md#15-thumbnails)
- [Annotations](docs/GUIDE.md#16-annotations)
- [Editing documents: pages, merge, passwords, metadata](docs/GUIDE.md#17-editing-documents)
- [Forms](docs/GUIDE.md#18-forms)
- [Signatures](docs/GUIDE.md#19-signatures)
- [Signature pad](docs/GUIDE.md#27-signature-pad)
- [Options](docs/GUIDE.md#29-options)

## Platform support

| | Rendering | Passwords | Text, search, selection, links, outline |
| --- | --- | --- | --- |
| **iOS 15+** | PDFKit | PDFKit | PDFKit |
| **Android 15+** | `PdfRenderer` | native | PdfPig; system engine for search and links of files PdfPig cannot read |
| **Android 11–14** with SDK extension 13 | `PdfRenderer` | native | PdfPig |
| **Android 7–10**, and 11–14 without the extension | `PdfRenderer` | decrypted temporary copy | PdfPig |
| **Mac Catalyst 15+** | PDFKit | PDFKit | PDFKit |
| **Windows 10 1809+** (preview) | `Windows.Data.Pdf` | native | PdfPig (no text selection yet) |

Tested on Android 10 and 16 (phone and tablet), on iOS simulators and natively on Mac Catalyst.

Page layouts: on iOS and Mac Catalyst, PDFKit lays out two pages side by side only one pair under the other, also with
`PageLayout = Horizontal` (see the [platform notes](docs/GUIDE.md#platform-notes)).

> [!WARNING]
> **Windows is in preview.** The support has been added and builds with the rest of the library, but it has not been
> tested on devices yet. It covers the viewer (scrolling and zoom with touch, wheel and touchpad, passwords, search,
> links, outline, thumbnails, night mode, positions, taps, end of document), the annotations, the editing, the signatures and the placer. Text
> selection is not available yet. `PrintAsync` opens the document in the system PDF app, from which the user prints.
> Feedback and bug reports are very welcome.

## Showcase app

[`samples/AdvancedPdf.Showcase`](samples/AdvancedPdf.Showcase) uses every feature, with its own UI and texts:

- a 12-page sample document with an outline, links and a landscape page;
- the same document protected by a password ("sample"), and with an owner password only;
- terms to accept, opened from the app package, with "Accept" enabled only at the end of the document;
- a paper downloaded from the web and kept in the cache, which reopens where you left it;
- any PDF on the device, opened with the system file picker;
- search ("2 of 7"), a thumbnail strip, the outline, links that ask before opening, and copying the selected text;
- a menu with night mode, fit the whole page, page layout (horizontal, two pages, as a book, and the four page modes),
  zoom, share and print;
- every kind of annotation, already in a page and to try by hand: tools, colors, fill, thickness, opacity, undo, the list,
  saving in the document and sharing a copy (also from the menu of the other documents: "Annotate…");
- the pages of a document turned, deleted, reordered by dragging, inserted, taken out and merged, with its metadata and
  its protection;
- a form with every kind of field, filled by touching the page or from a list, and flattened;
- a contract with a signature field on every page, signed in all of them at once, optionally with the seal;
- signing with the pad: on a new page, at the bottom of the current page (a custom placement), in the signature
  field(s), with or without texts, seal and protection; or placed by hand on the page ("Place a signature on the
  page…" in the menu). The signed copy opens on the signed page.

```sh
dotnet build samples/AdvancedPdf.Showcase -f net11.0-android -t:Run
dotnet build samples/AdvancedPdf.Showcase -f net11.0-maccatalyst -t:Run
dotnet build samples/AdvancedPdf.Showcase -f net11.0-windows10.0.19041.0 -t:Run   # on Windows (preview)
```

## Roadmap

Legend: ✅ done · 🧪 in testing · 🔜 next · 🔭 later

### ✅ Viewer

- Native rendering
- Pinch and double-tap zoom
- Password-protected documents on every Android version
- Search
- Text selection
- Outline
- Links
- Thumbnails
- Accessibility (TalkBack and VoiceOver)

### ✅ Signatures

- Placement strategies
- Signature appearance (label, caption, time of signing)
- Output security (passwords and permissions)
- `SignaturePad`

### ✅ Viewer extras

- Sources: stream, bytes, app package, web address with offline cache
- Zoom mode and zoom API
- Saved reading positions
- Night mode
- `PageTapped` in page coordinates
- `ReachedEnd` for "read to accept" flows
- Printing
- Sharing

### ✅ Platforms and signing

- Mac Catalyst
- Signature dragged and resized on the page
- Every signature field signed at once
- Seal and fingerprint of the document
- Search and links of very large files on Android 15+ (system engine)

### ✅ Page layout

- Pages one beside the other, scrolled sideways
- Two pages side by side
- Two pages as a book, with the cover on its own
- Pages turned one by one with a swipe
- Only the current page on screen, with or without swipes

### 🧪 Windows (preview)

- Tests on devices
- Text selection
- Native printing

### ✅ Annotations

- Highlight
- Underline
- Strikeout
- Ink
- Sticky notes
- Free text
- Shapes
- Annotations saved in the file

### ✅ Basic editing

- Rotate pages
- Delete pages
- Reorder pages
- Insert pages
- Merge documents
- Fill forms
- Flatten forms
- Passwords and metadata

### 🔭 Later

- Certificate-based digital signatures (PAdES)
- Incremental saves

The changes of every version are in the [changelog](CHANGELOG.md).

## Support the project

This library is free and open source, and it took a lot of work. It opens password-protected files on every supported
Android version and handles signatures, without the price or the limits of the commercial suites. If it saves you time
or money, please consider supporting it: a donation keeps it maintained and growing.

[![Buy me a coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-FFDD00?style=for-the-badge&logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/m1ksoftware)

Other ways to help: star the repository on GitHub, mention the library in your app or in a post, report bugs and open
pull requests.

## License

[Apache License 2.0](LICENSE) © 2026 Michele Nucci. See also [NOTICE](NOTICE).

You can use the library in any app, open or closed source, commercial or not, and ship your app under any license you
want. If you redistribute the library itself, modified or not, keep the license and the notice, and mark the files you
changed. The license also grants the rights to any patents of the contributors that the library uses.
