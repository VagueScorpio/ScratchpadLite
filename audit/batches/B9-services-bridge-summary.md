# Services / Bridge / Formats / Fonts / App batch — 19 files, 5,427 lines
17 findings. Seven were PROVED BY EXECUTION with a harness built outside the project
(named `ScratchpadLite.App.Tests` so `InternalsVisibleTo` reached `FlowBuilder`/`FlowWalker`).

## CRITICAL 1 — FlowBuilder dies at 800-1,000 nested tables, on the UI thread, during open
Measured:

    deepbuild  800  OK (1 blocks)      exit=0
    deepbuild 1000  Stack overflow.    (process killed)
    deepbuild 1200  Stack overflow.

**Lower than my own measurements** (TxtFormat.Flatten 2,000; IrFeatures.Scan 2,000-4,000), so this
is the FIRST thing that fires on a hostile document — and it fires on the UI thread during open.
Process terminated; `DispatcherUnhandledException`, `AppDomain.UnhandledException` and
`SaveEverythingForRecovery` (`App.xaml.cs:62-64`, `:235`) never run, so every other tab's unsaved
work goes with it. No dialog, no log line.

Sharpest detail: the overflow frames are NOT FlowBuilder's own —

    System.Windows.FrameworkElement.FindImplicitStyleResource
    System.Windows.TreeWalkHelper.InvalidateOnTreeChange
    System.Windows.FrameworkContentElement.ChangeLogicalParent
    System.Windows.Documents.TextContainer.InsertElementInternal

`wpfCell.Blocks.Add(block)` recurses inside WPF, so a fix cannot rely on FlowBuilder's own frame
budget — the cap must stop the tree being built at all. Uncapped siblings: `FlowBuilder.cs:115`,
`FlowWalker.cs:117`, `:166`, `:265`, `:343`, `:373`. FlowWalker survived 800 (the deepest the
builder will produce) so its own ceiling is unmeasured; it sits on the recovery and AutoSave paths.

## HIGH 2 — A run with font size <= 0 crashes the open (reproduced)
    THREW System.ArgumentException: '0' is not a valid value for property 'FontSize'.
    THREW System.ArgumentException: '-53.33333333333333' is not a valid value...
`FlowBuilder.cs:499`, sibling `:551`. Third independent sighting (Core B1 F6, DOCX F5, this).
Fix at the IR boundary: `Math.Clamp(sizePt, 1, 1638)` in `IrNormalizer`.

## HIGH 3 — A corrupt image throws FileFormatException, which the catch filter misses (reproduced)
`FlowBuilder.cs:644` catches `NotSupportedException or ArgumentException or IOException`. WPF's
decoder throws `System.IO.FileFormatException`, which derives from `FormatException`, NOT
`IOException`.
    THREW System.IO.FileFormatException: The image format is unrecognized.
Escapes BuildImage, escapes Build, crashes the open. The method's own comment at `:646` says
dropping an undecodable image "keeps the document openable" — it does not.
`DocumentIo.cs:195` already names `FileFormatException`, so the project knows the type; the bridge
was not updated. Sibling (Suspected): `FontRegistry.cs:334` has the identical gap around
`GetTypefaces()`.

## HIGH 4 — FileOps.Swap can report a save that did not happen
This answers my question about whether FileOps is the good example. **It is better than
`Settings.Save` — real `Flush(flushToDisk: true)` at `:97`, real `TryDelete(temp)` at `:104`,
`File.Replace` with `ignoreMetadataErrors` — but it is NOT correct.**

    catch (IOException) when (!File.Exists(temp))
    {
        // "Replace reported a failure but the temporary file is gone, which
        //  means it got far enough. Nothing to undo."
    }

"The temp file is gone" does not mean "it got far enough". Antivirus quarantine, a sync client, a
cleaner, or ReplaceFile failing after consuming the temp all land here. The exception is swallowed
and `AtomicWrite` returns NORMALLY. `SaveAsync` then sets `LastSavedIr`, `OpenedStamp`,
`IsDirty = false`, `BakWritten = true`. The asterisk disappears, the exit prompt will not ask, the
recovery copy is discarded — and the file still holds the OLD content. Status bar says "Saved."
**Silent total loss of the edit while the UI says it worked.**

## HIGH 5 — The USB-stick fallback in FileOps.Swap is dead code on Windows
The fallback is behind `catch (PlatformNotSupportedException)`. On Windows `File.Replace` maps every
failure through `Win32Marshal` to `IOException`/`UnauthorizedAccessException` — never
`PlatformNotSupportedException`, which is the Unix implementation's. The comment says "a portable
app lives on USB sticks, so the fallback matters". It matters and it cannot run.
Probed `File.Replace` on this machine, including a real exFAT volume:

    same-volume, dest exists:         OK
    dest missing:                     FileNotFoundException (0x80070002)
    cross-volume to P:\ (exFAT):      FileNotFoundException (0x80070002)
    dest read-only:                   UnauthorizedAccessException (0x80070005)
    dest locked:                      IOException (0x80070020)
    P:\ in-volume Replace:            OK

Not one `PlatformNotSupportedException`. exFAT supports ReplaceFile fine, so the named scenario is
partly imaginary — but FAT32 and some SMB/WebDAV redirectors are not, and there the save simply
fails with a raw Win32 string, no .bak and no fallback. Honest gap: could not mount FAT32.

