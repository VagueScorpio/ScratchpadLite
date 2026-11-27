# Independent Inspector — `src/ScratchpadLite.App/Editor/` (formatting and editing command layer)

All findings below are located in real code. Where I could execute, I did: I built a throwaway `net10.0-windows` WPF harness in my own temp directory (`…/scratchpad/probe`, assembly-named `ScratchpadLite.App.Tests` to reach internals) and ran four probes. **No file in the project was modified** — `git status` shows only the pre-existing untracked `redteam/`.

A correction to my own first attempt, and a warning worth keeping: Windows PowerShell 5.1's `Add-Type -AssemblyName PresentationFramework` loads **.NET Framework's** WPF, not .NET 10's. It told me `Paragraph.Margin` defaults to `0,0,0,0`, which would have made me contradict the established NaN-margin context. The net10.0 harness showed the real answer (`Auto,Auto,Auto,Auto` once the paragraph is in a FlowDocument). The context was right; my first probe was wrong.

## Files read

| File | Lines | Status |
|---|---|---|
| `src/ScratchpadLite.App/Editor/CharacterPalette.cs` | 177 | FULLY READ |
| `src/ScratchpadLite.App/Editor/EditorView.xaml` | 133 | FULLY READ |
| `src/ScratchpadLite.App/Editor/EditorView.xaml.cs` | 555 | FULLY READ |
| `src/ScratchpadLite.App/Editor/FindEngine.cs` | 577 | FULLY READ |
| `src/ScratchpadLite.App/Editor/FormatCommands.cs` | 952 | FULLY READ |
| `src/ScratchpadLite.App/Editor/FormatPainter.cs` | 146 | FULLY READ |
| `src/ScratchpadLite.App/Editor/FormatState.cs` | 57 | FULLY READ |
| `src/ScratchpadLite.App/Editor/FormattingMarks.cs` | 535 | FULLY READ |
| `src/ScratchpadLite.App/Editor/ImageSupport.cs` | 562 | FULLY READ |
| `src/ScratchpadLite.App/Editor/LinkSupport.cs` | 444 | FULLY READ |
| `src/ScratchpadLite.App/Editor/ListCommands.cs` | 663 | FULLY READ |
| `src/ScratchpadLite.App/Editor/PasteFilter.cs` | 111 | FULLY READ |
| `src/ScratchpadLite.App/Editor/SpellSupport.cs` | 477 | FULLY READ |
| `src/ScratchpadLite.App/Editor/TableCommands.cs` | 1062 | FULLY READ |

Total 6,451 lines. There is no `.xaml`/`.xaml.cs` pair other than `EditorView`; `FormattingMarks` is a code-only `FrameworkElement` instantiated from `EditorView.xaml:127`. Read for cross-checking (not audited line by line): `MainWindow.xaml.cs`, `MainWindow.Tools.cs`, `ParagraphDialog.xaml.cs`, `SizePicker.xaml.cs`, `StyleSheet.cs`, `FlowBuilder.cs` (partial), `Settings.cs`.

## Findings

---

### 1. Formatting marks spin the layout engine at ~750,000 passes per second, forever
**Severity** Critical · **Confidence** Confirmed (by execution) · **Category** G (re-entrancy) / Optimization
**Location** `EditorView.xaml.cs:67` — the handler; siblings `EditorView.xaml.cs:66` (ScrollChanged), `FormattingMarks.cs:140-146` (`Refresh`), `FormattingMarks.cs:148-173` (`OnRender`), `FormattingMarks.cs:102` (`InvalidateVisual` on enable), `EditorView.xaml.cs:138-142` (`ShowFormattingMarks`), `EditorView.xaml.cs:163` and `:192` (applied from settings).

**What is wrong** `EditorBox.LayoutUpdated += (_, _) => Marks.Refresh();` and `Refresh()` calls `InvalidateVisual()`. `InvalidateVisual` calls `InvalidateArrange`, which schedules another layout pass, which raises `LayoutUpdated` again. While Show Formatting Marks is on, the editor can never reach a quiescent layout.

**How it fails** Turn on View ▸ Show Formatting Marks (or open the app with `showFormattingMarks: true` in settings) and touch nothing. One CPU core goes to 100% and stays there; the fan spins up and the battery drains with the app idle. Every iteration re-runs `Paint()` — two `GetPositionFromPoint` layout queries plus a `GetCharacterRect` per paragraph and per marked character — so the editor also becomes sluggish to type in. Because the handler is attached in the **constructor** and `ApplyDefaults` applies the setting before the first frame, a user who left the marks on last session starts the loop during startup, which also blows the 1.0 s warm-start budget in Section 2.1.

**Evidence** Harness reproducing exactly this wiring (RichTextBox + overlay `FrameworkElement`, `LayoutUpdated → InvalidateVisual`), in a shown Window, idle, no input:
```
F1 marks ENABLED,  idle 1.5 s: LayoutUpdated fired 1133424 times, OnRender ran 1133424 times
F2 marks DISABLED, idle 1.5 s: LayoutUpdated fired       1 times, OnRender ran       1 times
```
Over a million layout+render cycles in 1.5 seconds versus one. The `Enabled` guard inside `Refresh` is what makes F2 quiet — it is the only thing standing between the shipped app and this loop, and it is off by default, which is likely why this survived ten phases.

**Recommended fix** Do not invalidate from `LayoutUpdated`. Coalesce: set a dirty flag in the handler and do the `InvalidateVisual` once from a `DispatcherPriority.Render`/`Background` `BeginInvoke` that clears the flag (the same one-shot pattern `OnSelectionChanged` already uses at `EditorView.xaml.cs:282-302`). Cheaper still, compare the editor's `ExtentHeight`/`ExtentWidth` and the scroll offset against the values of the last paint and return early when nothing moved.

**Fix risk** Low. The coalescing pattern is already in this file; the risk is a one-frame lag in the marks after a layout change, which is invisible.

---

### 2. A number in user-editable `styles.json` crashes the app on launch
**Severity** Critical · **Confidence** Confirmed (by execution) · **Category** A (crash) / O
**Location** `FormatCommands.cs:809` (`paragraph.FontSize = Units.PointsToDips(style.SizePt)`); siblings `FormatCommands.cs:834-838` (margin from `IndentLeftPt`/`SpaceBeforePt`/`SpaceAfterPt`), `FormatCommands.cs:840-844` (`LineHeight`), `FormatCommands.cs:806` (`new FontFamily`). Reached from `EditorView.xaml.cs:168` (`ApplyDefaults`) ← `MainWindow.xaml.cs:161` (`WireView`), and from `FormatCommands.cs:782` (`SetStyle`) and `:901` (`ClearFormatting`).

**What is wrong** `ParagraphStyle.SizePt` (`StyleSheet.cs:15`) is deserialized straight from `data/styles.json` with no validation anywhere in the load path (`StyleSheet.cs:122-146` catches only IO/JSON errors). `ApplyStyleToParagraph` then assigns it to `Paragraph.FontSize` unguarded. The guard constants `MinSizePt`/`MaxSizePt` (`FormatCommands.cs:47-48`) are applied **only** in `SetFontSize` (`:367`) — the toolbar path — exactly as the audit context suspected. Worse, `EditorView.ApplyDefaults` carefully guards the control's own font size at `:158` (`normal.SizePt > 0 ? … : …`) and then calls `ApplyStyleToParagraph` ten lines later at `:168`, which throws on the same value the guard just rejected.

**How it fails** The user edits `data/styles.json` — which `StyleSheet.cs:30-33` and the project's own docs present as the supported way to change styles — and types `"sizePt": 0`, or drops a minus sign, or writes `"indentLeftPt": -18` to pull a heading into the margin. Next launch, `WireView` → `ApplyDefaults` → `ApplyStyleToParagraph` throws `ArgumentException` before the first document is usable. The app dies on every launch thereafter, with no message naming the file, and no in-app way back: the user must find and hand-edit the JSON. Same crash via Format ▸ Styles (`SetStyle`) and Ctrl+Space (`ClearFormatting`).

