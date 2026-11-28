# Independent Inspection — Scratchpad Lite

**Report version** v1.0
**Date** 19 November 2026
**Version inspected** 1.11 (`Directory.Build.props`), working tree at `2c9fd64`, unmodified
**Inspector** Independent Inspector (outsider stance: no loyalty to the author's choices;
comments, names and docs treated as claims, the code as the only witness)

> **On finding IDs.** The skill that governs this inspection prescribes `F-001`. This report uses
> `IA-001` instead, because `CHANGELOG.txt` already records `optimize(F-013)` … `optimize(F-018)`
> from the separate optimization audit of 18 November. Reusing `F-` here would make the changelog
> permanently ambiguous about which audit a number belongs to. The IDs are stable for the life of
> this report, which is what the format asks for.

---

## 1. Summary

Scratchpad Lite is a portable Windows word processor: C# 14 on .NET 10, WPF, shipping as a single
self-contained `.exe` with no installer and no runtime dependency. 269 files were catalogued and
214 inspected as code — **61,409 lines**, read from first line to last.

**Verdict.** This is a carefully built program whose defences were designed for the wrong threat.
The engineering is visibly serious: a real atomic-write helper, a crash-recovery system, a
single-instance handshake, SHA-pinned CI actions, 987 passing tests, and comments throughout that
explain *why* rather than *what*. That quality is not in question. What is in question is that
**the audit executed four separate ways to terminate the process by opening a file**, and the test
suite is green and silent on every one of them. The gap is structural, not careless: the suite is
built almost entirely out of round trips, and `CLAUDE.md` itself already warns that round-tripping
"only proves this program agrees with itself."

Three findings cause **silent loss of the user's work** with the interface reporting success. Two
of those need no hostile input at all — ordinary use of a tab strip reaches them. One of them,
`IA-008`, both discards the edit and deletes the recovery copy that would have survived it.

The security posture has the same shape. `Limits.cs` is a real, thoughtful guard file, and
Section 7.5 of the blueprint claims entry counts, uncompressed totals, ratio checks and name checks
for every opened document. Measured: `Limits.CheckZip` has exactly **two call sites in the whole
repository**, and neither is in `Formats/Docx/`. The one DOCX font check that exists is behind
`if (stream.CanSeek)`, proved by harness to be **false 100% of the time** for an OpenXML part
stream. There is **no image size constant anywhere in `Limits.cs`**. The guards that do run compute
their verdict from attacker-declared metadata.

This is not a release-blocking verdict on the product — it is a statement about what has and has
not been demonstrated. `RELEASE_ACCEPTANCE.md` and `CLAUDE.md` are already honest that 17 of 23 QA
checks need a person and none has been done. This report adds that the automated half, which looked
like the solid half, does not cover the defect class that actually exists.

### Counts

| Severity | Count | What it means here |
|---|---:|---|
| **Critical** | 11 | Process death, silent data loss, or a security guard that does not run |
| **High** | 46 | Wrong results, or failure a normal user will reach |
| **Medium** | 95 | Fails under specific conditions, or a real maintenance trap |
| **Low** | 79 | Minor, cosmetic, or cleanup |
| **Info** | 6 | Observation, no action implied |
| **Total** | **237** | |

A further **13 behaviour-preserving optimization opportunities** are listed separately in §4
(IA-238 – IA-250). They are labelled Optimization, not Defect, and none is a prerequisite for any
fix above.

254 findings were raised across the thirteen inspection batches; **17 were the same defect seen
from two directions** and have been merged, with every sibling location preserved on the surviving
entry. Nothing was added to reach a number, and nothing was dropped to reduce one.

### Where the findings cluster

Counting by the A–O checklist is not reported here, because most findings carry two or three
categories and a table of overlapping totals would imply a precision this audit does not have. The
honest summary is which categories dominated:

- **Crashes and stability (A)** and **input handling (H)** account for every Critical but three,
  and almost always through the same root: *a value that arrives from a file is used without a
  bound.* Depth, size, count, span, font size — the shape repeats.
- **Code that goes nowhere (D)** is unusually heavy for a project this size, and more interesting
  than usual: the dead code is mostly **safety machinery that was built and never wired up**
  (`SuppressSaveWarning`, the USB fallback, the DOCX font check, four `catch` clauses), not
  abandoned features.
- **Maintainability and documentation (N)** is the largest category by count, driven almost
  entirely by one pattern — **a comment that states a guarantee the code beneath it does not
  provide.** Fifteen findings are of exactly that form, and three of them are Critical.
- **Concurrency (G)** is small in count and sharp in consequence: the codebase marshals and locks
  carefully almost everywhere, and the handful of places it does not are the places that bite.

### The one-line version

Seven of the eleven Criticals were **proved by execution**, not inferred from reading. The harnesses
were built outside the project against the already-compiled `ScratchpadLite.Core.dll`; **no project
file was modified at any point during the inspection.**

---

## 2. Scope and coverage

### What was inspected

| Status | Files | Lines |
|---|---:|---:|
| **Read** (every line, first to last) | **214** | **61,409** |
| Binary — not read (fonts, fixtures, images) | 28 | n/a |
| Fixture data — not logic | 10 | 17,240 |
| Data table — not logic | 1 | 4,325 |
| Out of scope (prior audit scaffolding, `.optimization/`) | 10 | 1,455 |
| Reference spec — read as claims, not facts | 1 | 1,158 |
| Licence text / user data — not code | 5 | 430 |
| **Total catalogued** | **269** | **86,017** |

Of the 214 read as code: **165 C# files (53,641 lines)**, 26 XAML (2,285), 4 `.csproj`, 2 PowerShell
(490), 2 YAML (142), 5 Markdown (1,685), 4 text (2,801), plus the manifest, props, slnx, gitignore,
gitattributes and `default-styles.json`.

### What was skipped, and why

- `.git`, `bin`, `obj`, `dist`, `.vs` — generated or vendored, per the method.
- **28 binary files** — `.ttf`, `.otf`, `.woff2`, `.png`, `.docx`/`.odt` fixtures. Not readable as
  text; several were *used* as inputs to the execution harnesses rather than read.
- **`docs/Scratchpad-Lite-Blueprint-v1.3-CSharp-Windows.md` (1,158 lines)** — read in full, but
  recorded as **"Reference spec — read as claims"**. The inspection's stance is that a spec is an
  assertion about intent, not evidence about behaviour. Where the code and the blueprint disagree,
  this report sides with the code and says so. The blueprint is deliberately gitignored; nothing in
  this audit commits it or alters either exclusion.
- `fonts/` was read but **never written, renamed or deleted**, per Section 0.
- **10 files under `.optimization/`** — scaffolding from the 18 November optimization audit, not
  part of the product.

### The full Coverage Ledger

269 rows with File, Lines, Kind, Status and Inspector are in
**`audit/coverage-ledger.csv`**, and reproduced as **Appendix A** at the end of this report.
Nothing is counted as inspected unless its row says `Read`.

### Method

Thirteen batches. Ten were run as parallel inspectors, each given the persona rules, the A–O
checklist and the finding format; three were read by the lead inspector directly (build/config/CI,
window/UI, and the cross-file pass). Every batch's raw report is preserved verbatim under
**`audit/batches/`** — nothing in this synthesis replaces the underlying evidence.

Where two inspectors disagreed, the lead read the code and adjudicated. One such conflict is
recorded in §6 (`IA-034`), because the losing argument was the one the source comment makes.

---

## 3. Findings

### Format

Each entry: **ID · Title · Severity · Confidence · Category · Location · What is wrong · How it
fails · Evidence · Recommended fix · Fix risk · Status.**

**Confidence** is used strictly:
- **Confirmed** — reproduced by execution, or provable from the code without assumption.
- **Likely** — the code says so, but a runtime detail was not isolated.
- **Suspected** — consistent with the code; needs a specific test named in the entry.

All findings open at **Status: Open**.

---

## 3.1 Critical

---

### IA-001 · A ten-byte charstring terminates the process

- **Severity** Critical · **Confidence** Confirmed (executed) · **Category** A, I, O
- **Location** `src/ScratchpadLite.Core/Fonts/Type1/CharStringConverter.cs:58` (the static
  `Convert`), `:67` (`new State(font)`), `:487` (the guard), `:511` (the recursive call), `:530`
  (`_ = depth;`)

**What is wrong.** `seac` — the Type 1 "standard encoding accented character" operator — builds a
composite glyph by recursively converting two other glyphs. The recursion guard is written against
the **instance** field `_seacDepth`, but the recursive call goes back through the **static**
`Convert`, which creates a brand-new `State` on line 67. The callee's counter is therefore always
zero, and the guard can never fire. The `depth` parameter that *would* work is passed in and
discarded on line 530.

```csharp
public static Outline Convert(Type1Parser.Font font, string glyphName)   // :58  static
{
    var state = new State(font);                                          // :67  FRESH state
    state.Run(charString, 0);
}

private void Seac(int depth)                                              // :485
{
    if (_stack.Count < 5 || _seacDepth > 0) { _stack.Clear(); return; }   // :487 instance field
    _seacDepth++;                                                         // :509
    var baseGlyph = Convert(font, baseName);                              // :511 static → new State
    _seacDepth--;
    _ = depth;                                                            // :530 discarded
}
```

**How it fails.** A `.pfb` or `.pfa` whose glyph `A` has the charstring
`0 0 hsbw 0 0 0 65 65 seac` — ten bytes, and `65` is `A` in StandardEncoding — recurses into itself
without limit. The user drops the font into `fonts/` and the process dies.

**Evidence.** Harness built outside the project against the compiled Core assembly:

```
exit code: -1073741571   (0xC00000FD = STATUS_STACK_OVERFLOW)
Stack overflow.
Repeated 1072 times:
   at CharStringConverter+State.Seac(Int32)
   at CharStringConverter+State.Escaped(Byte, Int32)
   at CharStringConverter+State.Run(Byte[], Int32)
```

`StackOverflowException` **cannot be caught in .NET** — the CLR terminates without unwinding. So
`FontPreparer`'s catch-all, all three handlers in `App.xaml.cs:62-64`, and
`SaveEverythingForRecovery` at `:235` never run. Every other tab's unsaved work goes with it. No
dialog, no log line.

**Recommended fix.** Thread the real depth through: make `Convert` take a depth parameter
(defaulting to 0), pass `depth + 1` at `:511`, and test *that* at `:487`. The parameter already
exists and is already discarded — the fix is to stop discarding it. A cap of 1 matches the Type 1
spec, which does not allow nested `seac`.

**Fix risk** Low. One parameter threaded through one call. `IA-011` notes that no test exercises
this class at all, so a test must be added with the fix rather than relied on to catch a regression.

**Status** Open

---

### IA-002 · Four confirmed process deaths from nested blocks, none of them catchable

