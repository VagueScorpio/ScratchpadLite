# Independent Inspector — Font Pipeline (`src/ScratchpadLite.Core/Fonts/`, excluding `Type1/`)

## Files read

| File | Lines | Status |
|---|---|---|
| `src/ScratchpadLite.Core/Fonts/EotDecoder.cs` | 219 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/FontCache.cs` | 158 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/FontEmbedding.cs` | 416 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/FontFileKind.cs` | 223 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/FontIndex.cs` | 258 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/FontInspector.cs` | 414 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/FontLicenses.cs` | 295 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/FontPreparer.cs` | 728 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/FontScanner.cs` | 120 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/MacFontExtractor.cs` | 358 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/Sfnt.cs` | 439 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/SfntTables.cs` | 588 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/Substitutions.cs` | 133 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/Type42Extractor.cs` | 211 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/Woff2Decoder.cs` | 870 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/Woff2Reader.cs` | 158 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/WoffDecoder.cs` | 137 | FULLY READ |
| `src/ScratchpadLite.Core/Fonts/ZipFontSource.cs` | 182 | FULLY READ |

Total 5,907 lines. There is no `SfntBuilder.cs` (the container builder is `Sfnt.Build`) and no `FontInspector`/`WoffDecoder` split beyond the above; the directory also contains `Woff2Reader.cs` and `Type42Extractor.cs`, which the brief did not name. Read for cross-reference only (not audited as my batch): `Formats/Limits.cs`, `App/Fonts/FontRegistry.cs`, `App/UI/Dialogs/FontReport.xaml.cs`, `Model/IrNormalizer.cs`, `Directory.Build.props`.

---

## Findings

### 1. `FontIndex` is unsynchronised shared mutable state, and two preparation threads can run on it at once
- **Severity**: Critical
- **Confidence**: Confirmed
- **Category**: G
- **Location**: `FontIndex.cs:100` (the bare `Dictionary`), mutated at `FontIndex.cs:193` (`Put`), `FontIndex.cs:221` (`Remove`), read at `FontIndex.cs:104` (`Entries`), `FontIndex.cs:160` (`Save`), `FontIndex.cs:238` (`Usable`). Drivers: `FontPreparer.cs:137`, `FontPreparer.cs:508`, `FontPreparer.cs:526`, `FontPreparer.cs:535`, `FontPreparer.cs:158`. Consumers on other threads: `App/Fonts/FontRegistry.cs:112` (`Index` property), `App/UI/Dialogs/FontReport.xaml.cs:52`, `App/UI/MainWindow.Embedding.cs:50`, `FontEmbedding.cs:218`.
- **What is wrong**: `_byPath` is a plain `Dictionary<string, Entry>` with no lock, no `ConcurrentDictionary`, no copy-on-write. `FontPreparer.CheckFolder` writes to it from a background thread for the whole pass while the UI thread reads the same instance through `FontRegistry.Index`. Worse, `FontRegistry.Reload()` (`FontRegistry.cs:116-128`) creates a new `CancellationTokenSource`, assigns `_work`, and starts a new thread **without cancelling the previous one**, so two threads can be inside `CheckFolder(_index)` simultaneously.
- **How it fails**: Two concurrent `Put` calls on one `Dictionary` can corrupt its bucket chains — the classic outcome is a hung thread spinning inside `Dictionary.FindValue`, or an `IndexOutOfRangeException` from inside BCL code. Separately, a UI-thread enumeration of `Entries` / `Usable()` while the prep thread adds a *new* key throws `InvalidOperationException: Collection was modified` — opening the Font Report during a first-run preparation pass is exactly that window. `FontIndex.Save` (line 160) enumerates `_byPath.Values` and is just as exposed.
- **Evidence**: `FontIndex.cs:100` `private readonly Dictionary<string, Entry> _byPath = new(StringComparer.OrdinalIgnoreCase);` — no synchronisation anywhere in the file; the only comment on the subject is `FontRegistry.cs:89` "Its rows are read, never edited", which is a statement about intent, not a guard. `FontRegistry.Reload()` never calls `_work?.Cancel()` before overwriting `_work`.
- **Recommended fix**: Give `FontIndex` a private lock object and take it in `Put`, `Find`, `IsUnchanged`, `PruneMissing`, `Save`; have `Entries` and `Usable()` return a snapshot (`ToList()` under the lock) rather than the live `Values` view. Independently, make `Reload()` cancel and join the previous pass before starting a new one.
- **Fix risk**: Medium. Returning snapshots changes the allocation profile of `LoadIndexAndRegister` and the Font Report (one list per call, not per entry — negligible). The `Reload` change must not deadlock on the UI thread: cancel, do not `Join`, and let the old pass exit on its own token.

### 2. `MarkDuplicates` runs before `PruneMissing`, so deleting one copy of a font can hide the surviving copy for two sessions
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: B, C
- **Location**: `FontPreparer.cs:156` and `FontPreparer.cs:158` (the ordering); logic at `FontPreparer.cs:498-542`; `FontIndex.cs:204-235`.
- **What is wrong**: `MarkDuplicates(index)` groups **every** entry still in the index, including entries whose source file has just been deleted — they are not removed until `PruneMissing` on the next line. `Preference` (line 500-506) ranks `Direct` best, so a just-deleted `.otf` wins the group and the surviving `.woff` is rewritten as `Status = Duplicate, Message = "Duplicate of Foo.otf"`. `PruneMissing` then deletes the `.otf` card.
- **How it fails**: User has `Foo.otf` and `Foo.woff` (the normal shape of a downloaded web-font bundle) and deletes the `.otf`. After the pass, `Foo.woff` is `Duplicate`, so `IsUsable` (`FontIndex.cs:94`) is false and the family drops out of the picker. It does not come back that session. It does not come back next session either: `LoadIndexAndRegister` registers only `_index.Usable()`, so `Foo.woff` is skipped; `CheckFolder` then finds nothing changed, and `MarkDuplicates` promotes it back to `Converted` (line 524-531) but **does not invoke `onFamiliesReady` and does not contribute to `Result.Prepared` or `Result.Removed`**, so `AnythingChanged` is false and `FontRegistry` never raises `FontsChanged`. The family reappears only on the third launch.
- **Evidence**: `FontPreparer.cs:156-162` — `MarkDuplicates(index); var released = index.PruneMissing(present);`. `FontPreparer.cs:38` — `AnythingChanged => Prepared > 0 || Removed > 0`, and `Removed` is `released.Count` (line 174), i.e. only cache *files* deleted, so status changes made by `MarkDuplicates` are invisible to the caller.
- **Recommended fix**: Call `PruneMissing` before `MarkDuplicates`. Additionally, have `MarkDuplicates` report whether it changed any status and fold that into `AnythingChanged` (or track a dirty flag on `FontIndex`).
- **Fix risk**: Low. Reordering two statements; `present` is already fully built by line 154. The `AnythingChanged` change makes the UI refresh slightly more often, which is the correct direction.

