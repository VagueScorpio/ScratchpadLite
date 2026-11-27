# Cross-file pass (Step 2) — my own findings

## X-01 — Four settings the user can change that nothing consumes

- Severity: **High** (as a group) · Confidence: **Confirmed** · Category: D, C
- Method: enumerated all 33 `Settings` properties, then grepped every `.cs` and `.xaml`
  under `src/` for each, splitting hits into declaration / dialog / everything else.

| Setting | Declaration | Dialog | Other consumer | Verdict |
|---|---|---|---|---|
| `RecentFilesCount` | `Settings.cs:96` (default 10) | `Preferences.xaml.cs:124`, `:225` | **none** | ignored |
| `TxtWriteBom` | `Settings.cs:97` | `Preferences.xaml.cs:126`, `:227` | **none** | ignored |
| `MaxOpenFileBytes` | `Settings.cs:98` | `Preferences.xaml.cs:128`, `:228` | **none** | ignored |
| `SuppressSaveWarning` | `Settings.cs:115` | — | **none** | never read or written |

The other 29 settings are genuinely consumed. `TxtWriteBom` and `MaxOpenFileBytes`
were found independently by the Core inspector (its F1 and F9); `RecentFilesCount`
and `SuppressSaveWarning` are additional.

**`RecentFilesCount` is worse than ignored — the same concept has three values:**
- `Settings.RecentFilesCount` defaults to **10** and is what the dialog edits
- `RecentFiles.cs:21` `private const int Keep = 20` is the real storage cap
- `MainWindow.Files.cs:729` `RecentFiles.Load(10)` is a hardcoded display cap

So a user setting it to 7 or 25 changes nothing, and two code paths disagree about
whether the answer is 10 or 20.

Fix: thread the setting into `RecentFiles.Load` and `Keep`, or delete the setting and
the dialog field. Fix risk Low.

## X-02 — "Don't warn me again for this format" is forgotten on restart

- Severity: **Medium** · Confidence: **Confirmed** · Category: D, K, B (label overpromises)
- Location: `UI/Dialogs/SaveWarning.xaml:31-33` (the checkbox),
  `SaveWarning.xaml.cs:30` (`Silence`), `MainWindow.Files.cs:533` and `:552`,
  `Services/DocumentSession.cs:137`, `Platform/Settings.cs:113-116`
- I traced this one link at a time and my first two readings were both wrong, which is
  worth recording: the checkbox is **not** dead, and the feature is **not** missing.
  What is wrong is narrower and more interesting.
  - `:552` writes the answer to `DocumentSession.SilencedWarnings`, a **static
    `HashSet` held in memory**, read back at `:533`. So the suppression works, for
    the current run.
  - It is never persisted. Grepping the settings-save path (`MainWindow.Session.cs`)
    and shutdown (`App.xaml.cs`) for either name returns nothing.
  - `Settings.SuppressSaveWarning` exists for exactly this and is documented
    *"Per-format 'don't warn me again' flags for lossy saves (Section 7.1)"* — and has
    **one reference in the entire repository: its own declaration.**
- How it fails: the user ticks a box that says "Don't warn me again", which reads as
  permanent, and the warning returns next launch. The storage built to prevent that
  is sitting unused three files away.
- Fix: load `Settings.SuppressSaveWarning` into `SilencedWarnings` at startup and
  write it back when `:552` fires. Or relabel the checkbox "Not again this session".
  The second is one word and honest; the first is what Section 7.1 asked for.
- Fix risk: Low.

## X-03 — One concept, three paper tables (already raised; here is the full set)

- Severity: Medium · Confidence: Confirmed · Category: C
- `Formats/PageFacts.cs:32-39` — five papers, used by both readers
- `Formats/Docx/DocxWriter.cs:697-713` — the reverse lookup, writer side
- `App/Services/Printing.cs:277-282` — four papers, drives the Page Setup list
- The consolidation that created `PageFacts` in v1.11 stopped one copy short, and
  `PageFacts`' own remark records that this exact duplication already caused a bug.
  `Printing` deliberately lacks Tabloid, so merging them naively changes behaviour.

## X-04 — Guard coverage is per-format, not per-project

Mapping every `Limits` entry point to the formats that actually call it:

| Guard | ODT | DOCX | Font zip | TXT | Markdown |
|---|---|---|---|---|---|
| `CheckZip` (entries, 1 GB total, ratio, entry names) | `OdtReader.cs:41` | **never** | `ZipFontSource.cs:82` | n/a | n/a |
| `SafeXml` (no DTD, no resolver) | `:260`, `StyleTable.cs:220` | SDK's own | n/a | n/a | n/a |
| `CheckDecodedFontSize` | `:176` (font) | `:188` — **dead, see below** | via its own cap | n/a | n/a |
| An image cap | **none** | **none** | n/a | n/a | 50 MB, but using `MaxFontFileBytes` |

Two things make this worse than a gap in a table:
- `Limits.CheckZip` has exactly **two** call sites repo-wide, and neither is in
  `Formats/Docx/`. A `.docx` gets no entry count, no uncompressed total, no ratio
  check and no entry-name check, while Section 7.5 claims all four for every document.
- The DOCX font check at `DocxReader.cs:186` is behind `if (stream.CanSeek)`, and the
  DOCX inspector proved by harness that an OpenXML part stream reports
  `CanSeek == False` even from a seekable `FileStream`. The branch is **dead in
  production**, so that check never runs either.
- There is **no image size constant anywhere in `Limits.cs`** (`grep Image` → nothing),
  and both readers buffer an image entry whole with `MemoryStream` + `ToArray()`.

## X-05 — The test suite is green and silent on the whole class of defect found

- Severity: Info (but it is the reason these survived to v1.11) · Confidence: Confirmed
- `dotnet test` on the unmodified tree: **987 passed, 0 failed, 0 skipped, 0 warnings.**
- Against that, this audit has *executed* three process-death or exponential-blowup
  bugs reachable by opening a file (see `verified.md`).
- The asymmetry is visible in the tests themselves: `DocxTests.cs` has exactly one
  hostile-input test (`SomethingThatIsNotADocxIsRefusedRatherThanCrashing`); everything
  else is a round trip. `CLAUDE.md` already says round-tripping "only proves this
  program agrees with itself" — the suite is built almost entirely out of that.
- No test anywhere constructs a deeply nested document, a crafted font, or a forged
  archive header.
