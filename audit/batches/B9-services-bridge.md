# Independent Inspector — batch report: `Services/`, `Bridge/`, `Formats/`, `Fonts/`, `App.xaml[.cs]`

I read every assigned line and then proved seven findings by execution with a throwaway harness in my scratchpad (`%TEMP%\claude\<session>\scratchpad\harness`, assembly named `ScratchpadLite.App.Tests` so `InternalsVisibleTo` lets it reach `FlowBuilder`/`FlowWalker`; it references the Release `ScratchpadLite.dll`). **No project file was modified.**

## Files read

| Path | Lines | Status |
|---|---|---|
| `src\ScratchpadLite.App\Services\AutoSave.cs` | 304 | FULLY READ |
| `src\ScratchpadLite.App\Services\DocumentIo.cs` | 202 | FULLY READ |
| `src\ScratchpadLite.App\Services\DocumentSession.cs` | 138 | FULLY READ |
| `src\ScratchpadLite.App\Services\FileOps.cs` | 247 | FULLY READ |
| `src\ScratchpadLite.App\Services\Printing.cs` | 307 | FULLY READ |
| `src\ScratchpadLite.App\Services\RecentFiles.cs` | 107 | FULLY READ |
| `src\ScratchpadLite.App\Services\Recovery.cs` | 493 | FULLY READ |
| `src\ScratchpadLite.App\Services\SessionFiles.cs` | 70 | FULLY READ |
| `src\ScratchpadLite.App\Services\SingleInstance.cs` | 370 | FULLY READ |
| `src\ScratchpadLite.App\Services\StartupTimer.cs` | 31 | FULLY READ |
| `src\ScratchpadLite.App\Services\TabManager.cs` | 237 | FULLY READ |
| `src\ScratchpadLite.App\Bridge\FlowBuilder.cs` | 684 | FULLY READ |
| `src\ScratchpadLite.App\Bridge\FlowWalker.cs` | 676 | FULLY READ |
| `src\ScratchpadLite.App\Bridge\SpProps.cs` | 282 | FULLY READ |
| `src\ScratchpadLite.App\Formats\IFlowFormatHandler.cs` | 21 | FULLY READ |
| `src\ScratchpadLite.App\Formats\RtfFormat.cs` | 210 | FULLY READ |
| `src\ScratchpadLite.App\Fonts\FontRegistry.cs` | 757 | FULLY READ |
| `src\ScratchpadLite.App\App.xaml.cs` | 275 | FULLY READ |
| `src\ScratchpadLite.App\App.xaml` | 16 | FULLY READ |

Total 5,427 lines. There is no `PasteFilter` in `Bridge/` (it is `Editor\PasteFilter.cs`) and no `FlowBuilder` sibling called `PasteFilter`; `Bridge/` is exactly the three files above. I read `Editor\PasteFilter.cs`, `UI\MainWindow.Session.cs`, `UI\MainWindow.Files.cs`, `Core\Platform\Settings.cs`, `Core\Formats\FormatRegistry.cs`, `Core\Model\StyleSheet.cs`, `Core\Fonts\FontIndex.cs` and `Core\Formats\Docx\DocxReader.cs` as supporting evidence only.

---

## Findings

### 1. `FlowBuilder.Build` dies with an uncatchable `StackOverflowException` on nested tables — there is no depth cap anywhere in `Bridge/`
**Severity** Critical · **Confidence** Confirmed (reproduced) · **Category** A/G
**Location** `Bridge\FlowBuilder.cs:400` (`BuildTable` → `BuildBlocks`), with the same uncapped recursion at `Bridge\FlowBuilder.cs:115` (`BuildBlocks` → `BuildLists` → `BuildParagraph`) and in the walker at `Bridge\FlowWalker.cs:265` (`WalkTable` → `WalkBlocks`), `:117` (Section lift-out), `:166` (`WalkList` → `WalkList`), `:343` and `:373` (`WalkInlines` → `WalkInlines`). Feeder: `Core\Formats\Docx\DocxReader.cs:256` → `:539` → `:237`, also uncapped.

**What is wrong** Answering the question you asked: **there is no depth limit. Not a high one — none at all.** Neither builder nor walker carries a depth parameter, a counter, or a guard.

**How it fails** I nested IR tables and built each one:

```
deepbuild  800  OK (1 blocks)      exit=0
deepbuild 1000  Stack overflow.    (process killed)
deepbuild 1200  Stack overflow.
```

So `FlowBuilder` dies between 800 and 1,000 levels — **lower than the 2,000 you measured for `TxtFormat.Flatten` and the 2,000–4,000 for `IrFeatures.Scan`**, which makes this the first thing that fires on a hostile document, and it fires on the UI thread during open. The runtime terminates the process; `DispatcherUnhandledException`, `AppDomain.UnhandledException` and `SaveEverythingForRecovery` at `App.xaml.cs:62-64/235` never run, so **every other open tab's unsaved work is lost with it**. No dialog, no log line.

One detail that sharpens it: the overflow frames are not `FlowBuilder`'s own. The trace is WPF's logical-tree walk —

```
System.Windows.FrameworkElement.FindImplicitStyleResource
System.Windows.TreeWalkHelper.InvalidateOnTreeChange
System.Windows.FrameworkContentElement.ChangeLogicalParent
System.Windows.Documents.TextContainer.InsertElementInternal
```

— i.e. `wpfCell.Blocks.Add(block)` recurses inside WPF. So a fix in `FlowBuilder` cannot rely on its own frame budget; the cap must stop the tree being built at all.

`FlowWalker` survived depth 800 (the deepest tree the builder will produce), so I could not measure its own ceiling; its recursion is equally uncapped and sits on the recovery and AutoSave paths.

**Evidence** `FlowBuilder.cs:400`
```csharp
foreach (var block in BuildBlocks(cell.Blocks, styles, documentId))
{
    wpfCell.Blocks.Add(block);
}
```
`grep -rn "maxdepth|MaxNest|depth" src/ScratchpadLite.Core` returns only Type 1 charstrings (`MaxCallDepth = 30`), style inheritance (`depth > 16`) and zip recursion. Nothing for IR blocks.

**Recommended fix** Thread a `depth` parameter through `BuildBlocks`/`BuildTable` and `WalkBlocks`/`WalkTable`/`WalkList`/`WalkInlines`, cap at something WPF survives comfortably (32 is more than any real document; Word itself stops at 20 nested tables), and on exceeding it emit a plain paragraph plus a load warning — the same shape as the existing "an image could not be decoded" path. Cap on the **read** side too (`DocxReader`, `OdtReader`) so the IR can never hold a tree the bridge cannot carry.

**Fix risk** Low. It is additive and the round-trip test only exercises shallow documents. Must land together with the Core caps or the IR will still be built too deep and die in `Flatten`/`Scan` instead.

---

### 2. A run with a font size of zero or less crashes the open
**Severity** High · **Confidence** Confirmed (reproduced) · **Category** A
**Location** `Bridge\FlowBuilder.cs:499` (`run.FontSize = Units.PointsToDips(size)`), sibling at `:551` (`run.FontSize = Units.PointsToDips(baseSize) * VerticalShrink`, where `baseSize` at `:495` falls back to `style.SizePt`, which `:194` concedes can be 0), and `:196` / `:166` / `:220` for the paragraph-level sizes.

