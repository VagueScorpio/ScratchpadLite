# Inspector findings — build, packaging, config, CI batch (read by me, not an agent)

Files fully read in this batch: build/build.ps1 (317), .github/workflows/build.yml (61),
.github/dependabot.yml (56), src/ScratchpadLite.App/app.manifest (29), ScratchpadLite.slnx (10),
Directory.Build.props (13), all four .csproj, .gitignore (32), .gitattributes (21),
src/ScratchpadLite.App/Resources/default-styles.json (78),
redteam/tests/RT-01-zip-amplification.ps1 (174).

Cross-cutting verification also touched Limits.cs, OdtReader.cs and DocxReader.cs at specific
line ranges to grade the headline finding; those files are also assigned to agents, so treat
any overlap as corroboration.

---

## M-01 — An image inside a document is read with no size limit at all

- Severity: **High** · Confidence: **Confirmed** · Category: A / F / I
- Location: `src/ScratchpadLite.Core/Formats/Odt/OdtReader.cs:578-590`;
  sibling `src/ScratchpadLite.Core/Formats/Docx/DocxReader.cs:459-464`
- There is **no image size constant in `Limits.cs` at all** (`grep Image Limits.cs` → nothing).
  Limits exist for files (200 MB), zip entries (10,000), total uncompressed (1 GB), decoded
  fonts (100 MB), font files (50 MB), font zips (200 MB) and compression ratio (200).
- Both readers do `entry.Open()` → `new MemoryStream()` → `CopyTo` → `ToArray()`. A
  `MemoryStream` grows by doubling and `ToArray()` allocates a second full copy, so the peak is
  roughly 3x the entry at the moment of the copy.
- The embedded-FONT path in the same two files *is* guarded —
  `OdtReader.cs:177 Limits.CheckDecodedFontSize(entry.Length)` and
  `DocxReader.cs:185-189` — so the gap is an asymmetry, not a blanket omission.
- **How it fails:** the only aggregate guard is `MaxUncompressedBytes = 1 GB`, and ratio ≤ 200
  is permitted. An archive declaring ~900 MB in one image entry at ratio ~199 is about 4.5 MB on
  disk, passes `CheckZip`, and then drives a single ~900 MB buffer plus a ~900 MB `ToArray()`
  copy. Measured scaling: a 257 KB file declaring 33.5 MB grew the managed heap 75.7 MB (≈2.25x
  the entry). The user opens a small document and the app dies of `OutOfMemoryException`,
  taking other tabs with it (crash recovery mitigates the data loss, it does not prevent the
  crash).
- **Recommended fix:** add a `MaxImageBytes` to `Limits` (a word processor has no need of a
  100 MB image) and check `entry.Length` before opening, in both readers. On .NET 10 the
  declared length is a sound upper bound — see M-02 for why. Better still, copy with a bounded
  `CopyTo` so the cap holds even if the declared length is wrong.
- Fix risk: **Low**. A new constant plus two guard calls. Choose the cap with the user —
  anything from 16 MB to 64 MB is defensible and it is a product decision, not a code one.

## M-02 — The red-team PoC left in the tree reports a false result

- Severity: **Medium** (misleading artifact) · Confidence: **Confirmed** · Category: D / N
- Location: `redteam/tests/RT-01-zip-amplification.ps1` (untracked, 174 lines)
- The script claims `Limits.CheckZip` can be defeated by forging the declared uncompressed size,
  yielding "8,192x the declared size". Two things are wrong with it:
  1. `Add-Type -Path ...ScratchpadLite.Core.dll` **fails** under Windows PowerShell 5.1, which is
     .NET Framework and cannot load a `net10.0` assembly. Every `Limits` call in the script
     therefore throws "Unable to find type", and the script prints that as
     `REFUSED - ...`, which reads like the guard working. **It never calls CheckZip at all.**
  2. Its "8,192x" measurement comes from .NET Framework's `ZipArchive`. I rebuilt the same
     experiment as a `net10.0` harness against the real `Limits.CheckZip` (outside the project):
     on .NET 10 a forged entry delivers **exactly the declared 4,096 bytes**, not the full
     33.5 MB. Forging the header defeats the guard but truncates the payload, so it amplifies
     nothing.
- What *is* true from that script is its other claim — the honest-archive amplification — which
  is M-01, and which needs no forgery.
- **Recommended fix:** decide whether `redteam/` is part of the project. If it stays, the script
  must fail loudly when the assembly will not load instead of printing a false "REFUSED", and
  its conclusion needs correcting. See M-03: it would also ship.
- Fix risk: Low.

## M-03 — `redteam/` is untracked and would ship inside the next source zip

- Severity: **Medium** · Confidence: **Confirmed** · Category: L
- Location: `build/build.ps1:246` — `$excludedDirs = @('bin','obj','dist','.git','.vs','node_modules','.optimization')`
- `redteam/` is not in that list, not in `.gitignore`, and not in `.git/info/exclude`. The source
  zip is built by walking the file system, so the next release would publish it. The v1.11 zip
  escaped only because the folder appeared afterwards.
