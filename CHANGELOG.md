# Changelog

All notable changes to this project are documented in this file. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [1.0.0-preview.3] - 2026-12-31

Editing of pages, forms, passwords and metadata.

### Added

- Editing: `PdfEditor` applies a `PdfEdit`, a list of changes written together, to a file or a stream: `RotatePages`,
  `RotateAllPages`, `DeletePages` (nothing of the pages stays in the file), `MovePage`, `ArrangePages`, `InsertBlankPage`,
  `InsertPages`, `AppendPages`, `FillField`, `FillFields`, `FlattenForm`, `SetMetadata`, `SetSecurity`. The outline, the
  links, the form and the page labels follow the pages. The protection is kept unless changed, and a digitally signed
  document is refused unless allowed (`PdfEditOptions`). Errors are `PdfEditError` values in the `PdfEditResult`.
- `PdfEditor.MergeAsync` makes a new document from the pages of others (`PdfPageSource`), or from some pages of one.
- `PdfEditor.ReadAsync` gives the `PdfDocumentDetails` of a file: page sizes, metadata, protection, permissions, digital
  signature, and the fields of the form with their options and places. `FieldAt` finds the field at a point of a page, to
  fill it where the user touches (`PdfView.PageTapped`).
- Showcase: "Edit pages" and "Fill a form".

### Fixed

- iOS and Mac Catalyst: PDFKit let the user write in the form fields of the document shown, and the values were lost. The
  fields no longer open by themselves; the app fills them with `PdfEditor`.
- Android: reloading a document with its thumbnails in a list could close the app, when the list had already destroyed
  some of its cells.
- Signatures: a form whose fields refer to each other in a loop could stop the app.
- Signatures: a digital signature in a field that does not tell its kind, or that only a page shows, was not seen; a file
  with very long field names could use up the memory.
- Signatures and annotations: cancelling while the result was written in a stream could leave part of it there. Now it is
  written whole or not at all.

## [1.0.0-preview.2] - 2026-12-26

Annotations, and fixes for the thumbnails, the text selection and the signatures.

### Added

- Annotations: `PdfView.AnnotationMode` (`None`, default, `View`, `Edit`) and `AnnotationTool` (highlight, underline,
  strikeout, wavy underline, ink, note, free text, rectangle, ellipse, line, arrow, eraser), with `AnnotationColor`,
  `AnnotationFillColor`, `AnnotationThickness`, `AnnotationOpacity`, `AnnotationFontSize`, `AnnotationAuthor`,
  `AnnotationTextProvider`, `SelectedAnnotation`, `AnnotationTapped`, `AnnotateSelection` and `EditAnnotationTextAsync`.
  `PdfView.Annotations` (`PdfAnnotationCollection`) holds the annotations of the document as immutable records
  (`PdfAnnotation`), with undo and redo. `SaveAnnotationsAsync` writes them in the file or in a stream as standard PDF
  annotations with their appearance: only the ones that changed, keeping the protection of the document; a digitally
  signed document is refused unless allowed. `PdfAnnotationFile` reads, adds and removes them without a viewer.
- Showcase: the "Annotations" sample with every kind and every tool, and "Annotate…" in the menu of the viewer;
  `PDF_DEMO=annotations`. The two protected samples have a known owner password (`owner`), to sign them and to save their
  annotations, and the samples keep what is saved in them.

### Fixed

- Text selection and search on Android and Windows: two lines that start one under the other were highlighted as one
  rectangle (also two columns of vertical text side by side).
- Thumbnails: after one could not be drawn, the next change of the document could close the app.
- Signatures: a document written over itself keeps its Unix permissions, on iOS also its data protection and its exclusion
  from the backups, and a symbolic link stays a link.
- Signatures: a digital signature without a place on the pages, missing from the form, or of who certified the document,
  was not seen, and signing made it invalid without asking.

## [1.0.0-preview.1] - 2026-12-22

The first public preview of version 1.0.

### Changed

- License: **Apache 2.0** instead of MPL 2.0, for the widest adoption (permissive, with a patent grant); a `NOTICE` file,
  also in the package.

