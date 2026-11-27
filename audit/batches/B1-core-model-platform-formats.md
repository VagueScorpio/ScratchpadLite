# Independent Inspector — audit of `ScratchpadLite.Core` Model / Platform / Formats (batch 1)

## Files read

| File | Lines | Status |
|---|---|---|
| `src/ScratchpadLite.Core/Model/Ir.cs` | 113 | FULLY READ |
| `src/ScratchpadLite.Core/Model/IrComparer.cs` | 161 | FULLY READ |
| `src/ScratchpadLite.Core/Model/IrJson.cs` | 97 | FULLY READ |
| `src/ScratchpadLite.Core/Model/IrNormalizer.cs` | 508 | FULLY READ |
| `src/ScratchpadLite.Core/Model/StyleSheet.cs` | 211 | FULLY READ |
| `src/ScratchpadLite.Core/Model/Units.cs` | 29 | FULLY READ |
| `src/ScratchpadLite.Core/Platform/AppPaths.cs` | 125 | FULLY READ |
| `src/ScratchpadLite.Core/Platform/CommandLine.cs` | 74 | FULLY READ |
| `src/ScratchpadLite.Core/Platform/Log.cs` | 101 | FULLY READ |
| `src/ScratchpadLite.Core/Platform/Settings.cs` | 174 | FULLY READ |
| `src/ScratchpadLite.Core/Formats/IFormatHandler.cs` | 88 | FULLY READ |
| `src/ScratchpadLite.Core/Formats/FormatRegistry.cs` | 287 | FULLY READ |
| `src/ScratchpadLite.Core/Formats/Limits.cs` | 137 | FULLY READ |
| `src/ScratchpadLite.Core/Formats/TxtFormat.cs` | 341 | FULLY READ |
| `src/ScratchpadLite.Core/Formats/PageFacts.cs` | 92 | FULLY READ |
| `src/ScratchpadLite.Core/Formats/IrFeatures.cs` | 124 | FULLY READ — **extra file**, not on the assigned list, in the same folder; read because the assigned files hand it the IR |

**Deviations from the assigned list:** every file named exists. `Formats/` also contains `IrFeatures.cs` (above) and three subfolders (`Docx/`, `Markdown/`, `Odt/`) that were not assigned; I read only the specific lines of those, and of `src/ScratchpadLite.App/`, needed to confirm or refute findings (cited inline). No file was modified.

**Material fact that changes how several findings should be weighted:** `IrComparer` has **zero** references in `src/` — it is used only by the test projects. Of `IrNormalizer`, only `NormalizeColor` is used in production; `Normalize`, `NormalizeLink`, `NormalizeInlines` and `Describe` are test-only. `PageFacts`, `IrFeatures`, `TxtFormat`, `Limits`, `Settings`, `Log`, `AppPaths`, `StyleSheet` and `FormatRegistry` are all on live paths.

---

## Findings

### F1. The .txt BOM setting does nothing, and the BOM branch in `TxtFormat.Write` is unreachable
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: D (dead code / setting never read) + B
- **Location**: `src/ScratchpadLite.Core/Formats/TxtFormat.cs:131-136` and `:107`; `src/ScratchpadLite.Core/Platform/Settings.cs:97`; UI at `src/ScratchpadLite.App/UI/Dialogs/Preferences.xaml.cs:126` and `:227`
- **What is wrong**: `Write` decides whether to emit a BOM from `doc.Meta[EncodingKey].Equals("utf-8-bom")`. The only writer of that key is `Read`, at line 107, which stores `encoding.WebName` — i.e. `"utf-8"`, `"utf-16"`, `"windows-1252"`. The literal `"utf-8-bom"` appears **nowhere else in the repository** (grepped `*.cs`, `*.md`, `*.json`). `withBom` is therefore always `false`. Separately, `Settings.TxtWriteBom` is displayed and saved by the Preferences dialog and read by **nothing** — the save path never consults it, and no other code in `src/` emits a UTF-8 preamble for text (`UTF8Encoding` grep: only `SingleInstance`, `MarkdownFormat` (false), and this file).
- **How it fails**: Open a UTF-8 .txt that has a BOM, save it: the BOM is gone. Tick "write a BOM in .txt files" in Preferences: nothing changes, now or after a restart. Both are silent.
- **Evidence**: `TxtFormat.cs:107` `[EncodingKey] = encoding.WebName;` vs `TxtFormat.cs:132` `name.Equals("utf-8-bom", …)`. Grep for `utf-8-bom` returns exactly one hit — the comparison itself.
- **Recommended fix**: Decide which contract you want. Either (a) have `Read` store `"utf-8-bom"` when it consumed a BOM (line 272-275) so the round trip preserves it, **and** pass `Settings.TxtWriteBom` into `WriteOptions` so the preference applies to new files; or (b) delete `TxtWriteBom` and the checkbox. Half of each is what exists now.
- **Fix risk**: Low. Changing the stored meta value touches `FormatTests.cs:232` (asserts `LineEndingKey` only, so probably unaffected) and the session meta round trip at `MainWindow.Files.cs:202` / `MainWindow.Session.cs:290`.

### F2. A missing embedded style sheet kills the process at startup, and the comment says it cannot
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: A + E (comment contradicts code)
- **Location**: `src/ScratchpadLite.Core/Model/StyleSheet.cs:172-191` (catch at 183), `:193-197` (`EmbeddedStream`), `:71` (`static Default`)
- **What is wrong**: `LoadEmbedded` catches **only** `JsonException`. `EmbeddedStream()` throws `InvalidOperationException` when `GetManifestResourceStream` returns null. That call happens inside the initializer of `static StyleSheet Default`, so the exception escapes as a `TypeInitializationException` the first time anything touches the type — and once a type initializer has failed, every later access rethrows for the life of the process.
- **How it fails**: Any build or packaging change that breaks `LogicalName="ScratchpadLite.Core.default-styles.json"` (`ScratchpadLite.Core.csproj`) produces an `.exe` that dies on launch instead of running with built-in defaults. The comment at lines 184-186 states the opposite intent: *"A broken embedded resource is a build problem, not a user problem, so it must not take the app down at startup."* It guards the parse, not the absence. `LoadOrDefault`'s catch filter (line 141) does not list `InvalidOperationException` either, so it cannot absorb it on the way through.
- **Evidence**: `?? throw new InvalidOperationException(...)` at `:195` is reachable from `LoadEmbedded` at `:176`, outside the `catch (JsonException)` filter at `:183`.
- **Recommended fix**: Widen the filter in `LoadEmbedded` to `catch (Exception ex) when (ex is JsonException or InvalidOperationException)`, log, and fall through to the existing one-style fallback at `:190`. Keep the throw in `EmbeddedStream` for `WriteDefaultIfMissing`'s benefit.
- **Fix risk**: Low.

