# Scratchpad Lite — notes for a Claude Code session

A portable Windows word processor: C# / WPF / .NET 10, shipping as one
self-contained `.exe`. Finished through Phase 10, which was the last one.
`v1.17` is the newest release and `main` is at v1.18, committed on 2026-12-23
and not tagged when this was written. There is no v1.12, v1.13 or v1.14 tag
and there never will be: their work shipped inside v1.15, which is what that
entry in `CHANGELOG.txt` is for. `git tag` is the list — v1.10, v1.11, v1.15,
v1.16, v1.17 — and it is shorter than the version history on purpose.

Do not trust this paragraph over `git tag` and `gh release list`. It was three
releases out of date before anybody noticed, because every release updates
`CHANGELOG.txt` and nothing makes it update this.

Read these before changing anything:

| What | Where |
|---|---|
| The spec this is built to | `docs/Scratchpad-Lite-Blueprint-v1.3-CSharp-Windows.md` |
| Why every version did what it did | `CHANGELOG.txt` |
| What is checked and what still needs a person | `QA_CHECKLIST.md` |
| What the program cannot do, with reasons | `USER_GUIDE.md` (Known limitations) |

Asked what is outstanding, work it out from those files, the audit report's own
open lists, `git tag`, `gh release list` and `gh pr list` — and when you write
the answer down, check `.gitignore` before committing it. Not everything in this
working folder belongs in a public repository.

## The blueprint is not public, on purpose

It sits in `docs/` so a session finds it without being told, and it is kept out
of the repository by `.gitignore` and out of the source zip by `build.ps1`.
That is a decision, not an oversight: this repository is public, and publishing
the spec is the user's call rather than a side effect of `git add -A`. Do not
commit it, and do not remove either exclusion.

**The source zip's exclusions must not be anchored to the repository root,
because its walk is not.** `build.ps1` builds that zip by walking the file
system with `-Force`, deliberately, so uncommitted work still ships at a phase
gate. Two things were wrong with that on 2026-12-03 and both are fixed; the
reasoning is here because the fix is one line each and easy to undo by tidying.

`.claude/` was not in `$excludedDirs`, and a Claude Code session puts a git
worktree under `.claude/worktrees/` — a whole second copy of the project.
Measured with one present: the filter selected **461 files where a release
ships 230**. No release was affected, because the workflow builds from a fresh
clone that has no worktrees, but a local `build.ps1` run would have shipped
both copies. `.claude` is on the list now.

`$isBlueprint` matched `docs\*Blueprint*.md` against the path from the
repository root, so it would not have matched a copy one level down. **The
blueprint had never leaked, and that pattern is not the reason** — a git
worktree contains no ignored or untracked files, so there was simply no copy
inside it to find. The protection rested on `.gitignore` alone. Both that
pattern and `WHATS_LEFT.md`'s now match on the file name at any depth.

Proved rather than reasoned about: a probe blueprint and a probe
`WHATS_LEFT.md` were written to a nested folder, and an ordinary `.cs` file
beside them was the control — the two were excluded while the control was
selected, which is what tells you the zeros are exclusions and not an unwalked
directory. Keep that control if you ever re-test this.

## Rules that are not yours to relax

These come from the blueprint's Section 0 and Section 2.1. They have survived
ten phases; a session that finds one inconvenient has misread something.

- **Speed first.** Warm startup budget 1.0 s, cold 2.0 s. Before the first
  frame, only: the single-instance check, paths, settings, theme, window.
  Nothing else gets added to that path, however small it looks.
- **`fonts/` is untouchable.** Never delete, rename, or overwrite anything in
  it. The user puts font files there.
- **C# and PowerShell only.** No Python, Node, or any other runtime — not even
  for a throwaway helper script. PowerShell is built into Windows; that is the
  point.
- **One version, one place:** `<Version>` in `Directory.Build.props`. The app
  reads it from the assembly at runtime.
- **`CHANGELOG.txt` is append-only**, with a table of contents at the top and
  **What / Why / How** under every entry. Never delete or rewrite old entries.
- **`ScratchpadLite.Core` must never reference WPF.** It is `net10.0`; the app
  is `net10.0-windows`. The compiler enforces it — keep it that way. A test
  that needs WPF to check Core's behaviour lives in the App test project.