- The same hole applies to the `audit/` folder this inspection is required to create.
- **Recommended fix:** either add both to `$excludedDirs`, or switch the source zip to
  `git ls-files` so "not committed" and "not shipped" stop being two separate decisions. The
  second is the real fix; this is the third time the same class of leak has appeared (the
  blueprint on 14 Nov, `.optimization/` on 18 Nov, `redteam/` now).
- Fix risk: Low for the list; Medium for the `git ls-files` switch, because the script
  deliberately walks the tree so that uncommitted work still ships at a phase gate — that
  intent would have to be revisited with the user.

## M-04 — Five of the six shipped documents contradict `.gitattributes`

- Severity: **Low** · Confidence: **Confirmed** · Category: L / N
- Location: `.gitattributes:3`, `build/build.ps1:117-121`
- `.gitattributes` states the intent in as many words: "keep text files CRLF in the working tree
  **and in the shipped zip**, so the .txt documents open correctly in Notepad."
- Measured inside `dist/ScratchpadLite-v1.11-windows-x64.zip`: `README.txt` LF,
  `USER_GUIDE.md` LF, `CHANGELOG.txt` LF, `THIRD_PARTY_LICENSES.txt` LF, `QA_CHECKLIST.md` LF.
  Only `FONT_LICENSES.txt` is CRLF — and that one is generated by the app at build time rather
  than copied from the working tree.
- Root cause: `build.ps1` copies docs straight from the working tree, so the zip inherits
  whatever endings happen to be on disk. Any tool that writes LF changes the shipped artifact.
  **Disclosure: my own edits in the previous session are part of why the tree is LF today** —
  but the fragility is in the packaging step, not in who last saved a file.
- Real impact is small: the project targets Windows 10 1809+, and Notepad has handled LF since
  2018. The finding is that a declared packaging guarantee is silently not met.
- **Recommended fix:** normalise endings when copying into `dist`, or drop the claim from
  `.gitattributes`. Do not leave a config file asserting something the build does not do.
- Fix risk: Low.

## M-05 — Both published zips use backslash path separators

- Severity: **Low** · Confidence: **Confirmed** · Category: L / M
- Location: `build/build.ps1:233` and `:296` (`Compress-Archive` on Windows PowerShell 5.1)
- Measured: portable zip 22 entries, **22 with backslash, 0 with forward slash**
  (`ScratchpadLite\CHANGELOG.txt`); source zip 220 entries, 207 with backslash, 0 with forward
  slash. ZIP APPNOTE 4.4.17.1 requires forward slashes.
- Tested both consumers rather than assuming: Info-ZIP 6.00 prints
  `warning: ... appears to use backslashes as path separators` and then extracts correctly
  (6 directories, 13 files, no literal-backslash names); .NET's `ZipFile.ExtractToDirectory`
  extracts cleanly with no warning. So the practical impact is a visible warning on
  Linux/macOS extraction, not a failure, for the two extractors I could test.
- **Recommended fix:** build both zips with `[IO.Compression.ZipFile]::CreateFromDirectory`, or
  write entries explicitly with forward slashes. `Compress-Archive` is the cause and it is not
  configurable here.
- Fix risk: Low, but the asset hashes change, so it belongs in a release where that is expected.

## M-06 — The startup "median" is the upper-middle of four runs, not a median

- Severity: **Low** · Confidence: **Confirmed** · Category: B
- Location: `build/build.ps1:160-163`
- `$warm` holds runs 2..5, i.e. **four** values, indices 0..3.
  `$median = $warm[[int]([math]::Floor($warm.Count / 2))]` → `$warm[2]`, the **third smallest of
  four**. A median of four values is the mean of indices 1 and 2.
- The reported figure is therefore biased upward by construction, and these are exactly the
  numbers published in `CHANGELOG.txt` as evidence against the 1.0 s budget. Every startup
  number in the changelog is pessimistic by roughly half the interquartile spread.
- **Recommended fix:** average the two middle values when the count is even, or report the
  minimum and the spread and drop the word "median".
- Fix risk: Low. Note the historical numbers in `CHANGELOG.txt` were produced by the old
  formula; do not retro-edit them, just stop compounding it.

## M-07 — `app.manifest` carries a second, stale version

- Severity: **Low** · Confidence: **Confirmed** · Category: C
- Location: `src/ScratchpadLite.App/app.manifest:3` —
  `<assemblyIdentity version="1.0.0.0" name="ScratchpadLite.app" />`
- The project is at 1.11 and `CLAUDE.md` states the rule as "One version, one place:
  `<Version>` in `Directory.Build.props`". The manifest is a second place, nine releases stale.
  `ReleaseAuditTests` checks the manifest for DPI awareness, long paths, the active code page,
  `asInvoker` and the supported-OS GUID — but not for this.
- Mostly inert for a non-side-by-side app, which is why it has gone unnoticed. It is still a
  constant defined twice with different values, which is what the checklist asks about.
- **Recommended fix:** either remove the `version` attribute or have the build stamp it. Add it
  to `ReleaseAuditTests` so it cannot drift again.
- Fix risk: Low.

## M-08 — Nothing ties the git tag to `<Version>`