### F3. `.docx` is never checked against the archive limits at all
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: I
- **Location**: `src/ScratchpadLite.Core/Formats/Limits.cs:50-82` (`CheckZip`, the only entry-count / total-size / ratio / entry-name gate); callers: `Odt/OdtReader.cs:41` and `Fonts/ZipFontSource.cs:82` **only**. `Docx/DocxReader.cs:47` opens the package with no such call.
- **What is wrong**: CLAUDE.md and the blueprint's Section 7.5 say every opened document gets "size and traversal limits on every archive entry". For `.docx` none of `MaxZipEntries`, `MaxUncompressedBytes`, `MaxCompressionRatio` or `CheckEntryName` is ever applied: `WordprocessingDocument.Open(input, isEditable: false)` hands the whole zip to the Open XML SDK. The only guard on that path is `Limits.CheckFileSize(path)` at `src/ScratchpadLite.App/Services/DocumentIo.cs:86`, which caps the **compressed** file at 200 MB.
- **How it fails**: A 5 MB `.docx` whose `word/document.xml` inflates to several GB is accepted and parsed into the SDK's DOM until memory is exhausted. A `.docx` with 200,000 parts hits no entry cap.
- **Evidence**: `grep -rn "Limits.CheckZip" src/` returns two call sites, neither in `Formats/Docx/`.
- **Recommended fix**: Call `Limits.CheckZip` on a `ZipArchive` over the same stream before handing it to the SDK (rewind after), or move the guard into `DocumentIo` for every zip-backed format. Also worth asserting the gap or the fix in a test, since the claim is a documented promise.
- **Fix risk**: Medium — opening a `ZipArchive` over the stream first, then rewinding for the SDK, needs a seekable stream; `DocumentIo` passes `File.OpenRead`, which is seekable.

### F4. The zip-bomb guards are computed from attacker-supplied metadata
- **Severity**: High
- **Confidence**: Confirmed for the mechanism; Likely for end-to-end exploitation (I did not craft a file)
- **Category**: I
- **Location**: `src/ScratchpadLite.Core/Formats/Limits.cs:61-81`; same pattern at `Formats/Odt/OdtReader.cs:176` and `Formats/Docx/DocxReader.cs:188`, both `CheckDecodedFontSize(entry.Length)` followed by an uncapped `CopyTo`
- **What is wrong**: `entry.Length` and `entry.CompressedLength` are read from the zip's central directory — fields the author of a hostile file writes. `.NET`'s read-mode entry stream does not enforce the declared uncompressed length; it inflates whatever deflate data is present. A file that declares `Length = 0` passes the running total check (line 66), passes the ratio check (line 74-75, `0 / n = 0`), and still inflates to gigabytes when opened. Two smaller holes in the same block: `entry.CompressedLength > 0` skips the ratio test entirely for an entry declaring zero compressed bytes, and `entry.Length / entry.CompressedLength` is integer division, so a true ratio of 200.9 computes as 200 and is not `> 200`.
- **How it fails**: `OdtReader.cs:176` checks the declared size and then does `stream.CopyTo(buffer)` into a `MemoryStream` with no cap; `Load(zip, "content.xml")` streams into an `XDocument` DOM with no cap. Opening the file consumes memory until `OutOfMemoryException`.
- **Evidence**: `Limits.cs:65` `total += entry.Length;` and `:75` `entry.Length / entry.CompressedLength` — both metadata; nothing counts bytes actually produced.
- **Recommended fix**: Add a counting/limiting wrapper to `Limits` (e.g. `Limits.OpenGuarded(ZipArchiveEntry, long cap)` returning a stream that throws `FileTooLargeException` past `cap`) and route every `entry.Open()` through it. Keep the metadata checks as a cheap pre-filter, but stop treating them as the limit.
- **Fix risk**: Medium — touches every archive read site (`OdtReader`, `DocxReader`, `ZipFontSource`, font decoders).

### F5. Nothing limits table nesting, and five production recursions walk it
- **Severity**: High
- **Confidence**: Likely (mechanism confirmed; I did not build the file to prove the crash point)
- **Category**: A
- **Location**: production: `Formats/PageFacts.cs:62-91` (`CollectFonts`), `Formats/IrFeatures.cs:33-62` (`Scan`), `Formats/TxtFormat.cs:162-233` (`Flatten` → `Flatten(cell.Blocks)` at `:214`), `Formats/Docx/DocxReader.cs:237/256/539` (`ReadBlocks` ⇄ `ReadTable`), `Formats/Odt/OdtReader.cs:265`. Test-only but same shape: `Model/IrNormalizer.cs:70-123` and `:394`, `Model/IrComparer.cs:36/101`.
- **What is wrong**: Every walk over `Block`/`Cell` is plain recursion with no depth parameter and no cap. The only depth guards in the codebase are for *style inheritance* (`Docx/StyleResolver.cs:106`, `Odt/StyleTable.cs:247`, both `depth > 16`) and for charstrings (`Fonts/Type1/CharStringConverter.cs:101`) — nothing for document structure.
- **How it fails**: A `.docx` or `.odt` with thousands of nested `<w:tbl>` elements overflows the stack during read (`DocxReader.ReadBlocks`) or during any later pass (`CollectFonts` runs immediately after, at `DocxReader.cs:69`). `StackOverflowException` cannot be caught in .NET — the process is terminated by the runtime. The user loses every unsaved tab, and the crash handlers registered at `App.xaml.cs:62-64` never run, so nothing reaches the log.
- **Evidence**: `grep -rni "maxdepth|MaxNest|MaxTableDepth" src/` finds no structural depth limit; `DocxReader.cs:256` `blocks.Add(ReadTable(table, context));` and `:539` `ReadBlocks(cell, context)` close the loop.
- **Recommended fix**: Cap nesting at read time — thread a `depth` through `ReadBlocks`/`ReadTable` in both readers, refuse past (say) 32 with a warning, since Word's own ceiling is far lower. That one fix protects all the downstream walkers. Belt and braces: give the IR walkers an explicit depth parameter too.
- **Fix risk**: Medium — signature changes in two readers; the IR-side walkers can follow later.