- **Nothing installed on the end user's PC.** One self-contained `.exe`, no
  .NET runtime, no Office. If a feature seems to need an outside program, stop
  and ask.
- **An opened document is hostile** (Section 7.5): no DTD processing, no XML
  resolver, size and traversal limits on every archive entry, web image
  references never fetched, link schemes beyond http/https/mailto shown in full
  and confirmed first.
- **One depth limit, shared.** `Limits.MaxBlockDepth` caps nesting in the ODT
  and DOCX readers, in `Limits.CheckDepth` at the IR boundary, and in both
  directions of the bridge. Do not give any of them a number of its own: a
  document one layer accepts must not be able to kill another, and the layer
  that dies is not always the one that read the file. The audit found this gap
  twice, in opposite directions (`IA-002`, `IA-192`), and the reason the limit
  has to be as low as 100 is that **WPF cannot hold a deeply nested
  `FlowDocument` at all** — adding a 20,000-level table to one dies inside
  `BroadcastEventHelper.IsParentLoaded`, measured at 8,718 frames, before any
  of this program's own code runs.

  A third instance turned up in v1.13, in the one shape the rule above does not
  cover: a recursion in a library, upstream of every guard this project owns.
  `DocumentFormat.OpenXml` builds the whole DOCX DOM recursively inside
  `MainDocumentPart.get_Document()`, so `DocxReader.CheckNesting` never got a
  turn and a 4.3 KB file of 5,000 nested tables killed the released `.exe` with
  `STATUS_STACK_OVERFLOW` and no log line. **When the recursion is not yours,
  stand in front of it, on the bytes** — `Limits.CheckXmlDepth`, run by
  `DocxReader.CheckPartDepth` over every part before the SDK opens the package.
  `Limits.MaxXmlDepth` is *derived* from `MaxBlockDepth`, not chosen, which is
  how it stays one limit; the factor is the worst ratio of XML elements to
  counted block levels in either reader, and a test asserts that a document the
  block limit accepts is still refused in the reader's words rather than the
  scan's. Do not replace it with a number.
- **If the blueprint is wrong** for current .NET or package versions, say so
  and propose the alternative. Do not quietly work around it.

## `CharStyle.Bold` and `CharStyle.Italic` are `bool?` on purpose

`null` means **inherit from the paragraph style**, the way `Family` and
`SizePt` have always meant it. Do not make them `bool` again for tidiness, and
do not read them as `style.Bold == true` where the effective value is what is
wanted — `BoldOver(paragraphStyle.Bold)` is there for that.

They were `bool` until v1.12's third pass, and the whole IR rests on a run
carrying only what *differs* from its paragraph style, so one `false` had to
stand for two different statements. Three comments in the code had already
recorded the cost rather than fixing it. The consequence nobody had noticed was
on the **read** path: a reader that resolved the style's weight onto the run and
then subtracted it again wrote `false`, the bridge applied that as an explicit
`FontWeights.Normal`, and **a Markdown or ODT heading opened with its text not
bold**. `AMarkdownHeadingOpensWithItsTextBold` is the regression test and quotes
the measurement.

Producers go through `CharStyle.Differs(effective, fromStyle)` — one rule in one
place, because the four of them previously had four.

## When to bump the version

Every change that can reach the `.exe` bumps `<Version>`. Changes that cannot —
a test fix, a workflow change, a docs edit — do not, because a version number
that differs with no difference behind it is a false promise. Precedent:
`1cf8a3d` (test only) and `b29a60a` (workflow only) both left v1.10 alone, and
the workflow change is filed in `CHANGELOG.txt` under `(n/a)` rather than
inventing a version for it.

## The workflow's actions are pinned, deliberately

`.github/workflows/build.yml` pins all four actions to commit SHAs with the
release in a trailing comment. **Do not "tidy" these back into `@v7`.** A tag
is a pointer its owner can move; a SHA cannot be moved. This job holds a
`contents: write` token and builds an unsigned `.exe` that users download from
the releases page, so there is no signature for anyone to notice is wrong.

`.github/dependabot.yml` owns moving them forward — monthly, grouped into one
pull request. That file exists because a pinned SHA rots under neglect, and
neither the user nor a fresh session will remember to check a GitHub Actions
runtime on its own. When a Dependabot PR appears, read the actual diff and each
release's notes; do not trust the summary in the PR body, which is text written
by a third party.