### Added

- Page layout: `PdfView.PageLayout` (`Vertical`, default, or `Horizontal`: the pages one beside the other, scrolled
  sideways), `PageSpread` (`Single`, default, `TwoPages`, or `Book`: the cover on its own on the right, then 2-3, 4-5) and
  `PageMode` (`PdfPageMode`): `Continuous` (default), `Snap` (a swipe settles on the next or the previous page or pair,
  each seen whole; free when zoomed in), `SinglePage` (only the current page on screen, turned by a swipe, at its edge
  when it is longer than the view; zoomed in within the page) and `SinglePageNoSwipe` (only the current page, turned
  only by the app). With only the current page shown, `ZoomMode` is kept and each page is fitted on its own:
  `FitWidth` makes every page fill the width (`PdfDocumentLayout` scales each spread on its own). Android and Windows lay out
  the spreads themselves (`PdfDocumentLayout`); iOS and Mac Catalyst use the modes of PDFKit (continuous, or its single
  page mode), which lays out the pairs only one under the other, with the settling and the swipes added by the library.
  TalkBack moves one spread at a time. Showcase: "Page layout…" in the menu; `PDF_DEMO_LAYOUT`, `PDF_DEMO_SPREAD`,
  `PDF_DEMO_MODE`.

- Android 15+: the search and the links of the documents PdfPig does not read (larger than `MaxTextFileSize`, or that it
  cannot parse) come from the engine of the system (`PdfRenderer.Page.SearchText`, `LinkContents`, `GotoLinks`):
  before, such documents had no search and no links. The search of the engine ignores case but not accents; its links
  to pages are only the `GoTo` actions (it skips the `/Dest` entries); selection and outline still need PdfPig. The
  documents PdfPig reads are unchanged.
- Records of the signatures: each signature is one marked block of content of its page (`/PluginMauiAdvancedPdf`
  marked content) recorded in the page-piece dictionary with its area, field and fingerprint, and the signer, reason,
  location and time only when the app gives them (`PdfSignRequest.SignerName`, `Reason`, `Location`, `RecordSignedAt`,
  all off by default; the name is the `{2}` of the texts): `PdfSignatureInfo`,
  `PdfSigner.GetSignaturesAsync`, `PdfSignatureDocument.GetSignatures`; `PdfSigner.RemoveSignaturesAsync` and
  `PdfSignatureDocument.RemoveSignature` remove a signature (its block and its record, nothing else of the page; also the
  only content of an empty page).
- Signing again: `ExistingSignaturesPlacement` signs in place of earlier signatures, removed first (a field signed
  before keeps its name in the record, `PdfSignatureTarget.FieldName`); `PdfSignRequest.OnOverlap`
  (`PdfSignatureOverlap.Refuse`, default, `Allow`, `Replace`).
- `EveryPagePlacement`: the same corner of every page (the initials of a contract), with a filter of the pages.
- `PdfSignatureInk.ToJson` and `FromJson` (a signature kept and used again; no reflection), `SignaturePad.SetInk`.
- Showcase: name and place of the signer and "Record the date in the document" (all optional), "Remember this signature", "Initials on every page but the last", "In place of the
  earlier signatures", and "Signatures in this document…" in the menu (list, remove).
- Signatures never over each other: each signature is recorded in the page-piece dictionary of its page
  (`/PieceInfo`, kept by other tools), and an area that covers an earlier one (or another one of the same pass) fails
  with `PdfSignError.Overlaps` unless `PdfSignRequest.OnOverlap` allows or replaces it; `FallbackPlacement` takes such a place as none and
  moves on; `PdfSignatureDocument.GetSignedAreas` and `IsAreaSigned` for rules of the app (the fields with a digital
  signature count too).
- Continuous integration (`.github/workflows/ci.yml`: every target, tests and package on macOS; the Windows targets and
  the Windows showcase on Windows) and release from a tag (`release.yml`: nuget.org with Trusted Publishing and the
  GitHub release), with `scripts/pack.sh`; badges of NuGet, downloads and CI in the README.