- Severity: **Medium** · Confidence: **Confirmed** · Category: C / L
- Location: `.github/workflows/build.yml:19-23, 56-61` with `build/build.ps1:28, 231, 283`
- The workflow fires on `push: tags: v*`. `build.ps1` names both zips from `<Version>` in
  `Directory.Build.props`. **Nothing compares the two.** Pushing `v1.12` without bumping
  `Directory.Build.props` produces a release called v1.12 carrying
  `ScratchpadLite-v1.11-windows-x64.zip`, and `fail_on_unmatched_files: true` would not notice,
  because `dist/*.zip` still matches.
- **How it fails:** silently, and only on the release page, where a user downloading v1.12 gets
  a file named v1.11 and an About box reporting 1.11.
- **Recommended fix:** a guard at the top of `build.ps1` — when `GITHUB_REF_NAME` is set and
  starts with `v`, require it to equal `v$version` and fail loudly otherwise.
- Fix risk: Low.

## M-09 — No `timeout-minutes` on the CI job

- Severity: **Low** · Confidence: **Confirmed** · Category: L
- Location: `.github/workflows/build.yml:28-30`
- `build.ps1` calls `Start-Process -Wait` on the published GUI executable five times for the
  startup measurement and once more for the idle-memory check. An app that fails to exit — a
  modal dialog on a runner, a hung single-instance handshake — blocks forever, and with no
  `timeout-minutes` the job runs to GitHub's 6-hour default.
- The idle-memory step has its own `WaitForExit(10000)` then `Kill()`, so that one is bounded;
  the five `-Wait` calls in `Measure-Startup` are **not**.
- **Recommended fix:** `timeout-minutes: 30` on the job, and a `-Wait` timeout in
  `Measure-Startup`.
- Fix risk: Low.

## M-10 — `FILES.txt` is left in the repository root if the source-zip step fails

- Severity: **Low** · Confidence: **Confirmed** · Category: E
- Location: `build/build.ps1:270-298`
- `FILES.txt` is written into the repo root at line 281 and deleted at line 298. With
  `$ErrorActionPreference = 'Stop'` and no `try/finally`, any failure in between — a locked
  file, a full disk, `Compress-Archive` refusing — leaves it behind as untracked litter that
  the *next* source zip would then include as a project file.
- **Recommended fix:** wrap 281-298 in `try/finally`, or write the listing into `dist\` and copy
  it into the staging folder from there, so the repo root is never touched.
- Fix risk: Low.

## M-11 — Package versions are declared twice

- Severity: **Info** · Confidence: **Confirmed** · Category: C
- Location: `tests/ScratchpadLite.Core.Tests/*.csproj:12-14` and
  `tests/ScratchpadLite.App.Tests/*.csproj:13-16`
- `Microsoft.NET.Test.Sdk 17.12.0`, `xunit 2.9.2` and `xunit.runner.visualstudio 2.8.2` are each
  pinned in two files. Bumping one and not the other puts two xunit versions in one solution.
  Dependabot groups them, which hides the risk rather than removing it.
- **Recommended fix:** central package management — a `Directory.Packages.props` with
  `ManagePackageVersionsCentrally`.
- Fix risk: Low, but it touches every csproj, so it is a tidy-up for its own commit.

---

## Checked and clean in this batch

- **The `NEEDS A DECISION` handshake works.** `build.ps1:94` greps `FONT_LICENSES.txt` for a
  marker that `FontLicenses.cs:209` really does write
  (`"NEEDS A DECISION BEFORE SHIPPING"`), and `FontPipelineTests.cs:616` asserts it. A
  build-time safety check that actually fires.
- **`app.manifest`** is otherwise correct: `asInvoker` with `uiAccess="false"`, PerMonitorV2 in
  both the 2016 and 2005 spellings, `longPathAware`, `activeCodePage` UTF-8 in the 2019
  namespace, and the Windows 10/11 supported-OS GUID.
- **The action pins** are all full 40-character commit SHAs with the release in a trailing
  comment, `permissions: contents: write` is the minimum the attach step needs,
  `if-no-files-found: error` and `fail_on_unmatched_files: true` both fail closed.
- **`.gitignore`** correctly keeps the font bundle, the fixtures, `data/`, the build output and
  the blueprint out, with explicit README exceptions.
- **`default-styles.json`** parses, and every style name in it matches the eleven
  `StyleSheet` names the tests assert.
- **`Measure-Startup`** correctly uses `-Wait` (a GUI exe would otherwise not block) and reads
  the result from a file rather than stdout, with both reasons written down. The first run is
  correctly excluded from the warm figure.
- **`build.ps1` never writes into `fonts/`** — it only reads the bundle and copies it into
  `dist`, which is what Section 0 requires.

## Not verified in this batch

- Whether `Compress-Archive`'s backslash entries break any tool other than the two I tested
  (Info-ZIP 6.00 and .NET). Python's `zipfile` is the common third consumer and treats the
  separator literally, but this project forbids other runtimes so I did not install one to check.
- Whether the WPF app actually exits cleanly under `--font-licenses` on a headless runner; the
  CI runs succeed, so it does in practice, but I did not isolate that step.