## HIGH 6 — Two font passes concurrently over one unsynchronised Dictionary the UI enumerates
Independently corroborates the font-pipeline inspector's finding 1, and adds two things.
(a) `FontRegistry.cs:98` and `:120-121` both assign `_work = work` **without cancelling or disposing
the previous token source**; the old thread keeps running. (b) The `FileSystemWatcher` debounce at
`:677` calls `Reload()` from a thread-pool thread, so two `CheckFolder` passes can both mutate
`_index` and both call `_index.Save(...)`. (c) `FontIndex.Entries` is a LIVE view
(`_byPath.Values`), and `FontReport.Load()` enumerates it on the UI thread.
Telling detail: `Gate` guards `FolderFamilies`, `EmbeddedFamilies` and `RecentlyUsed` meticulously —
and `_index`, the one thing a background thread rewrites wholesale, is outside it.

## HIGH 7 — A second launch that cannot reach the first spins a thread at 100% forever
`App.xaml.cs:85` lets a second copy show its own window when the first does not answer in three
seconds. That window calls `StartListening`, but the pipe allows ONE server instance and the first
copy owns it, so `CreateServer()` throws `IOException` immediately. `Listen` catches, logs a
warning, and loops straight back with **no delay, no attempt limit, no back-off**
(`SingleInstance.cs:280-288`). One core pegged for the life of the process, plus a `Log.Warn` per
iteration — a log growing megabytes a second. `ForwardFiles` at `:149-185` has a smaller version.

## HIGH 8 — Auto table columns round-trip to zero width (reproduced)
    built columns:      133.33333333333331, Auto
    walked ColWidthsPt:  99.99999999999999, 0
    rebuilt columns:    133.33333333333331, 0
`FlowWalker.cs:275-281` records a non-absolute column as `0` and only discards the list when EVERY
column is 0; `FlowBuilder.cs:362-367` reads `0` as an absolute zero. A table mixing a fixed column
with an auto one reopens with the auto column zero pixels wide — its text gone from view. Also goes
through the recovery file. **The round-trip test cannot catch it**: walking the collapsed table
produces 0 again, so builder and walker agree with each other on a wrong answer — the exact trap
CLAUDE.md names under "Measure rather than assume". One-line fix: treat `<= 0` as `GridLength.Auto`.

## MEDIUM 9-17, abbreviated
9  Recovery: `EditedSinceRecoveryWrite = false` is set BEFORE the write is attempted, the write is
   fire-and-forget, and `Recovery.WriteFile` catches everything and logs. A transient disk hiccup
   silently disarms the safety net for that tab until the user types in it again. Two ticks can also
   have two writes in flight for the same `{id}.json`, so the OLDER snapshot can win.
   `LastRecoveryWriteUtc` is set before the write starts — it records an intention, not a fact.
10 `RecentFiles.Remove` writes the live file directly with `File.WriteAllText` — no temp, no rename,
   no flush. `Add` uses temp-and-rename but with no flush and no temp cleanup on failure.
   `FileOps.AtomicWrite` is three files away and unused. Same pattern in `Settings.Save`,
   `FontIndex.Save`, `FontCache.Store`.
11 **Nothing ever sweeps the temp files a crash leaves beside the user's documents.** `AtomicWrite`
   correctly puts the temp next to the target; if the process dies between flush and swap it stays.
   Every crash during a recovery write (15-120 s), an AutoSave (2 min) or a manual save leaves a
   `MyLetter.docx.a1b2c3….tmp`. `Recovery.TidyEmptyAbandonedFolders` exists because the authors
   thought this through for `data/recovery`; the same reasoning was not applied to save temps.
12 `FlowWalker.WalkInlines` (`:325-376`) has no default case and no log: `AnchoredBlock`
   (Figure/Floater) and a non-Image `InlineUIContainer` vanish silently. `WalkBlocks` at least
   `Log.Debug`s a skipped `BlockUIContainer`; the inline path writes nothing at all.
13 Bold and italic are written as direct formatting on every run, contradicting the class's own
   stated contract (`FlowWalker.cs:486-487`). Honest root cause: `CharStyle.Bold` is a non-nullable
   `bool` and cannot express "inherited", so the walker has no way to be right.
14 `Printing.FindPdfPrinter` returns a `PrintQueue` whose `LocalPrintServer` the `using` disposes on
   return, never disposes the match, and never disposes the queues after it. Handles accumulate per
   PDF export in an app meant to be left open.
15 `_busy` is checked at `Files.cs:279` and set at `:331`, with three modal dialogs in between — and
   a modal dialog pumps the dispatcher. Independently found by the UI inspector too. Credit noted:
   `_busy` DOES stop the plain re-entrancy case.
16 Three numbers for "recent files" (setting 10, `Keep = 20`, literal `Load(10)`) — third
   independent confirmation. **New**: `FontRegistry.cs:69` keeps `RecentlyUsed` (last eight font
   families, Section 6.7) in a static list that is never persisted, while its sibling
   `Settings.RecentCharacters` IS. Same kind of state, same kind of picker, opposite treatment —
   and the one that is lost is the one the user touches most.
17 Guards that can never fire (the pattern I asked it to hunt):
   (a) `Recovery.cs:202-204` — four of six catch clauses unreachable, because `FileOps.AtomicWrite`
       converts everything to `SaveException` first.
   (b) `DocumentIo`'s cancellation is inert: `ReadAsync`/`WriteAsync` take a token, and **every call
       site passes `CancellationToken.None`**, so the dedicated `catch (OperationCanceledException)
       { throw; }` at `:100` is dead.
   (c) `FileOps.cs:102`'s blanket catch would turn a cancellation into "could not be saved" —
       unreachable only because of (b).
   (d) `SessionFiles.cs:58` catches bare `Exception` for a JSON write, hiding programming errors.
   (e) `Printing.cs:129`, `:156` list `PrintQueueException` beside its own base class.
   (f) `AutoSave.cs:246` / `FileOps.cs:217` catch IO around `new FileInfo(path)`, which throws
       `ArgumentException` for a malformed path — reachable from a path out of a recovery file.