- Mac Catalyst (.NET 10 and 11): the PDFKit code of iOS, shared (`MacCatalystProjectFolder` is `Platforms/iOS`). Checked
  natively on a Mac with the showcase (viewer, thumbnails, placer, signatures).
- Windows (preview, .NET 10 and 11, Windows 10 1809+): a viewer on `Windows.Data.Pdf` (passwords native) in a
  `ScrollViewer` of WinUI (touch, wheel, touchpad, Ctrl + wheel), with the layout of Android; only the pages in view
  drawn, again at the resolution of the zoom; search, links, outline (PdfPig), thumbnails, night mode (pixels
  inverted), positions, taps, end of the document; `PrintAsync` opens the document in the PDF app of the system. No text
  selection yet. Built on any machine (`EnableWindowsTargeting`; no PRI file off Windows); not tested on devices yet.
  The showcase gets a Windows target, built on Windows only.
- `PdfView.ViewToPage` and `PageToView` (`PdfPagePoint`): from a point of the view to the page under it and back, in
  points on the page as seen.
- `PdfSignaturePlacer`: the signature placed by hand over the viewer, dragged and resized from its corner (keeping its
  shape), moved by a tap on a page, while the document scrolls and zooms under it; `GetTarget` gives the page and the
  area (kept within the page) for `FixedAreaPlacement`.
- `AllSignatureFieldsPlacement`: every empty signature field signed in one pass (a field shown on several pages signed on
  each), with `Filter` and `RemoveFields`; `IPdfMultiSignaturePlacement` for rules of several areas; `FallbackPlacement`
  takes them; `PdfSignResult.Targets`.
- `PdfSignatureAppearance.Seal`: a text across the signature (e.g. the date and the fingerprint of the document); the
  texts of the signature take `{1}`, the fingerprint of the document before the signature (the first 64 bits of its
  SHA-256), also in `PdfSignResult.DocumentFingerprint`.
- Showcase: Mac Catalyst and Windows targets; a contract with a field on every page; "Place a signature on the page…"
  with the placer (it replaces the signature where the page is touched); "Every signature field" and the seal in the
  signature page; `PDF_DEMO_SHOT` saves the window (Mac), `PDF_DEMO_PLACE*`, `PDF_DEMO_SIGN_PLACE`, `PDF_DEMO_SIGN_SEAL`.

- Sources: `PdfSource.FromStream` (a stream, or a function that opens one; read once), `FromBytes`, `FromAppPackage` (a
  `MauiAsset`) and `FromUri` (http and https, with request headers and an optional `HttpClient`; kept in the cache by
  default, so the next opening needs no network). Every source that is not a file is copied once into a file of the
  private cache (the engines of the systems read files), shared by the viewers that show it, deleted with the last one
  and at the next start; a reload reuses it. New error `PdfLoadError.SourceUnavailable` (a download or a stream that
  failed).
- Zoom: `ZoomMode` (`FitWidth`, default, or `FitPage`: the tallest page fits the height of the view too), the bindable
  `Zoom` (1 for the pages fitted) and `ZoomTo(zoom, animated)`.
- Position: `GetPosition()` and `GoTo(position, animated)` with `PdfViewPosition` (the page at the top of the view, its
  point at the top left corner in points on the page as seen, and the zoom), saved with `ToString()` and read with
  `TryParse` (the same in every culture). `GoTo` before the document is shown applies as soon as it is.
- `NightMode`: the colors of the pages inverted (Android: a color filter on the bitmaps; iOS: a view blended by
  difference over PDFKit), the thumbnails of the viewer too.
- `PageTapped` (`PdfPageTappedEventArgs`: the page and the point on the page as seen, the space of the signer): one tap
  outside the links, after the time of a double tap. iOS: a recognizer next to those of PDFKit.
- `ReachedEnd` and `HasReachedEnd`: once per document, when the bottom of the last page is in view (also at once for a
  document shorter than the view). iOS: the scrolling of the scroll view of PDFKit, observed while in a window.
- Printing and sharing: `PrintAsync` and `ShareAsync` of the viewer (the file shown, also the copy of a stream or a
  download), and `PdfPrinter.PrintAsync` for any file (Android: `PrintManager` with the file as it is; iOS:
  `UIPrintInteractionController`).