**Evidence** net10.0 WPF validation, measured:
```
B Paragraph.FontSize = 0          -> THREW ArgumentException
B Paragraph.FontSize = -5         -> THREW ArgumentException
B Paragraph.FontSize = NaN        -> THREW ArgumentException
B Paragraph.FontSize = ∞          -> THREW ArgumentException
B Paragraph.FontSize = 1000000000 -> THREW ArgumentException
B Paragraph.FontSize = 0.001      -> THREW ArgumentException
B Paragraph.FontSize = 100000     -> ACCEPTED
A6 Margin = Thickness(-10,0,0,0)  -> THREW ArgumentException
B LineHeight = 1e9                -> THREW ArgumentException
```
So `sizePt` ≤ 0, non-finite, > ~26,843 pt, or in (0, 0.0008); any negative indent/spacing; and a large `lineSpacing` are each a launch-time crash.

**Recommended fix** Clamp at the boundary, once: in `StyleSheet`'s constructor (or a `Sanitize` on `ParagraphStyle`) force `SizePt` into `[MinSizePt, MaxSizePt]`, indents/spacing to `>= 0`, `LineSpacing` to a sane range, falling back to the built-in value and logging. Belt and braces, repeat the clamp in `ApplyStyleToParagraph` since the same method is fed by the import path. This also fixes the identical run-side hole flagged elsewhere in the audit.

**Fix risk** Low. Clamping cannot break a valid sheet; the only visible change is that a broken sheet now renders instead of crashing.

---

### 3. `ParagraphsIn` formats only the first bullet or cell of a selection — and can run past the selection to the end of the document
**Severity** High · **Confidence** Confirmed (by execution) · **Category** B (logic) / K
**Location** `FormatCommands.cs:913-929`. Every caller is affected: `:518` (`SetLineSpacing`), `:535` (`SetSpacing`), `:556` (`SetIndents`), `:622` (`ReadParagraph`), `:717` (`ApplyParagraph`), `:780` (`SetStyle`), `:898` (`ClearFormatting`).

**What is wrong** The walker advances with `current = current.NextBlock as Paragraph` (`:927`). `Block.NextBlock` returns the next sibling **within the same `Blocks` collection**, so it cannot leave a `ListItem` or a `TableCell`, and it returns null the moment the next block is a `List` or `Table`. Two failure modes follow: it stops early, and — when `selection.End.Paragraph` is null (`last` is null, which happens when the selection ends on a block boundary rather than inside a paragraph) — the `ReferenceEquals(current, last)` stop condition never fires and it runs to the end of the sibling collection.

**How it fails** Select three bullets and click Center, or Line Spacing, or a paragraph style: **only the first bullet changes**, silently, with no feedback. Select two table cells and set spacing: only the first cell. Select from a paragraph above a list to a paragraph below it: only the paragraph above changes, and the one below — plainly inside the selection — does not. In the runaway case the caret is in one paragraph but the formatting is written to every following top-level paragraph to the end of the file, as one undo unit.

**Evidence** Harness over a document `P1, List[Pa, Pb], P2, Table[Pc, Pd], P3`, using an exact transcription of lines 913-929:
```
C2 Pa.NextBlock = <null>      (the next bullet Pb is unreachable)
C4 Pc.NextBlock = <null>      (the next cell Pd is unreachable)
C1 P1.NextBlock = List        ("as Paragraph" -> null, walk stops)
C6 select Pa..Pb (two bullets), walker yields: Pa(list item 1)
C7 select P1..P2 (across the list), yields:    P1
C8 select Pc..Pd (two cells), yields:          Pc(cell 1)
J1 caret in p1, last=null, 5 sibling paragraphs: yields p1, p2, p3, p4, p5
```

**Recommended fix** Replace the sibling walk with a pointer walk over the selection, which is the only thing that respects nesting: step `selection.Start` to `selection.End` with `GetNextContextPosition`, collecting `pointer.Paragraph` and de-duplicating by reference. `FindEngine.Units` (`FindEngine.cs:496-549`) already demonstrates the pattern in this codebase. Whatever the shape, bound the loop by `selection.End` rather than by reaching `last`, so a null `last` cannot run away.

**Fix risk** Medium — it changes the blast radius of seven commands, so it wants tests for list, cell and cross-table selections. But the current behaviour is wrong in all of those cases, so there is no correct behaviour to regress.

---

### 4. Opening Format ▸ Paragraph and pressing OK collapses the spacing of every selected paragraph
**Severity** High · **Confidence** Confirmed (by execution) · **Category** B (NaN handling) / K
**Location** `FormatCommands.cs:686-687` (`Round`); siblings `FormatCommands.cs:658-662` (the five `Round` calls in `Look`), `FormatCommands.cs:732-736` (`ApplyParagraph` writing the margin), `ParagraphDialog.xaml.cs:78-79` and `:94` (fills the boxes), `ParagraphDialog.xaml.cs:113-143` (`Commit` reads them back).

**What is wrong** A `Paragraph` in a `FlowDocument` has `Margin = Auto` (`Thickness(NaN)`) until something sets it, and WPF renders Auto as a real inter-paragraph gap, not as zero. `Round` maps `NaN → 0` (`:687`). `ParagraphLook`'s own documentation (`:583-592`) says null means "leave it alone" and is the whole point of the type — but `Round` never returns null, so "auto" is reported as the number 0. The dialog shows "0", `Commit` reads "0" back, and `ApplyParagraph` writes an explicit `0` over the Auto margin. The comment at `:681-685` shows the author met this NaN and fixed the cosmetic half (no "NaN" in the box) while introducing the destructive half.

**How it fails** Select some paragraphs, open Format ▸ Paragraph to *look* at the values, press OK without touching anything. Every selected paragraph loses its inter-paragraph spacing and the text visibly bunches up. It is one undo unit, so Ctrl+Z recovers — if the user notices.

**Evidence** Measured rendered height of three default paragraphs:
```
A2/A3 Paragraph in a FlowDocument / laid-out RichTextBox: Margin = Auto,Auto,Auto,Auto (LeftIsNaN=True)
A4    Block.MarginProperty default metadata = 0,0,0,0   (the DP default is NOT what a real paragraph has)
I1    three paragraphs, Auto margins   -> 106.4 DIP
I2    the same with Margin = Thickness(0) -> 63.8 DIP
```
A 40% collapse. (This also confirms the established context item 4 against my bad PS 5.1 reading.)

**Recommended fix** `private static double? Round(double dips) => double.IsNaN(dips) ? null : Math.Round(...)`, with `Look`'s properties staying `double?`. Auto then reaches the dialog as an empty box and comes back as null = "leave alone", which is the convention the record already documents. `Same(null, null)` already agrees correctly.

**Fix risk** Low, but it touches the dialog's round-trip, so check the "all paragraphs disagree" case still blanks the box.

---

### 5. Replace All over overlapping matches corrupts the text and reports the wrong count
**Severity** High · **Confidence** Confirmed (by execution) · **Category** B
**Location** `FindEngine.cs:463` (`from = at + 1`); siblings `FindEngine.cs:440-467` (`LiteralMatchesIn`), `FindEngine.cs:254-284` (`ReplaceAll`), `FindEngine.cs:132-173` (`IndexFrom`, which steps through the same list).

**What is wrong** The literal scanner advances one character past the *start* of each hit, so matches overlap. The regex path does not (`Regex.Matches` is non-overlapping, `:419`), so the two search modes disagree. `ReplaceAll` then assigns `match.Text` over ranges that overlap each other.

**How it fails** Replace "aa" with "b" in "aaaa": the engine finds three matches at 0, 1, 2, reports "3 replaced", and writes over text that a previous replacement already rewrote. Any repeated-character or repeated-digraph search ("ll", "--", "  ", a run of dashes in a table of contents) hits it. Find Next also visits the same text two or three times before moving on.

**Evidence**
```
G4 overlapping literal scan 'aa' in 'aaaa' with from=at+1: 0,1,2 (non-overlapping would be 0,2)
```

**Recommended fix** `from = at + Math.Max(1, matchLength);` — taking the real match length from the fix in finding 6, not the needle's length.

**Fix risk** Low; it is the conventional definition of "replace all" and matches the regex path.

---

### 6. Find uses culture-sensitive matching but the needle's length, so Replace eats or strands characters
**Severity** High · **Confidence** Confirmed (by execution) · **Category** O (CultureInfo) / B
**Location** `FindEngine.cs:451` (`text.IndexOf(needle, from, comparison)`) with `:460` (`found.Add((at, options.Needle.Length))`); siblings `FindEngine.cs:442-444` (the comparison choice), `FindEngine.cs:472-479` (`IsWholeWord`, indexed with the same wrong length).

