# Scratchpad Lite — release QA checklist

The twenty-two checks from Section 10.2 of the blueprint, run against the
**v1.10** zip, plus the one Phase 10 added.

Each one says who checked it and how. Three answers are possible:

- **Test** — a test in the suite checks it on every run. The test is named.
- **Run** — checked here against the built `.exe`, with what came back.
- **You** — needs a person, a screen, or hardware this PC is not. These are the
  ones to do before you call the release done.

Seventeen of the twenty-three have a **You** part. For doing them in one sitting
on one other PC, in an order that spends the one-shot checks properly, see
[RELEASE_ACCEPTANCE.md](RELEASE_ACCEPTANCE.md) — SmartScreen only fires on a
file that was downloaded, and cold startup only means anything after a reboot,
so both are easy to spend by accident.

A check that needs a person is not a weaker check. It is the part a program
cannot see: whether something *looks* right, whether a printed page came out of
a real printer correctly, whether a PC that never had .NET on it runs the file.

---

## 1. A PC that never had .NET installed

> Copy the folder to a Windows PC that never had .NET installed. The .exe
> launches.

**You.** This is the one check in the list that cannot be faked on a developer's
machine, because this machine has the SDK on it and the app would find a runtime
even if it needed one.

What is checked here instead: the publish is self-contained, single-file and
ReadyToRun, and the app runs with every environment variable that could point it
at a shared runtime emptied (`DOTNET_ROOT`, `DOTNET_MULTILEVEL_LOOKUP`) and
`dotnet` taken off the `PATH`. Result below under *What was run here*. That
proves it is not *using* an installed runtime; only a clean PC proves it does not
*need* one.

Take the zip, extract it on the other PC, and run `ScratchpadLite.exe`.

## 2. Startup inside the budget

> The window is ready to type in within 1 second (warm) and 2 seconds (cold,
> after a reboot). The second launch with the full bundle is as fast as a launch
> with an empty `fonts/` folder.

**Run** for warm: **683 ms**, the median of runs 2 to 5, spread 669 to 728 ms.

The same code measured 726, then 692 (over nine runs), then 683. The spread
inside one set of five runs is about 60 ms, which is wider than the differences
between those three numbers, so `build.ps1` now prints the spread beside the
median. A bare number invites a hunt for a regression that is not there.