- Showcase: terms opened from the app package with "Accept" at the end; a paper downloaded from the web and kept in
  the cache; the position kept between two openings; a menu with night mode, fit of the whole page, zoom, signing where
  the page is touched, share and print; the signed copy opened on the signed page; disabled buttons drawn as such; new
  demo variables (`PDF_DEMO_NIGHT`, `PDF_DEMO_FIT`, `PDF_DEMO_ZOOM`, `PDF_DEMO_POSITION`; `PDF_DEMO`
  takes `terms` and `web`).

- A README with every feature, a guide and a roadmap; an icon, a banner, a social preview and screenshots of the
  showcase (`docs/assets`).
- Package: an icon and a README of its own for nuget.org; more tags. The package validation accepts the handlers, which
  derive from the native views only on Android and iOS (`CompatibilitySuppressions.xml`): `dotnet pack` failed before.
- Showcase: `PDF_DEMO_PAGE`, `PDF_DEMO_SEARCH`, `PDF_DEMO_PAGES`, `PDF_DEMO_OUTLINE` and `PDF_DEMO_SIGN=draw` open a
  feature by itself (screenshots and checks on simulators); a handwritten sample signature instead of a wave.

- `PdfDocumentReader.ReadAsync`: the number of pages, the declared language (`/Lang`, only a valid language tag: the
  strings of a protected document may come still encrypted) and the text of the first pages of a document, without
  showing it (PdfPig, every platform).

- Repository and project layout; Apache License 2.0.
- `PdfView`: a PDF document with the engine of the system. Android: pages drawn by `PdfRenderer` on a thread of their
  own, whole pages at the resolution of the screen and tiles of the zoom over them, within a memory budget; scrolling,
  fling, pinch around the fingers, animated double tap, position kept on a new width, TalkBack (page described, one page
  at a time). iOS: PDFKit, pages fitted to the width (at most `MaxPageWidth`), zoom up to `MaxZoom`.
- Password protected documents on every supported version: `PasswordProvider` asks the app; Android 15+ and 11–14 with
  the SDK extension 13 open them natively, the older versions through an unprotected copy (`PdfUnlocker`).
- `State`, `Error`, `PageCount`, `CurrentPage`, `GoToPage`, `Reload`, `DocumentLoaded`, `DocumentFailed`; options
  `PageSpacing`, `PagePadding`, `MaxPageWidth`, `MaxZoom`, `DoubleTapZoom`, `PageBackgroundColor`,
  `PageDescriptionFormat`; `UseAdvancedPdf()` registers the handler.
- FreePDF (`io7.FreePDF`, exact version 7.23.1, MIT; 7.23.1 takes the fixed cryptography packages of GHSA-jhxf-6qff-p2jg) for editing, instead of PDFsharp, which is AGPL or commercial
  from 6.5.0; FreePDF is its MIT continuation from 6.2.4, with the same API.
- The unprotected copy behind `IPdfUnlockEngine`: PdfPig (Apache 2.0) by default, FreePDF as the alternative, the
  same tests on both. `AdvancedPdfOptions` (`UseAdvancedPdf(options => ...)`): `MaxUnlockFileSize` and
  `UnlockTimeout`, past which the view fails with `PdfLoadError.TooLarge`.
- Android: every page of `PdfRenderer` is closed explicitly (Android 10 refused the next page otherwise).
- Search: `SearchAsync`, `NextSearchResult`, `PreviousSearchResult`, `ClearSearch`, `SearchResultCount`,
  `SearchResultIndex`, `SearchHighlightColor`, `CurrentSearchHighlightColor`; without regard to case and accents, the
  words of the text separated by any space. Android: the text read by PdfPig (every version, within
  `MaxTextFileSize`), the results drawn over the pages and the current one centred; iOS: PDFKit.
- Android: the drawing is clipped to the view (the layouts of MAUI do not clip their children).
- Outline: `GetOutlineAsync` gives the bookmarks (`PdfOutlineItem`: title, page, web address, children). Android:
  PdfPig; iOS: PDFKit.