**What is wrong** `StringComparison.CurrentCulture[IgnoreCase]` does collation-aware matching, where the matched span's length is **not** the needle's length: ligatures match their expansions, and zero-weight characters (soft hyphen, zero-width joiner) are ignored inside a match. The code records the needle's length as the match length, so the `TextRange` built from it (`FindEngine.cs:115-120`) covers the wrong characters.

**How it fails** A document containing the "ﬁ" ligature (Word's autocorrect and many PDFs produce it): searching "fi" matches, and the range covers "ﬁ" **plus the next character**, so Replace "fi" → "Fi" turns "The ﬁle" into "The File"… minus the l: "The Fie". A document with a soft hyphen in "co‑operate": searching "cooperate" matches at the right place but the range is one character short, so the replacement leaves a stray "e" behind. Both are silent text corruption in a word processor's most-used destructive command.

**Evidence** Measured under .NET 10 (ICU), and reproduced independently under PS 5.1 (NLS), so it is not an implementation quirk:
```
G1 'The ﬁle is here'.IndexOf("fi") = 4; needle length 2; range would cover 'ﬁl'
G2 soft-hyphen text .IndexOf("cooperate") = 0; needle length 9; real span is 10 chars
G3 CompareInfo.IndexOf gives index 0 with true matchLength 10  (the API FindEngine does not use)
```

**Recommended fix** Use `CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, needle, start, count, options, out int matchLength)` and record `matchLength`. It is the same collation, with the answer the code actually needs. (Switching to `StringComparison.Ordinal[IgnoreCase]` would also be self-consistent, but would change matching behaviour for accented text.)

**Fix risk** Low — a one-line API swap, and it is the prerequisite for the finding 5 fix.

---

### 7. Image insert has a byte limit but no pixel limit: a decompression bomb takes the app out
**Severity** High · **Confidence** Likely (code path confirmed; the OOM itself not executed) · **Category** A (crash) / security
**Location** `ImageSupport.cs:171-197` (`Decode`); siblings `ImageSupport.cs:53` (`MaxImageBytes`), `:77-82` (the byte check), `:97-126` (`Insert` from bytes, the paste path), `:185-196` (the catch filter).

**What is wrong** The only size gate is 64 MB of *compressed* bytes. `BitmapImage` is created with `CacheOption.OnLoad` and no `DecodePixelWidth`/`DecodePixelHeight`, so the full raster is decoded into memory. The class's own remark at `:49-52` states the hazard — "64 MB of compressed image decodes to far more in memory" — and then does not act on it. The catch filter (`NotSupportedException`, `ArgumentException`, `IOException`, `FileFormatException`) does not include `OutOfMemoryException`, so the failure is not converted into the friendly `ImageException` the UI knows how to show (`MainWindow.xaml.cs:785`).

**How it fails** A hostile or merely silly document (Section 7.5 says an opened document is hostile) carries a PNG that is a few hundred KB compressed and 40,000 × 40,000 pixels. Decoding wants ~6 GB. The process either thrashes and hangs or dies with an unhandled `OutOfMemoryException` — losing every unsaved tab, not just the one being opened. The same path is reached by pasting an image from the clipboard.

**Recommended fix** Read the frame's dimensions before decoding the pixels (`BitmapDecoder.Create` with `DelayCreation`, then inspect `Frames[0].PixelWidth/PixelHeight`) and refuse anything over a stated pixel budget with the existing `ImageException` wording. Add `OutOfMemoryException` to the catch filter so even an unforeseen case becomes a message rather than a crash.

**Fix risk** Low. Needs a decode-dimension constant documented beside `MaxImageBytes`.

---

### 8. Insert Row Below a vertically merged cell grows the wrong span and short-changes the new row
**Severity** High · **Confidence** Confirmed (arithmetic executed) · **Category** B (off-by-one)
**Location** `TableCommands.cs:974` (`var boundary = above ? insertedAt : insertedAt - 1;`); siblings `TableCommands.cs:969-988` (`CellsCrossing`), `TableCommands.cs:160-170` (the caller that increments `RowSpan` and deletes a cell from the fresh row).

**What is wrong** For "insert below", `insertedAt` is already the index *after* the caret's row (`:138`), so subtracting one moves the test back onto the caret's own row. A cell whose span **ends** at the caret's row is then treated as crossing the newly inserted row below it.

**How it fails** Three-row table; the top-left cell is merged down over rows 0 and 1. Put the caret in row 1 and choose Insert Row Below. The merged cell's `RowSpan` is incremented to 3, so it swallows the brand-new row, and `:166-169` deletes a cell from the new row to compensate — so the new row is one cell short and the table is visibly misaligned from there down. The user must undo and cannot achieve the insert at all at that position.

**Evidence** Exact transcription of lines 969-988, evaluated:
```
E1 X(row0,span2), insert BELOW row1 (at=2): code says grow=True   (correct: False — the span ends above the new row)
E2 X(row0,span2), insert ABOVE row1 (at=1): code says grow=True   (correct: True)
E3 X(row0,span3), insert BELOW row1 (at=2): code says grow=True   (correct: True)
E4 with boundary=insertedAt in both cases: E1 -> False, E3 -> True
```
`boundary = insertedAt` is correct for **both** directions; the `- 1` is simply wrong.

**Recommended fix** `var boundary = insertedAt;` and delete the `above` parameter, which then has no effect on the result (check the call site at `:160` and the XML comment at `:966-973`, which describes the correct rule the code does not implement).

**Fix risk** Low, and E2/E3 show the "above" and deeper-span cases keep their current correct answers.

---

### 9. Paste as Plain Text collapses multi-line text into one paragraph with literal CR/LF characters
**Severity** High · **Confidence** Confirmed (by execution) · **Category** B / K
**Location** `PasteFilter.cs:103` (`caret.InsertTextInRun(text)`); sibling `PasteFilter.cs:104` (the caret arithmetic that assumes one run), and the remark at `:98-101` that explains the choice.

**What is wrong** `InsertTextInRun` puts the string into a single `Run` verbatim. WPF `Run` text has no line structure, so `\r\n` becomes two invisible characters inside a line rather than a paragraph break. `TextRange.Text =` (which the comment rejects, for a good reason about formatting) is what converts line breaks into paragraphs.

**How it fails** Copy three lines from Notepad or a web page, press Ctrl+Shift+V. Everything arrives as **one** paragraph — "line1line2line3" with hidden control characters between the words. The characters then travel into the saved .docx/.odt. The status-bar character count strips `\r\n` (`EditorView.xaml.cs:426`), so the count does not reveal them either.

**Evidence**
```
L2 InsertTextInRun with CRLFs -> ACCEPTED
L3 resulting block count = 1   (three pasted lines)
L4 resulting text = "startline1\r\nline2\r\nline3\r\n"
L5 for comparison, Selection.Text = same string -> block count = 3
L1 InsertTextInRun into an EMPTY paragraph -> ACCEPTED   (so the empty-document case is safe)
```

**Recommended fix** Split the clipboard text on `\r\n|\r|\n` and insert run-by-run, calling `caret = caret.InsertParagraphBreak()` between the pieces — this keeps the destination formatting the comment is protecting *and* the line structure. Then set the caret from the last returned pointer instead of `GetPositionAtOffset(text.Length)`, which is wrong as soon as breaks are involved.

**Fix risk** Low-Medium; worth a test for a trailing newline and for a paste into an empty document.

---

### 10. `Grid.Of` is unbounded in span area: a crafted table hangs or exhausts memory
**Severity** High · **Confidence** Likely (limits measured; the full hang not executed) · **Category** A / F
**Location** `TableCommands.cs:897-903` (the `RowSpan` × `ColumnSpan` claim loops); siblings `TableCommands.cs:875-914` (`Grid.Of`), `:1042-1052` (`Claim` growing `_occupied`), `:1039-1040` (`Taken`), and every entry point: `:126`, `:188`, `:263`, `:317`, `:438`, `:508`, `:769`, `:800`.

**What is wrong** Each cell claims `RowSpan × ColumnSpan` squares, with the lists grown to fit. Nothing caps the product, and nothing caps the resulting grid against `MaxRows`/`MaxColumns` (`:35-38`), which are enforced only when *inserting*. WPF's own validation allows spans up to 1000 in each direction, and `FlowBuilder.cs:384-385` passes a file's values through with only `Math.Max(1, …)`.

**How it fails** Open a .docx whose table has cells with `RowSpan`/`ColumnSpan` near 1000 — one cell alone claims a million squares; a few dozen such cells push `_occupied` into hundreds of megabytes of `List<TableCell?>` and the claim loops into the tens of billions of iterations. Right-clicking in that table, or merely having made a cell drag earlier (finding 11), runs `Grid.Of` on the UI thread: the window stops responding with no progress indication and no way to cancel.

**Evidence**
```
D ColumnSpan=1000 -> ACCEPTED
D ColumnSpan=1001 -> THREW ArgumentException
D RowSpan=1000    -> ACCEPTED
```
so 1000 × 1000 per cell is reachable, and `Claim` has no ceiling of its own.

**Recommended fix** Clamp inside `Grid.Of`: `Math.Clamp(cell.RowSpan, 1, MaxRows)` and `Math.Clamp(cell.ColumnSpan, 1, MaxColumns)` when claiming, and stop claiming past `MaxRows`/`MaxColumns`. The grid is a layout aid, so clamping it cannot lose document content. Clamping the spans on import as well would be better still.

**Fix risk** Low. A table that exceeds the limits is already outside what the app claims to support (Section 7.5).

---

### 11. A finished cell drag keeps overriding later keyboard selections, and rebuilds the table grid on every command requery
**Severity** Medium · **Confidence** Confirmed (behaviour, by reading) / Likely (the per-requery cost) · **Category** K / Optimization
**Location** `TableCommands.cs:762-770` (the drag branch of `SelectedCells`); siblings `:718-727` (the `ConditionalWeakTable` and `DragCorners`), `:730-738` (`BeginDrag`), `:741-749` (`EndDrag`), `:413-414` (`CanMerge`), `MainWindow.xaml.cs:407` (bound as a **CanExecute** predicate), `EditorView.xaml:56-57` (the mouse wiring).

**What is wrong** `From`/`To` are only ever reset by the next mouse-down. Nothing clears them when the selection changes by keyboard, when the table is edited, or when the merge they describe has already happened. `SelectedCells` prefers them over WPF's actual selection whenever they differ.

**How it fails** (a) Drag-select two cells, then extend or change the selection with Shift+arrows or Ctrl+A, then Table ▸ Merge Cells: it merges the two cells from the stale drag, not what is selected and highlighted. (b) `CanMerge` is a CanExecute handler, and WPF requeries CanExecute after every input event — so from the first multi-cell drag onward, every keystroke anywhere in the document runs `Grid.Of` over the whole table (`:769`). On a large table that is a full grid rebuild per keypress, which is exactly the per-keystroke work Section 2.1 forbids.

**Evidence** `BeginDrag` (`:736-737`) is the only writer of `From`; `EndDrag` only writes `To`. No other code path clears either — confirmed by grepping the file for `Drags` (three uses: `:734`, `:745`, `:762`). The CanExecute binding is `MainWindow.xaml.cs:407`.

**Recommended fix** Timestamp or invalidate the corners: clear them in a `SelectionChanged` handler that did not originate from the drag, or store the `Selection.Start`/`End` offsets alongside the corners and ignore the drag when the current selection no longer matches. For the cost, make `CanMerge` cheap — it only needs "are two or more cells selected", which can be answered from the corners and `CellAt` without building a grid.

**Fix risk** Low-Medium. The drag-corner mechanism exists for a real reason (documented at `:704-716`); the fix must not reintroduce the whole-row widening it was built to defeat.

---

### 12. Bold/underline toggles wipe the other decoration across a mixed selection
**Severity** Medium · **Confidence** Confirmed (by reading) · **Category** B / K
**Location** `FormatCommands.cs:71-78` (`ToggleStrikethrough` reading `existing`); siblings `FormatCommands.cs:80-87` (applies the rebuilt collection to the whole selection), `FormatCommands.cs:101-114` (`SetUnderline`, the same shape).

**What is wrong** `GetPropertyValue` returns `DependencyProperty.UnsetValue` for a selection with mixed decorations. `as TextDecorationCollection` turns that into null, `?? []` turns it into "no decorations", and the rebuilt collection is then applied uniformly over the entire selection — so whatever the mixed values were is overwritten, not merged.

**How it fails** Select a sentence in which one word is underlined and press Strikethrough: the whole sentence gets strikethrough **and the underline disappears**. Mirror image for Underline over a part-struck selection. The comment at `:104` ("Keep strikethrough; replace whatever underlines were there") states the intent that the mixed case defeats.

**Recommended fix** Handle `UnsetValue` explicitly: when the selection is mixed, apply per-run — walk the runs (there is already a `RunsIn` helper at `:931-947`) and rebuild each run's own collection from its own value.

**Fix risk** Medium; per-run application changes run splitting, so it wants a test that a part-formatted selection keeps the parts it should.

---

### 13. Change Case re-cases run by run, and mutates ranges while holding pointers into them
**Severity** Medium · **Confidence** Likely · **Category** B / A
**Location** `FormatCommands.cs:440-450`; siblings `FormatCommands.cs:458-466` (`Recase`), `:468-487` (`ToSentenceCase`), `:931-947` (`RunsIn`), `:949-951` (`MaxPointer`/`MinPointer`).

**What is wrong** Two problems in one loop. (a) Title and Sentence case are computed **per run**, but a run boundary is a formatting boundary, not a word boundary. (b) `range.Text = …` replaces content; WPF may drop and recreate the `Run` element, yet the loop keeps iterating a snapshot of the old `Run` objects and calls `run.ContentStart`/`ContentEnd` on them in later iterations.

**How it fails** (a) "**He**llo there" with the first two letters bold is two runs; Title Case yields "HeLlo There" — each run title-cased from its own first character. Sentence case restarts the capital at every run boundary too. (b) After the first assignment the remaining snapshot runs may no longer be in the tree, so `MaxPointer`/`MinPointer`'s `CompareTo` can throw, taking the keystroke out with an unhandled exception. I did not get this one to throw in a harness, so I am calling the crash Likely and the wrong casing Confirmed-by-reading.

**Recommended fix** Compute the cased string **once** over the whole selection, then write it back run by run by slicing the precomputed string at the run offsets — which preserves both the per-run formatting the comment at `:437-439` wants and the cross-run word boundaries. Re-resolve each run's pointers from the selection on each iteration rather than from a stale snapshot, or iterate backwards so earlier pointers stay valid.

**Fix risk** Medium. Length-changing case conversions need care when slicing; cover a part-bold word with a test.

---

### 14. The "are you sure" dialog for a dangerous link shows a truncated address
**Severity** Medium · **Confidence** Confirmed (by reading) · **Category** K / security
**Location** `LinkSupport.cs:435-436` (`Shorten`); siblings `LinkSupport.cs:368-373` (the confirmation text and its rationale), `:383` (`Process.Start` with the **full** `uri`), `:356` and `:396` (the other two `Shorten` uses).

**What is wrong** The security rationale at `:367-369` is explicit — the full address is shown precisely because link text and target "can say completely different things, and that is exactly how a document talks someone into opening something". But `Shorten` cuts the displayed address at 200 characters while `Process.Start` receives the whole thing. The user is asked to approve a prefix.

**How it fails** A hostile document carries a non-http scheme whose first 200 characters are an innocuous-looking path and whose payload is in the tail (a long query string, an `ms-` handler's parameters). The dialog shows the benign head and "…"; the user clicks Yes; Windows is handed the full string. The truncation defeats the control it is part of. The remark at `:430-433` justifies truncation by the dialog growing off-screen, which is a real concern — but the answer is to show the address in a way that stays readable, not to hide the part that matters.

**Recommended fix** Show the whole target in a scrollable/wrapped control, or at minimum show the scheme, host and the **total length** plus both ends (`head … tail`) so the suffix cannot hide. Strip or escape control characters before display as well — nothing currently does, and `Shorten` is also used for the "not an address Windows can open" message at `:356`, where the string is arbitrary document text.

**Fix risk** Low-Medium: a custom dialog instead of `MessageBox.Show`, or a carefully formatted message. The decision logic in `Judge` (`:335-346`) is sound and should not change.

---

### 15. Enter on an empty nested list item calls the command this file documents as doing nothing to lists
**Severity** Medium · **Confidence** Likely · **Category** B (code contradicts its own documentation) / K
**Location** `ListCommands.cs:398` (`EditingCommands.DecreaseIndentation.Execute`); sibling and contradiction: `ListCommands.cs:79-86`, which says of `IncreaseIndentation`/`DecreaseIndentation`: "That command reports it can execute and then does nothing to a list … What it would do instead is widen the paragraph's margin, which looks like an indent until the file is saved and the list turns out to be flat."

**What is wrong** `Indent`/`Outdent` were written by hand against `List`/`ListItem` precisely because the WPF indentation commands do not re-nest lists. `EndListOnEmptyItem` then reaches for the rejected command for the nested case, while the class has a working `OutdentOne` (`:258-274`) sitting right there.

**How it fails** Press Enter on an empty item at nesting level 2 to walk back out one level, which is what the remark at `:357-361` promises. The item stays at level 2; only its margin changes. The key is reported handled (`:418` returns true, and `EditorView.xaml.cs:335` sets `e.Handled`), so Enter does not start a new paragraph either — the keystroke is swallowed and the user sees nothing happen. I am calling this Likely rather than Confirmed because I did not drive a live WPF list through the command; the file's own documented finding is the evidence.

**Recommended fix** Call `OutdentOne(item)` (with the `Caret` save/restore that `Outdent` uses at `:110`/`:118`), falling back to the current behaviour only if it returns false.

**Fix risk** Low. If the comment at `:79-86` is actually wrong about `DecreaseIndentation`, that is worth knowing too — but then the comment should go, since it is currently steering readers away from a command the same file depends on.

---

### 16. Every Tab in a list rewrites every list in the outermost list, contradicting the comment that says it does not
**Severity** Medium · **Confidence** Confirmed (by reading) · **Category** Optimization / B
**Location** `ListCommands.cs:504-517` (`ListsAround`) and `:488-498` (`FixMarkers`); siblings `:519-536` (`WithDescendants`), `:538-551` (`Outermost`), `:321-325` (`SelectedItems` doing the same walk with two `TextPointer.CompareTo` calls per item). The claim it contradicts: `:484-487` — "The whole document is not walked: only the lists around the selection … walking a 300-page document on every Tab would be felt."

**What is wrong** `Outermost` climbs to the **top-level** list, and `WithDescendants` then enumerates that entire list and everything nested in it. When the document is one long list — a 300-page bulleted document is the stated worry — "the lists around the selection" *is* the whole document. `FixMarkers` then assigns `MarkerStyle` to every one of them, including the overwhelming majority that did not change, each assignment invalidating layout.

**How it fails** Tab or Shift+Tab in a long list becomes proportional to the list, not to the selection: a visible pause on every press, plus `SelectedItems` performing two pointer comparisons per item on the same walk. Exactly the per-keystroke whole-document work Section 2.1 forbids, in the place where the author believed they had avoided it.

**Recommended fix** Climb only as far as the affected subtree: start from the item's own `List` and its parent chain up to the nearest common ancestor of `Selection.Start` and `Selection.End`, not to the document root. Skip the assignment when `list.MarkerStyle` already equals the computed marker.

**Fix risk** Low. Worst case a nested marker is missed on an unusual selection; the equality check alone is free and safe.

---

### 17. Restart and Continue Numbering throw the caret to the top of the document
**Severity** Medium · **Confidence** Likely · **Category** K
**Location** `ListCommands.cs:461-467` (`ContinueNumbering` moving items) and `:650-654` (`SetStart` moving items); the mechanism they fail to use: `ListCommands.cs:173-208` (`Caret`), used correctly at `:110`/`:118` and `:145`/`:163`.

**What is wrong** The `Caret` record exists because — in this file's own words (`:176-181`) — "Taking a ListItem out of one collection and adding it to another invalidates every TextPointer inside it, and WPF then drops the caret at the start of the document." `ContinueNumbering` and `SetStart` do exactly that move, and neither saves or restores the caret.

**How it fails** Right-click a list item in the middle of a long document, choose Restart Numbering or Continue Numbering; the numbering changes and the view jumps to the top of the file, losing the user's place. Likely rather than Confirmed because I did not drive the live command, but the move is identical to the one the `Caret` remark documents.

**Recommended fix** Wrap both bodies with `var caret = Caret.Of(editor); … caret.Restore(editor);` inside the existing change blocks.

**Fix risk** Low — the identical pattern is already proven in `Indent`/`Outdent`.

---

### 18. Three recursive document walkers have no depth cap
**Severity** Medium · **Confidence** Likely · **Category** A (crash)
**Location** `FormattingMarks.cs:399-447` (`Paragraphs`, recursing through `List` `:410-419`, `Table` `:421-436`, `Section` `:438-444`); siblings `SpellSupport.cs:349-396` (the same walker, duplicated) and `ListCommands.cs:519-536` (`WithDescendants`).

**What is wrong** Answering the coordinator's question directly: **there is no cap in any of the three.** No depth parameter, no counter, no guard. `ListCommands.MaxLevel = 8` (`:34`) bounds only what a *user* can create by pressing Tab (`:227-232`); it does not bound what a file can contain, and `WithDescendants` does not consult it. The `FormattingMarks` and `SpellSupport` walkers are nested-iterator recursion, so each level costs stack frames on every `MoveNext`, making them *more* fragile than plain recursion, not less.

**How it fails** Same class as the two Core walkers already proven to die at 2,000–4,000 levels: a deeply nested table or list from a crafted file produces an uncatchable `StackOverflowException` that kills the process with every unsaved tab. Triggers: turning on formatting marks (`Paragraphs`), Format ▸ Styles touching a Code paragraph (`MarkCodeParagraphs`), or pressing Tab in a list (`WithDescendants`). I rate this Likely rather than Confirmed because `FlowBuilder.BuildBlocks` (`FlowBuilder.cs:400`) is itself uncapped and would very likely overflow first, while **building** the document — so the editor walkers may never get the chance. That makes them latent rather than harmless: the moment the build path is capped, these become the next overflow.

**Recommended fix** Give each a `depth` parameter with an explicit cap (`ListCommands.MaxLevel` for lists; a documented constant for blocks) and stop descending past it. Also worth noting: `FormattingMarks.Paragraphs` and `SpellSupport.Paragraphs` are the same 48-line walker written twice — one copy, capped once, in a shared helper.

**Fix risk** Low. Content below the cap is not displayed as marks or spell-checked, which is strictly better than a process kill.

---

### 19. Resizing a picture cannot be undone, although the comment says it can
**Severity** Medium · **Confidence** Likely · **Category** B (comment contradicts code) / K
**Location** `ImageSupport.cs:510-526` (`Done`); the claim it fails: `:500-509` — "Re-applying the final size inside a change block is what makes one Ctrl+Z put the picture back."

**What is wrong** The same remark correctly states that "a RichTextBox records nothing for a property set on a UIElement it merely hosts". `Done` reads the **already-final** `Width`/`Height` (`:512-513`) and writes those same values back inside `BeginChange`/`EndChange`. Assigning a value to itself is not a change, and even if the change block recorded it, the pre-drag size was overwritten during `Drag` (`:495-496`) and is gone.

**How it fails** Drag a picture's corner handle to resize it, decide against it, press Ctrl+Z. Nothing comes back — or an unrelated earlier edit is undone instead, which is worse. `_startWidth`/`_startHeight` (`:412-413`) hold the original size and are discarded.

**Recommended fix** Record the before-and-after explicitly: capture `_startWidth`/`_startHeight` at `DragStarted` (already done), and in `Done` set the image back to the start size, then apply the final size inside the change block — or register a custom undo unit. If neither is practical, delete the misleading remark and document the limitation in the user guide's Known limitations, which is where this project already puts honest gaps.

**Fix risk** Medium; undo semantics around hosted UIElements are fiddly, and a half-fix that produces a *wrong* undo is worse than none.

---

### 20. Static adorner fields keep a closed tab's editor and document alive
**Severity** Medium · **Confidence** Confirmed (by reading) · **Category** F (resources) / O
**Location** `ImageSupport.cs:391-392` (`private static ResizeAdorner? _adorner; private static Image? _adorned;`); siblings `:355-376` (`UpdateHandles`), `:379-389` (`Remove`), `:409` (`ResizeAdorner._editor` holding the `RichTextBox`), `EditorView.xaml.cs:299` (called per selection change).

**What is wrong** The adorner state is process-global, not per editor. `ResizeAdorner` holds `_image` and `_editor`, so while `_adorner` is set, the static field transitively pins an `Image`, its `RichTextBox`, and through it the whole `FlowDocument`.

**How it fails** Click a picture in a tab (handles appear), then close the tab. Nothing calls `Remove()` on that path — `TabManager.cs:167` and `MainWindow.xaml.cs:1166` detach the paste filter but not the handles — so the closed document, its images and its byte store stay in memory until the user happens to click a picture in another tab. With several large documents opened and closed, the process footprint simply does not come back down. It is also a latent cross-tab bug: one static pair of fields for N editors.

**Recommended fix** Key the adorner off the editor (a `ConditionalWeakTable<RichTextBox, ResizeAdorner>`, as `TableCommands.Drags` already does at `:718-720`), and call `ImageSupport.Remove()` on the tab-close path alongside `PasteFilter.Detach`.

**Fix risk** Low.

---

### 21. The per-document image store only ever grows
**Severity** Medium · **Confidence** Confirmed (by reading) · **Category** F
**Location** `ImageSupport.cs:240-253` (`Store`); siblings `:236-238` (the `ConditionalWeakTable`), `:125` (`Tag = Store(...)`), `:256-257` (`DistinctImageCount`).

**What is wrong** Bytes are added on insert and never removed on delete. The `ConditionalWeakTable` keyed on `FlowDocument` releases everything when the *document* dies (and the remark at `:230-234` is right that this is the good part), but within one long editing session nothing is reclaimed.

**How it fails** Insert a 20 MB photo, decide against it, delete it, repeat with five more: all six remain in the dictionary for the life of the document. The user sees memory climb with no visible cause, and the only remedy is closing the tab. Undo requires the bytes to survive a delete, so a naive fix would be wrong — but unbounded retention is not the only alternative.

**Recommended fix** Sweep on save (or on a cheap idle hook): walk the document's `Image.Tag` payloads and drop store entries no longer referenced, keeping entries newer than the undo depth. Alternatively hold the values weakly, since the live `Image.Tag` is the real owner.

**Fix risk** Medium — getting this wrong breaks undo of an image delete, so the sweep must respect the undo stack.

---

### 22. Ctrl+K just after a link silently retargets that link instead of making a new one
**Severity** Medium · **Confidence** Confirmed (by reading) · **Category** K
**Location** `LinkSupport.cs:106` (`if (LinkAt(editor) is { } existing)`); siblings `:30-38` (`LinkAt` probing both ends), `:50-66` (`Containing`, which also returns the link *adjacent* to the pointer), and the rationale at `:43-48`.

**What is wrong** `Containing` deliberately treats "caret immediately beside a link" as "in the link" so that Edit Link and Remove Link are not greyed out right after creating one — a sound decision for those two commands. `InsertOrEdit` reuses the same probe for the *insert* decision, so "beside" is also treated as "edit" there.

**How it fails** Type a link, press Space, press Ctrl+K to add a second link: the dialog opens pre-filled with the first link's target (`Current`, `:72-84`), and OK **retargets the first link** and rewrites its text (`Retext`, `:169-186`, clears and replaces its inlines). The first link's display text is destroyed and no new link appears. There is no message; the user has to notice the earlier text changed.

**Recommended fix** Have `InsertOrEdit` use a strict containment test (the ancestor walk at `:52-58` only, without the two `GetAdjacentElement` fallbacks), keeping the permissive probe for `LinkAt` as used by Edit/Remove/Open. A separate `ContainingStrict` helper is the smallest change.

**Fix risk** Low. Confirm that "caret inside the link, Ctrl+K" still edits rather than nests a link.

---

### 23. The custom dictionary is always written as en-US, so added words are ignored in every other language
**Severity** Medium · **Confidence** Confirmed (by reading) · **Category** B / K
**Location** `SpellSupport.cs:239` (`var lines = new List<string> { "#LID 1033" };`); siblings `:234-243` (`Write` and its comment, "1033 is en-US … a file without it is ignored in silence"), `:159-172` (`AddToUserDictionary`), `:264-288` (`AttachUserDictionary`), `:100-108` (`SetLanguage`, which honours any configured language).

**What is wrong** The language tag in the `.lex` header is hardcoded while the spell-check language is configurable, and the code comments show the author knew Windows uses that header to decide which language the dictionary belongs to.

**How it fails** A user running with `language: "de-DE"` right-clicks a flagged word and picks Add to Dictionary. The word is written to `user-dictionary.lex`, the file is detached and reattached (`:170-171`), and the word is still flagged — because Windows reads `#LID 1033` and files it under English. Nothing reports a failure. The feature is silently inert for every non-English user.

**Recommended fix** Derive the LCID from the configured language (`CultureInfo.GetCultureInfo(language).LCID`) and write that; keep one `.lex` per language, named for the tag, and attach the matching one. Falling back to 1033 only when the tag cannot be resolved.

**Fix risk** Low-Medium. Existing `.lex` files keep working; a migration is not strictly needed since the words simply move to the right dictionary when rewritten.

---

### 24. The status bar's line number counts only top-level blocks, and is wrong inside lists and tables
**Severity** Medium · **Confidence** Confirmed (by execution of the same `NextBlock`/`Blocks` semantics) · **Category** B / Optimization
**Location** `EditorView.xaml.cs:533-554` (`CaretLineAndColumn`); sibling `:448` (its only caller, in the throttled readout).

**What is wrong** The loop iterates `EditorBox.Document.Blocks` — top-level blocks only — looking for the caret's paragraph by reference (`:542-550`). A paragraph inside a `ListItem`, a `TableCell` or a `Section` is never in that collection, so the loop runs to completion and `line` ends as "number of top-level blocks + 1".

**How it fails** Put the caret in any bullet or any table cell: the status bar reports a line number that is not the caret's line and does not change as the caret moves within the structure. On a document that is mostly one big list, it reports the same wrong number everywhere. Secondary: this is an O(top-level blocks) scan on every selection readout — throttled to 50 ms, but on a 300-page document it is still a whole-document walk several times a second while arrowing around.

**Evidence** Same mechanism proven in finding 3 — `Pa.NextBlock = <null>`, and the list's paragraphs are reachable only through `List.ListItems`, never through `Document.Blocks`.

**Recommended fix** Count with a pointer walk from `Document.ContentStart` to the caret, counting paragraph starts and `LineBreak`s — which also makes the "counts hard line breaks" half of the doc comment (`:527-532`) true, since the current code never counts a `LineBreak` at all. Cache the result against the caret's offset to keep the readout cheap.

**Fix risk** Low.

---

### 25. The 2-second regex cap is per paragraph, not per search
**Severity** Medium · **Confidence** Likely · **Category** B / K
**Location** `FindEngine.cs:38` (`RegexTimeout`) and `:395` (passed to the `Regex` constructor); siblings `:413-438` (`RegexMatchesIn`, called once per unit), `:111-123` (the loop over units), and the claim at `:37` — "The 2-second cap Section 6.10 puts on a regular expression."

**What is wrong** `RegexMatchTimeout` applies to each individual `Matches` call. `All` calls it once per `Unit`, and a Unit is one paragraph or cell (`:490-494`), so total time is bounded by 2 s × unit count, not by 2 s.

**How it fails** A catastrophically backtracking pattern — `(a+)+b` is the classic — against a long document means the UI thread is blocked for 2 seconds **per paragraph**. On a 1,000-paragraph document that is over half an hour of an apparently hung window, with the cap "working" the whole time. Section 6.10's intent (the user gets their app back after 2 seconds) is not delivered.

**Recommended fix** Start a `Stopwatch` in `All` and give each `Regex` call the remaining budget (`RegexTimeout - elapsed`), throwing `BadPatternException` once the total is spent. The existing catch at `:431-435` and its message already handle the user-facing half correctly.

**Fix risk** Low.

---

### 26. Tab and Shift+Tab are swallowed when the list command declines to act
**Severity** Low · **Confidence** Confirmed (by reading) · **Category** K
**Location** `ListCommands.cs:125` and `:170` (`return true` regardless of whether anything changed); siblings `:220-225` (first-item early return), `:227-232` (`MaxLevel` early return), `EditorView.xaml.cs:324-331` (`e.Handled` taken from the return value).

**What is wrong** `Indent`/`Outdent` return true whenever the selection contained list items, not whether they did anything. `IndentOne` returns silently for the first item of a list and at `MaxLevel`.

**How it fails** Press Tab on the first bullet of a list: nothing indents (which matches Word), **and** no tab character is inserted, and nothing says why. Same at nesting level 8. The key appears dead. Minor, but it is the kind of silent nothing the brief asks about.

**Recommended fix** Have `IndentOne`/the loop report whether any item moved, and return that, so an untouched Tab falls through to its normal behaviour — or show a brief status-bar note at `MaxLevel`, since that limit is a real constraint worth explaining.

**Fix risk** Low; check that falling through does not insert a tab where Word would not.

---

### 27. Delete Column can leave a row with no cells, and can desync the column definitions
**Severity** Low · **Confidence** Likely · **Category** B
**Location** `TableCommands.cs:335-357` (`DeleteColumn`); siblings `:350` (`row.Cells.Remove(target)` with no empty check), `:354-357` (the guarded `table.Columns.RemoveAt`), `:920-930` (`CellCovering`, which returns null for a row with no cells).

**What is wrong** Nothing prevents removing a row's last cell, and `table.Columns` is only trimmed when `column < table.Columns.Count` — but WPF tables routinely have fewer `TableColumn` entries than actual columns, so the collections drift apart.

**How it fails** In a table whose rows have unequal cell counts because of merges, Delete Column can leave an empty `TableRow` that renders as nothing and that `CellCovering` can never find again (it derives the row index from `row.Cells[0]`), so later column operations skip that row permanently. The table is quietly malformed in the saved file.

**Recommended fix** After removing, if `row.Cells.Count == 0` remove the row itself (or insert a placeholder cell). Rebuild `table.Columns` from the grid width after any structural change rather than index-patching it.

**Fix risk** Low-Medium; removing rows during a column delete needs a test with merged cells.

---

### 28. Guards written as "reject the bad range" let NaN and infinity through
**Severity** Low · **Confidence** Confirmed (by execution; currently shielded by callers) · **Category** O / B
**Location** `FormatCommands.cs:367` (`if (sizePt is < MinSizePt or > MaxSizePt) return;`); siblings `FormatCommands.cs:510` (`if (multiple <= 0) return;` in `SetLineSpacing`), `EditorView.xaml.cs:87-88` (`Math.Clamp` + the `Math.Abs(...) < 0.001` early return in the `Zoom` setter).

**What is wrong** Every comparison against NaN is false, so a negative test never rejects it. `SetFontSize(NaN)` would reach `ApplyPropertyValue(FontSizeProperty, NaN)`, which throws (finding 2's evidence block). `Math.Clamp(NaN, …)` returns NaN, and the `Math.Abs(NaN - _zoom) < 0.001` early return does not fire, so a NaN zoom would be written to the `ScaleTransform` — which WPF accepts silently, corrupting the paper's layout with no exception to point at.

**Evidence**
```
H1 Math.Clamp(NaN, 0.5, 4.0) = NaN
H2 Math.Abs(NaN - 1.0) < 0.001 = False   (the early return does NOT fire)
H3 ScaleTransform.ScaleX = NaN -> ACCEPTED
```
Reachability today: `SizePicker.CommitTypedValue` (`SizePicker.xaml.cs:87`) uses a *positive* range test, which correctly rejects NaN, and `System.Text.Json` rejects `"NaN"` for a `double` by default, so `Settings.Zoom` cannot carry one. So these are latent, not live — but they are latent only because of code in other files.

**Recommended fix** Invert the tests into positive assertions: `if (!(sizePt >= MinSizePt && sizePt <= MaxSizePt)) return;`, `if (!(multiple > 0)) return;`, and `if (!double.IsFinite(value)) return;` at the top of the `Zoom` setter. Same shape, NaN-safe.

**Fix risk** Very low.

---

### 29. Small things worth one line each
**Severity** Low / Info · **Confidence** Confirmed (by reading) · **Category** D / F / N / Optimization

- **A guard that can never fail.** `ImageSupport.cs:204-208`: `var width = editor.Document.PageWidth;` then `if (double.IsNaN(width) || width <= 0)`. `FlowDocument.PageWidth` is **never assigned anywhere in `src/`** (grep: the only hit is this read), so it is always NaN and the fallback branch is the only branch. Measured: `K1 Document.PageWidth = NaN`. The read and the test are dead weight that reads as live logic — the same shape as the `DocxReader` `CanSeek` finding. Delete the read, or set `PageWidth` deliberately.
- **A computed result thrown away.** `FormattingMarks.cs:179`: `AdoptInk(foreground);` discards the return value that `:106-110` documents as "says whether anything changed". Either use it to skip a redundant repaint or make the method `void`.
- **A documented null that cannot happen.** `TableCommands.cs:1022-1037`: `Bounds` is documented "or null when they do not make one", but it returns null only when *no* cell is in the grid — never for a non-rectangle. `Merge` (`:440-443`) relies on that null as its "only a rectangle can be merged" rule (`:421-425`). The rule holds today only because `SelectedCells` always hands it a bounding box; the stated check does not exist.
- **Allocation inside paint and inside per-cell loops.** `FormattingMarks.cs:478`, `:482`, `:500` allocate a `Pen` per space and per tab mark, inside `OnRender`; `TableCommands.cs:610` and `:844` allocate an unfrozen `SolidColorBrush` per cell (up to 32,000 for a maximum table), and `:568-570` likewise. Hoist to static frozen instances.
- **The glyph caches never shrink.** `FormattingMarks.cs:60-62`: dictionaries keyed by exact `double` font size, cleared only when the ink brush changes (`:133-134`). Bounded by distinct sizes, so small — but they survive document replacement.
- **`BoxOf` checks only `Top` for NaN.** `FormattingMarks.cs:391`: `rect.IsEmpty || double.IsNaN(rect.Top)`. A NaN `Width` would propagate through `Math.Max(at.Width, 3)` at `:473` into a NaN draw point. Check the whole rect.
- **The paste filter is attached twice per document.** `EditorView.xaml.cs:187` (`ReattachToNewDocument`) and `MainWindow.xaml.cs:168` (`WireView`) both call `PasteFilter.Attach` on the *same* `RichTextBox`. `DataObject.AddPastingHandler` attaches to the control, not the document, so the remark at `EditorView.xaml.cs:177-181` ("anything attached to the old one goes with it: the paste filter's handler") is incorrect, and handlers accumulate one per file opened. Harmless today because `OnPasting` is idempotent, but it is a growing handler list and a false comment. (The security control itself **is** in place from the first document — I checked, because the alternative would have been critical.)
- **`SpellSupport.Length` materializes the whole document as a string** (`:346-347`) just to compare a length, from `IsTooLarge` ← `Enable`. On a 300-page document that is a multi-megabyte allocation on a path that runs right after the first frame.
- **`TableOf` throws from query paths.** `TableCommands.cs:819-821` throws `InvalidOperationException` when a cell has no row above it; it is called from `SelectedCells` ← `CanMerge` ← a **CanExecute** handler, where an exception is an unhandled crash during a routine command requery. Returning null and letting callers decline would be safer.
- **`LinkSupport.Remove` can drop text on the floor.** `:280` and `:283` use `inlines?.` — if `SiblingInlines` is null, the inlines have already been removed from the link at `:275` and are then never re-inserted, silently deleting the link's text. Capture and guard before the loop.

**Fix risk** All low and independent.

---

## Checked and clean

Things I specifically tried to break and could not:

- **The NaN-margin audit the coordinator asked for, in full.** Every read/compare/arithmetic on a margin, padding or spacing value in this batch, with its verdict: `FormatCommands.Round` `:686-687` — **FAILS**, see finding 4 (the only one). `FormatCommands.Same` `:697-701` — safe, handles `IsNaN(x) && IsNaN(y)` explicitly and documents why. `SetSpacing` `:537-542`, `SetIndents` `:558-563`, `ApplyParagraph` `:730-736` — safe: they copy the untouched NaN edges straight through, and WPF accepts a partly-NaN `Thickness` (`A5 … ACCEPTED`), so "auto" survives on the edges the user did not set. `Look`'s `LineSpacing` `:667-672` and `EditorView.ReadFormatState` `:471-473` — safe: `LineHeight > 0` and `is > 0` are both false for NaN, which is the wanted answer, and the division is guarded by both operands being positive. `ApplyStyleToParagraph` `:834-838` — writes a fresh `Thickness`, no NaN read (it has a different problem, finding 2). `ApplyParagraph`'s line-spacing branch `:748` — explicit `double.IsNaN(spacing)` check, correct. `TableCommands.HasBorders` `:832` (`BorderThickness.Left > 0`) — safe; `BorderThickness` disallows NaN, and false would be the harmless answer anyway. `TableCommands.NewCell` `:838`, `Insert` `:55`, `ListCommands.IndentOne` `:242-244`, `SetStart` `:646-647`, `EditorView.ApplyPageView` `:249`/`:255` — constants or straight copies, no comparison. `ImageSupport.AvailableWidthPt` `:206` — explicit `IsNaN` guard (dead, finding 29, but correct). `ImageSupport.Current` `:528-529` — explicit `IsNaN` guard, correct for `Image.Width`'s NaN default. `ImageSupport.Drag` `:479` — `_startWidth > 0 && _startHeight > 0` correctly excludes NaN before dividing. `FormattingMarks.Glyph` `:515` — `is > 0 and < 400 ? … : 11` correctly falls back for NaN. `FormattingMarks.DrawTab` `:494` — `Math.Abs(next.Top - at.Top) < 1` is false for NaN, falling back to the stub, which is the right branch by luck rather than design.
- **The 1-inch page margins survive, and `ApplyPageView` works.** I nearly filed this as critical: in an unhosted control, a layout pass resets `Document.PagePadding` from `96,96,96,96` to `5,0,5,0` (`M3`). In a real hosted `Window` — which is how the app runs — it survives, and the ground truth confirms it: `N2 PagePadding after layout = 96,96,96,96`, `N3 first character's rect.Left = 96.0 DIP (1.00 in)`. The unhosted result is an artifact of my harness, not a defect. Worth recording so the next inspector does not re-raise it.
- **`FormattingMarks`' budget cannot be bypassed, and the visible range does not silently degrade.** `MarkInside` checks `used >= budget` at the top of every iteration (`:239-244`) *and* bounds the per-character loop with `used + i < budget` (`:264`), and `Paint` stops drawing per-character marks once the budget is spent (`:215-220`). The zero-length-run case steps by context rather than by zero (`:257-261`), so the loop cannot spin. `VisibleText` (`:347-377`) degrades to the whole document only when there is genuinely no viewport or when `TransformToVisual` throws — both documented, and the budget is the backstop for exactly that. The budget and the visible-range logic are sound; the problem with this class is finding 1, which is outside it.
- **The paste filter's security control is live from the first document.** I expected a hole here — `EditorView` calls `Attach` only in `ReattachToNewDocument`, so a never-opened new tab looked unprotected — but `MainWindow.WireView:168` attaches per view at creation. XAML is downgraded to RTF or plain text on every tab.
- **Find's stale-pointer risk is handled.** `FindEngine.Show` (`:203-217`) dereferences `TextPointer`s that could be stale after an edit, but every caller re-runs `TryFindAll` immediately beforehand (`MainWindow.Tools.cs:137`, `:191`, `:224`), and `ReplaceCurrent` re-finds after replacing (`:242`) with the comment to match. `ReplaceAll` iterating backwards (`FindEngine.cs:273`) is correct for shifting pointers.
- **`BeginChange`/`EndChange` balance.** Every one of the 24 pairs in this batch is `try`/`finally` — `FormatCommands` `:98`, `:242`, `:434`, `:515`, `:532`, `:553`, `:714`, `:777`, `:880`; `TableCommands` `:78`, `:133`, `:197`, `:266`, `:331`, `:386`, `:447`, `:516`, `:562`, `:598`; `ListCommands` `:40`, `:57`, `:106`, `:141`, `:392`, `:638`; `FindEngine` `:238`, `:265`; `ImageSupport` `:133`, `:315`, `:515`; `PasteFilter` `:90`; `FormatPainter` `:105`. An exception in the body cannot leave an undo unit open. I found no nested Begin/End: the one place that could nest (`MoveToNextCell` calling `InsertRow` at `TableCommands.cs:657`) is outside any change block of its own. The `_formatReadoutQueued` guard (`EditorView.xaml.cs:282-293`) is cleared as the first statement of the callback, so an exception in the readout cannot wedge it off permanently.
- **No dead code.** I grepped `src/` **and all `.xaml`** and `tests/` for every member I suspected: `LastPaintWasFull`, `LastMarkCount`, `MarksOverlay`, `Deactivated`, `MarkCodeParagraphs`, `DistinctImageCount`, `NaturalSize`, `ImageProperties`, `RemoveConflictingBuiltInBindings`, `CountWords`, `Describe`, `NoLanguageTag`, `PasteFilter.Detach`. All are reached — several only from tests, but each is documented as such at its declaration (e.g. `EditorView.xaml.cs:144`, `ImageSupport.cs:255`). The context-menu commands in `EditorView.xaml:69-117` are all bound in `MainWindow.BindCommands`. Nothing in this batch is half-wired.
- **Startup path.** Nothing in `EditorView`'s constructor does real work beyond `InitializeComponent`, creating a stopped timer, a tiny `InputBindings` scan and setting properties; spell check is correctly deferred to after the first frame (`SpellSupport.cs:52-55`, honoured by `MainWindow`). The one startup hazard is finding 1, which only fires when the marks setting is on.
- **`FormatPainter`** — I tried to desync `IsActive`/`IsSticky` across `Pick`/`Paint`/`Cancel` and could not; `Paint` on an empty selection correctly returns without cancelling, so the painter waits for a selection rather than being consumed.

## Not verified

- **Finding 7 (decompression bomb)** — I did not generate a multi-gigapixel image and watch the process die; the absence of any pixel-dimension check and of `OutOfMemoryException` in the catch filter is from reading. A 1 MB 50,000 × 50,000 PNG fed to `ImageSupport.Insert` would settle it.
- **Finding 10 (`Grid.Of` blow-up)** — I measured that WPF permits spans up to 1000 and that the claim loops are uncapped, but did not build a hostile table and time it. A .docx with ~50 cells at `RowSpan`/`ColumnSpan` 1000, opened and right-clicked, would settle both the hang and the memory figure.
- **Finding 13's crash half, finding 15, finding 17, finding 19** — all reasoned from the code and from the files' own documentation, not executed. Each needs a live `RichTextBox` driven through the real command: a part-bold word through `ChangeCase`; Enter on an empty level-2 item; Restart Numbering mid-document; a handle drag then Ctrl+Z.
- **Finding 18 (recursion depth)** — I confirmed there is no cap but did not establish which walker overflows first, because `FlowBuilder.BuildBlocks` is itself uncapped and runs earlier. Building a 3,000-level nested table IR and calling `FlowBuilder` would show whether these walkers are reachable at all; they become reachable the moment the build path is capped.
- **Finding 14's control-character angle** — truncation is certain from the code. Whether a newline can be smuggled into the confirmation text depends on `Uri.ToString()`'s `SafeUnescaped` handling of `%0A` for non-hierarchical schemes, which I did not test. The truncation finding stands without it.
- **Finding 25** — the per-unit timeout follows from the API contract; I did not time a catastrophic pattern against a large document.
- **`InsertTextInRun` edge cases beyond those measured** — it accepted an empty paragraph and CRLFs (L1, L2). I did not test it with the caret adjacent to an `InlineUIContainer` (an image) or inside a `Hyperlink`, where the insertion position rules differ.
- **Cross-tab behaviour generally.** `ImageSupport`'s statics (finding 20) and `TableCommands.Drags` are shared or per-control state used by a multi-tab window; I reasoned about tab switching from `MainWindow`/`TabManager` but ran nothing with two live tabs. A two-tab test — adorn an image in tab A, switch to B, format, switch back — is the one scenario most likely to turn up something I have missed.

**Harness location** (outside the project, safe to delete): `%TEMP%\claude\<session>\scratchpad\probe\` — `probe.csproj` (`net10.0-windows`, `UseWPF`, assembly-named `ScratchpadLite.App.Tests`) and `Program.cs` (currently holding probe 4; probes 1-3 were overwritten in sequence, and each one's full output is quoted above).
