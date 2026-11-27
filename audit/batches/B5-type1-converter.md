# Independent Inspector — Adobe Type 1 font converter

## Files read

| Path | Lines | Status |
|---|---|---|
| `src\ScratchpadLite.Core\Fonts\Type1\AdobeEncodings.cs` | 88 | FULLY READ |
| `...\src\ScratchpadLite.Core\Fonts\Type1\AfmPfmReader.cs` | 377 | FULLY READ |
| `...\src\ScratchpadLite.Core\Fonts\Type1\CffWriter.cs` | 506 | FULLY READ |
| `...\src\ScratchpadLite.Core\Fonts\Type1\CharStringConverter.cs` | 597 | FULLY READ |
| `...\src\ScratchpadLite.Core\Fonts\Type1\GlyphList.cs` | 210 | FULLY READ |
| `...\src\ScratchpadLite.Core\Fonts\Type1\Type1Converter.cs` | 286 | FULLY READ |
| `...\src\ScratchpadLite.Core\Fonts\Type1\Type1Parser.cs` | 826 | FULLY READ |
| `...\src\ScratchpadLite.Core\Fonts\Type1\Type2Writer.cs` | 185 | FULLY READ |
| **Total** | **3075** | |

The brief expected `GlyphList.cs` to be "mostly a static data table". It is not: it is 210 lines of lookup logic (AGL `uni`/`u`/`.suffix`/`_` rules, lazy load, hex parsing) and the data lives outside it, in a 78 KB embedded resource (`src/ScratchpadLite.App/Resources/glyphlist.txt`, embedded by `ScratchpadLite.Core.csproj:23`). I read it as logic. There is no `Type1Parser`-adjacent `PfmParser.cs`/`AfmParser.cs` — both sidecars are handled by the single `AfmPfmReader.cs`.

Read for context, not audited line by line: `FontPreparer.cs` (the only production caller, lines 190–470, 580–646), `Sfnt.cs:430`, `SfntTables.cs` (BBox use), `Formats/Limits.cs`, `Directory.Build.props`, `ScratchpadLite.Core.csproj`, `tests/ScratchpadLite.Core.Tests/Type1Tests.cs`.

---

## Findings

### 1. `seac` recursion is unbounded — a 6-byte charstring kills the process
- **Severity**: Critical · **Confidence**: Confirmed · **Category**: A, I
- **Location**: `CharStringConverter.cs:487` (the guard), `:509` (increment), `:511-512` (the recursive calls), `:67-68` (where the guard is reset)
- **What is wrong**: `Seac` guards against recursion with the instance field `_seacDepth`, but it recurses by calling the *static* `CharStringConverter.Convert`, which constructs a brand-new `State` — so the callee's `_seacDepth` is 0, not 1. The guard can never fire across a recursion. `_operations` (the fuel limit) and `depth` (the subroutine depth) are reset by the same `new State(font)`.
- **How it fails**: A font whose glyph `A` has the charstring `0 0 hsbw  0 0 0 65 65 seac` (bchar = achar = 65 = StandardEncoding `A`) makes `Convert("A") → Run → Escaped → Seac → Convert("A") → …` recurse forever. ~4 stack frames per level exhausts a 1 MB thread stack in milliseconds. **`StackOverflowException` cannot be caught in .NET** — `FontPreparer.cs:265`'s catch-all does not help, the process is terminated, and the user loses the unsaved document. Mutual recursion (`A`'s seac → `B`, `B`'s seac → `A`) does the same and is harder to spot.
- **Evidence**:
  ```csharp
  // CharStringConverter.cs:487
  if (_stack.Count < 5 || _seacDepth > 0) { _stack.Clear(); return; }
  ...
  _seacDepth++;                              // :509  — instance field
  var baseGlyph = Convert(font, baseName);   // :511  — static: new State(font) at :67
  ```
  `Seac` even receives a `depth` parameter (`:485`) carrying the real call depth, and then discards it: `_ = depth;` at `:530`. The information needed to fix this is already being passed in and thrown away.
- **Recommended fix**: Make the recursion depth real. Either thread a depth/visited-set through a private overload (`Convert(font, name, depth, seacDepth)`) and refuse above ~1–2 levels, or — simpler and provably safe — have `Seac` interpret the base and accent glyphs by re-entering `Run` on their charstrings with a `_seacDepth` that actually persists, resolving the two side bearings from a one-level-deep sub-interpretation. A `HashSet<string>` of glyph names in flight also closes mutual recursion.
- **Fix risk**: Medium. `Seac` currently inherits `LeftSideBearing` from the outer glyph's `hsbw` (`:517`), so any restructuring must keep `shiftX = LeftSideBearing - asb + adx` reading the *outer* glyph's lsb. Needs a regression test with a self-referencing seac and a two-glyph cycle — neither exists today (`Type1Tests.cs` has no seac, recursion, or malformed-charstring test at all).

### 2. `callothersubr` argument count drives an unbounded allocation
- **Severity**: High · **Confidence**: Confirmed · **Category**: F, I
- **Location**: `CharStringConverter.cs:402`, `:406`
- **What is wrong**: `argumentCount` is read straight off the operand stack — a file-supplied value — and handed to `new List<double>(...)` as a capacity with no upper bound.
- **How it fails**: The Type 1 number encoding `255 <4 bytes>` (`:144-153`) pushes any 32-bit signed integer. A charstring of about 20 bytes reading `2147483647 0 callothersubr` makes `new List<double>(2147483647)` attempt a 17 GB array → `OutOfMemoryException` immediately. `Math.Max(0, …)` at `:406` handles negatives but nothing handles large positives.
- **Evidence**:
  ```csharp
  var argumentCount = (int)_stack[^2];                            // :402
  var arguments = new List<double>(Math.Max(0, argumentCount));   // :406
  ```
  The fill loop below it is bounded by `_stack.Count > 0`, so the capacity is the only thing the file controls — and the only thing that matters.
- **Recommended fix**: `var take = Math.Clamp(argumentCount, 0, _stack.Count);` and size the list from `take`. No real OtherSubr takes more than 3 arguments; a cap of 48 would also be defensible.
- **Fix risk**: Low.

### 3. `callothersubr` argument collection is O(n²) and outside the fuel limit
- **Severity**: High · **Confidence**: Confirmed · **Category**: A, I, Optimization
- **Location**: `CharStringConverter.cs:408-412`
- **What is wrong**: `arguments.Insert(0, …)` in a loop shifts the whole list on every iteration, and `_operations` is incremented only in `Run`'s main loop (`:110`), never inside `OtherSubr` — so this work is invisible to the fuel limit.
- **How it fails**: `_stack` has no size cap (see finding 16), so a charstring can push ~200,000 values within `MaxOperations` and then issue one `callothersubr` with a matching count. That is ~2×10¹⁰ element moves — tens of seconds to minutes of 100% CPU on one glyph, repeatable per glyph. `FontPreparer`'s 10-second `PerFileLimit` cannot stop it (finding 9).
- **Evidence**:
  ```csharp
  for (var i = 0; i < argumentCount && _stack.Count > 0; i++)
  {
      arguments.Insert(0, _stack[^1]);        // :410 — O(n) each, inside an O(n) loop
      _stack.RemoveAt(_stack.Count - 1);
  }
  ```