- Links: a link to a page of the document moves the view there; a link to a web address raises `LinkTapped`, and the
  browser of the system opens it unless the app sets `Handled`. Android: the links read by PdfPig, hit by a single
  tap with a small margin; iOS: PDFKit (its delegate for the web addresses).
- Text selection: `SelectedText`, `ClearSelection`, `SelectionColor`. Android: a long press selects the word (with a
  haptic feedback), two handles move the ends (the point above the finger, a handle crossing the other one becomes it),
  the floating menu of the system ("Copy", "Select all" of the page, the texts of Android) copies to the clipboard; a
  touch out of it removes the selection; one page at a time. iOS: the selection of PDFKit.
- Thumbnails: `PdfThumbnail` (one page of a `PdfView`, laid out by the app: a grid, a strip, a list; in a
  `CollectionView` only the visible ones are drawn) and `PdfView.GetPageSize`. Drawn at the size of the view in pixels on
  a background thread, one at a time, and kept in a cache of the viewer (`AdvancedPdfOptions.ThumbnailCacheSize`, 8 MB);
  the shape of the page without a size asked; drawn again with a new document. Android: `PdfRenderer` in a bitmap (the
  lock of the engine shared with the pages); iOS: the thumbnails of PDFKit at the pixels of the screen.
- Showcase app (`samples/AdvancedPdf.Showcase`, .NET 10 and 11): sample documents made with FreePDF (fictional content;
  protected and owner-only variants), the picker of the system, and a viewer page using every feature.
- Signatures: `PdfSigner.SignAsync` (streams or files; a file is written through a temporary one, so it is
  never left half written, also when signing a file onto itself) with a `PdfSignRequest`: the signature as data
  (`PdfSignatureInk`: PNG/JPEG, or pen strokes drawn as vector curves scaled with the pen), the placement
  (`IPdfSignaturePlacement`: `AppendPagePlacement`, `SignatureFieldPlacement`, `AnnotationPlacement`,
  `FixedAreaPlacement`, `FallbackPlacement`, or a rule of the app over `PdfSignatureDocument`: pages, form fields,
  annotations, new pages, removal of fields and annotations), the appearance (`PdfSignatureAppearance`: texts above and
  below with the time of the signature, made smaller to fit, padding, spacing, culture), the protection of the output
  (`PdfOutputSecurity`: unchanged, removed, or owner/user passwords with `PdfPermissions`, AES-256 or AES-128), and the
  password of the owner of a protected input. Areas are given on the page as seen (crop box within the media box,
  rotation): the signature is upright on rotated and cropped pages. A document with a digital signature is refused
  unless `AllowInvalidatingDigitalSignatures` (it is written again as a whole). Any input and output stream works (read
  from its position; the output, also not seekable, receives the document only when signed).
  Failures come back as `PdfSignError` (password required, wrong, owner password required, no place, area too small,
  font missing, invalid image, unreadable).
- Fonts for the texts of the signatures: `AdvancedPdfOptions.AddFont` (read once, embedded as a subset); the library is
  the fallback font resolver of FreePDF, set by `UseAdvancedPdf`, so the resolver of the app and the system fonts keep
  working. Spaces of other widths (the narrow one before "PM" in the times of .NET) are written as plain spaces.
- `SignaturePad`: an optional pad drawn with the graphics of MAUI (pen color and width, dashed guide line with a
  cross, hint, `MinimumLength`, `IsEmpty`, `HasSignature`, `Undo`, `Clear`, `SetStrokes`, `StrokesChanged`), giving
  `ToInk()` for the signer or `ToPngAsync()` (Android, iOS).
- Showcase: a signature page (pad, place, texts, protection; `PDF_DEMO_SIGN` signs by itself on a simulator).

### Fixed

- Android and Windows: a new size (rotation) keeps the point that was in the middle of the view as it was, not as it is
  after the change.
- iOS and Mac Catalyst: `PagePadding` and `PageSpacing` are as wide on the screen as given (PDFKit scales its margins
  with the pages): pages fitted at a scale above 1 (large screens) no longer overflowed the width.