**What is wrong** WPF validates `FontSize`: anything `<= 0` throws `ArgumentException`. `BuildRun` sets it from the IR with no clamp.

**How it fails** Harness:
```
Normal.SizePt = 11
THREW System.ArgumentException: '0' is not a valid value for property 'FontSize'.
THREW System.ArgumentException: '-53.33333333333333' is not a valid value for property 'FontSize'.
```
The trigger is a document that declares `<w:sz w:val="0"/>` or a negative half-point value. `Core\Formats\Docx\StyleResolver.cs:287` converts half-points straight through (`Units.HalfPointsToPoints`) with no range check, and `IrNormalizer` only rounds. Section 7.5 says an opened document is hostile; this one is a two-byte edit away. The user sees "Scratchpad Lite ran into a problem and has to close" — the dispatcher handler does fire here, so recovery is written, but the app dies on a file it should simply have rendered at a sane size.

**Evidence** `FlowBuilder.cs:495-499`
```csharp
var baseSize = character.SizePt ?? style.SizePt;
if (character.SizePt is { } size && Math.Abs(size - style.SizePt) > 0.001)
{
    run.FontSize = Units.PointsToDips(size);
}
```

**Recommended fix** Clamp at the IR boundary — `Math.Clamp(sizePt, 1, 1638)` (Word's own range) — in `IrNormalizer` so every format benefits, and defensively in `BuildRun`/`ApplyStyle`.

**Fix risk** Low. Watch the round-trip test: clamping changes what a walk reports back, so a fixture carrying 0 pt would need updating.

---

### 3. A corrupt image throws `FileFormatException`, which the catch filter does not list — crash on open
**Severity** High · **Confidence** Confirmed (reproduced) · **Category** E/A
**Location** `Bridge\FlowBuilder.cs:644`

**What is wrong** `BuildImage` catches `NotSupportedException or ArgumentException or IOException`. WPF's decoder throws `System.IO.FileFormatException`, which derives from `FormatException`, **not** from `IOException`. The filter misses it.

**How it fails** Harness, feeding a valid PNG signature with a garbage body:
```
THREW System.IO.FileFormatException: The image format is unrecognized.
```
Escapes `BuildImage`, escapes `FlowBuilder.Build`, lands on the UI thread during open → crash dialog and exit. Any `.docx`/`.odt`/`.md` carrying a truncated or doctored image part does it. This is the one failure the method was explicitly written to survive — the comment on `:646` says "An image format WPF cannot decode. Dropping it loses the picture but keeps the document openable" — and it does not survive it.

The project already knows this type exists: `Services\DocumentIo.cs:195` lists `InvalidDataException or FileFormatException` by name. The bridge was not updated to match.

**Sibling** `Fonts\FontRegistry.cs:334` has the identical gap: `UseEmbedded` calls `family.GetTypefaces()` at `:311` — the comment says this is deliberately where WPF opens the file — and catches `IOException or UriFormatException or ArgumentException or NotSupportedException`. A corrupt embedded font in a `.docx` would throw `FileFormatException` past it. (Suspected rather than Confirmed; I did not forge a font binary.)

**Recommended fix** Add `FileFormatException` to both filters. Consider `or FormatException` since `FileFormatException` is the only interesting subtype here.

**Fix risk** Low.

---

### 4. `FileOps.Swap` can report a save that did not happen, and the caller then throws the user's changes away
**Severity** High · **Confidence** Likely · **Category** E/H
**Location** `Services\FileOps.cs:139-143`

**What is wrong** You asked me to confirm that `FileOps` is the good example. It is better than `Settings.Save` — it really does `Flush(flushToDisk: true)` at `:97` inside the `using`, and it really does `TryDelete(temp)` on every throwing path at `:104`, and `File.Replace` with `ignoreMetadataErrors: true` is the right primitive. **But it is not correct, and this is the worst of its defects.**

```csharp
catch (IOException) when (!File.Exists(temp))
{
    // Replace reported a failure but the temporary file is gone, which
    // means it got far enough. Nothing to undo.
}
```

"The temp file is gone" does not mean "it got far enough". It means the temp file is gone. Antivirus quarantining a just-created file in a user folder, a sync client, a cleaner, or `ReplaceFile` failing after it consumed the temp but before it finished — all land here. The exception is swallowed and `AtomicWrite` returns **normally**.

**How it fails** `MainWindow.Files.cs` (`SaveAsync`) treats a normal return as success and runs:
```csharp
session.LastSavedIr = document;
session.OpenedStamp = FileOps.Stamp.Of(path);
session.IsDirty = false;
session.BakWritten = true;
```
The tab loses its asterisk, the exit prompt will not ask about it, the recovery copy is eventually discarded — and the file on disk still holds the **old** content. Silent, total loss of the edit, with the UI actively telling the user it was saved. The status bar says "Saved report.docx."

**Recommended fix** Delete the clause. If `File.Replace` throws, the save failed; let it. If the concern is a specific `ReplaceFile` partial-success code, verify the outcome instead — compare `Stamp.Of(path)` against what was just written — rather than inferring success from the absence of a temp file.

**Fix risk** Low. Nothing depends on the swallow; removing it turns a silent wrong answer into an honest error dialog.

---

### 5. The USB-stick fallback in `FileOps.Swap` is dead code on Windows
**Severity** High · **Confidence** Likely · **Category** E/H/D
**Location** `Services\FileOps.cs:127-138`

**What is wrong** The fallback for a filesystem that cannot do `ReplaceFile` is behind `catch (PlatformNotSupportedException)`. On Windows, `File.Replace` maps every failure through `Win32Marshal.GetExceptionForWin32Error`, which produces `IOException` or `UnauthorizedAccessException` — never `PlatformNotSupportedException`. That exception comes from the Unix implementation. The guard cannot fire in this product.

The comment makes the stakes explicit: *"A network share or a FAT-formatted USB stick may not, and a portable app lives on USB sticks, so the fallback matters."* It matters and it does not run.

**How it fails** On such a volume, `File.Replace` throws `IOException`; `catch (IOException) when (!File.Exists(temp))` does not match because the temp is still there; the outer `catch` at `:102` deletes the temp and raises `SaveException` with the generic `IOException => "{name} could not be saved: {ex.Message}"` message from `:200`. The user gets a raw Win32 string and **no `.bak`, no `Move` fallback, no save** — on exactly the medium the product is built for.

**Evidence** I probed `File.Replace` from the harness on this machine:
```
same-volume, dest exists:            OK
dest missing:                        System.IO.FileNotFoundException (0x80070002)
cross-volume to P:\ (exFAT):         System.IO.FileNotFoundException (0x80070002)
dest read-only:                      System.UnauthorizedAccessException (0x80070005)
dest locked:                         System.IO.IOException (0x80070020)
P:\ in-volume Replace (no bak):      OK -> 'new'
P:\ in-volume Replace (with bak):    OK, bak exists=True
```
Not one `PlatformNotSupportedException`. exFAT, the usual USB format, supports `ReplaceFile` fine — so the scenario the fallback names is partly imaginary, but FAT32 and some SMB/WebDAV redirectors are not, and on those the save simply fails.

I could not mount a FAT32 volume to prove the FAT32 case directly; that is the one gap in this finding.

**Recommended fix** Change the filter to catch the `IOException` codes that mean "not supported" (`ERROR_NOT_SUPPORTED` 0x80070032, `ERROR_INVALID_FUNCTION` 0x80070001, `ERROR_NOT_SAME_DEVICE` 0x80070011) as well as `PlatformNotSupportedException`, and keep the `TryCopy` + `Move(overwrite: true)` body. Add a test that forces the fallback by stubbing the replace.

**Fix risk** Medium — the fallback body has never executed in production, so it is unproven code about to go live. Test it against a real FAT32 stick before shipping.

**On your premise:** `Settings.Save` should absolutely adopt `FileOps.AtomicWrite`, but fix findings 4 and 5 first, or you will propagate a silent-success path into the settings file as well.

---

### 6. Two font passes run concurrently over one unsynchronised `Dictionary`, which the UI enumerates
**Severity** High · **Confidence** Confirmed (from code) · **Category** G/A
**Location** `Fonts\FontRegistry.cs:98` and `:120-121` (the two `_work = work;` assignments), `:174` (`_index = FontIndex.Load(...)`), `:202-215` (`CheckFolder` mutating `_index`), `:514` (`HasLatinLetters` enumerating `_index.Usable()`), `:677` (`new Timer(_ => Reload(), ...)`). Readers on the UI thread: `UI\Dialogs\FontReport.xaml.cs:52-57`, `UI\Controls\FontPicker.xaml.cs:132`, `UI\MainWindow.Embedding.cs:50`.

**What is wrong** Three compounding problems.

a) `StartBackgroundPreparation` (`:98`) and `Reload` (`:120`) both do `_work = work;` **without cancelling or disposing the previous token source**. The old thread keeps running. `Stop()` (`:132`) — which is itself never called by anything, see finding 17 — would only cancel the newest.