- **Recommended fix**: Take the top `n` values as a range in one go (`_stack.GetRange(_stack.Count - take, take)` then `RemoveRange`) — same result, linear. Fixing finding 2 bounds `take`, which fixes this too.
- **Fix risk**: Low.

### 4. No bound on total converted output — a 50 MB font can demand gigabytes
- **Severity**: High · **Confidence**: Confirmed · **Category**: F, I
- **Location**: `Type1Converter.cs:62-64, 76-103` (the accumulating lists), `Type1Parser.cs:462-499` (no glyph-count cap), `CharStringConverter.cs:25` (per-glyph fuel only)
- **What is wrong**: The fuel limit is **per glyph** (`MaxOperations = 200_000`, reset by each `new State`), and nothing caps the glyph count or the total size of the emitted charstrings. `glyphs`, `advances` and `bearings` hold every glyph at once until `Sfnt.Build` finishes.
- **How it fails**: Subroutines are shared between glyphs, so one ~30 KB subroutine that draws 10,000 segments plus N tiny charstrings of `<index> callsubr endchar` (~25 bytes each in the private dictionary) amplifies enormously. 100,000 such glyphs fit in well under `Limits.MaxFontFileBytes` (50 MB, `Formats/Limits.cs:23`) and produce roughly 100,000 × 10,000 × ~5 bytes ≈ 5 GB of Type 2 charstrings. `FontPreparer.cs:265` catches the resulting `OutOfMemoryException` into a report row, but the process has already tried to allocate multi-GB while the editor is live. `Enumerable.Sum` at `CffWriter.cs:403` is checked arithmetic, so beyond 2 GB it throws `OverflowException` instead — also only caught by the catch-all, and reported as a raw exception message rather than a font diagnosis.
- **Evidence**: `Type1Parser.ReadCharStrings` (`:462`) loops `while (at < privateText.Length)` with no count limit; `Type1Converter.cs:56-60` takes every key; the only limits in the whole pipeline are the 50 MB input cap and the per-glyph `MaxOperations`.
- **Recommended fix**: Add a whole-conversion budget in `Type1Converter.Convert` — a glyph-count cap (65 535, which the CFF format requires anyway; see finding 5) and a running byte total for the emitted charstrings, refused with a `FontFormatException` carrying a message the Font Report can show.
- **Fix risk**: Low. The cap belongs in `Type1Converter`, where the error already converts cleanly into a report row.

### 5. Glyph counts above 65 535 silently corrupt the CFF (two separate `ushort` overflows)
- **Severity**: High · **Confidence**: Confirmed · **Category**: A, C, I
- **Location**: `CffWriter.cs:424` (INDEX count), `CffWriter.cs:499` (SID allocation). Sibling: `CffWriter.cs:108-112` builds `charsetSids` with the same unchecked count.
- **What is wrong**: Both casts are unchecked and nothing upstream limits the glyph count.
  - `:424` `BinaryPrimitives.WriteUInt16BigEndian(count, (ushort)items.Count)` — with 65 600 glyphs the CharStrings INDEX declares 64 glyphs while carrying 65 601 offsets. Structurally plausible, semantically garbage; consumers read glyph data as offsets.
  - `:499` `var id = (ushort)(StandardStringCount + Added.Count)` — valid custom SIDs run 391…64 999. At 64 609 distinct glyph names the SIDs leave the legal range; at 65 145 the cast wraps to 0, which is the SID of `.notdef`, so unrelated glyphs start claiming each other's names in the charset.
- **How it fails**: No exception, no report entry — a font that loads and renders the wrong glyphs, or that DirectWrite rejects with its usual "Invalid file format".
- **Evidence**: `Write` (`:89`) validates only `glyphs.Count == 0` and `glyphs[0].Name != ".notdef"`. There is no upper-bound check anywhere between `Type1Parser.ReadCharStrings` and these casts.
- **Recommended fix**: In `CffWriter.Write`, `throw new FontFormatException` when `glyphs.Count > 65535`, and in `IdFor` when the next id would exceed 64 999. Pair it with the glyph cap from finding 4 so the user gets the better message first.
- **Fix risk**: Low.

### 6. `AddReal` emits a malformed CFF real for any negative exponent
- **Severity**: High · **Confidence**: Confirmed · **Category**: B
- **Location**: `CffWriter.cs:349-390`, specifically `:364-369`
- **What is wrong**: The nibble encoder maps `'E'` → `0xB` and a non-leading `'-'` → `0xC`. In CFF's real encoding (spec Table 5) `0xB` already *means* `E` and `0xC` means `E−`; the two are alternatives, not a sequence. `"6.1035156E-05"` therefore encodes as `… 0xB 0xC 0 5 0xF` — an exponent marker followed by a second exponent marker.
- **How it fails**: The only caller is the FontMatrix at `:216` and `:219`, reached when `UnitsPerEm != 1000`. I confirmed with the same BCL formatter that `(1.0/16384).ToString("G8", InvariantCulture)` is `"6.1035156E-05"` — scientific notation starts around 1/10001. So any Type 1 font whose `/FontMatrix` implies more than ~10 000 units per em (16 384 is a perfectly ordinary value, and `Type1Converter.cs:69` accepts up to 16 384) gets a corrupt FontMatrix operand in its Top DICT. A parser that reads it leniently scales every glyph wrongly; a strict one rejects the font.
- **Evidence**:
  ```csharp
  case 'E' or 'e': nibbles.Add(0xB); break;                                  // :364-366
  case '-':        nibbles.Add(nibbles.Count == 0 ? (byte)0xE : (byte)0xC);  // :367-369
  ```
- **Recommended fix**: On `'E'`/`'e'`, look ahead: emit `0xC` if the next character is `'-'` (and consume it), otherwise `0xB` (consuming any `'+'`). Alternatively format with `"F10"`/`"0.##########"` so the string is never scientific — simpler, and the values here are always small positive reals.
- **Fix risk**: Low. Add a test asserting the nibbles for upem 16 384 and 2 048.

### 7. `ReadNumbers(text, key, count)` returns *at most* `count`, and three callers assume exactly `count`
- **Severity**: High · **Confidence**: Confirmed · **Category**: A, B
- **Location**: `Type1Parser.cs:755-825` (the function), `:122` (`/FontBBox`, 4), `:123` (`/FontMatrix`, 6), `:127-128` (`/StdHW`, `/StdVW`, 1). Consumers: `CffWriter.cs:183-188`, `SfntTables.cs:95, 96, 135-138, 165, 166`.
- **What is wrong**: The loop stops on `]`/`}` or any non-numeric token (`:781-782`, `:816-819`) and returns whatever it gathered. `?? [0, 0, 1000, 1000]` only covers the *empty* case, because `:824` returns `null` only when nothing was found. A font with `/FontBBox {-100 -200 1000 } readonly def` yields a 3-element array.
- **How it fails**: Two things, in order.
  1. `CffWriter.BuildTopDict` does `foreach (var value in info.FontBBox)` (`:183`) then `dict.Add(OpFontBBox)` — a FontBBox operator with 3 operands, which is not valid CFF.
  2. `SfntTables` then indexes `metrics.BBox[3]` unconditionally (`SfntTables.cs:95`, and `:135-138`) → **`IndexOutOfRangeException`**. It is caught by `FontPreparer.cs:265` and reported as `Failed`, so not fatal, but the message is a raw .NET index error rather than a font diagnosis, and a one-character typo in a font's bbox is enough to trigger it.