- A stream already open (`FromStream(Stream)`) can be read once: its copy is now kept as long as the source (deleted
  when the source is collected, and at the next start), so a source shown again after every viewer released it, or by
  a second viewer later, still opens; a function that opens the stream is called again when its copy was deleted.
- Downloads: a body that is not a PDF (a captive portal, an error page with status 200) or shorter than its declared
  length is refused and not kept; a kept download that the engine cannot open is deleted, so the next opening downloads
  it again; `PdfSource.ClearDownloadCache()` deletes the kept downloads (a sign out, a document changed on the server);
  a kept download has the name of the document (the name a share shows); downloads of different documents no longer
  wait for each other.
- The count of the viewers of a source and the deletion of its copy no longer race (a viewer getting the copy while
  another releases it).
- A position given before the document is shown is discarded by a new source or a document that fails, instead of
  being applied to the next document.
- Android: printing copies the file off the main thread, and stops when cancelled.
- iOS: printing returns `false` when the dialog cannot be shown (another one open) instead of never completing; a short
  document shown in a viewer already on screen raises `ReachedEnd` (the state reset before PDFKit gets the document,
  the end looked at again after the state is told); options of Android only (`PageBackgroundColor`, `DoubleTapZoom`)
  no longer reset the zoom, and a new size (rotation, keyboard) keeps the zoom of the user; a scroll view replaced by
  PDFKit is found and observed again.
- Text, search highlights, selection and links on pages whose crop box does not start at the corner of the page: PdfPig
  gives them already from the crop box, and they were moved a second time (tested at 0 and 90 degrees).
- Android before 15 without native passwords: the unprotected copy is deleted on every failure (an error of the copy
  wrapped by the task, an engine that refuses the copy); the engine and its descriptor are closed when a page cannot be
  read; the outline and the links are read from the original (with its password), not from the copy, which has none.
- iOS: the document is disposed only after the search, the outline or the thumbnail still running on it
  (`PdfDocumentLease`); the observers of the notification center follow the window, so a closed viewer is freed; the
  pages fit the width with their rotation, and the widest page is measured once per document.
- Android: closing a document no longer waits on the main thread for the reading or the drawing in progress; the
  drawing thread survives any error of a page; a first size without height builds the layout later; a thumbnail of a
  closed document is recycled.
- The font resolver of the library no longer hides the fonts of the system and of the app (it was the only resolver
  after the first signature, and failed for good when the app had drawn a text first): it is the fallback, set at start.
- A document with a digital signature is refused (`PdfSignError.DigitallySigned`) instead of silently invalidating it.
- A form whose fields are parents of each other no longer loops for ever while removing the field (depth limit, also
  for the widgets).
- Output streams that cannot seek (files of the system picker on Android, network) or already written work, and a
  failure writes nothing; an input is read from its position. I/O errors are `Failed`, not `Unreadable`.
- Values that are not numbers are refused: `FontSize`, `Padding`, `Spacing` where set; areas not finite or off the page
  are `NoPlace`. A text with braces not doubled fails when created, not when signing. The password of the owner must
  differ from the one to open the document.
- The crop box counts within the media box (a larger crop box gave a larger new page and shifted areas).
- The widget of a form field is not an annotation to place in; removing it through the document removes its field.
- `SignaturePad`: values not valid are ignored (as MAUI does) and `ToPngAsync` checks its arguments; the bytes of a
  picture are not copied again; the content of the page is no longer wrapped twice in `q`/`Q` (FreePDF does it).
- A document whose showing fails (the file removed meanwhile) is reported as unreadable instead of an exception; a file
  PdfPig cannot read is not read again for every page; a failed search clears the highlights only if it is still the
  current one; the thumbnails survive a page the engine cannot draw.
- Links: the viewer opens by itself only the schemes of `AdvancedPdfOptions.OpenLinkSchemes` (`http`, `https`, `mailto`);
  any other address of a document reaches only the app through `LinkTapped`.

### Known issues

- Android: a tap waits for the links of its page, read with the text: during the first search of a large document
  `PageTapped` may come late.