b) The `FileSystemWatcher` debounce at `:677` calls `Reload()` on a thread-pool thread. Drop fonts into `fonts/` twice a second apart and you get two live `FontPreparer.CheckFolder` passes, both mutating the same `_index` and both calling `_index.Save(AppPaths.FontIndexFile)` at `:215`.

c) `FontIndex` is a bare `Dictionary<string, Entry>` (`Core\Fonts\FontIndex.cs:100`) with `public IReadOnlyCollection<Entry> Entries => _byPath.Values` at `:104` — a **live view**, not a snapshot. `FontReport.Load()` does `index.Entries.OrderBy(...).Select(...)` on the UI thread while the background pass calls `Add`/`Remove` (`:193`, `:221`).

**How it fails** Open Tools ▸ Font Report, or just open the font picker (`HasLatinLetters` → `_index.Usable()`), while fonts are still preparing — the normal state in the first seconds after dropping a folder of fonts in. `InvalidOperationException: Collection was modified` on the UI thread → crash dialog → exit. With two writers (case b) a `Dictionary` can also corrupt its bucket chain and spin forever or return wrong entries, which is worse than an exception because nothing reports it.

**Evidence** `FontRegistry.cs:119-121`
```csharp
var work = new CancellationTokenSource();
_work = work;                      // previous one neither cancelled nor disposed
```
`FontRegistry.cs:514`
```csharp
foreach (var entry in _index.Usable())   // no lock; Gate is taken everywhere else
```
Note that `Gate` guards `FolderFamilies`, `EmbeddedFamilies` and `RecentlyUsed` meticulously — and `_index`, the one thing a background thread rewrites wholesale, is outside it.

**Recommended fix** `_work?.Cancel()` before replacing it, and have `Reload` refuse to start while a pass is live (an `Interlocked` flag). Make `FontIndex.Entries` return a snapshot (`.ToList()`), or guard every `_index` access with `Gate`.

**Fix risk** Medium — `Reload` becoming a no-op while a pass runs changes Tools ▸ Reload Fonts' observable behaviour; it should queue a rerun rather than drop the request.

---

### 7. A second launch that cannot reach the first spins a thread at 100% for the life of the process
**Severity** High · **Confidence** Likely · **Category** G/E/F
**Location** `Services\SingleInstance.cs:280-288` (the retry loop in `Listen`), reached via `:368` (`new NamedPipeServerStream(PipeName, PipeDirection.In, 1)`) and `:352` (`maxNumberOfServerInstances: 1`); entered from `App.xaml.cs:73-86` and `UI\MainWindow.Session.cs:115`.

**What is wrong** `App.xaml.cs:85` deliberately lets a second copy show its own window when the first does not answer within three seconds — "A window of our own is better than a launch that appears to do nothing at all." That window then calls `StartListening` (`MainWindow.Session.cs:115`), because `_settings.SingleInstance` is still true. The pipe allows **one** server instance and the first copy owns it, so `CreateServer()` throws `IOException` (all pipe instances busy). `Listen` catches it, logs a warning, and loops — straight back into `CreateServer()`, which throws again, immediately. There is no delay, no attempt limit, and no back-off.

**How it fails** One core pegged for as long as the app runs, plus a `Log.Warn` line per iteration — a log file growing by megabytes a second. The user sees a laptop fan and a hot machine. The scenario is exactly the one the three-second timeout comment anticipates: the first copy is busy opening a large file, or stuck.

**Evidence** `SingleInstance.cs:280-288`
```csharp
catch (Exception ex) when (ex is IOException or ObjectDisposedException or UnauthorizedAccessException)
{
    if (token.IsCancellationRequested) { return; }
    Log.Warn($"the single-instance pipe failed and will be reopened ({ex.GetType().Name})");
}
```
The `while (!token.IsCancellationRequested)` at `:253` then re-enters with no pause.

A smaller sibling: `ForwardFiles` at `:149-185` also retries with no sleep. It is usually paced by `client.Connect(timeout: 250)`, but an immediate `IOException` (pipe busy rather than absent) makes that loop hot too, for up to three seconds.

**Recommended fix** Back off in the catch — `token.WaitHandle.WaitOne(500)` — and give up after a bounded number of consecutive failures, logging once that forwarding is unavailable this run. Same treatment for `ForwardFiles`.

**Fix risk** Low.

---

### 8. Auto columns in a table round-trip to zero width
**Severity** High · **Confidence** Confirmed (reproduced) · **Category** B
**Location** `Bridge\FlowWalker.cs:275-281` and `Bridge\FlowBuilder.cs:362-367`

**What is wrong** The walker records a non-absolute column as the number `0` and only discards the whole list when *every* column is 0. The builder then reads `0` as an absolute width of zero rather than as "auto".

**How it fails** Harness, one table, column 1 at 100 pt and column 2 auto:
```
built columns:     133.33333333333331, Auto
walked ColWidthsPt: 99.99999999999999, 0
rebuilt columns:   133.33333333333331, 0
```
Save a `.docx` whose table mixes a fixed column with an auto one, reopen it, and the auto column is **zero pixels wide** — its text is gone from view. It also goes through the recovery file, so recovering such a document produces the same collapsed table. The round-trip test does not catch it because walking the collapsed table produces `0` again, so builder and walker agree with each other on a wrong answer — precisely the trap CLAUDE.md warns about under "Measure rather than assume".