### F6. A run size of zero or less from a document reaches `FontSize` unguarded
- **Severity**: High
- **Confidence**: Likely (WPF's `FontSize` validate callback rejects non-positive values; I did not run it)
- **Category**: A (hostile/malformed input)
- **Location**: produced by `Formats/Docx/StyleResolver.cs:284-288` and `Formats/Odt/StyleTable.cs:325-328`, carried in `Model/Ir.cs:21` (`CharStyle.SizePt`), consumed at `src/ScratchpadLite.App/Bridge/FlowBuilder.cs:499` and `:551`
- **What is wrong**: `StyleResolver` accepts any `w:sz` that `double.TryParse` accepts — `0`, `-48`, `1e308` — and stores `halfPoints / 2` with no range check; ODT does the same for `fo:font-size`. `FlowBuilder` guards the **paragraph** case (`if (style.SizePt > 0)` at `FlowBuilder.cs:494`) but not the two **run** cases: line 499 `run.FontSize = Units.PointsToDips(size);` and line 551 `run.FontSize = Units.PointsToDips(baseSize) * VerticalShrink;`. The existing guard 5 lines earlier is the evidence that the author knew the check was needed.
- **How it fails**: Open a `.docx` containing `<w:sz w:val="0"/>` on a run (real-world generators do emit this, so it is not only a hostile case): `Math.Abs(0 - 11) > 0.001` is true, `run.FontSize = 0` throws `ArgumentException`, and the open fails with an unexpected-error dialog rather than a warning. `MinSizePt`/`MaxSizePt` exist at `App/Editor/FormatCommands.cs:47-48` but are applied only to user-driven formatting, never to imported documents.
- **Evidence**: `FlowBuilder.cs:494` has `if (style.SizePt > 0)`; `:498-500` and `:551` have no equivalent.
- **Recommended fix**: Clamp at the boundary where the IR is built — in `StyleResolver`/`StyleTable`, drop a non-finite or non-positive size (leave `SizePt` null = inherit) and optionally warn. Clamping only in `FlowBuilder` would leave the bad value in the IR for the writers and the recovery file.
- **Fix risk**: Low.

### F7. `Settings.Save` says "atomically" and is not; the project's own helper shows what it should do
- **Severity**: Medium (High for the accumulating-file half)
- **Confidence**: Confirmed
- **Category**: H (atomic save) + E (missing cleanup, swallowed error)
- **Location**: `src/ScratchpadLite.Core/Platform/Settings.cs:145-168`; contrast `src/ScratchpadLite.App/Services/FileOps.cs:79-144`
- **What is wrong**: Three gaps against the project's own standard, which `FileOps.SaveAtomically` meets for documents and which `Settings.Save`'s own comment cites the same blueprint section for:
  1. **No flush to disk.** `File.WriteAllText(temp, json)` then `File.Move(temp, path, overwrite: true)`. `FileOps.cs:97` calls `stream.Flush(flushToDisk: true)` precisely because, per its own comment, that "is what makes the replace below safe across a power loss as well as a crash". `Settings.Save` does not, so a power loss can commit the rename over a temp file whose contents are still in the write cache.
  2. **No cleanup on failure.** If `File.Move` throws, the temp file stays. `grep` finds no `.tmp` reaping anywhere in `src/`. Settings save on a 500 ms debounce (`MainWindow.Session.cs:60-74`) plus at exit (`App.xaml.cs:183`), so a persistently failing move — read-only `settings.json`, or `data/` inside a sync client's folder — litters `data/` with one `settings.json.<guid>.tmp` per attempt, indefinitely. `FileOps.cs:104` calls `TryDelete(temp)`.
  3. **Failure is invisible.** The error becomes a `Log.Warn` (`:166`) that the user never sees, so settings silently stop persisting. `FileOps` throws an explained `SaveException`.
- **How it fails**: The user changes preferences, the file is locked, nothing says so, and the change is gone after a restart — plus a growing pile of stray temp files beside the `.exe`.
- **Evidence**: `Settings.cs:146` *"Writes settings atomically (Section 6.14)"*; `Settings.cs:161-162` vs `FileOps.cs:83-107`.
- **Recommended fix**: `Core` cannot reference `App`, so either move the atomic-write primitive into `Core/Platform` and have `FileOps` call it, or inline `FileStream` + `Flush(flushToDisk: true)` + `File.Replace`/`Move` + `try { File.Delete(temp) } catch {}` here. At minimum, delete the temp file in the catch and soften the doc comment.
- **Fix risk**: Low–Medium (a shared primitive in `Core` is the better fix and touches `FileOps`).

### F8. One undeletable old log file disables all logging, permanently and silently
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: E (retry without limit, swallowed exception)
- **Location**: `src/ScratchpadLite.Core/Platform/Log.cs:41-59`, `:85-100`
- **What is wrong**: `_pruned = true` is set **after** `Prune()` returns (lines 45-49), inside the `try`. If `Prune` throws — `File.Delete` on a file another copy holds open, or one made read-only — the catch at `:55` swallows it, `_pruned` stays `false`, and: (a) the log line that triggered it is never written, because the exception skipped `File.AppendAllText` at `:53`; (b) `Prune` is retried on **every subsequent write**, re-enumerating the directory and stat-ing every file each time. The failure is permanent for the process and completely silent — logging just stops.
- **How it fails**: `data/logs/` contains an old `scratchpad-*.log` that is read-only or locked. The app runs normally and produces an empty log, which is exactly the situation the log exists for. The crash message points at a file (`Log.FilePath`, `:70`) that has nothing in it.
- **Evidence**: `Log.cs:45-49` — the flag assignment is inside the guarded region, after the call that can throw.
- **Recommended fix**: Set `_pruned = true` *before* calling `Prune`, wrap `Prune` in its own try/catch, and keep the `AppendAllText` outside it so a prune failure never costs a log line. Per-file try/catch inside `Prune`'s loop as well.
- **Fix risk**: Low.

### F9. `MaxOpenFileBytes` is a preference that enforces nothing
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: D + B
- **Location**: `src/ScratchpadLite.Core/Platform/Settings.cs:98`; UI at `src/ScratchpadLite.App/UI/Dialogs/Preferences.xaml.cs:128` and `:228`; the open path uses the constant instead at `src/ScratchpadLite.App/Services/DocumentIo.cs:86`
- **What is wrong**: `DocumentIo` calls `Limits.CheckFileSize(path)` with the default argument, i.e. the hard-coded `Limits.MaxFileBytes` (200 MB). `Settings.MaxOpenFileBytes` is read only to populate the dialog and written only to save it. `grep -rn "MaxOpenFileBytes"` returns three hits: the property, and the two dialog lines.
- **How it fails**: A user lowers the limit to 10 MB; the app still opens a 150 MB file. A user raises it to 500 MB; the app still refuses at 200 MB, citing a limit the settings say is 500. Both directions are wrong and neither is reported.
- **Recommended fix**: Pass the setting into the open path (`Limits.CheckFileSize(path, settings.MaxOpenFileBytes)`), clamped to a sane ceiling — note `TxtFormat.Read` would then need F12's `(int)` cast fixed, because today's 200 MB ceiling is the only thing keeping that cast safe. Or delete the setting and the dialog field.
- **Fix risk**: Low, **but** must land with F12 or after it.

### F10. `TxtFormat.Read` splits on eight line-ending characters and destroys five of them
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B (comment contradicts code; silent data modification)
- **Location**: `src/ScratchpadLite.Core/Formats/TxtFormat.cs:78-80`, against `DetectLineEnding` at `:303-340`
- **What is wrong**: The comment says *"Split handles all three endings so a file with mixed endings … still reads correctly."* `string.ReplaceLineEndings` recognises eight sequences, not three: CRLF, LF, CR, **FF (U+000C)**, **VT (U+000B)**, **NEL (U+0085)**, **LS (U+2028)** and **PS (U+2029)**. `DetectLineEnding` counts only the first three. So the five extras are turned into paragraph boundaries, the characters themselves are deleted, and a save writes CRLF in their place.
- **How it fails**: Open a legacy plain-text file that uses form feeds as page separators (common in older printer-ready text), save it: every FF is silently replaced by a CRLF and the pagination is gone. The same applies to a file containing U+2028. Nothing warns.
- **Evidence**: `TxtFormat.cs:80` `text.ReplaceLineEndings("\n").Split('\n')` vs the three counters at `:305-307`.
- **Recommended fix**: Split explicitly on CRLF/LF/CR only (the three the code claims and the three the writer can reproduce), so anything else stays in the paragraph text where the user put it. If the extras really should break paragraphs, say so in the comment and preserve them on write.
- **Fix risk**: Low; add a test with FF and U+2028 input.

### F11. A UTF-16 .txt is silently re-encoded as UTF-8, though the file recorded its encoding
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `src/ScratchpadLite.Core/Formats/TxtFormat.cs:61-62` (claim), `:277-284` (read), `:134-137` (write)
- **What is wrong**: `EncodingKey` is documented as *"What encoding the file was read as, so a save can keep it"*. `Write` always constructs a `UTF8Encoding`; the stored value only ever gates a BOM flag that can never be true (F1). A UTF-16LE/BE file therefore comes back as UTF-8 with no notice. (Windows-1252 → UTF-8 is arguably an improvement and *is* warned about at read time, line 99-102; UTF-16 gets no warning at all.) Related smaller defect in the same block: a UTF-32LE file begins `FF FE 00 00`, which the UTF-16LE test at `:277` matches first, so UTF-32 decodes to interleaved nulls — garbage, with no error.
- **How it fails**: A user opens a UTF-16 text file produced by another Windows tool, saves it, and the other tool can no longer read it.
- **Recommended fix**: Honour the recorded encoding on write (or state plainly in the doc comment and the save warning that .txt is always written as UTF-8). Check the UTF-32 BOMs before the UTF-16 ones.
- **Fix risk**: Low.

### F12. Reading a .txt costs roughly five times the file size in memory, and the length cast can overflow
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: F + A
- **Location**: `src/ScratchpadLite.Core/Formats/TxtFormat.cs:68-88`
- **What is wrong**: The whole file is copied into a `MemoryStream` (`:69`), decoded into a UTF-16 `string` (2× the bytes for ASCII, `:72`), copied again by `ReplaceLineEndings` (`:80`), and then split into one fresh `string` per line plus a `Paragraph` and a `TextRun` per line. Peak for a 200 MB ASCII file is on the order of 1 GB before the per-line objects. 200 MB is exactly what `Limits.MaxFileBytes` permits. Separately, `(int)buffer.Length` at `:71` is an unchecked narrowing cast; it is safe today only because the 200 MB cap happens to be below `int.MaxValue` — which is the same cap F9 proposes to make user-settable.
- **How it fails**: Opening a large log or data file as .txt thrashes or throws `OutOfMemoryException`, reported as "could not be opened". With the cap raised past 2 GB, `CopyTo` would first throw `NotSupportedException` from `MemoryStream` ("stream too long").
- **Recommended fix**: Read with a `StreamReader` over the input and build paragraphs line by line, after sniffing the first few bytes for a BOM/UTF-8 validity decision; drop the `MemoryStream`. If that is too large a change, at least guard the cast (`if (input.Length > int.MaxValue) throw new FileTooLargeException(...)`).
- **Fix risk**: Medium — the encoding sniff currently needs the whole buffer; a bounded prefix sniff changes `Decode`'s contract and its tests.

### F13. A truncated `styles.json` is permanent, by design
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: H + E
- **Location**: `src/ScratchpadLite.Core/Model/StyleSheet.cs:152-170`
- **What is wrong**: `File.Create(path)` then `source.CopyTo(target)` — not atomic, no temp-and-rename, no flush. The method's contract is "Never overwrites" (`:150`, `:158`), and `LoadOrDefault` deliberately never repairs a damaged file (`:119-120`). So a crash, a full disk, or a removed USB stick part-way through the copy leaves a truncated `styles.json` that will never be rewritten and never parses: the user gets a `Log.Warn` they never see and the built-in sheet forever.
- **How it fails**: Styles silently stop being user-editable; editing the file appears to do nothing because the file is invalid JSON and the warning is only in the log.
- **Evidence**: `:161-163` vs `FileOps.cs:79-107`.
- **Recommended fix**: Write to `path + ".<guid>.tmp"`, flush to disk, then `File.Move(temp, path)`; delete the temp on failure. Consider surfacing the "styles.json could not be read" warning in the UI once per launch, since the current behaviour is indistinguishable from the feature not existing.
- **Fix risk**: Low.

### F14. The crash handlers are installed after the code most likely to crash
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: E + H (no input validation on `--fonts`)
- **Location**: `src/ScratchpadLite.Core/Platform/AppPaths.cs:85-90`; ordering at `src/ScratchpadLite.App/App.xaml.cs:35-64`
- **What is wrong**: `OverrideFontDir` validates nothing. `Path.GetFullPath` throws `ArgumentException` on a path with invalid characters, `PathTooLongException` on an over-long one; `Path.IsPathRooted(null)` is false, so a null would reach `Path.Combine` and throw `ArgumentNullException`. It is called at `App.xaml.cs:46` — before `DispatcherUnhandledException`, `AppDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException` are attached at lines 62-64, and before `Log.MinLevel` is even set. `CommandLineOptions.Parse` (`:35`, and note `Parse` has no `ArgumentNullException.ThrowIfNull` unlike the rest of the codebase) and `SingleInstance.Claim()` (`:41`) are in the same unprotected window.
- **How it fails**: `ScratchpadLite.exe --fonts "C:\bad|path"` dies with the OS's own unhandled-exception dialog and nothing in the log. This is a development/test and `build.ps1` flag, which is why it has probably never been seen — but it is also the only user-supplied path the pre-frame code touches.
- **Recommended fix**: Register the three handlers first (they cost nothing), then do the work. Add `ArgumentException.ThrowIfNullOrWhiteSpace` to `OverrideFontDir` and wrap the `GetFullPath` so an unusable `--fonts` value is reported and ignored rather than fatal.
- **Fix risk**: Low. Moving lines 62-64 above line 35 has no ordering dependency I can see.

### F15. Plain-text numbered lists never restart a nested level
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `src/ScratchpadLite.Core/Formats/TxtFormat.cs:164`, `:189-194`
- **What is wrong**: `numbers` is keyed by level and only ever cleared wholesale (`:200`, `:206`, `:220`) when a non-list block appears. Returning from a deeper level to a shallower one does not reset the deeper counter.
- **How it fails**: A document with `1. / 2.` at level 0, `1. / 2.` at level 1, then `3.` at level 0, then a new sublist, exports the new sublist as `3. / 4.` instead of `1. / 2.`. Word, Markdown and the editor all restart it.
- **Evidence**: `:193` `numbers[list.Level] = next;` with no `numbers.Remove(deeper)` when `list.Level` drops.
- **Recommended fix**: On each numbered item, clear every entry whose key is greater than `list.Level`.
- **Fix risk**: Low.

### F16. Two running copies lose log lines, and rolled logs are only bounded by 7 days
- **Severity**: Medium
- **Confidence**: Likely
- **Category**: G + F
- **Location**: `src/ScratchpadLite.Core/Platform/Log.cs:18` (`Gate`), `:53` (`AppendAllText`), `:75-83` (`Roll`)
- **What is wrong**: `Gate` serialises writers inside one process only. `File.AppendAllText` opens with `FileShare.Read`, so a second copy appending at the same instant gets an `IOException` that is swallowed at `:55` — the line is simply gone. Two copies is not hypothetical: `SingleInstance` is a *setting* (`Settings.cs:93`) that can be turned off, and in non-portable mode every copy shares the same LocalAppData log folder regardless of which folder it was launched from. Separately, the class doc promises "7 days kept, 1 MB per file", but `Roll` can produce an unbounded number of 1 MB rolled files inside the 7-day window (one per second at worst, since the rolled name's resolution is `HHmmss`), and two rolls in the same second destroy the earlier one via `overwrite: true` at `:81`.
- **Recommended fix**: Open the log once with `FileShare.ReadWrite` and append through a retained handle, or retry a contended append briefly. Add a cap on rolled files per day. Fix the `HHmmss` collision with a counter or a `fff`.
- **Fix risk**: Low–Medium (holding a handle interacts with `Roll`'s `File.Move`).

### F17. The writability probe is a point-in-time claim and its failures are invisible
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: E
- **Location**: `src/ScratchpadLite.Core/Platform/AppPaths.cs:96-108` (`EnsureDir`), `:110-124` (`IsWritable`), `:59-79` (`Initialize`)
- **What is wrong**: Three distinct issues in one small area. (1) `EnsureDir` swallows the failure and returns the path anyway, so `Initialize` reports success while `recovery/`, `logs/` and `font_cache/` may not exist; every later consumer discovers this separately, and `Log` discovers it by silently writing nothing. (2) `IsWritable` only establishes that the folder was writable *at startup* — a USB stick pulled, a disk filled, or an ACL changed afterwards leaves `IsPortable == true` and `NonPortableNotice` (`:93`) never shown, while saves fail one at a time. (3) If the probe's `File.Delete` at `:117` throws, the method returns `false` even though the write succeeded, the folder is demoted to LocalAppData, **and** the `.write-probe-<guid>` file is left in `data/` forever.
- **Recommended fix**: Have `EnsureDir` report success/failure and let `Initialize` fall back to LocalAppData when the subfolders cannot be created. Put the probe's delete in its own try so a failed cleanup does not change the verdict. When a write later fails in portable mode, surface the notice then rather than only at startup.
- **Fix risk**: Low–Medium (changing `EnsureDir`'s signature touches `FontDir`).

### F18. `PaperFor` silently relabels any unrecognised page size as Letter
- **Severity**: Low–Medium
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `src/ScratchpadLite.Core/Formats/PageFacts.cs:30-50` (fallback at `:49`); the IR has no custom size (`Model/Ir.cs:86-92`, `PageSetup` carries a paper *name* only)
- **What is wrong**: Five papers are recognised within 3 points; everything else becomes `"Letter"` with no warning emitted, even though the reader has a `warnings` list right there. Because `PageSetup` stores a name rather than dimensions, the original size is not merely mislabelled — it is unrecoverable, so a round trip rewrites the document's page geometry.
- **How it fails**: Open a B5 or Executive `.docx`, save it, and it is now Letter. Margins survive; the page does not.
- **Recommended fix**: Add a warning when no paper matches ("this document's page size isn't one Scratchpad Lite knows; it will be saved as Letter"), which is exactly what the save-warning machinery exists for. The real fix is explicit width/height in `PageSetup`, which is a larger change.
- **Fix risk**: Low for the warning; Medium–High for carrying custom sizes.
- **Also here** (Optimization, Low): the five-element tuple array at `:32-39` is rebuilt on every call; make it `static readonly`.

### F19. `FormatRegistry.For(".rtf")` returns null while the same table says RTF can be read and written
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: C + N
- **Location**: `src/ScratchpadLite.Core/Formats/FormatRegistry.cs:86-98` (`Handler: null`), `:124-145` (`For`)
- **What is wrong**: Two sources of truth about RTF — `CanRead`/`CanWrite` say yes, `Handler` is null — reconciled only by `HandledOnTheFlowDocument` and a caller who remembers to check it. `DocumentIo.cs:69-72` turns a null handler into "cannot open `.rtf` files", which would be a flat lie if the flow-document branch upstream were ever missed. It is documented (`:36-45`), so the purpose is visible; the trap is that `For` returns the same `null` for "unsupported format" and "supported elsewhere".
- **Recommended fix**: Make the distinction explicit in the type — e.g. `For` throwing or returning a discriminated result for a flow-document format — so a new call site cannot silently take the "unsupported" path.
- **Fix risk**: Low.

### F20. A flag with a missing argument is silently ignored
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: E
- **Location**: `src/ScratchpadLite.Core/Platform/CommandLine.cs:53-66`
- **What is wrong**: `case "--fonts" when i + 1 < args.Length` fails the guard when the value is missing, falls through to `default`, matches `StartsWith("--")`, and is dropped. No error, no log, no exit code. Unknown flags are dropped the same way.
- **How it fails**: `--font-licenses` with no path (a plausible `build.ps1` edit) launches the editor with a window instead of writing the file and exiting — a build step that appears to hang rather than fail. `Parse` also lacks the `ArgumentNullException.ThrowIfNull` that the rest of this codebase applies uniformly; `Parse(null)` is a `NullReferenceException`.
- **Recommended fix**: Collect unrecognised or incomplete arguments and report them (log line plus, for the batch flags, a non-zero exit). Add the null guard.
- **Fix risk**: Low.

### F21. `IrNormalizer.Describe` drops into the current culture in two places out of nine
- **Severity**: Low (test diagnostics only)
- **Confidence**: Confirmed
- **Category**: O
- **Location**: `src/ScratchpadLite.Core/Model/IrNormalizer.cs:280` and `:411-412`; correct usage for comparison at `:360`, `:428`, `:468`, `:497`, `:505`
- **What is wrong**: `.Append(document.Page)` uses `PageSetup`'s record `ToString()`, which formats its six doubles with the ambient culture; `$"…{image.WidthPt:0.###}x{image.HeightPt:0.###}pt…"` is an interpolated string with no `CultureInfo`, so it too follows the ambient culture. Every other numeric format in the method passes `CultureInfo.InvariantCulture` explicitly, so this is an inconsistency rather than a convention.
- **How it fails**: On a machine with a comma decimal separator, a round-trip failure dump reads `72,5` in two lines and `72.5` in the rest — and two dumps taken under different cultures diff spuriously. `Describe` is test-only, so no shipped output is affected.
- **Recommended fix**: Format the page fields explicitly with `InvariantCulture`, and add `CultureInfo.InvariantCulture` to the image interpolation (`string.Create`/`FormattableString.Invariant`).
- **Fix risk**: Low.

### F22. Reading the `FontDir` property creates a directory
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: N + Optimization
- **Location**: `src/ScratchpadLite.Core/Platform/AppPaths.cs:34-37`; ten call sites, including `App/UI/Dialogs/About.xaml.cs:30`, `FontReport.xaml.cs:66/165/196`, `MainWindow.xaml.cs:1227/1312`
- **What is wrong**: The getter calls `EnsureDir`, i.e. `Directory.CreateDirectory`, on every read. So merely showing the About dialog performs a filesystem mutation, and `FontReport.xaml.cs:196` calls `Directory.CreateDirectory(AppPaths.FontDir)` — creating it twice in one statement. A property whose name promises a path and which writes to disk is the kind of thing that reads as safe and is not.
- **Recommended fix**: Make it a plain path property and call an explicit `AppPaths.EnsureFontDir()` where creation is actually wanted (font enumeration, the "open folder" button).
- **Fix risk**: Low, but check each of the ten sites for one that relied on the side effect.

### F23. `IrComparer`'s correctness rests on the compiler interning empty collection expressions
- **Severity**: Low
- **Confidence**: Confirmed (fails safe — as test failures)
- **Category**: N
- **Location**: `src/ScratchpadLite.Core/Model/IrComparer.cs:66` and `:137`
- **What is wrong**: `a with { Inlines = [] } == b with { Inlines = [] }` relies on both `[]` expressions yielding the *same* instance, because the record's synthesised equality compares `IReadOnlyList<Inline>` by reference. Roslyn currently lowers an empty collection expression targeting an array to `Array.Empty<T>()`, so they do. Nothing in the code states this dependency, and a future lowering that emitted a fresh `new T[0]` would make every paragraph and every image compare unequal.
- **Recommended fix**: One comment, or better `static readonly IReadOnlyList<Inline> NoInlines = Array.Empty<Inline>();` used in both places, which removes the dependency entirely.
- **Fix risk**: Low.
- **Same file, also Low (N)**: `:76` `if (a.ColWidthsPt is null != (b.ColWidthsPt is null))` is correct — `is` binds tighter than `!=` — but it cannot be read confidently in one pass. `a.ColWidthsPt is null != b.ColWidthsPt is null` would be a compile error and the current form only differs by parentheses on one side. Write both sides parenthesised.

### F24. `Limits` reports unsafe names as "too large", and its size message can say "0 MB"
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: N
- **Location**: `src/ScratchpadLite.Core/Formats/Limits.cs:114` (name → `FileTooLargeException`), `:132-137` (the type's doc), `:40-43` (message)
- **What is wrong**: `CheckEntryName` throws `FileTooLargeException` for a path-traversal attempt, and the exception type documents itself as "A file, archive or decoder output over one of the Section 7.5 limits". Catch filters that list `FileTooLargeException` (e.g. `Odt/OdtReader.cs:197`) therefore treat a traversal attempt as a size refusal, and the message the user sees is categorised wrongly. Minor second point: the message at `:41-42` integer-divides by 1 MB, so any `maxBytes` below 1 MB renders as "over the 0 MB limit", and a 900 KB file as "0 MB".
- **Recommended fix**: A sibling `UnsafeEntryNameException` (or a shared base) so the two refusals are distinguishable; format sizes with one decimal, or in KB below 1 MB.
- **Fix risk**: Low — update the catch filters that name the type.

### F25. Merging adjacent runs is quadratic in the number of runs
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: Optimization
- **Location**: `src/ScratchpadLite.Core/Model/IrNormalizer.cs:152`
- **What is wrong**: `result[^1] = previous with { Text = previous.Text + normalized.Text };` allocates a new string per merge, so a paragraph of *n* adjacent same-style runs copies O(n²) characters. Real documents from some generators do emit one run per character.
- **How it fails**: A round-trip test over a machine-generated document gets slow rather than wrong. Test-path only today.
- **Recommended fix**: Accumulate into a `StringBuilder` while the style matches and flush once.
- **Fix risk**: Low.

### F26. The style sheet is loaded, and possibly written, before the first frame
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: Optimization (against the Section 2.1 startup rule)
- **Location**: `src/ScratchpadLite.App/UI/MainWindow.xaml.cs:66-67`, reached from `App.xaml.cs:93` — before `window.Show()`; implementation at `src/ScratchpadLite.Core/Model/StyleSheet.cs:122-146`, `:152-170`, `:71`
- **What is wrong**: CLAUDE.md's rule is that before the first frame only the single-instance check, paths, settings, theme and window may run. Constructing the window performs: `File.Exists` on `styles.json`; on first run a full read of the embedded resource and a file **write**; then `File.OpenRead` plus a JSON parse of `styles.json`; and, via `Default`, a second read and parse of the embedded resource. That is three to four file operations and two JSON parses on the critical path, on first run including a write that could be slow on a USB stick.
- **Recommended fix**: Move `WriteDefaultIfMissing` off the startup path (first time the Styles UI or a format writer needs it), and load `styles.json` lazily behind the `StyleSheet` the window already defers to. At minimum, measure it: `build.ps1` reports the median warm startup, so the cost is knowable rather than arguable.
- **Fix risk**: Medium — `_styles` is used during window construction (`MainWindow.xaml.cs:598`, `EditorView.ApplyDefaults`), so laziness has to reach those.

### F27. `NormalizeLink` turns a Windows path into a `file://` URI, contradicting its own comment
- **Severity**: Low (test-only path)
- **Confidence**: Confirmed
- **Category**: B + N
- **Location**: `src/ScratchpadLite.Core/Model/IrNormalizer.cs:205-215`
- **What is wrong**: The comment promises *"Anything that is not an absolute URL — a relative path, a bookmark, or something a file simply claimed — is left exactly as it was."* `Uri.TryCreate(@"C:\temp\x.txt", UriKind.Absolute, out _)` succeeds, so a drive-letter path is rewritten to `file:///C:/temp/x.txt`. `Uri.ToString()` also unescapes percent-encoding, so two links that differ only in escaping normalise to the same string — fine for a comparison, wrong if this value were ever stored or navigated to. Today only tests call it (`NormalizeLink` has no `src/` callers), so the blast radius is the round-trip assertions.
- **Recommended fix**: Restrict the URI normalisation to the schemes the app actually honours (http/https/mailto, per the Section 7.5 rule) and pass everything else through unchanged, which is what the comment already describes. If this ever becomes production code, do not let `ToString()` be the canonical form.
- **Fix risk**: Low.

### F28. `SpDocument.Empty` is a shared instance behind read-only interfaces
- **Severity**: Low
- **Confidence**: Confirmed (no current exploit found)
- **Category**: C
- **Location**: `src/ScratchpadLite.Core/Model/Ir.cs:108-112`; returned by `Docx/DocxReader.cs:58` and `Odt/OdtReader.cs:56`
- **What is wrong**: The singleton holds a real `Dictionary`, a real `HashSet` and a shared `Paragraph[]` exposed as `IReadOnlyDictionary`/`IReadOnlySet`/`IReadOnlyList`. Those interfaces prevent accidents, not deliberate casts, and the instance is shared by every empty document the app opens. I checked the consumers — `DocumentSession.Meta` (`App/Services/DocumentSession.cs:122`) is replaced rather than mutated — so nothing exploits it today.
- **Recommended fix**: Freeze it: `FrozenDictionary`/`FrozenSet`, or build a fresh `Empty` per call. Costs nothing and removes a shared-mutable-state question permanently.
- **Fix risk**: Low.

### F29. Settings values from a hand-edited file reach WPF unvalidated — mostly guarded, one gap
- **Severity**: Low
- **Confidence**: Likely
- **Category**: A
- **Location**: `src/ScratchpadLite.Core/Platform/Settings.cs:126-143` (`Load` does no range validation at all); consumers: guarded at `App/Editor/EditorView.xaml.cs:87` (`Zoom`, clamped 0.5–4.0), `App/Services/AutoSave.cs:77` and `Recovery.cs:125` (intervals clamped), `App/UI/Dialogs/Preferences.xaml.cs:268/290` (dialog clamps); **unguarded** at `App/Editor/EditorView.xaml.cs:156-158`
- **What is wrong**: I expected this to be widely broken and it mostly is not — the consumers clamp, which is the right place. The one gap: `EditorBox.FontSize = Units.PointsToDips(normal.SizePt > 0 ? normal.SizePt : settings.DefaultFontSizePt)`. `normal.SizePt` is checked; `settings.DefaultFontSizePt` is not. A `settings.json` edited by hand to `"defaultFontSizePt": 0` (or negative) combined with a `styles.json` whose Normal has no positive size yields `FontSize = 0` during window construction, which WPF rejects. Note JSON cannot express NaN or Infinity by default, and an out-of-range literal makes `Deserialize` throw `JsonException`, which `Load`'s filter already turns into defaults — so the float-edge cases are covered by the serializer rather than by this code, which is worth knowing deliberately rather than by luck.
- **Recommended fix**: Clamp `DefaultFontSizePt` where it is used (reuse `FormatCommands.MinSizePt`/`MaxSizePt`), or add a single `Settings.Validated()` pass in `Load` that clamps the numeric fields once, which would also make the per-consumer clamps belt-and-braces instead of load-bearing.
- **Fix risk**: Low.

### F30. Small behaviours in `TxtFormat` that are dead or lossy
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: D + B
- **Location**: `src/ScratchpadLite.Core/Formats/TxtFormat.cs:139`, `:92-95`, `:97`, `:230`
- **What is wrong**: Four unrelated small things in one file. (1) `NewLine = ending` on the `StreamWriter` (`:139`) is never used — the method writes separators by hand with `writer.Write(ending)` at `:149` and never calls `WriteLine`; dead assignment. (2) The trailing-blank-paragraph trim at `:92-95` turns a file containing exactly `"\n"` into one empty paragraph, so saving it produces an empty file — the newline is lost. (3) `encoding == Ansi.Value` at `:97` forces the `Lazy<Encoding>` to initialise (and `RegisterProvider` to run) on *every* .txt read, including pure-UTF-8 ones, which is the cost the laziness at `:26` exists to avoid; `encoding.CodePage == 1252` would not. (4) The inner `Flatten(cell.Blocks)` overload at `:227-233` hard-codes `CancellationToken.None`, so a long table-flatten inside a cancelled save cannot be interrupted.
- **Recommended fix**: Delete the `NewLine` assignment (or use `WriteLine` and delete the manual writes — not both); compare code pages instead of instances; thread the real token into the inner overload.
- **Fix risk**: Low.

### F31. `IrFeatures` compares style names case-sensitively against a case-insensitive sheet
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `src/ScratchpadLite.Core/Formats/IrFeatures.cs:73` (extra file, in scope by folder)
- **What is wrong**: `paragraph.StyleName is not ("Normal" or "")` is an ordinal comparison, while `StyleSheet` keys its dictionary with `StringComparer.OrdinalIgnoreCase` (`Model/StyleSheet.cs:56`) and `StyleSheet.All` filters with `OrdinalIgnoreCase` (`:80`). A document carrying `"normal"` is treated as Normal by the style sheet and as a heading by the save warning. A null `StyleName` (reachable from a hand-edited recovery file, since `Ir.cs:61` only supplies a default) also satisfies the pattern and sets `Headings`.
- **How it fails**: Saving an otherwise plain document as .txt or Markdown warns that "heading styles" will be lost when there are none — which is exactly the dismiss-training the class comment at `:9-14` says it exists to prevent.
- **Recommended fix**: Compare with `StringComparer.OrdinalIgnoreCase` (and treat null/whitespace as Normal), matching `StyleSheet`.
- **Fix risk**: Low.

---

## Checked and clean

Specific things I tried to break and could not:

- **`Units.cs`** — all eight conversions verified by hand against the constants; `DipsPerPoint = 96/72`, twips = 20/pt, EMU = 12700/pt are all correct, every operation is a single multiply or divide with no precedence or rounding trap, and there is no integer arithmetic to truncate. Nothing to report.
- **`IFormatHandler.cs`** — interface and the two records only; `Capabilities` flag values are distinct powers of two from 1 to 512 with no duplicates or gaps, and `WriteOptions.None` is immutable.
- **`IrJson.cs`** — `ReadOnlyStringSetConverter` is correct and its `HandleNull => true` reasoning holds: a `"fontsUsed": null` in a hand-edited recovery file becomes an empty set rather than a null in a non-nullable property. The read loop terminates correctly on `EndArray` and on a truncated document (`reader.Read()` returning false), rejects non-array and non-string tokens explicitly, and the `Write` side's ordinal sort does make repeated writes byte-identical. (One nit not worth a finding: line 53 uses `new HashSet<string>()` where line 61 uses `StringComparer.Ordinal` — harmless, since the default string comparer *is* ordinal.)
- **`Limits.SafeXml()`** — the hostile-XML claim is true as written: `DtdProcessing.Prohibit` and `XmlResolver = null` mean no DTD, no entity expansion and no external fetch, and both ODT XML entry points (`Odt/OdtReader.cs:260`, `Odt/StyleTable.cs:220`) use it. `CloseInput = false` is correct for the caller-owned streams there.
- **`Limits.CheckEntryName`** — the traversal logic is right: `Path.IsPathRooted` catches `\foo` and `C:\foo`, the `':'` test catches drive letters and NTFS streams, and splitting on both separators catches `..` in any position, including `a/../../b`. It is the *declared-size* checks beside it that are weak (F4), not this.
- **`TxtFormat.DetectLineEnding`** — walked the loop for CRLF/CR/LF, mixed input, a trailing lone `\r` at the end of the buffer (`i + 1 < text.Length` is the correct bound), and an empty string: no off-by-one, and the tie-breaking at `:334-339` matches the documented "mostly uses" rule.
- **`Settings.Load`** — the fallback path is sound: missing file, unreadable file, damaged JSON and a JSON `null` document all yield usable defaults, and the `?? new Settings()` at `:136` closes the null case the serializer can return. It is `Save` that has the problems (F7).
- **`FormatRegistry`'s lazy-loading discipline** — the stated rule is honoured: the table holds no format type, only lambdas; all four handlers use `LazyThreadSafetyMode.ExecutionAndPublication`; `All`, `OpenFilter`, `SaveFilter`, `InfoFor` and `SaveFormatAt` touch `FormatInfo` only, so building a dialog filter cannot load the Open XML SDK. `SaveFormatAt`'s bounds check is correct at both ends, and `Normalize` handles a missing dot, mixed case and surrounding whitespace.
- **`IsLegacyWord`'s nullability** — I expected a null-path crash and it is not reachable: `Path.GetExtension` is annotated `[return: NotNullIfNotNull]`, the parameter is non-nullable, and the project builds with `Nullable=enable` plus `TreatWarningsAsErrors=true` (`Directory.Build.props`), so the compiler holds that boundary.
- **`Ir.cs`'s WPF independence** — no WPF type appears anywhere in the assigned files; `ScratchpadLite.Core.csproj` targets plain `net10.0`, so the rule is compiler-enforced as claimed.
- **`System.Threading.Lock` use in `Log`** — reentrancy is not a hazard here: nothing inside the guarded block calls back into `Log`, and `Lock` is recursion-tolerant in any case.

**One honest caveat about scope:** F3, F4, F5 and F6 are rooted in `Docx/`, `Odt/` and `App/Bridge/`, which were not my batch. I verified each against the actual code and cited exact lines, but a reviewer of those files should confirm the fixes land there rather than in `Limits`/`Ir` alone.
