# Findings I proved by execution (not by reading)

All harnesses were built and run OUTSIDE the project, in the scratchpad, referencing
the already-built `ScratchpadLite.Core.dll`. No project file was modified.

## V-01 — A 10-byte charstring terminates the process

`seac` recursion is unbounded. `CharStringConverter.Convert` (static, line 58) creates
`var state = new State(font)` at line 67. `Seac`'s guard at line 487 tests the
**instance** field `_seacDepth`, and line 511 recurses through the **static** `Convert`,
so the callee's counter is always 0. Line 530 is `_ = depth;` — the parameter that
would fix it is passed in and discarded.

Harness: a `Type1Parser.Font` whose glyph "A" has the charstring
`0 0 hsbw 0 0 0 65 65 seac` (StandardEncoding 65 == "A"), ten bytes.

```
exit code: -1073741571   (0xC00000FD = STATUS_STACK_OVERFLOW)
Stack overflow.
Repeated 1072 times:
   at CharStringConverter+State.Seac(Int32)
   at CharStringConverter+State.Escaped(Byte, Int32)
   at CharStringConverter+State.Run(Byte[], Int32)
```

`StackOverflowException` cannot be caught in .NET. `FontPreparer`'s catch-all, the three
handlers in `App.xaml.cs`, and the recovery snapshot all never run. Delivery: a font
dropped in `fonts/`.

## V-02 — Two IR walkers die on nested tables, at depths a small file can reach

Harness: built depth-N nested single-cell `Table` IR directly and walked it.

| Walker | 2,000 levels | 4,000 levels |
|---|---|---|
| `TxtFormat.Flatten` (saving as .txt) | **dies** | dies |
| `IrFeatures.Used` (the lossy-save check) | survives | **dies** (overflowed at 4,017 frames) |

`Stack overflow. Repeated 4017 times: at IrFeatures.Scan(IReadOnlyList<Block>, Capabilities ByRef)`

Neither is catchable. ~2,000 nested tables is roughly 60 KB of XML, a few KB compressed.

## V-03 — A 736-byte .odt produces 8.4 million copies of one paragraph

`OdtReader.cs:412` uses `element.Descendants(table-row)` where the DOCX reader uses
`Elements<TableRow>()`. `Descendants` returns rows at every depth, so an inner table's
rows become rows of the outer table — and the inner table is then *also* read correctly
through its cell. Content is duplicated and the work is 2^k.

Harness: a minimal valid ODT with k levels of nested single-cell tables containing one
paragraph reading "LEAF". Correct answer is always 1 row per level and 1 "LEAF".

| levels | file bytes | read ms | rows in IR | copies of "LEAF" |
|---|---|---|---|---|
| 4 | 657 | 0 | 15 | 8 |
| 8 | 677 | 0 | 255 | 128 |
| 12 | 693 | 15 | 4,095 | 2,048 |
| 16 | 707 | 334 | 65,535 | 32,768 |
| 20 | 720 | 2,791 | 1,048,575 | 524,288 |
| 24 | **736** | **91,104** | 16,777,215 | **8,388,608** |

Exactly 2^k − 1 rows and 2^(k−1) duplicates. At 30 levels (~750 bytes) that is 2^29.
The fix is one word: `Descendants` → `Elements` (plus handling `table-header-rows`).

## V-04 — `Limits.CheckZip` passes both an honest bomb and a forged one, and net10.0's
## truncation means the forgery is the *less* dangerous case

Harness: built an ODT-shaped archive with a 32 MB entry, then patched the declared
uncompressed size down to 4,096 in both the local and central headers, and called the
real `Limits.CheckZip` by reflection.

```
HONEST  file 257,342 bytes   declared 33,554,432  compressed 256,950  ratio 130
        CheckZip: *** PASSED - raised nothing ***
        bytes actually delivered: 33,554,432  (1x declared)

FORGED  file 257,342 bytes   declared 4,096      compressed 256,950  ratio 0
        CheckZip: *** PASSED - raised nothing ***
        bytes actually delivered: 4,096  (1x declared)
```

Conclusions, one of which corrects the red-team note in `redteam/`:
- Both guards read `entry.Length`, the attacker-declared size, and never compare it to
  reality. Forging it down makes the ratio **0** under integer division and the running
  total tiny, so both checks pass.
- **But on net10.0 `.Open()` truncates the read at the declared length**, so the forgery
  yields 4,096 bytes, not 33 MB. It defeats the guard and amplifies nothing.
- The real exposure is the **honest** archive: 1 GB total with ratio 200 permitted means
  ~4.5 MB on disk can truthfully declare ~900 MB in one entry, which `CheckZip` is
  *supposed* to pass — and then both readers buffer it whole.
- Measured amplification on the honest case: a 257 KB file grew the managed heap by
  75.7 MB (≈2.25× the entry) through `MemoryStream` + `ToArray()`.

## V-05 — The `redteam/` proof-of-concept reports a false result

`redteam/tests/RT-01-zip-amplification.ps1` (untracked, 174 lines) claims 8,192×
amplification from a forged header. Running it:
- `Add-Type` of a `net10.0` assembly **fails** under Windows PowerShell 5.1 (.NET
  Framework). Every `Limits` call throws "Unable to find type", and the script prints
  that as `REFUSED - ...`, which reads like the guard working. **It never calls
  `CheckZip` at all.**
- Its 8,192× figure comes from .NET Framework's `ZipArchive`, not the runtime the app
  ships on. V-04 shows net10.0 truncates instead.

The script's *other* claim — honest-archive amplification — is real, and is V-04.

## V-06 — Both published zips use backslash path separators

`Compress-Archive` on Windows PowerShell 5.1 (`build.ps1:233`, `:296`).
Portable zip: 22 entries, **22 with backslash, 0 with forward slash**
(`ScratchpadLite\CHANGELOG.txt`). Source zip: 220 entries, 207 with backslash.
ZIP APPNOTE 4.4.17.1 requires forward slashes.

Tested two extractors rather than assuming breakage:
- Info-ZIP 6.00: prints `warning: ... appears to use backslashes as path separators`,
  then extracts correctly — 6 directories, 13 files, no literal-backslash names.
- .NET `ZipFile.ExtractToDirectory`: extracts cleanly, no warning.

So: a real spec violation with a visible warning on Linux/macOS, tolerated by both
extractors I could test. Graded Low on that evidence, not High.

## V-07 — Five of six shipped documents contradict `.gitattributes`

`.gitattributes:3` states the intent in as many words: "keep text files CRLF in the
working tree **and in the shipped zip**, so the .txt documents open correctly in
Notepad." Measured inside `dist/ScratchpadLite-v1.11-windows-x64.zip`:

| Shipped file | Endings in the zip |
|---|---|
| README.txt | LF |
| USER_GUIDE.md | LF |
| CHANGELOG.txt | LF |
| THIRD_PARTY_LICENSES.txt | LF |
| QA_CHECKLIST.md | LF |
| FONT_LICENSES.txt | **CRLF** |

The one that complies is the one the app generates at build time; the five copied from
the working tree by `build.ps1:117-121` inherit whatever is on disk. Disclosure: my own
edits in the previous session are part of why the tree is LF — but the fragility is in
the packaging step, not in who last saved a file.