**Evidence** `FlowWalker.cs:275-281`
```csharp
var widths = table.Columns
    .Select(c => c.Width.IsAbsolute ? Units.DipsToPoints(c.Width.Value) : 0)
    .ToList();
return new IrTable(rows, widths.Any(w => w > 0) ? widths : null, ...);
```

**Recommended fix** Make the IR column width nullable (`IReadOnlyList<double?>`) so "auto" is representable, or have the builder treat `<= 0` as `GridLength.Auto` at `FlowBuilder.cs:364`. The second is a one-line fix and loses nothing.

**Fix risk** Low for the builder-side fix; Medium for the IR change, which touches every format writer.

---

### 9. Recovery writes overlap on one file, and a failed write is never retried
**Severity** Medium · **Confidence** Confirmed (from code) · **Category** G/E
**Location** `Services\Recovery.cs:151-162` (`WriteAsync`), `:128` (the tick lambda), driven by `UI\MainWindow.Session.cs:100` and `:337-361` (`WriteRecoveryForEverything`)

**What is wrong** Two things in the same few lines.

a) `WriteRecoveryForEverything` sets `session.EditedSinceRecoveryWrite = false` **before** the write is attempted, then fires `_ = _recovery.WriteAsync(session, ir)` and forgets it. If the write fails — `Recovery.WriteFile` at `:202` catches everything and logs a warning — nothing retries. That document's recovery copy stays stale until the user happens to type in it again. A transient disk hiccup silently disarms the safety net for that tab, and the log line is the only trace.

b) `WriteAsync` is fire-and-forget `Task.Run` with no per-session serialisation. Two ticks can have two writes in flight for the same `{id}.json`. The temp names are unique (good), but both then call `File.Replace` on the same destination, so one can fail, or the **older** snapshot can win the race and become the recovery copy. With the floor interval at 15 seconds (`:133`) and a 300-page document, overlap is not a corner case.

`session.LastRecoveryWriteUtc` is also set at `:159` before the write starts, so it records an intention rather than a fact.

**Recommended fix** Keep a per-session `Task` and chain the next write onto it (or skip the tick if one is in flight); clear `EditedSinceRecoveryWrite` in a continuation only when the write succeeded; set `LastRecoveryWriteUtc` on success.

**Fix risk** Low.

---

### 10. `RecentFiles` does not use the safe-save primitive that sits next to it
**Severity** Medium · **Confidence** Confirmed · **Category** H
**Location** `Services\RecentFiles.cs:92` (worst), `:69-72` (same flaw as `Settings.Save`). Siblings repeating the pattern: `Core\Platform\Settings.cs:160-162`, `Core\Fonts\FontIndex.cs:164-167`, `Core\Fonts\FontCache.cs:89`.

**What is wrong** `Remove` writes the live file directly:
```csharp
File.WriteAllText(AppPaths.RecentFilesFile, json);
```
No temp, no rename, no flush. A crash or power loss mid-write leaves a truncated or empty `recent.json`. `Add` at least uses temp-and-rename but, like `Settings.Save`, with no `flushToDisk` and **no temp cleanup if the `Move` fails** — a failed `Add` leaves a stray `recent.json.<guid>.tmp` in `data/` for ever.

`Add` is also an unsynchronised read-modify-write (`Load` then write). Two copies of the app running with single-instance off will lose each other's entries; so will a crash between the two.

This is cosmetic data, not documents — hence Medium — but `FileOps.AtomicWrite` is in the same folder, three files away, and is not used.

**Recommended fix** Route all three through `FileOps.AtomicWrite(path, stream => JsonSerializer.Serialize(stream, ...), keepBak: false)`, as `SessionFiles.Save` at `:53` already does correctly.

**Fix risk** Low.

---

### 11. Nothing ever cleans up the temp files a crash leaves in the user's document folder
**Severity** Medium · **Confidence** Confirmed · **Category** H/F
**Location** `Services\FileOps.cs:79`; siblings `Services\RecentFiles.cs:69`, `Core\Platform\Settings.cs:160`, `Core\Fonts\FontIndex.cs:164`, `Core\Fonts\FontCache.cs:89`

**What is wrong** `AtomicWrite` deliberately puts the temp **beside the target** — correct, and well argued in the class remarks. But if the process dies between the flush at `:97` and the `Swap` at `:100`, the temp survives. There is no sweep anywhere in the repo for `*.<32 hex>.tmp`.

**How it fails** Every crash, every Task Manager kill, every power loss during a recovery write (every 15–120 s), an AutoSave (every 2 min) or a manual save leaves one `MyLetter.docx.a1b2c3….tmp` next to the user's documents. Over a year of occasional crashes a portable app's Documents folder accumulates junk the user cannot identify and will not dare delete. `Recovery.TidyEmptyAbandonedFolders` exists precisely because the authors thought this through for `data/recovery`; the same reasoning was not applied to the save temps.

**Recommended fix** On open, and on save, delete `<targetname>.*.tmp` siblings older than a few minutes in that folder — carefully, matching the exact `name.32hex.tmp` shape so nothing else is touched. Nothing can be done about folders the app never visits again, which is an argument for a shorter, more recognisable temp name.

**Fix risk** Medium — anything that deletes files near a user's documents needs the pattern to be exact, and must never touch a temp another running copy is mid-write on.

---

### 12. The walker silently drops content it does not recognise
**Severity** Medium · **Confidence** Confirmed (from code) · **Category** B/K
**Location** `Bridge\FlowWalker.cs:325-376` (`WalkInlines` — no default case, no log) and `:93-126` (`WalkBlocks` — only `BlockUIContainer` is logged, at `:123`)

**What is wrong** `WalkInlines` handles `Run`, `Hyperlink`, `LineBreak`, `InlineUIContainer` with an `Image` child, and `Span`. Everything else falls off the end of the `switch` and vanishes without a word. `AnchoredBlock` (`Figure`, `Floater`) derives from `Inline` and is not handled. An `InlineUIContainer` whose child is not an `Image` — anything pasted from an application that offers XAML and gets downgraded, or produced by WPF's RTF reader — is not handled either, and unlike the block case it is not even logged.

**How it fails** Paste content containing a floater, save, and that content is gone from the file with no warning and no log line. The user has no way to know until they reopen. `WalkBlocks` at least writes `Log.Debug` for a skipped `BlockUIContainer`; the inline path writes nothing at all, so it would not show up even in a debug log.

**Recommended fix** Add a `default:` to both switches that logs the type, and feed the dropped types into the load/save warning list the project already has (`DocumentIo.Opened.Warnings`) so the user is told something was left behind.

**Fix risk** Low.

---

### 13. Bold and italic are written as direct formatting on every run, contradicting the class's own stated rule
**Severity** Medium · **Confidence** Confirmed (from code) · **Category** B
**Location** `Bridge\FlowWalker.cs:486-487`

**What is wrong** The class remarks state the contract plainly: *"every run is read as an effective value and then compared against its paragraph style, and only the differences become IR… a heading saved that way stops being a heading the moment its style changes."* Size (`:485`), family (`:484`) and colour (`:494`) all honour it. Bold and italic do not:

```csharp
Bold   = run.FontWeight.ToOpenTypeWeight() >= FontWeights.Bold.ToOpenTypeWeight(),
Italic = run.FontStyle != FontStyles.Normal,
```