- **Evidence**: `:770` `while (i < text.Length && (count < 0 || numbers.Count < count))` — `count` is a ceiling; `:824` `return numbers.Count == 0 ? null : numbers.ToArray();`.
- **Recommended fix**: Give `ReadNumbers` an exact-count mode that returns `null` unless `numbers.Count == count`, or pad/validate at the three call sites. `FontBBox` and `FontMatrix` both have sane defaults already written at `:122-123`.
- **Fix risk**: Low. Worth also asserting `BBox.Length == 4` in `SfntTables.Metrics` so the next caller cannot reintroduce it.

### 8. The `.afm`/`.pfm` sidecar is read with no size cap, bypassing the 50 MB font limit
- **Severity**: High · **Confidence**: Confirmed · **Category**: F, H, I
- **Location**: `AfmPfmReader.cs:60-87` (requests the sibling), `FontPreparer.cs:621-646` (`SiblingOnDisk`, specifically `File.ReadAllBytes(candidate)` at `:637`), `AfmPfmReader.cs:128` (`Encoding.Latin1.GetString`), `:139` (`text.Split('\n')`)
- **What is wrong**: `Limits.CheckFileSize(file.Path, Limits.MaxFontFileBytes)` (`FontPreparer.cs:204`) guards the *font*. The sidecar arrives through the `sibling` callback, which calls `File.ReadAllBytes` with no limit at all. `ReadAfm` then makes a string twice the file's size and an array of every line.
- **How it fails**: A 2 GB `Times.afm` next to a 40 KB `Times.pfb` gives a ~4 GB string plus a line array — `OutOfMemoryException` (caught, but after the allocation attempt), or an `OutOfMemoryException`/`ArgumentOutOfRangeException` from `ReadAllBytes` itself above 2 GB. The font folder is user-controlled by design (`fonts/`), and the file never looks like a font to the scanner, so nothing checks it.
- **Evidence**: `FontPreparer.cs:637` `return File.ReadAllBytes(candidate);` — the surrounding `catch` (`:641`) handles only `IOException` and `UnauthorizedAccessException`.
- **Recommended fix**: Cap the sibling read — open the file, check `Length` against a metrics-specific limit (a real `.afm` for a 65 000-glyph font is a few MB; 16 MB is generous), and return `null` above it. `ZipFontSource` already does exactly this at `:94` and `:165`, so the zip path is protected and the disk path is not; make them agree.
- **Fix risk**: Low.

### 9. The 10-second per-file timeout cannot interrupt this converter
- **Severity**: Medium · **Confidence**: Confirmed · **Category**: E, I
- **Location**: `FontPreparer.cs:30` (`PerFileLimit`), `:193` (`perFile.CancelAfter`), `:261-263` (the handler), `:421` (the call). Nothing in `src/ScratchpadLite.Core/Fonts/Type1/` accepts a `CancellationToken`.
- **What is wrong**: The guard is cooperative. `Type1Converter.Convert` takes no token and never polls one, so cancellation after 10 seconds has no effect; `catch (OperationCanceledException)` can never fire for a Type 1 font. The "gave up after 10 seconds" report row is unreachable on this path.
- **How it fails**: Findings 3 and 4 become indefinite hangs and multi-GB allocations rather than a clean "gave up" row. The user sees the Font Report stall.
- **Evidence**: `grep` for `CancellationToken` across the eight audited files returns nothing.
- **Recommended fix**: Thread the token into `Type1Converter.Convert` and poll it in the per-glyph loop (`Type1Converter.cs:76`) — one check per glyph is enough and costs nothing measurable. Checking it in `CharStringConverter.State.Run` beside the `_operations` counter would also cover a single pathological glyph.
- **Fix risk**: Low, but it is a public signature change with test call sites at `tests/ScratchpadLite.Core.Tests/Type1Tests.cs:396` and `tests/ScratchpadLite.App.Tests/ConvertedFontTests.cs:144`.

### 10. `endchar` and `seac` inside a subroutine unwind only one level
- **Severity**: Medium · **Confidence**: Confirmed · **Category**: B
- **Location**: `CharStringConverter.cs:279-281` (`endchar`), `:289-292` + `:317-319` (`seac`), `:270` (the call that resumes)
- **What is wrong**: `Run` is the whole interpreter loop, so `return` exits one invocation. After `Run(font.Subrs[index], depth + 1)` at `:270` the caller's `while` loop simply continues with the next byte. Per the Type 1 specification `endchar` terminates the character, not the subroutine.
- **How it fails**: A font that places `endchar` in a subroutine (uncommon but legal, and some generators do it for shared glyph bodies) keeps executing whatever follows the `callsubr` — trailing hint data or padding gets interpreted as drawing commands, producing stray contours. For `seac` it is worse: `Seac` does `Steps.Clear()` (`:514`) and rebuilds the glyph from the base and accent, and then the outer `Run` resumes drawing on top of it.
- **Evidence**: `case 11: return;` (`:276-277`, correct — that is `return`) and `case 14: _stack.Clear(); return;` (`:279-281`) are handled identically, but they mean different things.
- **Recommended fix**: A `bool _stopped` field set by `endchar` and `seac`, tested in `Run`'s `while` condition and immediately after the `Run(...)` call at `:270`.
- **Fix risk**: Low.

### 11. A truncated flex leaves `_inFlex` stuck true and silently swallows the rest of the glyph
- **Severity**: Medium · **Confidence**: Confirmed · **Category**: A, B, E
- **Location**: `CharStringConverter.cs:421` (set), `:450` (the only clear), `:537-545` (the consequence)
- **What is wrong**: `_inFlex` is cleared only by `EndFlex`, which runs only on OtherSubr 0. Nothing clears it on `endchar`, on the end of the charstring, on a fuel/depth bail-out, or on any error path.
- **How it fails**: A charstring that starts a flex (`0 1 callothersubr`) and never ends it — truncation, damage, or a `Run` that returned early at `:103` or `:112` — leaves every subsequent `rmoveto`/`hmoveto`/`vmoveto` diverted into `_flexPoints` instead of emitting a `Move` (`:537-544`). All later contours in the glyph vanish, the glyph renders as a single mangled shape, and nothing is reported. `_flexPoints` also grows without bound until the fuel limit stops it.
- **Evidence**:
  ```csharp
  private void MoveBy(double dx, double dy)
  {
      if (_inFlex) { _x += dx; _y += dy; _flexPoints.Add(_x); _flexPoints.Add(_y); return; }  // :537-545
  ```
  Separately, `EndFlex` silently discards the collected points when fewer than 7 arrived (`:454-464`) — the comment acknowledges it, but the glyph is wrong and nobody is told.
- **Recommended fix**: Clear `_inFlex`/`_flexPoints` in `Convert` after `state.Run` (beside `state.ClosePath()` at `:69`), and bail out of flex collection once `_flexPoints.Count` exceeds 14. Record a per-glyph "incomplete" flag the Font Report can aggregate (see finding 15).
- **Fix risk**: Low.