**You** for cold: it needs a reboot, and a reboot is the only way to empty the
file cache honestly. Reboot, run the `.exe`, and look at the startup line in
`data\logs\` or at Help → About.

## 3. Typing while the fonts are still being prepared

> First launch with the full bundle: you can type at once while the status bar
> shows "Preparing fonts". The bundled fonts appear in the picker as they're
> ready.

**You**, with a full `fonts/` folder. The font bundle is not in the repository
(licences and size), so this needs your own bundle. Drop a few hundred fonts in
`fonts/`, delete `data\font_cache`, and launch.

**Test** for the part that can be tested: `FontPreparerTests` checks that the
pass runs off the UI thread and reports as it goes, and `MainWindowTests` checks
that the window renders its first frame without it.

## 4. SmartScreen

> Windows SmartScreen may warn about an unknown publisher. "More info → Run
> anyway" works. (Document this in the README.)

**You** for the warning itself — it only appears for a file that has been
downloaded, so it needs the zip to come off the internet rather than off this
disk.

**Test**: `ReleaseAuditTests` checks the manifest asks for `asInvoker` and never
for elevation. **Documented**: README.md, *Windows SmartScreen*.

## 5. Every font type in the folder

> Drop a .ttf, .otf, .ttc, .woff, .woff2, a .pfb + .pfm pair, a .dfont, an .eot,
> and a .zip of fonts into `fonts/`. Reload. All appear under "Font folder". Drop
> a .fon and a .vfb. They appear in the Font Report with the reason.

**Test** for every type, against real files: `FontPipelineTests`,
`FontDecoderTests`, `Type1Tests`, `MacAndType42Tests`, `EotDecoderTests`,
`ZipFontSourceTests`, `ConvertedFontTests`. The ones that need a sample file step
aside when `tests/Fixtures/Fonts` is empty, so **run them once with your own
fixtures in place** if you want the full set.

**You** for the Font Report's wording: Tools → Font Report after a reload.

## 6. A converted Type 1 font, on screen and in print

> Type with a converted Type 1 font. It looks right on screen and in print.
> Regular, Bold, and Italic of one Type 1 family appear as one family.

**Test** for everything but the looking: `Type1ConverterTests` (glyph count,
advance widths against the AFM, the cmap, the `.pfm` grouping into one family)
and `ConvertedFontTests` (WPF really loads and draws the result).

**You** for how it looks printed.

## 7. FONT_LICENSES.txt

> Check `FONT_LICENSES.txt`. Every bundled family is listed and any flags make
> sense.

**Run**: `build.ps1` regenerates it from the bundle on every build and prints
anything flagged. **Test**: `FontLicensesTests` checks a font with no licence and
one whose licence forbids redistribution are both flagged.

**You** for whether the flags make sense for your bundle.

## 8. Deleting a font while the app runs

> While the app runs, delete a font from `fonts/`. Windows allows it (proves the
> cache works).

**Test**: `FontRegistryTests.AFontFolderFontBecomesUsableAndResolvesToItsCachedCopy`
— the registry loads the cached copy rather than the file in `fonts/`, which is
exactly what leaves the original deletable while the app is running.

**You** to see Windows allow it.

## 9. Every formatting option, through every format

> Type a paragraph using every formatting option. Save as each format. Reopen
> each. Compare with the fidelity matrix.

**Test**, and this is the largest test in the project:
`EditedContentRoundTripTests` builds a document with every feature the editing
commands can produce and writes and reads it back in every format, comparing
against that format's declared `Capabilities` — which is the same table the
guide's fidelity matrix is printed from.

## 10. A Word .docx and a LibreOffice .odt

> Open a .docx made in Word and an .odt made in LibreOffice. Formatting looks
> right. Save them and reopen in Word / LibreOffice with no repair prompt.

**Correction, v1.16.** The writing side's test coverage read better than it
was, and this check is where that mattered most. Everything below validated
documents written to a `MemoryStream` — and from v1.4 to v1.15 a `.docx`
written to a *file* did not get written at all: `FileOps.AtomicWrite` opened
its temporary file write-only and the Open XML packaging layer reads back what
it writes, so Save As .docx failed outright with "could not be saved." Reported
by the user, not by any test or audit pass. `FileOpsTests.ADocumentIsSavedIn`
`EveryFormatThroughARealFile` now writes every format through the real file
stream. Read the paragraph below about round trips as applying to the writing
side too: a validator is not a save, either.

**Test** for the writing side: every `.docx` this app writes passes
`OpenXmlValidator` with zero errors (`DocxTests`), and every `.odt` has its
`mimetype` first and uncompressed with resolving style references (`OdtTests`).
`SampleFilesTests` writes an `.odt` and an `.md` with those same writers and
reads them back, so the files handed over for the hand test are at least known
to be self-consistent.

**You** for all of the reading side, and this is a wider gap than the rest of
this document: **nothing in either suite opens a file another program wrote.**
`SampleFilesTests` writes rather than reads, and no test reads
`tests/Fixtures/Docs/` at all — only the font fixtures are consumed, which is
why that folder has never held more than its README. A round trip proves this
app agrees with itself, which is the one thing it cannot tell you here.

So: bring a real `.docx` from Word and a real `.odt` from LibreOffice, open
both, then save them from here and open them back in those programs and check
neither offers to repair the file. A validator is not Word.

**Half of that was done on 2026-12-02 (v1.16), and it found something.** A
`.docx` saved by hand from the built `.exe` was opened in Word 2016 on this
PC. Word read it with **no repair prompt**, no Protected View banner and no
error: the text, the Calibri 11, the word count and the style gallery
(`Normal`, `No Spacing`, `Heading`, `Heading 2`) all came through, and Word
left the file's bytes unchanged. On the question this check actually asks,
that is a pass.

But Word opened it in **Compatibility Mode** — its title bar says so on every
document this program writes. The cause is measured, not guessed:
`DocxWriter` creates `word/settings.xml` only when fonts are being embedded,
and even then it writes `w:embedTrueTypeFonts` alone, never a
`w:compat/w:compatSetting` for `compatibilityMode`. Absent that setting Word
assumes Word 2007. Confirmed by taking the very same file, adding nothing but
a `settings.xml` with `compatibilityMode` 15 (plus its content-type override
and relationship), and opening it again: the title read `handcheck-compat.docx
- Word`, with no Compatibility Mode and with Word's accessibility checker
going from "Unavailable" to "Good to go".

Not a corruption and not a repair, so it does not fail this check. It is a
wart on every Word document the program produces, and it is the first thing
anybody has learned by actually opening one of these files in Word — which is
the argument this section was already making.

**Fixed in v1.18**, and checked on 2026-12-23 with the published `.exe`: a file
it saved reports `CompatibilityMode` 15 in Word. The same check opened a
`.docx` that Word had made, with no warnings — but it held one line of plain
text, so it says nothing about formatting.

**Still not done:** the reading side with a real document. Nothing with
formatting in it from Word, and nothing at all from LibreOffice, has been opened
by this program, which remains the wider gap.

## 11. A .doc file

> Open a .doc. It shows the "not supported" message and nothing breaks.

**Test**: `FormatTests` checks that the registry knows a `.doc` is a Word file
and offers no handler for it, which is what makes the window say so rather than
try to read it.

## 12. A missing font

> Open a .docx that uses Helvetica. It shows in Arial. Saving keeps "Helvetica".

**Test**: `SubstitutionsTests` maps Helvetica to Arial, and
`FontRegistryTests.AMissingFontWithASubstituteIsNotReportedAsMissing` checks the
substitution is not treated as a missing font. The name on the run is the
document's own — `BridgeRoundTripTests` checks a family name survives being
built into the editor and walked back out, which is what puts "Helvetica" back
in the saved file.

## 13. Tabs and undo

> Switch tabs back and forth. Undo still works in each tab.

**Test**: `TabTests`, including the specific trap Section 6.12 names — a shared
undo stack losing a tab's history on a switch.

## 14. End the app and recover

> End the app in Task Manager with unsaved changes. Relaunch. Recovery offers the
> document.

**Test**: `RecoveryTests` kills a real process holding a real lock file and
checks the folder it left behind is then offered back.

**You** for the real thing, because Task Manager's End Task is the event this
feature exists for. Type in two tabs, end the task, relaunch.

## 15. AutoSave

> AutoSave is off on first run. Turn it on from the status bar. Edit a saved
> .docx, wait past the interval, and check the file on disk changed. Undo still
> works. An untitled document and a Markdown file with bold text are skipped,
> with the hover note explaining why.

**Test**: `AutoSaveTests` covers off-by-default, each of the four skip rules with
a case that is fine beside each one, the idle pause, and the undo history
surviving a save.

**You** for the switch, the hover note and the file on disk.

## 16. Spell check

> Spell check flags a misspelled word. Add to Dictionary works and survives a
> restart.

**Test**: `SpellCheckTests` covers the dictionary file's format and that a word
added to it is there on the next run.

**You** for the red underline and the right-click menu.

## 17. Dark theme

> Dark theme: menus, dialogs, title bar, and font picker are all readable.

**Test**: `ThemeTests` checks every brush key the themes use is defined in both,
so nothing falls back to a default that disappears on a dark background.

**You** for readable. Contrast is a judgement.

## 18. Print and PDF

> Print a 3-page document. It prints in one column with the right margins. Export
> as PDF produces the same.

**Test**: `PrintingTests` lays out a real page and counts where the glyphs landed
— one column, proved from the page rather than from the property that was set.

**You** for a real printer and real margins.

## 19. Opening a file into a running copy

> With the app running, drag a .docx onto the .exe (or run
> `ScratchpadLite.exe file.docx`). It opens in the running copy as a new tab.

**Test**: `SingleInstanceTests` sends real paths over the real named pipe.

**Run**: see *What was run here*.

## 20. Display scaling

> Test at 100%, 150%, and 200% display scaling. Nothing is blurry or cut off.

**Test**: `ReleaseAuditTests` checks the manifest claims Per-Monitor V2 DPI
awareness in both the 2016 and the 2005 spelling. Without that claim Windows
scales the window as a bitmap and every letter in it goes soft — which is this
check failing for one missing line.

**Run**: the editor was rendered at 96 and 192 DPI and the output compared;
the text and the formatting marks are drawn at the higher resolution rather than
scaled up.

**You** for the rest: change the scaling in Windows Settings while the app is
open, on more than one monitor if you have them, and look at the toolbar, the
status bar, the font picker and the dialogs.

## 21. A USB stick

> Copy the folder to a USB stick and run it there. Settings travel with it.

**You** — this needs a stick. The portable-path logic is `AppPathsTests`, and
the single-instance names carry a hash of the program folder
(`SingleInstanceTests`), so a copy on a stick and a copy in Documents are
separate applications rather than one fighting over a mutex.

## 22. A read-only program folder

> Put the folder somewhere read-only. The app runs and shows the portable-mode
> notice.

**Run**: see *What was run here*.

## 23. A document that carries its own font (v1.10)

> A .docx with a `fonts/` font opens in Word on another PC and shows that font.

**You**, and this one cannot be delegated to a test at all: it asks what Word
does, on a PC that does not have the font. Put a font in `fonts/`, turn on
Preferences → Saving → *Embed fonts from the font folder when saving*, write a
line in that font, save as `.docx`, and open it on the other PC.

**Test** for everything Word would reject the file over: `DocxEmbeddingTests`
checks the obfuscation, the schema, the order of the four faces, the font key
in the XML and the `w:embedTrueTypeFonts` flag — and the file passes
`OpenXmlValidator` with the fonts in it. `FontObfuscationTests` holds the
obfuscation against Microsoft's own implementation, which is the thing Word's
reader agrees with. `OdtEmbeddingTests` does the same for `.odt`, where the
equivalent question is whether LibreOffice shows the font.

**Also worth your eyes:** the same document opened back in Scratchpad Lite on
a PC without the font — it should look right, and the font should *not* appear
in the font picker, because it belongs to that document rather than to the PC.

---

## What was run here

These were run against the published `dist\ScratchpadLite` folder on this PC.
The commands for the four mechanical ones are in the v1.9 entry of
`CHANGELOG.txt`; what they produced is below. The `.docx` row is later and
different in kind — it was done by hand, in the window, at v1.16, and the date
is on the row.

None of these closes its check. Each is the part of one that a machine could
do on the machine that built the program, which is the part that proves least.

| Check | What was done | Result |
| --- | --- | --- |
| 1. No runtime on the `PATH` | Ran `ScratchpadLite.exe --measure-startup` with `DOTNET_ROOT` pointed at a folder that does not exist, `DOTNET_MULTILEVEL_LOOKUP=0`, and every `dotnet` entry stripped out of `PATH` | Launched and reached its first frame in **677 ms** |
| 10. Save As `.docx`, by hand (2026-12-02, v1.16) | Launched `dist\ScratchpadLite\ScratchpadLite.exe` (FileVersion 1.16.0.0, built from `93caadc`), typed a line into the new document, pressed Ctrl+Shift+S, left the type at **Word Document (\*.docx)**, typed a name with **no extension** and clicked Save | **Saved.** The dialog supplied `.docx`, the status bar said `Saved handcheck.docx.`, the format indicator changed from `TXT` to `WORD DOCUMENT`, the title lost its asterisk, and no error appeared. On disk: 3,176 bytes, a valid OPC package of 6 parts, `word/document.xml` well-formed and holding the typed text |
| 10. That file opened in Word (2026-12-02, v1.16) | Opened `handcheck.docx` in Word 2016 on this PC | **No repair prompt**, no Protected View, text and Calibri 11 and the style gallery all correct, 6 words as the app reported, and the file's SHA-256 unchanged afterwards. **But Word opened it in Compatibility Mode**, because `DocxWriter` never writes a `compatibilityMode` compat setting. Proved by adding only that setting to the same file, which then opened as an ordinary document. See check 10 above |
| 19. Hand-off to a running copy | Started the app, waited for it to be listening, then ran the `.exe` again with a file path | The second copy **exited on its own**, one process was left, and the first copy's log reads `opened handed-over.txt (Plain Text, 1 blocks, 0 warnings)` |
| 20. Display scaling | Rendered the editor to a bitmap at 96 and 192 DPI and compared them | Text, pilcrows, space dots and the tab arrow are all **drawn at the higher resolution**, not scaled up from the lower one |
| 22. Read-only program folder | Copied the folder, denied `FILE_WRITE_DATA` and `FILE_ADD_SUBDIRECTORY` on it with `icacls`, then ran the `.exe` | Ran in **686 ms**, created **nothing** beside the `.exe`, and put settings, styles, logs, the font cache and the recovery folder in `%LOCALAPPDATA%\ScratchpadLite` |

One note on check 22, for anyone repeating it. `icacls /deny "user:(W)"` is the
obvious way to make a folder read-only and the wrong one: icacls's `(W)`
includes `SYNCHRONIZE`, and denying that on the `.exe` stops Windows opening
the file at all — the app does not fail to write, it fails to start, which is
not the thing being tested. Denying `(WD,AD)` on the folder alone leaves
everything in it readable and runnable and stops anything new being made.

## What the suite covers

`dotnet test ScratchpadLite.slnx` — **1,199 tests, 602 in Core and 597 in App**,
all passing in Release for this build.

The tests named in this document are the ones that bear on a checklist item.
They are not the whole suite.