These are absolute effective values compared against a constant, never against `style.Bold` / `style.Italic`. A run inside a Heading 1 paragraph reports `Bold = true` because the style made it bold, and the IR records that as the run's own property.

**How it fails** The round trip still closes — `FlowBuilder.cs:502` sets nothing when `character.Bold == style.Bold`, so builder and walker agree — but the IR handed to the `.docx` writer says every heading run is explicitly bold. Whether that reaches the file depends on `DocxWriter`'s own style comparison, which is why I am calling this Medium rather than High. The deeper problem is that `CharStyle.Bold` is a non-nullable `bool` and therefore cannot express "inherited", so the walker has no way to be right here.

**Recommended fix** Either make `CharStyle.Bold`/`Italic` nullable so "inherited" is representable, or — cheaper — compare against the style the way size does: `Bold = effectiveBold == style.Bold ? style.Bold : effectiveBold` is not meaningful for a bool, so the nullable change is the honest fix. At minimum, correct the class remarks so they describe what the code does.

**Fix risk** Medium — nullable `Bold` touches every format reader and writer and the IR comparer.

---

### 14. `Printing.FindPdfPrinter` leaks print queues and returns one whose server has been disposed
**Severity** Medium · **Confidence** Confirmed (from code) · **Category** F
**Location** `Services\Printing.cs:112-135`, consumed at `:104`

**What is wrong**
```csharp
using var server = new LocalPrintServer();
foreach (var queue in server.GetPrintQueues([...]))
{
    if (string.Equals(queue.Name, PdfPrinterName, ...)) { return queue; }
    queue.Dispose();
}
```
Three problems in six lines. The matched `PrintQueue` is returned to a caller that never disposes it (`ExportPdf` at `:104` hands it to a `PrintDialog` and drops it). The `LocalPrintServer` it belongs to is disposed by the `using` the moment the method returns, so the returned queue outlives its server. And every queue *after* the match is never enumerated and never disposed, because the loop returns early — on a machine with a dozen printers that is a handful of unmanaged spooler handles per PDF export.

**How it fails** Export to PDF repeatedly in one session and spooler handles accumulate. Not fatal, but this is a portable app that is meant to be left open.

**Recommended fix** Return the queue's name rather than the queue, and let the caller construct `new PrintQueue(new LocalPrintServer(), name)` in a `using` that covers the whole print; or keep the server alive alongside the queue and dispose both. Dispose the remaining queues before returning.

**Fix risk** Low.

---

### 15. The `_busy` save guard is set too late to stop AutoSave writing underneath a dialog
**Severity** Medium · **Confidence** Likely · **Category** G
**Location** `UI\MainWindow.Files.cs:279-333` (`_busy` is checked at `:279` and set at `:331`), triggered through `Services\AutoSave.cs:94-100` and `UI\MainWindow.Session.cs:105` / `:414`

**What is wrong** I went looking for the double-save race and found that `_busy` does prevent the plain re-entrancy case — `AutoSaveEverythingAsync` has no guard of its own and is fired from both the `DispatcherTimer` tick (`Session.cs:105`) and `OnDeactivated` (`:414`), but the second pass bounces off `_busy`. Credit where due.

The gap is the ~50 lines between the check and the set. They include `AskWhereToSave` (a modal `SaveFileDialog`), `ConfirmLossyFormat` and `ConfirmOverwriteIfChangedOnDisk` — **all modal, and a modal dialog pumps the dispatcher**, which is exactly what lets a `DispatcherTimer` tick fire.

**How it fails** User hits Ctrl+S on a document that triggers the lossy-format prompt. While they read it, the AutoSave tick fires, `_busy` is still `false`, AutoSave walks and writes the file. The user then clicks through the prompt and the manual save writes the IR it walked **before** the AutoSave — an older snapshot overwrites a newer one. `ConfirmOverwriteIfChangedOnDisk` has already passed, so nothing notices the file changed underneath.

**Recommended fix** Set `_busy = true` immediately after the early-return check, with the `try`/`finally` extended to cover the dialogs.

**Fix risk** Low, but check nothing else reads `_busy` expecting it to mean "writing" rather than "a save is in progress".

---

### 16. Three different numbers for "how many recent files", and a setting the Preferences dialog talks to itself about
**Severity** Medium · **Confidence** Confirmed · **Category** D
**Location** `Services\RecentFiles.cs:21` (`Keep = 20`), `UI\MainWindow.Files.cs:729` (`RecentFiles.Load(10)`), `Core\Platform\Settings.cs:96` (`RecentFilesCount = 10`); and `Services\DocumentSession.cs:137` with `Core\Platform\Settings.cs:115`

**What is wrong** Confirming both halves of your item 2 from my side of the fence.

`RecentFilesCount` is read at `Preferences.xaml.cs:124` and written at `:225`, and that is every reference in `src`. The menu is populated by `RecentFiles.Load(10)` with a literal; the file is capped at `Keep = 20`. Set the preference to 7 and the menu still shows 10. **Confirmed.**

`SuppressSaveWarning` has exactly one reference repo-wide — its own declaration at `Settings.cs:115`. It is documented as the don't-warn-me-again flags, and the real state is `DocumentSession.SilencedWarnings` (my file, `:137`), a `static HashSet` written at `MainWindow.Files.cs:552` and read at `:533`, never persisted. **Confirmed.** Two further notes on it: being `static` it is shared across *every* document, not per document as a reader of `DocumentSession` might assume, and its own doc comment says "per session", which is true only if you read "session" as "process". The user ticks "don't warn me again", restarts, and is warned again.

**One more that fits your "any other session-only state" question:** `Fonts\FontRegistry.cs:69` keeps `RecentlyUsed` — the last eight font families, Section 6.7 — in a static `List<string>` that is never persisted. Its sibling feature, `Settings.RecentCharacters` at `Settings.cs:112`, **is** persisted. Same kind of state, same kind of picker, opposite treatment, and the one that is lost is the one the user touches most.

**Recommended fix** Pass `settings.RecentFilesCount` into `RecentFiles.Load` and make `Keep` the larger of the setting and a sane maximum; delete `SuppressSaveWarning` or wire `SilencedWarnings` to it; add a `RecentFonts` setting or delete `RecentlyUsed`.

**Fix risk** Low.

---

### 17. Guards and plumbing in `Services/` that can never do anything
**Severity** Low · **Confidence** Confirmed · **Category** D/E
**Location** as listed

Hunting the pattern you named, here is what I found in my files. Each is individually small; together they are the same hazard — code that reads as live and is not.

a) **`Recovery.cs:202-204` — four of six catch clauses are unreachable.** `WriteFile` calls `FileOps.AtomicWrite`, whose `catch (Exception ex)` at `:102` converts *everything* to `SaveException`. So `JsonException`, `IOException`, `UnauthorizedAccessException` and `NotSupportedException` can never arrive at this filter; only `FileOps.SaveException` and `ArgumentException` (from `AtomicWrite`'s own null/empty path guard, thrown before the `try`) can.

b) **`DocumentIo`'s cancellation is inert.** `ReadAsync` (`:45`) and `WriteAsync` (`:117`) take a `CancellationToken`, pass it to `Task.Run` and to `handler.Read`/`handler.Write`, and `ReadAsync` has a dedicated `catch (OperationCanceledException) { throw; }` at `:100`. Every call site passes `CancellationToken.None` — `MainWindow.Files.cs:198` and the `SaveAsync` write. A token created and never observed, exactly as you described. The `catch`/`rethrow` at `:100` is dead.