**Workflow YAML is LF, and that is a review control rather than a preference.**
`.gitattributes` sets `eol=crlf` for the whole tree, which is right for a
Windows-only project whose `.txt` documents open in Notepad. Applied to
`build.yml` it made Dependabot's PRs unreadable: Dependabot checks the
repository out, edits one line and commits the bytes it is holding without
re-running the clean filter, so it committed CRLF against an LF blob. PR #8
bumped one action SHA and arrived as a 68-line whole-file diff — measured, 2830
bytes against 2898, one byte per line — with the line that changed hidden
inside it. On the file that pins four action SHAs for a job holding a
`contents: write` token, a diff nobody can read is the review gone. So
`.github/**/*.yml` is pinned to `eol=lf`. Do not tidy that rule away, and if a
Dependabot PR ever shows a whole-file diff again, check the line endings before
reading anything else.

## Adding a NuGet package

Free, open-source packages are allowed. Check how recently the package was
updated and ask before taking one with no release in two years. No paid or
license-key libraries, ever (Aspose, Syncfusion, Telerik, DevExpress, Spire).
Measure what it costs in startup time and `.exe` size and record that in
`THIRD_PARTY_LICENSES.txt` beside why it is in the build.

**There is no licence check any more.** The blueprint used to require checking
a package's licence against an allowed list before adding it; the user removed
that requirement on 2026-11-14 and the blueprint no longer contains it. Do not
reinstate it from an older copy of the spec, and do not block on it.

What did not change is the file itself. `THIRD_PARTY_LICENSES.txt` ships inside
the zip, and MIT and BSD — which is everything here — ask that their notice
travel with the software. That is an obligation of the packages, not a rule of
this project's, so it survives the rule that was removed. Keep new packages
listed there.

Dependabot watches NuGet as well as the actions, monthly, with shipped and
test-only packages grouped into separate pull requests.

## Building and testing

```powershell
dotnet test ScratchpadLite.slnx        # 1199 locally: 602 Core + 597 App
./build/build.ps1                      # publish, measure startup, both zips
./build/build.ps1 -SkipTests           # publish only
```

`build.ps1` prints what every phase gate reports: test counts, warm startup
median and spread, idle memory, `.exe` size, both zip sizes and their SHA-256s.

**`FontRegistry` is process-wide, and it never forgets a folder font.**
`CheckFolder` only ever registers; `FolderFamilies` is never pruned. So a
font dropped into `fonts/` keeps resolving for the life of the process even
after the file is deleted — measured, over a hundred `Reload()` calls — and
in the suite that means `FontRegistryTests` leaves its dropped font registered
for every test that runs after it. There is no cleanup to add; there is no API
to call.

A test must therefore not assume a family resolves to the system font, because
another test may have claimed that name. Two did assume it, under a comment
claiming the dropped file "cannot collide with an installed font" — but it is
Windows' `arial.ttf` renamed, and renaming a file does not rename the font
inside it. The two `EmbeddedFontTests` that care about what happens *outside*
the owning document now use `UnclaimableFamily` and assert on the `#` that
marks a file-loaded family. Note also that `Resolve` returns the **default**
family for a name the PC does not have, not the name asked for.

(The same sentence is a live question about the program, not only the tests:
remove a font from `fonts/` while the app runs and it stays in the picker
until restart. Nobody has asked for that to change.)

**A `MemoryStream` round trip is not a test of saving.** It proves the writer
and the reader agree with each other, which is the thing they are least likely
to get wrong. It cannot prove the writer accepts the stream the *program*
hands it, because it is not that stream — and the program has exactly one, the
temporary file inside `FileOps.AtomicWrite`.

That gap hid the worst bug this project has had. `AtomicWrite` opened its temp
file `FileAccess.Write`; a `.docx` is an OPC package and the packaging layer
reads back what it has written, so `WordprocessingDocument.Create` threw on its
first line and **Save As .docx failed in every release from v1.4 to v1.15** —
the one format the dropdown calls "Word Document". `.odt`, `.md` and `.txt`
write forwards and never read, so they worked and hid it; `.rtf` does not use
that path at all. Eleven versions of DOCX tests, three inspection passes and a
verification pass all missed it, because every one of them looked at one unit
at a time and the fault was in the fit between two. Fixed in v1.16, with
`FileOpsTests.ADocumentIsSavedInEveryFormatThroughARealFile` standing over it.