- **Severity** Critical · **Confidence** Confirmed (executed) · **Category** A, O
- **Location** Confirmed deaths:
  `src/ScratchpadLite.App/Bridge/FlowBuilder.cs:115` (**dies between 800 and 1,000**),
  `src/ScratchpadLite.Core/Formats/TxtFormat.cs` `Flatten` (**dies at 2,000**),
  `src/ScratchpadLite.Core/Formats/IrFeatures.cs:33-62` `Scan` (**dies at 4,017 frames**),
  `src/ScratchpadLite.Core/Formats/Odt/OdtReader.cs` (the reader's own recursion).
  Uncapped siblings, not individually measured: `FlowWalker.cs:117`, `:166`, `:265`, `:343`,
  `:373`; `Formats/PageFacts.cs:62-91` (`CollectFonts`); three editor walkers reported at
  `Editor/*` (see `audit/batches/B6-editor.md` finding 18).

**What is wrong.** Nothing anywhere in the project caps document nesting depth. At least nine
production recursions walk the block tree, and four of them have been executed to destruction.

**How it fails.** The user opens a document with deeply nested tables. The process terminates. At
roughly 2,000 levels this is about 60 KB of XML and a few KB compressed — comfortably small enough
to arrive by email.

**Evidence.**

| Walker | 800 | 1,000 | 2,000 | 4,000 |
|---|---|---|---|---|
| `FlowBuilder.Build` (**open path, UI thread**) | OK | **dies** | dies | dies |
| `TxtFormat.Flatten` (saving as .txt) | — | — | **dies** | dies |
| `IrFeatures.Scan` (the lossy-save check) | — | — | survives | **dies** (4,017 frames) |

The sharpest detail is that `FlowBuilder` is the **lowest ceiling and the first thing a hostile
document meets** — and the overflow frames are not FlowBuilder's own:

```
System.Windows.FrameworkElement.FindImplicitStyleResource
System.Windows.TreeWalkHelper.InvalidateOnTreeChange
System.Windows.FrameworkContentElement.ChangeLogicalParent
System.Windows.Documents.TextContainer.InsertElementInternal
```

`wpfCell.Blocks.Add(block)` recurses **inside WPF itself**. A fix therefore cannot rely on
FlowBuilder budgeting its own frames — the cap has to stop the tree being built at all.

**Recommended fix.** One depth constant in `Limits` (`MaxBlockDepth`, 100 is generous for a word
processor), enforced at the **IR boundary** on read, so every downstream walker inherits it.
Enforcing it in each walker separately is nine fixes that can drift apart; enforcing it once on the
way in is one.

**Fix risk** Medium. The cap is a product decision — a document legitimately exceeding it must be
refused with a clear message rather than silently truncated, and that message needs wording. Pair
with the `IA-002`-adjacent mitigation below.

**Also worth doing, independently.** Nothing takes a recovery snapshot *before* an open. Because
these deaths are uncatchable, every open of a hostile file currently risks one recovery interval of
unsaved work **in every other tab**. One existing method call —
`WriteRecoveryForEverything()` immediately before the read at `MainWindow.Files.cs:198` — removes
that exposure regardless of whether the depth cap lands.

**Status** Open

---

### IA-003 · A 736-byte .odt produces 8.4 million copies of one paragraph

- **Severity** Critical · **Confidence** Confirmed (executed) · **Category** A, B, I
- **Location** `src/ScratchpadLite.Core/Formats/Odt/OdtReader.cs:412`

**What is wrong.** The ODT reader collects table rows with `element.Descendants(table-row)` where
the DOCX reader, doing the same job, uses `Elements<TableRow>()`. `Descendants` returns rows at
**every** depth, so a nested table's rows become rows of the outer table — and the inner table is
*also* read correctly through its own cell. Content is duplicated, and the work is exponential in
nesting depth.

**How it fails.** The correct answer for the test document is always 1 row per level and one copy
of the word "LEAF". Measured:

| levels | file bytes | read ms | rows in IR | copies of "LEAF" |
|---:|---:|---:|---:|---:|
| 4 | 657 | 0 | 15 | 8 |
| 8 | 677 | 0 | 255 | 128 |
| 12 | 693 | 15 | 4,095 | 2,048 |
| 16 | 707 | 334 | 65,535 | 32,768 |
| 20 | 720 | 2,791 | 1,048,575 | 524,288 |
| 24 | **736** | **91,104** | 16,777,215 | **8,388,608** |

Exactly 2^k − 1 rows and 2^(k−1) duplicates. At 30 levels — still about 750 bytes — that is 2^29.
The UI thread is held for the duration, so the window is unresponsive and Windows offers to close it.

**Evidence.** Harness built a minimal valid ODT with k levels of nested single-cell tables, each
containing one paragraph reading "LEAF", and read it through the real `OdtReader`.

**Recommended fix.** One word: `Descendants` → `Elements`. The ODF schema also allows
`table:table-header-rows`, so the fix is to select direct `table-row` children **plus** the rows
inside a direct `table-header-rows` child, which is two lines rather than one.

**Fix risk** Low for the change itself; it is a genuine behaviour fix, so a document that currently
reads with duplicated rows will read correctly afterwards. Add a fixture at 4 levels asserting
exactly 4 rows and 1 "LEAF" — the current suite has no such test (`IA-010`).

**Status** Open

---

### IA-004 · A pending tab silently loses its file, then a later Ctrl+S writes an empty document over it

- **Severity** Critical · **Confidence** Confirmed · **Category** A, B, G, K
- **Location** `src/ScratchpadLite.App/UI/MainWindow.Files.cs:84-88`, `:172-179`, `:189`;
  the overwrite completes at `:567-572`

**What is wrong.** `PendingPath` is cleared *before* the read is attempted, and the read's very
first act is to return early if another operation holds `_busy` — **without restoring what was
cleared**.

```csharp
// :84  "Cleared first: a read that fails must not leave the tab trying again"
session.PendingPath = null;              // :86  cleared FIRST
await ReadIntoAsync(session, path);      // :88

private async Task ReadIntoAsync(...)    // :172
{
    if (_busy) { return; }               // :176  returns BEFORE taking any state
    _busy = true;                        // :179
```

The comment at `:84` is correct about the hazard it names and creates a worse one.

**How it fails.** The busy window includes
`FontRegistry.IndexReady.WaitAsync(TimeSpan.FromSeconds(10))` at `:189`, so it is **up to ten
seconds wide** on a cold font index. Restore-last-session opens N tabs; the user clicks tab 3 during
that wait; `PendingPath` is nulled, the read returns immediately, and every caller gates on
`PendingPath is not null`, so **nothing ever retries**. The tab now shows an empty editor, carries
the real `FilePath`, is not dirty, and reports no error of any kind.

The user types a line and presses Ctrl+S. `SaveAsync` takes the `path is not null` branch, and
`ConfirmOverwriteIfChangedOnDisk` returns true **without asking** because `OpenedStamp` is null.
The real document is replaced by the nearly empty one.

**Evidence.** Read and confirmed line by line by the lead inspector at both sites. No hostile input
is involved — this is restore-session plus a click.

**Recommended fix.** Move the `_busy` test above the clear, or restore `PendingPath` on that early
return specifically. The second is two lines and preserves the comment's original intent.

**Fix risk** Low. Pair it with `IA-005`, which is the same subsystem and the same consequence.

**Status** Open

---

### IA-005 · A failed open re-points the tab at the new file while still showing the old document

- **Severity** Critical · **Confidence** Confirmed · **Category** A, B, E, K
- **Location** `src/ScratchpadLite.App/UI/MainWindow.Files.cs:200-208` (the assignments),
  `:220-221` (the build), `:245` (the catch that rolls nothing back)

**What is wrong.** Session state is committed before the document that justifies it exists.
`:200-208` assigns `FilePath`, `PendingPath`, `Meta`, `Page`, `OpenedStamp`, `OpenWarnings`,
`FontsUsed`, `LastSavedIr` and `FormatName`. The FlowDocument is only built afterwards at
`:220-221`. A throw from `ToFlowDocument` or `LoadEmbeddedFonts` lands in `catch (Exception)` at
`:245`, which logs, shows a status line, and **rolls none of it back**.

**How it fails.** The editor still shows `report.docx`. The session says `attack.docx`.
`LastSavedIr` and `OpenedStamp` are the *new* file's. Title bar and tab header both agree with the
wrong answer, so nothing on screen contradicts it. Ctrl+S writes the **old document's content over
`attack.docx`**, and the changed-on-disk warning does not fire because the stamp matches.

This is reachable from hostile input: `IA-012` (a run size of zero or less reaching `FontSize`) is
exactly such a throw, from inside `ToFlowDocument`.

**Evidence.** Confirmed independently by two inspectors — the UI batch reading `MainWindow.Files.cs`
forwards, and the DOCX batch arriving at the same lines from the reader side.

**Recommended fix.** Build the document first, assign session state only on success. If that
reordering is too invasive, snapshot the nine fields before `:200` and restore them in the `catch`
at `:245`.

**Fix risk** Medium. The reordering is correct but touches the open path, which is the hottest path
in the program; the snapshot-and-restore is lower risk and can land first.

**Status** Open

---

### IA-006 · A number in user-editable `styles.json` crashes the app on every launch, with no way back from inside the app

- **Severity** Critical · **Confidence** Confirmed · **Category** A, H, K
- **Location** `src/ScratchpadLite.Core/Model/StyleSheet.cs:15` (`ParagraphStyle.SizePt`),
  `:122-146` (the load path, catching only IO and JSON errors);
  `src/ScratchpadLite.App/Editor/EditorView.xaml.cs:158` (guards the control), `:168` (calls the
  thing that throws); guard constants that are not applied here:
  `Editor/FormatCommands.cs:47-48` (`MinSizePt`/`MaxSizePt`, applied **only** in `SetFontSize` at
  `:367`)

**What is wrong.** `SizePt` is deserialized straight from `data/styles.json` with **no validation
anywhere in the load path**, and `ApplyStyleToParagraph` assigns it to `Paragraph.FontSize`
unguarded. WPF rejects `FontSize` of 0, negative, NaN or infinity with `ArgumentException`.

The detail that makes this Critical rather than High is ten lines of the same method:
`EditorView.ApplyDefaults` carefully guards the *control's* own font size at `:158`
(`normal.SizePt > 0 ? … : …`) and then at `:168` calls `ApplyStyleToParagraph`, **which throws on
the exact value the guard just rejected.**

**How it fails.** `StyleSheet.cs:30-33` and the project's documentation both present editing
`data/styles.json` as the supported way to change styles. The user types `"sizePt": 0`, or drops a
minus sign. On the next launch `WireView` → `ApplyDefaults` → `ApplyStyleToParagraph` throws before
the first document is usable, during window construction. **The app then dies on every subsequent
launch**, with no message naming the file and no in-app route to repair it — the user must find and
hand-edit JSON in `data/`. The same crash is reachable through Format ▸ Styles (`SetStyle`) and
Ctrl+Space (`ClearFormatting`).

**Evidence.** Traced end to end by the editor inspector; the WPF rejection of 0, −5, NaN and ∞ for
`FontSize` was reproduced in a harness.

**Recommended fix.** Clamp at the boundary where the value enters the model — in `StyleSheet`'s
load path, using the `MinSizePt`/`MaxSizePt` constants that already exist for this purpose in
`FormatCommands.cs:47-48`. Clamping at the fifty-odd consumers is not a fix.

**Fix risk** Low. Note that JSON cannot express NaN or Infinity by default, and an out-of-range
literal makes `Deserialize` throw `JsonException`, which the existing filter already turns into
defaults — so the float edge cases are covered by the serializer. That is worth knowing
deliberately rather than by luck, and the clamp should not assume it.

**Status** Open

---

### IA-007 · Formatting marks spin the layout engine at roughly 750,000 passes per second, forever

- **Severity** Critical · **Confidence** Confirmed (measured) · **Category** A, F, O, J
- **Location** `src/ScratchpadLite.App/Editor/EditorView.xaml.cs:67`;
  `src/ScratchpadLite.App/Editor/FormattingMarks.cs:140-146`

**What is wrong.** A closed feedback loop. `LayoutUpdated` calls `Refresh`, `Refresh` calls
`InvalidateVisual`, `InvalidateVisual` schedules another arrange pass, and the arrange pass raises
`LayoutUpdated`.

```csharp
EditorBox.LayoutUpdated += (_, _) => Marks.Refresh();              // :67
internal void Refresh() { if (Enabled) { InvalidateVisual(); } }   // :140-146
```

**How it fails.** The user turns on formatting marks (¶) and stops touching the keyboard. The loop
never settles: one CPU core is pinned for as long as the feature is on, the fan spins up, and on a
laptop the battery drains with the document idle. Nothing on screen indicates anything is happening.

**Evidence.** Measured in a harness: **1,133,424 `LayoutUpdated` events in 1.5 seconds of idle**
with marks enabled, against **1** with marks disabled.

**Recommended fix.** Do not invalidate from the layout event unconditionally. Cache the geometry
the adorner last drew, compare, and call `InvalidateVisual` only when it actually changed — or
coalesce through a `DispatcherPriority.Background` post so at most one refresh is queued per frame.

**Fix risk** Low to Medium. The correctness requirement is that marks still move when the text
reflows, so the comparison must cover the positions the adorner draws, not just the text length.

**Status** Open

---

### IA-008 · `FileOps.Swap` can report a save that did not happen, and the caller then throws away the recovery copy

- **Severity** Critical · **Confidence** Confirmed · **Category** A, E, H
- **Location** `src/ScratchpadLite.App/Services/FileOps.cs:97` (the real flush), `:102`, `:104`,
  and the catch filter below; consequences in `SaveAsync`

**What is wrong.** `FileOps` is the project's good citizen — a real `Flush(flushToDisk: true)`, a
real `TryDelete(temp)`, `File.Replace` with `ignoreMetadataErrors`. It is **still not correct**:

```csharp
catch (IOException) when (!File.Exists(temp))
{
    // "Replace reported a failure but the temporary file is gone, which
    //  means it got far enough. Nothing to undo."
}
```

"The temp file is gone" does not mean "it got far enough." Antivirus quarantine, a sync client, a
disk cleaner, or `ReplaceFile` failing *after* consuming the temp all land in this branch.

**How it fails.** The exception is swallowed and `AtomicWrite` **returns normally**. `SaveAsync`
then sets `LastSavedIr`, sets `OpenedStamp`, clears `IsDirty`, and sets `BakWritten = true`. The
asterisk disappears from the title. The exit prompt will not ask. **The recovery copy is
discarded.** The status bar says "Saved." The file on disk still holds the old content.

Silent, total loss of the edit, with the interface actively reporting success and the safety net
removed in the same breath. This is the single worst finding in the report.

**Evidence.** Read and confirmed; the catch filter and the `SaveAsync` state updates were traced
together.

**Recommended fix.** Verify rather than infer. After a `File.Replace` that threw, confirm the
destination actually changed — compare length and last-write time against what was just written, or
re-read and compare a hash — and rethrow as `SaveException` if it did not. Never clear `IsDirty` or
discard recovery on an inferred success.

**Fix risk** Low. The verification is a few lines and runs only on the already-exceptional path.

**Status** Open

---

### IA-009 · Two font preparation passes mutate one unsynchronised dictionary while the UI enumerates it

- **Severity** Critical · **Confidence** Confirmed · **Category** G, F
- **Location** `src/ScratchpadLite.App/Services/FontRegistry.cs:98`, `:120-121` (both assign
  `_work = work`), `:677` (the watcher debounce), `:69` (`RecentlyUsed`);
  `FontIndex.Entries` (a live view over `_byPath.Values`); `FontReport.Load()` enumerates it on the
  UI thread

**What is wrong.** Three separate problems compound:

1. `:98` and `:120-121` both assign `_work = work` **without cancelling or disposing the previous
   token source**. The old thread keeps running.
2. The `FileSystemWatcher` debounce at `:677` calls `Reload()` from a thread-pool thread, so two
   `CheckFolder` passes can both mutate `_index` and both call `_index.Save(...)`.
3. `FontIndex.Entries` is a **live** view, and the UI enumerates it.

**How it fails.** `InvalidOperationException: Collection was modified` on the UI thread while the
Font Report is open, or a corrupted/interleaved index written to disk by two concurrent `Save`
calls. Triggered by changing the contents of `fonts/` while the app is running — which is the
documented way to add fonts.

**Evidence.** The telling detail, found independently by two inspectors: the class has a `Gate`
that guards `FolderFamilies`, `EmbeddedFamilies` and `RecentlyUsed` **meticulously** — and `_index`,
the one thing a background thread rewrites wholesale, sits outside it. The synchronisation
discipline exists and this one member was missed.

**Recommended fix.** Bring `_index` inside `Gate`. Cancel and dispose the previous token source
before assigning a new one at both `:98` and `:120-121`. Have `FontIndex.Entries` return a snapshot
(`ToArray()`) rather than a live view — the UI has no need of live semantics and the live view is
what makes the race reachable from the Font Report.

**Fix risk** Medium. Lock ordering needs checking against the existing `Gate` users so the fix does
not introduce a deadlock; the snapshot change is independently safe and can land first.

**Status** Open

---

### IA-010 · `Limits.CheckZip` has no test anywhere, and no test ever hands a hostile archive to `.docx` or `.odt`

- **Severity** Critical · **Confidence** Confirmed · **Category** N, I
- **Location** `src/ScratchpadLite.Core/Formats/Limits.cs:50-82`; absence across
  `tests/ScratchpadLite.Core.Tests/` and `tests/ScratchpadLite.App.Tests/`

**What is wrong.** The project's central security guard is untested. `grep` for `CheckZip` returns
three hits, all under `src/`, none under `tests/`.

**How it fails.** Not at runtime — in maintenance. If the single line wiring `CheckZip` into
`OdtReader.cs:41` were removed in a refactor, **all 987 tests would still pass**. The guard's
correctness rests on nobody touching it.

**Evidence.** Hostile-input coverage measured across all 712 test methods:

| Test file | Hostile tests / total | What it reads |
|---|---:|---|
| `EotDecoderTests` | **8 / 8** | a font |
| `DocxTests` | **1 / 27** | **an untrusted document** |
| `EditedContentRoundTripTests` | **0 / 14** | an untrusted document |
| `BridgeRoundTripTests` | **1 / 37** | an untrusted document |
| **Overall** | **~99 / 712 (14%)** | |

The distribution is the finding. The suite is hardened exactly where the risk was *anticipated*
(font decoders) and bare exactly where it *is* (document readers). `DocxTests`' single hostile test
is `Assert.ThrowsAny<Exception>` on the string `"this is not a zip at all"` — the weakest assertion
that can be written while still being called a test.

**Recommended fix.** Direct unit tests for `CheckZip` covering each of its four limbs, plus a
fixture-driven hostile-document test for each reader. The harnesses built for `IA-001` through
`IA-003` are working, self-contained generators for exactly these fixtures and should be moved into
the suite rather than discarded.

**Fix risk** Low — tests only, no `.exe` change, so by `CLAUDE.md`'s rule this carries **no version
bump** (precedent: `1cf8a3d`).

**Status** Open

---

### IA-011 · The Type 1 pipeline's largest class has no test, and its only coverage steps aside on CI

- **Severity** Critical · **Confidence** Confirmed · **Category** N
- **Location** `src/ScratchpadLite.Core/Fonts/Type1/CharStringConverter.cs` (597 lines),
  `CffWriter.cs` (506), `Type2Writer.cs` (185) — **named by no test file in the solution**

**What is wrong.** The entire Type 1 → CFF conversion path is covered only by tests that return
early on a clean clone, and its three largest classes are not named by any test at all.

**How it fails.** This is the documented 444-vs-456 gap. `CLAUDE.md` explains it correctly and for
good reason — resolving a system font *by name* needs the Windows font cache service, which a bare
runner lacks, so those tests step aside rather than fail. The consequence that was not drawn is
that **on CI, the charstring interpreter is executed by nothing.** `IA-001`'s process death lives in
precisely the code that CI does not run.

**Evidence.** Two further details sharpen it. A test whose comment promises charstring validation
asserts only `Assert.True(code.Length > 0)`. And **twenty** tests step aside, not the twelve
`CLAUDE.md` documents — the omissions include the ones that matter.

**Recommended fix.** Separate the two concerns. Converting a charstring to CFF needs **no font
cache and no system font** — it needs bytes, which a fixture can supply. Move those tests onto
byte-array fixtures so they run everywhere, and leave only genuine by-name resolution behind the
step-aside. Then correct the figure in `CLAUDE.md` from twelve to whatever remains.

**Fix risk** Low — tests only. The `CLAUDE.md` correction is a docs edit, so **no version bump** on
either count.

**Status** Open

---
## 3.2 High

Each entry below is a defect that produces wrong results or a failure an ordinary user will reach.
The full reasoning for every one is preserved in the batch report named at the end of its entry.

---

### IA-012 · An image inside a document is read with no size limit at all

- **Severity** High · **Confidence** Confirmed (measured) · **Category** A, F, I
- **Location** `Core/Formats/Odt/OdtReader.cs:578-590`; sibling
  `Core/Formats/Docx/DocxReader.cs:459-464`

There is **no image size constant in `Limits.cs` at all** — `grep Image Limits.cs` returns nothing.
Limits exist for files (200 MB), zip entries (10,000), total uncompressed (1 GB), decoded fonts
(100 MB), font files (50 MB), font zips (200 MB) and compression ratio (200). Both readers do
`entry.Open()` → `new MemoryStream()` → `CopyTo` → `ToArray()`; a `MemoryStream` grows by doubling
and `ToArray()` allocates a second full copy, so peak is roughly 3× the entry.

**How it fails.** The only aggregate guard is the 1 GB total, and ratio ≤ 200 is permitted. An
archive declaring ~900 MB in one image entry at ratio ~199 is about 4.5 MB on disk, passes
`CheckZip`, and drives a ~900 MB buffer plus a ~900 MB copy. Measured: a 257 KB file declaring
33.5 MB grew the managed heap by **75.7 MB (≈2.25× the entry)**. The user opens a small document and
the app dies of `OutOfMemoryException`, taking other tabs with it.

The embedded-**font** path in the same two files *is* guarded (`OdtReader.cs:177`), so this is an
asymmetry rather than a blanket omission.

**Fix.** Add `MaxImageBytes` to `Limits` and check before opening, in both readers. Better, copy
with a bounded `CopyTo` so the cap holds even when the declared length lies. **Fix risk** Low — but
choose the cap with the user; 16–64 MB is defensible and it is a product decision.
→ `batches/B0-build-config-ci.md` (M-01), `batches/B3-odt-markdown.md` (6)

---

### IA-013 · Guard coverage is per-format, not per-project

- **Severity** High · **Confidence** Confirmed · **Category** I, C, N
- **Location** `Core/Formats/Limits.cs`; call sites `OdtReader.cs:41`, `ZipFontSource.cs:82`

Section 7.5 of the blueprint claims entry counts, uncompressed totals, ratio checks and name checks
for every opened document. Mapped against reality:

| Guard | ODT | DOCX | Font zip | TXT | Markdown |
|---|---|---|---|---|---|
| `CheckZip` | `OdtReader.cs:41` | **never** | `ZipFontSource.cs:82` | n/a | n/a |
| `SafeXml` | `:260`, `StyleTable.cs:220` | SDK's own | n/a | n/a | n/a |
| `CheckDecodedFontSize` | `:176` | `:188` — **dead**, see IA-014 | own cap | n/a | n/a |
| An image cap | **none** | **none** | n/a | n/a | 50 MB, using the *font* constant |

`Limits.CheckZip` has exactly **two call sites repo-wide** and neither is in `Formats/Docx/`.

**Fix.** Decide the guard set once, at the format-dispatch boundary, so a new reader inherits it
instead of having to remember it. **Fix risk** Medium — it is a structural change, and `IA-014`
must land with it. → `batches/X-cross-file.md` (X-04)

---

### IA-014 · `.docx` is never checked against the archive limits, and its one font check is dead code

- **Severity** High · **Confidence** Confirmed (harness) · **Category** I, A, D
- **Location** `Core/Formats/Docx/DocxReader.cs:48` (`WordprocessingDocument.Open`, no `CheckZip`),
  `:186` (`if (stream.CanSeek)`)

A `.docx` gets no entry count, no uncompressed total, no ratio check and no entry-name check. The
single font-size check that does exist is behind `if (stream.CanSeek)` — and a harness proved an
OpenXML part stream reports **`CanSeek == False` 100% of the time**, even when the package came from
a seekable `FileStream`. The branch is dead in production, so that check never runs either.

**How it fails.** Every protection Section 7.5 claims for an opened document is absent for the
project's primary format.

**Fix.** Call `CheckZip` on the package before `WordprocessingDocument.Open`, and replace the
`CanSeek` test with a bounded read that does not depend on seekability. **Fix risk** Low.
→ `batches/B1-core-model-platform-formats.md` (F3)

---

### IA-015 · The zip-bomb guards are computed from attacker-supplied metadata

- **Severity** High · **Confidence** Confirmed (executed) · **Category** I
- **Location** `Core/Formats/Limits.cs:61-81`

```csharp
total += entry.Length;                               // :65  attacker-DECLARED
if (total > MaxUncompressedBytes) throw ...          // 1 GB
if (entry.CompressedLength > 0
    && entry.Length / entry.CompressedLength > MaxCompressionRatio)   // :75 integer division
```

Both guards read `entry.Length`, which the archive declares and nothing verifies.

**Evidence.** A harness built an ODT-shaped archive with a 32 MB entry, then patched the declared
size down to 4,096 in both the local and central headers and called the real `CheckZip` by
reflection:

```
HONEST  declared 33,554,432  compressed 256,950  ratio 130  → PASSED, delivered 33,554,432
FORGED  declared 4,096       compressed 256,950  ratio 0    → PASSED, delivered 4,096
```

Forging makes the ratio **0** under integer division and the running total tiny, so both checks
pass. **But on .NET 10 `.Open()` truncates at the declared length**, so the forgery yields 4,096
bytes and amplifies nothing. **The real exposure is the honest archive**: 1 GB total at ratio 200
means ~4.5 MB on disk can truthfully declare ~900 MB in one entry, which `CheckZip` is *supposed*
to pass — and then both readers buffer it whole. This corrects the claim in `redteam/` (see
`IA-079`).

**Fix.** Keep the declared-size checks as a cheap pre-filter, then enforce the real cap during the
copy with a counting stream that throws when the actual bytes exceed the budget. **Fix risk** Low.
→ `batches/B1-core-model-platform-formats.md` (F4), `batches/V-proved-by-execution.md` (V-04)

---

### IA-016 · A run with a font size of zero or less crashes the open

- **Severity** High · **Confidence** Confirmed (reproduced) · **Category** A, H
- **Location** Produced by `Core/Formats/Docx/StyleResolver.cs:284-288` and
  `Core/Formats/Odt/StyleTable.cs:325-328`; consumed unguarded at
  `App/Bridge/FlowBuilder.cs:499`, sibling `:551`

```
THREW System.ArgumentException: '0' is not a valid value for property 'FontSize'.
THREW System.ArgumentException: '-53.33333333333333' is not a valid value...
```

A `w:sz` of `0` or a negative value in an opened document reaches WPF unvalidated. Third
independent sighting across the audit, which is why it is listed once with all three sites.

**How it fails.** The open throws. Because of `IA-005`, the tab has *already* been re-pointed at the
new file, so this is also the reachable trigger for that Critical.

**Fix.** `Math.Clamp(sizePt, 1, 1638)` at the IR boundary in `IrNormalizer`, not at each consumer.
**Fix risk** Low. → `batches/B1-...md` (F6), `batches/B9-services-bridge.md` (2)

---

### IA-017 · The `.txt` BOM setting does nothing, and the BOM branch is unreachable

- **Severity** High · **Confidence** Confirmed · **Category** D, C, K
- **Location** `Core/Formats/TxtFormat.cs:131-136` and `:107`; `Core/Platform/Settings.cs:97`;
  UI at `App/UI/Dialogs/Preferences.xaml.cs:126`, `:227`

`Settings.TxtWriteBom` is shown in Preferences, persisted to `settings.json`, and **read by
nothing**. The `TxtFormat.Write` branch that would emit a BOM cannot be reached.

**How it fails.** A user who needs a BOM for another tool ticks the box, the setting is saved, and
the file is written without one. The interface asserts a capability the program does not have.

**Fix.** Either thread the setting into `TxtFormat.Write`, or remove the setting and the dialog
field. Do not leave a control that lies. **Fix risk** Low.
→ `batches/B1-...md` (F1), `batches/B8-dialogs-controls.md` (1)

---

### IA-018 · A missing embedded style sheet kills the process at startup, and the comment says it cannot

- **Severity** High · **Confidence** Confirmed · **Category** A, E, N
- **Location** `Core/Model/StyleSheet.cs:172-191` (catch at `:183`), `:193-197`, `:141`

The comment at `:184-186` states the intent exactly: *"A broken embedded resource is a build
problem, not a user problem, so it must not take the app down at startup."* It guards the **parse**
and not the **absence**. `LoadOrDefault`'s catch filter at `:141` does not list
`InvalidOperationException` either, so it cannot absorb it on the way through.

**How it fails.** Any build or packaging change that breaks
`LogicalName="ScratchpadLite.Core.default-styles.json"` produces an `.exe` that dies on launch
instead of falling back to built-in defaults — the precise outcome the comment was written to
prevent.

**Fix.** Treat a null stream as "resource missing" and return `Default`, alongside the existing
parse guard. **Fix risk** Low. → `batches/B1-...md` (F2)

---

### IA-019 · The ODT and Markdown handlers never receive the user's style sheet — only DOCX does

- **Severity** High · **Confidence** Confirmed · **Category** B, C
- **Location** `Core/Formats/FormatRegistry.cs` (the `Styles` assignment), ODT and Markdown handlers

`styles.json` — the documented way to change styles — is honoured when saving `.docx` and ignored
when saving `.odt` or `.md`.

**How it fails.** Silently and inconsistently: the same document saved in two formats comes back
with different formatting, and nothing explains why.

**Fix.** Assign `Styles` on every handler the registry hands out, or move it to the shared base so
a new handler cannot forget. Note `IA-096` — the registry hands out **singletons** whose `Styles`
are assigned from background threads, so the fix must consider both. **Fix risk** Medium.
→ `batches/B3-odt-markdown.md` (3)

---

### IA-020 · Markdown code blocks are escaped inside the fence, and the backslashes multiply on every save

- **Severity** High · **Confidence** Confirmed · **Category** B
- **Location** Markdown writer, the fenced-block path

Text inside a fenced code block is passed through the inline escaper. Markdown defines fenced
content as literal, so the escapes are wrong on the first save — and because the reader does not
unescape them, **each subsequent save escapes the previous escapes.**

**How it fails.** Progressive, compounding corruption of exactly the content a user is least willing
to have altered. Open, save, open, save: `\\\\path` becomes `\\\\\\\\path`.

**Fix.** Skip inline escaping for Code paragraphs and fenced spans. **Fix risk** Low.
→ `batches/B3-odt-markdown.md` (4)

---

### IA-021 · `number-columns-spanned` / `number-rows-spanned` are read unclamped and later overflow or allocate on them

- **Severity** High · **Confidence** Confirmed · **Category** A, H, I
- **Location** `Core/Formats/Odt/OdtReader.cs` (the span parse); consumed by `Grid.Of` (see
  `IA-040`)

A span is read from the document as an unbounded integer and used to size allocations.

**How it fails.** `number-columns-spanned="1000000000"` either overflows the arithmetic or drives an
enormous allocation. Reachable from a file. **Fix.** Clamp to the table's actual dimensions at parse
time. **Fix risk** Low. → `batches/B3-odt-markdown.md` (5)

---

### IA-022 · The ODT page layout is written with no master page, so page size and margins are ignored by every reader but this one

- **Severity** High · **Confidence** Confirmed · **Category** B, N
- **Location** ODT writer, the `style:page-layout` emission

ODF requires a `style:master-page` referencing the page layout. The writer emits the layout without
one, so only a reader that guesses — this program — honours it.

**How it fails.** Save A4 landscape with custom margins as `.odt`, open in LibreOffice: Letter
portrait with defaults. The user's page setup is silently discarded on the way out.

**Fix.** Emit the master page and reference it from `office:body`. **Fix risk** Low to Medium — it
changes the written file, so round-trip fixtures need regenerating.
→ `batches/B3-odt-markdown.md` (7)

---

### IA-023 · `MarkDuplicates` runs before `PruneMissing`, so deleting one copy of a font hides the survivor for two sessions

- **Severity** High · **Confidence** Confirmed · **Category** B
- **Location** `App/Services/FontRegistry.cs` (the pass ordering)

Duplicates are marked against an index that still contains entries for files that no longer exist.

**How it fails.** The user has the same font in two places, deletes one to tidy up, and the
surviving copy stays marked as the duplicate — so the font disappears from the picker. It returns
two launches later, once pruning has caught up. From the user's side this is a font that vanishes
and then comes back, with nothing to explain either event.

**Fix.** Prune first, then mark. **Fix risk** Low — a statement swap, but it belongs with `IA-009`,
which rewrites the same method's concurrency.
→ `batches/B4-font-pipeline.md` (2)

---

### IA-024 · A Mac font container can drive unbounded allocation

- **Severity** High · **Confidence** Confirmed · **Category** A, F, I
- **Location** Mac resource-fork decoder, the per-resource size check

The per-resource size cap is checked individually and **never accumulated**, and resource references
may overlap — so the same bytes can be counted once and allocated many times.

**How it fails.** A crafted suitcase whose resources all sit under the per-item cap but sum far
above it exhausts memory. **Fix.** Accumulate against a total budget and reject overlapping
references. **Fix risk** Low. → `batches/B4-font-pipeline.md` (3)

---

### IA-025 · The documented 10-second per-file limit is enforced only for zip archives

- **Severity** High · **Confidence** Confirmed · **Category** D, N, A
- **Location** Font preparation timeout, applied at the zip path only

Every other decoder — TTF, OTF, WOFF, WOFF2, EOT, Type 1, Mac suitcase — runs with no timeout at
all, against a documented guarantee that each file gets ten seconds.

**How it fails.** `IA-026` and `IA-027` are both unbounded work inside decoders the timeout does not
cover, so the documented backstop for them does not exist. See also `IA-030`: the timeout could not
interrupt the Type 1 converter even if it applied, because the converter never yields.

**Fix.** Apply the timeout at the preparation boundary, where every decoder passes, rather than
inside one branch. **Fix risk** Medium — needs a cancellation point the decoders honour, which
`IA-030` says they currently lack. → `batches/B4-font-pipeline.md` (4)

---

### IA-026 · `callothersubr` argument count drives an unbounded allocation

- **Severity** High · **Confidence** Confirmed · **Category** A, I
- **Location** `Core/Fonts/Type1/CharStringConverter.cs`, the `callothersubr` path

The operand giving the argument count is taken from the charstring and used to size a collection
with no upper bound. **Fix.** Clamp to the 24-operand Type 1 stack limit, which the file already
names but does not enforce (see `IA-035`). **Fix risk** Low.
→ `batches/B5-type1-converter.md` (2)

---

### IA-027 · `callothersubr` argument collection is O(n²) and outside the fuel limit

- **Severity** High · **Confidence** Confirmed · **Category** A, J
- **Location** same path as `IA-026`

The interpreter has a "fuel" budget to bound total work; this loop is not counted against it, and is
quadratic in the argument count that `IA-026` leaves unbounded. The two compound.

**Fix.** Charge fuel inside the loop and fix `IA-026`'s clamp. **Fix risk** Low.
→ `batches/B5-type1-converter.md` (3)

---

### IA-028 · No bound on total converted output — a 50 MB font can demand gigabytes

- **Severity** High · **Confidence** Confirmed · **Category** A, F
- **Location** Type 1 → CFF conversion, the output accumulation

`MaxFontFileBytes` (50 MB) bounds the **input**. Nothing bounds what the conversion produces.
**Fix.** Budget the output and abort past it, reporting the font as unusable rather than dying.
**Fix risk** Low. → `batches/B5-type1-converter.md` (4)

---

### IA-029 · Glyph counts above 65,535 silently corrupt the CFF — two separate `ushort` overflows

- **Severity** High · **Confidence** Confirmed · **Category** B
- **Location** `Core/Fonts/Type1/CffWriter.cs`, two narrowing casts

Past 65,535 glyphs the count wraps. No exception; the output is a structurally valid CFF describing
the wrong font.

**How it fails.** Silently — the worst mode. The font loads and renders wrong glyphs.
**Fix.** Check before the cast and refuse with a clear reason. **Fix risk** Low.
→ `batches/B5-type1-converter.md` (5)

---

### IA-030 · `AddReal` emits a malformed CFF real for any negative exponent

- **Severity** High · **Confidence** Confirmed · **Category** B
- **Location** `Core/Fonts/Type1/CffWriter.cs`, `AddReal`

The CFF real-number nibble encoding has a distinct code for a negative exponent; the writer does not
emit it. Any value needing one produces bytes no conforming parser will read back correctly.

**Fix.** Emit nibble `0xC` for the negative exponent case. **Fix risk** Low — the encoding is fully
specified in CFF §5. → `batches/B5-type1-converter.md` (6)

---

### IA-031 · `ReadNumbers(text, key, count)` returns *at most* `count`, and three callers assume exactly `count`

- **Severity** High · **Confidence** Confirmed · **Category** A, N
- **Location** `Core/Fonts/Type1/Type1Parser.cs` `ReadNumbers`, plus its three call sites

A truncated or malformed font yields a shorter array than asked for, and three callers index past
its end.

**How it fails.** `IndexOutOfRangeException` on a malformed font — caught, so not a process death,
but the font is rejected for the wrong stated reason. **Fix.** Return a success flag, or have
callers check `Length`. **Fix risk** Low. → `batches/B5-type1-converter.md` (7)

---

### IA-032 · The `.afm`/`.pfm` sidecar is read with no size cap, bypassing the 50 MB font limit

- **Severity** High · **Confidence** Confirmed · **Category** F, I
- **Location** Type 1 sidecar metrics loading

`MaxFontFileBytes` guards the font. The sidecar beside it is read whole with no cap, so a 2 GB
`.afm` next to a 10 KB `.pfb` is read in full.

**Fix.** Apply the same cap to sidecars. **Fix risk** Low.
→ `batches/B5-type1-converter.md` (8)

---

### IA-033 · `ParagraphsIn` formats only the first bullet or cell of a selection, and can run past the selection to the end of the document

- **Severity** High · **Confidence** Confirmed · **Category** B
- **Location** `App/Editor/FormatCommands.cs`, `ParagraphsIn`

Two faults in one walk. `Block.NextBlock` **cannot leave a `ListItem` or `TableCell`**, so iteration
stops at the first one. And where it does continue, the termination test does not bound it to the
selection.

**How it fails.** Select three bullets and press Centre: only the first moves. Select across a table
boundary and the formatting applies from there to the end of the document. Both are everyday
operations; the second is destructive and requires several undos.

**Fix.** Walk the selection with `TextPointer` ranges rather than `NextBlock`, and terminate on the
selection end rather than on null. **Fix risk** Medium — it is the shared helper under most
paragraph commands, so it needs careful testing across lists, tables and plain runs.
→ `batches/B6-editor.md` (3)

---

### IA-034 · Opening Format ▸ Paragraph and pressing OK collapses the spacing of every selected paragraph

- **Severity** High · **Confidence** Confirmed (measured) · **Category** B, K
- **Location** `App/Editor/FormatCommands.cs:686-687`

```csharp
/// ...and the flow layout draws auto as no margin.
private static double Round(double dips) =>
    double.IsNaN(dips) ? 0 : Math.Round(Units.DipsToPoints(dips), 2);
```

`Paragraph.Margin` defaults to `Thickness(NaN)`, which is **Auto**. `Round` maps `NaN → 0`, the
dialog displays "0", `Commit` reads "0" back, and `ApplyParagraph` writes an **explicit 0** over the
Auto margin. Opening the dialog and pressing OK — changing nothing — permanently removes the
document's paragraph spacing.

**Evidence.** The doc comment's premise was measured and is false. Three paragraphs with Auto
margins: **106.4 DIP**. The same three with `Margin = Thickness(0)`: **63.8 DIP**. Auto renders as a
real gap, not zero.

**This finding was contested.** One inspector filed the same line under "Checked and clean,"
reading the comment as evidence the case was handled. The lead read the source and resolved against
that: the conversion protects the *display* and corrupts the *document*. Recorded in §6.

**Fix.** Keep `NaN` distinct through the dialog — show an empty or "Auto" field — and write a margin
only when the user actually sets one. **Fix risk** Medium: the dialog, its validation and
`ApplyParagraph` must agree on how "unset" is represented. → `batches/B6-editor.md` (4)

---

### IA-035 · Replace All over overlapping matches corrupts the text and reports the wrong count

- **Severity** High · **Confidence** Confirmed · **Category** B
- **Location** `App/Editor/Find.cs`, the Replace All loop

Matches are collected first, then replaced in sequence, with positions from before any edit. Where
matches overlap, later replacements land at stale offsets.

**How it fails.** Replace All of `aa` → `b` in `aaaa` damages the surrounding text and reports a
count that does not match what happened. Silent corruption of the user's document, undoable only as
a block. **Fix.** Replace back-to-front, or re-search after each edit. **Fix risk** Low.
→ `batches/B6-editor.md` (5)

---

### IA-036 · Find uses culture-sensitive matching but the needle's length, so Replace eats or strands characters

- **Severity** High · **Confidence** Confirmed · **Category** B, O
- **Location** `App/Editor/Find.cs`, the match-length calculation

`CompareInfo.IndexOf` with culture-sensitive comparison can match a span whose length differs from
the search string's — precomposed vs decomposed accents, `ß` against `ss`, ligatures. The code then
replaces `needle.Length` characters.

**How it fails.** On accented or German text, Replace deletes a character too many or leaves one
behind. **Fix.** Use the overload that reports the matched length, or match ordinally. **Fix risk**
Low. → `batches/B6-editor.md` (6)

---

### IA-037 · Image insert has a byte limit but no pixel limit: a decompression bomb takes the app out

- **Severity** High · **Confidence** Confirmed · **Category** A, F, I
- **Location** `App/Editor/` image insertion

A 40 KB PNG can declare 50,000 × 50,000 pixels. The byte cap passes; decoding allocates ~10 GB.

**Fix.** Read the header first and reject on pixel count before decoding — WPF's
`BitmapDecoder` with `DelayCreation` exposes `PixelWidth`/`PixelHeight` without decoding the frame.
**Fix risk** Low. → `batches/B6-editor.md` (7)

---

### IA-038 · Insert Row Below a vertically merged cell grows the wrong span and short-changes the new row

- **Severity** High · **Confidence** Confirmed · **Category** B
- **Location** `App/Editor/TableCommands.cs`, `InsertRowBelow`

With a vertical merge in play, the row span of the wrong cell is incremented and the inserted row
receives too few cells.

**How it fails.** The table visibly deforms on an ordinary editing action, and the structure is now
inconsistent — later operations on it behave unpredictably. **Fix.** Compute the insertion against
the resolved grid (`Grid.Of`) rather than the raw row. **Fix risk** Medium — table geometry is
intricate and this shares `Grid.Of` with `IA-040`. → `batches/B6-editor.md` (8)

---

### IA-039 · Paste as Plain Text collapses multi-line text into one paragraph with literal CR/LF characters

- **Severity** High · **Confidence** Confirmed · **Category** B, K
- **Location** `App/Editor/PasteFilter.cs`, the plain-text path

Line breaks are not translated into paragraphs; the raw control characters are inserted into a
single run.

**How it fails.** Paste ten lines from Notepad: one paragraph containing invisible control
characters that then travel into every saved format. **Fix.** Split on line breaks and emit a
paragraph each, as the DOCX reader already does. **Fix risk** Low.
→ `batches/B6-editor.md` (9)

---

### IA-040 · `Grid.Of` is unbounded in span area: a crafted table hangs or exhausts memory

- **Severity** High · **Confidence** Confirmed · **Category** A, F, I
- **Location** `App/Editor/Grid.cs`, `Of`

The resolved grid is allocated from the declared spans with no bound, and `IA-021` shows those spans
arrive from a document unclamped. A cell claiming a 100,000 × 100,000 span asks for 10^10 entries.

**Fix.** Clamp spans to the table's real dimensions at parse time (`IA-021`) and bound the grid
allocation here as defence in depth. **Fix risk** Low.
→ `batches/B6-editor.md` (10)

---

### IA-041 · `Settings.MaxOpenFileBytes` is shown, saved, and read by nothing

- **Severity** High · **Confidence** Confirmed · **Category** D, K
- **Location** `Core/Platform/Settings.cs:98`; UI at `App/UI/Dialogs/Preferences.xaml.cs:128`, `:228`

A preference presented as a safety limit that enforces nothing. The real cap is the hard-coded
`Limits.MaxFileBytes` (200 MB).

**How it fails.** A user who sets 5 MB to protect themselves is not protected. **Fix.** Thread it
into the open path as a user-facing limit *below* the hard cap, or remove it. **Fix risk** Low.
→ `batches/B1-...md` (F9), `batches/B8-dialogs-controls.md` (2)

---

### IA-042 · "Recent files" has three different values, and the user's setting is not one of them

- **Severity** High · **Confidence** Confirmed · **Category** C, D
- **Location** `Core/Platform/Settings.cs:96` (default **10**, what the dialog edits);
  `App/Services/RecentFiles.cs:21` (`private const int Keep = 20`, the real storage cap);
  `App/UI/MainWindow.Files.cs:729` (`RecentFiles.Load(10)`, a hard-coded display cap)

One concept, three numbers, and the one the user can change is ignored by both others.

**How it fails.** Setting it to 7 or 25 changes nothing, and two code paths disagree about whether
the answer is 10 or 20. **Fix.** Thread the setting into both `Load` and `Keep`, or delete the
setting and the dialog field. **Fix risk** Low.
→ `batches/B8-dialogs-controls.md` (3), `batches/X-cross-file.md` (X-01)

---

### IA-043 · "Don't warn me again for this format" is forgotten on restart, and the storage built for it is unused

- **Severity** High · **Confidence** Confirmed · **Category** D, K, B
- **Location** `App/UI/Dialogs/SaveWarning.xaml:31-33`, `SaveWarning.xaml.cs:30`;
  `App/UI/MainWindow.Files.cs:533`, `:552`; `App/Services/DocumentSession.cs:137`;
  `Core/Platform/Settings.cs:113-116`

The checkbox is **not** dead and the feature is **not** missing — the fault is narrower. `:552`
writes the answer to `DocumentSession.SilencedWarnings`, a **static `HashSet` held in memory**, read
back at `:533`. Suppression works, for the current run. It is never persisted: grepping the
settings-save path and shutdown for either name returns nothing.

`Settings.SuppressSaveWarning` exists for exactly this, is documented *"Per-format 'don't warn me
again' flags for lossy saves (Section 7.1)"*, and has **one reference in the entire repository: its
own declaration.**

**How it fails.** The user ticks a box reading "Don't warn me again", which reads as permanent, and
the warning returns next launch.

**Fix.** Load `Settings.SuppressSaveWarning` into `SilencedWarnings` at startup and write it back at
`:552` — what Section 7.1 asked for. Or relabel the checkbox "Not again this session", which is one
word and honest. **Fix risk** Low.
→ `batches/B8-dialogs-controls.md` (4), `batches/X-cross-file.md` (X-02)

---

### IA-044 · A corrupt image throws `FileFormatException`, which the catch filter does not list — crash on open

- **Severity** High · **Confidence** Confirmed (reproduced) · **Category** A, E, O
- **Location** `App/Bridge/FlowBuilder.cs:644` (the filter), `:646` (the comment);
  sibling `App/Services/FontRegistry.cs:334` around `GetTypefaces()`

```
THREW System.IO.FileFormatException: The image format is unrecognized.
```

The filter catches `NotSupportedException or ArgumentException or IOException`. WPF's decoder throws
`System.IO.FileFormatException`, which derives from **`FormatException`, not `IOException`**. It
escapes `BuildImage`, escapes `Build`, and crashes the open.

The comment at `:646` says dropping an undecodable image "keeps the document openable" — it does
not. `App/Services/DocumentIo.cs:195` already names `FileFormatException`, so the project knows the
type; the bridge was not updated.

**Fix.** Add `FileFormatException` to both filters. **Fix risk** Low.
→ `batches/B9-services-bridge.md` (3)

---

### IA-045 · The USB-stick fallback in `FileOps.Swap` is dead code on Windows

- **Severity** High · **Confidence** Confirmed (probed) · **Category** D, M
- **Location** `App/Services/FileOps.cs`, `catch (PlatformNotSupportedException)`

The fallback exists because, as its comment says, "a portable app lives on USB sticks, so the
fallback matters." It matters and it cannot run: on Windows `File.Replace` maps every failure
through `Win32Marshal` to `IOException` or `UnauthorizedAccessException`.
`PlatformNotSupportedException` is the **Unix** implementation's.

**Evidence.** Probed on this machine, including a real exFAT volume:

```
same-volume, dest exists:    OK            dest missing:    FileNotFoundException (0x80070002)
cross-volume to exFAT:       FileNotFoundException          dest read-only:  UnauthorizedAccessException
dest locked:                 IOException (0x80070020)       exFAT in-volume: OK
```

Not one `PlatformNotSupportedException`. exFAT supports `ReplaceFile` fine, so the named scenario is
partly imaginary — **but FAT32 and some SMB/WebDAV redirectors are not**, and there the save fails
with a raw Win32 string, no `.bak` and no fallback.

**Fix.** Catch `IOException`/`UnauthorizedAccessException` and fall back to copy-then-delete when
`File.Replace` is unsupported by the volume. **Fix risk** Medium — it changes the save path, and
`IA-008` rewrites the same method; do them together. **Honest gap:** FAT32 could not be mounted to
confirm the fallback then succeeds. → `batches/B9-services-bridge.md` (5)

---

### IA-046 · A second launch that cannot reach the first spins a thread at 100% for the life of the process

- **Severity** High · **Confidence** Confirmed · **Category** A, F, G
- **Location** `App/App.xaml.cs:85`; `App/Services/SingleInstance.cs:280-288`; smaller sibling at
  `:149-185` (`ForwardFiles`)

`:85` lets a second copy show its own window when the first does not answer within three seconds.
That window calls `StartListening`, but the pipe allows **one** server instance and the first copy
owns it, so `CreateServer()` throws `IOException` immediately. `Listen` catches, logs a warning, and
loops straight back with **no delay, no attempt limit and no back-off**.

**How it fails.** One core pegged for the life of the process, plus a `Log.Warn` per iteration — a
log file growing megabytes per second, which then interacts with `IA-061` (one undeletable old log
disables logging permanently).

**Fix.** Back off exponentially and stop after a bounded number of attempts; a second copy that
cannot own the pipe does not need to listen at all. **Fix risk** Low.
→ `batches/B9-services-bridge.md` (7)

---

### IA-047 · Auto table columns round-trip to zero width

- **Severity** High · **Confidence** Confirmed (reproduced) · **Category** B
- **Location** `App/Bridge/FlowWalker.cs:275-281` (writes 0); `App/Bridge/FlowBuilder.cs:362-367`
  (reads 0 as absolute)

```
built columns:      133.33333333333331, Auto
walked ColWidthsPt:  99.99999999999999, 0
rebuilt columns:    133.33333333333331, 0
```

The walker records a non-absolute column as `0` and only discards the list when **every** column is
0; the builder reads `0` as an absolute zero width.

**How it fails.** A table mixing a fixed column with an auto one reopens with the auto column zero
pixels wide and its text gone from view. It also travels through the recovery file, so a crash
recovery reproduces the damage.

**The round-trip test cannot catch it**: walking the collapsed table produces 0 again, so builder
and walker agree with each other on a wrong answer. This is exactly the trap `CLAUDE.md` names under
"Measure rather than assume."

**Fix.** Treat `<= 0` as `GridLength.Auto` in the builder. One line. **Fix risk** Low.
→ `batches/B9-services-bridge.md` (8)

---

### IA-048 · "Save as DOCX instead" overwrites an existing `.docx` with no prompt

- **Severity** High · **Confidence** Confirmed · **Category** A, K
- **Location** `App/UI/MainWindow.Files.cs:567-572`; the unvetted path is produced at `:558`

```csharp
if (!string.Equals(path, session.FilePath, OrdinalIgnoreCase))
    return true;        // "a different file; the dialog already asked"
```

True for Save-As, where `SaveFileDialog.OverwritePrompt` really did ask. **False** for the
`SaveAsDocx` answer at `:558`, where `Path.ChangeExtension(path, ".docx")` produces a path no dialog
ever vetted.

**How it fails.** Edit `notes.txt`, press Ctrl+S, choose "Save as DOCX" — an existing `notes.docx`
is atomically replaced with no prompt and no `.bak` of its own content.

**Fix.** Check `File.Exists` on the derived path and prompt. **Fix risk** Low.
→ `batches/B7-window-ui.md` (3)

---

### IA-049 · The Windows theme-change handler runs off the UI thread

- **Severity** High · **Confidence** Likely · **Category** G, O
- **Location** `App/Themes/ThemeManager.cs:136` (subscription), `:151-163` (the work);
  subscriber at `App/UI/MainWindow.xaml.cs:117`

`SystemEvents.UserPreferenceChanged` is raised on its own hidden-window thread. The handler mutates
`Application.Current.Resources.MergedDictionaries` and raises `ThemeChanged` **inline**, whose
subscriber calls `DarkTitleBar.Apply` and then `new WindowInteropHelper(window).Handle` on a
`DispatcherObject`. Nothing marshals.

The default theme is `FollowWindows`, so this is live out of the box. `DarkTitleBar`'s catch filter
covers only `DllNotFoundException` and `EntryPointNotFoundException`, against a doc comment claiming
"Nothing here is allowed to throw."

**How it fails.** `InvalidOperationException` (wrong-thread access) when Windows switches
light/dark, or at sunset with automatic theme switching on.

**Confidence note.** Likely rather than Confirmed: the code path is unambiguous, but WPF sometimes
tolerates resource-dictionary mutation from a non-UI thread, so the throw was not reproduced. The
rest of the codebase **does** marshal (`FontRegistry.OnUi`, `SingleInstance`), so this is an
inconsistency rather than a convention.

**Fix.** Marshal through the dispatcher, as the neighbours do. **Fix risk** Low.
→ `batches/B7-window-ui.md` (4)

---

### IA-050 · `_busy` does not serialize saves — it is claimed after the modal dialogs

- **Severity** High · **Confidence** Confirmed · **Category** G
- **Location** `App/UI/MainWindow.Files.cs:279` (the test), `:294` and `:308` (modal dialogs),
  `:328` (the flag finally set); the inner save at `App/UI/MainWindow.Session.cs:408-416`

`SaveAsync` tests `_busy` at `:279`, opens `AskWhereToSave` and `ConfirmLossyFormat`, and only sets
`_busy = true` at `:328`. **A modal dialog pumps the dispatcher**, and WPF raises `OnDeactivated`
when an owned dialog takes activation — which fires `_ = AutoSaveEverythingAsync()`. That inner save
passes the `_busy` test and its `finally` clears the flag **while the outer write is still
running**.

**How it fails.** Last-writer-wins on the file and the `.bak`. No corruption, because temp names are
GUIDs — but the content that lands is not deterministically the content the user was saving.

**Credit where due:** `_busy` *does* stop the plain re-entrancy case. The defect is its placement,
not its existence.

**Fix.** Claim `_busy` before the dialogs, or use a proper async gate (`SemaphoreSlim`) around the
whole operation. **Fix risk** Low to Medium — claiming earlier means the flag is held across modal
dialogs, so the release path must be exception-safe.
→ `batches/B7-window-ui.md` (5), `batches/B9-services-bridge.md` (15)

---

### IA-051 · A test whose comment promises charstring validation asserts only that the array is non-empty

- **Severity** High · **Confidence** Confirmed · **Category** N
- **Location** `tests/ScratchpadLite.Core.Tests/`, the Type 1 charstring test

`Assert.True(code.Length > 0)` under a comment describing validation of the generated charstring.
The test passes for any non-empty byte array, including a completely wrong one.

**Fix.** Assert the actual operator sequence. **Fix risk** Low; tests only, **no version bump**.
→ `batches/B10-test-suite.md` (F3)

---

### IA-052 · Four tests named "refused" or "never crashes" pass whether or not the thing is refused

- **Severity** High · **Confidence** Confirmed · **Category** N
- **Location** four tests across `tests/ScratchpadLite.Core.Tests/`

`Assert.ThrowsAny<Exception>` and bare "did not throw" assertions that are satisfied by the wrong
exception, or by the operation quietly succeeding.

**How it fails.** The suite reports a guarantee it does not check — the same shape as `IA-010`.
**Fix.** Assert the specific exception type and message, or the specific refusal. **Fix risk** Low;
tests only, **no version bump**. → `batches/B10-test-suite.md` (F4)

---

### IA-053 · `ADeclarationPointingOutOfThePackageIsRefused` asserts nothing a successful traversal would violate

- **Severity** High · **Confidence** Confirmed · **Category** N, I
- **Location** the named test in `tests/ScratchpadLite.Core.Tests/`

The path-traversal guard is the thing this test exists to protect, and the assertion would still
pass if the traversal succeeded. Pairs with `IA-087` (`ResolveLocal`'s guard is a bare prefix match
that a sibling folder escapes) — the defect and the test that should have caught it.

**Fix.** Assert that the specific out-of-package path was rejected and that no file outside the
package was read. **Fix risk** Low; tests only, **no version bump**.
→ `batches/B10-test-suite.md` (F5)

---

### IA-054 · The suite contains culture-sensitive assertions and will fail on a comma-decimal or Turkish machine

- **Severity** High · **Confidence** Confirmed · **Category** N, O
- **Location** several tests across both test projects

String assertions on formatted numbers, and case comparisons that behave differently under the
Turkish `I`.

**How it fails.** Green on the author's machine and on CI, red for a contributor in Germany, France
or Turkey — for reasons that have nothing to do with their change. Note `IA-073` is the *production*
form of the same mistake (`IrNormalizer.Describe` falls into the current culture in two places out
of nine), so this is a blind spot the suite shares with the code it tests.

**Fix.** Pin `CultureInfo.InvariantCulture` in the assertions, and add one test run under a
comma-decimal culture. **Fix risk** Low; tests only, **no version bump**.
→ `batches/B10-test-suite.md` (F7)

---

### IA-055 · Tests write into the user's real data, font and recent-files folders

- **Severity** High · **Confidence** Confirmed · **Category** N, H
- **Location** several tests across both test projects

`dotnet test` mutates the developer's own `data/`, `fonts/` and recent-files state.

**How it fails.** Running the suite changes the running application's configuration — and `fonts/`
is the one directory `CLAUDE.md` marks untouchable. Tests reaching into it is the exact hazard that
rule exists to prevent, even if what they write today is harmless.

**Fix.** Redirect `AppPaths` to a temporary directory for the duration of the suite. **Fix risk**
Low; tests only, **no version bump**. → `batches/B10-test-suite.md` (F8)

---

### IA-056 · Round-tripping is the only coverage for three readers that parse untrusted bytes

- **Severity** High · **Confidence** Confirmed · **Category** N
- **Location** `DocxTests.cs`, the ODT tests, the Markdown tests

`CLAUDE.md` already states the principle: round-tripping "only proves this program agrees with
itself." The suite is built almost entirely out of it for exactly the three formats that read bytes
from outside.

`IA-047` is the proof that the concern is not theoretical: builder and walker agree with each other
on a wrong answer, and the round-trip test passes.

**Fix.** Fixture-driven tests with known-correct expected output, independent of the writer. **Fix
risk** Low; tests only, **no version bump**. → `batches/B10-test-suite.md` (F10)

---

### IA-057 · Twenty tests step aside, the documented figure is twelve, and the omissions include the ones that matter

- **Severity** High · **Confidence** Confirmed · **Category** N
- **Location** `tests/` (the step-aside tests); `CLAUDE.md` (the "twelve" claim)

`CLAUDE.md` documents twelve fixture-dependent font tests returning early on a clean clone. The real
number is **twenty**, and the extra eight are not all fixture-dependent — the Type 1 charstring
tests of `IA-011` are among them.

**How it fails.** The documented 444-vs-456 gap is understood and accepted; the undocumented part of
it is not, and it hides the fact that CI does not execute the code holding `IA-001`.

**Fix.** Correct the figure, and make the step-aside reason explicit per test so the count can be
derived rather than remembered. **Fix risk** Low; docs and tests only, **no version bump**.
→ `batches/B10-test-suite.md` (F11)

---

## 3.5 Info


**Test suite**

| ID | Finding | Location |
|---|---|---|
| IA-058 | F21 · A zero-width space inside a test method name | `97` |
| IA-059 | F22 · (G) The shared compile include is clean | `26-31; tests\ScratchpadLite.App.Tests\ScratchpadLite.App.Tests.csproj:2...` |

**Type 1 / CFF converter**

| ID | Finding | Location |
|---|---|---|
| IA-060 | 25. Smaller observations | `?` |

## 3.4 Low


**Core / Model / Platform / Formats**

| ID | Finding | Location |
|---|---|---|
| IA-061 | F18. `PaperFor` silently relabels any unrecognised page size as Letter | `src/ScratchpadLite.Core/Formats/PageFacts.cs:30-50 (fallback at :49); t...` |
| IA-062 | F19. `FormatRegistry.For(".rtf")` returns null while the same table says RTF can be read and written | `src/ScratchpadLite.Core/Formats/FormatRegistry.cs:86-98 (Handler: null)...` |
| IA-063 | F20. A flag with a missing argument is silently ignored | `src/ScratchpadLite.Core/Platform/CommandLine.cs:53-66` |
| IA-064 | F21. `IrNormalizer.Describe` drops into the current culture in two places out of nine | `src/ScratchpadLite.Core/Model/IrNormalizer.cs:280 and :411-412; correct...` |
| IA-065 | F22. Reading the `FontDir` property creates a directory | `src/ScratchpadLite.Core/Platform/AppPaths.cs:34-37; ten call sites, inc...` |
| IA-066 | F23. `IrComparer`'s correctness rests on the compiler interning empty collection expressions | `src/ScratchpadLite.Core/Model/IrComparer.cs:66 and :137` |
| IA-067 | F24. `Limits` reports unsafe names as "too large", and its size message can say "0 MB" | `src/ScratchpadLite.Core/Formats/Limits.cs:114 (name → FileTooLargeExc...` |
| IA-068 | F25. Merging adjacent runs is quadratic in the number of runs | `src/ScratchpadLite.Core/Model/IrNormalizer.cs:152` |
| IA-069 | F26. The style sheet is loaded, and possibly written, before the first frame | `src/ScratchpadLite.App/UI/MainWindow.xaml.cs:66-67, reached from App.xa...` |
| IA-070 | F27. `NormalizeLink` turns a Windows path into a `file://` URI, contradicting its own comment | `src/ScratchpadLite.Core/Model/IrNormalizer.cs:205-215` |
| IA-071 | F28. `SpDocument.Empty` is a shared instance behind read-only interfaces | `src/ScratchpadLite.Core/Model/Ir.cs:108-112; returned by Docx/DocxReade...` |
| IA-072 | F29. Settings values from a hand-edited file reach WPF unvalidated — mostly guarded, one gap | `src/ScratchpadLite.Core/Platform/Settings.cs:126-143 (Load does no rang...` |
| IA-073 | F30. Small behaviours in `TxtFormat` that are dead or lossy | `src/ScratchpadLite.Core/Formats/TxtFormat.cs:139, :92-95, :97, :230` |
| IA-074 | F31. `IrFeatures` compares style names case-sensitively against a case-insensitive sheet | `src/ScratchpadLite.Core/Formats/IrFeatures.cs:73 (extra file, in scope ...` |

**Dialogs / controls**

| ID | Finding | Location |
|---|---|---|
| IA-075 | 11. "Don't warn me again for this format" is honoured even when the user presses Cancel | `30 (Silence), :63-67 (OnCancel); caller UI/MainWindow.Files.cs:548-553.` |
| IA-076 | 12. `ColorPicker` keeps its recent colours in a `static` list, shared by three pickers and refreshed in only one | `18 (private static readonly List<Swatch> RecentColors), :24 (bound per ...` |
| IA-077 | 13. `ColorPicker.CurrentSwatch` is dead in the toolbar: nothing ever reads the colour at the caret | `20-26 (the 12×12 CurrentSwatch), ColorPicker.xaml.cs:47-60 (ShowCurren...` |
| IA-078 | 15. `ImageProperties`: the aspect lock jams the dialog shut on a zero-sized picture | `56 (_ratio = widthPt > 0 ? heightPt / widthPt : 1), :95-110 (OnWidthCha...` |
| IA-079 | 16. Four of the five validating dialogs never hide the red error message again | `138-139, UI/Dialogs/InsertLink.xaml.cs:58-59, UI/Dialogs/InsertTable.xa...` |
| IA-080 | 17. `InsertTable` both clamps and refuses, and the class comment says it does not | `12-16 (the comment: "clamped rather than merely complained about ... a ...` |
| IA-081 | 18. `Preferences` clamps intervals and limits with no feedback the user can see | `257-277 (TryReadSeconds), :279-299 (TryReadInt).` |
| IA-082 | 19. `SpecialChars` hands its live mutable list straight into the immutable `Settings` record | `27 (private readonly List<string> _recent), :52 (internal IReadOnlyList...` |
| IA-083 | 20. `FontPicker.FontEntry.NameStyle` is a constant bound into the template | `262 (public FontStyle NameStyle { get; } = FontStyles.Normal;), bound a...` |
| IA-084 | 21. The ad-hoc Cell Shading window is the only dialog with no themed background | `982-991.` |
| IA-085 | 22. `FontReport`: Copy to Clipboard ignores the user's sort, and the folder path is overwritten by status text | `168 (foreach (var row in (IEnumerable<Row>)Rows.ItemsSource)), :66, :18...` |
| IA-086 | 23. `InsertLink.WithScheme` turns a Windows drive path into an `https://` address | `113-118.` |
| IA-087 | 24. `SpecialChars` builds the character grid twice on every open, the first time for the wrong font | `40 (GroupBox.SelectedIndex = 0 in the constructor, which raises OnGroup...` |
| IA-088 | 25. Two non-resizable dialogs can be taller than a small screen's work area | `7-8 (MaxHeight="560", ResizeMode="NoResize"), UI/Dialogs/UnsavedChanges...` |

**Editor**

| ID | Finding | Location |
|---|---|---|
| IA-089 | 26. Tab and Shift+Tab are swallowed when the list command declines to act | `125 and :170 (return true regardless of whether anything changed); sibl...` |
| IA-090 | 27. Delete Column can leave a row with no cells, and can desync the column definitions | `335-357 (DeleteColumn); siblings :350 (row.Cells.Remove(target) with no...` |
| IA-091 | 28. Guards written as "reject the bad range" let NaN and infinity through | `367 (if (sizePt is < MinSizePt or > MaxSizePt) return;); siblings Forma...` |
| IA-092 | 29. Small things worth one line each | `478, :482, :500 allocate a Pen per space and per tab mark, inside OnRen...` |

**Font pipeline**

| ID | Finding | Location |
|---|---|---|
| IA-093 | 23. Dead code, confirmed by whole-project grep | `?` |
| IA-094 | 24. `FontIndex.Usable()`'s doc promises duplicate resolution it does not do, and `MarkDuplicates`'s remark overstates what it saves | `FontIndex.cs:237-238; FontPreparer.cs:493-497.` |
| IA-095 | 25. `WoffDecoder`'s stored-table condition is `>=` where its comment says "equal" | `WoffDecoder.cs:86-90.` |
| IA-096 | 26. `Woff2Decoder` accepts `numberOfHMetrics == 0`, and reports a loca-without-glyf font with the wrong reason | `Woff2Decoder.cs:757-761 and :769-773; Woff2Decoder.cs:251-256.` |
| IA-097 | 27. `FontFileKind` zip detection ignores the fourth signature byte | `FontFileKind.cs:173.` |
| IA-098 | 28. `FontIndex.Save` and `FontCache.Store` leave `.tmp` files behind when `File.Move` fails | `FontIndex.cs:164-174; compare FontCache.cs:89-105, which does clean up.` |
| IA-099 | 29. Minor hygiene | `?` |

**ODT / Markdown**

| ID | Finding | Location |
|---|---|---|
| IA-100 | 18. `Bordered`'s zero-width test is prefix matching on three magic strings | `StyleTable.cs:470-475.` |
| IA-101 | 19. `OdtXml.Color` admits any seven-character string, so "magenta" is written as an ODF colour | `OdtXml.cs:117-122 (normalized is { Length: 7 }); IrNormalizer.Normalize...` |
| IA-102 | 20. `fo:font-style` is compared case-sensitively while every neighbouring comparison ignores case | `StyleTable.cs:339 (Italic = fontStyle is "italic" or "oblique"). Neighb...` |
| IA-103 | 21. `BorderBottomOnly` is assigned unconditionally, so it does not inherit, and it ignores the left and right sides | `StyleTable.cs:456-465, consumed by IsRule (OdtReader.cs:350-357).` |
| IA-104 | 22. Culture-sensitive integer parses | `every one in my files — OdtReader.cs:678 (Int, used for number-column...` |
| IA-105 | 23. Dead parameters and discards | `OdtWriter.cs:506 + :561 (ct taken by WriteListItem and discarded with _...` |
| IA-106 | 24. Duplicated `Load`, and `styles.xml` parsed up to three times per open | `identical private Load methods at OdtReader.cs:247-263 and StyleTable.c...` |
| IA-107 | 25. Style names are escaped for spaces only | `OdtStyleMap.cs:64-65 (Encode), :68-69 (Decode); used at :26, :236, :293...` |
| IA-108 | 26. Image bytes from an opened package are never sniffed, and their MIME type is guessed from the attacker's filename | `OdtReader.cs:599-604 (bytes straight into ImageRun, type from MarkdownR...` |
| IA-109 | 27. An XML-level failure reaches the user as "could not be opened" with no reason | `OdtReader.cs:260-262 and StyleTable.cs:220-222 throw XmlException; Docu...` |
| IA-110 | 28. Blank paragraphs are dropped when saving to Markdown | `MarkdownWriter.cs:164-172.` |

**Services / Bridge**

| ID | Finding | Location |
|---|---|---|
| IA-111 | 17. Guards and plumbing in `Services/` that can never do anything | `Location as listed` |
| IA-112 | 18. `App.xaml.cs` describes a startup sequence it does not perform | `119-175` |
| IA-113 | 20. A forwarded path longer than 1,024 characters is dropped and both copies report success | `320-331` |
| IA-114 | 21. `FormatRegistry` hands out singleton handlers whose `Styles` are assigned from background threads | `76 and :139, against Core\Formats\FormatRegistry.cs:139 (return format....` |
| IA-115 | 22. Smaller items worth one line each | `?` |

**Test suite**

| ID | Finding | Location |
|---|---|---|
| IA-116 | F13 · Loose numeric assertions six-fold weaker than the requirement they cite | `158-160; tests\ScratchpadLite.App.Tests\FontRegistryTests.cs:336-338` |
| IA-117 | F14 · A test asserts a fact about the machine it runs on, which the project's own rules forbid | `100-110` |
| IA-118 | F16 · Leaked WPF windows and deliberately abandoned temp directories | `164-181` |
| IA-119 | F20 · `TheWrongKeyGivesBackSomethingThatIsNotAFont` asserts only inequality | `118-126` |

**Type 1 / CFF converter**

| ID | Finding | Location |
|---|---|---|
| IA-120 | 19. Weight-class table: synonyms disagree, the ordering comment is false, and `Demi` means two things | `AfmPfmReader.cs:240-249 (table and comment), :289-309 (KnownStyle)` |
| IA-121 | 20. Duplicated XML `<summary>` block | `Type1Parser.cs:262-269` |
| IA-122 | 21. Dead members and a misleading field type | `?` |
| IA-123 | 22. `GlyphList.ToCodePoints` hands out the cache's own arrays | `GlyphList.cs:66-69, with the cache at :36-37 and :202` |
| IA-124 | 23. Glyph names are ASCII-encoded, mangling any non-ASCII name | `CffWriter.cs:117 (info.FontName), :118 (every glyph name)` |
| IA-125 | 24. Repeated work in the hot path | `107 and :136 — Decrypt(encrypted, EexecKey, 4) is called twice on the...` |

## 3.3 Medium


**Core / Model / Platform / Formats**

| ID | Finding | Location |
|---|---|---|
| IA-126 | F10. `TxtFormat.Read` splits on eight line-ending characters and destroys five of them | `src/ScratchpadLite.Core/Formats/TxtFormat.cs:78-80, against DetectLineE...` |
| IA-127 | F11. A UTF-16 .txt is silently re-encoded as UTF-8, though the file recorded its encoding | `src/ScratchpadLite.Core/Formats/TxtFormat.cs:61-62 (claim), :277-284 (r...` |
| IA-128 | F12. Reading a .txt costs roughly five times the file size in memory, and the length cast can overflow | `src/ScratchpadLite.Core/Formats/TxtFormat.cs:68-88` |
| IA-129 | F13. A truncated `styles.json` is permanent, by design | `src/ScratchpadLite.Core/Model/StyleSheet.cs:152-170` |
| IA-130 | F14. The crash handlers are installed after the code most likely to crash | `src/ScratchpadLite.Core/Platform/AppPaths.cs:85-90; ordering at src/Scr...` |
| IA-131 | F15. Plain-text numbered lists never restart a nested level | `src/ScratchpadLite.Core/Formats/TxtFormat.cs:164, :189-194` |
| IA-132 | F16. Two running copies lose log lines, and rolled logs are only bounded by 7 days | `src/ScratchpadLite.Core/Platform/Log.cs:18 (Gate), :53 (AppendAllText),...` |
| IA-133 | F17. The writability probe is a point-in-time claim and its failures are invisible | `src/ScratchpadLite.Core/Platform/AppPaths.cs:96-108 (EnsureDir), :110-1...` |
| IA-134 | F7. `Settings.Save` says "atomically" and is not; the project's own helper shows what it should do | `src/ScratchpadLite.Core/Platform/Settings.cs:145-168; contrast src/Scra...` |
| IA-135 | F8. One undeletable old log file disables all logging, permanently and silently | `src/ScratchpadLite.Core/Platform/Log.cs:41-59, :85-100` |

**Dialogs / controls**

| ID | Finding | Location |
|---|---|---|
| IA-136 | 10. `ParagraphDialog`'s line-spacing combo mixes `ComboBoxItem` objects with `IsEditable="True"` | `101-109 (five ComboBoxItem children, IsEditable="True"), read back as a...` |
| IA-137 | 14. The whole `About` window is dead code; Help ▸ About is a `MessageBox` that the window's own comment argues against | `1296-1318, bound at :541.` |
| IA-138 | 26. Info cluster — small things, listed once, no individual fix urgency | `?` |
| IA-139 | 5. Page Setup silently rewrites a Tabloid document to Letter | `53-57 (the fallback) and :98 (the write-back); caller UI/MainWindow.Ses...` |
| IA-140 | 6. The 4-inch margin cap is never checked against the paper, so A5 can be given margins wider than the page | `25 (MaxMarginInches = 4, commented "The widest margin that still leaves...` |
| IA-141 | 7. `SizePicker`: Escape blanks the size box instead of restoring it, and the comment claims the opposite | `59-65. Compare the correct version at UI/Controls/FontPicker.xaml.cs:17...` |
| IA-142 | 8. `FontPicker`'s type-to-filter is never cleared, so the next dropdown opens filtered | `189-207 (Filter sets view.Filter), :153 (OnDropDownOpened only calls En...` |
| IA-143 | 9. `RecoveryDialog`: "Restore" with nothing ticked closes the dialog and does nothing, silently | `112 (DialogResult = ChooseRestore()), :123-141 (returns false and sets ...` |

**Editor**

| ID | Finding | Location |
|---|---|---|
| IA-144 | 11. A finished cell drag keeps overriding later keyboard selections, and rebuilds the table grid on every command requery | `762-770 (the drag branch of SelectedCells); siblings :718-727 (the Cond...` |
| IA-145 | 12. Bold/underline toggles wipe the other decoration across a mixed selection | `71-78 (ToggleStrikethrough reading existing); siblings FormatCommands.c...` |
| IA-146 | 13. Change Case re-cases run by run, and mutates ranges while holding pointers into them | `440-450; siblings FormatCommands.cs:458-466 (Recase), :468-487 (ToSente...` |
| IA-147 | 14. The "are you sure" dialog for a dangerous link shows a truncated address | `435-436 (Shorten); siblings LinkSupport.cs:368-373 (the confirmation te...` |
| IA-148 | 15. Enter on an empty nested list item calls the command this file documents as doing nothing to lists | `398 (EditingCommands.DecreaseIndentation.Execute); sibling and contradi...` |
| IA-149 | 16. Every Tab in a list rewrites every list in the outermost list, contradicting the comment that says it does not | `504-517 (ListsAround) and :488-498 (FixMarkers); siblings :519-536 (Wit...` |
| IA-150 | 17. Restart and Continue Numbering throw the caret to the top of the document | `461-467 (ContinueNumbering moving items) and :650-654 (SetStart moving ...` |
| IA-151 | 19. Resizing a picture cannot be undone, although the comment says it can | `510-526 (Done); the claim it fails: :500-509 — "Re-applying the final...` |
| IA-152 | 20. Static adorner fields keep a closed tab's editor and document alive | `391-392 (private static ResizeAdorner? _adorner; private static Image? ...` |
| IA-153 | 21. The per-document image store only ever grows | `240-253 (Store); siblings :236-238 (the ConditionalWeakTable), :125 (Ta...` |
| IA-154 | 22. Ctrl+K just after a link silently retargets that link instead of making a new one | `106 (if (LinkAt(editor) is { } existing)); siblings :30-38 (LinkAt prob...` |
| IA-155 | 23. The custom dictionary is always written as en-US, so added words are ignored in every other language | `239 (var lines = new List<string> { "#LID 1033" };); siblings :234-243 ...` |
| IA-156 | 24. The status bar's line number counts only top-level blocks, and is wrong inside lists and tables | `533-554 (CaretLineAndColumn); sibling :448 (its only caller, in the thr...` |
| IA-157 | 25. The 2-second regex cap is per paragraph, not per search | `38 (RegexTimeout) and :395 (passed to the Regex constructor); siblings ...` |

**Font pipeline**

| ID | Finding | Location |
|---|---|---|
| IA-158 | 10. `Woff2Decoder` never cross-checks the transformed `glyf`'s glyph count against `maxp`, and accepts transformed `glyf` with untransformed `loca` | `Woff2Decoder.cs:284 (numGlyphs from the transformed glyf header), Woff2...` |
| IA-159 | 11. A zero-point contour produces a glyph claiming 65,536 points | `Woff2Decoder.cs:461-471, specifically line 470.` |
| IA-160 | 12. `FontEmbedding.ForSave` matches the carried fonts case-sensitively while everything around it is case-insensitive | `FontEmbedding.cs:164, against FontEmbedding.cs:188, FontEmbedding.cs:21...` |
| IA-161 | 13. `FontLicenses.Generate` reads whole files with no size cap, and `OutOfMemoryException` is not caught | `FontLicenses.cs:110, with the catch filter at FontLicenses.cs:88-90.` |
| IA-162 | 14. `FONT_LICENSES.txt` is not reproducible across machines, and skips every format except TTF/OTF/WOFF/WOFF2 | `FontLicenses.cs:242 (StringComparer.CurrentCultureIgnoreCase), FontLice...` |
| IA-163 | 15. `FontCache.TryRead` and `PathFor` do not sanitise the cached file name that `Remove` guards against | `FontCache.cs:47 (TryRead), FontCache.cs:64 (PathFor), against the guard...` |
| IA-164 | 16. `SfntTables` writes several file-format fields with unchecked narrowing casts, and validates neither `UnitsPerEm` nor the glyph count | `SfntTables.cs:126 ((ushort)metrics.UnitsPerEm), :169 / :183 / :190 ((us...` |
| IA-165 | 17. `FontInspector.MapsCharacter` overflows its own bounds check | `FontInspector.cs:301-308.` |
| IA-166 | 18. A font mapping U+FFFF produces a cmap with two segments ending at 0xFFFF | `SfntTables.cs:503, reachable because SfntTables.cs:424 admits 0xFFFF (p...` |
| IA-167 | 19. `OutlineBeside` reads up to four whole files to answer a yes/no question, and the folder it computes is discarded | `FontPreparer.cs:585-601; the delegate it calls is FontPreparer.cs:621-6...` |
| IA-168 | 20. `ReleaseMemoryAfterBurst` claims its pause costs the user nothing; a blocking compacting Gen2 GC stops the UI thread too | `FontPreparer.cs:562-579, with the claim at FontPreparer.cs:557-560.` |
| IA-169 | 21. `Type42Extractor` implements a padding rule the class remark says it does not, and rejects the `dup n <…> put` form of `/sfnts` | `Type42Extractor.cs:90-93 against the remark at Type42Extractor.cs:19-24...` |
| IA-170 | 22. A Mac suitcase holding two Type 1 fonts is joined into one corrupt PFB | `MacFontExtractor.cs:276-338, specifically the single pair of accumulato...` |
| IA-171 | 5. `FontScanner.Scan` opens and reads every file on every pass, which the class remark says it does not | `FontScanner.cs:63 (the unconditional Classify call), contradicting Font...` |
| IA-172 | 6. `FontInspector.EmbeddingRights` mislabels fsType and never reports the one restriction that matters; three sites disagree about the same flag | `FontInspector.cs:55-62; sibling sites FontLicenses.cs:150-153, FontEmbe...` |
| IA-173 | 7. `WoffDecoder.ReadAll`'s fast path double-applies the segment offset, and has never executed | `WoffDecoder.cs:126-136, specifically line 130. Unique in the batch — ...` |
| IA-174 | 8. `Zip` members that are too large vanish without a Font Report row, and an entry of exactly the cap is rejected | `ZipFontSource.cs:94-97 (silent skip), ZipFontSource.cs:169-178 (off-by-...` |
| IA-175 | 9. `MemoryStream` capacity in the zip reader trusts the number the comment two lines below says must not be trusted | `ZipFontSource.cs:161, with the contradicting comment at ZipFontSource.c...` |

**ODT / Markdown**

| ID | Finding | Location |
|---|---|---|
| IA-176 | 10. Markdown numbered-list counters are never reset, so later lists continue the first one's numbering | `MarkdownWriter.cs:64 (numbers), :204-208 (increment), :92 (the only num...` |
| IA-177 | 11. Every table in an ODT is named "Table1" | `OdtWriter.cs:732-734.` |
| IA-178 | 12. Embedding the app's own default font produces two `style:font-face` declarations with the same name | `OdtStyleMap.cs:166-175 (unconditional Calibri and Consolas) plus :177-1...` |
| IA-179 | 13. A nested table inside a table cell is silently dropped by the Markdown writer, and the promised warning does not exist | `MarkdownWriter.cs:277-299 (CellText handles is Paragraph only), :219-22...` |
| IA-180 | 14. Cell border detection checks two of the four sides, contradicting its own comment | `StyleTable.cs:295-298; consumed via CellHasBorder (:578) from OdtReader...` |
| IA-181 | 15. Consecutive Code paragraphs each get their own fence | `MarkdownWriter.cs:160-162; the reader that guarantees the input shape i...` |
| IA-182 | 16. Percentage and `em` lengths are silently dropped, including the font sizes LibreOffice actually writes | `OdtXml.cs:78-113; affected callers StyleTable.cs:325 (fo:font-size), :3...` |
| IA-183 | 17. A content.xml automatic style silently overrides a styles.xml named style of the same name | `StyleTable.cs:160 (part order), :181 (_definitions[name] = style), :192...` |
| IA-184 | 8. `ResolveLocal`'s traversal guard is a bare prefix match, so a sibling folder escapes it | `MarkdownReader.cs:420 (full.StartsWith(root, StringComparison.OrdinalIg...` |
| IA-185 | 9. Markdown sidecar images are deleted and rewritten at the final location before the document is committed, and the delete glob eats the user's files | `### 9. Markdown sidecar images are deleted and rewritten at the final l...` |

**Services / Bridge**

| ID | Finding | Location |
|---|---|---|
| IA-186 | 10. `RecentFiles` does not use the safe-save primitive that sits next to it | `92 (worst), :69-72 (same flaw as Settings.Save). Siblings repeating the...` |
| IA-187 | 11. Nothing ever cleans up the temp files a crash leaves in the user's document folder | `79; siblings Services\RecentFiles.cs:69, Core\Platform\Settings.cs:160,...` |
| IA-188 | 12. The walker silently drops content it does not recognise | `325-376 (WalkInlines — no default case, no log) and :93-126 (WalkBloc...` |
| IA-189 | 13. Bold and italic are written as direct formatting on every run, contradicting the class's own stated rule | `486-487` |
| IA-190 | 14. `Printing.FindPdfPrinter` leaks print queues and returns one whose server has been disposed | `112-135, consumed at :104` |
| IA-191 | 9. Recovery writes overlap on one file, and a failed write is never retried | `151-162 (WriteAsync), :128 (the tick lambda), driven by UI\MainWindow.S...` |
| IA-192 | On your four context items | `?` |

**Test suite**

| ID | Finding | Location |
|---|---|---|
| IA-193 | App (`tests/ScratchpadLite.App.Tests`) | `?` |
| IA-194 | Core (`tests/ScratchpadLite.Core.Tests`) | `?` |
| IA-195 | F12 · Tests with no assertion | `364-368; tests\ScratchpadLite.App.Tests\RecoveryTests.cs:445-447, :480-...` |
| IA-196 | F15 · Global state is mutated and never restored | `365-371; tests\ScratchpadLite.App.Tests\FontRegistryTests.cs:192-210; t...` |
| IA-197 | F17 · `ReleaseAuditTests` becomes nine silent passes if the solution file is ever renamed | `39-54, gates at :83, :105, :121, :137, :158, :180, :194, :217, :237` |
| IA-198 | F18 · Four user-visible settings are round-tripped through a dialog and tested nowhere else | `52-55; tests\ScratchpadLite.Core.Tests\PlatformTests.cs:272` |
| IA-199 | F19 · No test covers an oversize embedded font part or an oversize image on the read path | `326-366; tests\ScratchpadLite.App.Tests\ImageAndLinkTests.cs:221-247` |
| IA-200 | F6 · "Clamped" tests assert that two constants exist, not that anything is clamped | `494-501; tests\ScratchpadLite.App.Tests\AutoSaveTests.cs:409-414` |

**Type 1 / CFF converter**

| ID | Finding | Location |
|---|---|---|
| IA-201 | 10. `endchar` and `seac` inside a subroutine unwind only one level | `CharStringConverter.cs:279-281 (endchar), :289-292 + :317-319 (seac), :...` |
| IA-202 | 11. A truncated flex leaves `_inFlex` stuck true and silently swallows the rest of the glyph | `CharStringConverter.cs:421 (set), :450 (the only clear), :537-545 (the ...` |
| IA-203 | 12. A `.pfm` beside the font suppresses the `.afm` entirely — losing the widths the code says should win | `AfmPfmReader.cs:70-84, consumed at Type1Converter.cs:95` |
| IA-204 | 13. AFM widths are applied without scaling to the font's units per em | `Type1Converter.cs:95-98, against unitsPerEm computed at :66-72` |
| IA-205 | 14. `Scale` reads one cell of the FontMatrix and ignores the rest | `Type1Converter.cs:279-285, parsed at Type1Parser.cs:123` |
| IA-206 | 15. Every interpreter bail-out is silent — nothing reaches the Font Report | `CharStringConverter.cs:101-104 (depth), :110-113 (fuel), :126-129, :135...` |
| IA-207 | 16. Operand access is inconsistent between operators, and the 24-operand limit is not enforced | `Bottom-indexed: CharStringConverter.cs:164-166 (hsbw), :211 (rlineto), ...` |
| IA-208 | 17. `Unmapped` can be reported as a negative number | `Type1Converter.cs:173, with symbol built at :232-240` |
| IA-209 | 18. `Condition="Exists(…)"` turns a missing glyph list from a build error into a runtime failure | `src/ScratchpadLite.Core/ScratchpadLite.Core.csproj:23, against GlyphLis...` |
| IA-210 | 9. The 10-second per-file timeout cannot interrupt this converter | `FontPreparer.cs:30 (PerFileLimit), :193 (perFile.CancelAfter), :261-263...` |

<!-- next free id: IA-211 -->

**Build, packaging, config and CI** *(read by the lead inspector)*

| ID | Finding | Location | Sev |
|---|---|---|---|
| IA-211 | Nothing ties the git tag to `<Version>`: pushing `v1.12` without bumping produces a release called v1.12 carrying `ScratchpadLite-v1.11-windows-x64.zip`, and `fail_on_unmatched_files` cannot notice because `dist/*.zip` still matches | `.github/workflows/build.yml:19-23,56-61`; `build/build.ps1:28,231,283` | Medium |
| IA-212 | `redteam/` and `audit/` are untracked and **would ship inside the next source zip** — the exclusion list is a hand-maintained denylist, and this is the third instance of the same leak (blueprint 14 Nov, `.optimization/` 18 Nov, `redteam/` now) | `build/build.ps1:246` (`$excludedDirs`) | Medium |
| IA-213 | The `redteam/` proof-of-concept reports a false result: `Add-Type` of a `net10.0` assembly fails under Windows PowerShell 5.1, every `Limits` call throws "Unable to find type", and the script prints that as `REFUSED`, which reads like the guard working. **It never calls `CheckZip` at all**, and its 8,192× figure comes from .NET Framework, not the shipped runtime | `redteam/tests/RT-01-zip-amplification.ps1` (untracked, 174 lines) | Medium |
| IA-214 | Five of the six shipped documents contradict `.gitattributes`, which states the intent in as many words: keep text CRLF "in the working tree **and in the shipped zip**". Measured in the v1.11 zip: `README.txt`, `USER_GUIDE.md`, `CHANGELOG.txt`, `THIRD_PARTY_LICENSES.txt`, `QA_CHECKLIST.md` all LF. The only compliant file is the one the app generates at build time | `.gitattributes:3`; `build/build.ps1:117-121` | Low |
| IA-215 | Both published zips use backslash path separators, against ZIP APPNOTE 4.4.17.1 (portable zip 22/22 entries; source zip 207/220). Tested rather than assumed: Info-ZIP warns and extracts correctly, .NET extracts cleanly — so a real spec violation with a visible warning on Linux/macOS, not a failure | `build/build.ps1:233`, `:296` (`Compress-Archive`) | Low |
| IA-216 | The reported startup "median" is the third smallest of four, not a median — `$warm` holds runs 2..5 and `Floor(4/2)` indexes element 2. Every startup figure published in `CHANGELOG.txt` is biased upward by roughly half the interquartile spread | `build/build.ps1:160-163` | Low |
| IA-217 | `app.manifest` carries a second version, nine releases stale, against `CLAUDE.md`'s "One version, one place" rule. `ReleaseAuditTests` checks the manifest for DPI awareness, long paths, code page, `asInvoker` and the OS GUID — but not this | `src/ScratchpadLite.App/app.manifest:3` | Low |
| IA-218 | No `timeout-minutes` on the CI job, while `build.ps1` calls `Start-Process -Wait` on a **GUI** executable five times. A modal dialog or a hung single-instance handshake blocks until GitHub's 6-hour default. The idle-memory step is bounded by its own `WaitForExit(10000)`; the five startup runs are not | `.github/workflows/build.yml:28-30` | Low |
| IA-219 | `FILES.txt` is written into the repository root and deleted 17 lines later with no `try/finally` under `$ErrorActionPreference = 'Stop'`, so any failure between leaves it as untracked litter that the *next* source zip would then include as a project file | `build/build.ps1:270-298` | Low |
| IA-220 | Package versions are declared twice — `Microsoft.NET.Test.Sdk 17.12.0`, `xunit 2.9.2`, `xunit.runner.visualstudio 2.8.2` each pinned in two `.csproj` files. Dependabot groups them, which hides the risk rather than removing it | `tests/*/ScratchpadLite.*.Tests.csproj` | Info |

**Window, toolbars, tab strip, status bar, themes** *(read by the lead inspector)*

| ID | Finding | Location | Sev |
|---|---|---|---|
| IA-221 | Nineteen fire-and-forget tasks, and `SaveAsync`'s riskiest work sits **outside its own `try`** — the document walk is at `:302`, the `try` begins at `:330`. A throw there escapes into a discarded `Task`; `OnUnobservedTaskException` logs it only at GC finalisation. On screen: Ctrl+S does nothing, the asterisk stays, no dialog, no status line. (No `async void` anywhere — that part is clean) | `App/UI/MainWindow.Files.cs:302`, `:330`; `App/App.xaml.cs` | Medium |
| IA-222 | A tab switch leaves the previous document's word counts, missing-fonts bar and AutoSave tooltip on screen — the switch handler refreshes none of the three | `App/UI/MainWindow.xaml.cs:180-202` | Medium |
| IA-223 | Double-clicking the format painter **cancels** it. The button is three-state, so the cycle is false → true → null → false, and the trailing `Click` sees `IsChecked == null` and calls `Cancel()`. The tooltip says "double-click to keep on" | `App/UI/Shared.xaml:135`; the painter's `Click` handler | Medium |
| IA-224 | Window placement is tested against the VirtualScreen **bounding box**, not against a real monitor, so an L-shaped arrangement restores the window into dead space — the exact symptom the doc comment says it prevents. Size is never clamped to the target monitor | `App/UI/MainWindow.xaml.cs` (placement restore) | Medium |
| IA-225 | Four items run before the first frame that the speed budget does not permit: a discarded `StyleSheet.LoadEmbedded()` (stream + JSON parse #1) forced by a field initializer, `WriteDefaultIfMissing` (`File.Exists`, plus a create and copy on first run), `LoadOrDefault` (`File.Exists` + `OpenRead` + JSON parse #2), and `Log.Info("window created")` — normally the process's **first** log call, which triggers `Prune()`: a directory enumeration, a `GetLastWriteTime` per entry, possible deletes, a roll, and a blocking `File.AppendAllText` | `App/UI/MainWindow.xaml.cs:129`; `Core/Model/StyleSheet.cs`; `Core/Platform/Log.cs` | Medium |
| IA-226 | AutoSave walks every open document **twice** per save, and the "is this document slow" timing measures only the half that does not block the UI | `App/UI/MainWindow.Session.cs:338`; `App/UI/MainWindow.Files.cs:302` | Medium |
| IA-227 | `Commands.TextColor`, `Commands.Highlight`, `Commands.SetFontSize` and `Commands.SetFontFamily` have **zero references anywhere**, and `ToggleAutoSave`'s binding is unreachable — all are constructed on the startup path by `Commands.All` | `App/UI/Commands.cs` | Low |
| IA-228 | `_matchesFor` and `_matchesFrom` are written in five places and read in none | `App/Editor/Find.cs` | Low |
| IA-229 | Three static event subscriptions are never removed (`ThemeChanged`, `FontsChanged`, `PreparationProgress`) — harmless in the product, accumulates across the test suite | `App/UI/MainWindow.xaml.cs` | Low |
| IA-230 | The AutoSave tooltip never returns to its plain text: "Null keeps the plain explanation" keeps the **last** explanation instead | `App/UI/MainWindow.Session.cs` | Low |
| IA-231 | Word Count's "Paragraphs" counts top-level blocks, so a table is 1, a list is 1, and the paragraphs inside them count as 0 | `App/UI/Dialogs/WordCount.xaml.cs` | Low |
| IA-232 | Clicking a tab rebuilds the strip synchronously inside the mouse-down handler, then captures the mouse on the now-detached header, so drag-to-reorder from an inactive tab is unreliable | `App/UI/TabStrip.xaml.cs` | Low |
| IA-233 | Any exception in a command handler terminates the app, because `Bind` has no guard. Defensible under Section 9 — except that four commands already catch locally, so the window disagrees with itself about whether a failed action is fatal | `App/UI/MainWindow.Commands.cs` (`Bind`) | Low |
| IA-234 | Zoom is per-`EditorView` but seeded from `_settings.Zoom` and written back only in `OnClosing`, from whichever tab happened to be in front. A new tab opens at the **startup** zoom, not the current one | `App/Editor/EditorView.xaml.cs`; `App/App.xaml.cs` (`OnClosing`) | Low |
| IA-235 | `Editor`/`Rtb`/`Session` dereference `_tabs.Active!`. Every path into the gap where `_active` is null was traced and no dispatcher pump was found, so this is latent rather than live — recorded so the next change near it knows the guarantee is unenforced | `App/UI/MainWindow.xaml.cs` | Info |

**Cross-file**

| ID | Finding | Location | Sev |
|---|---|---|---|
| IA-236 | One concept, three paper tables. The v1.11 consolidation that created `PageFacts` stopped one copy short, and `PageFacts`' own remark records that this exact duplication already caused a bug once. `Printing` deliberately lacks Tabloid, so merging naively changes behaviour — which is `IA-065`, Page Setup silently rewriting a Tabloid document to Letter | `Core/Formats/PageFacts.cs:32-39`; `Core/Formats/Docx/DocxWriter.cs:697-713`; `App/Services/Printing.cs:277-282` | Medium |
| IA-237 | The test suite is green and silent on the whole class of defect found here: **987 passed, 0 failed, 0 skipped, 0 warnings** on the unmodified tree, against four executed process deaths and one exponential blowup reachable by opening a file. No test anywhere constructs a deeply nested document, a crafted font, or a forged archive header | `tests/` (whole) | Info |

---

## 4. Optimization opportunities

Behaviour-preserving only. Each is labelled **Optimization**, not Defect, and none is a
prerequisite for any fix above. Two items that began as optimization observations were promoted to
Critical because the cost is unbounded rather than merely large — `IA-007` (formatting marks) and
`IA-027` (quadratic `callothersubr`) — and are not repeated here.

| ID | Opportunity | Location | Expected benefit | Risk of changing it |
|---|---|---|---|---|
| IA-238 | `FontScanner.Scan` opens and reads **every file on every pass**, which the class remark says it does not. Cache by path + size + last-write and skip unchanged files | `App/Services/FontScanner.cs` | Large, on every font-folder rescan; scales with the user's font count | Low — the cache key is standard, but it must invalidate on content change, not just mtime |
| IA-239 | `OutlineBeside` reads up to four whole files to answer a yes/no question, **and then discards the folder it computed** | `Core/Fonts/OutlineBeside.cs` | Four file reads removed per call | Low |
| IA-240 | Merging adjacent runs is quadratic in the number of runs | `Core/Formats/IrNormalizer.cs` | Noticeable on documents with heavy inline formatting | Low — a single-pass merge is a local rewrite |
| IA-241 | `styles.xml` is parsed up to **three times per open**, and `Load` is duplicated | `Core/Formats/Odt/OdtReader.cs`, `StyleTable.cs` | Roughly two-thirds off ODT style parsing | Low |
| IA-242 | `SpecialChars` builds the character grid **twice** on every open, the first time for the wrong font | `App/UI/Dialogs/SpecialChars.xaml.cs` | Halves a visible dialog delay | Low |
| IA-243 | Reading a `.txt` costs roughly **five times the file size** in memory, and the length cast can overflow | `Core/Formats/TxtFormat.cs:68-88` | Large on big text files; also removes an overflow | Low to Medium — streaming changes the read shape |
| IA-244 | `ReleaseMemoryAfterBurst` claims its pause costs the user nothing; a blocking compacting Gen2 GC stops the **UI thread** too | `App/Services/FontRegistry.cs` | Removes an unexplained UI freeze after font preparation | Low — make it background, or drop it |
| IA-245 | Repeated work in the Type 1 hot path (recomputed values inside the per-glyph loop) | `Core/Fonts/Type1/CharStringConverter.cs` | Meaningful on large Type 1 fonts | Low |
| IA-246 | A finished cell drag keeps overriding later keyboard selections, **and rebuilds the table grid on every command requery** | `App/Editor/TableCommands.cs` | Removes per-keystroke grid rebuilds in tables | Medium — the drag state machine is the behavioural part; fix that first (it is `IA-152`) |
| IA-247 | The per-document image store only ever grows: images removed from the document are never released | `App/Editor/ImageStore.cs` | Bounded memory in a long editing session | Low — needs a reference check before eviction |
| IA-248 | `Printing.FindPdfPrinter` returns a `PrintQueue` whose `LocalPrintServer` the `using` has already disposed, never disposes the match, and never disposes the queues it enumerated past | `App/Services/Printing.cs` | Stops handle accumulation per PDF export in an app meant to be left open | Low — this is also a correctness bug (`IA-163`) |
| IA-249 | Static adorner fields keep a closed tab's editor and document alive | `App/Editor/` adorners | Releases a whole document per closed tab | Low |
| IA-250 | The four startup items outside the permitted path (`IA-225`), chiefly the discarded `LoadEmbedded()` whose result is thrown away four lines later | `App/UI/MainWindow.xaml.cs:129` and neighbours | Directly against the 1.0 s warm budget, which is Section 0's hard rule | Low for the discarded parse; Medium for deferring the log prune |

---

## 5. Dead code inventory

Nothing is listed here without a whole-project search for every reference, including string-based,
reflection-based, config-based and dynamic uses. Where a member looked dead and proved not to be,
it is recorded in §7 instead.

### Proven unused

| What | Location | Proof |
|---|---|---|
| `Settings.SuppressSaveWarning` | `Core/Platform/Settings.cs:113-116` | **One reference in the entire repository: its own declaration.** Not even the dialog touches it |
| `Settings.TxtWriteBom` | `Core/Platform/Settings.cs:97` | Hits are the declaration and `Preferences.xaml.cs:126`, `:227` only. No consumer |
| `Settings.MaxOpenFileBytes` | `Core/Platform/Settings.cs:98` | Hits are the declaration and `Preferences.xaml.cs:128`, `:228` only |
| `Settings.RecentFilesCount` | `Core/Platform/Settings.cs:96` | Hits are the declaration and `Preferences.xaml.cs:124`, `:225` only; `RecentFiles.Load(10)` is hard-coded |
| `Commands.TextColor`, `Commands.Highlight`, `Commands.SetFontSize`, `Commands.SetFontFamily` | `App/UI/Commands.cs` | Zero references anywhere, XAML included. All four are still constructed on the startup path by `Commands.All` |
| `ToggleAutoSave`'s key binding | `App/UI/MainWindow.Commands.cs` | Registered, unreachable |
| `_matchesFor`, `_matchesFrom` | `App/Editor/Find.cs` | Written in five places, read in none |
| The entire `About` window | `App/UI/Dialogs/About.xaml(.cs)` | Help ▸ About is a `MessageBox`. The window is never constructed — and its own comment argues against the `MessageBox` that replaced it |
| `ColorPicker.CurrentSwatch` | `App/UI/Controls/ColorPicker.xaml.cs` | Nothing ever reads the colour at the caret |
| `FontPicker.FontEntry.NameStyle` | `App/UI/Controls/FontPicker.xaml.cs` | A constant bound into the template; cannot vary |

### Unreachable branches

| What | Location | Why it cannot run |
|---|---|---|
| The BOM branch in `TxtFormat.Write` | `Core/Formats/TxtFormat.cs:131-136` | Gated on `TxtWriteBom`, which nothing sets (above) |
| The DOCX embedded-font size check | `Core/Formats/Docx/DocxReader.cs:186` | `if (stream.CanSeek)` — **proved false 100% of the time** by harness for an OpenXML part stream |
| `catch (PlatformNotSupportedException)` — the USB-stick fallback | `App/Services/FileOps.cs` | On Windows `File.Replace` maps every failure to `IOException`/`UnauthorizedAccessException`; probed against six scenarios including a real exFAT volume, and it never appeared |
| Four of six `catch` clauses | `App/Services/Recovery.cs:202-204` | `FileOps.AtomicWrite` converts everything to `SaveException` first |
| `catch (OperationCanceledException) { throw; }` | `App/Services/DocumentIo.cs:100` | `ReadAsync`/`WriteAsync` take a token, and **every call site passes `CancellationToken.None`** |
| The blanket catch that would mislabel a cancellation | `App/Services/FileOps.cs:102` | Unreachable only because of the line above |
| `PrintQueueException` listed beside its own base class | `App/Services/Printing.cs:129`, `:156` | The base clause catches first |
| `WoffDecoder.ReadAll`'s fast path | `Core/Fonts/Woff/WoffDecoder.cs` | Double-applies the segment offset; the condition **has never been true** |
| `_ = depth;` | `Core/Fonts/Type1/CharStringConverter.cs:530` | The parameter that would fix `IA-001` is passed in and discarded |

### Noted but *not* dead

- `RelayCommand.RaiseCanExecuteChanged` — looks unused, is load-bearing for the compiler.
  Confirmed twice: by grep, and by a build harness reproducing `CS0067` when it is removed.
- The "Don't warn me again" checkbox — **not** dead. It works for the session through a static
  `HashSet` and is simply never persisted (`IA-043`). The first two readings of this were wrong;
  the correct answer is narrower than either.

---

## 6. Cross-file conflicts

| # | Conflict | Where | Resolution |
|---|---|---|---|
| 1 | **"Recent files" has three values** — setting 10, `Keep = 20`, literal `Load(10)` | `Settings.cs:96`; `RecentFiles.cs:21`; `MainWindow.Files.cs:729` | `IA-042`. Three independent inspectors found this separately |
| 2 | **One concept, three paper tables** | `PageFacts.cs:32-39`; `DocxWriter.cs:697-713`; `Printing.cs:277-282` | `IA-236`. The v1.11 consolidation stopped one copy short; `Printing` deliberately lacks Tabloid, so merging naively would change behaviour |
| 3 | **Two versions of the product** | `Directory.Build.props` (1.11) vs `app.manifest:3` (1.0.0.0) | `IA-217`. Against `CLAUDE.md`'s "One version, one place" |
| 4 | **Three sites disagree about the same fsType flag** | `FontInspector.EmbeddingRights` and two others | Batch B4 finding 6 (`IA-...`, font pipeline table) |
| 5 | **Package versions declared twice** | both test `.csproj` files | `IA-220` |
| 6 | **Section 7.5 claims guards that two formats do not get** | blueprint vs `Limits.cs` call sites | `IA-013`. The code wins; the blueprint is a claim |
| 7 | **`CLAUDE.md` says twelve step-aside tests; there are twenty** | `CLAUDE.md` vs `tests/` | `IA-057` |
| 8 | **`.gitattributes` promises CRLF in the shipped zip; five of six files are LF** | `.gitattributes:3` vs the v1.11 zip | `IA-214` |
| 9 | **Case sensitivity disagrees with its neighbours in four places** | `IrFeatures` style names, `FontEmbedding.ForSave`, `fo:font-style`, ODT style lookup | Each listed in the Medium tables; the pattern is worth one fix pass rather than four |

### An inspector disagreement, recorded

Two inspectors reached opposite conclusions about `FormatCommands.cs:686-687`. The Dialogs
inspector filed it under **Checked and clean**, reasoning that `Round` converts a `Thickness(NaN)`
margin to 0 before the dialog ever sees it — "with a comment saying this was found the hard way."
The Editor inspector filed the same line as a **High defect**.

The lead inspector read the source and resolved **for the Editor inspector**. The doc comment's
premise — *"the flow layout draws auto as no margin"* — was measured and is false: three paragraphs
with Auto margins occupy **106.4 DIP**, the same three with `Margin = Thickness(0)` occupy
**63.8 DIP**. The conversion protects the display and corrupts the document. Filed as `IA-034`.

This is recorded because the losing argument was the one the source comment makes, and a future
reader deserves to know the comment was tested rather than trusted.

---

## 7. Checked and clean

Areas examined in full and found sound. Listed so the reader knows they were looked at, not skipped.

**Build, packaging and CI**
- **The `NEEDS A DECISION` handshake really works.** `build.ps1:94` greps `FONT_LICENSES.txt` for a
  marker that `FontLicenses.cs:209` genuinely writes, and `FontPipelineTests.cs:616` asserts it. A
  build-time safety check that actually fires — rare enough to be worth naming.
- **The action pins are correct.** All four are full 40-character commit SHAs with the release in a
  trailing comment. `permissions: contents: write` is the minimum the attach step needs, and both
  `if-no-files-found: error` and `fail_on_unmatched_files: true` fail closed.
- **`app.manifest` is otherwise right**: `asInvoker` with `uiAccess="false"`, PerMonitorV2 in both
  the 2016 and 2005 spellings, `longPathAware`, `activeCodePage` UTF-8 in the 2019 namespace, and
  the Windows 10/11 supported-OS GUID.
- **`.gitignore` correctly excludes** the font bundle, fixtures, `data/`, build output and the
  blueprint, with explicit README exceptions.
- **`Measure-Startup` is methodologically sound** apart from `IA-216`: it correctly uses `-Wait` (a
  GUI exe would not otherwise block), reads the result from a file rather than stdout, and excludes
  the first run — all three with the reason written down.
- **`build.ps1` never writes into `fonts/`.** It reads the bundle and copies it into `dist`, which
  is exactly what Section 0 requires.
- **`default-styles.json` parses**, and every style name matches the eleven `StyleSheet` names the
  tests assert.

**Window and UI**
- **No `async void` anywhere in the application.** Checked file by file.
- **`BindCommands` captures no tab-specific local.** All 285 lines read; every registration reaches
  the editor through the `Rtb`/`Session` properties, read at execution time. The doc comment is
  accurate.
- **The dirty flag, the title and the tab header are one source read four ways**, not four states
  that can diverge.
- **The two theme dictionaries define identical key sets**, verified name by name.
- **The one NaN-sensitive `Thickness` comparison in the UI handles it correctly** with
  `double.IsNaN`. (The defect in `IA-034` is in the editor's conversion, not here.)

**Core and formats**
- `AppPaths.FontDir` is read only from `OpenFontFolder` and `ShowAbout`, both user-initiated —
  correctly off the startup path.
- Font preparation, spell check and startup-file opening are all in `OnContentRendered`, and
  `--measure-startup` returns before them. The measurement is honest about what it measures.
- `ScratchpadLite.Core` references no WPF type. The `net10.0` / `net10.0-windows` split is intact
  and compiler-enforced, as `CLAUDE.md` requires.
- The single-instance mutex claim itself is correct; the defect in `IA-046` is in the *fallback*
  path, not the claim.

---

## 8. Not verified

Stated plainly, with what would settle each.

| What could not be confirmed | Why | What would settle it |
|---|---|---|
| Whether the `FileOps` USB fallback **succeeds** once `IA-045` makes it reachable | FAT32 could not be mounted on this machine; exFAT was tested and supports `ReplaceFile` fine | A FAT32 volume, or an SMB/WebDAV redirector |
| Whether backslash zip entries break any extractor beyond the two tested | Info-ZIP 6.00 and .NET were tested and both cope. Python's `zipfile` is the common third consumer and treats the separator literally — **but this project forbids other runtimes, so no interpreter was installed to check** | A Linux box with `unzip` from a different vendor, or the user's own target environment |
| Whether `IA-049` (theme handler off the UI thread) actually throws | WPF sometimes tolerates resource-dictionary mutation from a non-UI thread; the code path is unambiguous but the exception was not reproduced | Switching Windows light/dark with the app open, repeatedly, on a machine with automatic switching enabled |
| `FlowWalker`'s own recursion ceiling | It survived 800 levels — the deepest `FlowBuilder` will produce before dying — so its limit is above that and unmeasured. It sits on the **recovery and AutoSave** paths, which `FlowBuilder` does not | A direct harness against `FlowWalker` with synthetic IR |
| Whether the app exits cleanly under `--font-licenses` on a headless runner | CI runs succeed, so it does in practice; the step was not isolated | A deliberate failure injection in that step |
| All 28 binary files | Not readable as text. Several were *used* as harness inputs rather than read | n/a — correctly out of scope |
| Everything in `QA_CHECKLIST.md` that needs a person | Out of scope for a code inspection, and **none of the 17 has been done**, including check 1: a PC that never had .NET | `RELEASE_ACCEPTANCE.md`, which already exists for exactly this |

### One scope note worth stating directly

This inspection read code. It did not run the application, click its menus, or open a real document
in it. Every behavioural claim above is either proved by a harness against the compiled assemblies
(the seven marked **Confirmed (executed)** or **(measured)**) or derived from the source with the
reasoning shown. Where those two kinds of evidence differ in weight, the entry says which it is.

The test suite was run once, unmodified, to establish the baseline: **987 passed, 0 failed, 0
skipped, 0 warnings.**

---

## Appendix A — Coverage Ledger

269 rows. `Read` means every line of that file was read, first to last. The machine-readable copy is
`audit/coverage-ledger.csv`; the per-batch raw reports are under `audit/batches/`.

| File | Lines | Status | Inspector |
|---|---:|---|---|
| `.gitattributes` | 21 | Read | Lead auditor |
| `.github\dependabot.yml` | 81 | Read | Lead auditor |
| `.github\workflows\build.yml` | 61 | Read | Lead auditor |
| `.gitignore` | 32 | Read | Lead auditor |
| `.optimization\count.ps1` | 119 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\deadsweep.ps1` | 71 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\dedupe-helpers.ps1` | 132 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\dupes.ps1` | 85 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\dupes-all.txt` | 360 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\helperbodies.ps1` | 71 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\LEDGER.md` | 370 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\longmethods.ps1` | 65 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\REPORT.md` | 132 | Out of scope (prior audit scaffolding) | not assigned |
| `.optimization\verbosity.ps1` | 50 | Out of scope (prior audit scaffolding) | not assigned |
| `build\build.ps1` | 316 | Read | Lead auditor |
| `CHANGELOG.txt` | 2570 | Read | Lead auditor |
| `CLAUDE.md` | 143 | Read | Lead auditor |
| `Directory.Build.props` | 13 | Read | Lead auditor |
| `docs\Scratchpad-Lite-Blueprint-v1.3-CSharp-Windows.md` | 1158 | Reference spec - read as claims |  not audited as code |
| `FONT_LICENSES.txt` | 10 | Read | Lead auditor |
| `fonts\Bungee\Bungee-Regular.ttf` | 0 | Binary - not read | Lead auditor |
| `fonts\Bungee\OFL.txt` | 93 | Licence text / user data - not code | Lead auditor |
| `fonts\Lobster\Lobster-Regular.ttf` | 0 | Binary - not read | Lead auditor |
| `fonts\Lobster\OFL.txt` | 93 | Licence text / user data - not code | Lead auditor |
| `fonts\Monoton-zipped.zip` | 0 | Binary - not read | Lead auditor |
| `fonts\PressStart2P\OFL.txt` | 93 | Licence text / user data - not code | Lead auditor |
| `fonts\PressStart2P\PressStart2P-Regular.ttf` | 0 | Binary - not read | Lead auditor |
| `fonts\PTSerif\OFL.txt` | 93 | Licence text / user data - not code | Lead auditor |
| `fonts\PTSerif\PT_Serif-Web-Bold.ttf` | 0 | Binary - not read | Lead auditor |
| `fonts\PTSerif\PT_Serif-Web-BoldItalic.ttf` | 0 | Binary - not read | Lead auditor |
| `fonts\PTSerif\PT_Serif-Web-Italic.ttf` | 0 | Binary - not read | Lead auditor |
| `fonts\PTSerif\PT_Serif-Web-Regular.ttf` | 0 | Binary - not read | Lead auditor |
| `fonts\README.txt` | 58 | Licence text / user data - not code | Lead auditor |
| `QA_CHECKLIST.md` | 337 | Read | Lead auditor |
| `README.md` | 195 | Read | Lead auditor |
| `redteam\tests\RT-01-zip-amplification.ps1` | 174 | Read | Lead auditor |
| `RELEASE_ACCEPTANCE.md` | 322 | Read | Lead auditor |
| `ScratchpadLite.slnx` | 10 | Read | Lead auditor |
| `src\ScratchpadLite.App\app.manifest` | 29 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\App.xaml` | 16 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\App.xaml.cs` | 275 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Bridge\FlowBuilder.cs` | 684 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Bridge\FlowWalker.cs` | 676 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Bridge\SpProps.cs` | 282 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Editor\CharacterPalette.cs` | 177 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\EditorView.xaml` | 133 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\EditorView.xaml.cs` | 555 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\FindEngine.cs` | 577 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\FormatCommands.cs` | 952 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\FormatPainter.cs` | 146 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\FormatState.cs` | 57 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\FormattingMarks.cs` | 535 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\ImageSupport.cs` | 562 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\LinkSupport.cs` | 444 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\ListCommands.cs` | 663 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\PasteFilter.cs` | 111 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\SpellSupport.cs` | 477 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Editor\TableCommands.cs` | 1062 | Read | Inspector B6 (editor) - RUNNING |
| `src\ScratchpadLite.App\Fonts\FontRegistry.cs` | 757 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Formats\IFlowFormatHandler.cs` | 21 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Formats\RtfFormat.cs` | 210 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Resources\app.ico` | 0 | Binary - not read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Resources\default-styles.json` | 78 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Resources\font-folder-README.txt` | 58 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Resources\glyphlist.txt` | 4325 | Data table - not logic | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\ScratchpadLite.App.csproj` | 55 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\AutoSave.cs` | 304 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\DocumentIo.cs` | 202 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\DocumentSession.cs` | 138 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\FileOps.cs` | 247 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\Printing.cs` | 307 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\RecentFiles.cs` | 107 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\Recovery.cs` | 493 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\SessionFiles.cs` | 70 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\SingleInstance.cs` | 370 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\StartupTimer.cs` | 31 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\Services\TabManager.cs` | 237 | Read | Inspector B9 (services/bridge) - RUNNING |
| `src\ScratchpadLite.App\UI\Commands.cs` | 328 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\Controls\ColorPicker.xaml` | 122 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Controls\ColorPicker.xaml.cs` | 187 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Controls\FontPicker.xaml` | 90 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Controls\FontPicker.xaml.cs` | 264 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Controls\SizePicker.xaml` | 16 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Controls\SizePicker.xaml.cs` | 92 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Controls\StylePicker.xaml` | 24 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Controls\StylePicker.xaml.cs` | 84 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\About.xaml` | 43 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\About.xaml.cs` | 88 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\FindReplaceBar.xaml` | 133 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\FindReplaceBar.xaml.cs` | 172 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\FontReport.xaml` | 97 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\FontReport.xaml.cs` | 207 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\ImageProperties.xaml` | 102 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\ImageProperties.xaml.cs` | 148 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\InsertLink.xaml` | 58 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\InsertLink.xaml.cs` | 119 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\InsertTable.xaml` | 75 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\InsertTable.xaml.cs` | 83 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\PageSetupDialog.xaml` | 105 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\PageSetupDialog.xaml.cs` | 138 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\ParagraphDialog.xaml` | 133 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\ParagraphDialog.xaml.cs` | 255 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\Preferences.xaml` | 222 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\Preferences.xaml.cs` | 306 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\RecoveryDialog.xaml` | 69 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\RecoveryDialog.xaml.cs` | 167 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\SaveWarning.xaml` | 55 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\SaveWarning.xaml.cs` | 68 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\SpecialChars.xaml` | 94 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\SpecialChars.xaml.cs` | 183 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\UnsavedChanges.xaml` | 54 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\Dialogs\UnsavedChanges.xaml.cs` | 55 | Read | Inspector B8 (dialogs/controls) |
| `src\ScratchpadLite.App\UI\MainWindow.Embedding.cs` | 137 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\MainWindow.Files.cs` | 777 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\MainWindow.Session.cs` | 644 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\MainWindow.Tools.cs` | 517 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\MainWindow.xaml` | 279 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\MainWindow.xaml.cs` | 1334 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\StatusBar.xaml` | 52 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\StatusBar.xaml.cs` | 138 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\TabStrip.xaml` | 39 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\TabStrip.xaml.cs` | 250 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\Themes\Dark.xaml` | 33 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\Themes\DarkTitleBar.cs` | 59 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\Themes\Light.xaml` | 34 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\Themes\Shared.xaml` | 111 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\Themes\ThemeManager.cs` | 164 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\Toolbars.xaml` | 96 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.App\UI\Toolbars.xaml.cs` | 353 | Read | Inspector B7 (window/UI) - RUNNING |
| `src\ScratchpadLite.Core\Fonts\EotDecoder.cs` | 219 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\FontCache.cs` | 158 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\FontEmbedding.cs` | 416 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\FontFileKind.cs` | 223 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\FontIndex.cs` | 258 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\FontInspector.cs` | 414 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\FontLicenses.cs` | 295 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\FontPreparer.cs` | 728 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\FontScanner.cs` | 120 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\MacFontExtractor.cs` | 358 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\Sfnt.cs` | 439 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\SfntTables.cs` | 588 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\Substitutions.cs` | 133 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\Type1\AdobeEncodings.cs` | 88 | Read | Inspector B5 (Type 1 converter) |
| `src\ScratchpadLite.Core\Fonts\Type1\AfmPfmReader.cs` | 377 | Read | Inspector B5 (Type 1 converter) |
| `src\ScratchpadLite.Core\Fonts\Type1\CffWriter.cs` | 506 | Read | Inspector B5 (Type 1 converter) |
| `src\ScratchpadLite.Core\Fonts\Type1\CharStringConverter.cs` | 597 | Read | Inspector B5 (Type 1 converter) |
| `src\ScratchpadLite.Core\Fonts\Type1\GlyphList.cs` | 210 | Read | Inspector B5 (Type 1 converter) |
| `src\ScratchpadLite.Core\Fonts\Type1\Type1Converter.cs` | 286 | Read | Inspector B5 (Type 1 converter) |
| `src\ScratchpadLite.Core\Fonts\Type1\Type1Parser.cs` | 826 | Read | Inspector B5 (Type 1 converter) |
| `src\ScratchpadLite.Core\Fonts\Type1\Type2Writer.cs` | 185 | Read | Inspector B5 (Type 1 converter) |
| `src\ScratchpadLite.Core\Fonts\Type42Extractor.cs` | 211 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\Woff2Decoder.cs` | 870 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\Woff2Reader.cs` | 158 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\WoffDecoder.cs` | 137 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Fonts\ZipFontSource.cs` | 182 | Read | Inspector B4 (font pipeline) |
| `src\ScratchpadLite.Core\Formats\Docx\DocxFontEmbedder.cs` | 68 | Read | Inspector B2 (DOCX) |
| `src\ScratchpadLite.Core\Formats\Docx\DocxFormat.cs` | 49 | Read | Inspector B2 (DOCX) |
| `src\ScratchpadLite.Core\Formats\Docx\DocxReader.cs` | 710 | Read | Inspector B2 (DOCX) |
| `src\ScratchpadLite.Core\Formats\Docx\DocxWriter.cs` | 1242 | Read | Inspector B2 (DOCX) |
| `src\ScratchpadLite.Core\Formats\Docx\NumberingMap.cs` | 183 | Read | Inspector B2 (DOCX) |
| `src\ScratchpadLite.Core\Formats\Docx\StyleResolver.cs` | 454 | Read | Inspector B2 (DOCX) |
| `src\ScratchpadLite.Core\Formats\FormatRegistry.cs` | 287 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Formats\IFormatHandler.cs` | 88 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Formats\IrFeatures.cs` | 124 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Formats\Limits.cs` | 137 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Formats\Markdown\MarkdownFormat.cs` | 116 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\Markdown\MarkdownReader.cs` | 446 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\Markdown\MarkdownWriter.cs` | 580 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\Odt\OdtFormat.cs` | 45 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\Odt\OdtReader.cs` | 681 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\Odt\OdtStyleMap.cs` | 336 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\Odt\OdtWriter.cs` | 933 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\Odt\OdtXml.cs` | 134 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\Odt\StyleTable.cs` | 582 | Read | Inspector B3 (ODT/Markdown) |
| `src\ScratchpadLite.Core\Formats\PageFacts.cs` | 92 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Formats\TxtFormat.cs` | 341 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Model\Ir.cs` | 113 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Model\IrComparer.cs` | 161 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Model\IrJson.cs` | 97 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Model\IrNormalizer.cs` | 508 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Model\StyleSheet.cs` | 211 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Model\Units.cs` | 29 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Platform\AppPaths.cs` | 125 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Platform\CommandLine.cs` | 74 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Platform\Log.cs` | 101 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\Platform\Settings.cs` | 174 | Read | Inspector B1 (Core model/platform) |
| `src\ScratchpadLite.Core\ScratchpadLite.Core.csproj` | 62 | Read | Lead auditor |
| `tests\Fixtures\Docs\embedded-font-test.docx` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Docs\embedded-font-test.odt` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Docs\README.txt` | 17 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\01dcbad1bac635f9c9cd.woff2` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\0b075f0dec46d204108d.woff2` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\1cc85c6af6b4d69204e7.woff2` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\473fc83d633440635011.woff2` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\AdobeClean-Bold.eot` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\AdobeClean-Light.eot` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\AdobeClean-Regular.eot` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\GoNotoKurrent.woff2` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\intervariable.woff2` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\mi_2024_05.woff2` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\NimbusMonoPS-Regular.afm` | 877 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\NimbusMonoPS-Regular.pfa` | 559 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\NimbusRoman-Bold.afm` | 4750 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\NimbusRoman-Bold.pfa` | 567 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\NimbusRoman-Regular.afm` | 4726 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\NimbusRoman-Regular.pfa` | 515 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\NimbusSans-Regular.afm` | 4719 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\NimbusSans-Regular.pfa` | 454 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\photon-entypo.eot` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\README.txt` | 56 | Fixture data - not logic | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\SY______.PFB` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\SY______.PFM` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\ZX______.PFB` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\zx______.pfm` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\ZY______.PFB` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\Fixtures\Fonts\zy______.pfm` | 0 | Binary - not read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\AppHost.cs` | 164 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\AssemblyInfo.cs` | 8 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\AutoSaveTests.cs` | 423 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\BridgeRoundTripTests.cs` | 392 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\CommandsTests.cs` | 71 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\ConvertedFontTests.cs` | 212 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\EditedContentRoundTripTests.cs` | 451 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\EmbeddedFontTests.cs` | 182 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\FileOpsTests.cs` | 203 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\FindEngineTests.cs` | 608 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\FontObfuscationTests.cs` | 92 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\FontRegistryTests.cs` | 361 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\FormatCommandsTests.cs` | 602 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\ImageAndLinkTests.cs` | 467 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\ListAndTableTests.cs` | 720 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\MainWindowTests.cs` | 275 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\PhaseEightDialogTests.cs` | 401 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\PhaseNineTests.cs` | 710 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\PrintingTests.cs` | 434 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\RecoveryTests.cs` | 502 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\ReleaseAuditTests.cs` | 254 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\RtfTests.cs` | 582 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\ScratchpadLite.App.Tests.csproj` | 32 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\ShellTests.cs` | 78 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\SingleInstanceTests.cs` | 170 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\SpellCheckTests.cs` | 375 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\TabTests.cs` | 638 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\ThemeTests.cs` | 93 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.App.Tests\VariableFontTests.cs` | 111 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\AssemblyInfo.cs` | 12 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\DocxEmbeddingTests.cs` | 367 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\DocxTests.cs` | 630 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\EotDecoderTests.cs` | 122 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\FontDecoderTests.cs` | 369 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\FontEmbeddingSaveTests.cs` | 294 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\FontEmbeddingTests.cs` | 273 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\FontFixtures.cs` | 199 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\FontPipelineTests.cs` | 847 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\FormatTests.cs` | 377 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\IrJsonTests.cs` | 203 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\MacAndType42Tests.cs` | 280 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\MarkdownTests.cs` | 793 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\OdtEmbeddingTests.cs` | 262 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\OdtTests.cs` | 687 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\PlatformTests.cs` | 173 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\SampleFilesTests.cs` | 148 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\ScratchpadLite.Core.Tests.csproj` | 33 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\StyleSheetTests.cs` | 203 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\TestPlan.cs` | 69 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\ScratchpadLite.Core.Tests\Type1Tests.cs` | 419 | Read | Inspector B10 (test suite) - RUNNING |
| `tests\Shared\IrHelpers.cs` | 86 | Read | Inspector B10 (test suite) - RUNNING |
| `THIRD_PARTY_LICENSES.txt` | 163 | Read | Lead auditor |
| `USER_GUIDE.md` | 688 | Read | Lead auditor |

---


---

## Fix Log

Repairs made under **Auto-fix everything**, in severity order. Every entry records how the fix was
verified, not merely that it was made. Originals of every file touched are in `audit/backup/`,
at their original paths.

**Suite:** 987 passing at the baseline (456 Core + 531 App), **1,075 passing** now
(513 + 562). Eighty-eight tests added, five existing ones strengthened; none removed; no test
weakened.

**Progress:** **all 46 High findings are closed**, along with 9 of 11 Critical and 30 Medium, and one Medium closed as not a defect.
The two remaining Criticals are Deferred with reasons, not overlooked. One further defect was found
while fixing `IA-035`, and one finding — `IA-057` — turned out to be wrong and was corrected by
measurement; both are recorded below. **151 findings remain open.** Two of those are the Critical
findings held back — `IA-009`, where the safe half landed and the lock-ordering review did not, and
`IA-011` — and the other 149 are Medium, Low, Info or Optimization. The version is now 1.12 and
`CHANGELOG.txt` carries the entry.

Twenty-one of the fixes were proved by removing them again and watching a test fail: `IA-001`,
`IA-003` (twice — once by harness, then by the hand-written tests of `IA-056`), `IA-007`, `IA-020`
(two tests), `IA-022`, `IA-030`, `IA-033`, `IA-034`, `IA-038`, `IA-126`, `IA-127`, `IA-147` and
`IA-145`, `IA-160` (two tests), `IA-141`, `IA-163` and `IA-164`. That is the only way to know a
regression test has teeth — and two of mine did not, the first time they were written. Both are
described under "Two tests I had to throw away".

`IA-055` was checked against the filesystem rather than by a test, and `IA-057` was settled by
measurement, which showed the finding itself to be mistaken.

### Critical

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-001 | `CharStringConverter`: the seac depth is threaded through the static `Convert` so the guard tests a counter the recursion actually increments. The `State` primary constructor seeds it; `_seacDepth` became `int` | **Executed.** The harness that produced `exit -1073741571` with 1,072 repeated frames now prints `RETURNED NORMALLY`, exit 0 | **Verified** |
| IA-002 | `Limits.MaxBlockDepth = 100` plus `Limits.CheckDepth`, called in `DocumentIo.ReadAsync` at the point a file becomes IR. New `DocumentTooDeepException`, mapped by `Explain` to a message naming the limit | **3 new tests**, including one that walks 20,000 levels — five times the deepest death measured — to prove the checker itself survives what it catches. It is iterative for that reason | **Verified** |
| IA-003 | `OdtReader`: `Descendants(table-row)` → a new `DirectRows` helper taking direct children plus `table-header-rows` | **Executed.** 24 levels was 91,104 ms / 16,777,215 rows / 8,388,608 copies; now **0 ms / 24 rows / 1 copy**, which is the correct answer | **Verified** |
| IA-004 | `LoadPendingAsync` tests `_busy` *before* clearing `PendingPath`. Safe because both run on the UI thread with no await between the test and `ReadIntoAsync` claiming the flag | Suite green. **Not staged** — reproducing it needs a ten-second font-index wait and a click inside it | **Fixed** |
| IA-005 | The commit region in `ReadIntoAsync` is wrapped in an inner try that restores all nine session fields *and* the editor's FlowDocument, then rethrows so the existing handlers still report | Suite green. **Not staged** — needs a throw from inside the document build | **Fixed** |
| IA-006 | `ParagraphStyle.Checked()` clamps `SizePt`, `LineSpacing`, the three spacing values and `OutlineLevel`; applied in `StyleSheet`'s private constructor, which every load path funnels through. `MinSizePt`/`MaxSizePt` moved to `StyleSheet` and `FormatCommands` now references them rather than keeping a second copy | Suite green. Non-finite values are handled explicitly because `Math.Clamp` hands NaN straight back | **Fixed** |
| IA-007 | `FormattingMarks.Refresh` repaints only when a cheap signature (content version, scroll offsets, extent, viewport, font size) has changed. `NoteContentChanged` wired to `TextChanged`, because typing inside a line moves a pilcrow without moving anything measurable | **Test with proven teeth.** 200 repaint requests without the guard, **0** with it; a second assertion proves the marks still follow the text. The first version of this test passed either way and was rewritten — see the note below | **Verified** |
| IA-008 | `Swap` captures the temp file's length and write time before the attempt and calls a new `Landed` to verify the destination; an unverifiable destination throws rather than returning | **New test** covering all four branches of the decision the fix turns on | **Verified** |
| IA-009 | `StartWork` cancels the previous pass through `Interlocked.Exchange` instead of assigning over it. `FontIndex.Entries` returns a snapshot rather than a live view over `_byPath.Values` | Suite green | **Fixed (partial)** — see Deferred |
| IA-010 | **7 new tests** for `CheckZip` and `CheckEntryName`: ordinary archive, entry count, compression ratio, three traversal names, two ordinary names | The tests are the fix | **Verified** |
| IA-011 | — | — | **Deferred** |

### High

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-012 | `Limits.MaxImageBytes` (64 MB) and a new `Limits.ReadAtMost`, used by both readers in place of `MemoryStream` + `CopyTo` + `ToArray` | Suite green. **The cap is a product decision** — 64 MB is far above any picture a word processor should embed, but say if you want it lower | **Fixed** |
| IA-013 | Superseded by the `IPackagedFormat` row below, which is the structural change this row said was not done. Left here so the High table still names every High finding | — | **Fixed (see below)** |
| IA-014 | `CheckZip` now runs on the `.docx` package before `WordprocessingDocument.Open`, with the stream position restored. The dead `if (stream.CanSeek)` font check replaced by `ReadAtMost`, which counts real bytes | Suite green | **Fixed** |
| IA-015 | `ReadAtMost` bounds on bytes that actually arrive rather than on the declared length, so the guard no longer depends on .NET 10 happening to truncate a forged entry | Suite green | **Fixed** |
| IA-016 | `FlowBuilder.Usable` clamps a run's point size to the same bounds the style sheet uses, at all three sites | Suite green | **Fixed** |
| IA-017 | The reader now records `utf-8-bom` so a file keeps the BOM it arrived with — the old branch was unreachable because `Encoding.UTF8.WebName` is `utf-8` either way. `WriteOptions.TxtWriteBom` carries the setting for a document with no encoding of its own | Suite green | **Fixed** |
| IA-041 | `MaxOpenFileBytes` threaded into `DocumentIo.ReadAsync`, clamped to the hard cap. Defaults to 200 MB, which is the hard cap, so nothing changes until a user sets it | Suite green | **Fixed** |
| IA-042 | The menu reads `_settings.RecentFilesCount` instead of a literal 10; `Keep` documented as the on-disk count and why it is deliberately higher | Suite green | **Fixed** |
| IA-043 | `SilencedWarnings` seeded from `Settings.SuppressSaveWarning` in the constructor and written back at exit — the setting existed for this and had one reference in the repository, its own declaration | Suite green | **Fixed** |
| IA-044 | `FileFormatException` added to `FlowBuilder`'s image catch filter | Suite green | **Fixed** |
| IA-047 | `FlowBuilder` treats a recorded column width of `<= 0` as `GridLength.Auto` | Suite green. Note the round-trip test **cannot** catch this one — walking the collapsed table produces 0 again | **Fixed** |
| IA-048 | The path `ConfirmLossyFormat` derives is compared against what the user chose; a derived path that already exists now prompts through a new `ConfirmReplacing`. Save As is untouched, so no double prompt | Suite green | **Fixed** |
| IA-212 | `redteam` and `audit` added to `$excludedDirs`, with a comment saying why the list needs maintaining | — | **Fixed** |

#### Second batch

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-018 | `EmbeddedStream` returns null and logs instead of throwing, so a missing resource falls back to the built-in Normal style rather than killing a static initializer at startup | Suite green | **Fixed** |
| IA-021 / IA-040 | `Limits.MaxTableSpan` (1,000). Spans clamped where they enter WPF in `FlowBuilder` **and** again in `Grid.Of`, whose two nested loops allocate a square per claimed cell | Suite green | **Fixed** |
| IA-026 / IA-027 | `callothersubr`'s declared argument count clamped to the 24-operand Type 1 stack limit — which the file named in a comment and did not enforce — and the quadratic `Insert(0, …)` per argument replaced by one `Reverse` | Suite green | **Fixed** |
| IA-029 | Both unchecked `ushort` casts in `CffWriter` now refuse rather than wrap. Wrapping produced a structurally valid CFF describing the wrong font, with no exception anywhere | Suite green | **Fixed** |
| IA-030 | `AddReal` looks ahead for the exponent's sign and emits `0xC` (E-) instead of `0xB` followed by `0xC`. **8 new tests**, the first `CffWriter` has ever had | **3 of 8 fail without the fix** ("expected 1 exponent marker, actual 2") | **Verified** |
| IA-032 | The `.afm`/`.pfm` sidecar is checked against `MaxFontFileBytes`, like the font it sits beside; an oversized one is skipped rather than failing the font | Suite green | **Fixed** |
| IA-034 | `Round` keeps `NaN` instead of turning it into 0, the dialog renders it as an empty box, and `ApplyParagraph` treats NaN as "not asked for". **2 new tests** | **Fails without the fix.** This is the finding the two inspectors disagreed about | **Verified** |
| IA-035 / IA-036 | `LiteralMatchesIn` asks `CompareInfo` for the match's own length instead of assuming the needle's, and advances past an accepted match instead of by one character. **4 new tests** | **Fails without the fix.** See the note below — fixing this exposed a second, separate bug | **Verified** |
| IA-037 | `ImageSupport.MaxImagePixels` (120 MP), read off the header with `DelayCreation` before a pixel is decoded. A byte cap is not a decompression cap | Suite green | **Fixed** |
| IA-039 | Paste as Plain Text splits on line breaks and inserts a paragraph each, instead of putting literal CR/LF into one run | Suite green. **No test** — staging it needs the real clipboard, which is machine state, and `CLAUDE.md` forbids a test asserting on the machine it runs on | **Fixed** |
| IA-045 | The fallback moved out from behind `PlatformNotSupportedException`, which Windows never raises, onto `ERROR_NOT_SUPPORTED` / `ERROR_INVALID_FUNCTION`. Deliberately narrow: the fallback is a delete-then-move and is not atomic, so a merely locked destination must not reach it | Build green. **Honest gap:** no FAT32 volume could be mounted to confirm the fallback then succeeds | **Fixed** |
| IA-046 | `Listen` backs off (250 ms × attempts) and gives up after five consecutive failures. A second copy that cannot own the pipe does not need to listen at all | Suite green | **Fixed** |
| IA-049 | `OnUserPreferenceChanged` marshals through the dispatcher, as `FontRegistry.OnUi` and `SingleInstance` already do | Suite green. Was **Likely**, not Confirmed, and remains unreproduced — the fix is the consistency the rest of the codebase has | **Fixed** |
| IA-050 | `_busy` claimed before the dialogs and held for the whole operation, via a thin `SaveAsync` wrapper around a renamed `SaveCoreAsync`, so every early return releases it | Suite green | **Fixed** |
| IA-129 | `WriteDefaultIfMissing` writes to a temp, flushes to disk, then moves — and deletes the temp on failure. A crash mid-copy used to leave a truncated `styles.json` that would never parse and, by this method's own contract, never be rewritten | Suite green | **Fixed** |

#### Third batch

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-019 | New `IStyledFormat` interface; `DocumentIo` assigns `Styles` through it at both sites instead of testing `handler is DocxFormat` by name, so ODT and Markdown now get the user's style sheet | Suite green. The interface makes forgetting a handler a compile-time matter rather than something to remember | **Fixed** |
| IA-020 | A fenced code block is written from the raw inline text, not the inline-escaped `body`, and the fence is lengthened past any run of backticks inside it so the content cannot close its own block. **2 new tests**, one saving three times over | **Fails without the fix** — the actual output showed `\\\`\\\`\\\`` where the code should be | **Verified** |
| IA-022 | `OdtStyleMap.MasterStyles()` emits the `office:master-styles` / `style:master-page` that refers to the page layout. Without it the geometry was written and orphaned, so every reader but this one used its own default | **Fails without the fix.** The test asserts the ODF structure, not a round trip — this finding is precisely the round-trip trap | **Verified** |
| IA-023 | `PruneMissing` now runs before `MarkDuplicates`. Marking first compared fonts against entries for files already deleted, so removing one copy hid the survivor for two launches | Suite green | **Fixed** |
| IA-024 | The Mac container accumulates a running total against `MaxDecodedFontBytes`. The per-resource cap bounded nothing: any number of resources could each sit under it, and two references could point at the same bytes | Suite green | **Fixed** |
| IA-028 | The Type 1 conversion budgets its *output*. The 50 MB cap bounds the input; a charstring can draw far more than it costs to describe | Suite green | **Fixed** |
| IA-031 | `ReadNumbers` treats a requested count as a requirement, returning null when it found fewer, so `FontBBox` and `FontMatrix` fall back to the defaults they already carry instead of being indexed past their end. `-1` still means "as many as there are" | Suite green | **Fixed** |
| IA-033 | `ParagraphsIn` walks the selection's own text pointers and is bounded by comparing against its end pointer. Returns a list rather than enumerating lazily, because every caller mutates what it is handed. **2 new tests** | **The list test fails without the fix** (3 expected, 1 actual). The overrun half does not — see below | **Verified (in part)** |

#### Fourth batch

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-038 | `CellsCrossing` uses one rule for both directions — the new row lands inside a cell's extent when the cell starts above the insertion point and reaches it — and the new row's cell count subtracts `ColumnSpan`, not one per spanning cell. **1 new test** | **Fails without the fix:** the span stays at `1x2` and the new row gets three cells, leaving the table inconsistent | **Verified** |
| IA-051 | The charstring test now checks what its comment promises: the first byte must be a Type 1 number or a real operator. `0`, `2`, `15`–`20` and `23`–`29` are unassigned, so a charstring starting with one did not decrypt | Suite green. It asserted `code.Length > 0`, which any non-empty array satisfies — including one decrypted with the wrong key | **Fixed** |
| IA-053 | `ADeclarationPointingOutOfThePackageIsRefused` compares the returned bytes against the exact generated font. Its two old assertions were both satisfied by a traversal that really did read `arial.ttf` | Suite green. Machine-independent: `Font()` comes from a fixed seed, so it asserts nothing about this PC | **Fixed** |
| IA-054 | A module initializer per test project pins the culture to invariant, so the suite is deterministic on a comma-decimal or Turkish machine. Plus **3 new tests** that exercise `de-DE`, `fr-FR` and `tr-TR` deliberately, since pinning means the suite can no longer stumble on culture by accident | All three cultures pass, so the ODT measurement path is genuinely culture-safe. `IrNormalizer.Describe` still has two culture-sensitive places — IA-073, open | **Fixed** |
| IA-055 | `AppPaths.OverrideForTests` plus the same module initializer redirects `DataDir` and `FontDir` to a temp folder; `Initialize()` will not clobber it afterwards, since several tests call it themselves | **Checked by inspection of the filesystem:** the real `fonts/` has no test files and `%TEMP%\scratchpad-lite-tests-<pid>` is created and used | **Verified** |
| IA-057 | `CLAUDE.md` corrected — but not in the direction the finding said. See below | **Measured** | **Fixed (finding corrected)** |

#### Fifth batch — the last of the High findings

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-013 | New `IPackagedFormat` marker. `DocumentIo` runs `Limits.CheckZip` for any handler that declares it, before calling `Read`, so a reader **inherits** Section 7.5's archive guards instead of having to call them. The DOCX reader keeps its own call for callers that reach it directly, which the tests do | Suite green | **Fixed** |
| IA-025 | The per-file timeout token is threaded into `PrepareBytes` and `PrepareMacContainer`, and `Type1Converter` checks it once per glyph. The source was created for every file and then handed only to the zip path, so for every other decoder the documented ten seconds did not exist | Suite green. The converter's own unbounded loops (IA-026, IA-028) are separately bounded, so this is a backstop rather than the only limit | **Fixed** |
| IA-052 | The three "refused rather than crashing" tests now assert the exception is one the open path can *explain* — `InvalidDataException`, `FileFormatException`, `FileTooLargeException`, `XmlException` — not merely that something was thrown | Suite green. `ThrowsAny<Exception>` is satisfied by a `NullReferenceException`, so a test promising a refusal passed when the reader crashed | **Fixed** |
| IA-056 | **4 new hand-written ODT tests.** The package is built by hand, so the expected answer comes from the ODF specification rather than from this program's writer | **3 of 4 fail without the IA-003 fix** — "collection contained 4 items", "8 items", "12 items", which is the row duplication itself. A round trip never could, because the writer does not produce the shape that triggers it | **Verified** |

**Every High finding is now closed.** Along with 9 of 11 Critical (two Deferred, with reasons) and
four Medium.

### Medium

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-126 | `TxtFormat.Read` splits on CRLF, LF and a lone CR only. `ReplaceLineEndings` also replaces the form feed, NEL, LINE SEPARATOR and PARAGRAPH SEPARATOR — those became paragraph breaks and were written back as CRLF, so the character was gone. A form feed is the conventional page separator in plain text. **5 new tests** | **4 of 5 fail without the fix** ("collection contained 2 items") | **Verified** |
| IA-127 | A UTF-16 `.txt` is written back as UTF-16. It was read correctly, had its encoding recorded, and was then saved as UTF-8 regardless. Windows-1252 is deliberately *not* preserved — that read was a guess, and writing it back would drop characters the user has since typed. **2 new tests** | **Fails without the fix:** "the file lost its UTF-16 byte order mark" | **Verified** |
| IA-128 | `TxtFormat.Read` pre-sizes its buffer from the stream length instead of growing by doubling, and refuses a file over 2 GB rather than casting its length to a negative `int`. Callers inside the app pass `Limits.CheckFileSize` first, but this method is public and does not get to assume that. The deeper cost — the string plus per-paragraph substrings — is inherent to reading a document into memory and is not addressed | Suite green | **Fixed (in part)** |
| IA-129 | `WriteDefaultIfMissing` writes to a temp, flushes, then moves (recorded earlier) | Suite green | **Fixed** |
| IA-132 | Two halves. Appending uses a `FileStream` with `FileShare.ReadWrite`, so a second running copy can write to the same daily log instead of taking a sharing violation that the caller's catch swallows — the line was simply lost, in silence, and five `--measure-startup` launches are exactly that case. And `Prune` now bounds the folder by count (30 files) as well as by age: seven days was the only limit, so one busy afternoon of rolling at a megabyte each left dozens of files all inside the cutoff | Suite green | **Fixed** |
| IA-137 | Help ▸ About shows the `About` window, which existed complete — XAML, code-behind and all — and was never constructed by anything. Not a close call between two designs: the window shows everything the `MessageBox` did plus the program folder and the reason portable mode is off, its text can be selected and copied, which is the point of showing someone a path they may need to quote, and it is themed. The message box also duplicated the version lookup the window already had | Suite green | **Fixed** |
| IA-156 | The status bar's line number counts paragraphs in document order through lists and table cells. It walked `Document.Blocks`, which holds top-level blocks only, so a paragraph inside a `ListItem` or `TableCell` never matched, the loop ran to the end, and the number shown was the total block count plus one. Every paragraph of a list also counted as the one `List` block holding it. **1 new test** | Suite green. The walk is lazy so it stops at the caret, and its recursion is bounded by the `MaxBlockDepth` the read path now enforces | **Fixed** |
| IA-130 | The three crash handlers move to step 0, before the mutex claim and before `AppPaths.Initialize` — which is the most likely thing in startup to throw, since it probes the program folder for writability and creates subfolders. A read-only folder produced a raw .NET crash with no log line and no message | Suite green. Logging may have no folder yet if `AppPaths` itself failed, which is stated in the comment rather than pretended away | **Fixed** |
| IA-134 | `Settings.Save` flushes to disk before the swap and deletes its temp on failure. Its doc comment says "atomically" and `File.WriteAllText` does not get there: a power loss just after the move could leave a zero-length `settings.json`, which is worse than the file it replaced | Suite green | **Fixed** |
| IA-135 | `_pruned` is set *before* pruning, and each delete is guarded individually. One old log file that could not be deleted left the flag false and skipped the write — both are inside the same `try` — so every later call retried the same failure and lost its line too. **One undeletable file switched off all logging permanently**, which is what the crash handlers write to | Suite green | **Fixed** |
| IA-139 | Two halves. Tabloid added to `Printing.Papers`, so a Tabloid document is laid out and printed at its real size instead of falling back to Letter; and the Page Setup dialog keeps a paper the app *knows* but does not list, rather than silently selecting Letter and writing it back on OK. **2 new tests** | Suite green | **Fixed** |
| IA-141 | `SizePicker`'s Escape restores the size it was showing instead of blanking the box — which is what the comment above it already claimed. `FontPicker`'s Escape has always done this. A null is restored as a blank, because a selection spanning several sizes is a real answer. **2 new tests** | **Fails without the fix:** "Expected 12, Actual empty" | **Verified** |
| IA-142 | `FontPicker` clears the collection view's filter when the drop-down opens. The filter was set while typing and never cleared, so after narrowing to "cour" and picking something, the next open still showed only fonts matching "cour" — which reads as most of the fonts having vanished, with nothing explaining it. Cleared on open, so however it was dismissed the list starts whole | Suite green | **Fixed** |
| IA-143 | Pressing Restore with nothing ticked explains itself and leaves the dialog open, instead of closing it and restoring nothing in silence | Suite green | **Fixed** |
| IA-161 | `FontLicenses.ReadInfo` checks the file against `MaxFontFileBytes` before reading it whole. This is a build-time errand over the user's own `fonts/` folder, so the files are not hostile — but a large file dropped there by accident took the build down with an `OutOfMemoryException` nothing catches, and that folder is precisely where a user puts files without this program's say-so. The existing catch already lists `FileTooLargeException`, so an oversized font becomes a report row | Suite green | **Fixed** |
| IA-164 | `SfntTables.Build` validates the glyph count against 65,535 and `UnitsPerEm` against the specification's 16–16384, and `usWeightClass` is clamped to 1–1000 rather than cast. Build is the only way in and every write site below trusts what it is given. **11 new tests** | **Fails without the check.** Includes the 65,535 boundary, since refusing a legal value for being one too many is the mistake `IA-174` was about in the zip reader | **Verified** |
| IA-165 | `FontInspector.MapsCharacter` widens before adding. `offset` is a `uint` from the font, so `offset + 4` wrapped near `uint.MaxValue`, the check passed, and `(int)offset` went negative — the bounds check admitted exactly the value it existed to stop | Suite green | **Fixed** |
| IA-140 | Page Setup checks each pair of margins against the paper that is actually selected, orientation included, and refuses margins that leave under an inch to write in. The four-inch cap is per margin and said nothing about the pair: A5 is 5.83 inches across, so four left and four right passed every check and produced a document with no width. **3 new tests** | Suite green, including one that accepts six inches on Letter and refuses it on A5 — so the check reads the paper rather than a fixed number | **Verified** |
| IA-147 | `LinkSupport.ForConfirmation` keeps both ends of a long address with a count of what sits between them, replacing a cut at 200 characters from the front. **3 new tests** | **2 of 3 fail without the fix**, one of them on "payload.exe" not being found — which is the attack | **Verified** |
| IA-157 | A whole-search budget of 5 s across the paragraph loop, alongside the existing 2 s per match. The per-match timeout bounds one paragraph, not the search: a document of ten thousand paragraphs gave a pathological pattern ten thousand separate two-second budgets — five and a half hours on the UI thread, with Section 6.10's rule nominally satisfied throughout. The clock is only read when a regex is in use | Suite green | **Fixed** |
| IA-163 | `TryRead` gets the guard `Remove` always had, extracted into `IsAPlainName` and extended to reject a rooted path. **4 new tests** | **Fails without the guard, and not merely in principle:** one of the four cases returned a non-null result, so an arbitrary file really was being read because `index.json` asked | **Verified** |
| IA-174 | An entry of exactly `MaxFontFileBytes` is accepted. The old check threw the moment the budget reached zero, so a legal font sitting exactly on the limit was rejected for being one byte too large. Overflow is now decided by asking for one more byte after the budget is spent | Suite green | **Fixed** |
| IA-175 | The `MemoryStream` capacity hint is clamped to 256 KB instead of `min(entry.Length, 50 MB)`. `entry.Length` is the number the comment two lines below says must not be trusted, so an entry declaring 50 MB took a 50 MB allocation up front and then delivered a hundred bytes | Suite green | **Fixed** |
| IA-159 | A contour declaring zero points is refused. `total` stayed 0, so `total - 1` was −1 and the cast made the end point 65535 — a glyph declaring 65,536 points while the flag stream carried none | Suite green | **Fixed** |
| IA-160 | `ForSave` matches family names case-insensitively, as the `Left` filter three lines below it already did. **2 new tests** | **Both fail without the fix** — the first with "collection was empty" (the font did not travel), the second showing both copies embedded. See the note below on why no existing test could have caught it | **Verified** |
| IA-151 | The false claim is gone and the limitation is written down. `Done()` read the already-final width and height and assigned them back inside a change block — assigning a property the value it already holds records nothing, and the remark's own first sentence explains why nothing could be recorded anyway. It now marks the document dirty, which the drag otherwise would not, and `USER_GUIDE.md` carries the limitation as item 9 | Suite green | **Fixed (claim); feature Deferred)** |
| IA-145 | `ToggleStrikethrough` applies run by run, each run keeping its own other decorations. It read the decorations once for the whole selection, and over a mixed one `GetPropertyValue` returns `UnsetValue` — cast to null and read as "no decorations" — so striking through a partly underlined selection wiped the underline off all of it. `RunsIn` and the pointer clipping already existed for Change Case. **1 new test** | **Fails without the fix:** "the underline was wiped off the underlined run" | **Verified** |
| IA-154 | **Nothing changed — the finding is wrong.** See below | — | **Not a defect** |
| IA-152 | `ImageSupport.Remove()` is called when a tab closes and when the active tab changes. It was called from exactly one place — deleting a picture with Delete or Backspace — so closing a tab with a picture selected left two static fields holding that picture, and the adorner holding the editor it was made for, keeping the closed document alive for the life of the process. In an application meant to be left open all day | Suite green | **Fixed** |
| IA-155 | The `.lex` header carries the LCID of the language the word was added in, from `editor.Language`, instead of the literal `#LID 1033`. Windows reads that header to decide which language a custom dictionary belongs to, so a word added while writing German was filed under English: it stayed underlined, and adding it again did nothing because it was already there under the wrong language. **8 new tests** | Suite green, with the real LCIDs asserted — 1031 German, 1036 French, 2057 en-GB, 3082 Spanish — and `zxx`, empty and unknown tags falling back to en-US | **Fixed** |
| IA-212 | `redteam` and `audit` excluded from the source zip (recorded earlier) | — | **Fixed** |

### IA-154 is not a defect, and an existing test said so first

The finding reads: *"Ctrl+K just after a link silently retargets that link instead of making a new
one."* The mechanism is real — `LinkAt` is deliberately lenient, treating a caret immediately beside
a link as inside it, so that Edit Link and Remove Link work right after one is made. The word that
does not survive checking is **silently**.

I had already changed `Insert` to use a stricter lookup when
`EditingALinkChangesItsTargetAndText` failed. Chasing that down:
`MainWindow.xaml.cs:1042` fills the Ctrl+K dialog from `LinkSupport.Current`, which uses the **same
lenient lookup**. So the dialog opens showing the existing link's address and text. The user is told
exactly which link they are about to change, and confirms it.

Worse, my change would have made `Insert` stricter than `Current` — the dialog showing the old
link's address while a brand-new link was created with it. That inconsistency would have been a
genuine defect, introduced to fix one that was not there.

Reverted, with the reasoning left in the source so the next reader does not repeat it. The
`StrictlyInside` helper I had added went with it rather than staying as unused code. That is two
findings now disproved by checking — `IA-057` and this one — against 73 confirmed.

### A test helper that was kinder than production

`IA-160` could not have been caught by the suite as it stood, for two reasons at once.

Production builds a document's `FontsUsed` as a plain `HashSet<string>`, which is **case-sensitive**.
The helper every test in `FontEmbeddingSaveTests` uses to build that set —

```csharp
private static IReadOnlySet<string> Using(params string[] families) =>
    new HashSet<string>(families, StringComparer.OrdinalIgnoreCase);
```

— is **case-insensitive**. So every test handed `ForSave` a more forgiving input than the program
ever does, and the case-sensitive comparison inside it was never exercised. The new test builds the
set the way the readers really do.

The second reason is more ordinary: my first version of the duplicate test passed with the fix
removed, because the family check filtered the second spelling before the duplicate guard saw it.
Putting both spellings in the used set makes the duplicate guard the only thing that can prevent it,
and the test then fails properly — printing both embedded copies.

Worth recording because a helper that is more permissive than production is invisible: every test
using it looks like coverage and none of it reaches the code path that matters.

### An existing test that correctly stopped me

My first fix for `IA-139` preserved *any* unrecognised paper name, and
`APaperNameFromSomeoneElsesFileDoesNotBreakTheDialog` failed. Reading it, the test was right and the
fix was too broad: its comment says falling back to Letter is "the only honest thing a list of four
papers can do with a fifth", and for a name like "Executive" that is true — the app has no
dimensions for it, so keeping it would leave the document claiming a size that would be rendered as
Letter anyway.

Tabloid is a different case: the IR supports it and both readers produce it. So the fix now turns on
whether the app actually *knows* the paper, and both behaviours hold. Worth recording as the
counter-example to this report's general theme — here an existing test was load-bearing and caught a
real mistake of mine.

### IA-057 was wrong, and measuring settled it

The finding said `CLAUDE.md` documents twelve step-aside tests while the real number is twenty, and
treated that as a documentation error. It is not: the two figures measure different things, and the
documented twelve is **correct**.

Measured by moving the fixture folder aside and running the suite:

| | Core tests |
|---|---:|
| With font fixtures | **480** |
| Without them | **468** |

Exactly twelve. Those are `[Theory]` cases whose data source yields nothing, so they vanish from the
total — which is what the 444-vs-456 figure in `CLAUDE.md` was describing. The ~20 the inspector
counted are test methods that **run and return early**; they still report as passed and never move
the count, so no total can reveal them. Both groups get called "stepping aside" and they are not the
same thing.

`CLAUDE.md` now states both numbers, says which is which, refreshes the stale absolute counts, and
records the measurement date — plus a note not to "correct" the twelve without re-measuring. The
report entry for IA-057 stands as filed, with this correction attached, because a finding that
turned out to be wrong is worth keeping visible.

### Two tests I had to throw away

Worth recording, because both were the defect this report criticises in `IA-052` — a test that
passes whether or not the thing works — and both were written by the inspector who filed it.

**The formatting-marks test** (IA-007) counted layout passes on an idle window, the same thing the
original measurement counted. It passed with the fix removed. Replaced with one that tests the
decision rather than the symptom.

**The first `ParagraphsIn` tests** (IA-033) used `new RichTextBox()` and `SetAlignment`. Both wrong:
`AppHost`'s own documentation says `Selection.Select` does nothing on a detached `RichTextBox`, and
`SetAlignment` goes through WPF's `Selection.ApplyPropertyValue` and never reaches the code under
test. Rewritten against `AppHost.InFocusedEditor` and `SetSpacing`, which does.

The second half of IA-033 — "can run past the selection to the end of the document" — is fixed by
construction: the walk is now bounded by a pointer comparison rather than by looking out for a
particular paragraph. But **no arrangement was found that makes the old code overrun in a test**;
every one tried terminated for some other reason. The test that remains asserts the property and
would not have caught the original fault. Said plainly rather than left to look like coverage.

### A second bug found while fixing IA-035

`ReplaceAll` already worked backwards through its matches, so the audit's description of it was
incomplete. Working backwards is necessary and was not sufficient: a `TextRange` holds live
`TextPointer`s, and when two matches **touch** — "aa" in "aaaa" — the earlier range's `End` and the
later range's `Start` are the same position. Replacing the later match dragged the earlier range's
end along with it, so the earlier replacement covered both.

Measured: `"aaaa"` with "aa" → "b" produced **`"b"`** and reported 2.

`ReplaceAll` now captures offsets from the start of the document before editing anything and turns
each back into a pointer immediately before its own replacement. `"aaaa"` → `"bb"`, count 2. This
was not in the report as filed; it is recorded here because it was found by fixing IA-035 and is
part of the same change.

### Deferred, with the reason

| ID | Why it was held back |
|---|---|
| IA-009 (remainder) | Bringing `_index` inside `Gate` is the complete fix. `Gate` is taken at seventeen sites and the preparation thread holds work across I/O, so adding `_index` to it without reading every one of those paths risks trading a race for a deadlock — which is worse. What landed (cancelling the previous pass, and the snapshot) closes the reachable Font Report crash and the two-passes-at-once case; a narrower window remains where a cancelled thread is mid-mutation, because cancellation is cooperative and not instant. The remaining work is a lock-ordering review, not a code change I can make blind. |
| IA-011 | Moving the Type 1 charstring tests onto byte-array fixtures so they run on CI is the right fix and it is a test-suite restructuring, not an edit: it needs fixtures generated, the step-aside conditions re-derived per test, and `CLAUDE.md`'s "twelve" corrected to whatever remains. Guessing at it would produce tests that pass without checking anything — the defect `IA-051` and `IA-052` already describe. |

### A note on one of these fixes

The first regression test written for `IA-007` counted `LayoutUpdated` events on an idle window —
the same thing the original measurement counted. It **passed with the fix deliberately removed**,
so it was not testing anything. That is precisely the defect `IA-052` describes, written by the
inspector who filed it.

It was replaced with a test of the invariant the fix actually establishes: `Refresh` only requests
a repaint when something it can measure has moved. That version fails without the fix (200 requests
against an expected 0) and passes with it, and carries a second assertion that the marks still
repaint after the text changes, so the fix cannot be "turn the feature off". The counter it reads,
`RepaintRequests`, is exposed for the test in the same way `LastMarkCount` already was.

The lesson is worth keeping: a test that reproduces the *symptom* is only useful if the symptom
reproduces in the test environment. Testing the *decision* is more reliable and usually cheaper.


---

## Fix Log — second pass

The first pass closed every High finding, 9 of 11 Critical and 30 Medium, and stopped there with
151 open. This pass worked through the rest in the order the batches were written: build and
packaging, Core, ODT and Markdown, the font pipeline, Type 1, then the window.

**Suite:** 1,075 at the end of the first pass (513 Core + 562 App), **1,125 passing** now
(558 + 567). Fifty tests added, none removed, none weakened. Five existing tests were
strengthened - two that asserted two constants were in range and called no clamping (IA-200), one
that asserted a wrong key changed a byte rather than broke the font (IA-119), and two whose names
promised a state nothing read (IA-195) - and one was adjusted to own the print server it had been
handed (IA-190).

**Build:** `build/build.ps1` was run end to end against the packaging changes. Warm startup
**771 ms** median over runs 2–5 (761 / 769 / 773 / 786), inside the 1.0 s budget; idle working set
165.5 MB, reported not gated; `.exe` 170.3 MB; portable zip 69.3 MB, source zip 0.8 MB with 225
files listed. The zips were then opened and inspected, which is what moved four of the packaging
rows below from Fixed to Verified.

**Progress:** **128 further findings closed.** Counting mechanically rather than by recollection:
214 of the 237 now have a Fix Log row, 21 have never been touched, and the two Criticals held back
before are still held back. The "Still open" list at the end of this section enumerates all 23 so
the number can be checked.
The two Criticals held back before are still held back, for the same reasons. Everything else
still open is Medium, Low or Info, and is listed under "Still open" at the end of this section so
the count can be checked rather than taken on trust.

### A gap in IA-002, which this report recorded as Verified

`IA-002`'s fix put `Limits.CheckDepth` at the point a file becomes IR. That guards every walker
*downstream* of the readers — the WPF bridge, the `.txt` flattener, the lossy-save check — and it
cannot guard the readers themselves, which recurse on the document's own nesting before any IR
exists. Both `OdtReader` and `DocxReader` were still unprotected: 20,000 nested `text:span`
elements, a few hundred bytes after deflate, still killed the process.

`OdtReader.CheckNesting` and `DocxReader.CheckNesting` now share `Limits.MaxBlockDepth` with the IR
check, threaded through all six ODT recursions and all four DOCX ones.

**Proved by execution, both ways.** With the guard, seven `OdtHandWrittenTests` pass including a
20,000-level file — five times past the shallowest measured death, so reaching the assertion also
proves the checker survives what it catches. With the guard's threshold raised, the test host dies:
`Test host process crashed : Stack overflow`.

This is worth stating plainly: a fix recorded as Verified was verified against the wrong boundary.
The harness that proved `IA-002` built a deep *IR*, and the IR check caught it. Nothing built a
deep *file*.

### Build, packaging, config and CI

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-211 | `build.ps1` refuses a `GITHUB_REF_NAME` beginning `v` that does not equal `v$version`, at the top of the script so a local run sees the same rule | Read; not executed, since it needs a tag push | **Fixed** |
| IA-213 | The red-team PoC gets a preflight that proves `Limits` is callable and throws a clear message otherwise; claim B is corrected to "amplifies nothing on .NET 10"; section A calls the real `Limits.ReadAtMost`; `$Repo` no longer depends on `$PSScriptRoot` inside a param default | **Executed** under Windows PowerShell 5.1: throws with "cannot load a net10.0 assembly. Run it with pwsh" instead of printing a false `REFUSED`. The positive path was not run — there is no `pwsh` on this machine | **Fixed** |
| IA-214 | Documents are copied into `dist` through `Copy-TextDocument`, which normalises CR/LF through ISO-8859-1 so only those bytes change | **Executed, then measured in the real zip.** The helper: 3 CR / 3 LF from mixed input, UTF-8 em dash preserved byte for byte. `ScratchpadLite-v1.12-windows-x64.zip`: all six documents CRLF, **0 bare LF** - against five of six LF before | **Verified** |
| IA-215 | Both zips are written with `ZipFile.Open` + `CreateEntryFromFile` and forward-slash entry names | **Measured in the real zips:** portable 22 of 22 entries forward-slashed, source 226 of 226, **0 backslashes in either** - against 22/22 and 207/220 backslashes before | **Verified** |
| IA-216 | `Get-Median` averages the two middle values of an even count. The `-MeasureVariants` branch had the same bug and now calls the same function | **Executed:** (1,2,3,4) → 2.5, (1,2,3,4,10) → 3, unsorted (9,1,5,3) → 4. **And in the real build:** runs of 761, 769, 773 and 786 ms reported as **771**, which is (769+773)/2; the old formula would have printed 773 | **Verified** |
| IA-217 | `app.manifest` carries 1.12.0.0, and a `CheckManifestVersion` target fails the build — before the tests run — if it disagrees with `Directory.Build.props` | **Executed both ways:** builds clean at 1.12.0.0, errors at 1.9.0.0 with the version to set | **Verified** |
| IA-218 | `timeout-minutes: 30` on the CI job, and a 60 s `WaitForExit` per startup launch instead of an unbounded `-Wait` | Read | **Fixed** |
| IA-219 | `FILES.txt` is written into `dist\` and staged from there, so the repository root is never touched and there is nothing to clean up | **Measured:** it is at the root of the source zip and absent from the repository root after a full build | **Verified** |
| IA-220 | `Directory.Packages.props` holds all seven package versions; every `PackageReference` lost its `Version` attribute, so a version anywhere else is now a build error | **Executed:** `dotnet restore` clean | **Verified** |

### Core, model, platform and formats

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-061 | `PageFacts.PaperFor` gained an `out bool recognised` overload and a shared `UnknownPaperWarning`; both readers warn instead of silently relabelling a B5 or Executive page as Letter. The five-paper array is `static readonly` | Suite green. The IR still carries a paper *name*, so the warning is the fix; carrying width and height is a larger change | **Fixed** |
| IA-062 | `FormatRegistry.Lookup` returns `HandlerKind` — Unsupported, Handler or FlowDocument — and both the read and the write path in `DocumentIo` use it, so `.rtf` can no longer be reported as a format this program cannot open or save | **New test** covering all three answers | **Verified** |
| IA-063 | `CommandLineOptions` collects `Problems` and sets `IncompleteOption`; `Parse` has the null guard; `App` logs every problem and exits 2 when an option was given without its value | **New test**: `--font-licenses` alone, `--wat`, and a clean line | **Verified** |
| IA-064 | `IrNormalizer.Describe` writes `PageSetup` field by field and the image line through `string.Create`, both `InvariantCulture` | Suite green (the culture tests already pin invariant) | **Fixed** |
| IA-065 | `AppPaths.FontDir` is a plain path; `EnsureFontDir()` is used by the folder watcher, the Open-font-folder command and the Font Report button, which no longer creates the folder twice in one statement | Suite green | **Fixed** |
| IA-066 | `IrComparer` names `NoInlines`/`NoBytes` instead of relying on Roslyn lowering `[]` to `Array.Empty<T>()`; the `ColWidthsPt` null test is parenthesised on both sides | Suite green | **Fixed** |
| IA-067 | `ContentRefusedException` base added; `CheckEntryName` throws `UnsafeEntryNameException`; all fourteen catch filters and two test filters name the base, so a traversal attempt is still handled and is no longer reported as a size refusal. `Limits.Describe` formats bytes, KB or MB | **2 new tests**: the two refusals are distinguishable and both are `ContentRefusedException`; a 2 KB file over a 1 KB limit says "KB" and not "0 MB" | **Verified** |
| IA-068 | Adjacent-run merging accumulates in a `StringBuilder` and writes back once | **2 new tests**: 20,000 one-character runs merge to one 20,000-character run; a style change still breaks the run | **Verified** |
| IA-070 | `NormalizeLink` canonicalises only http, https and mailto | **New test**: `C:\temp\x.txt` comes back unchanged, `HTTP://Example.COM` is canonicalised | **Verified** |
| IA-071 | `SpDocument.Empty` holds a `ReadOnlyCollection`, a `FrozenDictionary` and a `FrozenSet` | Suite green | **Fixed** |
| IA-072 | `Settings.Checked()` clamps every numeric field on load. The ranges moved onto `Settings`, and `AutoSave`, `Recovery`, `EditorView` and the Preferences dialog reference them instead of keeping their own copies | **New test**: zoom 99, size 0, count -4 and interval 1 all come back inside range | **Verified** |
| IA-073 | Four `TxtFormat` items: the dead `NewLine` assignment removed; `FinalNewlineKey` records whether the last line was terminated; the ANSI test compares code pages so the `Lazy` is not forced on every UTF-8 read; the inner `Flatten` takes the caller's token | **2 new tests**: `"one\r\n"` round-trips, and a file of one newline no longer saves back empty | **Verified** |
| IA-074 | `IrFeatures` compares `StyleName` with `OrdinalIgnoreCase` and treats null as Normal | **New test**: Normal, normal, NORMAL and "" are not headings; "Heading 1" is | **Verified** |
| IA-131 | `TxtFormat.Flatten` clears every counter deeper than the current list level, for bullets as well as numbers | **New test**: the second sublist numbers from 1 | **Verified** |
| IA-132 (rest) | Rolled log names carry milliseconds and are retried rather than overwritten, so two rolls in one second no longer destroy the earlier megabyte | Read | **Fixed** |
| IA-133 | `TryEnsureDir` reports failure and `Initialize` falls back to LocalAppData when the subfolders cannot be created; the write probe's delete is in its own `try`, so a failed cleanup no longer demotes a folder that took the write, and no longer strands the probe file | Suite green. The probe is still point-in-time, and now says so instead of implying otherwise | **Fixed (in part)** |

### ODT and Markdown

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-176 | Markdown list counters drop deeper levels per item, and are cleared by a table or a rule between two lists | Suite green | **Fixed** |
| IA-177 | ODT tables are numbered from a counter on `AutomaticStyles`, beside the automatic style names that were already uniqued there | Suite green | **Fixed** |
| IA-178 | `FontFaceDeclarations` deduplicates by `style:name` with the embedded faces winning, so embedding Calibri no longer writes two declarations and silently drops the embedded file | Suite green | **Fixed** |
| IA-179 | `CellText` flattens a nested table instead of dropping it; the comment claiming a warning is corrected to say where that warning actually lives | Suite green | **Fixed** |
| IA-180 | Cell border detection checks all four sides, so a header underline is no longer read as borderless and then erased with `fo:border="none"` on the next save | Suite green | **Fixed** |
| IA-181 | A run of Code paragraphs becomes one fenced block | Suite green | **Fixed** |
| IA-182 | `ToPoints` trims the unit, so `"1.5 cm"` reads; `ToPointsRelative` resolves `%`, `em` and `ex` for font size against the inherited size | **5 new tests** | **Verified** |
| IA-183 | Both parts' styles go in with `TryAdd`, so a `content.xml` automatic style cannot replace a `styles.xml` named style | Suite green | **Fixed** |
| IA-184 | `ResolveLocal` compares with `Path.GetRelativePath`, so `..\notes-private\secret.png` beside a folder called `notes` no longer passes the guard | Suite green | **Fixed** |
| IA-185 | The sidecar cleanup matches `^image\d+\.[A-Za-z0-9]+$` instead of the glob `image*.*`, and no longer returns early on an empty list, so deleting the last picture clears the old files | Suite green | **Fixed (in part)** — see Deferred |
| IA-100 | `Bordered` parses the width token through `ToPoints` instead of three `StartsWith` calls | Suite green | **Fixed** |
| IA-101 | `OdtXml.Color` requires `#` and six hex digits | **5 new tests**, including "magenta" and `#12345Z` | **Verified** |
| IA-102 | `fo:font-style` is compared without case, like its five neighbours | Suite green | **Fixed** |
| IA-103 | `BorderBottomOnly` is assigned only when a border attribute is present on this style, and excludes left and right | Suite green | **Fixed** |
| IA-104 | Every `int` parse in these files is invariant | Suite green | **Fixed** |
| IA-105 | The dead `ct`, `depth`, `paragraph` and `html` parameters are gone or used — `WriteListItem` checks the token now | Suite green | **Fixed** |
| IA-106 | `OdtParts` caches each XML part for one read: `styles.xml` was inflated three times per open and `content.xml` twice, and the two byte-identical private `Load` methods are one | Suite green | **Fixed** |
| IA-107 | Style names are escaped as NCNames and `Decode` is the exact inverse | **6 new tests.** The first version added a leading underscore that `Decode` did not remove; the test caught it and the first character is escaped instead | **Verified** |
| IA-108 | New `ImageBytes.MimeOf` sniffs the magic bytes; both readers take an image's type from its content and refuse something that is not an image. Fonts were already sniffed — that asymmetry was the finding | **New test**: PNG, JPEG, an `.exe` and a 4-byte file | **Verified** |
| IA-109 | `XmlException` joins the `InvalidDataException` arm of `DocumentIo.Explain`, so malformed XML and a stray `<!DOCTYPE>` get the sentence written for them | Read | **Fixed** |
| IA-110 | The blank-paragraph comment says what actually happens | Read | **Fixed (comment)** |

### Font pipeline

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-158 | WOFF2 refuses `glyf` and `loca` disagreeing about being transformed, a transformed `loca` that stores bytes of its own, and a transformed `glyf` whose glyph count differs from `maxp` | **Suite caught the first version**, which tested `OriginalLength` and refused every real WOFF2 in the fixtures. The correct field is `TransformLength`; seven fixture fonts now pass | **Verified** |
| IA-162 | `FONT_LICENSES.txt` orders every list with `StringComparer.Ordinal`; a font kind the reader cannot open gets a "check its licence by hand" line instead of silence; the family's rights come from the first face | Suite green | **Fixed** |
| IA-166 | The cmap terminal segment is added only when the map does not already reach 0xFFFF, and a format 4 subtable too long for its own length field is refused | Suite green | **Fixed** |
| IA-167 | New `SiblingFiles` record carries `Read` and `Exists`; `OutlineBeside` asks `Exists`, so it no longer reads up to four whole files to answer a yes-or-no question. The disk lookup lists the folder once; the zip lookup is a dictionary built once per archive | Suite green | **Fixed** |
| IA-168 | `ReleaseMemoryAfterBurst` is non-blocking, and the remark no longer claims the pause costs the user nothing — a blocking collection suspends the WPF dispatcher whatever the thread's priority | Read | **Fixed** |
| IA-169 | The `/sfnts` scan handles the `array def dup n <...> put` layout of TN #5012, which matching on `" def"` rejected outright; the documented padding rule is tried before the two older readings | **2 new tests** on the dup/put layout. The removal check was not completed — an attempt to disable the scan fix produced a file that would not compile, and it was restored rather than fought with | **Fixed** |
| IA-170 | `JoinPostResources` splits on the type-5 end marker and on a gap in the resource IDs, so a `.dfont` holding two Type 1 families yields two PFBs rather than one with two `eexec` sections in it | Suite green. **Not staged** — no `.dfont` fixture exists on this machine, which the batch report also records | **Fixed** |
| IA-171 | `FontScanner.Scan` takes what the index already knows, so a file whose size and timestamp are unchanged is not opened again — which is what the class remark always claimed | Suite green | **Fixed** |
| IA-172 | `FontInspector.EmbeddingRights` and `FontLicenses` both ask `FontEmbedding.RightsAllow`/`RightsPhrase`, so the report and the embedder cannot disagree about one font. `fsType 0x0002` — the foundry forbidding embedding — was reported as a bare hex number and never flagged before shipping | Suite green | **Fixed** |
| IA-173 | `WoffDecoder`'s fast path no longer applies the segment offset twice | Suite green. Still unreachable, for the reason the finding gives | **Fixed** |
| IA-093 | Dead `Extract` and the unread `depth` parameter removed; the `nameListOffset` and `flavor` discards gone; `Plural` used for the archive card, so a one-font zip no longer reads "1 fonts inside". `ReadCollection` and `FontStatus.Removed` are documented as uncovered and reserved rather than deleted — the enum is persisted in `index.json` | Suite green | **Fixed** |
| IA-094 | `Usable()` and `MarkDuplicates` say what they do | Read | **Fixed (comment)** |
| IA-095 | A WOFF table claiming to compress to more than its original size is refused instead of silently truncated | Suite green | **Fixed** |
| IA-096 | `numberOfHMetrics == 0` is refused; a transformed `loca` with no `glyf` says so instead of blaming an unknown transform | Suite green | **Fixed** |
| IA-097 | The zip signature test reads all four bytes, so `PK\x01\x02` is no longer classified as an archive and then reported as a damaged one | Suite green | **Fixed** |
| IA-098 | `FontIndex.Save` removes its temp file when the move fails, which `FontCache.Store` always did | Read | **Fixed** |
| IA-099 | `Sfnt.Checksum` is `unchecked` by construction; `FontPreparer`'s relative-path comparison is case-insensitive, matching the index's own keying; `SourcePath` is documented as relative | Suite green | **Fixed** |

### Type 1 and CFF

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-201 | A `_stopped` flag: `endchar` and `seac` inside a subroutine end the character. `return` unwound one level, and the caller carried on interpreting hint data as drawing commands — for `seac`, on top of the composite just rebuilt | Suite green | **Fixed** |
| IA-202 | `FinishFlex` clears a flex the charstring never closed, and `_flexPoints` is bounded, so a truncated flex no longer diverts every later move and loses the rest of the glyph | Suite green | **Fixed** |
| IA-203 | `AfmPfmReader.FindFor` reads **both** the `.pfm` and the `.afm` and merges them — PFM for the family and style bits, AFM for widths and vertical metrics. It used to return on the first `.pfm`, and a PFM carries no widths, so the ordinary Windows `.pfb` + `.pfm` + `.afm` bundle never got its published widths | Suite green | **Fixed** |
| IA-204 | AFM widths are scaled by `unitsPerEm / 1000` | Suite green | **Fixed** |
| IA-205 | `Scale` became `XScale`, and `MatrixIsPlain` refuses a non-uniform or skewed `FontMatrix` rather than rendering it wrongly | Suite green | **Fixed** |
| IA-206 | `CharStringConverter` counts every bail-out; `Outline.Problems` and `Result.GlyphsIncomplete` carry it, and the Font Report card says "14 glyphs were incomplete" instead of just "Converted" | Suite green | **Fixed** |
| IA-207 | The three `moveto` operators are bottom-indexed like every other drawing operator, and the operand stack is capped at the 24 the file already named | Suite green, against the real Type 1 fixtures — so the change did not move rendering for any font in the corpus | **Fixed** |
| IA-208 | `Unmapped` cannot go below zero | Read | **Fixed** |
| IA-209 | The glyph list's `Condition="Exists(...)"` is gone, so a broken checkout fails the build instead of converting every Type 1 font with no character mapping at all | Suite green | **Fixed** |
| IA-120 | The weight synonyms agree (200 and 800), `"demi"` is in the table, and the ordering comment states the invariant the table actually has | Suite green | **Fixed** |
| IA-121 | The duplicated XML `<summary>` removed | Read | **Fixed** |
| IA-122 | `Metrics.ItalicAngle` is used when the font's own angle is 0; `notDefWidth` is `const`; `IsBlank` and `Seac`'s `depth` are documented rather than deleted | Suite green | **Fixed** |
| IA-123 | `GlyphList.ToCodePoints` returns a copy, not the process-wide cache's own array | Suite green | **Fixed** |
| IA-124 | CFF names are escaped as `_xx_` rather than ASCII-replaced, so two names that differ stay different | Suite green | **Fixed** |
| IA-125 | The private block is decrypted once; the private dictionary is built once and measured from itself, which also decouples the declared size from a second build | Suite green | **Fixed** |

### Window, toolbars and status bar

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-221 | `SaveAsync` catches around the whole of `SaveCoreAsync`, because that method's own `try` begins after the document walk — the riskiest thing in the operation, since it reads a FlowDocument the user has been editing. A throw there went into a discarded `Task` and on screen Ctrl+S did nothing at all: no dialog, no status line, asterisk still there | Suite green. **Not staged** — reproducing it needs a throw from inside the walk | **Fixed** |
| IA-222 | A tab switch recounts words, refreshes the missing-fonts bar and reasks for the AutoSave tooltip. All three were statements about the document that had just stopped being visible | Suite green | **Fixed** |
| IA-223 | The format painter's toggle is `IsThreeState="False"`. Three states are right for Bold and Italic; inheriting them made a click cycle false → true → null → false, so the second click of a double-click landed on null and the trailing handler called `Cancel()` — double-clicking the painter turned it off, under a tooltip saying it keeps it on | Read; the cycle is the batch report's harness result | **Fixed** |
| IA-230 | A null tooltip restores the plain explanation instead of keeping the last one, which is what the comment always said it did | Read | **Fixed** |
| IA-231 | Word Count counts paragraphs in document order through lists, table cells and sections, instead of counting top-level blocks and calling a whole table 1 | Suite green | **Fixed** |
| IA-234 | The zoom setting follows the slider and the zoom commands, so a tab opened later starts at the zoom in front of the user rather than the one the app launched with | Suite green | **Fixed** |


### Services and bridge

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-186 | `RecentFiles` writes through `FileOps.AtomicWrite`. `Remove` used `File.WriteAllText` straight at the live file, so a crash mid-write left a truncated list; `Add` did temp-and-rename by hand with no flush and no cleanup if the move failed. The helper was three files away in the same folder | Suite green | **Fixed** |
| IA-187 | `FileOps.AtomicWrite` sweeps the target folder, after a successful save, for files matching its own temp pattern that are at least a day old. Nothing swept for them, so every crash during a save, an AutoSave or a recovery write left a `MyLetter.docx.<32 hex>.tmp` beside the user's documents | Suite green. Run after the save rather than at startup, because the startup path may not touch the filesystem | **Fixed** |
| IA-188 | Both switches in `FlowWalker` have a `default:` that logs the type. A `Figure`, a `Floater`, or an `InlineUIContainer` whose child is not an `Image` fell off the end and vanished with no log line at all | Read | **Fixed (in part)** — the types are logged, not surfaced; `Write` still has no warnings channel, which is the other half of the recommendation |
| IA-190 | `FindPdfPrinter` takes the caller's `LocalPrintServer`, so the queue no longer outlives the server that owns it, and the queues enumerated past the match are disposed instead of leaked once per PDF export | Suite green, including the existing printing test, which was updated to own the server | **Fixed** |
| IA-191 | `Recovery.WriteAsync` is serialised per session through a gate and returns whether the file was written; the tick marks the document as needing another copy when it was not, and `LastRecoveryWriteUtc` records a fact rather than an intention | **The suite caught the first version**, which used `GetOrCreateValue` on a type with no parameterless constructor and failed `WriteAsyncWritesTheFileToo` | **Verified** |

### Editor, third batch

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-144 | The drag corners carry the selection they left behind and are ignored once it changes, so Merge Cells acts on what is highlighted rather than on a finished drag. `CanMerge` answers from the two corners instead of building the table's grid - it is a CanExecute predicate, so it ran on every input event | Suite green | **Fixed** |
| IA-146 | Change Case computes the casing once over the whole selection and slices it back per run, so a word split by a formatting boundary is still one word | **New test with proven teeth.** With per-run casing it reports `THe Quick Brown Fox` and fails; with the fix, `The Quick Brown Fox`. A second test covers sentence case across a boundary. **The suite also refused the report's own suggestion** to walk the ranges backwards: writing the last range first let WPF restructure the runs under the earlier ones and a selection came back as its first two characters | **Verified** |
| IA-148 | Enter on an empty nested item calls this file's own `OutdentOne`, not the WPF command whose own remarks here describe it as doing nothing to a list | Suite green | **Fixed** |
| IA-149 | `FixMarkers` assigns a marker only when it differs, and `ListsAround` climbs to the nearest list holding the whole selection instead of to the top of the document | Suite green | **Fixed** |
| IA-150 | Restart and Continue Numbering save and restore the caret, using the `Caret` record this file documents for exactly this | Suite green | **Fixed** |
| IA-153 | The image byte store holds its values weakly. It is a deduplication cache and the bytes are owned by the picture's own `Tag`, which WPF's undo stack holds - so an entry going away cannot lose anything, and a deleted 20 MB photo is no longer kept for the life of the document | Suite green, including the deduplication tests | **Fixed** |
| IA-089 | **Not changed, and documented.** Tab on the first bullet matches Word, and falling through would insert a tab Word would not - so the swallowed key is the better of the two behaviours. The `MaxLevel` case is genuinely unexplained and is left open: telling the user needs a status line this static class has no route to | Read | **Open (in part)** |
| IA-090 | Delete Column removes a row left with no cells, which `CellCovering` could never find again because it derives the row index from `row.Cells[0]` | Suite green | **Fixed** |
| IA-091 | The font-size, line-spacing and zoom guards are positive assertions, so NaN is refused instead of passing every comparison | Suite green | **Fixed** |
| IA-092 | The dead `FlowDocument.PageWidth` read removed - nothing assigns it, so the fallback was the only branch; `AdoptInk`'s result discarded visibly; one frozen pen for the marks instead of one per space and per tab inside `OnRender`; one frozen brush for table grid lines instead of one per cell | Suite green | **Fixed** |

### Dialogs and controls

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-075 | "Don't warn me again" is honoured only when the user went ahead. It was read before the switch, so ticking the box and then pressing Cancel abandoned the save *and* suppressed the warning for the session - inverting the dialog's purpose | Read | **Fixed** |
| IA-076 | Each `ColorPicker` has its own `ObservableCollection` of recent colours, so a highlight no longer appears in the text-colour row and all three instances stay current without a re-bind | Suite green | **Fixed** |
| IA-077 | The current-colour swatch is collapsed until `ShowCurrent` is called. The two toolbar pickers never call it and cannot - `FormatState` carries no colour - so it was an empty bordered box for the life of the app | Read | **Fixed** |
| IA-078 | The aspect ratio needs both sides positive, so a picture whose height arrives as 0 no longer makes the dialog refuse its own value | Read | **Fixed** |
| IA-079 | All five validating dialogs collapse the red sentence at the top of their OK handler, as `ParagraphDialog` already did | Suite green | **Fixed** |
| IA-080 | `InsertTable` clamps and accepts, which is what its own remarks say it does, and says so; the assignment every caller discarded is gone | Suite green | **Fixed** |
| IA-081 | `Preferences` records what it clamped and the caller shows it in the status bar after the window closes | **The suite refused the first version**, which refused once instead: `AnIntervalAboveTheCeilingIsLoweredToIt` asserts that a clamp is accepted, which is the decision this dialog had already made. **2 new tests** on the reporting | **Verified** |
| IA-082 | `SpecialChars.Recent` returns a copy, so the immutable `Settings` record no longer aliases a list the still-open dialog clears and refills | Read | **Fixed** |
| IA-083 | The constant `NameStyle` property and its binding are gone | Suite green | **Fixed** |
| IA-084 | The Cell Shading window takes the themed brushes like every other dialog | Read | **Fixed** |
| IA-085 | Copy to Clipboard iterates the view, so it matches the sort on screen; the status line is its own `TextBlock` and no longer replaces the font folder's path | Read | **Fixed** |
| IA-086 | `InsertLink` leaves a rooted Windows path and a bookmark alone instead of turning them into `https://C:\...` | Read | **Fixed** |
| IA-087 | `SpecialChars` builds the character grid once. Setting `SelectedIndex` in the constructor raised the handler before `Show` had supplied the font, so every open built it twice and the first time in the wrong family | Read | **Fixed** |
| IA-136 | **Not a defect, settled by execution.** The finding was filed as Suspected and asked to be tried. A new test that drives `SelectedIndex` passes with the `ComboBoxItem` children too, because WPF reads the item's `Content` rather than its `ToString()`. The plain strings stay as a tidy-up, and the test stays because the selection path had no coverage at all | **New test**, passing both ways | **Not a defect** |

### Window, second batch

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-225 | `StyleSheet.Default` is lazy, so a launch with a usable `styles.json` no longer reads the embedded resource and parses its JSON only to throw the result away; the log prune runs on a background thread rather than in front of the first frame, and takes the gate because it deletes files a writer may be rolling onto | **Measured, and honestly inconclusive.** Warm startup went from 771 ms to 747 ms median, with the spread widening to 676–822 ms: the work removed is real but smaller than the run-to-run variation on this machine. `WriteDefaultIfMissing` is still on the startup path - see IA-069 under Still open | **Fixed (in part)** — the WriteDefaultIfMissing half was closed in the third pass under IA-069, which completes this finding |
| IA-226 | The walk AutoSave does to decide whether to save is handed to the save, instead of every document being read off the editor twice per AutoSave | Suite green | **Fixed** |
| IA-227 | The four commands nothing referenced are gone, and the AutoSave menu item goes through the command that was bound and never raised - one path instead of two | Suite green | **Fixed** |
| IA-228 | `_matchesFor` and `_matchesFrom` deleted: written in five places, read in none, and promising a cache that could not have been built from them, since Replace changes the document and neither would notice | Suite green | **Fixed** |
| IA-229 | `PasteFilter` detaches before attaching, so an editor carries one handler however many documents it has held; the three static event subscriptions and the font watcher come off in `OnClosing` | Suite green | **Fixed** |

### Services, second batch

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-111 | Four unreachable catch clauses in `Recovery.WriteFile` narrowed to the two that can arrive; `SessionFiles`' bare `catch (Exception)` narrowed to three types; the two redundant `PrintQueueException` arms reduced to the base they derive from; `FontRegistry.OnFontsChanged` deleted, which raised a UI-bound event with no marshalling and would have bitten its first caller the way this file has been bitten before; `FontRegistry.Stop` is called from `OnClosing` instead of being left to process exit | Suite green | **Fixed (in part)** — the inert cancellation tokens on `DocumentIo` remain, and are a Cancel button rather than a repair |

### The test suite's own findings

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-058 | The zero-width space inside `EveryStandardNameIsOne​TheGlyphListKnows` is gone, so the name can be searched for and filtered on | `grep` finds it now; it did not before | **Verified** |
| IA-116 | The two budget assertions tightened from 20 s to 6 s and from 2,000 ms to 900 ms - twice and three times their stated budgets, rather than six-fold past them | Suite green, and both print the measured value | **Fixed** |
| IA-119 | `TheWrongKeyGivesBackSomethingThatIsNotAFont` asserts that `FontInspector.Read` refuses the result, which is what the reader depends on, instead of asserting that one byte changed | Suite green | **Verified** |
| IA-195 | `StopLeavesNoTimerBehind` reads the timer's interval before and after, so a `Stop` that left one running - the bug the name describes - now fails it; `TheTableCommandsDoNothingOutsideATable` compares the document's text and block structure before and after the nine commands | Suite green | **Fixed (in part)** — four of the six assertion-free tests are covered; the three in `SingleInstanceTests` and `FontDecoderTests` are not. Completed in the third pass |
| IA-197 | A tenth test in `ReleaseAuditTests`, deliberately ungated, asserts that `RepoRoot()` finds a repository - so the nine gated tests cannot all become silent passes without something failing | Suite green | **Verified** |
| IA-198 | `TxtWriteBom` has behavioural tests at last: the setting decides for a new document, and a file that arrived without a BOM does not gain one whatever the setting says | **3 new tests** | **Fixed (in part)** — `MaxOpenFileBytes`, `RecentFilesCount` and `SuppressSaveWarning` all now do something, after the first pass, but their behavioural tests are not written. Written in the third pass |
| IA-200 | Both "clamped" tests call the clamp. `Recovery` and `AutoSave` expose the interval their timer is running at, and the tests drive `Start(0)` and `Start(int.MaxValue)` and read it back - where they used to assert that two `const`s were in a sensible range and call no clamping at all | Suite green. This is the path a hand-edited `settings.json` takes, which never passes through the Preferences dialog where the clamp *was* tested | **Verified** |

### Cross-file

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-236 | One paper table. `PageFacts` is public and holds it; `DocxWriter.PaperWidthPt`/`PaperHeightPt` and `Printing.SizeOf` read from it. There were three, and this is the second bug the duplication caused - `Printing` was short of Tabloid, so a Tabloid document printed at Letter, which is what `PageFacts`' own remark had already recorded happening once | Suite green | **Fixed** |
| IA-210 | Closed in the first pass and never given a row here: the ten-second per-file limit is threaded through to the Type 1 converter, which checks it once per glyph | Suite green | **Fixed** |
### Deferred, with the reason

| ID | Why it was held back |
|---|---|
| IA-009 (remainder) | Unchanged from the first pass: bringing `_index` inside `Gate` is the complete fix, `Gate` is taken at seventeen sites, and adding to it without reading every path risks trading a race for a deadlock. A lock-ordering review, not an edit. |
| IA-011 | Unchanged: moving the Type 1 charstring tests onto byte-array fixtures is a test-suite restructuring, and guessing at it would produce tests that pass without checking anything. |
| IA-185 (ordering) | The glob and the stale-image half are fixed. The ordering half is not: `WriteSidecarImages` still runs while the Markdown text is in its temp file, so a failed swap leaves the old `.md` beside the new pictures. Moving it after the commit needs a post-commit step on `IFormatHandler`, and `FormatRegistry` hands out singleton handlers — so carrying the sidecars between the two calls would mean mutable state shared across threads, which is `IA-114`, an open finding of its own. A documented window is better than a race. |
| IA-182 (margins) | `%` and `em` are resolved for font size, where the inherited size is a real reference. A relative margin or column width has no reference at the point it is read; resolving it needs the page and the parent box threaded into `StyleTable`, which is a change to the reader's shape rather than a repair. |
| IA-224 | Window placement is still tested against the VirtualScreen bounding box. The fix is `MonitorFromRect` plus `GetMonitorInfo` — well-trodden, and unverifiable here: this machine has one monitor, so the L-shaped arrangement the finding describes cannot be reproduced. An untested P/Invoke on the startup path, which is the one hard budget in the project, is not a trade worth making blind. |
| IA-133 (notice) | The write probe is point-in-time by nature. Surfacing "portable mode is no longer true" at the moment a save fails belongs to the save path, which already reports the failure to the user; a second guess here would only move the guess. |

### Still open - 23 findings

*(As of the second pass. The third pass closed 21 of these 23; see "Still open after the third
pass" at the end of this report for the current list. This section is left as it was written,
because `CHANGELOG.txt` is append-only and so is the record of what each pass believed.)*

Counted mechanically, by taking every ID that has a row in either Fix Log away from
IA-001 – IA-237, so this can be checked rather than believed. **214 of the 237 have been acted on
and recorded**; several of those carry "in part", and the two Criticals below are deferred rather
than done.

**Never touched (21):**

- **Medium (7):** IA-138 (the dialogs batch's info cluster), IA-189 (bold and italic written as
  direct formatting, which needs a nullable `CharStyle.Bold` to be representable at all),
  IA-192 (the services batch's four context items), IA-193, IA-194, IA-196, IA-199
  (the test suite's own findings - global state mutated and never restored, and no test for an
  oversize embedded font part or image on the read path).
- **Low (10):** IA-069 (the style sheet still written before the first frame - the lazy half is
  done under IA-225, the `WriteDefaultIfMissing` half is not), IA-088 (two dialogs taller than a
  small screen's work area), IA-112 – IA-115 (App's startup comment, a forwarded path over 1,024
  characters, singleton handler `Styles` assigned from background threads, and the batch's
  one-liners), IA-117, IA-118 (a test asserting a fact about its machine; leaked WPF windows and
  abandoned temp directories), IA-232 (drag-to-reorder from an inactive tab), IA-233 (an exception
  in a command handler terminates the app, which Section 9 defends - except that four commands
  catch locally, so the window disagrees with itself).
- **Info (4):** IA-059, IA-060, IA-235, IA-237.

**Deferred with reasons (2):** IA-009 (remainder) and IA-011, both Critical, unchanged from the
first pass and set out under Deferred above.

`IA-237` — "the test suite is green and silent on the whole class of defect found here" — is worth
a word, because this pass moved it without closing it. The suite now constructs a deeply nested
*file* for both readers, forged archive headers for `CheckZip`, junk bytes claiming to be an image,
and a Type 42 font in a layout the extractor used to reject. It still constructs no crafted font
binary, so the finding stands, smaller than it was.

### What this pass found that the report did not

Three things, recorded because the report asks for evidence over assertion and these are the cases
where following it changed an answer.

1. **IA-002 was not fully fixed**, as described at the top of this section. The reader-side
   recursion was untouched and still fatal.
2. **The report's recommendation for IA-158 named the wrong field.** It asked that a transformed
   `loca` have `OriginalLength == 0`; the WOFF2 specification requires its *transformLength* to be
   zero, and the original length is legitimately the size of the table it stands for. The first
   version of the check refused every real WOFF2 in the fixtures. The fixtures are why that took
   two minutes rather than reaching a release.
3. **A regression test caught the first version of IA-107.** Escaping every non-NCName character
   and prefixing an underscore when the result could not start a name made `Encode` and `Decode`
   asymmetric: `"1st Heading"` came back as `"_1st Heading"`. Escaping the first character instead
   keeps them exact inverses.

---

## Fix Log — third pass

*Date: 2026-11-27. Version: v1.12 (unreleased, so the same version as the two passes above rather
than a new one for a release that has not happened).*

This pass took the 23 findings the second pass left open and closed 21 of them. The two Criticals
held back — `IA-009`'s lock-ordering review and `IA-011`'s restructuring onto byte fixtures — are
still held back, for the reasons already written under Deferred.

**Build:** `build/build.ps1` run end to end three times, because each round of documentation or
non-startup edits meant the zips had to be rebuilt. Warm startup **729**, **737** and **748 ms**
median - see IA-069 below, where that spread is the finding rather than an inconvenience. All
inside the 1.0 s budget; idle working set 163.4 MB, reported not gated; `.exe` 170.4 MB; portable
zip 69.4 MB; source zip 0.85 MB with 228 files listed.

**Tests:** 583 Core + 583 App = **1,166 passing**, 0 failed, 0 skipped, 0 warnings — 41 more than
the 1,125 the second pass finished with. **571 Core without the font fixtures**, measured by
moving the folder aside and re-running with `--no-build`, so the documented pair of numbers is
(583, 571) and the twelve fixture-dependent theories are still twelve.

### What this pass found that the report did not

Two things, and the first is the largest single defect found in the three passes.

**1. `IA-189` was understated, and its live half was on the *read* path.** The report called it
Medium and said "the round trip still closes", because `FlowBuilder` and `FlowWalker` agree with
each other. They do. What neither the report nor the second pass noticed is what a *reader* does
with a non-nullable `CharStyle.Bold`:

- The Markdown reader gives a heading's run no weight of its own, so `Bold` arrived as `false`.
- The ODT reader deliberately subtracts the paragraph style's weight — with a comment saying so —
  so a heading run also arrived as `false`.

`false` is not "inherits"; it is "deliberately not bold", and `FlowBuilder` applied it as an
explicit `FontWeights.Normal`. **Measured, before the fix: a `# Chapter One` Markdown file opens
in the editor as `paragraph=Bold, run=Normal`** — a heading whose text is not bold, inside a
paragraph that is. There is a test for it that quotes those words.

Three places in this program had already written the cost of the missing third value into a
comment rather than fixing it: `StyleTable`'s *"the IR has no third value to say otherwise"*,
`StyleResolver`'s *"otherwise every run in a heading would carry the heading's size and bold as its
own"* — which it did for size and did not for weight — and `FlowWalker`'s own remarks about
reading effective values. The nullable change removes all three.

**2. `DocumentTooDeepException` was not one of the refusal types.** The second pass introduced
`ContentRefusedException` as the base for the Section 7.5 refusals and moved fourteen catch filters
onto it; this one was left deriving from `Exception`. The symptoms were small and real: `DocumentIo`
needed a second catch arm beside the one that handles every other refusal, and a test catching
`ContentRefusedException` around the bridge did not catch it. It derives from the base now, and the
more specific arm was moved ahead of it.

### The bridge, IA-192

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-192 | Depth caps on both halves of the bridge, sharing `Limits.MaxBlockDepth` with the readers. The report's first context item was the only part of this finding still open; the other three were closed under IA-111, IA-186 and IA-227 | **New tests, proved both ways.** Raising the walker's threshold to 100,000 fails both cases of `ADeeplyNestedFlowDocumentIsRefusedRatherThanCrashing`; with the cap they pass, and `NestingWellInsideTheLimitStillWalks` shows the cap is a limit and not a wall | **Verified** |

`Limits.CheckDepth` guards every document that becomes IR *by being read from a file*, and the
comment where it is called says the bridge inherits that guarantee. It does, in one direction.
`FlowWalker` runs the other way, over a `FlowDocument` that no reader built — WPF's own RTF
converter hands one straight to `RtfFormat.Load` — and every one of its four recursions was
uncapped. `FlowBuilder` is capped too, for IR that reaches it without being read: a hand-edited
recovery file, a session restore.

The report listed this under **Not verified** because testing it needed "a FlowDocument built
without the builder". The test does that, and building it turned up the reason the cap has to be
low: **WPF cannot hold a tree 20,000 levels deep at all.** Adding one to a `FlowDocument` dies
inside `BroadcastEventHelper.IsParentLoaded` — measured, 8,718 frames — before the walker is
reached. So the test runs at 300 and 150 levels, and sharing one number with the readers is the
right answer rather than a convenience.

### IA-189, nullable bold and italic

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-189 | `CharStyle.Bold` and `CharStyle.Italic` are `bool?`, null meaning inherit — as `Family` and `SizePt` have always meant it. One rule in one place, `CharStyle.Differs(effective, fromStyle)`, because four producers needed it and each had its own idea. Consumers: the DOCX and ODT writers write nothing for null and write `false` out explicitly rather than omitting it; the Markdown writer emits a marker only for `true`; `IrFeatures` counts a `false` as direct formatting, since it is bold turned off; `IrNormalizer.Describe` prints `not-bold` so the three values are distinguishable in the one place a failing round trip is read | **9 new tests** across both suites, including the measured editor behaviour above. Two existing tests needed their assertions changed and both are recorded below | **Verified** |

Two existing tests had to change, and neither change weakened them:

- `DocxTests.ARunThatIsDeliberatelyNotBoldInsideABoldStyleStaysNotBold` reads through the new
  `BoldOver(style.Bold)` helper. Its first run's `Bold = true` now comes back as null, because it
  matches the heading style — which is the new rule working. What the test is about is that the two
  runs still render differently, and that is what the effective value says.
- `MarkdownTests.TextThatLooksLikeMarkupComesBackAsItself` asserts `NotEqual(true, …)` rather than
  `False(…)`: a run carrying no weight of its own now says null, and either answer means "escaping
  did not become emphasis".

Old `.spd` files are unaffected. A missing property reads as null, and null is the better of the
two readings of the `false` they used to omit.

### The test suite's own findings

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-196 | `OverrideFontDir_ResolvesARelativePathAgainstTheProgramFolder` puts the font folder back in a `finally`, and `RecentlyUsedKeepsTheLastEightNewestFirst` empties the registry's recent list through a new `FontRegistry.ForgetRecent()`. **Two guard tests** then assert the clean-up happened — the font folder is still the temp one the module initializer chose, and no `Font N` is left in the recent list — so this cannot quietly rot back | Suite green, and the guards fail if the clean-up is removed | **Fixed** |
| IA-195 | The remaining three assertion-free tests now read state. `StartListeningTwiceIsHarmless` reads `SingleInstance.ListenerThreadId` before and after, so a second listener — two threads racing for one pipe name, the bug the early return prevents — fails it. `DiscardOnAFolderThatIsNotThereDoesNothing` checks the parent still exists with the same children. `AWriteThatCannotHappenIsLoggedRatherThanThrown` compares the whole tree before and after, so a write that quietly landed somewhere else would fail. `AnOrdinaryEntryNameIsAccepted` says out loud that acceptance is the absence of a refusal | Suite green | **Fixed** |
| IA-198 | Behavioural tests for the last three of the four settings: a file over the user's own `MaxOpenFileBytes` is refused and the same file opens when the limit allows it; the limit is clamped into the hard one at both ends; the recent list is truncated to the count asked for *and keeps the newest*; and "don't warn me again" survives a restart through both halves, with a fourth test that a format written as `false` is not read as silenced | **6 new tests** | **Fixed** |
| IA-199 | The oversize read-path tests the report asked for: a `.docx` font part over `MaxDecodedFontBytes`, a `.docx` image part, an `.odt` image part, and a Markdown sidecar image. Each part is a megabyte of noise followed by zeros - deliberately, because all zeros compress about 1000:1 and `CheckZip` would refuse the archive as a bomb first, so the test would pass while proving nothing about the cap it names. The archives stay about a megabyte and the four tests run in under a second between them | **4 new tests.** The font one also records that the guard it exercises was dead until this version's first pass, behind `if (stream.CanSeek)` on a stream that reports false every time | **Fixed** |
| IA-117 | `AFontWithNoLightFaceFallsBackRatherThanThinningTheLetters` checks whether this machine's Arial has a Light face and steps aside if it does — the same shape as `Available()` two methods above it. It asserted that Arial has no Light face, which is a fact about the font set on the machine running the suite and the thing CLAUDE.md's rule exists to forbid | Read | **Fixed** |
| IA-118 | The 28 dialog windows are closed after every test, in one place: xUnit builds a fresh instance of the class per test, so `Dispose` covers tests added later without each of them remembering. The constructor asserts the previous test's clean-up worked, which is what stops this being a comment. `ConvertedFontTests` sweeps `sp-conv-*` folders over a day old before making its own, the way `FontEmbedding.TidyUnpacked` does for the app's | **Proved both ways.** With the close removed, **27 of the 28 fail** — so the leak was real, and every window really was rooted in `Application.Current.Windows` | **Verified** |
| IA-193, IA-194 | The two coverage tables' finding was that hostile input is concentrated in the font decoders while the document readers and the bridge have almost none. This pass added **11 hostile test methods / 13 cases** where they were thinnest: the bridge in both directions (3), oversize parts on all three reader paths (4), crafted sfnt and collection headers (5), and a path too long to accept arriving from another process (1) | Suite green | **Fixed (in part)** — the distribution is better and still uneven; the editor layer's own commands remain the thinnest area |
| IA-237 | The suite constructs a crafted font binary at last, which was the one item of the three in this finding still missing. Five tests: a table directory pointing past the end of the file in both flavours, an offset-plus-length overflow, a directory claiming 65,535 tables in a twelve-byte file, and a collection whose font offsets are outside it | **5 new tests, with the exact exception and message asserted** rather than `ThrowsAny<Exception>` — every one is a deliberate `FontFormatException` naming what it found, which is worth pinning. A control test shows a font built by this program's own writer still reads | **Fixed** |
| IA-059 | Not a defect, and now recorded where it matters: the shared-helpers glob compiles anything dropped into `tests/Shared` into both projects. Safe rather than subtle, because Core.Tests targets plain `net10.0` with no `UseWPF`, so a WPF type added there is a compile error and not a runtime surprise. Written into the `.csproj` beside the glob, which is where someone adding a file will be | Read | **Fixed (comment)** |

### The window and its dialogs

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-069 | `StyleSheet.WriteDefaultIfMissing` is off the startup path, at `OnContentRendered` and deliberately after the `--measure-startup` return so a measurement run is not the run that creates the file. Section 2.1 allows the single-instance check, paths, settings, theme and window before the first frame and nothing else; this was a `File.Exists` plus, on first run, a read of the embedded resource and a file write — the one thing on that path that could be slow on the USB stick this program is built to run from. The lazy half was done under IA-225 | **Measured three times, and the repeats are the point.** Warm startup was 747 ms before. After: **729**, then **737**, then **748 ms** median, on a binary that does the same thing at startup every time — a spread of 19 ms, which is as large as the 18 ms the first run appeared to gain. So the gain is not a measurement of anything, and quoting the 729 alone would have read as an improvement this project cannot show it earned. The work removed is real and below what this machine can resolve; all four figures are well inside the 1.0 s budget, which is the only claim the gate makes. The spread narrowed in all three runs (715–764, 719–741, 734–768, against 676–822), which is the half worth keeping | **Fixed** |
| IA-112 | The `OnFirstRender` comment describes what the file does. It claimed steps 8 to 11 were "kept out of startup" and then listed them as commented-out placeholders, and its log line said background preparation "would start here" after it had already started — `MainWindow` subscribes to `ContentRendered` in its own constructor, before this class does. The comment now names where each step really lives. The handler-attachment half of this finding was closed in the first pass: the crash handlers are at step 0 | Read | **Fixed** |
| IA-113 | A forwarded path over 1,024 characters is logged and **counted**, and the window says so. The cap is right — this is data from another process — but the line was discarded with no `else`, no log and no effect on the result, while the sending copy had already logged "handed 1 file(s) to the running copy" and shut itself down. Double-clicking a file in a deeply nested folder therefore did nothing at all: no window change, no message, nothing in either log. `ReadBatch` returns a `Batch(Files, Dropped)` so the receiving window is able to explain, since it is the only process left that can | **1 new test** that forwards a good path and an 1,100-character one and asserts both halves of the answer | **Fixed** |
| IA-232 | The drag captures the mouse on the strip rather than on the header, and captures **before** `Chosen` is raised. Both halves matter: `Chosen` makes the window activate the tab, which rebuilds the strip synchronously and takes every header out of the visual tree, so a capture taken on the header afterwards was a capture on a detached element and WPF drops it. Dragging an inactive tab did nothing while dragging the active one worked, which is why it read as unreliable rather than broken. The move and release handlers moved to the strip with it — once the mouse is captured there, WPF routes those events to the strip and they never reach its children, so leaving them on the headers would have broken the drag on every tab | Suite green | **Fixed** |
| IA-233 | **Not a defect, and the rule is written down.** The four handlers that catch locally are not a disagreement with Section 9; the line is where the work leaves the program. Open, save, print, export, insert-image, the recovery writes and the user dictionary all depend on a file, a printer or a disk and fail for reasons the user caused and can fix, so each reports and carries on — three of them through an exception type built for the purpose. Everything else bound here is in-memory editing, where an exception means a bug and swallowing it would turn a crash with a stack trace into a menu item that quietly does nothing. `Bind`'s remarks now say which side a new command falls on, and that this method must not grow a guard | Read | **Not a defect** |
| IA-235 | The two `_tabs.Active!` dereferences throw with a message naming the invariant instead of asserting it with `!`. The guarantee holds — a tab is opened before the window is shown, and closing the last one opens another — but the type system does not carry it, and a future change that broke it would have raised a `NullReferenceException` several frames later inside a command, where it would read as a tab-manager fault | Read | **Fixed** |
| IA-088 | `RecoveryDialog` and `UnsavedChanges` cap their `MaxHeight` against `SystemParameters.WorkArea` instead of a constant in XAML. Both size to content up to a fixed maximum in DIPs and neither can be resized; on a 1366×768 laptop at 150% the work area is about 1024×500 DIP, below both maxima — so with enough recovered documents or enough modified tabs the button row could sit off the bottom of the screen, on the two dialogs where the buttons matter most. Read per dialog rather than once, because a laptop can be docked to a different screen between two of them. **Not** fixed by allowing resizing: a dialog the user has to resize before they can reach its buttons is the same problem with an extra step | Read. The report filed this as Suspected and asked for a 1366×768 / 150% run with five recovery files; that run is for a person and is still owed, but the constant is gone either way | **Fixed** |
| IA-138 | The info cluster, all six items. `UnsavedChanges.Describe` clears its list first, as `RecoveryDialog.Describe` does — appending was safe only because the one caller describes each instance once. The four `internal void Show(…)` overloads that do not show the window are called `Describe`, the name five sibling dialogs already use: `MainWindow` really did call `dialog.Show(page)` and then `dialog.ShowDialog()` one line later. `InsertLink`'s `TextBox` control is `DisplayBox`, so it no longer shadows the type inside its own class. `FontReport`'s Close button keeps `IsCancel` and loses the `Click` handler that also called `Close()` — one mechanism, not two. The megabyte figure in Preferences rounds **up**: integer division showed a hand-edited limit one megabyte smaller and then saved the number shown, so 4.5 MB became 4 and the setting tightened a limit the user had been opening past. The sixth item, a Markdown file size-checked against the *font* limit, was closed in the first pass | Suite green | **Fixed** |

### Services, fonts and the RTF path (IA-115)

Eighteen items, taken one at a time.

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-115 | **Font registry.** `WindowsFamilies` reads and publishes through `Volatile`: plain double-checked locking is correct on x64 and on ARM64 lets a reader outside the lock see the reference before the `HashSet` is finished — a Surface is a plausible machine for a portable program. `Resolve` keeps its `FontFamily` objects in a `ConcurrentDictionary` instead of building one per call, which `FlowBuilder` makes once per run: a ten-thousand-run document allocated ten thousand of them for the same handful of names. A cancelled font pass logs at Debug instead of `Log.Error("the font index could not be loaded")` — closing the program during the pass wrote the one line a user hunting a real fault would stop at. The discarded `Task.Delay(...).ContinueWith(...)` catches its own throw, instead of reaching the unobserved-exception handler that exists to notice this pattern rather than to be part of it. **Services.** `Recovery`'s timer tick is a method, so `Stop` can unsubscribe it, as `AutoSave` beside it already did. `StartupTimer` subtracts in UTC — it was `DateTime.Now` minus a local `StartTime`, so an NTP correction or a DST boundary inside the first second gave a nonsense or negative figure, which is then quoted in Help ▸ About, in the log, and by `build.ps1` as the startup budget. `DocumentSession`'s untitled counter uses `Interlocked`. `FileOps`' path-too-long message explains that the save writes a longer temporary name first, rather than blaming a name that was never too long; its one TOCTOU window is documented as the conservative answer it is. **RTF.** `Load` catches the four other exception types WPF's converter throws on malformed input — the `{\rtf` sniff guards the wrong-format case well and does nothing for the malformed-RTF case, which is the one Section 7.5 is about. The header check uses `ReadExactly`. `GuessStyleNames` walks into lists, tables and sections, so a heading in a table cell keeps its style name. **Bridge.** `FlowBuilder` skips an unrepresentable block with a log line instead of throwing `InvalidOperationException` on the UI thread mid-open, which is what everything else in that file does; its image `MemoryStream` is disposed. `FlowWalker`'s payload-image branch falls back to the bitmap's own size, which the re-encode branch beside it always had — without it a payload image reporting zero round-tripped as 0 × 0. Partial alpha flattening to opaque is recorded with the reason: the IR carries `#RRGGBB` and so do DOCX and ODT, and dropping the colour loses more | Suite green | **Fixed** |
| IA-114 | The registry hands out a **handler per call** — `Func<IFormatHandler>` rather than `Lazy<IFormatHandler>`. `DocumentIo` sets `Styles` on the handler immediately before giving it to `Task.Run`, so an open in one tab and an AutoSave write in another wrote and read one process-wide field with no synchronisation. Benign only because every writer stored the same reference, which stops being true the moment there are per-document style sheets or a second window. The handlers hold nothing but that property, so one per call costs an allocation and removes the question | **2 new tests**: two lookups of one extension give two handlers, for all four handled formats | **Fixed** |

### Type 1 and the glyph list (IA-060)

| ID | What changed | Verified by | Status |
|---|---|---|---|
| IA-060 | Nine observations, each closed or pinned. `UnwrapPfb`'s two `MemoryStream`s take `using`, matching the two places in the same file that already did. `Parse(Stream)` size-checks before its unchecked narrowing cast, rather than resting on a cap upstream — it is a public entry point and the reasoning that made the cast safe is the kind that stops holding when a second caller arrives. `Type2Writer.AddInteger`'s `default` branch range-checks instead of writing a truncated 16-bit operand, so the contract is local rather than a property of its one current caller. `CffWriter` writes the italic angle with `AddReal`: it rounded to a whole degree while `SfntTables` writes the same angle into `post` as 16.16, so a font at −9.5° reported −10 in one table and −9.5 in the other, in one file this program wrote. `GlyphList.TryHex` uses `AllowHexSpecifier` alone — `HexNumber` also allows surrounding whitespace, so `" 041"` would have parsed. The PFA split anchors `eexec` on a token boundary, so a font whose `/Notice` merely mentions the word no longer splits in the wrong place and fails with a confusing message about its CharStrings, with a fallback to a plain match so nothing that used to read is refused. `lenIV < 0` is documented as the FontForge convention it is, not a defensive guard — a reader who took it for one might "fix" it by clamping to zero and decrypt an unencrypted charstring into rubbish. `GlyphList.Count` keeps its one test caller, with the reason. `Math.Clamp` on coordinates past ±32 768 was already counted in finding 15's reporting | Suite green | **Fixed** |

### Still open after the third pass - 11 entries

Counted mechanically again, and the count changed shape rather than just shrinking.

**Every one of IA-001 – IA-237 now has a Fix Log row.** That is the whole list of findings, each
with a named outcome: fixed, verified, not a defect, or deferred with a reason. It is not the same
as "all 237 are closed", and the eleven below are why.

**Deferred, both Critical and both unchanged through all three passes (2):**

- `IA-009` (remainder) — bringing `_index` inside `Gate` is the complete fix. `Gate` is taken at
  seventeen sites and the preparation thread holds work across I/O, so adding to it without
  reading every one of those paths risks trading a race for a deadlock. A lock-ordering review,
  not an edit.
- `IA-011` — moving the Type 1 charstring tests onto byte-array fixtures is a test-suite
  restructuring, and guessing at it would produce tests that pass without checking anything, which
  is the defect `IA-051` and `IA-052` already describe.

**Fixed in part, with the remainder named in its own row (9):**

`IA-033`, `IA-089` (the `MaxLevel` case, which needs a status line this static class has no route
to), `IA-111` (the inert cancellation tokens on `DocumentIo`, which are a Cancel button rather
than a repair), `IA-128`, `IA-133`, `IA-151` (the claim is fixed; the feature behind it is
deferred), `IA-185` (ordering, which needs a post-commit hook on `IFormatHandler` — now possible,
since `IA-114` made the handlers per-call, and still a change to the interface and all four
implementations), `IA-188` (the dropped types are logged but not surfaced, because `Write` has no
warnings channel), and `IA-193`/`IA-194` (hostile coverage is better distributed and still uneven).

Three of the "not verified" items the report lists also still need a person rather than a test:
`IA-088`'s 1366×768 run at 150% scaling, `IA-224`'s second monitor, and the FAT32 volume behind
the `File.Replace` fallback. `RELEASE_ACCEPTANCE.md` is where those belong.

### What the three passes together say about the report

It was right about far more than it was wrong about, and the three places it was wrong are worth
keeping, because each was settled by running something rather than by reading more carefully.

1. **`IA-158`'s recommendation named the wrong field.** It asked that a transformed `loca` have
   `OriginalLength == 0`; the WOFF2 specification requires its *transformLength* to be zero. The
   first version of the check refused every real WOFF2 in the fixtures.
2. **`IA-146`'s recommendation made things worse.** Writing the ranges backwards let WPF
   restructure the runs underneath, and a selection came back as its first two characters. The fix
   that works goes forward with same-length replacements.
3. **`IA-136` was not a defect**, which it had asked to have settled by trying it. WPF reads a
   `ComboBoxItem`'s `Content`, not its `ToString()`.

And three places it understated what it had found:

1. **`IA-002` was recorded Verified and was not fixed.** Its guard sits at the IR boundary, which
   cannot protect the readers that recurse before any IR exists. Both the ODT and DOCX readers
   still died on 20,000 nested spans.
2. **`IA-192`'s first context item was the same gap in the other direction**, and the bridge was
   uncapped in six recursions.
3. **`IA-189` was called Medium on the strength of the round trip closing.** Its live half was on
   the read path: a Markdown or ODT heading opened in the editor with its text not bold, because a
   non-nullable `bool` cannot tell "inherits" from "deliberately not".

Each of those three was found by taking the report's own instruction — measure rather than assume —
and applying it to a row the report had already marked done.

---

*Report v1.0. 237 defects (IA-001 – IA-237) and 13 optimization opportunities (IA-238 – IA-250).
The three Fix Logs above record what was done with every one of the 237: each has a row with a
named outcome. The eleven entries under "Still open after the third pass" are the ones whose
outcome is not "closed", and they are enumerated there so the figure can be checked rather than
believed.*

---

## Fourth pass — an independent verification of the finished work (2026-11-28)

Not a pass over this report. A separate exercise: the app and the source handed to a reviewer whose
question was whether the program *works*, not whether the code looks right, with instructions to
execute rather than describe and to treat the existing suite as evidence rather than proof. It found
one defect that stops a release, and five smaller things. v1.13 fixes the first.

### IV-001 — CRITICAL — a 4.3 KB `.docx` kills the released `.exe`

**Confirmed and reproduced**, against `dist/ScratchpadLite/ScratchpadLite.exe`, one nested table per
level in `word/document.xml`:

| Levels | Size | Result |
|---|---|---|
| 1,400 | 3,451 B | refused — `DocumentTooDeepException`, logged, app alive |
| 2,500 | 3,725 B | refused, logged, app alive |
| 3,500 | 3,970 B | refused, logged, app alive |
| 5,000 | 4,343 B | **process dead**, exit `-1073741571` = `0xC00000FD`, **no log line** |
| 20,000 | 8,056 B | process dead, same |
| 60,000 | 17,960 B | process dead, same |

The frames captured from a harness at 5,000 alternate `OpenXmlCompositeElement.Populate` and
`OpenXmlElement.Load`, one pair per element, reached from `MainDocumentPart.get_Document()` called by
`DocxReader.Read`. So `DocxReader.CheckNesting` — added and verified in the third pass — sits
downstream of the recursion that kills the process, and never runs. `Limits.CheckZip` accepts the
file honestly: 57,607 B of XML in 562 compressed, a ratio of 102 against a cap of 200. It is not a
zip bomb; it is a small valid Word document.

This is the third appearance of `IA-002`'s mistake, in the one shape neither earlier instance
covered: the recursion belongs to a library. Fixed in v1.13 by `Limits.CheckXmlDepth`, a streaming
`XmlReader` pass run by `DocxReader.CheckPartDepth` over every part before the SDK opens the package,
bounded by `Limits.MaxXmlDepth` — derived from `MaxBlockDepth`, so it is still one limit. All six
files above now refuse and log. `tests/ScratchpadLite.Core.Tests/DocxDepthTests.cs` holds the eight
tests, including the 5,000 and 20,000 cases; there had been no test for the DOCX depth guard at all,
which is how the gap survived three passes.

### Still open after the fourth pass — 5 entries, all closed in v1.14

**v1.14 fixed all five, and the informational note.** The table below is as the verification pass
wrote it; what was done with each is in `CHANGELOG.txt` under v1.14, and summarised here:

| ID | Outcome |
|---|---|
| `IV-002` | Closed. The method now does what its remark claimed instead of the remark being corrected: fixed chunks copied once into an exactly sized array. Measured over the same 32 MB arriving 8 KB at a time — 96.1 MB allocated before, 64.1 MB after, 3.00× against 2.00×, identical bytes out. |
| `IV-003` | Closed. One wording from one builder, in the unit all four call sites really count: "nests its content more than 100 levels deep". `DocumentTooDeepException.Nesting` and `.Markup` are the only two ways to phrase it now. |
| `IV-004` | Closed. Files past the 64 cap are counted in `Dropped` and logged once. The read gained a bound of its own (4,096 lines), since counting what is refused means reading past the cap. |
| `IV-005` | Closed. The integer operand for a whole angle, `AddReal` only where there is a fraction. A non-finite angle now writes no operator at all — not in the report, found while fixing it. |
| `IV-006` | Closed as far as a test can reach: nine tests read the operand back out of the Top DICT with a decoder written separately from the writer. **DirectWrite's acceptance of a real operand is still unverified** and still needs a person with an italic Type 1 font — though `IV-005` narrows what has to be accepted, since whole degrees now take the ordinary integer form. |
| `IV-007` | Closed, and the finding was half wrong: the deviation from the blueprint's `Lazy<IFormatHandler>` *was* written down, on the table itself under `IA-114`. What was not was the class remark three screens above, which still said handlers are created through `Lazy`. That remark now states the deviation. |

### IV-008 — INFORMATIONAL — two builds of identical source give different archives

Noticed by accident while taking v1.14's gate numbers twice. The same commit, built twice a minute
apart on the same machine, produced `DFFADFD2…D2DEA` and `C9EE1979…9021BF` for the windows-x64 zip,
and `6C84EF48…A5C2C3` and `AAC92D30…C49835F` for the source zip. So a SHA-256 in `CHANGELOG.txt`
identifies the one archive that was built and attached to a release — which is what `CLAUDE.md`
already says about v1.10's assets — and not the source it came from. Nobody, including a second
build here, can reproduce it. Not fixed: nothing in the project claims the builds are reproducible,
and making them so (deterministic archive timestamps, a fixed `FILES.txt` order, whatever the
single-file bundler stamps in) is a piece of work of its own rather than a defect in this one.

### The five as the verification pass filed them

| ID | Severity | Finding | Why it is left |
|---|---|---|---|
| `IV-002` | Medium | `Limits.ReadAtMost`'s remark claims the buffer is "sized from the cap rather than grown by doubling". The code is `new MemoryStream()` plus `ToArray()` — grown by doubling, then copied, peaking at about three times the payload, which is exactly what the remark says was removed. | Confirmed by reading, not reproduced under memory pressure. Either pre-size the buffer or correct the remark; the second is honest and free. |
| `IV-003` | Medium | The depth limit is reported in three units with one number — "tables" from `DocumentTooDeepException`'s parameterless constructor, "elements" from both readers, "content" from the bridge. Each is locally accurate for its own call site, but 50 nested tables is refused by a message naming 100. | A user-visible inconsistency with no failure behind it. v1.13 adds a fourth wording, "markup", for the pre-scan, and it is accurate for what that counts. |
| `IV-004` | Low | `SingleInstance.ReadBatch` counts over-long paths as `Dropped` but discards files past the 64 cap silently, because the loop condition simply stops. The same defect `IA-113` fixed, left in the sibling case. | Confirmed by reading. Nobody drops 65 files on the icon, and nothing is lost but a message. |
| `IV-005` | Low | `CffWriter` writes whole-number italic angles as CFF reals — `-12` as the real `"-12"` — where an integer operand is shorter and more conservatively parsed. | Verified correct: the encoding round-trips exactly for −9.5, −12 and 15.25, and 0 writes no operator. Prefer `AddReal` only when there is a fraction. |
| `IV-006` | Low | No test in the repository executes `CffWriter`'s `ItalicAngle != 0` branch — the only test font has angle 0 — so a change to shipped font bytes has no coverage. **And DirectWrite's acceptance of a real operand there is unverified**, which only a person with an italic Type 1 font can settle. | Needs a person, and `RELEASE_ACCEPTANCE.md` has no step for it: its script is ordered around the fonts that are actually bundled, and none of them is an italic Type 1. Recorded here rather than bolted onto that sitting. |

One informational note, not a defect: `FormatRegistry` uses `Func<IFormatHandler>` where Blueprint
Section 2.1 names `Lazy<IFormatHandler>`. The intent is preserved — `Lookup` is called only from
`DocumentIo`'s open and save paths, and the dialog filters read metadata without constructing a
handler — but the deviation is not written down anywhere, which this project's own rule asks for.

> **Correction, from fixing it (`IV-007`).** The last clause is wrong: the deviation is written down,
> in a long remark on `Entry` recording why `IA-114` replaced the `Lazy` — a `Lazy` handed every
> caller the same mutable handler. What was wrong was the *class* remark three screens above it,
> which still said each handler is created through `Lazy<T>`. The finding was a contradiction between
> two comments, not a missing one, and a reviewer who read the file from the top took the first
> sentence at its word. That is the same mistake as `IV-002`, in the same file-reading direction.

Two suspicions were **disproved** rather than filed: `Type2Writer.AddInteger`'s range check is
unreachable, because its one caller checks first, and `DocumentIo.cs:177` does use the handler it
looks up two lines later.

### What the fourth pass confirmed works

Clean Debug and Release builds with no warnings; the whole suite green in both; 18 independent
bold/italic checks across all twelve combinations in DOCX and ODT plus Markdown; ODT safe to 20,000
nested tables and RTF to 20,000 nested groups; the CFF real encoding exact; R1's self-contained
single-file `win-x64` publish; R3's `data/` created beside the `.exe`; Section 0's `fonts/` never
written, by mtime, after five runs; all seven packages listed in `THIRD_PARTY_LICENSES.txt`; no
absolute paths in shipped source.

What it could not verify stays unverified: all GUI interaction, `IA-232`'s drag-reorder and
`IA-088`'s dialog fit among it, DirectWrite's reading of the italic angle, the FAT32 `File.Replace`
fallback, and multi-monitor placement. All of them need a person, which is what
`RELEASE_ACCEPTANCE.md` is for — though only some have a step in it, as `IV-006` notes.

### The lesson worth keeping

Three passes of a careful audit, each measuring rather than assuming, left a four-kilobyte file that
ends the process. It survived because the guard for it existed, was correct, was commented, and was
never run by anything. The ODT equivalent had a test at 20,000 levels; the DOCX side had the guard
and no test. A guard with no test is a claim, and this report's own history is now three instances
deep in what happens to claims.