c) **`FileOps.cs:102` swallows cancellation into a save error.** The blanket `catch (Exception ex)` catches `OperationCanceledException` and `Explain` turns it into "could not be saved". Currently unreachable because of (b), which is the only reason it is not a bug.

d) **`SessionFiles.cs:58` catches bare `Exception`** for a JSON write, which will hide a programming error as a warning line.

e) **`Printing.cs:156` and `:129`** list `PrintQueueException` alongside `PrintSystemException`, which it derives from — harmless, but it reads as covering two things when it covers one.

f) **`AutoSave.cs:246` and `FileOps.cs:217`** (`IsReadOnly`) catch `IOException or UnauthorizedAccessException` around `new FileInfo(path)`, which throws `ArgumentException` for a malformed path. Not reachable from a path that came from the filesystem; reachable from a path that came out of a recovery file.

g) **`Fonts\FontRegistry.cs:132` `Stop()` is never called** — `grep -rn "FontRegistry.Stop" src tests` returns nothing. The `FileSystemWatcher`, the debounce `Timer` and the `CancellationTokenSource` are never released; process exit does it instead. **`:756` `OnFontsChanged()` is never called either**, and it is worse than dead: it raises a UI-bound event with no dispatcher marshalling, unlike `RaiseChanged`/`OnUi` at `:685`/`:730` which are careful about exactly that. Whoever calls it next gets "the calling thread cannot access this object" on a background thread — which, per the remarks at `:718-728`, is a failure mode this file has already been bitten by once.

**Recommended fix** Delete (a), (c), (e), (g). Either plumb a real token through (b) — the Open path is the one that needs a Cancel button for a 200 MB file — or remove the parameters. Narrow (d). Add `ArgumentException` to (f).

**Fix risk** Low.

---

### 18. `App.xaml.cs` describes a startup sequence it does not perform
**Severity** Low · **Confidence** Confirmed · **Category** B/D
**Location** `App.xaml.cs:119-175`

**What is wrong** The doc comment says `OnFirstRender` is *"Everything that was deliberately kept out of startup (Section 4.3, steps 7 to 11)"*. It performs step 7 and nothing else. Steps 8–11 are commented-out placeholders:
```csharp
// 8. Fonts: ... Phase 2
//    FontRegistry.StartBackgroundPreparation();
// 9. Recovery: offer anything a crash left behind.   Phase 8
// 10. Spell check for open editors.                  Phase 7
// 11. The recovery timer, and AutoSave if it is on.  Phase 8
Log.Debug("first frame complete; background preparation would start here");
```
The work is real and lives in `MainWindow.xaml.cs:685` and `MainWindow.Session.cs:98-121`. The log line says "would start here", which is false — it has already started, because `MainWindow` subscribes to `ContentRendered` before `App` does at `:94`.

**How it fails** Only a reader fails. But this is the file the project's own rules point at for the startup budget, and it now misdescribes the thing it exists to protect. A future session following the comment would add font work to `App` and get it twice.

