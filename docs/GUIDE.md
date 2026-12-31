# Plugin.Maui.AdvancedPdf: guide

How to install the library and use every feature, with examples. For an overview of the features, the platform support
and the roadmap, see the [README](../README.md).

## Contents

1. [Getting started](#1-getting-started)
   - [Requirements](#requirements)
   - [Installation](#installation)
   - [Registering the library](#registering-the-library)
   - [Showing a document](#showing-a-document)
   - [Following the state of the viewer](#following-the-state-of-the-viewer)
2. [The viewer](#2-the-viewer)
   - [Properties](#properties)
   - [Read-only properties](#read-only-properties)
   - [Methods](#methods)
   - [Events](#events)
3. [Document sources](#3-document-sources)
   - [Files, bytes and streams](#files-bytes-and-streams)
   - [Files of the app package](#files-of-the-app-package)
   - [Web addresses and the offline cache](#web-addresses-and-the-offline-cache)
   - [How the copies are managed](#how-the-copies-are-managed)
4. [Password-protected documents](#4-password-protected-documents)
5. [Zoom](#5-zoom)
   - [Zoom modes](#zoom-modes)
   - [Zooming from code](#zooming-from-code)
6. [Page layout](#6-page-layout)
   - [Direction of the pages](#direction-of-the-pages)
   - [Two pages side by side](#two-pages-side-by-side)
   - [Moving from page to page](#moving-from-page-to-page)
   - [Platform notes](#platform-notes)
7. [Reading position](#7-reading-position)
8. [Night mode](#8-night-mode)
9. [Taps and the end of the document](#9-taps-and-the-end-of-the-document)
   - [Taps in page coordinates](#taps-in-page-coordinates)
   - [Reaching the end of the document](#reaching-the-end-of-the-document)
10. [Printing and sharing](#10-printing-and-sharing)
11. [Search](#11-search)
12. [Text selection](#12-text-selection)
13. [Outline](#13-outline)
14. [Links](#14-links)
15. [Thumbnails](#15-thumbnails)
16. [Annotations](#16-annotations)
    - [Showing and changing them](#showing-and-changing-them)
    - [Tools](#tools)
    - [Style of the new annotations](#style-of-the-new-annotations)
    - [Notes and texts](#notes-and-texts)
    - [Annotations from code](#annotations-from-code)
    - [Saving](#saving)
    - [Files without a viewer](#files-without-a-viewer)
    - [Annotations: platform notes](#annotations-platform-notes)
17. [Editing documents](#17-editing-documents)
    - [Pages](#pages)
    - [Merging and splitting](#merging-and-splitting)
    - [Passwords and metadata](#passwords-and-metadata)
    - [Reading the details of a document](#reading-the-details-of-a-document)
18. [Forms](#18-forms)
    - [Reading and filling a form](#reading-and-filling-a-form)
    - [Filling by touch](#filling-by-touch)
    - [Flattening](#flattening)
    - [Forms: notes](#forms-notes)
19. [Signatures](#19-signatures)
    - [Signing a document](#signing-a-document)
    - [Placement rules](#placement-rules)
    - [A placement rule of your own](#a-placement-rule-of-your-own)
    - [Appearance](#appearance)
    - [Output security](#output-security)
    - [Errors](#errors)
20. [Placing the signature by hand](#20-placing-the-signature-by-hand)
21. [Signing every signature field](#21-signing-every-signature-field)
22. [Initials on every page](#22-initials-on-every-page)
23. [Signature records](#23-signature-records)
    - [Recording the signer](#recording-the-signer)
    - [Listing the signatures](#listing-the-signatures)
    - [Removing signatures](#removing-signatures)
24. [Signing again](#24-signing-again)
25. [Saving a signature for later](#25-saving-a-signature-for-later)
26. [Protecting a handwritten signature](#26-protecting-a-handwritten-signature)
    - [How a signature is written](#how-a-signature-is-written)
    - [Can a signature be removed?](#can-a-signature-be-removed)
    - [Can a document be signed again?](#can-a-document-be-signed-again)
    - [Can a signature be extracted and reused?](#can-a-signature-be-extracted-and-reused)
    - [Seal and protection](#seal-and-protection)
27. [Signature pad](#27-signature-pad)
28. [Reading a document without showing it](#28-reading-a-document-without-showing-it)
29. [Options](#29-options)

## 1. Getting started

### Requirements

- .NET 10 (LTS) or .NET 11 with the MAUI workload.
- Android 7.0 (API 24) or later.
- iOS 15 or later.
- Mac Catalyst 15 or later.
- Windows 10 1809 or later (preview).

### Installation

```sh
dotnet add package Plugin.Maui.AdvancedPdf --prerelease
```

`--prerelease` is needed while the library is in preview (`1.0.0-preview.3`). To work on the library itself, clone the
repository next to your app and reference the project instead:

```xml
<ProjectReference Include="..\Plugin.Maui.AdvancedPdf\src\Plugin.Maui.AdvancedPdf\Plugin.Maui.AdvancedPdf.csproj" />
```

### Registering the library

```csharp
// MauiProgram.cs
builder
    .UseMauiApp<App>()
    .UseAdvancedPdf();
```

`UseAdvancedPdf` also takes the [options](#29-options) of the library.

### Showing a document

```xml
<ContentPage xmlns:pdf="clr-namespace:Plugin.Maui.AdvancedPdf;assembly=Plugin.Maui.AdvancedPdf">
    <pdf:PdfView x:Name="Viewer" MaxPageWidth="900" PagePadding="12" PageSpacing="10" />
</ContentPage>
```

```csharp
Viewer.PasswordProvider = request => ShowMyPasswordDialogAsync(request.DocumentName, request.IsRetry);
Viewer.Source = PdfSource.FromFile(path);
```

That's all. The view shows no texts of its own: bind your UI to `State`, `Error`, `PageCount` and `CurrentPage`.

### Following the state of the viewer

```csharp
Viewer.PropertyChanged += (_, e) =>
{
    if (e.PropertyName == nameof(PdfView.State))
    {
        Spinner.IsVisible = Viewer.State == PdfViewState.Loading;
        ErrorLabel.Text = Viewer.State == PdfViewState.Failed ? Viewer.Error switch
        {
            PdfLoadError.FileNotFound => "The file is no longer on the device.",
            PdfLoadError.TooLarge => "The file is too large to be unlocked on this device.",
            PdfLoadError.SourceUnavailable => "The document could not be downloaded.",
            _ => "The file is damaged, or it is not a PDF.",
        } : "";
    }
};
```

`State` is one of `Empty`, `Loading`, `PasswordRequired`, `Loaded` and `Failed`.

## 2. The viewer

### Properties

| Property | Default | Description |
| --- | --- | --- |
| `Source` | `null` | The document: see [document sources](#3-document-sources) |
| `PasswordProvider` | `null` | `Func<PdfPasswordRequest, Task<string?>>`: return `null` to cancel |
| `MaxPageWidth` | ∞ | Pages fit the width up to this size (tablets) |
| `MaxZoom` | 5 | The largest zoom |
| `DoubleTapZoom` | 2.5 | The zoom of a double tap |
| `PageSpacing` | 12 | Space between pages |
| `PagePadding` | 12 | Space around the pages |
| `PageBackgroundColor` | white | Shown while a page is drawn |
| `ZoomMode` | `FitWidth` | `FitPage` shows every page whole |
| `PageLayout` | `Vertical` | `Horizontal` lays out the pages one beside the other: see [page layout](#6-page-layout) |
| `PageSpread` | `Single` | `TwoPages` or `Book` shows two pages side by side |
| `PageMode` | `Continuous` | `Snap`, `SinglePage` or `SinglePageNoSwipe`: one page at a time |
| `NightMode` | `false` | Inverts the colors of the pages and of the thumbnails |
| `PageDescriptionFormat` | `"Page {0} of {1}"` | What TalkBack says of the page: translate it |
| `SearchHighlightColor` | amber | Color of the search results |
| `CurrentSearchHighlightColor` | orange | Color of the current search result |
| `SelectionColor` | blue | Color of the selected text |
| `AnnotationMode` | `None` | `View` shows the annotations, `Edit` lets the user change them: see [annotations](#16-annotations) |
| `AnnotationTool` | `None` | What a finger does in `Edit` |
| `SelectedAnnotation` | `null` | The annotation selected in `Edit` |

### Read-only properties

All of them are bindable.

| Property | Description |
| --- | --- |
| `State` | `Empty`, `Loading`, `PasswordRequired`, `Loaded` or `Failed` |
| `Error` | Why the document could not be shown (`PdfLoadError`) |
| `PageCount` | The number of pages |
| `CurrentPage` | The page in view |
| `Zoom` | The current zoom (1 = fitted) |
| `HasReachedEnd` | The end of the last page was seen |
| `SelectedText` | The selected text |
| `SearchResultCount` | The number of search results |
| `SearchResultIndex` | The current search result |

### Methods

| Method | Description |
| --- | --- |
| `GoToPage(page, animated)` | Shows a page at the top of the view |
| `ZoomTo(zoom, animated)` | Zooms around the middle of the view (1 = fitted) |
| `GetPosition()` | Gives the reading position |
| `GoTo(position, animated)` | Restores a reading position |
| `SearchAsync(text)` | Searches the document and highlights the results |
| `NextSearchResult()` | Moves to the next result |
| `PreviousSearchResult()` | Moves to the previous result |
| `ClearSearch()` | Removes the results |
| `GetOutlineAsync()` | Gives the bookmarks of the document |
| `ClearSelection()` | Removes the text selection |
| `GetPageSize(page)` | Gives the size of a page, before anything is drawn |
| `ViewToPage(point)` | Converts a point of the view to a page and a point on it |
| `PageToView(page, point)` | Converts a point of a page to a point of the view |
| `PrintAsync()` | Opens the system print dialog |
| `ShareAsync()` | Opens the share sheet |
| `Reload()` | Opens the document again, e.g. to ask the password again |
| `AnnotateSelection(kind)` | Marks the selected text |
| `EditAnnotationTextAsync(annotation)` | Asks another text for an annotation |
| `SaveAnnotationsAsync(path)` | Writes the document with its annotations |

### Events

| Event | Description |
| --- | --- |
| `DocumentLoaded` | The document is shown |
| `DocumentFailed` | The document cannot be shown |
| `PageTapped` | One tap outside the links: page and point in page coordinates |
| `ReachedEnd` | The end of the last page was seen (once per document) |
| `LinkTapped` | A web link: set `Handled` to open it yourself |
| `AnnotationTapped` | An annotation was touched: set `Handled` to do something of your own |

## 3. Document sources

### Files, bytes and streams

```csharp
Viewer.Source = PdfSource.FromFile(path);
Viewer.Source = PdfSource.FromBytes(bytes, "invoice.pdf");
Viewer.Source = PdfSource.FromStream(ct => api.DownloadAsync(id, ct), "contract.pdf");
```

- `FromStream(Func<…>)` opens a new stream each time a copy is needed.
- `FromStream(Stream)` reads its stream once, so that copy is kept as long as the source.

### Files of the app package

```csharp
Viewer.Source = PdfSource.FromAppPackage("guide.pdf");   // a MauiAsset: Resources/Raw/guide.pdf
```

### Web addresses and the offline cache

```csharp
Viewer.Source = PdfSource.FromUri(new Uri("https://example.com/terms.pdf"),
                                  headers: new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" },
                                  cache: true);          // kept: the next time it opens offline
```

- A download that fails sets `Error` to `PdfLoadError.SourceUnavailable`.
- A response that is not a PDF (for example a Wi-Fi login page) or that is cut short is never kept.
- Kept downloads are reused without asking the server again.
- `PdfSource.ClearDownloadCache()` deletes the kept downloads, for example at sign-out.
- `cache: false` downloads the document every time.

### How the copies are managed

The system engines read files, so a document that is not a file is copied into the app's private cache.

- A reload uses the copy.
- The copy is deleted when no viewer shows it.
- Copies left behind by an app that was killed are deleted at the next start.

## 4. Password-protected documents

```csharp
Viewer.PasswordProvider = async request =>
{
    if (request.Attempt > 3)
        return null;                                    // null cancels: State becomes PasswordRequired

    return await ShowMyPasswordDialogAsync(request.DocumentName, request.IsRetry);
};
```

- `PdfPasswordRequest` gives the document name, the attempt number and whether it is a retry.
- The empty password is tried first, so documents protected only by an owner password open without asking.
- Android 15+, and Android 11–14 with the SDK extension, use the native password support.
- Older Android versions use a decrypted temporary copy, deleted on close, on failure and at the next start.
- The password is never stored or logged.
- `MaxUnlockFileSize` and `UnlockTimeout` ([options](#29-options)) guard against hostile files: beyond them the load
  fails with `PdfLoadError.TooLarge`.

## 5. Zoom

### Zoom modes

```csharp
Viewer.ZoomMode = PdfZoomMode.FitPage;     // whole pages; FitWidth by default
```

- `FitWidth` fits the pages to the width, up to `MaxPageWidth`.
- `FitPage` sizes the pages so that the tallest one fits the height of the view.
- Zoom 1 always means "fitted" by the current mode, and a double tap returns to it.

### Zooming from code

```csharp
Viewer.ZoomTo(2, animated: true);          // 1 = fitted, up to MaxZoom
```

## 6. Page layout

```xml
<pdf:PdfView x:Name="Viewer" PageLayout="Horizontal" PageSpread="Book" PageMode="SinglePage" />
```

### Direction of the pages

`PageLayout` sets the direction of the pages:

- `Vertical` (default): one under the other, scrolled up and down.
- `Horizontal`: one beside the other, from left to right, scrolled sideways.

`ZoomMode` keeps its meaning in both directions. With `FitWidth` the widest page fills the width of the view, so in a
document with landscape pages the portrait ones look smaller; `FitPage` shows every page whole.

### Two pages side by side

`PageSpread` shows the pages in pairs, which fit the view together:

- `Single` (default): one page at a time.
- `TwoPages`: 1-2, 3-4, 5-6; a last page on its own stays on the left.
- `Book`: as a printed book, the cover on its own on the right, then 2-3, 4-5, so the even pages are on the left.

Pairs work with every other feature: search, selection, links, taps, positions (see the [platform notes](#platform-notes)
for the horizontal direction on iOS and Mac Catalyst).

### Moving from page to page

`PageMode` sets how the view moves from page to page (a pair of pages with `PageSpread`):

| Mode | On screen | Swipe at zoom 1 | Zoomed in |
| --- | --- | --- | --- |
| `Continuous` (default) | All the pages, one after the other | Scrolls freely | Moves freely |
| `Snap` | One page at a time, whole | Turns the page | Moves freely, also to the pages around |
| `SinglePage` | Only the current page | Turns the page at its edge | Moves only within the page |
| `SinglePageNoSwipe` | Only the current page | Does nothing | Moves only within the page |

- `Snap` shows every page whole, as with `ZoomMode = FitPage`.
- With only the current page shown, `ZoomMode` is kept: `FitWidth` makes every page fill the width on its own (a page
  taller than the view scrolls within it), `FitPage` shows it whole.
- With swipes, a fast swipe turns the page; a slow one turns it past a tenth of the view, otherwise it goes back. In
  `SinglePage`, a page longer than the view (or zoomed in) is scrolled first: a fast swipe at its end turns to the
  start of the next one, at its start to the end of the previous one.
- In every mode the thumbnails (`GoToPage`), the outline, the links and the search change the page; with only the
  current page shown, the new page appears at once.
- `SinglePageNoSwipe` suits forms, contracts and guided presentations: only the app turns the pages, for example with
  buttons of its own:

```csharp
Viewer.PageMode = PdfPageMode.SinglePageNoSwipe;
NextButton.Clicked += (_, _) => Viewer.GoToPage(Viewer.CurrentPage + 1);
```

### Platform notes

- **iOS and Mac Catalyst**: PDFKit lays out the pairs only one under the other. With `PageLayout = Horizontal` and
  `TwoPages` or `Book`, the pairs are shown one under the other, and turning the pages goes up and down. With only the
  current page shown, PDFKit shows it in its single page mode.
- **Windows (preview)**: turning the pages settles when the scrolling stops. Each notch of the wheel turns one page (in
  the modes with swipes), and in `Continuous` the wheel scrolls the horizontal pages sideways. Not tested on devices yet.
- **TalkBack** moves one page, or one pair, at a time.

## 7. Reading position

```csharp
// Save where the user is
protected override void OnDisappearing() =>
    Preferences.Set(key, Viewer.GetPosition()?.ToString());

// Reopen there
Viewer.Source = source;
if (PdfViewPosition.TryParse(Preferences.Get(key, null), out var position))
    Viewer.GoTo(position);                 // applied as soon as the document is shown
```

- A `PdfViewPosition` holds the page at the top of the view, the point of that page at the top-left corner (in points)
  and the zoom.
- It is independent of the screen size and orientation.
- `ToString()` gives a short string that is the same in every culture (`pdfpos1;3;0;120.5;1.5`).
- The viewer also keeps the reading position by itself when its width changes (rotation, split screen).

## 8. Night mode

```csharp
Viewer.NightMode = true;
```

- The colors of the pages are inverted, pictures included.
- The thumbnails linked to the viewer are inverted too.
- The background around the pages stays the app's.

## 9. Taps and the end of the document

### Taps in page coordinates

```csharp
// Sign where the user taps: the point is in page coordinates, the same as the signer's
Viewer.PageTapped += async (_, e) =>
{
    var area = new Rect(e.Position.X - 100, e.Position.Y - 50, 200, 100);
    await PdfSigner.SignAsync(new PdfSignRequest(ink, new FixedAreaPlacement(e.Page, area)), input, output);
};
```

- `e.Position` is in points from the top-left corner of the page as seen, after crop box and rotation.
- That is the space of `PdfSignatureTarget`, so no conversion is needed.
- `Viewer.GetPageSize(e.Page)` helps to keep the area inside the page.
- Taps on links follow the link and do not raise `PageTapped`.

### Reaching the end of the document

```csharp
// "Accept" only after the document was read to the end
Viewer.ReachedEnd += (_, _) => AcceptButton.IsEnabled = true;   // or bind to HasReachedEnd
```

`ReachedEnd` fires once per document, also at once when the whole document fits in the view.

## 10. Printing and sharing

```csharp
await Viewer.PrintAsync();                         // system print dialog
await Viewer.ShareAsync();                         // share sheet: mail, messages, files, other apps
await PdfPrinter.PrintAsync(signedPath, "Signed contract");   // any file, without showing it
```

- The system prints the file itself.
- A password-protected document prints only where the system can open it: on iOS, and on Android 15 and later.
- On Windows (preview) `PrintAsync` opens the document in the system PDF app, from which the user prints.

## 11. Search

```csharp
int count = await Viewer.SearchAsync("feeder");    // highlights every result, centers the first one
Viewer.NextSearchResult();                         // SearchResultIndex / SearchResultCount: "2 of 7"
Viewer.PreviousSearchResult();
Viewer.ClearSearch();
```

- The search ignores case and accents.
- It finds words across line breaks.
- The current result is centered and highlighted with `CurrentSearchHighlightColor`.

On Android the text is read with PdfPig, on every version. When PdfPig cannot read a file (larger than
`MaxTextFileSize`, or malformed), Android 15 and later search with the system engine instead:

- the search ignores case, but not accents;
- web links work;
- links to other pages work only when written as `GoTo` actions (the system engine skips the `/Dest` links);
- text selection and the outline are not available.

Before Android 15 such files have no text.

## 12. Text selection

```csharp
string text = Viewer.SelectedText;
Viewer.ClearSelection();
```

- Android: a long press selects a word, two handles adjust the range, and the system menu offers Copy and Select all.
- iOS and Mac Catalyst: the PDFKit selection.
- Windows (preview): not available yet.

## 13. Outline

```csharp
IReadOnlyList<PdfOutlineItem> outline = await Viewer.GetOutlineAsync();
```

Each `PdfOutlineItem` has a title, a page, a web address and its children.

## 14. Links

```csharp
Viewer.LinkTapped += async (_, e) =>               // web links only; page links just move the view
{
    e.Handled = true;                              // the app decides
    if (await DisplayAlertAsync("Open the link?", e.Uri.ToString(), "Open", "Cancel"))
        await Launcher.Default.OpenAsync(e.Uri);
};
```

- Links to other pages move the view.
- Web links raise `LinkTapped`.
- Without `Handled`, only `http`, `https` and `mailto` links are opened (`OpenLinkSchemes` in the
  [options](#29-options)).

## 15. Thumbnails

```xml
<CollectionView ItemsSource="{Binding Pages}" HeightRequest="150">
    <CollectionView.ItemsLayout>
        <LinearItemsLayout Orientation="Horizontal" ItemSpacing="4" />
    </CollectionView.ItemsLayout>
    <CollectionView.ItemTemplate>
        <DataTemplate>
            <pdf:PdfThumbnail Viewer="{x:Reference Viewer}" Page="{Binding Number}" HeightRequest="104" />
        </DataTemplate>
    </CollectionView.ItemTemplate>
</CollectionView>
```

- One `PdfThumbnail` shows one page, so you choose the layout: a strip, a grid or a list.
- In a `CollectionView` only the visible thumbnails are drawn.
- Thumbnails are kept in a cache shared with the viewer (`ThumbnailCacheSize` in the [options](#29-options)).
- `Viewer.GetPageSize(page)` gives the page shape for your layout before anything is drawn.

## 16. Annotations

Highlights, underlines, strikeouts, wavy underlines, drawings by hand, sticky notes, texts on the page, rectangles,
ellipses, lines and arrows. They are standard PDF annotations: the ones already in a document are read, and the ones you
save are shown and changed by the other PDF readers.

### Showing and changing them

```xml
<pdf:PdfView x:Name="Viewer" AnnotationMode="Edit" AnnotationTool="Highlight" AnnotationAuthor="Anna" />
```

| `AnnotationMode` | What happens |
| --- | --- |
| `None` (default) | The library does nothing with the annotations; the engine draws what it draws by itself (PDFKit does, Android does not) |
| `View` | The annotations are shown. A touch on one raises `AnnotationTapped` |
| `Edit` | The user also selects, moves, resizes and removes them, and makes new ones with a tool |

The library has no toolbar of its own: bind `AnnotationTool` and the style to the buttons of your app.

```csharp
Viewer.AnnotationTool = PdfAnnotationTool.Ink;
UndoButton.IsEnabled = Viewer.Annotations.CanUndo;    // it raises PropertyChanged
Viewer.Annotations.Undo();
```

### Tools

| `AnnotationTool` | What a finger does |
| --- | --- |
| `None` | Scrolls the pages. A tap selects an annotation (`SelectedAnnotation`): drag it to move it, drag its corner (or the ends of a line) to resize it |
| `Highlight`, `Underline`, `StrikeOut`, `Squiggly` | Marks the words from where it starts to where it leaves |
| `Ink` | Draws, for as long as the finger stays down. Strokes made one right after the other are one drawing |
| `Note`, `FreeText` | Puts a note or a text where it taps, after asking its text; for a text, dragging gives the width |
| `Rectangle`, `Ellipse`, `Line`, `Arrow` | Draws the shape from where it starts to where it leaves |
| `Eraser` | Removes the annotations it touches, whole |

With a tool, two fingers scroll and zoom the pages, or turn them one page at a time. Without a tool the user can also select a text as usual, and the app
marks it:

```csharp
Viewer.AnnotateSelection(PdfAnnotationKind.Highlight);
```

### Style of the new annotations

| Property | Default | Description |
| --- | --- | --- |
| `AnnotationColor` | `null` | The color; `null` for the one of each kind (yellow highlighter, red shapes, …) |
| `AnnotationFillColor` | `null` | The inside of rectangles, ellipses and texts; `null` for none |
| `AnnotationThickness` | 2 | The width of the lines, in points |
| `AnnotationOpacity` | 1 | From 0 to 1 |
| `AnnotationFontSize` | 16 | The size of the texts on the page, in points |
| `AnnotationAuthor` | `null` | Who writes them, saved in the file only when given |

The style of an existing annotation changes with `Update`:

```csharp
if (Viewer.SelectedAnnotation is { } selected)
{
    Viewer.Annotations.Update(selected with { Color = Colors.Green, Thickness = 4 });
}
```

### Notes and texts

The library shows no dialogs: `AnnotationTextProvider` asks your app for the text, for a new note or text and to change
one (a tap on the one already selected).

```csharp
Viewer.AnnotationTextProvider = async request =>
    await DisplayPromptAsync(request.Kind == PdfAnnotationKind.Note ? "Note" : "Text", null, initialValue: request.Text);
```

Return `null` to cancel. `EditAnnotationTextAsync(annotation)` asks the text from code; for the kinds that show no text it
is their comment. To read a note, handle `AnnotationTapped` and show `e.Annotation.Text`.

### Annotations from code

`Viewer.Annotations` holds the annotations of the document, with `Add`, `AddRange`, `Update`, `Remove`, `Clear`, `Undo`,
`Redo`, `OnPage(page)`, `Find(id)`, `HasChanges`, and the collection events. An annotation is an immutable record: change
a copy (`with`, `MovedBy`, `ResizedTo`) and give it to `Update`. Coordinates are points on the page as seen, from the top
left corner, the same as `PageTapped`.

```csharp
using Plugin.Maui.AdvancedPdf.Annotations;

Viewer.Annotations.Add(PdfAnnotation.Rectangle(1, new Rect(72, 100, 200, 60)) with { Color = Colors.Red, Thickness = 3 });
Viewer.Annotations.Add(PdfAnnotation.Note(1, new Point(300, 100), "To check"));
```

The annotations of the file are read in the background after the document is shown, and appear in the collection then. An
annotation with `IsLocked` is shown, but the user does not change it.

### Saving

Changes stay in memory until you save them. Opening another document drops them, so check `HasChanges` first.

```csharp
PdfAnnotationSaveResult result = await Viewer.SaveAnnotationsAsync(path);    // the file shown, or another one
if (!result.Succeeded)
{
    // result.Error: OwnerPasswordRequired, DigitallySigned, FileChanged, …
}
```

- Only the annotations that changed are written, and of an existing one only what changed. Everything else in the
  document stays as it was, including the annotations of other kinds (links, form fields, stamps); only its modification
  date is updated.
- An annotation of another app can have more than the library draws (a mark at an angle, dashes, a line from a text to
  what it speaks of). Changing how it looks redraws it the simple way; changing its comment does not.
- Removing an annotation also removes the replies to it, and nothing of them stays in the file. If you undo, even after
  saving, the next save puts both back where they were.
- `HasChanges` becomes `false` after every save, also to another file or a stream: the file shown is then still the old one.
  An app that shares a copy has to remember by itself that the file shown was not saved.
- A file is replaced only when everything was written. There is also an overload for a `Stream`.
- A password-protected document stays protected. Changing it needs the **owner** password: give it in
  `PdfAnnotationSaveOptions.Password`, otherwise the result is `OwnerPasswordRequired`.
- A document with a digital signature is refused (`DigitallySigned`) unless you set
  `AllowInvalidatingDigitalSignatures`, because any change makes that signature invalid.
- `FileChanged` means that something else changed the annotations, or the pages, of the file after it was opened: open it
  again.
- Texts on the page use Helvetica, which has only the Latin letters. For the others, register a font with
  [`AddFont`](#29-options): the first one is embedded, only the letters used. Without it `result.LacksFont` is `true`, and
  other readers may not show those letters.
- `PrintAsync` and `ShareAsync` use the file: save first to print or share the changes.

### Files without a viewer

```csharp
IReadOnlyList<PdfAnnotation> notes = await PdfAnnotationFile.ReadAsync(path);
await PdfAnnotationFile.AddAsync(input, output, [PdfAnnotation.Note(1, new Point(40, 40), "Approved")]);
await PdfAnnotationFile.RemoveAsync(input, output, annotation => annotation.Author == "Anna");
```

### Annotations: platform notes

- The annotations of files larger than `MaxTextFileSize` ([options](#29-options)) are not read, on any platform; new ones
  can still be added and saved.
- At most 2,000 annotations a page and 10,000 a document are read, with up to 200,000 points of drawing a page and
  1,000,000 a document, so that a file made to do harm cannot fill the memory. The others stay in the file.
- Up to 200 changes can be undone, fewer when they hold very long drawings (2,000,000 points in all).
- iOS and Mac Catalyst: the highlighter is drawn by PDFKit, the other kinds by the library. PDFKit does not let the
  annotations of a protected document change without the owner password: the library draws yours over the pages, where the
  highlighter is translucent. On a page that also has form fields or stamps, an annotation of the file you changed is
  seen as it was, too, until you save and open the document again.
- Windows (preview, not tested on devices): there is no text selection, so `AnnotateSelection` does nothing, while the
  tools that mark the text work. The highlighter is translucent instead of darkening the page. With a tool, touch does
  not scroll the pages: use the wheel, or `AnnotationTool = None`.

## 17. Editing documents

`PdfEditor` turns, deletes, moves and inserts pages, merges documents, changes the passwords and the data of a document,
and fills its form ([next chapter](#18-forms)). It works on files and streams, on every platform, without a viewer.

```csharp
using Plugin.Maui.AdvancedPdf.Editing;

var edit = new PdfEdit()
    .RotatePages(90, 2, 3)
    .DeletePages(5)
    .MovePage(4, to: 1);

PdfEditResult result = await PdfEditor.ApplyAsync(edit, input, output);
if (!result.Succeeded)
{
    // result.Error: OwnerPasswordRequired, DigitallySigned, PageNotFound, FieldNotFound, …
}
```

A `PdfEdit` is a list of changes. They are applied in order, each one to the document as the ones before left it, and the
document is written once. If one of them cannot be done, nothing is written. The output can be the input: a file is
replaced only when everything was written.

To show the changes in a viewer, call `Reload()`. `GetPosition()` and `GoTo(position)` keep the reader where they were:

```csharp
PdfViewPosition? position = Viewer.GetPosition();
Viewer.Reload();
if (position is { } last)
{
    Viewer.GoTo(last);
}
```

### Pages

| Method | What it does |
| --- | --- |
| `RotatePages(degrees, pages)`, `RotateAllPages(degrees)` | Turns pages clockwise from how they are now, by a multiple of 90 |
| `DeletePages(pages)` | Deletes pages, with their annotations and fields, and what leads to them (outline, links). Nothing of them stays in the file |
| `MovePage(page, to)` | Moves one page |
| `ArrangePages(order)` | Puts all the pages in a new order, e.g. the one of a list the user reordered: `[3, 1, 2]` |
| `InsertBlankPage(at, size)` | Inserts an empty page, as large as the one before it unless you give a size |
| `InsertPages(at, source)`, `AppendPages(source)` | Inserts pages of another document, with their annotations, fields, links and outline |

Pages are numbered from 1. A source is a path, or a `PdfPageSource` when you need only some pages, a password or a title in
the outline:

```csharp
edit.AppendPages("annex.pdf");
edit.InsertPages(2, new PdfPageSource("scan.pdf") { Pages = [3, 1], Password = "owner", OutlineTitle = "Scan" });
```

### Merging and splitting

```csharp
await PdfEditor.MergeAsync(["first.pdf", "second.pdf"], "merged.pdf");
await PdfEditor.MergeAsync([new PdfPageSource("book.pdf") { Pages = [4, 5, 6] }], "chapter.pdf");    // some pages of one
```

`MergeAsync` makes a new document. It takes the title and the other data of the first one, and it has no protection unless
you ask for it with an edit. It does not take what belongs to a document as a whole: attached files, page numbers of its
own (i, ii, iii) and the structure for screen readers. To keep them, append the others to the first document with
`AppendPages`.

Hidden layers stay hidden in the new document. Pages taken from a document do not bring the images of the others.

When two documents have fields with the same name, the added ones are renamed: `result.RenamedFields` lists them.

### Passwords and metadata

```csharp
var edit = new PdfEdit()
    .SetSecurity(PdfOutputSecurity.Protect("owner", PdfPermissions.Print, "user"))    // or PdfOutputSecurity.Unprotected
    .SetMetadata(new PdfDocumentMetadata { Title = "Contract", Author = "Anna" });
```

In the metadata, `null` leaves a value as it is and an empty text removes it. Without `SetSecurity` a protected document
stays protected, with the same passwords. Changing it needs the **owner** password, in `PdfEditOptions.Password`.

A document with a digital signature is refused (`DigitallySigned`) unless you set `AllowInvalidatingDigitalSignatures`,
because any change makes that signature invalid.

### Reading the details of a document

```csharp
PdfDocumentDetails details = await PdfEditor.ReadAsync(path, password);
```

It gives the size of the pages (`PageSizes`), the `Metadata`, the protection (`IsProtected`, `CanEdit`, `Permissions`),
`IsDigitallySigned`, and the `Fields` of the form.

## 18. Forms

### Reading and filling a form

```csharp
PdfDocumentDetails details = await PdfEditor.ReadAsync(path);
foreach (PdfFormFieldInfo field in details.Fields)
{
    Console.WriteLine($"{field.Name} ({field.Kind}): {field.Value}");
}

var edit = new PdfEdit()
    .FillField("name", "Anna Rossi")
    .FillField("newsletter", true)        // a check box
    .FillField("country", "Italy")        // one of the options of the field
    .FillField("notes", null);            // cleared
PdfEditResult result = await PdfEditor.ApplyAsync(edit, path, path);
```

`FillFields` takes a dictionary, e.g. the data your app already has. Each `PdfFormFieldInfo` tells the kind, the
description, the options, whether the field is required or read only, the longest text, and its places on the pages.

A value the field cannot have (not one of its options, too long) is refused with `InvalidValue`, and
`result.FieldName` tells which field.

### Filling by touch

The library has no form dialogs of its own. `PageTapped` and `FieldAt` tell which field the user touched, and your app
asks the value its own way:

```csharp
Viewer.PageTapped += async (_, e) =>
{
    if (details.FieldAt(e.Page, e.Position) is not { Field: { IsReadOnly: false } field, Place: { } place })
    {
        return;
    }

    var edit = new PdfEdit();
    switch (field.Kind)
    {
        case PdfFormFieldKind.CheckBox:
            edit.FillField(field.Name, !field.IsChecked);
            break;
        case PdfFormFieldKind.RadioButtons:
            edit.FillField(field.Name, place.Option);        // the button touched
            break;
        case PdfFormFieldKind.Text:
            string? text = await DisplayPromptAsync(field.Description ?? field.Name, null, initialValue: field.Value);
            if (text == null)
            {
                return;
            }

            edit.FillField(field.Name, text);
            break;
        default:
            return;
    }

    await PdfEditor.ApplyAsync(edit, path, path);
    details = await PdfEditor.ReadAsync(path);
    Viewer.Reload();        // see "Editing documents" to keep the position
};
```

The "Fill a form" page of the showcase does this for every kind of field.

### Flattening

```csharp
await PdfEditor.ApplyAsync(new PdfEdit().FlattenForm(), path, path);
```

Every field is drawn on its page as it looks and stops being a field, so its value can no longer be changed. Empty
signature fields go too.

### Forms: notes

- The scripts of a form do not run. Fill the computed fields (totals, dates) too, with `AllowReadOnlyFields` when they are
  read only.
- `FillField` gives one value to a list that allows more.
- A value is written with the font of its field, or with Helvetica when that one cannot be used. Letters outside the Latin
  alphabet need a font registered with [`AddFont`](#29-options). Without one, the value is saved but not drawn:
  `result.LacksAppearance` is `true`, some readers show it and others do not, and `FlattenForm` fails with `FontMissing`.
- XFA forms (made with Adobe LiveCycle) are not supported; the ones that also have standard fields are filled through
  those.

## 19. Signatures

### Signing a document

```csharp
using Plugin.Maui.AdvancedPdf.Signing;

// MauiProgram.cs: the font of the signature texts (the library embeds none)
builder.UseAdvancedPdf(o => o.AddFont("OpenSans", () => FileSystem.OpenAppPackageFileAsync("Fonts/OpenSans-Regular.ttf")));

// The signature field if there is one, otherwise a new page at the end
var request = new PdfSignRequest(Pad.ToInk()!, new FallbackPlacement(new SignatureFieldPlacement(), new AppendPagePlacement()))
{
    Appearance = new()
    {
        Label = new("Signature:"),
        Caption = new("Signed on {0:d} at {0:t}") { FontSize = 9 },
    },
    Security = PdfOutputSecurity.Protect(ownerPassword, PdfPermissions.Print | PdfPermissions.PrintHighQuality),
};

PdfSignResult result = await PdfSigner.SignAsync(request, inputPath, outputPath);
```

- The signature (`PdfSignatureInk`) is pen strokes, drawn as vector curves, or a PNG/JPEG with transparency.
- `SignAsync` takes files or streams, including streams that cannot seek.
- A file is never left half-written, even when signing a file onto itself.
- Coordinates are on the page as you see it, so signatures stay upright on rotated and cropped pages.

### Placement rules

| Placement | Where the signature goes |
| --- | --- |
| `AppendPagePlacement` | A new page at the end, with configurable size, area, alignment and margins |
| `SignatureFieldPlacement` | An empty signature field, by name or the first free one |
| `AnnotationPlacement` | The rectangle of an annotation chosen by a predicate, by `/NM` name or by contents |
| `FixedAreaPlacement` | A page and a rectangle you give |
| `AllSignatureFieldsPlacement` | Every empty signature field, in one pass: see [every signature field](#21-signing-every-signature-field) |
| `EveryPagePlacement` | The same corner of every page: see [initials](#22-initials-on-every-page) |
| `ExistingSignaturesPlacement` | In place of earlier signatures: see [signing again](#24-signing-again) |
| `FallbackPlacement` | The first of several rules that finds a place |

### A placement rule of your own

```csharp
sealed class BottomRightOfFirstPage : IPdfSignaturePlacement
{
    public PdfSignatureTarget? Place(PdfSignatureDocument document)
    {
        Size page = document.GetPageSize(1);   // the page as seen: crop box and rotation applied
        return new PdfSignatureTarget(1, new Rect(page.Width - 240, page.Height - 130, 200, 100));
    }
}
```

- `PdfSignatureDocument` exposes the pages, the form fields and the annotations, and can add pages.
- No PDF types are exposed.
- A rule that returns several areas implements `IPdfMultiSignaturePlacement`.

### Appearance

`PdfSignatureAppearance` configures the texts around the signature:

- `Label`: a text above the signature.
- `Caption`: a text below the signature.
- `Seal`: a translucent text across the signature (see [seal and protection](#seal-and-protection)).

Each text has font, size, color and alignment, and shrinks to fit the area. The texts can use:

- `{0}`: the time of signing, formatted with the culture of the appearance (`"Signed on {0:d} at {0:t}"`).
- `{1}`: the fingerprint of the document (the first 64 bits of its SHA-256).
- `{2}`: the name of the signer (`SignerName` of the request).

### Output security

`PdfOutputSecurity` decides the protection of the signed copy:

- keep the protection of the input;
- remove it;
- protect the output with an owner and a user password, `PdfPermissions`, and AES-256 or AES-128.

### Errors

`PdfSignResult.Succeeded` tells whether the document was signed, and `PdfSignResult.Error` why not:

| Error | Meaning |
| --- | --- |
| `PasswordRequired` | The input is protected and no password was given |
| `WrongPassword` | The password is wrong |
| `OwnerPasswordRequired` | Changing the document needs the password of its owner |
| `DigitallySigned` | The document has a digital signature, which signing would invalidate |
| `NoPlace` | The placement found no place |
| `AreaTooSmall` | The area is too small for the signature |
| `FontMissing` | A font of the texts is not registered |
| `InvalidImage` | The picture of the signature cannot be read |
| `Unreadable` | The document cannot be read |
| `Overlaps` | The area covers an earlier signature |
| `Failed` | Any other failure, such as an I/O error |

A document with a digital signature is signed only when the request allows invalidating it
(`AllowInvalidatingDigitalSignatures`).

## 20. Placing the signature by hand

Put a `PdfSignaturePlacer` over the viewer, in the same grid cell, and show it while the user places the signature:

```xml
<Grid>
    <pdf:PdfView x:Name="Viewer" />
    <pdf:PdfSignaturePlacer x:Name="Placer" Viewer="{x:Reference Viewer}" IsVisible="False" AccentColor="#3D3AC4" />
</Grid>
```

```csharp
Placer.Ink = Pad.ToInk();          // the signature drawn on the pad: the box takes its shape
Placer.IsVisible = true;           // the user drags it, resizes it from its corner, or taps a page

// "Sign here" (the buttons are the app's)
if (Placer.GetTarget() is { } target)   // the page under the box and the area, kept inside the page
{
    var request = new PdfSignRequest(Placer.Ink!, new FixedAreaPlacement(target.Page, target.Area));
    await PdfSigner.SignAsync(request, inputPath, outputPath);
}
```

- The box shows the signature exactly as it will be drawn.
- Touches outside the box still reach the viewer, so the user can scroll or zoom before confirming.

## 21. Signing every signature field

```csharp
// Every empty signature field; a new page when there are none
var request = new PdfSignRequest(ink, new FallbackPlacement(new AllSignatureFieldsPlacement(), new AppendPagePlacement()));
PdfSignResult result = await PdfSigner.SignAsync(request, inputPath, outputPath);
// result.Targets: every page and area signed

// Only some fields, kept in the form after signing
var customerOnly = new AllSignatureFieldsPlacement { Filter = f => f.Name.StartsWith("Customer"), RemoveFields = false };
```

- A field shown on several pages is signed on each of them.
- The fields are removed after signing unless `RemoveFields` is `false`.

## 22. Initials on every page

```csharp
// Initials on every page but the last; then the full signature on the last page, in a second pass
var initials = new PdfSignRequest(initialsInk, new EveryPagePlacement { Pages = (page, count) => page < count });
```

## 23. Signature records

Each signature is recorded in its page with its area, its field and the fingerprint of the document.

### Recording the signer

```csharp
// Who, why, where, when: all optional, recorded only when set (nothing personal by default)
request.SignerName = "Mario Rossi";
request.Reason = "Approval of the offer";
request.Location = "Milano";
request.RecordSignedAt = true;
request.Appearance.Caption = new("Signed by {2} on {0:d}");   // shown on the page only if the texts use them
```

### Listing the signatures

```csharp
foreach (PdfSignatureInfo s in await PdfSigner.GetSignaturesAsync(path))
    Console.WriteLine($"Page {s.Page}: {s.SignerName}, {s.SignedAt:g}, field {s.FieldName}");
```

### Removing signatures

```csharp
// A protected document needs the password of its owner
await PdfSigner.RemoveSignaturesAsync(path, outputPath, s => s.SignerName == "Mario Rossi", ownerPassword);
```

Only the drawings of the signatures are removed, nothing else of the page.

## 24. Signing again

```csharp
// Sign the "Customer" field again: the earlier signature is removed and the new one takes its place
var again = new PdfSignRequest(ink, new ExistingSignaturesPlacement { Filter = s => s.FieldName == "Customer" });
```

- By default, an area that covers an earlier signature is refused with `PdfSignError.Overlaps`.
- `FallbackPlacement` then moves on to its next placement.
- `OnOverlap` of the request can allow the overlap, or replace the earlier signature instead.

## 25. Saving a signature for later

```csharp
// Store it as personal data, e.g. with SecureStorage
await SecureStorage.Default.SetAsync("signature", Pad.ToInk()!.ToJson());
Pad.SetInk(PdfSignatureInk.FromJson(await SecureStorage.Default.GetAsync("signature")));
```

## 26. Protecting a handwritten signature

### How a signature is written

The drawing of a signature (strokes or picture, texts, seal) is one block of content added to its page. The original
content of the page is left untouched. The library marks that block and records it in the page with its data.

### Can a signature be removed?

Yes.

- With the library, `RemoveSignaturesAsync` removes the block and its record and leaves the rest of the page as it was.
- With a PDF editor anyone can do the same, because it is visible content like any other.
- A document protected with `PdfOutputSecurity.Protect` can be changed by the library only with the password of its
  owner.
- Other tools may ignore the permissions: only a certificate-based digital signature (planned) makes a change
  detectable.

### Can a document be signed again?

Yes, in three ways:

- A **second signer** signs elsewhere. An area that would cover an earlier signature is refused, so signatures never end
  up on top of each other.
- The **same signature done again** goes in its place, with `ExistingSignaturesPlacement` or `OnOverlap = Replace`.
- A **signature field** works the same way: after the first signature the field is removed, but its name stays in the
  record (`FieldName`), so `ExistingSignaturesPlacement` can sign that field again.

### Can a signature be extracted and reused?

Whoever can see a signature can copy it, with a screenshot or with a PDF tool: no format prevents that. The library
makes a copy **traceable** and **useless as proof**:

- The **seal** (`Appearance.Seal`) is a translucent text over the strokes, part of the same block: a copied signature
  carries the code of the document it was taken from.
- The **fingerprint** (`DocumentFingerprint`, also kept in the record) identifies the signed document, and anyone who
  has that document can compute it again.
- **Strokes** give no ready-made picture to extract, unlike a PNG.

### Seal and protection

```csharp
request.Appearance.Seal = new PdfSignatureText("{0:d} · {1}") { FontSize = 8, Color = Color.FromRgba(200, 30, 30, 110) };
request.Security = PdfOutputSecurity.Protect(ownerPassword, PdfPermissions.Print | PdfPermissions.PrintHighQuality);
```

The protection that binds a signer to the exact bytes of a document, and makes any later change visible, is a
certificate-based digital signature: it is on the [roadmap](../README.md#roadmap). Records cover signatures made by this
library; a signature drawn by another tool is just page content.

## 27. Signature pad

```xml
<pdf:SignaturePad x:Name="Pad" StrokeColor="#1C1B29" StrokeWidth="3" Placeholder="Sign above the line"
                  MinimumHeightRequest="160" StrokesChanged="OnStrokesChanged" />
```

```csharp
SignButton.IsEnabled = Pad.HasSignature;    // enough ink, not a tap by mistake
PdfSignatureInk? ink = Pad.ToInk();         // vector strokes for the signer
byte[]? png = await Pad.ToPngAsync();       // or an image to store
```

- `MinimumLength` rejects accidental taps.
- `Undo()` and `Clear()` edit the strokes.
- `SetStrokes()` and `SetInk()` show a saved signature again.
- `StrokesChanged` fires at every change.
- The pad is optional: the signer takes ink from any source.

## 28. Reading a document without showing it

```csharp
using Plugin.Maui.AdvancedPdf.Text;

PdfDocumentContent? content = await PdfDocumentReader.ReadAsync(path, pages: 1);
string? language = content?.Language;      // "it-IT", or null when not declared
string firstPage = content?.PageTexts[0] ?? string.Empty;
```

`PdfDocumentReader` works on every platform and takes an optional password. Use it to index documents, or to write the
signature texts in the document's language.

## 29. Options

```csharp
builder.UseAdvancedPdf(options =>
{
    options.MaxUnlockFileSize = 64L * 1024 * 1024;     // largest protected file decrypted on older Android
    options.UnlockTimeout = TimeSpan.FromSeconds(30);  // longest decryption
    options.MaxTextFileSize = 64L * 1024 * 1024;       // largest file whose text (Android) and annotations are read
    options.ThumbnailCacheSize = 8L * 1024 * 1024;     // memory of the thumbnails
    options.OpenLinkSchemes = ["http", "https", "mailto"];
    options.AddFont("OpenSans", () => FileSystem.OpenAppPackageFileAsync("Fonts/OpenSans-Regular.ttf"));
});
```

| Option | Default | Description |
| --- | --- | --- |
| `MaxUnlockFileSize` | 64 MB | Largest protected file decrypted on older Android versions |
| `UnlockTimeout` | 30 s | Longest decryption |
| `MaxTextFileSize` | 64 MB | Largest file whose text is read with PdfPig on Android (beyond it, see [search](#11-search)), and whose [annotations](#16-annotations) are read on every platform |
| `ThumbnailCacheSize` | 8 MB | Memory of the thumbnails |
| `OpenLinkSchemes` | `http`, `https`, `mailto` | Web links the viewer opens by itself |
| `AddFont(name, open)` | | Registers a font for the signature texts and for the non-Latin letters of the annotations and of the [form fields](#18-forms) |