### 12. A `.pfm` beside the font suppresses the `.afm` entirely — losing the widths the code says should win
- **Severity**: Medium · **Confidence**: Confirmed · **Category**: B
- **Location**: `AfmPfmReader.cs:70-84`, consumed at `Type1Converter.cs:95`
- **What is wrong**: `FindFor` returns on the first `.pfm` it finds and never looks for the `.afm`. `ReadPfm` never populates `Widths` (a PFM header has no per-glyph widths), so `metrics.Widths` is empty whenever a PFM exists.
- **How it fails**: Windows Type 1 bundles routinely ship `.pfb` + `.pfm` + `.afm` together. For exactly those fonts the AFM width override at `Type1Converter.cs:95` never runs, despite the comment two lines above it stating the policy: *"An AFM's widths win over the charstring's, because an AFM is the font's published metrics and hsbw is sometimes rounded."* The code implements the opposite of its own stated rule in the common case. The two files carry complementary information — the PFM has the family name and style bits, the AFM has the widths and ascender/descender — and only one is ever read.
- **Evidence**:
  ```csharp
  foreach (var extension in new[] { ".pfm", ".PFM", ".Pfm" })
      if (sibling(...) is { } pfm) return ReadPfm(pfm);     // :70-76 — returns, never reaches the .afm loop
  ```
  `ReadPfm` (`:111-122`) sets no `Widths`, so the record's default `[]` stands.
- **Recommended fix**: Read both and merge — PFM for `FamilyName`/`IsBold`/`IsItalic`/`WeightClass`, AFM for `Widths`/`Ascender`/`Descender`/`ItalicAngle`, PFM winning on conflicts. This also makes `Ascender`/`Descender` non-zero for PFM-only fonts, where `Type1Converter.cs:161-162` currently passes 0.
- **Fix risk**: Low–Medium. Changes the metrics of converted fonts, so it changes the cache SHA-1 of every converted Type 1 font and will move numbers in existing assertions.

### 13. AFM widths are applied without scaling to the font's units per em
- **Severity**: Medium · **Confidence**: Likely · **Category**: B
- **Location**: `Type1Converter.cs:95-98`, against `unitsPerEm` computed at `:66-72`
- **What is wrong**: AFM `WX` values are defined in 1/1000 em. The charstring coordinates are in the font's own units, which `unitsPerEm` derives from the `/FontMatrix` and may be anything from 16 to 16 384. The override substitutes the AFM number for the charstring's `hsbw` width with no conversion.
- **How it fails**: For a font with a non-1000 FontMatrix (the same fonts that trigger finding 6), every advance width is wrong by the ratio `unitsPerEm / 1000` — a 2048-upem font gets advances about half what they should be, so text overlaps. Silent; nothing reports it.
- **Evidence**: `:95-98` writes `width = published;` with no reference to `unitsPerEm`, which was computed 25 lines earlier and is passed separately to both `CffWriter.Info` (`:130`) and `SfntTables.Metrics` (`:142`).
- **Recommended fix**: `width = published * unitsPerEm / 1000.0;` — or, more honestly, skip the override entirely when `unitsPerEm != 1000`, since an AFM for such a font is unusual enough that the charstring is the better witness.
- **Fix risk**: Low. Marked Likely rather than Confirmed only because I have no non-1000-upem Type 1 font to hand; the arithmetic is not in doubt.