**On the startup-path rule itself:** I checked `OnStartup` (`:30-97`) against Section 2.1 and it is clean — command line, `SingleInstance.Claim()` (one mutex, no pipe, no identity lookup: `PipeName`'s `UserKey` is a `Lazy` at `:85` precisely so `WindowsIdentity` is not read at startup), `AppPaths.Initialize()`, `Settings.Load`, theme, window. No font work, no registry, no WMI, no JSON beyond the settings file. The `Lazy<string> Key` at `:69` hashes the program directory, which is one SHA-256 over a short string. Nothing on that path does more than the rule allows.

**The ordering you asked about is confirmed and it does matter.** The three handlers are attached at `:62-64`, after `CommandLineOptions.Parse` (`:35`), `AppPaths.OverrideFontDir`/`Initialize` (`:46`/`:49`) and `SingleInstance.Claim()` (`:41`). Unprotected: a malformed command line, a `--fonts` path Windows will not accept, `AppPaths.Initialize()` failing to create or probe `data/`, and the mutex claim. `Claim` is wrapped in its own `catch (Exception)` at `:124` so it is safe; `AppPaths.Initialize` is the real exposure — a read-only or missing program folder would throw before any handler exists, giving the user the raw .NET crash box instead of the app's own message, and writing nothing to the log. Moving lines 62–64 to immediately after `base.OnStartup(e)` costs nothing measurable (three delegate subscriptions) and closes it. The only reason to keep them late is the `--font-licenses` early return at `:57-61`, which can simply unsubscribe or be left as is — handlers do no harm in a process that is about to exit.

**Recommended fix** Rewrite the comment to say where steps 8–11 actually live, delete the placeholder lines and the misleading `Log.Debug`, and move the handler attachment above line 35.

**Fix risk** Low.

---

### 19. `PasteFilter` is attached twice and again on every open; `Detach` removes one
**Severity** Low · **Confidence** Likely · **Category** F/D
**Location** `Editor\EditorView.xaml.cs:187` and `UI\MainWindow.xaml.cs:168` (both attach a new view); `Editor\EditorView.xaml.cs:183` `ReattachToNewDocument` (attaches again on every file opened into that tab); `Services\TabManager.cs:167` and `UI\MainWindow.xaml.cs:1166` detach once each.

**What is wrong** `PasteFilter.Attach` is `DataObject.AddPastingHandler(rtb, OnPasting)` — it registers against the **RichTextBox**, not the document. Replacing `rtb.Document` cannot remove it, so the justification in the `ReattachToNewDocument` remarks (*"Without this, opening a file silently turns off the paste filter"*) does not hold for the paste handler, whatever it may hold for the zoom and page view it also restores. Each attach adds another delegate; `RemovePastingHandler` removes one.

**How it fails** Open ten files into one tab and `OnPasting` runs eleven times per paste. It happens to be idempotent — the second call sees `FormatToApply` already downgraded to RTF and does nothing — so there is no visible symptom today, which is the only reason this is Low. It is an unbounded registration whose safety depends on an accident, and `TabManager.Remove` leaves handlers behind on a control it is discarding.

**Recommended fix** Attach once, in `EditorView`'s constructor or in `MainWindow.WireUpView`, not both; drop the `Attach` from `ReattachToNewDocument`. If the comment's claim is real, prove it with a test before relying on it.

**Fix risk** Low — but verify by test that a paste into a reloaded document is still filtered, since the comment asserts otherwise.

---

### 20. A forwarded path longer than 1,024 characters is dropped and both copies report success
**Severity** Low · **Confidence** Confirmed (from code) · **Category** E/K
**Location** `Services\SingleInstance.cs:320-331`

**What is wrong**
```csharp
if (line.Length <= maxLength) { files.Add(line); }
```
An over-long line is read and discarded with no `else`, no log, and no effect on the return value. Meanwhile the sending copy's `ForwardFiles` already returned `true` at `:174` and logged "handed 1 file(s) to the running copy", and `App.xaml.cs:77` shut it down.

**How it fails** The app manifest does declare `longPathAware` (`app.manifest:25`), so paths beyond 260 characters are reachable. Double-click a file in a deeply nested folder while a copy is running and **nothing happens at all** — no window change, no message, nothing in either log. The cap itself is right (this is data from another process); silently discarding is what is wrong.

**Recommended fix** `Log.Warn` the dropped line, and have `ReadBatch` report that it dropped something so the window can say "a file could not be opened because its path is too long".

**Fix risk** Low.

---

### 21. `FormatRegistry` hands out singleton handlers whose `Styles` are assigned from background threads
**Severity** Low · **Confidence** Confirmed (from code) · **Category** G
**Location** `Services\DocumentIo.cs:76` and `:139`, against `Core\Formats\FormatRegistry.cs:139` (`return format.Handler?.Value;` — a `Lazy`, so one instance per format for the process)

**What is wrong**
```csharp
if (handler is Core.Formats.Docx.DocxFormat docx) { docx.Styles = styles; }
```
This mutates process-wide shared state from whichever thread is opening or saving, immediately before handing the same object to `Task.Run`. Two concurrent `.docx` operations — an open in one tab while AutoSave writes another — write and read the field with no synchronisation.

**How it fails** In practice benign: `_styles` is a single instance for the window, so both writers store the same reference. It becomes a real bug the moment per-document style sheets exist, or a second window, and it will be very hard to find then. There is no memory barrier, so on ARM64 a reader could in principle see a stale reference.

**Recommended fix** Pass the style sheet as a parameter to `Read`/`Write` rather than as handler state, or make the registry hand out a fresh handler per call.

**Fix risk** Medium — it changes `IFormatHandler`'s shape and every implementation.

---

### 22. Smaller items worth one line each
**Severity** Low/Info · **Confidence** Confirmed unless noted · **Category** mixed

- `Fonts\FontRegistry.cs:556-583` — double-checked locking on `_windowsFamilies` with no `volatile` and no `Volatile.Read`. Safe on x64; on ARM64 (a Surface is a plausible target for a portable app) a reader can observe a non-null reference to a partially published `HashSet`. (Suspected — I could not test on ARM.)
- `Fonts\FontRegistry.cs:83`, `:86` — static events. `MainWindow.xaml.cs:683-684` subscribes instance handlers and nothing ever unsubscribes. One window, so the leak is bounded at one object; it still means the window can be resurrected by a background font pass after it closes, and `OnUi` only checks the *dispatcher's* shutdown state, not the window's.
- `Fonts\FontRegistry.cs:384-417` `Resolve` — `new FontFamily(name)` is allocated per call for any Windows font, and `FlowBuilder.cs:488` calls it once per run. A 10,000-run document allocates 10,000 `FontFamily` objects plus 10,000 `WindowsFamilies().Contains` lookups on the open path. A `ConcurrentDictionary<string, FontFamily>` cache beside `LatinByFamily` would remove it. (Optimization.)
- `Fonts\FontRegistry.cs:146-149` — `Run`'s `catch (Exception)` logs `OperationCanceledException` from `:180` as `Log.Error("the font index could not be loaded")`. Normal shutdown writes an error to the log.
- `Fonts\FontRegistry.cs:700-702` — `_ = Task.Delay(...).ContinueWith(...)` discards the continuation task; any throw inside becomes an unobserved task exception. Harmless given `App.xaml.cs:215`, but it is the pattern that handler exists to catch.
- `Services\Recovery.cs:128` — `_timer.Tick += (_, _) => ...` is an anonymous lambda; `Stop()` at `:137` stops the timer but cannot unsubscribe it. Fine because the timer is discarded, unlike `AutoSave.Stop` at `:84` which does it properly — an inconsistency between two near-identical classes.
- `Services\StartupTimer.cs:28` — `DateTime.Now - process.StartTime`, both local time. An NTP correction or a DST boundary during the first second yields a nonsense or negative startup figure, which is then quoted in Help ▸ About and the log. `DateTime.UtcNow - process.StartTime.ToUniversalTime()` is the same cost.
- `Services\DocumentSession.cs:23-25` — `_untitledCount` is a non-atomic `++` on a static, and never resets. Single-threaded today; "Untitled 47" after a long session is the intended behaviour, so this is Info only.
- `Formats\RtfFormat.cs:136` — `GuessStyleNames` iterates `document.Blocks.OfType<WpfParagraph>()`, so paragraphs inside tables, lists and sections never get a style name. They survive (`StyleSheet`'s indexer at `:88` maps null and unknown names to Normal), but a heading inside a table cell silently loses its style on RTF open where the same heading at top level keeps it.
- `Formats\RtfFormat.cs:71` — `Load` catches only `ArgumentException` from `range.Load`. WPF's RTF converter can also throw `XamlParseException`, `InvalidOperationException` and `OutOfMemoryException` on malformed input; those escape to the UI thread. The `{\rtf` sniff at `:100` is a good guard against the *wrong-format* case and does nothing for the *malformed-RTF* case, which is the one Section 7.5 is about.
- `Formats\RtfFormat.cs:109` — `input.Read(header)` assumes a single read fills five bytes. True for `FileStream`, not guaranteed in general; `ReadExactly` is the correct call.
- `Services\FileOps.cs:79` — the temp name adds 37 characters to the target's. With `longPathAware` set this rarely bites, but when it does, `Explain` at `:196` tells the user *"The path to {name} is too long for Windows. Try a shorter name"* about a path that is perfectly legal. The message blames the user for the implementation's overhead.
- `Services\FileOps.cs:112-115` — `if (!File.Exists(path)) File.Move(temp, path);` is a TOCTOU window; another process creating the file in between makes the save fail rather than overwrite. Conservative, so arguably correct, but undocumented.
- `Bridge\FlowBuilder.cs:124` — an unrecognised IR block type throws `InvalidOperationException` on the UI thread mid-open rather than being skipped with a warning like every other unrepresentable thing in this file.
- `Bridge\FlowBuilder.cs:623` — `new MemoryStream(image.Data, writable: false)` is never disposed. Harmless (no unmanaged resource, and `OnLoad` has already consumed it), noted only because it reads as a leak.
- `Bridge\FlowWalker.cs:387-395` — the `ImagePayload` branch of `WalkImage` uses `image.Width`/`image.Height` with no fallback to the bitmap's own size, while the re-encode branch at `:430-434` does have that fallback. A payload image with a zero width round-trips as 0 × 0; I confirmed this by harness (`zeroimage: 0 x 0`). Only reachable from IR that already said zero, so it is a latent asymmetry rather than a live bug.
- `Bridge\FlowWalker.cs:652` — `solid.Color.A == 0` maps transparent to "no colour", so any partial alpha is silently flattened to opaque on save.

---

## Checked and clean

Things I tried to break and could not.

- **The startup path against Section 2.1.** `App.OnStartup` lines 30–97, read against every method it calls. `SingleInstance.Claim` touches one mutex; `PipeName`/`UserKey` are `Lazy` (`:69`, `:85`) specifically so `WindowsIdentity.GetCurrent()` and the SID lookup stay off the startup path and only a second copy pays for them. No font work, no `Fonts.SystemFontFamilies`, no registry, no WMI, no file read beyond `settings.json`, no reflection-based JSON (`SettingsJson` is source-generated). The theme merges one dictionary. I could not find anything on that path that does more than the rule allows.
- **The recovery lock design.** I went looking for the hole in "a folder whose lock file can be opened is a folder whose owner is gone" and did not find one. `FileShare.None` at `Recovery.cs:90`, the open-to-test at `:413-420`, the missing-lock-file case treated as abandoned at `:406`, and `IsOurs`/`SamePath` (`:316-331`) skipping this run's folder by normalised full path are all consistent. `UnauthorizedAccessException` returning `false` at `:428` is the right answer for another user's folder. `TidyEmptyAbandonedFolders` (`:276`) correctly refuses to delete any folder containing one readable document (`:294`). The one failure mode I expected — a killed process leaving a folder for ever — is the one that method exists for.
- **`--measure-startup` leaving recovery folders behind.** I expected a leak: `Application.Shutdown()` does not raise `Window.Closing`, so `EndSessionCleanly` (`MainWindow.Session.cs:637`, called only from `MainWindow.xaml.cs:1172`) never runs for the five measurement launches `build.ps1` does. It does leak a folder per run — and `TidyEmptyAbandonedFolders` cleans exactly that case at the next launch. Covered by design.
- **The RTF save path.** I specifically checked whether the format that bypasses `DocumentIo` also bypasses the atomic write. It does not: `MainWindow.Files.cs:444-453` (`WriteRtf`) goes through `FileOps.AtomicWrite` with `keepBak`, same as every other format.
- **Hyperlink scheme handling.** `FlowBuilder.BuildHyperlink` (`:585`) sets `NavigateUri` for any scheme, which looked like a Section 7.5 hole until I found `Editor\LinkSupport.cs:27` (`SafeSchemes = ["http", "https", "mailto"]`) and `:343` gating navigation. Building the URI is not navigating it; the confirmation is where it should be.
- **`SingleInstance`'s pipe security.** The name carries both the program-folder hash and the user's SID (`:83`), the ACL grants that user alone (`:344-357`), the fallback at `:368` is logged rather than silent, and `ReadBatch` caps count and length. `MainWindow.Session.cs:596` then re-checks `Path.IsPathFullyQualified && File.Exists` before opening anything. This is careful work and I could not find a way through it.
- **`StyleSheet`'s indexer with a null or empty name.** I expected `KeyNotFoundException` from `FlowWalker.cs:201` and `RtfFormat.cs:158` for paragraphs with no style name. `StyleSheet.cs:88` handles null and unknown by falling back to Normal. Clean.
- **`AutoSave.Check`** (`AutoSave.cs:186-238`). Every branch traced: no path, unwritable format, lossy format, read-only, changed-on-disk. It is a pure function of the session plus the IR, declines in all the right places, and the division of labour it claims with recovery holds — every document it refuses still gets a recovery copy. The `_busy` guard in `SaveAsync` does stop plain timer re-entrancy (see finding 15 for the dialog gap).
- **`FileOps.AtomicWrite`'s happy path and its write-failure path.** The `Flush(flushToDisk: true)` is inside the `using` and before the `Swap`, which is the correct order. If `writeContent` throws, C#'s `using` disposes the stream before the enclosing `catch` runs, so `TryDelete(temp)` at `:104` is not fighting an open handle. `File.Replace` with `ignoreMetadataErrors: true` preserves the original's creation time and ACLs, which plain delete-and-move would not. Findings 4 and 5 are about `Swap`'s two catch clauses, not about this.
- **`FlowWalker`'s decoration and background walks** (`:578`, `:602`). The reasoning about `TextDecorations` and `Background` not inheriting but rendering as though they do, and the walk stopping at `Hyperlink`, is correct and well argued; I tried to construct a case where it reports the wrong answer and could not.
- **`TabManager`.** `Remove` (`:149`) takes the view out of the visual tree, detaches the paste filter and nulls `Document`; `Cycle` (`:222`) wraps correctly at both ends including the negative case (`((index - 1) + count) % count`); `Move` (`:196`) bounds-checks both indices. `Activate` on a session not in `_tabs` returns quietly rather than throwing. No off-by-one found.

---

## Not verified

- **Finding 5 on FAT32.** I proved `File.Replace` never throws `PlatformNotSupportedException` on this machine across five failure modes, and that exFAT supports it fine. I have no FAT32 volume. What would settle it: format a stick FAT32, save a document to it, and read the log. If `File.Replace` succeeds there too, the fallback is dead *and* unnecessary and should simply be deleted.
- **Finding 3's sibling in `UseEmbedded`.** I did not forge a corrupt embedded font to confirm `GetTypefaces()` throws `FileFormatException` rather than returning an empty collection. A hand-truncated `.ttf` inside a `.docx` would settle it in minutes.
- **Finding 7.** I reasoned it from `maxNumberOfServerInstances: 1` and the delay-free retry loop but did not run two copies with the first one blocked. Launch a copy under a debugger, break it, launch a second, and watch Task Manager.
- **Finding 13's reach.** Whether the absolute `Bold`/`Italic` values actually land as `<w:b/>` in the saved `.docx` depends on `DocxWriter`'s own style comparison, which is outside my batch. Save a document with a Heading 1 and unzip it.
- **`FlowWalker`'s own stack ceiling.** It survived 800 levels, the deepest tree `FlowBuilder` will produce. Testing it independently needs a FlowDocument built without the builder.
- **Finding 22's ARM64 item.** Untestable here.
- **Whether `ReattachToNewDocument`'s claim about the paste filter is true at all** (finding 19). The comment asserts that replacing `rtb.Document` detaches the handler; the API shape says otherwise. A test that opens a second file into one tab and then pastes XAML would settle it either way.

---

### On your four context items

1. **Confirmed, and worse than the Core cases.** `FlowBuilder` has no depth cap and dies between 800 and 1,000 nested tables — below both your Core numbers, so it fires first. The overflow is inside WPF's own tree walk, not `FlowBuilder`'s frames, which matters for the fix. `FlowWalker` is equally uncapped in four places. `DocxReader.ReadBlocks` → `ReadTable` → `ReadBlocks` is the uncapped feeder.
2. **Both confirmed from my side.** `Keep = 20` / literal `10` / setting `10`; `SuppressSaveWarning` has one reference repo-wide and the real state is a never-persisted static. Plus one you had not named: `FontRegistry.RecentlyUsed` is session-only while its sibling `Settings.RecentCharacters` persists.
3. **Found several.** The sharpest is finding 5 — a `catch (PlatformNotSupportedException)` that cannot fire on Windows, guarding the USB-stick fallback the comment says matters most. Also `Recovery.cs:202`'s four unreachable catch clauses and `DocumentIo`'s entire cancellation plumbing, which every caller feeds `CancellationToken.None`.
4. **Half right, and I would not hold `FileOps` up as the example yet.** The flush is real and correct, the temp cleanup covers every throwing path, and `File.Replace` is the right primitive. But `Swap` has a clause that reports a save that did not happen and lets the caller discard the user's changes (finding 4), and a dead fallback for the medium this product is designed for (finding 5). `Settings.Save` should route through `AtomicWrite` — after those two are fixed, not before.
