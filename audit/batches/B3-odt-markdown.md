# Independent Inspector — ODT and Markdown format batch

## Files read

| Path | Lines | Status |
|---|---|---|
| `src\ScratchpadLite.Core\Formats\Odt\OdtFormat.cs` | 45 | FULLY READ |
| `src\ScratchpadLite.Core\Formats\Odt\OdtXml.cs` | 134 | FULLY READ |
| `src\ScratchpadLite.Core\Formats\Odt\OdtReader.cs` | 681 | FULLY READ |
| `src\ScratchpadLite.Core\Formats\Odt\OdtWriter.cs` | 933 | FULLY READ |
| `src\ScratchpadLite.Core\Formats\Odt\OdtStyleMap.cs` | 336 | FULLY READ |
| `src\ScratchpadLite.Core\Formats\Odt\StyleTable.cs` | 582 | FULLY READ |
| `src\ScratchpadLite.Core\Formats\Markdown\MarkdownFormat.cs` | 116 | FULLY READ |
| `src\ScratchpadLite.Core\Formats\Markdown\MarkdownReader.cs` | 446 | FULLY READ |
| `src\ScratchpadLite.Core\Formats\Markdown\MarkdownWriter.cs` | 580 | FULLY READ |

3853 assigned lines, nine files, the exact list `ls` returned. Nothing was skimmed and nothing was unreadable.

Read as corroboration (not part of the batch, cited in findings): `src/ScratchpadLite.Core/Formats/Limits.cs` (137, in full), `Formats/IFormatHandler.cs` (in full), `Formats/FormatRegistry.cs` (head), `src/ScratchpadLite.App/Services/DocumentIo.cs:1-220`, `src/ScratchpadLite.App/Services/FileOps.cs:58-118`, `src/ScratchpadLite.Core/Model/StyleSheet.cs:30-110`, `Model/Ir.cs:52-92`, `Model/IrNormalizer.cs:225-260`, `Fonts/FontEmbedding.cs:22-62`, plus greps across `src/` and `tests/`.

---

## Answer to the coordinator's two points

**On point 1 (`CheckZip` trusts the declared length) — I reached the same conclusion independently, before your message, and I agree with your refinement.** `Limits.cs:65` accumulates `total += entry.Length` and `Limits.cs:74-75` divides `entry.Length / entry.CompressedLength`; both numbers come from the central directory, and nothing anywhere compares them against bytes actually inflated. I had not verified net10.0's truncation-at-declared-length behaviour myself, so I take your harness result for the "forging it down yields no amplification" half. Your honest-archive path is the one that matters and the arithmetic holds: `MaxUncompressedBytes = 1 GB` (`Limits.cs:19`) with `MaxCompressionRatio = 200` (`Limits.cs:32`) permits one entry that truthfully declares ~900 MB from ~4.5 MB of stored zip, and `CheckZip` passes it.

Two refinements of my own, offered as corrections to the guard rather than to you:
- The ratio test is integer division on `long`, so a true ratio of 200.9 computes as 200 and passes. The threshold is effectively 201.
- The ratio test is skipped entirely when `entry.CompressedLength == 0` (`Limits.cs:74`). Harmless today, since a zero-compressed entry has zero length, but it is an unguarded branch.

**On point 2 (unguarded image read) — same conclusion, independently.** `OdtReader.cs:585-589` opens the entry, copies it into a `MemoryStream` and calls `ToArray()` with no size check, while the font path four hundred lines above calls `Limits.CheckDecodedFontSize(entry.Length)` at `OdtReader.cs:176`. I also confirmed your last clause by grep: there is **no image size constant in `Limits.cs`** at all. The only image cap in the product is `MaxImageBytes = 64 MB` at `src/ScratchpadLite.App/Editor/ImageSupport.cs:53`, and that is applied when the *user inserts* a picture from disk (`ImageSupport.cs:77`), never when one is read out of a document. So the insert path is capped at 64 MB and the open path is uncapped — the asymmetry is the wrong way round, since the opened document is the hostile one.

**Every other unguarded read of that shape in my files**, with the honest bound on each:

| Location | What is read | Bound |
|---|---|---|
| `OdtReader.cs:585-589` | image entry → `MemoryStream` → `ToArray()` | none; declared total only (~900 MB reachable) |
| `OdtReader.cs:235-238` | `mimetype` entry via `StreamReader.ReadToEnd()` | none; a 900 MB `mimetype` entry becomes a ~1.8 GB string before the four-character comparison on line 240 |
| `OdtReader.cs:256-262` | `content.xml`/`meta.xml` → `XDocument.Load` (DOM) | none; `Limits.SafeXml()` sets no `MaxCharactersInDocument`, and an `XDocument` costs roughly 10–20× the XML's bytes |
| `StyleTable.cs:219-222` | `styles.xml`/`content.xml` → `XDocument.Load` (DOM) | same, and this one parses two parts per open |
| `MarkdownReader.cs:43` | whole `.md` via `ReadToEnd()` | bounded, but only by `Limits.CheckFileSize(path)` = 200 MB at `DocumentIo.cs:86` → ~400 MB string plus a Markdig AST |
| `MarkdownReader.cs:377-379` | sidecar image from disk | bounded at 50 MB, but by `Limits.MaxFontFileBytes` — the *font* constant, used for an image |

Guarded, for contrast: `OdtReader.cs:176` (font, `CheckDecodedFontSize`). The identical asymmetry exists outside my batch at `src/ScratchpadLite.Core/Formats/Docx/DocxReader.cs:188` (font, checked) versus `DocxReader.cs:461-464` (image, unchecked) — whoever owns that batch should see the same finding.

---

## Findings