### 14. `Scale` reads one cell of the FontMatrix and ignores the rest
- **Severity**: Medium · **Confidence**: Confirmed · **Category**: B, N
- **Location**: `Type1Converter.cs:279-285`, parsed at `Type1Parser.cs:123`
- **What is wrong**: The method is named `Scale`, documented as "The scale the FontMatrix implies", and returns `Math.Abs(matrix[0])`. `matrix[3]` (the y scale) and `matrix[1]`/`matrix[2]` (the skew terms) are read from the file and then never used by anything.
- **How it fails**: A font with `/FontMatrix [0.001 0 0 0.0005 0 0]` is rendered with y coordinates twice as tall as intended, and a font that bakes its italic slant into `matrix[2]` (a real, if old-fashioned, practice) comes out upright. Both are silent — no report entry, no refusal.
- **Evidence**: `grep` for `FontMatrix` shows exactly two uses of the parsed array: `Type1Converter.cs:66` (`Scale`) and nothing else. `CffWriter` writes its own uniform matrix from `UnitsPerEm` (`CffWriter.cs:214-224`), so the font's own matrix never reaches the output.
- **Recommended fix**: At minimum, detect a non-uniform or skewed matrix (`matrix[1] != 0 || matrix[2] != 0 || matrix[0] != matrix[3]`) and either apply the transform to every coordinate in `Type2Writer.Write`, or refuse with a `FontFormatException` the way `Rejection` handles Multiple Master fonts (`Type1Parser.cs:152-169`). Silently rendering it wrong is the one option that should be off the table. Rename `Scale` either way — it returns the x scale, not "the scale".
- **Fix risk**: Medium if the transform is applied (touches every coordinate and every cached font's bytes); Low if it refuses.

### 15. Every interpreter bail-out is silent — nothing reaches the Font Report
- **Severity**: Medium · **Confidence**: Confirmed · **Category**: E
- **Location**: `CharStringConverter.cs:101-104` (depth), `:110-113` (fuel), `:126-129`, `:135-138`, `:144-147`, `:284-287` (truncated operands), `:296-301` (unknown operator), `:375-378` (unknown escaped operator), `:454-464` (malformed flex), `:504-507` (unresolvable seac)
- **What is wrong**: Ten distinct "something is wrong with this font" paths all `return` or `break` with no record. `Outline` has no error or truncation field, `Type1Converter.Result` has nothing to carry one, and the per-glyph loop (`Type1Converter.cs:90`) could not see it if it did.
- **How it fails**: A font that hits the fuel limit, or whose charstrings are truncated mid-operand, produces a font that loads and renders *partially wrong glyphs*. The Font Report says it converted. That is the worst of the three possible outcomes: a clear failure sends the user looking for a better copy of the font, a correct conversion is fine, and a silent partial conversion is a bug the user will blame on the editor. `Result` already carries `IsSymbolFont` and `Unmapped` for exactly this kind of reporting (`Type1Converter.cs:25-28`), so the channel exists and is unused.
- **Evidence**: The class comment at `:53-57` states the policy — *"Never throws for a malformed charstring: a glyph that cannot be interpreted comes back as whatever was drawn before the trouble, which is better than losing the whole font for one bad glyph."* Continuing is the right call; staying quiet about it is the defect.
- **Recommended fix**: Add a counter to `State` (and a `Problems`/`Truncated` field on `Outline`), sum it across glyphs in `Type1Converter.Convert`, and surface it on `Result` as e.g. `GlyphsTruncated` so the report can say "converted; 14 glyphs were incomplete".
- **Fix risk**: Low.

### 16. Operand access is inconsistent between operators, and the 24-operand limit is not enforced
- **Severity**: Medium · **Confidence**: Likely (inconsistency Confirmed; a conforming font that breaks on it, Suspected) · **Category**: B, N
- **Location**: Bottom-indexed: `CharStringConverter.cs:164-166` (hsbw), `:211` (rlineto), `:220` (hlineto), `:229` (vlineto), `:238` (rrcurveto), `:247` (vhcurveto), `:256` (hvcurveto), `:324-327` (sbw), `:368-369` (setcurrentpoint). Top-indexed: `:184` (rmoveto), `:193` (hmoveto), `:202` (vmoveto), `:265` (callsubr), `:336-337` (div), `:401-402` (callothersubr). Stack declaration: `:82`.
- **What is wrong**: Two conventions coexist with nothing saying which is intended. `rmoveto` takes `_stack[^2], _stack[^1]`; `rlineto` takes `_stack[0], _stack[1]`. They agree only when the stack holds exactly the operator's arguments. Separately, `_stack` is a `List<double>` with an initial capacity of 48 and **no maximum** — the Type 1 specification's limit is 24 operands, and Type 2's is 48.
- **How it fails**: Operators that leave residue (`div` at `:333-343` and `pop` at `:349-363` deliberately do not clear) can leave extra values below the real arguments, at which point the bottom-indexing operators read stale numbers and draw to the wrong coordinates. I traced the three standard idioms that produce residue — hint replacement (`subr# 1 3 callothersubr pop callsubr`), the flex open (`0 1 callothersubr`) and the flex close (`fd endx endy 3 0 callothersubr pop pop setcurrentpoint`) — and all three happen to leave the stack empty at the operator, so I could not demonstrate a break on a conforming font. The hazard is real; the exploit is unproven. The missing operand cap is what makes finding 3 reachable.
- **Evidence**:
  ```csharp
  case 21: if (_stack.Count >= 2) MoveBy(_stack[^2], _stack[^1]);  // :184  top
  case  5: if (_stack.Count >= 2) LineBy(_stack[0], _stack[1]);    // :211  bottom
  ```
- **Recommended fix**: Pick one convention — bottom-indexing matches the specification's model of a cleared stack per operator — apply it everywhere, and refuse to push beyond 48 operands (drop the push, or abandon the glyph and count it under finding 15).
- **Fix risk**: Low to apply; Medium to verify, because it changes rendering for any font that currently relies on the accident. Compare before/after output for the whole fixture set.

### 17. `Unmapped` can be reported as a negative number
- **Severity**: Medium · **Confidence**: Confirmed · **Category**: B
- **Location**: `Type1Converter.cs:173`, with `symbol` built at `:232-240`
- **What is wrong**: `Unmapped = glyphs.Count - 1 - unicode.Count - symbol.Count` treats both dictionaries as counts of *distinct glyphs*, but `symbol` is keyed by character code and a Type 1 `/Encoding` may point many codes at the same glyph name.
- **How it fails**: A symbol font whose encoding maps 200 codes to a handful of glyph names produces `symbol.Count = 200` against a much smaller glyph count — `Unmapped` goes negative and the Font Report shows nonsense like "−187 glyphs unmapped". The documented meaning ("How many glyphs got no character mapping at all", `:27`) is not what the expression computes. The same arithmetic also overcounts when two glyph names resolve to one code point, because `unicode.TryAdd` (`:215`) keeps only the first.
- **Evidence**: `symbol.TryAdd(code, glyph)` (`:238`) — keyed by `code`, not by `glyph`. Nothing deduplicates by glyph index.
- **Recommended fix**: Count mapped glyph *indices*: `var mapped = unicode.Values.Concat(symbol.Values).ToHashSet().Count;` then `Unmapped = glyphs.Count - 1 - mapped`, clamped at 0 as a belt-and-braces guard.
- **Fix risk**: Low.

### 18. `Condition="Exists(…)"` turns a missing glyph list from a build error into a runtime failure
- **Severity**: Medium · **Confidence**: Confirmed · **Category**: C, E
- **Location**: `src/ScratchpadLite.Core/ScratchpadLite.Core.csproj:23`, against `GlyphList.cs:161-171`
- **What is wrong**: The glyph-list resource is embedded conditionally, while the sibling resource on line 20 (`default-styles.json`) is not. `GlyphList.Load` detects the absence and throws `InvalidOperationException` with a careful message — but a build with `TreatWarningsAsErrors=true` (`Directory.Build.props`) still succeeds, ships, and only fails when a user drops a `.pfb` into `fonts/`.
- **How it fails**: `InvalidOperationException` is not in `FontPreparer.cs:432`'s filter (`FontFormatException or FileTooLargeException`), so it falls through to the catch-all at `:265` and every Type 1 font in the folder is reported as `Failed` with an internal build message. The comment at `GlyphList.cs:165-166` names exactly this failure mode — *"A build that forgot the resource would otherwise produce fonts with an empty cmap"* — and then the csproj makes forgetting it possible.
- **Evidence**: `<EmbeddedResource Include="..\ScratchpadLite.App\Resources\glyphlist.txt" LogicalName="ScratchpadLite.Core.glyphlist.txt" Condition="Exists('..\ScratchpadLite.App\Resources\glyphlist.txt')" />` — line 20, the same construct for `default-styles.json`, carries no `Condition`. Note that recent history includes `434dff4` "stop shipping a Resources folder nothing reads"; the file is present today (78 060 bytes, verified), but the condition means a future prune of that folder would not break the build.
- **Recommended fix**: Drop the `Condition` so a missing file fails the build, where it is cheap to notice.
- **Fix risk**: Low.

### 19. Weight-class table: synonyms disagree, the ordering comment is false, and `Demi` means two things
- **Severity**: Low · **Confidence**: Confirmed · **Category**: B, C
- **Location**: `AfmPfmReader.cs:240-249` (table and comment), `:289-309` (`KnownStyle`)
- **What is wrong**: Three separate problems in one table.
  1. `("ultralight", 100)` vs `("extralight", 200)`, and `("ultrabold", 900)` vs `("extrabold", 800)`. In the OS/2 convention both members of each pair are the same class — 200 for ExtraLight/UltraLight, 800 for ExtraBold/UltraBold. The code gives the synonyms different answers, so `Helvetica-UltraLight` and `Helvetica-ExtraLight` land two classes apart and may sort wrongly in the font picker.
  2. The comment claims *"Ordered longest-first"*. It is not: `"extralight"` (10) precedes `"extra light"` (11), and `"semibold"` (8) precedes `"extra bold"` (10). The table works because compound names precede their components — a different and weaker invariant. A maintainer who trusts the comment and re-sorts by length will break it.
  3. `KnownStyle("demi")` returns `"SemiBold"` (`:301`) but `WeightFromName("Demi")` returns 400, because the table has `"demibold"` and `"demi bold"` but not `"demi"`. A font named `Foo-Demi` is reported as style "SemiBold" with weight class 400 (Regular) — two code paths disagreeing about the same font.
- **How it fails**: Wrong `usWeightClass` in OS/2, so the font sorts and synthesises bold incorrectly. Cosmetic rather than structural.
- **Evidence**: the table at `:242-249` and `KnownStyle` at `:293-308`, read side by side.
- **Recommended fix**: Make the synonym pairs agree (200 and 800), add `("demi", 600)`, and replace the comment with what the ordering actually guarantees — or sort the table by descending length at startup and let the comment be true.
- **Fix risk**: Low. Changes `usWeightClass` for affected fonts, hence their cache SHA-1.

### 20. Duplicated XML `<summary>` block
- **Severity**: Low · **Confidence**: Confirmed · **Category**: D
- **Location**: `Type1Parser.cs:262-269`
- **What is wrong**: The same three-line `<summary>` appears twice in a row above `DecodeHexOrBinary`. The first is discarded by every documentation tool.
- **How it fails**: It does not — `GenerateDocumentationFile` is not set in `Directory.Build.props`, so no warning fires even under `TreatWarningsAsErrors`. It reads as a half-finished edit, which is the kind of thing that makes a reader distrust the comment they most need to trust: the one at `:270-278` explaining why the hex/binary decision must be made up front.
- **Evidence**: lines 262-265 and 266-269 are byte-identical.
- **Recommended fix**: Delete the first copy.
- **Fix risk**: Low. No version bump needed — it cannot reach the `.exe`.

### 21. Dead members and a misleading field type
- **Severity**: Low · **Confidence**: Confirmed · **Category**: D, N
- **Location and evidence** (each grepped across all of `src/` and `tests/`):
  - `CharStringConverter.cs:47` — `Outline.IsBlank`: **zero** references anywhere in the repository, including tests.
  - `CharStringConverter.cs:485, 530` — `Seac`'s `depth` parameter is passed in from `:318` and discarded with `_ = depth;`. It is the exact value finding 1 needs; the discard is the bug made visible.
  - `AfmPfmReader.cs:31, 113` — `Metrics.FullName` is populated from the PFM `dfFace` string but never read by production code (only `tests/ScratchpadLite.Core.Tests/Type1Tests.cs:175` asserts it). `Type1Converter.cs:117` and `:154` use `parsed.FullName` instead.
  - `AfmPfmReader.cs:44, 198` — `Metrics.ItalicAngle` is parsed from the AFM and stored, and no production code reads it. `Type1Converter.cs:137` and `:264` use `parsed.ItalicAngle` from the font. A font with a missing or wrong `/ItalicAngle` and a correct AFM gets 0 — the right value is parsed and thrown away.
  - `CharStringConverter.cs:91` — `private double _seacDepth;` is a recursion counter typed `double`, incremented and decremented by 1 and compared `> 0`. There is no reason for it not to be `int`, and the type invites the reader to wonder what fractional depth would mean.
  - `Type1Converter.cs:74` — `var notDefWidth = 0.0;` is never assigned anything else; a `const` would say so.
- **Recommended fix**: Delete `IsBlank` and `Metrics.FullName`; wire `Metrics.ItalicAngle` into `Type1Converter` (`parsed.ItalicAngle != 0 ? parsed.ItalicAngle : metrics?.ItalicAngle ?? 0`) or delete it; retype `_seacDepth` as `int`; use the `depth` parameter as part of fixing finding 1.
- **Fix risk**: Low, except the `ItalicAngle` wiring, which changes output metrics (Medium — cache invalidation).

### 22. `GlyphList.ToCodePoints` hands out the cache's own arrays
- **Severity**: Low · **Confidence**: Confirmed · **Category**: G
- **Location**: `GlyphList.cs:66-69`, with the cache at `:36-37` and `:202`
- **What is wrong**: On a hit, the dictionary's own `int[]` is returned by reference. The dictionary is a process-wide `Lazy` singleton shared by every concurrent font conversion.
- **How it fails**: Not today — the two callers (`ToCodePoint` at `:53-55` and `Type1Converter.cs:212`) only read. But any future caller that sorts, reverses or clears the result silently corrupts the AGL for every thread for the life of the process, and the bug would present as random wrong characters in unrelated fonts.
- **Evidence**: `if (Names.Value.TryGetValue(glyphName, out var mapped)) return mapped;` — no copy.
- **Recommended fix**: Return `ReadOnlySpan<int>`/`ReadOnlyMemory<int>`, or `mapped.AsSpan().ToArray()`. The `Lazy<T>` itself is correct — `LazyThreadSafetyMode.ExecutionAndPublication` (`:37`) is the right choice for a background-thread converter.
- **Fix risk**: Low; `ToCodePoints` is public and asserted at `Type1Tests.cs:53`.

### 23. Glyph names are ASCII-encoded, mangling any non-ASCII name
- **Severity**: Low · **Confidence**: Confirmed · **Category**: B
- **Location**: `CffWriter.cs:117` (`info.FontName`), `:118` (every glyph name)
- **What is wrong**: Names come out of the private dictionary as Latin-1 (`Type1Parser.cs:477`, which is the only reason byte and character offsets coincide — see `:508-513`). `Encoding.ASCII.GetBytes` replaces every byte above 0x7F with `?`.
- **How it fails**: Two glyph names differing only in a high byte become the same charset string, and a font named with an accent gets a mangled PostScript name in the CFF Name INDEX. Nothing is reported, and nothing validates that a glyph name is legal in a PostScript name (no `(`, `)`, `/`, whitespace or control characters) before it becomes a SID.
- **Evidence**: `BuildIndex(strings.Added.Select(Encoding.ASCII.GetBytes).ToArray())` (`:118`). `StringTable` dedupes on the original string (`:483`), so collisions appear only after encoding, at which point nothing is looking.
- **Recommended fix**: Replace non-ASCII and PostScript-reserved characters with a deterministic escape (`uniXXXX`-style or a hex suffix) so distinct names stay distinct, and count the substitutions under finding 15.
- **Fix risk**: Low.

### 24. Repeated work in the hot path
- **Severity**: Low · **Confidence**: Confirmed · **Category**: Optimization
- **Locations and evidence**:
  - `Type1Parser.cs:107` and `:136` — `Decrypt(encrypted, EexecKey, 4)` is called **twice** on the whole private block, once for the string and once for the bytes. For a 500 KB private section that is two full decryption passes and, because `Decrypt` allocates `plain` at full length and then returns `plain.AsSpan(skip).ToArray()` (`:374`, `:385`), four large allocations where one would do. Decrypt once into a local and derive the string from it.
  - `Type1Parser.cs:404` — `ReadInt(privateText[subrsAt..], "/Subrs")` copies the entire remainder of the private text (megabytes) to read one small integer. `ReadNumbers` already takes an index-capable string; give it a start offset instead.
  - `Type1Parser.cs:411-414` — `for (var i = 0; i < count; i++) subrs.Add([]);` pre-fills up to 65 536 entries from a file-supplied count before any has been read. Harmless in size, but it is a file-driven allocation and the loop below (`:418-440`) could place entries by index into a dictionary or a right-sized array instead.
  - `CffWriter.cs:115` and `:293` — `BuildPrivateDict(info)` is built twice, once for its bytes and once by `PrivateDictSize` for its length. It also couples correctness to determinism: if the builder ever became order-dependent, the declared size and the written dictionary would disagree and the font would be invalid with nothing to point at. Build once, use `.Length`.
  - `Type2Writer.cs:69` — `Queue(byte op, params double[] values)` allocates a `double[]` for **every drawing step** of every glyph. With .NET 10 / C# 14, `params ReadOnlySpan<double>` removes the allocation with no other change.
  - `AfmPfmReader.cs:70-84` combined with `FontPreparer.cs:633` — each of the six extension candidates triggers a full `Directory.EnumerateFiles(folder)` scan. `SiblingOnDisk` already compares names `OrdinalIgnoreCase` (`:635`), so the `.PFM`/`.Pfm` and `.AFM`/`.Afm` variants are pure waste on disk: six folder enumerations per Type 1 font where one would do. (The variants are not entirely dead — a zip's `sibling` may be case-sensitive — but the disk path pays for them every time.)
  - `AfmPfmReader.cs:139` and `:210` — `text.Split('\n')` materialises every line of the AFM, and `line.Split(';')` allocates per character-metrics line. `ReadOnlySpan<char>` enumeration avoids both; relevant because an AFM for a large font has tens of thousands of `C ` lines.
- **Startup budget**: I checked this specifically. Nothing here runs before the first frame — `GlyphList` is lazy (`:36`), and conversion is reached only from `FontPreparer` during font preparation. The 1.0-second warm-start path is not affected by any of it.
- **Fix risk**: Low for all of the above. The `Decrypt` and `BuildPrivateDict` changes are byte-for-byte output-neutral; `params ReadOnlySpan` and the span-based AFM parsing are too. The sibling-lookup change alters *which* file is found when several case variants exist, so keep the `.pfm`-before-`.afm` precedence (or fix it per finding 12) deliberately rather than by accident.

### 25. Smaller observations
- **Severity**: Info · **Confidence**: Confirmed · **Category**: O, F
- `Type1Parser.cs:200-201` — the `clear` and `binary` `MemoryStream`s in `UnwrapPfb` are not disposed, while `:90` and `CffWriter.cs:147`/`:421` use `using` for the same type. Harmless for `MemoryStream`, but the inconsistency reads as an oversight.
- `Type1Parser.cs:93` — `(int)buffer.Length` is an unchecked narrowing cast. Unreachable in practice (`MemoryStream` cannot exceed `int.MaxValue`, and `CopyTo` would throw first), and the 50 MB cap sits upstream, but `Parse(Stream)` is a public entry point with no size check of its own.
- `Type2Writer.cs:158-184` (`AddInteger`) and `CffWriter.cs:310-344` (`AddOperand`) have no guard against an out-of-range value: `AddInteger`'s `default` branch writes a 16-bit operand for anything, and is safe only because `AddNumber` (`:140`) range-checks first. A future second caller would silently emit truncated coordinates. A `Debug.Assert` or an explicit range check would make the contract local.
- `Type2Writer.cs:149` — `Math.Clamp(value, -32768, 32767.99)` silently clamps any coordinate beyond ±32 768 rather than reporting it. Correct for the format; it belongs in finding 15's counter.
- `CffWriter.cs:199` — the CFF `ItalicAngle` is rounded to an integer, while `SfntTables.cs:222` keeps the fraction (`* 65536`). A font at −9.5° reports −10 in the CFF and −9.5 in `post`. `AddReal` exists and could carry the fraction (once finding 6 is fixed).
- `GlyphList.cs:147` — `NumberStyles.HexNumber` includes `AllowLeadingWhite | AllowTrailingWhite`, so `TryHex` would accept `" 041"`. Not reachable: glyph names cannot contain spaces (`Type1Parser.cs:650` treats space as a delimiter) and `Load`'s fields are whitespace-split (`:189`). Worth pinning with `NumberStyles.AllowHexSpecifier` so it stays unreachable.
- `GlyphList.cs:40` — `public static int Count` exists only "For the tests" (its own comment) and is used only at `Type1Tests.cs:20`. Fine, but it is public API surface with no production caller.
- `Type1Parser.cs:390` — `lenIv < 0` is treated as "charstrings are not encrypted". That matches the FontForge/`lenIV -1` convention, but nothing in the code or comments says so, and a reader cannot tell whether it is a deliberate convention or a defensive guard. One sentence would settle it.
- `Type1Parser.cs:185` — the PFA path takes the **first** occurrence of `"eexec"` anywhere in the file, including inside a `/Notice` string that happens to mention it. A crafted (or merely verbose) font would split in the wrong place and fail with a confusing message. Anchoring on a token boundary would be stricter.

---

## Checked and clean

These are the areas I tried hardest to break and could not. Each was traced, not skimmed.

- **PFB segment length validation** (`Type1Parser.cs:204-252`) is complete and correct. `at + 2 <= file.Length` guards the type byte, `at + 6 > file.Length` guards the 4-byte length field before `ReadUInt32LittleEndian`, and `length > (uint)(file.Length - at)` compares the claimed length against what actually remains *after* the header — so the `(int)length` cast and `file.Slice(at, (int)length)` cannot go out of range. A zero-length segment advances `at` by 6 per iteration, so there is no infinite loop. The little-endian comment at `:218-219` matches the code and the format.
- **PFM header bounds** (`AfmPfmReader.cs:93-123`). The single `pfm.Length < 117` guard genuinely covers every subsequent read: byte 80, the `ushort` at 83-84, byte 90, and the `uint` at 105-108 are all inside 117. I checked the field offsets against the PFM layout and `dfFace` really is at 105 (`dfDevice` at 101), so the comment's "off-by-four" story is accurate. `ReadCString` (`:353-371`) rejects offset 0 and any offset at or past the end, and scans to a terminator or the end of the buffer.
- **Decryption edge cases.** `Decrypt` (`:366-386`) returns empty rather than throwing when the cipher is shorter than the skip, which is the malformed-block case the brief asked about. The algorithm (`r = (c + r) * C1 + C2` on `ushort`) is the published eexec/charstring cipher, with the deliberate `unchecked` wrap that the format requires. An absurd `/lenIV` (say 100 000) degrades to an empty charstring rather than an exception.
- **No parser loop can fail to advance.** I traced each one for a non-advancing path: `ReadCharStrings` (`:462-499` — `at` is always set past the slash, and `data.End > nameEnd >= at + 1`), `ReadSubrs` (`:418-440` — `at = dup + 4` makes the next `IndexOf` strictly later, and `found` increments unconditionally so the loop is bounded by `count`), `ReadEncoding` (`:608-646`), `ReadNumbers` (`:770-822`), `DecodeHexOrBinary` (`:289-320`) and `LooksLikeHex` (`:339-357`). None can spin.
- **`callsubr` is properly bounded.** `MaxCallDepth = 30` is enforced at `:101-104` and the depth is correctly propagated (`Run(font.Subrs[index], depth + 1)`, `:270`), and the subroutine index is bounds-checked against `font.Subrs.Count` (`:268`). This is the classic font-parser attack surface and it is handled — which is precisely what makes `seac` (finding 1) stand out: the same care was taken for one recursion and not the other.
- **`div` guards division by zero** (`:340`: `divisor == 0 ? 0 : dividend / divisor`), so no `NaN`/`Infinity` can enter the coordinate arithmetic from there. I looked for another route to a non-finite coordinate and found none.
- **The Type 1 number encodings are right.** All four forms (`:118-154`) check for truncation before reading their continuation bytes. The 32-bit form's sign extension is correct — `code[i] << 24` on a promoted byte sets the sign bit as intended — and the comment at `:149-150` correctly flags that byte 255 means a plain integer in Type 1 and 16.16 fixed-point in Type 2, which is a real trap and is not fallen into.
- **Curve operand mapping verified against the specification.** `vhcurveto` → `(0, dy1, dx2, dy2, dx3, 0)` (`:247`) and `hvcurveto` → `(dx1, 0, dx2, dy2, 0, dy3)` (`:256`) are both correct, as are `hsbw` (`sbx wx` → lsb, width, and initial x = sbx, `:164-166`) and `sbw` (`sbx sby wx wy` → `_stack[0], _stack[1], _stack[2]`, `:324-327`). Flex discards the reference point and uses the last six of seven collected points (`:457-460`), and `EndFlex` pushes the end point in the order the following `pop pop setcurrentpoint` consumes it (`:470-471` against `:353-357` and `:366-370`) — I checked that ordering specifically because it is easy to get backwards. Every Type 1 operator and escaped operator is accounted for, with no half-implemented cases.
- **`BuildIndex` and the offset patching are correct**, including the subtlety the comments claim. `offSize` is derived from `total + 1` with the parentheses that the comment at `:408-412` says were once missing, offsets are monotonic and bounded by `total + 1` so they always fit in `offSize` bytes, and the Top DICT INDEX is deliberately rebuilt *after* patching (`:129` measures, `:145` rebuilds) because `BuildIndex` copies its input. `ReserveOffset` returns the index of the first operand byte and `PatchOffset` writes exactly 4 big-endian bytes there. The claim that fixed 5-byte operands remove the convergence loop holds: patching cannot change the DICT's length. The empty INDEX is `[0, 0]` with no `offSize` byte, which is right.
- **`AdobeEncodings` is correct.** I verified the whole table: the 95-entry ASCII block lands at codes 32-126 with Adobe's typographic quotes at 39 and 96, the 54 upper-half entries are at the right codes, and the total is 149 — which is both the real StandardEncoding count and the `Dictionary` capacity at `:25`. `StandardName` range-checks (`:20`), and `StandardEncoding()` returns a fresh dictionary per call rather than exposing the static array.
- **Numeric parsing is culture-safe.** Every parse was checked individually. `Type1Parser.cs:625` and `:802`, `GlyphList.cs:147` and `AfmPfmReader.cs:374` all pass `CultureInfo.InvariantCulture` explicitly; `CffWriter.cs:351` formats with it. The one parse without an explicit culture is `Type1Parser.cs:546` (`int.TryParse(text.AsSpan(numberStart, i - numberStart), out var value)`) — and it is fed a span the loop at `:536-539` built from `>= '0' and <= '9'` only, so it cannot see a decimal separator and is culture-proof in fact. Adding the invariant culture there would make it culture-proof by declaration, which is worth a line, but there is no bug. **A comma-decimal locale does not distort this converter.**
- **Thread safety.** There is no mutable static state in any of the eight files. `AdobeEncodings.Standard` (`:16`) is `static readonly` and written once in a static initialiser; `GlyphList.Names` is a `Lazy` with `ExecutionAndPublication`; `State` is constructed per `Convert` call; `StringTable` is per `CffWriter.Write`; no buffer is pooled or reused across calls. Several fonts converting at once share only read-only data. The one aliasing hazard is finding 22, which no current caller triggers.
- **`GlyphList` recursion terminates, for a non-obvious reason.** I checked this because it looked like a stack-overflow candidate. The `.suffix` branch (`:73-77`) recurses on the prefix *before the first dot*, which contains no dot, and the `_` branch (`:85-102`) recurses on parts that by construction contain no underscore. The two can alternate at most a couple of levels, so depth is bounded by about 4 regardless of name length — a name of 100 000 dots recurses once. `uni`/`u` forms are validated for length and hex digits, surrogate halves and anything above U+10FFFF are rejected (`:152-154`), and `TryHex` cannot be fooled by `"FFFFFFFF"` because the `value >= 0` check catches the negative result.
- **Path handling is safe.** `AfmPfmReader.FindFor` builds candidates from `Path.GetFileNameWithoutExtension(fontPath)` plus a fixed extension (`:65`, `:72`, `:80`), so nothing from the file's contents reaches a path. `FontPreparer.SiblingOnDisk` then reduces the request to `Path.GetFileName(wanted)` and matches it against `Directory.EnumerateFiles` of the font's own folder (`:629-639`), so even a malicious `fontPath` cannot escape the directory. No traversal is possible. (The missing *size* cap on what it then reads is finding 8; the path logic itself is sound.)
- **Unsupported variants are refused rather than mangled.** `Rejection` (`Type1Parser.cs:152-169`) catches Multiple Master (`/WeightVector`, `/BlendDesignPositions`, `/BlendAxisTypes`) and CID-keyed fonts before any interpretation, with messages that tell the user what to look for instead. This is the right shape, and it is the model finding 14 should follow for a skewed FontMatrix.
- **The CFF/Type 2 width contract is coherent across three files.** `Type2Writer` emits the width as the leading number of every charstring (`:44`), `CffWriter` writes `defaultWidthX 0` and `nominalWidthX 0` so that number is absolute rather than a delta (`:285-288`), and the blank-glyph case degenerates correctly to `[width][endchar]`. `MaxArguments = 42` leaves room for the leading width inside Type 2's 48-operand stack and is a multiple of 6 for `rrcurveto` and even for `rlineto`. The comments at `Type2Writer.cs:14-19` and `CffWriter.cs:283-284` agree with the code in both directions.

---

## Summary

The structural parsing is genuinely good — PFB segment lengths, PFM header bounds, decryption edge cases, loop progress and `callsubr` depth are all handled properly, and the comments in this code are unusually trustworthy: nearly every one I tested against the code held up, including two that document past bugs precisely enough to re-verify (the `BuildIndex` parenthesis regression and the PFM `dfFace` off-by-four).

What is missing is a budget. The converter bounds each glyph (200 000 operations, depth 30) but nothing bounds the whole font, and the one recursion that escapes its guard — `seac` — escapes it completely:

- **Fix finding 1 first.** It is a 6-byte charstring that terminates the process, and `StackOverflowException` is the one failure `FontPreparer`'s catch-all cannot convert into a report row. The parameter needed to fix it is already being passed into `Seac` and discarded.
- **Then 2, 3, 4 and 8** — four ways a file inside the 50 MB limit turns into an out-of-memory condition or an uninterruptible hang, made worse by finding 9: the 10-second per-file timeout is cooperative and this converter never cooperates.
- **Then 5, 6 and 7** — three ways a font converts "successfully" into bytes that are wrong: `ushort` overflow above 65 535 glyphs, a malformed CFF real for any em above ~10 000 units (confirmed by running the same formatter the code uses), and a short `/FontBBox` that produces an invalid CFF and then an `IndexOutOfRangeException` in `SfntTables`.

Finding 15 is the one I would raise above its severity. Ten separate bail-out paths in the interpreter return silently, and `Result` already carries `IsSymbolFont` and `Unmapped` for exactly this kind of reporting. A font that converts into partially wrong glyphs while the report says it worked is worse for the user than one that refuses — and it is the outcome most of the other findings produce.

Two claims in the project's own documentation do not survive contact with this code, and both are worth writing down rather than discovering twice: the 10-second per-file limit does not apply to Type 1 conversion, and the AFM width policy stated at `Type1Converter.cs:94` is inverted in the common case by `AfmPfmReader.cs:70-76` (finding 12).

I modified no files.