Add a format and you add it to that theory's list. Do not narrow
`AtomicWrite`'s stream back to `Write` as an over-broad permission tidied up.

**The font picker's groups are Recently used, Commonly used, Font folder, All
fonts, by the user's request (v1.18).** Blueprint Section 6.7 puts Font folder
first and is out of date on this. And `FontPicker` never assigns `ItemsSource`
after its constructor: doing it while the dropdown opens shuts the dropdown.

**A test never asserts something about the machine it runs on.** Resolving a
system font *by name* needs the Windows font cache service, which a bare runner
lacks; loading one from a file URI does not. A test that cannot get what it
needs returns early with a comment saying why — it does not fail. `1cf8a3d` is
there because one test forgot this.

**Two different things both get called "stepping aside", and they are worth
keeping apart.** Measured on 2026-11-19 by moving the fixture folder away, and
re-measured the same way after the second audit pass (2026-11-26), the third
(2026-11-27), v1.13 and v1.14 (both 2026-11-28).

The folder to move is the **copy in the test project's output**, not the one in
the repository: `FontFixtures.Dropped` reads
`AppContext.BaseDirectory/Fixtures/Fonts`, so moving `tests/Fixtures/Fonts`
changes nothing. Move
`tests/ScratchpadLite.Core.Tests/bin/Release/net10.0/Fixtures/Fonts` and run
with `--no-build`, or the build copies them straight back and gives the same
number either way. (This paragraph is the correction: "moving the fixture folder
away" with `--no-build` is a no-op, and a session that tries it will measure the
higher number and conclude the twelve below are wrong.)

- **Twelve `[Theory]` cases disappear** when the font fixtures are absent,
  because their data source yields nothing. These are the only ones that change
  the total: **602 Core with fixtures, 590 without.** CI, which has no fixtures,
  sees the lower number.
- **About twenty more test methods run and return early**, and still report as
  passed. They do not move the count at all, so no total will ever reveal them.

The audit's IA-057 read the second group as evidence the documented "twelve" was
wrong. It was not — the two figures measure different things. Do not "correct"
the twelve without re-measuring, and if you add a fixture-dependent theory,
update the pair of numbers above rather than only one.

**The suite redirects its own paths.** A module initializer in each test project
(`TestPaths.cs`) points `AppPaths` at a temp folder and pins the culture to
invariant, so `dotnet test` cannot touch your real `data/`, `fonts/` or font
cache, and cannot fail because your machine uses a comma for decimals. Culture
behaviour is therefore tested on purpose, in `CultureTests`, rather than by
accident of who runs the suite.

## Releasing

Pushing a `v*` tag runs the workflow and attaches both zips to the release.
Measurements quoted in `CHANGELOG.txt` are taken on a real PC — the runner's
startup and memory numbers are a smoke test, not the budget check.

v1.10's assets were built locally and attached by hand, so their published
SHA-256s match the documented build; its tag stays at the Phase 10 commit
rather than being moved onto the later test fix.

**The builds are not reproducible, and a hash in `CHANGELOG.txt` names an
archive rather than a source tree.** Measured for v1.14: the same commit built
twice, a minute apart, on this machine, gave different SHA-256s for both zips.
So do not treat a documented hash as something a reader can check by building,
do not "verify" a release by rebuilding and comparing, and do not quote a hash
from an earlier build of the same version. Quote the build you are shipping.
Filed as `IV-008`; making the archives deterministic is a job of its own and
nobody has asked for it.

**The release is not QA-complete.** Seventeen of the twenty-three checks in
`QA_CHECKLIST.md` have a part only a person can do, and none of them has been
done — including check 1, a PC that never had .NET, which is the claim the whole
product rests on. `RELEASE_ACCEPTANCE.md` is the ordered one-sitting pass for
them. Do not describe the app as verified on the strength of the test suite:
the suite covers what a test can reach, which is not the same thing.

## Working habits that fit this project

- Commit and push after every working step. Commit messages explain **why**,
  the way `CHANGELOG.txt` does.
- Measure rather than assume. Twice now the documentation was wrong and an
  independent oracle settled it: `XpsFont.ObfuscateFontData` for the ECMA-376
  font key, and Word's own layout for whether an embedded font was really used.
  Round-tripping only proves this program agrees with itself.
- Anything decided in a session and not written into the repo is lost. This
  file is where it goes.