### 1. A hostile ODT can kill the process outright: no depth limit anywhere in the reader's recursion
- **Severity**: Critical
- **Confidence**: Confirmed
- **Category**: A (unbounded recursion), I
- **Location**: `OdtReader.cs:265` `ReadBlocks` → self at `:295`; `OdtReader.cs:359` `ReadList` → self at `:396` and → `ReadBlocks` at `:400`; `OdtReader.cs:408` `ReadTable` → `ReadBlocks` at `:437`; `OdtReader.cs:464` `ReadInlines` ⇄ `:496` `ReadInlineElement` at `:488`, `:512`, `:519`, `:553`. Sibling guard that proves the pattern was understood elsewhere: `StyleTable.cs:247` (`depth > 16`).
- **What is wrong**: Every structural walk in the reader recurses on XML nesting with no depth counter. `text:section` (`:293`), `text:list` (`:287`), `table:table-cell` (`:437`) and — worst — the catch-all `else` at `:549-554`, which recurses into *any* unrecognised element, all descend without limit.
- **How it fails**: `<text:span>` nested 20,000 deep is a few hundred bytes of XML after deflate. `XDocument.Load` survives it (the Xml.Linq loader is iterative), then `ReadInlines`/`ReadInlineElement` recurse two frames per level and blow the 1 MB default stack. `StackOverflowException` cannot be caught in .NET; the `try`/`catch` in `DocumentIo.ReadAsync` (`DocumentIo.cs:88-105`) never runs. The read happens on a thread-pool thread inside `Task.Run`, so the whole process dies — every other tab's unsaved work with it. Opening a file is the entire attack.
- **Evidence**: `grep -n "depth" src/ScratchpadLite.Core/Formats/Odt/*.cs` returns only the four `StyleTable.Flatten` lines. The class remark at `OdtReader.cs:23-27` claims untrusted input is handled "through `Limits.SafeXml`", which addresses DTDs and resolvers only; the blueprint's "traversal limits" have no counterpart in the walk. `MarkdownReader.cs:51-63` shows the author knew this exact hazard — it converts Markdig's nesting-limit `ArgumentException` with the comment "the alternative is a stack overflow that takes the process with it". The ODT reader has no such limit to lean on.
- **Recommended fix**: Thread a depth counter through the `Context` record (`OdtReader.cs:212-217`) or as a parameter; throw `InvalidDataException("this .odt nests elements too deeply to open")` past ~100, which `DocumentIo.Explain` (`DocumentIo.cs:186-189`) already turns into a decent message. Cap `ReadBlocks`, `ReadList`, `ReadTable` and the `ReadInlines`/`ReadInlineElement` pair.
- **Fix risk**: Low. Needs one new test per recursion site; no behaviour change for real documents.