### 3. A Mac container can drive unbounded allocation: the per-resource size cap is never accumulated, and resource references may overlap
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: A, F, I
- **Location**: `MacFontExtractor.cs:221` (per-resource check), `MacFontExtractor.cs:223` + `:227` + `:231` (accumulation), `MacFontExtractor.cs:243` (second copy), `MacFontExtractor.cs:299` / `:302` (POST accumulation). Reached from `FontPreparer.cs:237-239`.
- **What is wrong**: `Limits.CheckDecodedFontSize(length)` is applied to **each** resource (100 MB cap each) but nothing caps the total. The reference list gives a 24-bit `resourceOffset` per entry with no uniqueness requirement, so many references — up to `(count+1)` per type, `count` being a `ushort`, and the type list may repeat the `sfnt` type — can all point at the **same** large resource. Each one is materialised with `.ToArray()` into `sfnts`, and `sfnts` is still reachable at line 254/257 while `rebuilt` (line 243) holds a second, rebuilt copy of every one of them.
- **How it fails**: A ~1 MB `.dfont` containing one 900 KB `sfnt` resource and 65,536 reference entries pointing at it causes ~59 GB of allocation in a tight loop; a 50 MB container with a 40 MB resource and 65,536 references is far worse. The result is `OutOfMemoryException`, which is swallowed by `FontPreparer.cs:265`'s catch-all into a "Failed" report row — but only after the process has ballooned and very likely thrashed the machine. There is **no timeout protection** on this path (see finding 4).
- **Evidence**: `MacFontExtractor.cs:190` `for (var r = 0; r < count; r++)` with `count = ReadUInt16BigEndian(entry[4..]) + 1` (line 179), and nothing between lines 204 and 223 that rejects a repeated `resourceOffset` or tracks a running total. `Limits.MaxDecodedFontBytes` is 100 MB per call.
- **Recommended fix**: Track a running total across the whole container and `Limits.CheckDecodedFontSize(total)`; cap the number of extracted resources (the blueprint's "one level, bounded" spirit — 1,024 is already the collection cap in `Sfnt.cs:195`); de-duplicate by `resourceOffset`; and drop `sfnts` (set to `null` / clear it) before building the failure message so the two copies are not live at once.
- **Fix risk**: Low. Add a counter and a `HashSet<uint>` of seen offsets. No format behaviour changes for honest files.

### 4. The documented 10-second per-file limit is only enforced for zip archives — every other decoder runs with no timeout
- **Severity**: High
- **Confidence**: Confirmed
- **Category**: A, E, N
- **Location**: `FontPreparer.cs:192-193` (the token is created), `FontPreparer.cs:199` (the only consumer), `FontPreparer.cs:261` (the catch that can therefore almost never fire). Unprotected call sites: `FontPreparer.cs:204`, `:224-230`, `:239` (`PrepareMacContainer`), `:244` (`PrepareBytes` → every decoder).
- **What is wrong**: `perFile.CancelAfter(PerFileLimit)` is set up, but `perFile.Token` is passed only to `PrepareArchive`. `PrepareBytes`, `PrepareMacContainer`, `WoffDecoder`, `Woff2Decoder`, `EotDecoder`, `Type42Extractor` and `Type1Converter` take no `CancellationToken` at all.
- **How it fails**: Any pathological non-zip font — the Mac resource bomb in finding 3, a Type 42 that makes `Reassemble` run twice over a 50 MB hex blob, a WOFF2 with 65,535 glyphs each decoding thousands of points — runs to completion or to `OutOfMemoryException`, with no deadline. The folder-check thread simply never returns, so `IndexReady` and the status bar stall indefinitely. `catch (OperationCanceledException) when (!ct.IsCancellationRequested)` at line 261 is effectively unreachable for non-zip files.
- **Evidence**: `FontPreparer.cs:30` documents "How long one file gets before it is abandoned (Section 6.6.2)". `perFile.Token` appears exactly once in the file, at line 199.
- **Recommended fix**: Thread the token through `PrepareBytes` and `PrepareMacContainer` and check it in the loops that can run long: `MacFontExtractor.cs:190`, `Woff2Decoder.cs:358`, `Type42Extractor.cs:63` and `:132`, and `WoffDecoder.cs:65`. A `ct.ThrowIfCancellationRequested()` per glyph/resource/chunk is enough.
- **Fix risk**: Medium. It changes public signatures in Core (`WoffDecoder.ToSfnt`, `Woff2Decoder.ToSfnt`, …) which the tests call; add optional `CancellationToken ct = default` parameters to keep them compiling.

### 5. `FontScanner.Scan` opens and reads every file on every pass, which the class remark says it does not
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B, J
- **Location**: `FontScanner.cs:63` (the unconditional `Classify` call), contradicting `FontScanner.cs:10-20`; also re-run by `FontLicenses.cs:71`.
- **What is wrong**: The remark states "On a launch where nothing has changed, this is all that runs: one recursive directory listing for names, sizes and times… No font is opened and nothing is hashed" and "The one exception is the first 64 bytes of a file whose **size or timestamp has changed**". The code calls `Classify(path)` for every file before anything knows whether it changed — `index.IsUnchanged` is consulted later, in `FontPreparer.cs:99`, and `Found.Kind` is already populated by then.
- **How it fails**: 500 fonts means 500 `FileStream` opens and 500 64-byte reads on every launch and on every `FileSystemWatcher`-triggered reload, not zero. On a cold cache or a network-mounted `fonts/` folder that is the dominant cost of the "nothing changed" path the cache exists to make free. The documented design is not the implemented one.
- **Evidence**: `FontScanner.cs:48-74` — `var kind = Classify(path);` sits inside the enumeration loop with no change test; `Classify` opens a `FileStream` at line 102.
- **Recommended fix**: Either carry the previous pass's `Kind` in the index and classify only when size/timestamp differ (which is what the remark describes), or correct the remark. The first is the behaviour the blueprint's speed rule wants.
- **Fix risk**: Medium. `Found.Kind` is consumed in several places (`FontPreparer.cs:71`, `:197`, `:237`; `FontLicenses.cs:73`, `:79`) and would become nullable or deferred; `FontIndex.Entry.Kind` already stores it, so the data is there.

### 6. `FontInspector.EmbeddingRights` mislabels fsType and never reports the one restriction that matters; three sites disagree about the same flag
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B, C
- **Location**: `FontInspector.cs:55-62`; sibling sites `FontLicenses.cs:150-153`, `FontEmbedding.cs:116-119`, `FontEmbedding.cs:122-130`. Consumed at `FontLicenses.cs:141` (the shipped FONT_LICENSES.txt) and by the Font Report.
- **What is wrong**: `FontEmbedding.RightsAllow` is correct — it checks both `0x0200` (bitmap-embedding-only) and `0x0002` (Restricted License). The other two sites check only `0x0200`:
  - `FontInspector.cs:57` returns `"Restricted (no embedding)"` for `0x0200`, which actually means *bitmap embedding only*; a font that is merely installable-but-no-bitmap-outlines gets labelled Restricted.
  - A font with `fsType = 0x0002` — the foundry explicitly forbidding embedding — matches no arm (the switch value `FsType & 0x000F` is `2`, not `0`, and bits 3 and 2 are clear) and falls to `_ => $"fsType 0x{FsType:X4}"`.
  - `FontLicenses.cs:150` flags "embedding is Restricted" on `0x0200` and **never flags `0x0002` at all**.
- **How it fails**: The Font Report shows `fsType 0x0002` instead of "Restricted", and `FONT_LICENSES.txt` — whose stated job (`FontLicenses.cs:14-20`) is "to make sure nobody has to go looking" before shipping — omits the single most important licence flag from its "NEEDS A DECISION BEFORE SHIPPING" list. Also, `fsType = 0x0006` is reported as "Preview and print" by `EmbeddingRights` while `RightsAllow` refuses it as restricted: the report and the embedder disagree about the same font.
- **Evidence**: `FontInspector.cs:55` `=> (FsType & 0x000F) switch { _ when (FsType & 0x0200) != 0 => "Restricted (no embedding)", 0 => "Installable", … _ => $"fsType 0x{FsType:X4}" }`. `FontLicenses.cs:150` `if ((info.FsType & 0x0200) != 0)`.
- **Recommended fix**: Make `FontEmbedding.RightsAllow`/`RightsPhrase` the single source of truth and have `EmbeddingRights` and `FontLicenses.Add` call it. At minimum add a `(FsType & 0x0002) != 0 => "Restricted (no embedding)"` arm first in `EmbeddingRights` and relabel `0x0200` as "Bitmap embedding only", and flag `0x0002` in `FontLicenses`.
- **Fix risk**: Low. Report text only; `RightsAllow` (the gate that actually controls embedding) is already correct, so no document changes behaviour.

### 7. `WoffDecoder.ReadAll`'s fast path double-applies the segment offset, and has never executed
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: A, D
- **Location**: `WoffDecoder.cs:126-136`, specifically line 130. Unique in the batch — `grep` for `TryGetBuffer` across `src/` returns only this site.
- **What is wrong**: `buffer` is an `ArraySegment<byte>`. `ArraySegment<T>.AsSpan()` already applies `Offset`; the three-argument `AsSpan(start, length)` overload starts at `segment.Offset + start`. Passing `buffer.Offset` as `start` therefore skips `2 × Offset` bytes. It is also unreachable: every stream that reaches `ToSfnt` is built by `FontPreparer.AsStream` (`FontPreparer.cs:708-709`) with `new MemoryStream(array, offset, count, writable: false)`, which creates a **non-exposable** stream, so `TryGetBuffer` returns `false` and control always falls through to the `CopyTo` path at line 133.
- **How it fails**: If anything ever hands `ToSfnt` an exposable `MemoryStream` with a non-zero offset, the decoder silently reads the wrong bytes (reported as "this is not a WOFF 1.0 file") or throws `ArgumentOutOfRangeException` when `2 × Offset + Count` exceeds the array. Today the only cost is that the "avoid a copy" optimisation does not happen: every WOFF is copied in full by `CopyTo` and then again by `ToArray()`.
- **Evidence**: `WoffDecoder.cs:130` `return buffer.AsSpan(buffer.Offset, buffer.Count).ToArray();`.
- **Recommended fix**: `return buffer.AsSpan().ToArray();` — or, better, avoid the copy entirely by keeping the `ArraySegment` and slicing it, and accept an `ArraySegment<byte>`/`ReadOnlySpan<byte>` overload the way the other decoders do.
- **Fix risk**: Low.

### 8. `Zip` members that are too large vanish without a Font Report row, and an entry of exactly the cap is rejected
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: E, B
- **Location**: `ZipFontSource.cs:94-97` (silent skip), `ZipFontSource.cs:169-178` (off-by-one and the wrong message), consumed by `FontPreparer.cs:282-310`.
- **What is wrong**: Two problems. (a) Line 94 `if (entry.Length > Limits.MaxFontFileBytes) continue;` drops the entry with no log and no index card, so it appears nowhere in the Font Report — the user sees a zip of 300 fonts report 299 with no explanation. The on-disk equivalent produces a `Skipped` card with a reason (`FontPreparer.cs:208`). (b) In `Read(ZipArchiveEntry)`, `remaining` starts at `MaxFontFileBytes` and the loop throws when `remaining <= 0`, so an entry of *exactly* 50 MB is rejected; the exception message, "the entry is larger than its directory claims", describes a different condition from the one that fired (it fires on exceeding the absolute cap, whatever the directory said). That `InvalidDataException` is then caught at line 104 and logged, again producing no report row.
- **How it fails**: Silent data loss from the user's point of view. The blueprint's rule (`FontPreparer.cs:18-20`) is that "one broken font produces one row in the Font Report"; these two paths produce none.
- **Evidence**: `ZipFontSource.cs:174-177` `remaining -= read; if (remaining <= 0) { throw new InvalidDataException("the entry is larger than its directory claims"); }`.
- **Recommended fix**: Change the guard to `if (remaining < 0)` after subtracting (or test before writing), reword the message to name the cap, and have `ForEachMember` yield a member carrying the refusal (or take a second `Action<string,string>` for refusals) so `PrepareArchive` can emit a `Skipped` card.
- **Fix risk**: Low for (b); Medium for (a) because it changes the `ForEachMember` contract that `FontPreparer` and the tests use.

### 9. `MemoryStream` capacity in the zip reader trusts the number the comment two lines below says must not be trusted
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: F, J, I
- **Location**: `ZipFontSource.cs:161`, with the contradicting comment at `ZipFontSource.cs:163-164`.
- **What is wrong**: `new MemoryStream(capacity: (int)Math.Min(entry.Length, Limits.MaxFontFileBytes))` sizes the buffer from the archive's declared uncompressed length. The very next comment reads "Copied with its own cap rather than trusting `entry.Length`, which is taken from the archive's own directory and need not be true."
- **How it fails**: An archive whose central directory declares 50 MB for each of 10,000 one-byte entries causes 10,000 eager 50 MB allocations — all of them large-object-heap allocations, in a loop, for entries that read one byte each. `Limits.CheckZip`'s 1 GB total cap (`Limits.cs:66`) is computed from the same declared numbers and, as the coordinator notes, is never compared to reality, so it does not bound this. The *read* is correctly capped (line 165), so this is heap churn and LOH fragmentation rather than a hard bomb.
- **Evidence**: lines 161-165 as quoted.
- **Recommended fix**: Use a modest fixed capacity (e.g. 64 KB) and let the stream grow, or cap the hint at something like 1 MB. The read loop already enforces the real limit.
- **Fix risk**: Low.

### 10. `Woff2Decoder` never cross-checks the transformed `glyf`'s glyph count against `maxp`, and accepts transformed `glyf` with untransformed `loca`
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: A, B
- **Location**: `Woff2Decoder.cs:284` (`numGlyphs` from the transformed glyf header), `Woff2Decoder.cs:237-242` and `:247-264` (the loca branch), `Woff2Decoder.cs:832-840` (`ReadNumGlyphs`, the only place maxp is consulted).
- **What is wrong**: `ReconstructGlyf` builds `loca` with `numGlyphs + 1` entries from a count it reads out of the transformed glyf table, and `maxp` is passed through verbatim with its own, possibly different, `numGlyphs`. The two are compared only inside `XMin` (`Woff2Decoder.cs:813`), which runs only when the `hmtx` transform omits a side-bearing array. Separately, if `glyf` declares `transformVersion == 0` (transformed) while `loca` declares something else, the `loca` entry falls to the `else` at line 247 and is served from `stored[LocaTag]` — an arbitrary byte array with no relation to the glyf that was just rebuilt — and the `entry.Transformed` throw at line 251 does not fire because loca's `Transformed` is false.
- **How it fails**: Case one: a font where maxp says 100 glyphs and the glyf header says 50 is accepted and cached; DirectWrite then indexes loca beyond its 51 entries. Case two: a silently corrupt font — glyf rebuilt from the streams, loca describing something else — written to the cache and registered. Google's reference decoder rejects both.
- **Evidence**: `Woff2Decoder.cs:278-284` reads `numGlyphs` locally and never compares it; `Woff2Decoder.cs:237` `else if (entry.Tag == LocaTag && glyf is not null)` is the only path that substitutes the rebuilt loca.
- **Recommended fix**: In `Reassemble`, after `ReconstructGlyf`, compare `glyf.XMin.Length` to `ReadNumGlyphs(stored)` and throw a `FontFormatException` on mismatch. Require that if either of glyf/loca is transformed, both are, and that the loca entry's `OriginalLength` is 0.
- **Fix risk**: Low. It only adds refusals; the round-trip tests use well-formed fonts.

### 11. A zero-point contour produces a glyph claiming 65,536 points
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: A, B
- **Location**: `Woff2Decoder.cs:461-471`, specifically line 470.
- **What is wrong**: `endPoints[c] = (ushort)(total - 1)` with no check that `total > 0`. If the first contour's `Read255UInt16` returns 0, `total` is 0 and the cast of `-1` gives `0xFFFF`.
- **How it fails**: The emitted glyph has `endPtsOfContours[0] = 0xFFFF` — "this contour ends at point 65535" — while `flagStream.ReadBytes(0)` means the glyph carries no flags and no coordinates. The font is written to the cache and handed to WPF; a consumer that trusts `endPt` to size its point array reads far past the glyph. DirectWrite is likely to reject it, but this program has produced an internally inconsistent font from a malformed input rather than refusing it.
- **Evidence**: `Woff2Decoder.cs:463-470` — the only validation is the upper bound at line 465.
- **Recommended fix**: Reject `total == 0` for any contour (`throw new FontFormatException($"contour {c} has no points")`), which is also what the TrueType format requires.
- **Fix risk**: Low.

### 12. `FontEmbedding.ForSave` matches the carried fonts case-sensitively while everything around it is case-insensitive
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: C
- **Location**: `FontEmbedding.cs:164`, against `FontEmbedding.cs:188`, `FontEmbedding.cs:216`, `FontEmbedding.cs:219`, `FontEmbedding.cs:279`, `FontEmbedding.cs:288`. The set's comparer is fixed at `Model/IrNormalizer.cs:54` (`new SortedSet<string>(document.FontsUsed, StringComparer.Ordinal)`) and defaults to `new HashSet<string>()` at `App/Services/DocumentSession.cs:131`.
- **What is wrong**: `used.Contains(font.Family)` delegates to whatever comparer the caller's set has. Every other family comparison in the file explicitly specifies `OrdinalIgnoreCase`. The set that reaches it is Ordinal.
- **How it fails**: A document whose runs name the family "arial" but whose embedded-font table spells it "Arial" (or any case difference introduced by a round trip through another word processor) drops the carried font on save — the exact outcome the remark at `FontEmbedding.cs:138-143` says must never happen: "taking it out would be deciding on the user's behalf that their document should stop looking the way it looks everywhere else — and they would find out on somebody else's PC." It is silent: the font is not added to `Left` either, because `Left` is only populated by `Plan`.
- **Evidence**: `FontEmbedding.cs:164` `if (used.Contains(font.Family) && taken.Add((font.Family, font.Face)))`.
- **Recommended fix**: Build a local `HashSet<string>(used, StringComparer.OrdinalIgnoreCase)` at the top of `ForSave` and test against that; also give the `taken` tuple sets a case-insensitive comparer.
- **Fix risk**: Low.

### 13. `FontLicenses.Generate` reads whole files with no size cap, and `OutOfMemoryException` is not caught
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: A, F
- **Location**: `FontLicenses.cs:110`, with the catch filter at `FontLicenses.cs:88-90`.
- **What is wrong**: `File.ReadAllBytes(found.Path)` with no `Limits.CheckFileSize`, unlike `FontPreparer.cs:204` which caps the same files at `MaxFontFileBytes`. The catch filter lists `FontFormatException`, `IOException`, `UnauthorizedAccessException` and `FileTooLargeException` — but nothing on this path can throw `FileTooLargeException`, and `OutOfMemoryException` is not in the list.
- **How it fails**: A 3 GB file named `.ttf` in `fonts/` makes `--font-licenses` (invoked by `build/build.ps1:85` via `App.xaml.cs:107`) throw `OutOfMemoryException` out of `Generate`, failing the release build with a stack trace instead of a "could not be read" line in the report.
- **Evidence**: `FontLicenses.cs:108-112`; compare `FontPreparer.cs:204` `Limits.CheckFileSize(file.Path, Limits.MaxFontFileBytes);`.
- **Recommended fix**: Call `Limits.CheckFileSize(found.Path, Limits.MaxFontFileBytes)` at the top of `ReadInfo`; `FileTooLargeException` is already in the filter, so the entry lands in the "COULD NOT BE READ" section as intended.
- **Fix risk**: Low.

### 14. `FONT_LICENSES.txt` is not reproducible across machines, and skips every format except TTF/OTF/WOFF/WOFF2
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: O, B, E
- **Location**: `FontLicenses.cs:242` (`StringComparer.CurrentCultureIgnoreCase`), `FontLicenses.cs:205` (`OrderBy(f => f.Name)` with no comparer — also culture-sensitive), against `FontLicenses.cs:248` and `:275` (`StringComparer.Ordinal`). Format filter at `FontLicenses.cs:79-82`. Last-writer-wins at `FontLicenses.cs:141`.
- **What is wrong**: Three different orderings in one rendering function, two of them culture-dependent (`InvariantGlobalization` is explicitly `false` — `App.csproj:34`). Separately, line 79 inspects only `Direct`, `Woff` and `Woff2`, so a bundled `.pfb`, `.eot`, `.t42`, `.dfont` or `.zip` contributes no copyright, no licence URL and **no line saying it was not inspected**. And line 141 assigns `family.Embedding` rather than `??=`, so for a multi-face family the reported rights are whichever file the enumeration reached last, while `Copyright`/`License`/`Url` on the same lines above take the first.
- **How it fails**: The generated file — which ships inside the zip whose SHA-256 is published in `CHANGELOG.txt` — differs between a machine with a Turkish or Swedish locale and the release machine, so the documented hash cannot be reproduced. And the shipped licence file is silently incomplete for any bundled Type 1 or EOT font.
- **Evidence**: lines 205, 242, 248, 275 as quoted; `FontLicenses.cs:79` `if (found.Kind is not (FontFileKind.Direct or FontFileKind.Woff or FontFileKind.Woff2)) { continue; }`.
- **Recommended fix**: Use `StringComparer.Ordinal` (or `OrdinalIgnoreCase`) for every ordering in `Render`. List uninspected font kinds in their own section. Change line 141 to `??=` or compute the family's most restrictive rights.
- **Fix risk**: Low. The output text changes, so any test asserting on it needs updating.

### 15. `FontCache.TryRead` and `PathFor` do not sanitise the cached file name that `Remove` guards against
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: H
- **Location**: `FontCache.cs:47` (`TryRead`), `FontCache.cs:64` (`PathFor`), against the guard at `FontCache.cs:118-125` (`Remove`). `TryRead` is passed as a delegate at `App/UI/MainWindow.Embedding.cs:51` and `FontEmbedding.cs:249`.
- **What is wrong**: `Remove` explicitly refuses a name with a path in it — "Guards against an index entry whose name has a path in it reaching outside the cache folder" — but `TryRead` and `PathFor` call `Path.Combine(AppPaths.FontCacheDir, cachedFileName)` with no such check. `Path.Combine` with a rooted second argument discards the first entirely.
- **How it fails**: An `index.json` whose `cachedFile` is `C:\Users\…\id_rsa` or `..\..\settings.json` makes `TryRead` read that file and `FontEmbedding.Plan` embed its bytes into the next saved document. `index.json` lives in the app's own data folder, so this needs local file access to exploit — but the author already decided this value is not to be trusted (the `Remove` guard), and two of three call sites do not honour that decision.
- **Evidence**: `FontCache.cs:120-121` `var name = Path.GetFileName(cachedFileName); if (name != cachedFileName) { … return; }` — absent from lines 38-58 and 60-65.
- **Recommended fix**: Extract the guard into a private `SafeName(string)` helper and use it in all three methods.
- **Fix risk**: Low.

### 16. `SfntTables` writes several file-format fields with unchecked narrowing casts, and validates neither `UnitsPerEm` nor the glyph count
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: A, B
- **Location**: `SfntTables.cs:126` (`(ushort)metrics.UnitsPerEm`), `:169` / `:183` / `:190` (`(ushort)glyphCount`), `:305-306` (`(ushort)Math.Max(0, ascender)`), `:390-391` (`(ushort)length`, `(ushort)offset`), `:511` (`(ushort)length`), `:513` / `:516` / `:519` (segment-count arithmetic), and `Sfnt.cs:101` / `:105`. Entry point without validation: `SfntTables.cs:84-93`.
- **What is wrong**: `Build` validates only `glyphCount == 0`. It does not validate `UnitsPerEm` (a 0 reaches `head` as `unitsPerEm = 0`, and `Os2` multiplies it to produce all-zero metrics), does not validate `glyphCount <= 65535` (so `maxp`/`hhea` declare a truncated count while `Hmtx` allocates `glyphCount * 4` bytes), does not check that `BBox` has four elements before indexing `BBox[0..3]` at lines 95-96 and 135-138, and clamps `usWinAscent`/`usWinDescent` with a raw `(ushort)` cast while every neighbouring field goes through `Clamp` (line 586). In `Format4`, `length = 16 + segCount * 8` is written as `(ushort)length` (line 511) with no cap, so a cmap with more than ~8,190 segments silently records a wrong subtable length.
- **How it fails**: A `Metrics` with `UnitsPerEm = 0` produces a font whose `unitsPerEm` is 0 — the divide-by-zero case for any consumer that scales by it. A `Metrics` with `BBox = []` throws `IndexOutOfRangeException` out of Core. Both are reachable only from the Type 1 converter, which is another inspector's file, so I cannot say whether they occur today — but `Metrics` is a public record with `init` setters and `Build` is public, so nothing in this file prevents them.
- **Evidence**: `SfntTables.cs:88-93` is the whole of the validation; `SfntTables.cs:95` `Math.Max(metrics.BBox[3], 0)` indexes without a length check.
- **Recommended fix**: At the top of `Build`, throw `FontFormatException` unless `UnitsPerEm` is in 16..16384, `BBox.Length == 4`, and `glyphCount <= 65535`; route lines 305-306 through `Clamp`-style clamping; cap `Format4`'s segment count and throw when `length > ushort.MaxValue`.
- **Fix risk**: Low, but it turns some currently-silent corruption into a refusal, so a Type 1 font that happens to convert today might start reporting a failure — which is the correct outcome and worth checking against the test corpus.

### 17. `FontInspector.MapsCharacter` overflows its own bounds check
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: A
- **Location**: `FontInspector.cs:301-308`.
- **What is wrong**: `offset` is a `uint` read from the file; `if (offset + 4 > (uint)cmap.Length) continue;` wraps. For `offset` in `0xFFFFFFFC..0xFFFFFFFF`, `offset + 4` is 0..3, the guard passes, and line 308 evaluates `span[(int)offset..]` where `(int)0xFFFFFFFF` is `-1`.
- **How it fails**: `ArgumentOutOfRangeException` from the span slice. It does not crash the app only because `HasLatin` (line 277) happens to catch `ArgumentOutOfRangeException` alongside `FontFormatException` — a catch that reads like belt-and-braces but is in fact the only thing standing between a crafted cmap and an exception escaping into `PrepareBytes`, whose own filter (`FontPreparer.cs:445`) does not list it. Any `offset >= 0x80000000` reaches the same place.
- **Evidence**: `FontInspector.cs:303` `if (offset + 4 > (uint)cmap.Length)`.
- **Recommended fix**: `if (offset > (uint)cmap.Length - 4)` (with `cmap.Length >= 4` already guaranteed by line 285), matching the overflow-safe idiom used correctly at `Sfnt.cs:165`, `Sfnt.cs:265` and `WoffDecoder.cs:74`.
- **Fix risk**: Low.

### 18. A font mapping U+FFFF produces a cmap with two segments ending at 0xFFFF
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `SfntTables.cs:503`, reachable because `SfntTables.cs:424` admits `0xFFFF` (`pair.Key is > 0 and <= 0xFFFF`).
- **What is wrong**: After building segments from the map, line 503 unconditionally appends the required terminal segment `(0xFFFF, 0xFFFF, 1)`. If the map already contained U+FFFF, the loop has already emitted a segment ending at `0xFFFF`.
- **How it fails**: Format 4 requires `endCode` to be strictly increasing so that the `searchRange`/`entrySelector` binary search works. Two segments ending at `0xFFFF` make the subtable invalid; a binary-searching consumer may find either, and `rangeShift` no longer describes the array. U+FFFF is a noncharacter, so this needs an odd or hostile source font rather than a normal one.
- **Evidence**: `SfntTables.cs:498-503`.
- **Recommended fix**: Append the terminal segment only when the last segment's `End < 0xFFFF`; otherwise extend the existing one or drop `0xFFFF` from the map at line 424.
- **Fix risk**: Low.

### 19. `OutlineBeside` reads up to four whole files to answer a yes/no question, and the folder it computes is discarded
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: F, J, D
- **Location**: `FontPreparer.cs:585-601`; the delegate it calls is `FontPreparer.cs:621-649` (disk) and `ZipFontSource.cs:129-150` (zip).
- **What is wrong**: `sibling(...)` returns `byte[]?`; `OutlineBeside` tests only `is not null` and throws the bytes away, four times per metrics file. On disk, each call runs a full `Directory.EnumerateFiles(folder)` scan (line 633) and then `File.ReadAllBytes` — a `.pfb` can be tens of megabytes. Inside a zip, each call linearly scans `archive.Entries` (line 133) and decompresses the match. Also, line 587's `folder` is combined into the lookup key at line 594 but both delegates immediately reduce the argument to `Path.GetFileName(wanted)` / a slash-normalised name, so the directory part is computed and discarded.
- **How it fails**: A `fonts/` folder of 2,000 files with 500 `.pfm`/`.afm` metrics files costs 500 × 4 = 2,000 directory enumerations of 2,000 entries each, plus up to 2,000 full file reads, to decide which `Skipped` message to print. Inside a 10,000-entry zip the entry scan is 4 × 10,000 per metrics member.
- **Evidence**: `FontPreparer.cs:594` `if (sibling(Path.Combine(folder, candidate)) is not null)`; `FontPreparer.cs:629` `var name = Path.GetFileName(wanted);`.
- **Recommended fix**: Add an existence-only probe to the sibling contract (`Func<string, bool> siblingExists`, or return the length instead of the bytes), and build the directory listing once per folder per pass instead of per lookup.
- **Fix risk**: Medium — the same `sibling` delegate is handed to `Type1.Type1Converter.Convert` (`FontPreparer.cs:421`), so the contract change touches another inspector's file.

### 20. `ReleaseMemoryAfterBurst` claims its pause costs the user nothing; a blocking compacting Gen2 GC stops the UI thread too
- **Severity**: Medium
- **Confidence**: Likely
- **Category**: G, J
- **Location**: `FontPreparer.cs:562-579`, with the claim at `FontPreparer.cs:557-560`.
- **What is wrong**: The remark says "It runs on the preparation thread, which is below normal priority and has no deadline, so the pause costs the user nothing." A `GC.Collect(MaxGeneration, Forced, blocking: true, compacting: true)` suspends every managed thread in the process, including the WPF dispatcher. Thread priority has no bearing on it. Setting `GCSettings.LargeObjectHeapCompactionMode` is also a process-wide mutation made from a worker thread.
- **How it fails**: After a first-run pass over a large `fonts/` folder, the user gets a single stop-the-world pause — hundreds of milliseconds on a multi-hundred-megabyte heap, LOH compaction being the expensive part — while they are typing. The startup budget is unaffected (this is post-first-frame), but the stated justification for accepting the pause is wrong.
- **Evidence**: `FontPreparer.cs:564-567`.
- **Recommended fix**: Either accept it and correct the comment, or use `GCCollectionMode.Aggressive`/a non-blocking collect, or schedule it on an idle dispatcher callback so the pause lands when nothing is being typed. Measure it — the project's own habit — rather than asserting either way.
- **Fix risk**: Low to change the comment; Medium to change the collection strategy, since the 400 MB → 450 MB figure quoted in the remark was presumably measured with this exact call.

### 21. `Type42Extractor` implements a padding rule the class remark says it does not, and rejects the `dup n <…> put` form of `/sfnts`
- **Severity**: Medium
- **Confidence**: Confirmed (padding rule) / Likely (array form)
- **Category**: B
- **Location**: `Type42Extractor.cs:90-93` against the remark at `Type42Extractor.cs:19-24`; `Type42Extractor.cs:143-147`.
- **What is wrong**: (a) The remark states "The pad only applies to a string that was split from a longer run… What distinguishes them: **only a string of the maximum chunk size has been split**." The code never looks at the chunk size relative to a maximum; it strips a byte from every even-length non-final chunk, and compensates by trying both global settings (line 63). A font whose `/sfnts` mixes split and unsplit strings cannot be read by either setting. (b) Line 143 searches for `" def"` from `at` and breaks if it appears before the next `'<'`. The `dup n <…> put` layout of `/sfnts` — which Adobe TN #5012 documents alongside the array-literal form, e.g. `/sfnts 12 array def dup 0 <0001…> put` — puts `" def"` before the first hex string, so `ReadHexStrings` returns nothing and the font is rejected as "the /sfnts array is empty".
- **How it fails**: Legitimate Type 42 fonts are reported as unsupported. I have not run a `dup/put` sample through it, hence Likely on (b).
- **Evidence**: `Type42Extractor.cs:90` `var padded = stripPadding && i < chunks.Count - 1 && chunk.Length % 2 == 0 && chunk.Length > 1;` — no comparison against a maximum chunk length. `Type42Extractor.cs:143-147` as quoted.
- **Recommended fix**: For (a), implement the documented rule — strip only from chunks whose length equals the largest chunk length seen (or 65,534/65,535) — which also removes the need to try both. For (b), terminate the scan on the array's closing delimiter or on `/`+keyword rather than on the first `" def"`, and add a `dup/put` fixture.
- **Fix risk**: Medium. The "try both" fallback is load-bearing for the current test corpus; changing the rule needs the round-trip tests re-run.

### 22. A Mac suitcase holding two Type 1 fonts is joined into one corrupt PFB
- **Severity**: Medium
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `MacFontExtractor.cs:276-338`, specifically the single pair of accumulators at lines 283-284 and the flat `OrderBy(p => p.Id)` at line 286.
- **What is wrong**: `JoinPostResources` concatenates *every* POST resource in the container into one ASCII and one binary stream and returns a single PFB (`return [pfb.ToArray()];`, line 337). Classic Mac suitcases commonly hold several Type 1 families, each with its own run of POST resources (501-5xx for one, a separate run for the next) grouped by `FOND`. Nothing here partitions by family or notices the gap in IDs, and the `FOND` resources are not read at all.
- **How it fails**: Two fonts in one `.dfont` yield one PostScript program with two `eexec` sections concatenated; the Type 1 converter sees a malformed font and the user gets one failure row instead of two fonts.
- **Evidence**: `MacFontExtractor.cs:286` `foreach (var (_, data) in pieces.OrderBy(p => p.Id))` — the ID is discarded after sorting, so runs cannot be distinguished.
- **Recommended fix**: Split `pieces` into runs at the type-5 end markers (or on a gap in the ID sequence) and emit one PFB per run.
- **Fix risk**: Medium. `Extracted.Type1Pfb` already is a list, and `FontPreparer.cs:696-702` already iterates it, so the plumbing exists; the risk is in choosing the split rule correctly.

### 23. Dead code, confirmed by whole-project grep
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: D
- **Locations and evidence** (each verified with `grep -rn` across `src/`, `tests/`, `build/`):
  - `ZipFontSource.cs:37` — the `int depth = 0` parameter is never read inside the method and never passed by any caller. The "one level only" rule is implemented instead at line 117-120.
  - `ZipFontSource.cs:28-31` — `Extract` has **no references anywhere**, not even in tests.
  - `FontIndex.cs:29` — `FontStatus.Removed` has no references anywhere. Its doc claims a behaviour ("The file is gone, but its family stays registered until restart") that nothing implements.
  - `Sfnt.cs:182-218` — `ReadCollection` has no references anywhere; `FontInspector.cs:88` uses `FontOffsets` instead. It is a near-duplicate of `FontOffsets` + `ReadTablesAt`, including the duplicated `1024` limit (`Sfnt.cs:195` and `Sfnt.cs:295`) and the duplicated bounds check (`Sfnt.cs:165-170` vs `Sfnt.cs:265-270`).
  - `Sfnt.cs:131-136` (`ReadTables`), `FontCache.cs:60-65` (`PathFor`), `MacFontExtractor.cs:48` (`ToSfnt`) — referenced only from tests.
  - `MacFontExtractor.cs:153-154` — `nameListOffset` is read from the map and discarded on the next line (`_ = nameListOffset;`).
  - `Sfnt.cs:133-135` — `var (flavor, tables) = …; _ = flavor;`.
  - `FontInspector.cs:220` — `start < 0` is unreachable: `start = storageOffset + offset` with both operands `ushort`.
  - `FontPreparer.cs:603` — `Plural` is used at line 682 but **not** at line 321, where `PrepareArchive` writes `$"{fonts} fonts inside"` and so reports "1 fonts inside" for a single-font zip.
- **Recommended fix**: Delete `Extract`, `ReadCollection`, `FontStatus.Removed`, the `depth` parameter and the two discards; use `Plural` at line 321. Keep the test-only members or mark them `internal` with `InternalsVisibleTo`.
- **Fix risk**: Low. `FontStatus.Removed` is a persisted enum value, so removing it means the JSON of an older index could name a status this build does not know — `FontIndex.CurrentVersion` would need a bump, which is more trouble than the cleanup is worth. Leaving it and documenting it as reserved is the cheaper call.

### 24. `FontIndex.Usable()`'s doc promises duplicate resolution it does not do, and `MarkDuplicates`'s remark overstates what it saves
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B, N
- **Location**: `FontIndex.cs:237-238`; `FontPreparer.cs:493-497`.
- **What is wrong**: `/// <summary>The usable entries, one per family, resolving duplicates.</summary>` sits above `=> _byPath.Values.Where(e => e.IsUsable);` — there is no per-family grouping and no duplicate resolution; that happens earlier, in `MarkDuplicates`, by flipping `Status`. And `MarkDuplicates`'s remark claims "Without this… the cache holds three copies": it does not prevent that. Duplicate entries keep their `CachedFile`, so `PruneMissing`'s `stillUsed` set (`FontIndex.cs:229-232`) protects all three, and the three files differ in content anyway so they hash to three different cache names.
- **How it fails**: Documentation only — but a reader who trusts `Usable()` to be one-per-family will write a caller that registers the same family twice.
- **Evidence**: as quoted.
- **Recommended fix**: Reword both. If per-family uniqueness is wanted, implement it in `Usable()`.
- **Fix risk**: Low.

### 25. `WoffDecoder`'s stored-table condition is `>=` where its comment says "equal"
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `WoffDecoder.cs:86-90`.
- **What is wrong**: The comment reads "compLength equal to origLength means the table was stored as is… **Anything else is deflated.**" The code is `compressedLength >= originalLength ? stored[..(int)originalLength].ToArray() : Inflate(…)`, so `compLength > origLength` — which the WOFF spec makes invalid — is treated as stored-as-is and silently truncated to `originalLength` bytes.
- **How it fails**: A malformed WOFF is accepted with a truncated table rather than refused. The slice itself is in range (`originalLength <= compressedLength <= remaining`), so there is no memory-safety issue.
- **Evidence**: as quoted.
- **Recommended fix**: Either use `==` and refuse `>`, or correct the comment to say the condition is permissive and why.
- **Fix risk**: Low.

### 26. `Woff2Decoder` accepts `numberOfHMetrics == 0`, and reports a loca-without-glyf font with the wrong reason
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B, E
- **Location**: `Woff2Decoder.cs:757-761` and `:769-773`; `Woff2Decoder.cs:251-256`.
- **What is wrong**: (a) Only `numberOfHMetrics > numGlyphs` is rejected; `0` passes, producing an `hmtx` of `numGlyphs * 2` bytes with no advance-width array, which a consumer reads as (advance, lsb) pairs — silently wrong metrics for every glyph. TrueType requires at least one. (b) A font declaring a transformed `loca` with no `glyf` entry reaches line 251 and is reported as "table loca uses transform version 0, which this decoder does not know", when the actual problem is a missing `glyf`.
- **How it fails**: (a) a rendered font with garbage advances rather than a refusal; (b) a misleading Font Report line that sends the user looking for the wrong thing.
- **Evidence**: as quoted.
- **Recommended fix**: Reject `numberOfHMetrics == 0`; add an explicit check for transformed-loca-without-glyf with its own message.
- **Fix risk**: Low.

### 27. `FontFileKind` zip detection ignores the fourth signature byte
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: B
- **Location**: `FontFileKind.cs:173`.
- **What is wrong**: `if (header[0] == 'P' && header[1] == 'K' && header[2] <= 8)` — the comment says it covers `PK\x03\x04` plus the empty-archive (`PK\x05\x06`) and spanned (`PK\x07\x08`) variants, but it accepts `PK\x00`, `PK\x01`, `PK\x02`, `PK\x04`, `PK\x06` and `PK\x08` as well, and never inspects `header[3]`.
- **How it fails**: A non-zip file beginning `PK\x01\x02` (a bare central-directory fragment) is classified `ZipArchive`, then fails to open and is reported as a damaged archive rather than as an unrecognised file.
- **Evidence**: as quoted.
- **Recommended fix**: Test the full two-byte word: `(header[2], header[3])` in `{(3,4), (5,6), (7,8)}`.
- **Fix risk**: Low.

### 28. `FontIndex.Save` and `FontCache.Store` leave `.tmp` files behind when `File.Move` fails
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: E
- **Location**: `FontIndex.cs:164-174`; compare `FontCache.cs:89-105`, which does clean up.
- **What is wrong**: `FontIndex.Save` writes `$"{indexPath}.{Guid:N}.tmp"` and moves it, but its `catch` only logs — the temp file is not deleted. `FontCache.Store` gets this right (`TryDelete(temp)` on both failure paths). Two app instances sharing one data folder each write their own uniquely-named temp and last-writer-wins on the move; the loser's file may be stranded.
- **How it fails**: `data/font_cache/` accumulates orphaned `index.json.<guid>.tmp` files, one per failed save, never cleaned up by anything.
- **Evidence**: `FontIndex.cs:169-174` has no `TryDelete`.
- **Recommended fix**: Mirror `FontCache.Store`'s pattern, and have `CheckFolder` sweep stale `*.tmp` from the cache folder once per pass.
- **Fix risk**: Low.

### 29. Minor hygiene
- **Severity**: Low
- **Confidence**: Confirmed
- **Category**: O, N, J
- **Locations**:
  - `SfntTables.cs:364`, `MacFontExtractor.cs:283`, `:284`, `:314`, `:320` — `MemoryStream`s created without `using`, in files that use `using` elsewhere (`MacFontExtractor.cs:59`, `:321`). Benign for `MemoryStream`, inconsistent.
  - `Sfnt.cs:367-385` — `Checksum` relies on the project's default unchecked arithmetic while its own doc says "Defined to wrap round, which is why it is unchecked"; there is no `unchecked` keyword, and `Sfnt.cs:420` does use one explicitly. `Directory.Build.props` sets no `CheckForOverflowUnderflow`, so it is correct today and would break silently if that ever changed. Wrap the loop in `unchecked { }` to make it true by construction.
  - `WoffDecoder.cs:104`, `Woff2Decoder.cs:177`, `Woff2Decoder.cs:211` — `.ToArray()` on a span purely to feed a `MemoryStream`/dictionary; one avoidable full copy of every compressed table and of the whole Brotli block.
  - `Type42Extractor.cs:35` — `Encoding.Latin1.GetString` over the whole file produces a string twice the file's size (100 MB for a 50 MB `.t42`), on top of the chunks, the joined stream and `Sfnt.Build`'s output.
  - `Woff2Decoder.cs:149` — `Sfnt.StringToTag(KnownTags[index])` parses the tag string on every directory entry; a precomputed `uint[]` would do.
  - `FontEmbedding.cs:343` — `Directory.CreateDirectory(folder)` inside the per-font loop.
  - `FontEmbedding.cs:218` — `Plan` rescans all of `index.Entries` per requested family.
  - `FontPreparer.cs:139` — `entry.SourcePath != file.RelativePath` is an ordinal, case-sensitive comparison of two values the index itself keys case-insensitively.
  - `FontIndex.cs:55-62` — the record member is named `SourcePath` but holds a **relative** path (`FontPreparer.cs:466` passes `file.RelativePath`), which is what makes `IsUnchanged`/`Find`/`PruneMissing` agree. The name invites a caller to put an absolute path there, which would silently break every cache hit.
- **Recommended fix**: As noted inline; none is urgent.
- **Fix risk**: Low.

---

## Checked and clean

Verified specifically, with the reasoning, rather than assumed:

**The `fonts/` folder is never written to — confirmed.** Every write in the batch targets `AppPaths.FontCacheDir` or a caller-supplied path: `FontCache.cs:84`/`:93`/`:94`/`:149`, `FontEmbedding.cs:343`/`:346`/`:400` (the `embedded/<guid>` subfolder), `FontIndex.cs:155`/`:166`/`:167`. Every read of a user font opens read-only — `FontScanner.cs:102-109` uses `FileAccess.Read` with `FileShare.ReadWrite | Delete` (so the user can delete their own file while the app runs), `FontPreparer.cs:224` uses `File.OpenRead`, `ZipFontSource.cs:81` uses `ZipFile.OpenRead`. The one gap is that `FontLicenses.Write(fontDir, outputPath)` (`FontLicenses.cs:100-106`) never checks `outputPath` against `fontDir`; it is reached from `App.xaml.cs:107` with the `--font-licenses <path>` argument, and `build/build.ps1:85` passes a repo-root path, so the guarantee holds in practice. Worth a one-line guard if the guarantee is meant to be structural rather than conventional.

**Zip limits — each of the four claims checked against `Limits.cs` and `ZipFontSource.cs`.** 10,000 entries: `Limits.cs:54`, enforced. 1 GB uncompressed total: `Limits.cs:65-70`, enforced (from declared sizes — see below). Per-entry ratio: `Limits.cs:74-80`, enforced at 200:1 with the integer-division truncation the coordinator flagged, so an entry at 200.9:1 passes; marginal. One level of nesting: `ZipFontSource.cs:117-120` classifies each member and skips `ZipArchive`, so an inner zip is never opened. On the coordinator's point 1: **`ZipFontSource` does the right thing where it counts** — `Limits.CheckFileSize(zipPath, MaxFontZipBytes)` runs *before* `ZipFile.OpenRead` (line 79), and `Read(ZipArchiveEntry)` (lines 158-181) caps what it **actually reads** at `MaxFontFileBytes` with its own `remaining` counter rather than trusting `entry.Length`, so a forged declared size cannot make it read more than 50 MB. Members are processed one at a time and `bytes` is released each iteration, so peak memory is one member. The `ct` is checked per entry (line 86), so the per-file deadline does bound this path. The residual exposure is heap churn from the capacity hint (finding 9) and the silent skips (finding 8), not an unbounded read.

**Path traversal in zip entry names — checked and genuinely safe, twice over.** `Limits.CheckEntryName` (`Limits.cs:103-116`) rejects rooted names, names containing `:`, and any `..` path segment, and `CheckZip` applies it to every entry before anything is read. Independently, the entry name never reaches the filesystem: it is used for classification by extension (`FontTypeDetector.Classify`, no I/O), and for the index key `pack.zip!inner/font.otf` (`ZipFontSource.cs:155`), which is a dictionary key, not a path. Cache file names come from the SHA-1 of the content (`FontCache.cs:73`), never from the entry name.

**Cache file names and reserved Windows names — checked, and sound.** The only name derived from font metadata is `EmbeddedFont.FileName` (`FontEmbedding.cs:39-50`), which filters to `char.IsLetterOrDigit`/space/`-`/`_`, trims, maps spaces to `-`, and appends `-{Face}-{Fingerprint}{Extension}`. A family called `CON` therefore becomes `CON-Regular-1a2b.ttf`, which is not a reserved device name (reserved names bind on the stem, and the stem here is `CON-Regular-1a2b`). No path separators, no colons, no traversal survive the filter. Collisions are handled deliberately and correctly: the four-hex `Fingerprint` is the SHA-1 of the *unfiltered* family name, with a comment (lines 31-38) explaining precisely the `"Foo Bar"` vs `"Foo-Bar"` collapse it prevents. Everything else in the cache is named by content SHA-1.

**`string.GetHashCode` is not used in anything persisted.** `grep -rn "GetHashCode" src/ScratchpadLite.Core/Fonts/` returns exactly one hit — `FontEmbedding.cs:56`, a comment explaining why SHA-1 is used *instead*, because `string.GetHashCode` is seeded per process. That is the right call and it is documented.

**The cache validity check cannot produce a false hit from a `DateTime` kind mismatch.** `FontIndex.IsUnchanged` (`:178-185`) compares `Length` and `ModifiedUtc`. The stored value comes from `FileInfo.LastWriteTimeUtc` (`FontScanner.cs:70`), which is `DateTimeKind.Utc`; `System.Text.Json` round-trips it as ISO-8601 with `Z` and full 7-digit fractional seconds, so all 100 ns ticks survive and the deserialised value is also `Utc`. `DateTime.==` compares ticks only, so even a kind mismatch could not produce a *false positive* — it would produce a false miss, i.e. a slower launch. The `JsonIgnoreCondition.WhenWritingDefault` setting (`FontIndex.cs:256`) is lossless here: every omitted property is omitted exactly when its value equals its type's default, and deserialisation restores that default. Empty strings and empty lists are *not* defaults for `string`/`IReadOnlyList<string>` (whose defaults are `null`), so they are written out, which is what keeps `IsUsable`'s `CachedFile.Length` and `Families.Count` from dereferencing null. The cache *is* consulted before re-decoding (`FontPreparer.cs:77`, `:99`), and content-hash naming means a changed font gets a new cache file rather than fighting over the old one. The genuine weakness is the one every size+timestamp scheme has — a replacement font of identical length written with a preserved timestamp is not noticed — and the brief's "second launch must be as fast as an empty folder" goal is undermined only by the per-launch file-open in finding 5, not by the hit test itself.

**`Woff2Reader` is sound.** `Need` (`:149-157`) maintains `0 <= _position <= _data.Length` so `_data.Length - _position` is always non-negative and the comparison cannot wrap; every read goes through it. `ReadUIntBase128` checks `(result & 0xFE000000) != 0` *before* the `<< 7`, which masks exactly the seven bits the shift would lose, and rejects both the leading-`0x80` redundant encoding and a sixth byte. `Read255UInt16`'s three escape codes and `lowestUCode` match the WOFF2 specification (253 → word, 255 → byte+253, 254 → byte+506); the comment's account of how the pair was verified is consistent with the spec.

**`Woff2Decoder`'s hard parts are right where it would be easiest to be wrong.** The 63-entry `KnownTags` table (`:59-69`) matches the WOFF2 known-table order exactly, entry for entry, including `prep` at index 12 and the Graphite tags at the end; index 63 correctly means "arbitrary tag follows", so `KnownTags[index]` cannot go out of range. `DecodeTriplets` (`:630-704`) matches all five ranges of the spec's triplet table — byte counts, the `(flag & 14) << 7` and `1 + (b0 & 0x30) + (b1 >> 4)` forms, the `/12` and `%12` arithmetic for 84-119, and the sign convention where y uses `flag >> 1` — and the `byteCount` for each range covers every `data[n]` index used in that branch. The bbox bitmap's 4-byte padding (`:331`) matches Google's `((num_glyphs + 31) / 32) * 4` and the overlap bitmap's byte padding (`:342`) matches `(num_glyphs + 7) >> 3`; the comment's 2,901-glyph anecdote is arithmetically consistent. Point coordinates are bounds-checked to `short` range per point (`:691`) and deltas again on output (`:847-857`). Glyphs are padded to 4 bytes so the short `loca` format stays exact (`:406-409`), and `BuildLoca` refuses a short format the offsets do not fit (`:426-430`). The decompressed block is sliced strictly in directory order with a duplicate-tag refusal (`:211-215`) and a leftover-bytes refusal on both the Brotli stream (`:182`) and the transformed hmtx (`:787`). The glyf growth is capped inside the per-glyph loop (`:411`), not just at the end.

**`Sfnt`'s table-directory bounds checks are correct and overflow-free.** `ReadTablesAt` (`:139-176`) and `ReadDirectory` (`:240-276`) both check `font.Length < start + 12 + (count * 16)` before indexing — `count` is a `ushort`, so `count * 16` maxes at 1,048,560 and cannot overflow — and both use the overflow-safe `offset > (uint)font.Length || length > (uint)font.Length - offset` form rather than `offset + length > Length`. The collection readers cap `numFonts` at 1,024 and bound the offset array. `Sfnt.Build`'s `searchRange`/`entrySelector`/`rangeShift` arithmetic (`:100-105`) is correct for every reachable table count — `count == 0` is refused at line 77, so `LeadingZeroCount` is never called on zero — and matches the specification's `16 * 2^floor(log2(n))`. `WriteCheckSumAdjustment` computes the head table's file offset by the same formula the writing loop uses (`:411` vs `:107`), checks the head table is at least 12 bytes, zeroes the field before summing, and uses an explicit `unchecked` for the `0xB1B0AFBA` subtraction. `Padded` and `Checksum`'s tail handling are both right.

**`EotDecoder` is the most carefully bounded file in the batch.** Every `data[at..]` read inside the variable-length header walk is preceded by a `PastEnd(data, at, 2)` test (`:138`, `:146`, `:154`), `at` arithmetic cannot overflow (six calls, each adding at most 65,539), the three candidate offsets are each validated by `LooksLikeFont` which re-checks `at > data.Length - 4` and `fontDataSize > data.Length - at`, and the XOR mask is applied to a fresh `.ToArray()` copy rather than in place. `fontDataSize == 0` and `> data.Length` are both refused before anything is allocated. The three-strategy fallback (declared offset, walked offset, end-of-file) is justified in the remark and each strategy's result is verified against an sfnt signature rather than trusted. The one rough edge is that an EOT wrapping a `ttcf` collection passes `IsFontTag` (`:218`) and then fails confusingly in `ReadTablesAt`, where WOFF2 refuses collections explicitly (`Woff2Decoder.cs:110-113`).

**`Substitutions` is clean.** Pure lookup over a static `OrdinalIgnoreCase` dictionary, no I/O, no mutable state, no culture-sensitive comparison (`ToLowerInvariant` at `:100`, `StringComparison.Ordinal` on every `EndsWith`), correct `sans-serif` before `serif` ordering so that `"sans-serif"` is not matched by the `serif` arm (`:102-103`), and a documented `HashSet` fast path in `Contains` that falls back to a scan rather than assuming. The CSS-stack splitting strips quotes and empty entries. Nothing to report.

**`FontEmbedding.RightsAllow` is correct**, contrary to what finding 6's siblings suggest: `0x0200` is `BITMAP_EMBEDDING_ONLY` and `0x0002` is `RESTRICTED_LICENSE` in the OS/2 specification, and lines 116-119 check both, with the most-restrictive-wins reading documented and implemented (`(fsType & 0x000F) == 0 || (fsType & 0x0008) != 0` after excluding `0x0002`). The three-rule policy in the class remark matches the code. `TidyUnpacked` and `FolderFor` operate only inside the app's own `font_cache/embedded` tree and use `Path.GetFileName` on directory names, with per-folder failures swallowed deliberately because WPF holds font files open for the process lifetime — which is the documented reason it runs at launch rather than on tab close.

**`FontInspector.ReadNames` handles the encoding trap correctly**: platform 1 is decoded as single-byte Latin1 and everything else as UTF-16 big-endian (`:244-246`), with a scoring preference that puts Windows/US-English first, and the string-offset bounds check at `:220` is overflow-free because `storageOffset + offset` is a sum of two `ushort`s. `LookupFormat4`'s `idRangeOffset` arithmetic (`:369-375`) is bounded and its `at + 2 > subtable.Length` check is correct; `LookupFormat12` validates the group count against the available bytes before iterating (`:390-393`). The validation gate at `:125-143` — refusing a font with no `head`, no `name`, no `cmap`, or neither `glyf`+`loca` nor `CFF` — is the Section 6.6.2 check it claims to be.

**`FontPreparer`'s memory strategy is real, not cargo-cult.** The private `ArrayPool` with `maxArrayLength: PoolCeiling` and `maxArraysPerBucket: 1` (`:126`), the `pooled` fallback to a plain array above 4 MB (`:218-219`), and the `try/finally` that always returns the rented buffer (`:253-259`) are all correct, and the comments explain the measured numbers behind each choice. `AsStream` (`:708`) correctly constructs a non-writable, non-exposable `MemoryStream` over the pooled segment, so no decoder can mutate or retain the pooled buffer. The catch-all at `:265-271` does deliver on "there is no such thing here as a font that stops the app" for everything except a hang (finding 4) or an OOM that takes the machine with it (finding 3).

**`FontCache.Store` is race-correct.** Content-hash naming, early return when the file already exists with the right justification (rewriting could disturb a copy WPF has open), temp-file-plus-move so a kill mid-copy cannot leave a half-written font to be found by name next launch, `catch (IOException) when (File.Exists(path))` to concede a race to another instance whose file is by definition identical, and `TryDelete(temp)` on every failure path. `Remove`'s path guard is the right instinct; it just needs to be applied in two more places (finding 15).

**`Core` does not reference WPF.** No `using System.Windows`, no `PresentationCore`/`PresentationFramework` type in any of the 18 files; `FontInspector`'s class remark states the reason (WPF would hold the file open and cost a parse) and the implementation honours it by reading the sfnt bytes directly. The font-report, licence-generation and embedding decisions all work on raw bytes, which is what keeps the whole pass runnable off the UI thread.

**The font pass is off the pre-first-frame path.** `FontRegistry.StartBackgroundPreparation` runs on a `BelowNormal`-priority background thread (`FontRegistry.cs:98-108`), and nothing in my batch is touched before it — `FontIndex.Load` is the first thing that thread does, and the source-generated JSON context (`FontIndex.cs:253-258`) keeps reflection off that path as the comment claims.