### 2. Nested table rows are read into the parent table, duplicating content and making the work exponential in nesting depth
- **Severity**: Critical
- **Confidence**: Confirmed
- **Category**: B, A, J
- **Location**: `OdtReader.cs:412` (`element.Descendants(OdtXml.Table + "table-row")`). Same call shape, lower impact: `OdtReader.cs:455` (`Descendants(table-cell)` for the border test). Contrast: `src/ScratchpadLite.Core/Formats/Docx/DocxReader.cs:519` uses `table.Elements<TableRow>()`.
- **What is wrong**: `Descendants` returns rows at *every* depth, so a table that contains a table collects the inner table's rows as rows of its own — and then reads the inner table again, properly, through the cell.
- **How it fails**: Outer table T1 → row R1 → cell C1 → inner table T2 → row R2 → cell C2 → "x". Line 412 enumerates `[R1, R2]`. R1 yields a cell whose `ReadBlocks` (`:437`) hits T2 and reads it correctly. R2 then yields a *second* outer row holding "x" directly. The user sees the inner table's content twice. Worse, the recurrence is `T(i) = Σ_{j>i} T(j)`, i.e. 2^k for k levels of nesting: a ~2 KB file nesting 30 tables is ~10^9 row visits and an IR that explodes in memory. `ct.ThrowIfCancellationRequested()` at `:414` lets the user cancel, which is the only thing standing between this and a hang.
- **Evidence**: `Descendants` appears exactly twice in `src/ScratchpadLite.Core/Formats/` — both in `OdtReader.ReadTable` — while the DOCX reader uses direct `Elements<>` for the same job. That asymmetry is strong evidence of a slip rather than a decision. No test covers it: `grep -n nested tests/ScratchpadLite.Core.Tests/OdtTests.cs` finds one hit, a nested *list* at line 194; the four table tests (`:236`, `:255`, `:425`, `:515`) are all flat.
- **Recommended fix**: `element.Elements(OdtXml.Table + "table-row")`, plus `Elements(table-header-rows).Elements(table-row)` so header rows are not lost. Decide deliberately whether the border test at `:455` should stay deep (today a nested table's border makes the outer one bordered).
- **Fix risk**: Low–Medium. Header rows must be handled in the same change or flat tables that use `table:table-header-rows` lose their first row.

### 3. The ODT and Markdown handlers never receive the user's style sheet — only DOCX does
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: C/D (a settable property nothing sets), B
- **Location**: `OdtFormat.cs:18` and `MarkdownFormat.cs:21` (`public StyleSheet Styles { get; set; } = StyleSheet.Default;`). The only production writers are `src/ScratchpadLite.App/Services/DocumentIo.cs:74-77` (open) and `:135-138` (save), both guarded by `if (handler is Core.Formats.Docx.DocxFormat docx)`.
- **What is wrong**: The app loads the user's sheet at `src/ScratchpadLite.App/UI/MainWindow.xaml.cs:67` (`StyleSheet.LoadOrDefault(AppPaths.StylesFile)`) and pushes it into `DocxFormat` only. `OdtFormat.Styles` and `MarkdownFormat.Styles` keep the compiled-in `StyleSheet.Default` for the life of the process.
- **How it fails**: Edit `data/styles.json` — which the product documents as the supported way to change styles — and ODT/Markdown quietly use the built-in sheet. For ODT that is not cosmetic: the whole reader subtracts the sheet's values to decide what is direct formatting (`StyleTable.cs:106-133`, `OdtReader.cs:320-333`, `Near` at `:680`), so with the wrong baseline a user's Normal-font change comes back as direct formatting on every run, and `OdtStyleMap.NamedStyles` (`OdtStyleMap.cs:222`) writes `styles.xml` from styles the user no longer has. For Markdown, `MarkdownWriter.cs:126-130` reads `OutlineLevel` off that sheet.
- **Evidence**: `grep -rn "Styles = "` over `src/` finds the two `docx.Styles = styles` lines and nothing else; `IFormatHandler` declares no `Styles` member, so no loop can be setting it generically. The comment at `MarkdownWriter.cs:128-129` — "a user who renames 'Heading 2' in styles.json still gets '##'" — describes behaviour the wiring cannot deliver. The tests cannot catch it because every one of them constructs its own handler with the default sheet: `tests/ScratchpadLite.Core.Tests/MarkdownTests.cs:29`, `OdtTests.cs:36`, `OdtEmbeddingTests.cs:25`, `SampleFilesTests.cs:38,46,58,68`, all `new … { Styles = StyleSheet.Default }`.
- **Recommended fix**: Put `StyleSheet Styles { get; set; }` on `IFormatHandler` (or a small `IStyled` interface) and have `DocumentIo` set it for every handler, so a fourth format cannot be forgotten the same way. Add one test that opens and saves ODT and Markdown with a non-default sheet.
- **Fix risk**: Low. It will change ODT output for anyone with a customised `styles.json`, which is the point; golden-file tests built on the default sheet are unaffected.

### 4. Markdown code blocks are escaped inside the fence, and the backslashes multiply on every save
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: B, E (silent corruption)
- **Location**: `MarkdownWriter.cs:78` (`EscapeBlockStarts(Inline(...))` for every paragraph) feeding `MarkdownWriter.cs:160-162` (the `"Code"` case). Escaper: `:397-416`.
- **What is wrong**: Text inside a fenced block is literal in Markdown, so it must not be escaped. The writer escapes first and decides the paragraph is code afterwards.
- **How it fails**: A code line `a*b` is written as ```` ```\na\*b\n``` ````. Read back (`MarkdownReader.cs:209-232`), the text is now literally `a\*b` — the backslash is content. Save again and `EscapeInline` escapes the backslash *and* the star: `a\\\*b`. Every save-open cycle doubles the damage. `_`, `` ` ``, `[`, `]`, `<`, `>`, `|`, `\`, `*` and `~~` are all affected (`:405-407`), which covers most real code. `EscapeBlockStarts` additionally mangles a code line that begins with `#` or `- ` (`:494`).
- **Evidence**: `WriteParagraph` receives `body` already escaped by its caller and has no way to undo it; the `"Code"` case at `:160` concatenates it verbatim between fences.
- **Recommended fix**: Decide the paragraph's shape before escaping — pass raw inline text for `Code` paragraphs (and skip `EscapeBlockStarts` for them), or escape inside `WriteParagraph` per style. While there, group consecutive `Code` paragraphs into one fence (see finding 15) and widen the fence to four backticks when the body contains ```` ``` ````.
- **Fix risk**: Low. Confine the change to the Code branch; existing escaping tests for prose stay green.

### 5. `number-columns-spanned` / `number-rows-spanned` are read unclamped and later overflow or allocate on them
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: A, H
- **Location**: Read: `OdtReader.cs:432-433` (`Int(...) ?? 1`, no clamp; `Int` at `:677`). Consumed: `OdtWriter.cs:736` (`table.Rows.Max(r => r.Sum(c => Math.Max(1, c.ColSpan)))`), `OdtWriter.cs:738-749` (one `XElement` per column), `OdtWriter.cs:804` (`pending[column]`); `MarkdownWriter.cs:235` (same `Sum`), `:241` (`new List<string>(columns)`), `:251-254`, `:257-260`, `:269` (`Enumerable.Repeat("---", columns)`). The model imposes nothing: `src/ScratchpadLite.Core/Model/Ir.cs:77`.
- **What is wrong**: Two attacker-chosen 32-bit integers flow from an opened file straight into a column count that drives allocation and a `LINQ Sum`.
- **How it fails**: `table:number-columns-spanned="2147483647"` on two cells makes `Enumerable.Sum(int)` — which is checked — throw `OverflowException` on save. `DocumentIo.WriteAsync` has no catch, so it surfaces through `FileOps.AtomicWrite`'s generic `catch` (`FileOps.cs:102`) as an unexplained save failure; the document cannot be saved as ODT, Markdown or .txt at all, which for the user is their work held hostage by a file they opened. A single merely large span (say 50 million) instead allocates 50 million `XElement`s and hangs or OOMs. `Math.Clamp` is used for list levels (`OdtReader.cs:367`) and `text:s` counts (`:527`), so the omission here is inconsistent rather than principled.
- **Evidence**: no `Clamp`, bound or validation between `:432` and the `Sum` at `OdtWriter.cs:736`. `grep` shows `DocxReader.cs:540` reads `GridSpan` with the same `?? 1` and no clamp, so the IR can be poisoned from two directions.
- **Recommended fix**: Clamp at the reader — `Math.Clamp(value, 1, 64)` for both spans, matching the real limit of a page — and defensively clamp `columns` in both writers before it sizes a loop or a list.
- **Fix risk**: Low.

### 6. Image entries and the `mimetype` entry are read whole into memory with no size check, unlike fonts
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: F, I
- **Location**: `OdtReader.cs:585-589` (image); `OdtReader.cs:235-238` (`mimetype` via `ReadToEnd`); DOM loads at `OdtReader.cs:256-262` and `StyleTable.cs:219-222`. Guarded counterexample: `OdtReader.cs:176`. Missing constant: `Limits.cs` has `MaxDecodedFontBytes` (`:20`) and no image equivalent. Sibling outside the batch: `Docx/DocxReader.cs:461-464`.
- **What is wrong**: The only ceiling on an image entry is the package-wide 1 GB in `Limits.CheckZip`, computed from the archive's own declared numbers (`Limits.cs:65`).
- **How it fails**: ~4.5 MB of zip can honestly declare a ~900 MB entry at a 200:1 ratio. `CopyTo` into a `MemoryStream` doubles its buffer as it grows and `ToArray()` then copies the lot, so peak is roughly 2× the payload; the bytes then live in the `ImageRun` inside the IR, are handed to a WPF decoder on the UI thread, and are written out again on save. Realistically: an `OutOfMemoryException` (caught by nothing at `:591`, which lists only `IOException` and `InvalidDataException`) or minutes of paging. The `mimetype` path is the same hazard for a four-character comparison. For XML, `Limits.SafeXml()` (`Limits.cs:119-124`) sets no `MaxCharactersInDocument`, so a 900 MB `content.xml` becomes a multi-gigabyte `XDocument`.
- **Evidence**: `OdtReader.cs:169-176` calls `Limits.CheckEntryName` *and* `Limits.CheckDecodedFontSize` for a font; the image path twelve lines of logic away calls neither.
- **Recommended fix**: Add `Limits.MaxImageBytes` (64 MB would match `ImageSupport.cs:53`) and check `entry.Length` before opening in `ReadImage`; copy through a length-limiting wrapper so a lying header cannot exceed it either; cap the `mimetype` read at a few hundred bytes; set `MaxCharactersInDocument` in `SafeXml`. Lowering `MaxUncompressedBytes` from 1 GB to something a DOM reader can survive is the one-line version of most of this.
- **Fix risk**: Medium — `SafeXml()` and `MaxUncompressedBytes` are shared with the DOCX and font paths, so the font-pipeline tests must be re-run.

### 7. The page layout is written with no master page, so page size and margins are ignored by every reader but this one
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: B, N
- **Location**: `OdtStyleMap.cs:314-335` (`PageLayout`), consumed at `OdtWriter.cs:850-858` (`BuildStyles`). Reader counterpart: `OdtReader.cs:639-667`.
- **What is wrong**: ODF applies a page layout only through `office:master-styles` → `style:master-page style:page-layout-name="SpPage"`. The writer emits the `style:page-layout` inside `office:automatic-styles` and stops. Nothing references it.
- **How it fails**: Open a Scratchpad ODT in LibreOffice or Word and the document is on the application's default page, not the user's — A4 silently becomes Letter, landscape becomes portrait, custom margins vanish. `Capabilities.PageSetup` is advertised at `OdtFormat.cs:33`, so the save warning tells the user page setup survives. The app's own reader looks the layout up by position (`OdtReader.cs:643-647`, first `style:page-layout` in `automatic-styles`), so an app-to-app round trip passes and hides it. This is exactly the failure mode the file header at `OdtWriter.cs:14-33` warns about, and exactly the check `OdtFormat.cs:10-15` says can only be done by hand — which, per `QA_CHECKLIST.md`, has not been done.
- **Evidence**: `grep -rn "master-page\|master-styles\|MasterPage" --include=*.cs src/` returns nothing.
- **Recommended fix**: Add `office:master-styles` with one `style:master-page name="Standard" style:page-layout-name="SpPage"` to the `styles.xml` built at `OdtWriter.cs:850`. For reading, resolve the layout *via* the master page rather than taking the first one in document order.
- **Fix risk**: Low to write, Medium to be sure of — it needs the manual LibreOffice check, which is the only oracle for it.

### 8. `ResolveLocal`'s traversal guard is a bare prefix match, so a sibling folder escapes it
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: H, I
- **Location**: `MarkdownReader.cs:420` (`full.StartsWith(root, StringComparison.OrdinalIgnoreCase)`), guard documented at `:393-400`, used at `:365`.
- **What is wrong**: `root` has no trailing separator, so any path whose *name* starts with the folder's name passes.
- **How it fails**: For a document in `C:\docs\notes`, `![](..\notes-private\secret.png)` resolves to `C:\docs\notes-private\secret.png`, which starts with `C:\docs\notes` and is accepted. The file is read (`:379`) and its bytes are embedded in the open document as an image — so a `.md` someone sends you can pull a file from outside its folder into a document you may then save or share. The remark at `:396-399` claims it "refuses anything that escapes that folder", and the `../../../Windows/...` example it gives *is* refused; the sibling case is not. Not reachable for absolute paths or UNC (`Path.IsPathRooted` at `:410` catches both), and the stolen file must be something an image decoder will accept, which narrows the harm without removing it.
- **Evidence**: no separator is appended to `root`, and `Path.GetFullPath` does not add one for a directory.
- **Recommended fix**: Compare with the separator — `root.TrimEnd(sep) + sep` — or use `Path.GetRelativePath(root, full)` and reject a result that starts with `..` or is rooted. Also consider refusing reparse points.
- **Fix risk**: Low.

### 9. Markdown sidecar images are deleted and rewritten at the final location before the document is committed, and the delete glob eats the user's files
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: H (atomic save), E
- **Location**: `MarkdownFormat.cs:61` (called after the text is written to the *temp* stream), `:90-100` (delete), `:102-107` (write). Atomicity it sidesteps: `src/ScratchpadLite.App/Services/FileOps.cs:79-100`.
- **What is wrong**: Two problems in one method. (a) `WriteSidecarImages` acts on `targetPath` — the real document folder — while the Markdown text is still only in `<name>.md.<guid>.tmp`. The old images are destroyed and the new ones written before the swap at `FileOps.cs:100` decides whether the save happened at all. If the swap fails (file locked, disk full, permissions) the user keeps their old `.md` and loses the images it points at. (b) The cleanup pattern is `"image*.*"`, which deletes `image-of-the-dog.png` and `images-list.txt` as readily as this app's own `image1.png`, flatly contradicting the comment two lines above it: "Only the files this app's own naming produces are cleared, so a README or a picture the user put in the folder survives a save."
- **Evidence**: `MarkdownFormat.cs:88-89` versus the glob at `:90`. The app's own names are `image{N}{ext}` (`MarkdownWriter.cs:323`) — a far tighter pattern is available.
- **Recommended fix**: Write sidecars to a temp folder and move them in only after `AtomicWrite` returns; delete only names matching `^image\d+\.[a-z]+$`. Also drop the `images.Count == 0` early return at `:76-79`, which today leaves stale pictures behind when the last image is deleted from a document.
- **Fix risk**: Low–Medium; the ordering change touches the save flow, which deserves a test for "save fails, old sidecars intact".

### 10. Markdown numbered-list counters are never reset, so later lists continue the first one's numbering
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B (state desync)
- **Location**: `MarkdownWriter.cs:64` (`numbers`), `:204-208` (increment), `:92` (the only `numbers.Clear()`), with the paths that forget it at `:101-105` (table) and `:110-113` (rule).
- **What is wrong**: `numbers` is keyed by level and nothing ever removes a deeper level or clears the dictionary when a non-paragraph block interrupts a list.
- **How it fails**: Two cases. (a) `1. a` / nested `1. b` / `2. c` / nested — the second nested list starts at "2." because `numbers[1]` still holds 1. (b) A horizontal rule or a table between two numbered lists clears `previousWasList` but not `numbers`, so the second list starts at 2, 3, … Markdown renderers renumber a list from its first marker, so case (b) also shifts the *whole* second list.
- **Evidence**: `numbers.Clear()` appears once, in the plain-paragraph branch at `:92`.
- **Recommended fix**: On every item, drop keys deeper than `list.Level`; clear `numbers` in the table and rule branches as well. Better, reset when the `ListInfo` identity changes rather than inferring from what came before.
- **Fix risk**: Low.

### 11. Every table in an ODT is named "Table1"
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: C (duplicate definitions)
- **Location**: `OdtWriter.cs:732-734`.
- **What is wrong**: `table:name` is a document-wide identifier in ODF; a hard-coded constant makes every table in a multi-table document share it.
- **How it fails**: LibreOffice uses the name for navigation, references and formulas, and treats duplicates as a defect — typically renaming silently, sometimes a repair prompt. This is precisely the class of mistake the file's own header (`OdtWriter.cs:14-23`) says is "fatal when you do", and only the hand check nobody has run would catch it.
- **Evidence**: no counter, no uniqueness check; contrast the careful uniquing of automatic style names (`OdtWriter.cs:141-157`) and image paths (`:637`).
- **Recommended fix**: Number them, as the images already are — pass a running index or hold one beside `images` in `BuildBody`.
- **Fix risk**: Low.

### 12. Embedding the app's own default font produces two `style:font-face` declarations with the same name
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: C
- **Location**: `OdtStyleMap.cs:166-175` (unconditional Calibri and Consolas) plus `:177-180` → `:188-197` (`EmbeddedFace`, whose Regular face is named `font.Family`). Written twice per document: `OdtWriter.cs:845` (content.xml) and `:856` (styles.xml).
- **What is wrong**: The hard-coded declarations are emitted whatever the document contains, and an embedded family's Regular face is declared under the family name — so embedding Calibri or Consolas duplicates a name that must be unique.
- **How it fails**: Calibri is this app's default font, so "embed fonts" on an ordinary document is the likely case, not an exotic one. Two `style:font-face` elements named "Calibri" is invalid ODF; a reader takes the first, which is the one with no `svg:font-face-src` — so the embedded file is ignored and the feature silently does nothing, or the package trips a repair prompt.
- **Evidence**: `OdtStyleMap.cs:197` — `font.Face == FontFace.Regular ? font.Family : $"{font.Family} {font.Face}"` — against the fixed `"Calibri"` on `:170`. The remark at `:151-157` reasons carefully about uniqueness among the four faces and never considers the two built-in declarations.
- **Recommended fix**: Build the declaration list from the fonts actually in use plus the embedded set, deduplicated by name; drop the two constants or skip either when an embedded family matches it.
- **Fix risk**: Low.

### 13. A nested table inside a table cell is silently dropped by the Markdown writer, and the promised warning does not exist
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: E, D, N
- **Location**: `MarkdownWriter.cs:277-299` (`CellText` handles `is Paragraph` only), `:219-221` (the doc comment claiming "Merged cells are split, with a warning"), `:55-62`/`:117` (the `depth` parameter that was presumably meant for this), `:37-53` (`Write` returns only text and images — there is no warnings channel).
- **What is wrong**: `CellText` iterates `cell.Blocks` and ignores anything that is not a `Paragraph`. A table or a horizontal rule inside a cell disappears without a trace. Separately, no code anywhere warns about split merged cells.
- **How it fails**: Open a DOCX or ODT with a table inside a table cell, save as Markdown: the inner table's text is gone. Markdown genuinely cannot express it, so dropping it is defensible — doing so with no warning, while a comment says a warning is given, is not. `grep -rn -i merged --include=*.cs src/` returns exactly one hit: that comment.
- **Evidence**: the `_ = depth;` discard at `:117` shows a recursion that was planned and never built; `Write`'s return tuple has nowhere to put a warning.
- **Recommended fix**: Either flatten nested-table cells into text or return warnings alongside the text and surface them in the save warning the app already shows; and correct the comment to match whichever is chosen.
- **Fix risk**: Low for the comment and the flattening; Medium if a warnings channel is threaded through `IFormatHandler.Write`.

### 14. Cell border detection checks two of the four sides, contradicting its own comment
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `StyleTable.cs:295-298`; consumed via `CellHasBorder` (`:578`) from `OdtReader.cs:455-456`.
- **What is wrong**: The comment at `:292-294` says "A file from another program may say it four times, once per side, and any one of them showing is enough." The code tests `fo:border`, `fo:border-left` and `fo:border-top`, and never `fo:border-right` or `fo:border-bottom`.
- **How it fails**: A table whose cells carry only `fo:border-bottom` (a common header-underline style, and what LibreOffice writes for some table designs) reads as borderless. `IrTable.Borders` then goes to the writer as false and `ForCell` (`OdtWriter.cs:230-231`) writes `fo:border="none"` — so the borders are not merely mis-read, they are erased on the next save.
- **Evidence**: the two missing attribute lookups, against a comment that enumerates four sides.
- **Recommended fix**: Add the two attributes. One `Bordered(...)` call each.
- **Fix risk**: Low.

### 15. Consecutive Code paragraphs each get their own fence
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B, N
- **Location**: `MarkdownWriter.cs:160-162`; the reader that guarantees the input shape is `MarkdownReader.cs:209-232` ("one Code paragraph per line").
- **What is wrong**: The writer fences per paragraph and the reader splits per line, so the two disagree by design.
- **How it fails**: A ten-line code block is read as ten `Code` paragraphs and written as ten separate ```` ``` ```` blocks separated by blank lines. Valid Markdown, unrecognisable as the original, and it compounds with finding 4.
- **Evidence**: no look-ahead or grouping in `WriteBlocks` (`:67-115`) for runs of the same style.
- **Recommended fix**: Group adjacent `Code` paragraphs into one fence in `WriteBlocks` before dispatching.
- **Fix risk**: Low.

### 16. Percentage and `em` lengths are silently dropped, including the font sizes LibreOffice actually writes
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B (units)
- **Location**: `OdtXml.cs:78-113`; affected callers `StyleTable.cs:325` (`fo:font-size`), `:306` (`style:column-width`), `:380-383` (`fo:letter-spacing`), `:418-441` (all four margins and `text-indent`), `OdtReader.cs:602-603` (image size), `:654-666` (page size and margins).
- **What is wrong**: `ToPoints` handles `pt`, `cm`, `mm`, `in`, `pc`, `px` and unitless, and returns `null` for everything else. `%` and `em` are both legal in ODF for these properties. Returning `null` is the right shape — nothing silently becomes 0 where it matters, and every `?? 0` I traced means "not specified" — but nothing tells the user either.
- **How it fails**: `fo:font-size="115%"` is what LibreOffice writes for its own heading styles. It is dropped, so the size falls back to whatever was inherited, with no warning. `fo:margin-left="15%"` likewise. The remark at `:72-77` claims the parser exists because "reading only points would silently ignore most files' measurements"; two common units are still ignored. Minor adjacent nits in the same function: a space before the unit (`"1.5 cm"`) fails because only the ends are trimmed (`:85`), and a unitless number is accepted as points although ODF requires a unit (`:106`).
- **Evidence**: the `switch` at `:104-113` has no `%`, `em` or `ex` arm and falls to `_ => null`.
- **Recommended fix**: `%` and `em` need a reference value, so resolve them where the context is known — for `fo:font-size`, against the parent style's size in `ApplyText`; `em` as 12 pt only if nothing better is available. At minimum, add a warning when a measurement is discarded so the user is not guessing.
- **Fix risk**: Medium. Percentage font sizes interact with the style-subtraction logic at `StyleTable.cs:106-133`, so round-trip tests will shift.

### 17. A content.xml automatic style silently overrides a styles.xml named style of the same name
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: C (style-name collision)
- **Location**: `StyleTable.cs:160` (part order), `:181` (`_definitions[name] = style`), `:192` and `:199` (same for list styles).
- **What is wrong**: Both parts go into one dictionary with last-write-wins and `content.xml` is loaded second, so an automatic style named `Standard` or `Heading_20_1` replaces the real named style for the whole document.
- **How it fails**: Every paragraph referring to that name resolves to the automatic style's properties, losing the design the named style carried. Not an accident a sane writer produces, but it is attacker-reachable in one line of XML and the class remark at `:12-20` argues the merge is deliberate without acknowledging the collision it creates.
- **Evidence**: plain indexer assignment, no containment check, no per-part namespacing.
- **Recommended fix**: Keep `content.xml` from overwriting an existing key (`TryAdd`), or key by part and look up automatic-first-then-named explicitly.
- **Fix risk**: Low.

### 18. `Bordered`'s zero-width test is prefix matching on three magic strings
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B (units), N
- **Location**: `StyleTable.cs:470-475`.
- **What is wrong**: It rejects `"none"`, `"0 "`, `"0pt"` and `"0in"`, and calls everything else a border. `0cm`, `0mm`, `0px`, `0.0pt` and `0.000in` all read as bordered.
- **How it fails**: A cell explicitly styled `fo:border="0cm solid #000000"` is reported as bordered, so the table gains visible borders on the next save. Narrow, but wrong, and the shape of the test will keep being wrong as units appear.
- **Evidence**: three `StartsWith` calls standing in for a width parse, in a file that already has `OdtXml.ToPoints` for exactly this.
- **Recommended fix**: Split the shorthand on whitespace and run the width token through `ToPoints`; treat `null` or `<= 0` as no border.
- **Fix risk**: Low.

### 19. `OdtXml.Color` admits any seven-character string, so "magenta" is written as an ODF colour
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `OdtXml.cs:117-122` (`normalized is { Length: 7 }`); `IrNormalizer.NormalizeColor` returns a named colour unchanged (`Model/IrNormalizer.cs:234-237`). Writers affected: `OdtWriter.cs:362-370`, `OdtWriter.cs:214`, `OdtStyleMap.cs:268-276`.
- **What is wrong**: Length 7 is being used as a proxy for `#rrggbb`. "magenta" is seven characters. So is `#12345Z`.
- **How it fails**: `fo:color="magenta"` is invalid in ODF, which requires `#rrggbb`; a reader ignores it or complains. Reachable from `data/styles.json`, which `src/ScratchpadLite.App/Editor/FormatCommands.cs:868` explicitly treats as a place typos live, and from any reader that passes a name through. The mirror case is a quiet loss: a six- or eight-character name like "red" or "darkblue" returns `null` and the colour is dropped.
- **Evidence**: the pattern tests length only; no `#` check, no hex check.
- **Recommended fix**: Require `#` plus six hex digits, and map the handful of CSS names if named colours are worth supporting.
- **Fix risk**: Low.

### 20. `fo:font-style` is compared case-sensitively while every neighbouring comparison ignores case
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `StyleTable.cs:339` (`Italic = fontStyle is "italic" or "oblique"`). Neighbours that get it right: `:354`, `:366`, `:376`, `:452`, `:479`.
- **What is wrong**: `fo:font-style="Italic"` reads as not italic.
- **How it fails**: Italics are dropped — and because the attribute was present, the branch at `:335` fires and sets `Italic = false`, so it also *overrides* an italic inherited from the parent style. Case-sensitivity is right per the ODF schema; being the only such test in the file is what makes it a defect rather than a decision.
- **Evidence**: five sibling comparisons on the same element use `OrdinalIgnoreCase`.
- **Recommended fix**: Match the siblings' leniency.
- **Fix risk**: Low.

### 21. `BorderBottomOnly` is assigned unconditionally, so it does not inherit, and it ignores the left and right sides
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `StyleTable.cs:456-465`, consumed by `IsRule` (`OdtReader.cs:350-357`).
- **What is wrong**: Unlike every other property in `ApplyParagraph`, which is written only when its attribute is present, this one is recomputed and assigned every time — so a child style with any `paragraph-properties` resets a parent's rule-ness to false. It also only excludes `fo:border` and `fo:border-top`, not `fo:border-left` or `fo:border-right`.
- **How it fails**: A horizontal rule defined on a parent style and used through a child stops being recognised and comes back as a blank paragraph — the exact regression the comment at `OdtReader.cs:277-280` says was already fixed once. A paragraph bordered bottom *and* left is misread as a rule, though it must also be completely empty (`OdtReader.cs:354-356`) for anything to be lost.
- **Evidence**: `result = result with { BorderBottomOnly = … }` outside any `if`, against the guarded assignments above it.
- **Recommended fix**: Only assign when a border attribute is present on this style; include left and right in the exclusion.
- **Fix risk**: Low.

### 22. Culture-sensitive integer parses
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: O
- **Location**: every one in my files — `OdtReader.cs:678` (`Int`, used for `number-columns-spanned`, `number-rows-spanned`, `text:c`, `text:start-value`), `OdtReader.cs:148` (numeric `svg:font-weight`), `StyleTable.cs:485` (numeric `fo:font-weight`), `MarkdownReader.cs:203` (`list.OrderedStart`).
- **What is wrong**: `int.TryParse(s, out v)` uses `CurrentCulture`.
- **How it fails**: Honestly: almost never. `NumberStyles.Integer` allows only leading/trailing white space and a leading sign, so for ASCII digits every culture agrees. The only real divergence is a culture whose `NegativeSign` is not `-` (some use U+2212), where a negative value would parse on one machine and not another — and a negative span or start-value is nonsense anyway. I am reporting these for completeness, not because I think they bite. **Every `double` parse and every numeric format in the batch is already explicitly invariant** (see Checked and clean).
- **Evidence**: the four call sites above; `grep` confirms no others.
- **Recommended fix**: Pass `NumberStyles.Integer, CultureInfo.InvariantCulture` for consistency with the `double` paths.
- **Fix risk**: Low.

### 23. Dead parameters and discards
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: D
- **Location**: `OdtWriter.cs:506` + `:561` (`ct` taken by `WriteListItem` and discarded with `_ = ct;`); `MarkdownWriter.cs:61` + `:117` (`depth`, passed only as `depth: 0` from `:50` and discarded); `MarkdownWriter.cs:181` + `:216` (`paragraph`, discarded with `_ = paragraph;`); `MarkdownReader.cs:315` (`_ = html;`).
- **What is wrong**: Four parameters or locals exist only to be discarded. The `_ =` idiom suppresses the compiler's warning, which means the signatures will stay wrong indefinitely.
- **How it fails**: It does not fail; it misleads. `depth` in particular reads as if nesting were handled (see finding 13). `grep` confirms the call sites: `WriteListItem` is called once (`OdtWriter.cs:471`), `WriteBlocks` once (`MarkdownWriter.cs:50`).
- **Evidence**: the four discards.
- **Recommended fix**: Delete the parameters, or use them — `ct` could reasonably be checked in `WriteListItem`, and `depth` should either drive nesting or go.
- **Fix risk**: Low.

### 24. Duplicated `Load`, and `styles.xml` parsed up to three times per open
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: Optimization, C
- **Location**: identical private `Load` methods at `OdtReader.cs:247-263` and `StyleTable.cs:210-223`. `styles.xml` is parsed at `StyleTable.cs:162`, again at `OdtReader.cs:93` (`ReadEmbeddedFonts`), and again at `OdtReader.cs:641` (`ReadPage`); `content.xml` is parsed at `StyleTable.cs:162` and `OdtReader.cs:46`.
- **What is wrong**: Two copies of the same ten lines, and the same two entries inflated and built into a DOM up to three and two times respectively.
- **How it fails**: Directly against the project's speed-first rule — opening a large ODT does roughly twice the XML work it needs to, and peak memory is correspondingly higher (which compounds finding 6). No correctness impact.
- **Evidence**: byte-identical method bodies; five `Load`/`GetEntry` calls for two entries.
- **Recommended fix**: One shared loader; parse each part once into the `Context` and pass the `XDocument` around. Minor sibling: `OdtReader.cs:378` re-evaluates `element.Elements(text:list-item).First()` on every iteration of the loop it sits in.
- **Fix risk**: Low.

### 25. Style names are escaped for spaces only
- **Severity**: Low
- **Confidence**: Likely
- **Category**: H, B
- **Location**: `OdtStyleMap.cs:64-65` (`Encode`), `:68-69` (`Decode`); used at `:26`, `:236`, `:293`, `:307` and `OdtWriter.cs:576`.
- **What is wrong**: `style:name` is an NCName in ODF. `Encode` replaces spaces with `_20_` and passes every other character through, and `Decode` turns any literal `_20_` into a space.
- **How it fails**: A style the user adds to `data/styles.json` as `"My Style!"` is written as `style:name="My_20_Style!"`, which is not a valid NCName and may draw a repair prompt; one named `A_20_B` round-trips to `A B`. The app's own eleven style names (`Model/StyleSheet.cs:43-48`) are all safe, and `StyleSheet.All` (`:77-81`) is the only route for others, so this needs a hand-edited `styles.json` to reach — hence Likely rather than Confirmed on real-world impact.
- **Evidence**: single `Replace` in each direction.
- **Recommended fix**: Encode every character outside the NCName set as `_xx_`, and decode symmetrically; reject or sanitise a name that cannot start an NCName.
- **Fix risk**: Low, but it changes emitted style names, so golden-file comparisons will move.

### 26. Image bytes from an opened package are never sniffed, and their MIME type is guessed from the attacker's filename
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: I
- **Location**: `OdtReader.cs:599-604` (bytes straight into `ImageRun`, type from `MarkdownReader.MimeFor(href)`); `MarkdownReader.cs:428-437` (`MimeFor`, `_ => "image/png"`). Guarded counterexample in the same file: `OdtReader.cs:184-189`/`:205-210` (`LooksLikeAFont`).
- **What is wrong**: Fonts are sniffed before being accepted; images are not. The declared type comes from the `xlink:href` extension inside the package, with an unknown extension defaulting to PNG.
- **How it fails**: Arbitrary bytes labelled `image/png` reach a WPF/WIC decoder — which is where image-parsing bugs live — and are written back out with the wrong MIME type on save (`OdtWriter.cs:637` picks the extension from it, `:914` writes it into the manifest). No crash I can demonstrate from these files; the exposure is one layer out.
- **Evidence**: the asymmetry between `ReadFontFile` and `ReadImage` in the same class.
- **Recommended fix**: Sniff the magic bytes and derive the MIME type from the content, not the name; drop an entry that is not a recognised image.
- **Fix risk**: Low.

### 27. An XML-level failure reaches the user as "could not be opened" with no reason
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: E
- **Location**: `OdtReader.cs:260-262` and `StyleTable.cs:220-222` throw `XmlException`; `DocumentIo.Explain` (`src/ScratchpadLite.App/Services/DocumentIo.cs:170-193`) has no arm for it and falls through to `_ => new OpenException($"{name} could not be opened.")`.
- **What is wrong**: `DtdProcessing.Prohibit` (`Limits.cs:121`) is correct and I am not suggesting it be relaxed — but it means a document carrying a harmless `<!DOCTYPE>`, and any malformed XML, throws `XmlException`, which is neither `InvalidDataException` nor `FileFormatException` and so gets the bare fallback message. The thoughtful "not a valid X file. It may be damaged…" text at `:186-189` never fires for the most likely kind of damage.
- **Evidence**: the `switch` arms list `FileNotFoundException`, `DirectoryNotFoundException`, `UnauthorizedAccessException`, `FileTooLargeException`, a specific `IOException`, then `InvalidDataException or FileFormatException`. `XmlException` derives from `SystemException`.
- **Recommended fix**: Either add `XmlException` to that arm, or wrap the two `XDocument.Load` calls in `InvalidDataException` the way `MarkdownReader.cs:51-63` already wraps Markdig's.
- **Fix risk**: Low.

### 28. Blank paragraphs are dropped when saving to Markdown
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `MarkdownWriter.cs:164-172`.
- **What is wrong**: The comment says a blank paragraph needs no output because "the two newlines below already provide one" — but the `break` at `:168` happens *before* anything is appended, so a blank paragraph contributes nothing of its own.
- **How it fails**: The first blank paragraph after text is absorbed by the previous paragraph's `"\n\n"`; a second, third and fourth vanish. Markdown cannot express consecutive blank paragraphs, so losing them is defensible — the comment's claim that one is provided is only true for the first.
- **Evidence**: the ordering of `break` and `Append`.
- **Recommended fix**: Fix the comment, or emit `&nbsp;` for runs of blank paragraphs if preserving them matters.
- **Fix risk**: Low.

---

## Checked and clean

Verified, not assumed:

- **XML hardening (the spec's "no DTD, no resolver") holds.** `grep -rn "XDocument.Load\|XmlReader.Create\|XElement.Parse\|XDocument.Parse"` over `src/ScratchpadLite.Core/Formats/` returns exactly two load sites — `OdtReader.cs:260-262` and `StyleTable.cs:220-222` — and both go through `XmlReader.Create(stream, Limits.SafeXml())`, which sets `DtdProcessing = Prohibit` and `XmlResolver = null` (`Limits.cs:119-124`). No `XDocument.Load(Stream)` overload is used anywhere, so the permissive-default trap is avoided. The gap is `MaxCharactersInDocument` (finding 6), not DTDs.
- **Zip entry-name validation covers every entry, and path traversal is not exploitable.** `Limits.CheckZip` is called first thing in `OdtReader.Read` (`:41`), before any entry is touched, and loops over `archive.Entries` calling `CheckEntryName` on each (`Limits.cs:61-63`) — so the per-entry claim is met for names, count and declared totals. `CheckEntryName` rejects rooted paths, any `:`, and any `..` segment on either separator (`Limits.cs:110-112`). The image lookup at `OdtReader.cs:573` does not repeat the check, but it resolves through `zip.GetEntry`, which can only return an entry that already passed; `"../../etc/passwd".TrimStart('.', '/')` becomes `"etc/passwd"` and is looked up inside the archive, never on disk. Nothing in these two folders extracts to the filesystem. Adding `CheckEntryName` at `:573` would be defence in depth, not a fix.
- **Web images are never fetched.** `OdtReader.cs:567-571` returns before opening anything when the href is absolute `http`/`https`, and warns; `MarkdownReader.cs:354-363` does the same and substitutes the alt text. No `HttpClient`, `WebRequest` or `Uri`-fetch of any kind appears in either folder.
- **Concurrency is genuinely clean — the T1/P2 counter race the brief asked about does not exist.** `AutomaticStyles` is constructed per call inside `OdtWriter.Write` (`:47`) and its five name dictionaries and `_elements` list are instance fields (`:123-128`), so the `Intern` counter at `:152` is per-save. `StyleTable` is likewise per-read (`OdtReader.cs:45` → `StyleTable.From`), including its `_resolved` memo. `OdtWriter`, `OdtStyleMap` and `OdtXml` hold no mutable statics — only `const`s and `static readonly XNamespace`, which is immutable. `MarkdownReader.Pipeline` (`:34-36`) is a built, immutable Markdig pipeline. Two tabs saving at the same moment share nothing. The one shared mutable thing is the `Styles` property on the handlers, and in production nothing ever writes it (finding 3), so even that cannot race.
- **Culture correctness on every length.** Every `double` parse and every numeric format in the batch passes `CultureInfo.InvariantCulture` explicitly: `OdtXml.cs:67` (`Points`), `OdtXml.cs:95-99` (`ToPoints`), `StyleTable.cs:527-531` (`VerticalFor`), `StyleTable.cs:552-556` (`LineSpacingFor`), `OdtWriter.cs:428` (line-height), `OdtWriter.cs:883` (the meta date), `OdtStyleMap.cs:284` (line-height), `MarkdownWriter.cs:211` (list number). Integer values handed to `XAttribute` (`OdtWriter.cs:556`, `:798`, `:803`; `OdtStyleMap.cs:102`, `:112`, `:300`) serialise through `XmlConvert`, which is invariant by definition. I went looking for the German-decimal-comma bug the brief warns about and it is not there — only the four integer *parses* in finding 22, whose practical exposure is nil.
- **Atomic save is sound and the writer cooperates with it.** `FileOps.AtomicWrite` writes to `<name>.<guid>.tmp` with `FileMode.CreateNew`, calls `Flush(flushToDisk: true)`, then swaps, and deletes the temp on any failure (`FileOps.cs:79-107`). `OdtWriter` passes `leaveOpen: true` to its `ZipArchive` (`:51`) so the central directory is written when the `using` ends and the stream is still open for that flush — if `leaveOpen` were false the flush would throw. A crash mid-write cannot corrupt the user's ODT. The exception is the Markdown sidecar folder, which bypasses this deliberately (finding 9).
- **Style-inheritance recursion is bounded.** `StyleTable.Flatten` caps at `depth > 16` (`:247`) and additionally refuses a self-parent (`:254-255`), so a looping or absurdly deep `style:parent-style-name` chain degrades to an empty `Resolved` rather than recursing. This is the one recursion in the batch that was guarded, which is what makes finding 1 look like an oversight rather than a policy.
- **Smaller things I checked and found correct**: `text:s` counts are clamped to 1–1000 (`OdtReader.cs:527`), so a `text:c="2000000000"` cannot allocate a 2 GB string; `TextContent` (`OdtWriter.cs:670-723`) encodes multi-space runs correctly — I traced `"a  b"` and `"a   b"` through the inner `while` and the index arithmetic is right, with no off-by-one; `WriteXml`'s `SaveOptions.DisableFormatting` (`:114`) is correct for the reason its remarks give; `mimetype` is created first and with `CompressionLevel.NoCompression` (`:54`); the covered-cell bookkeeping in `WriteTable` (`:753-823`) terminates, because `ColSpan` is forced to at least 1 by `Math.Max` (`:789`) and `RowsLeft` strictly decreases (`:774-777`); `StyleSheet`'s indexer falls back to Normal instead of throwing (`Model/StyleSheet.cs:88-91`), so an unknown style name cannot produce a `KeyNotFoundException` at `OdtWriter.cs:575` or `MarkdownWriter.cs:126`; `EmbeddedFont.FileName` includes the face and a hash of the family (`Fonts/FontEmbedding.cs:39-61`), so two faces cannot collide on one zip entry, and `Extension` defaults to `".ttf"` and is non-nullable, so `OdtStyleMap.MediaTypeFor` (`:216`) cannot be handed a null; `ToPoints` rejects garbage rather than returning 0 — I traced `"pt"` alone, `"0.5em"`, `"12%"`, `"1.2.3cm"`, `".5cm"` and `"1.5e-3pt"`, and each returns `null` or the right number.

**One standing caveat on all of the above.** Nothing here was executed. I did not build or run a single test — every finding is from reading the code and corroborating greps, and I have marked confidence accordingly. Findings 1, 2, 5 and 6 are the ones I would want a harness on before anyone argues them away, and finding 7 can only be settled by opening a written file in LibreOffice, which is the manual check `QA_CHECKLIST.md` says has never been done.
