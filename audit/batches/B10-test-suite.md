# Independent Inspection — Test Suite, Scratchpad Lite

Scope: every `.cs` file in `tests/ScratchpadLite.Core.Tests/`, `tests/ScratchpadLite.App.Tests/` and `tests/Shared/`. Binary fixtures in `tests/Fixtures/` were not opened (noted present; `tests/Fixtures/Fonts` is gitignored and empty on a clean clone — this matters a great deal, see D). Source files under `src/` were read only where a test's claim had to be checked against the code it exercises.

---

## Files read

All paths are relative to the repository root.

| File | Lines | Status |
|---|---|---|
| `tests\Shared\IrHelpers.cs` | 86 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\FontPipelineTests.cs` | 847 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\MarkdownTests.cs` | 793 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\OdtTests.cs` | 687 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\DocxTests.cs` | 630 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\Type1Tests.cs` | 419 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\FormatTests.cs` | 377 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\FontDecoderTests.cs` | 369 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\DocxEmbeddingTests.cs` | 367 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\FontEmbeddingSaveTests.cs` | 294 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\MacAndType42Tests.cs` | 280 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\FontEmbeddingTests.cs` | 273 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\OdtEmbeddingTests.cs` | 262 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\StyleSheetTests.cs` | 203 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\IrJsonTests.cs` | 203 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\FontFixtures.cs` | 199 | FULLY READ (helper, no tests) |
| `tests\ScratchpadLite.Core.Tests\PlatformTests.cs` | 173 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\SampleFilesTests.cs` | 148 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\EotDecoderTests.cs` | 122 | FULLY READ |
| `tests\ScratchpadLite.Core.Tests\TestPlan.cs` | 69 | FULLY READ (doc-only) |
| `tests\ScratchpadLite.Core.Tests\AssemblyInfo.cs` | 12 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\ListAndTableTests.cs` | 720 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\PhaseNineTests.cs` | 710 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\TabTests.cs` | 638 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\FindEngineTests.cs` | 608 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\FormatCommandsTests.cs` | 602 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\RtfTests.cs` | 582 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\RecoveryTests.cs` | 502 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\ImageAndLinkTests.cs` | 467 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\EditedContentRoundTripTests.cs` | 451 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\PrintingTests.cs` | 434 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\AutoSaveTests.cs` | 423 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\PhaseEightDialogTests.cs` | 401 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\BridgeRoundTripTests.cs` | 392 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\SpellCheckTests.cs` | 375 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\FontRegistryTests.cs` | 361 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\MainWindowTests.cs` | 275 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\ReleaseAuditTests.cs` | 254 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\ConvertedFontTests.cs` | 212 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\FileOpsTests.cs` | 203 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\EmbeddedFontTests.cs` | 182 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\SingleInstanceTests.cs` | 170 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\AppHost.cs` | 164 | FULLY READ (harness, no tests) |
| `tests\ScratchpadLite.App.Tests\VariableFontTests.cs` | 111 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\ThemeTests.cs` | 93 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\FontObfuscationTests.cs` | 92 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\ShellTests.cs` | 78 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\CommandsTests.cs` | 71 | FULLY READ |
| `tests\ScratchpadLite.App.Tests\AssemblyInfo.cs` | 8 | FULLY READ |
| `tests\Fixtures\**` (binaries) | — | NOT READ, by instruction. Folder is in `.gitignore`; absent on a clean clone and on CI. |
| `tests\**\obj\**\*.g.cs`, `*.AssemblyInfo.cs` | — | NOT READ: generated build output, not source. |

**48 source files, ~11,480 lines.** Nothing was unreadable.

---

## Hostile-input coverage table

"Hostile" counts a test **method** that feeds deliberately broken, crafted, truncated, traversing, absurdly large or otherwise adversarial input into production code. A method that feeds something this project's own writer produced is not hostile, however exotic the document.

Counts are **test methods** (`[Fact]`+`[Theory]`), not expanded theory cases — the 987 figure counts cases, and hostile tests here are almost all plain `[Fact]`s, so the case-level ratio is materially *worse* than the method-level ratio below.

### Core (`tests/ScratchpadLite.Core.Tests`)

| File | Methods | Hostile | Which |
|---|---:|---:|---|
| `DocxTests.cs` | 27 | **1** | `SomethingThatIsNotADocxIsRefusedRatherThanCrashing` :500 |
| `OdtTests.cs` | 32 | 2 | :606, :614 |
| `MarkdownTests.cs` | 33 | 6 | :569, :586, :616, :625, :655, :676 |
| `FormatTests.cs` | 22 | 1 | `SomethingThatIsNotUtf8IsReadAsWindows1252AndSaidSo` :268 |
| `IrJsonTests.cs` | 9 | 2 | :563, :575 |
| `StyleSheetTests.cs` | 14 | 2 | :723, :772 |
| `PlatformTests.cs` | 12 | 2 | :250, :321 |
| `EotDecoderTests.cs` | 8 | **8** | whole file |
| `FontDecoderTests.cs` | 11 | 7 | :105, :114, :179, :195, :204, :348, :355 |
| `FontPipelineTests.cs` | 36 | 9 | :14, :47, :124, :141, :384, :429, :454, :715, :831 |
| `Type1Tests.cs` | 21 | 4 | :55, :64, :353, :362 |
| `MacAndType42Tests.cs` | 8 | 4 | :45, :56, :162, :175 |
| `DocxEmbeddingTests.cs` | 15 | 4 | :118, :128, :326, :348 |
| `OdtEmbeddingTests.cs` | 10 | 2 | :215, :235 (one of them is defective — F5) |
| `FontEmbeddingTests.cs` | 17 | 3 | :185, :220, :266 |
| `FontEmbeddingSaveTests.cs` | 11 | 0 | — |
| `SampleFilesTests.cs` | 1 | 0 | — |
| `FontFixtures.cs`, `TestPlan.cs`, `AssemblyInfo.cs` | 0 | 0 | helpers only |
| **Core total** | **287** | **57 (20%)** | |

### App (`tests/ScratchpadLite.App.Tests`)

| File | Methods | Hostile | Which |
|---|---:|---:|---|
| `BridgeRoundTripTests.cs` | 37 | **1** | `ALinkThatIsNotAValidUri` :152 |
| `EditedContentRoundTripTests.cs` | 14 | **0** | — |
| `RtfTests.cs` | 22 | 2 | :449, :457 |
| `ListAndTableTests.cs` | 31 | 2 | :582, :608 |
| `ImageAndLinkTests.cs` | 23 | 6 | :197, :210, :221, :387, :414, :430 |
| `FindEngineTests.cs` | 30 | 3 | :236, :260, :273 |
| `FormatCommandsTests.cs` | 29 | 2 | :332, :476 |
| `TabTests.cs` | 25 | 1 | :233 |
| `RecoveryTests.cs` | 26 | 6 | :418, :445, :449, :453, :465, :480 |
| `AutoSaveTests.cs` | 29 | 1 | :217 |
| `PrintingTests.cs` | 21 | 1 | :377 |
| `PhaseEightDialogTests.cs` | 22 | 7 | :117, :132, :145, :161, :223, :235, :263 |
| `PhaseNineTests.cs` | 27 | 2 | :230, :258 |
| `SpellCheckTests.cs` | 20 | 2 | :95, :151 |
| `MainWindowTests.cs` | 8 | 0 | — |
| `FontRegistryTests.cs` | 8 | 1 | :170 |
| `ConvertedFontTests.cs` | 2 | 0 | both fixture-gated |
| `EmbeddedFontTests.cs` | 5 | 0 | — |
| `VariableFontTests.cs` | 3 | 0 | — |
| `FontObfuscationTests.cs` | 3 | 1 | :62 |
| `FileOpsTests.cs` | 11 | 3 | :67, :108, :129 |
| `SingleInstanceTests.cs` | 13 | 1 | :148 |
| `ThemeTests.cs` | 3 | 0 | — |
| `ReleaseAuditTests.cs` | 9 | 0 | reads the repo's own files |
| `CommandsTests.cs` | 4 | 0 | — |
| `ShellTests.cs` | 1 | 0 | — |
| `AppHost.cs` | 0 | 0 | harness |
| **App total** | **425** | **42 (10%)** | |

**Overall: ~99 of 712 test methods (14%) feed hostile input.** The claim about `DocxTests.cs` is **confirmed exactly**: one hostile test in 27 methods / 43 cases, and it is `Assert.ThrowsAny<Exception>` on the string `"this is not a zip at all"` — the weakest possible form.

The shape of the distribution is the story. Hostile coverage is concentrated almost entirely in the **font decoders** (`EotDecoderTests` 8/8, `FontDecoderTests` 7/11, `MacAndType42Tests` 4/8) — code that reads a *font*. The **document** readers, which are what a user actually points at an untrusted file with, have 1, 2 and 6 hostile tests respectively, and the editor/bridge layer has essentially none (`BridgeRoundTripTests` 1/37, `EditedContentRoundTripTests` 0/14).

---

## Findings

---

### F1 · No test ever hands a hostile archive to `.docx` or `.odt`, and `Limits.CheckZip` has no test at all
**Severity** Critical · **Confidence** Confirmed · **Category** A, E · **Location** `tests\ScratchpadLite.Core.Tests\FontDecoderTests.cs:346-369` (`LimitsTests`, the only class that tests `Limits`); `tests\ScratchpadLite.Core.Tests\DocxTests.cs:500-507`; `tests\ScratchpadLite.Core.Tests\OdtTests.cs:606-628`; `tests\ScratchpadLite.Core.Tests\FontPipelineTests.cs:429-452`

**What is wrong.** `LimitsTests` exercises exactly two of the five members of `Limits`: `CheckDecodedFontSize` (:348) and `CheckEntryName` (:355, :364). `CheckZip` — the entry-count cap, the 1 GB uncompressed cap and the 200:1 ratio guard — is called by **no test anywhere in the solution**. The one zip-bomb test, `ZipFontSourceTests.AZipBombIsRefused` (`FontPipelineTests.cs:429`), reaches it only through `ZipFontSource`, i.e. a `.zip` *of fonts*, and asserts `FileTooLargeException` without distinguishing which of the three guards fired.

**How it fails.** `Limits.CheckZip` is called from exactly two places in `src/`: `Fonts\ZipFontSource.cs:82` and `Formats\Odt\OdtReader.cs:41`. `DocxReader` never calls it. So a `.docx` — the format the app is most likely to be handed — has no entry-count cap, no uncompressed-size cap and no compression-ratio guard, and there is no test that would notice. The `.odt` path *does* call it, but no test ever sends an `.odt` zip bomb or an `.odt` with a traversing entry name, so if that one line were deleted in a refactor the suite would stay green. The two document hostile-input tests both stop at "this isn't a zip at all", which is the first byte of the first check — nothing past the archive signature is ever probed.

**Evidence.** `grep -rn "CheckZip" src tests` returns three hits, all in `src/` (`Limits.cs:50`, `ZipFontSource.cs:82`, `OdtReader.cs:41`), none in `tests/`.

**Recommended fix.** Add a `LimitsTests` case per guard driving `Limits.CheckZip` directly on a hand-built `ZipArchive` (10,001 entries; one entry inflating 1000×; one entry named `../x`). Then add one end-to-end test per container format — `.docx` and `.odt` — asserting that a bomb and a traversal entry are refused. The `.docx` one will fail immediately, which is the point.

**Fix risk.** Low for the tests. Wiring `CheckZip` into `DocxReader` is a one-line change but should be measured against startup, since it enumerates every entry.

---

### F2 · The entire Type 1 pipeline is tested only by tests that step aside on a clean clone, and its largest class has no test at all
**Severity** Critical · **Confidence** Confirmed · **Category** D, E · **Location** `tests\ScratchpadLite.Core.Tests\Type1Tests.cs:233-239`, `:270-280`, `:303-312`, `:326-334`; `tests\ScratchpadLite.Core.Tests\FontPipelineTests.cs:652-659`, `:715-724`, `:747-756`; `tests\ScratchpadLite.App.Tests\ConvertedFontTests.cs:43-52`

**What is wrong.** Every test that puts a real Type 1 font through the converter begins with a guard that returns when `tests/Fixtures/Fonts` is empty. `Type1ConverterTests.Fixtures()` (`Type1Tests.cs:214-229`) deliberately inserts `string.Empty` when no fixture is found so the `[Theory]` has a case; all three theories then open with `if (path.Length == 0) return;`. `ConvertedFontTests.WpfReadsEveryConvertedType1Font` — the only test that asks DirectWrite to read a converted font, described in its own XML comment as "the test that decides whether the converters work" — returns at line 50 when there are no fixtures.

Behind those guards sit the two largest untested files in the project: `src\ScratchpadLite.Core\Fonts\Type1\CharStringConverter.cs` (597 lines) and `CffWriter.cs` (506 lines), plus `Type2Writer.cs` (185). **No test file names any of the three.**

**How it fails.** On a clean clone and on CI — the configuration the project itself documents as 444 Core tests rather than 456 — the charstring interpreter, the `seac` accent handler, the CFF writer and the Type 2 encoder are executed by nothing. This is precisely where the proven uncatchable `StackOverflowException` lives: `CharStringConverter.cs:91` declares `private double _seacDepth`, `:485-530` implements `Seac(depth)` guarded on `_seacDepth > 0`, and `:530` reads `_ = depth;` — the recursion parameter is discarded. A 10-byte charstring kills the process, and the suite has no test that could ever construct one, because every test in this area needs a `.pfb` on disk.

**Evidence.** `for f in src/**/*.cs; do grep -rlw $(basename $f .cs) tests; done` reports zero test files mentioning `CharStringConverter`, `CffWriter` or `Type2Writer`. The guards are quoted above by line.

**Recommended fix.** `CharStringConverter` takes a byte array. It needs unit tests that are fixture-free: hand-written charstrings for each operator, a `seac` that points at itself, a `callsubr` chain past `MaxCallDepth`, a truncated operand, an empty array. These are a dozen lines each and would have caught the crash. Separately, commit a *tiny* synthetic `.pfb` built by the test itself (the project already builds a WOFF and a Type 42 wrapper by hand in `FontFixtures.cs:59` and `MacAndType42Tests.cs:70`, so the precedent exists) so the pipeline tests stop stepping aside.

**Fix risk.** None — pure test addition. Expect new failures; that is the finding.

---

### F3 · A test whose comment promises charstring validation asserts only that the array is non-empty
**Severity** High · **Confidence** Confirmed · **Category** C · **Location** `tests\ScratchpadLite.Core.Tests\Type1Tests.cs:260-265`

**What is wrong.** The comment reads: *"Every charstring decrypted to something an interpreter can read: the first byte is either a number or a known operator, never random."* The loop under it is:

```csharp
foreach (var (name, code) in font.CharStrings)
{
    Assert.True(code.Length > 0, $"{name} decrypted to nothing");
}
```

It never looks at the first byte, never checks it against the operator set, and never reads anything but `Length`.

**How it fails.** eexec decryption with a wrong key, a wrong `lenIV`, or an off-by-one on the binary segment boundary produces charstrings that are exactly as long as correct ones and entirely random. This test passes on all of them. Since it is the only assertion about decrypted content in the project, a decryption regression would reach the charstring interpreter as garbage — and the interpreter is the component with no tests at all (F2).

**Evidence.** Quoted above; the method is `ARealType1FontParses`, `Type1Tests.cs:233`.

**Recommended fix.** Assert what the comment says: `code[0]` is in `0..31` (an operator) or `32..255` (a number lead byte per the Type 1 encoding), and that walking the charstring terminates on `endchar` without running off the end.

**Fix risk.** Low. May expose that some fixtures do not satisfy it, which would itself be worth knowing.

---

### F4 · Four tests named "refused" / "never crashes" pass whether or not the thing is refused
**Severity** High · **Confidence** Confirmed · **Category** C · **Location** `tests\ScratchpadLite.Core.Tests\MarkdownTests.cs:692-701`; `tests\ScratchpadLite.App.Tests\RtfTests.cs:465-470`; `tests\ScratchpadLite.App.Tests\PrintingTests.cs:417-423`; and in the same family `tests\ScratchpadLite.Core.Tests\FontDecoderTests.cs:229-231`

**What is wrong.** The pattern is identical in the first three:

```csharp
var error = Record.Exception(() => Format.Read(input, "test.md", CancellationToken.None));
if (error is not null)
{
    Assert.IsType<InvalidDataException>(error);
}
```

`APathologicallyNestedFileIsRefusedCleanly` builds 400 levels of nested Markdown list and then asserts nothing unless an exception happens to be thrown. `TruncatedRtfIsRefusedOrReadButNeverCrashes` does the same for a half-written `.rtf`. `ThePdfPrinterIsLookedForByItsWindowsName` asserts nothing unless a PDF queue happens to exist on the machine.

**How it fails.** These are exactly the tests a reader of `QA_CHECKLIST.md` or the test list would count as "pathological input is handled". They are not. If `MarkdownReader` started returning a half-parsed document for a 400-deep file — or an empty one, or one with 2^400 paragraphs — the test would still pass, because no exception was thrown. The test cannot distinguish "handled correctly" from "silently wrong". `NoFixtures()` (`FontDecoderTests.cs:229`) is the honest version of the same thing: an empty method body with an XML comment stating that these tests "pass without checking anything".

**Evidence.** Quoted above by line.

**Recommended fix.** Each of these needs a positive assertion on the success branch too: for the Markdown one, assert the returned document has a bounded block count and a bounded nesting depth; for RTF, assert the text that survived is the text that was in the fragment; for the printer, split into "lookup does not throw" (always runs) and a fixture-gated queue-name check.

**Fix risk.** Low. The Markdown one may fail once a real assertion is added — again, the point.

---

### F5 · `ADeclarationPointingOutOfThePackageIsRefused` asserts nothing that a successful traversal would violate
**Severity** High · **Confidence** Confirmed · **Category** C · **Location** `tests\ScratchpadLite.Core.Tests\OdtEmbeddingTests.cs:235-261`, assertions at `:259-260`

**What is wrong.** The test rewrites an embedded font's `xlink:href` in `content.xml` to `../../../Windows/Fonts/arial.ttf`, re-reads the `.odt`, and then asserts only:

```csharp
Assert.All(result.EmbeddedFonts, f => Assert.Equal("Nimbus Roman", f.Family));
Assert.DoesNotContain(result.EmbeddedFonts, f => f.Bytes.Length == 0);
```

`Family` comes from the `style:name` attribute, not from the file that was read, and would still be `"Nimbus Roman"` if the reader had happily loaded `C:\Windows\Fonts\arial.ttf`. `Bytes.Length == 0` would likewise be false — arial.ttf is not empty. **The test passes identically whether the traversal was refused or honoured.**

**How it fails.** This is the only test in the project guarding the Section 7.5 rule for ODT font URIs. If `OdtReader` were changed to resolve the href against the filesystem instead of against the archive, every test would stay green and a crafted `.odt` would read arbitrary files off the opener's disk into a document.

**Evidence.** Quoted. The test's own comment at `:238-239` states the threat model correctly; the assertions do not test it.

**Recommended fix.** Assert the bytes: `Assert.Equal(Font(), Assert.Single(result.EmbeddedFonts).Bytes)`. That distinguishes "came from the package" from "came from anywhere else" exactly. Add a second case where *both* declarations (content.xml and styles.xml) are poisoned, so the fallback path cannot mask the result — at present the test's own comment at `:257-258` admits the styles.xml copy is what rescues it.

**Fix risk.** Low.

---

### F6 · "Clamped" tests assert that two constants exist, not that anything is clamped
**Severity** Medium · **Confidence** Confirmed · **Category** C · **Location** `tests\ScratchpadLite.App.Tests\RecoveryTests.cs:494-501`; `tests\ScratchpadLite.App.Tests\AutoSaveTests.cs:409-414`

**What is wrong.** `TheIntervalIsClampedRatherThanTakenLiterally` contains:

```csharp
Assert.True(Recovery.MinIntervalSeconds > 0);
Assert.True(Recovery.MaxIntervalSeconds >= 30 * 60);
```

No clamping function is called. `AutoSaveTests.TheIntervalHasAFloorAndACeiling` is the identical shape. Both names assert behaviour; both bodies assert arithmetic about two `const`s.

**How it fails.** The clamping that actually protects the user *is* tested, but in a different place — `PhaseEightDialogTests.cs:86-115` drives the Preferences dialog with `"2"` and `"999999"` and checks the result. That means these two tests add nothing, and worse, they read as coverage for `Recovery`'s and `AutoSave`'s own timer setup, which nothing tests. A zero-second interval arriving from a hand-edited `settings.json` and bypassing the dialog is not covered anywhere.

**Evidence.** Quoted.

**Recommended fix.** Either delete them as redundant or make them real: call whatever `Recovery`/`AutoSave` use to set their timer with 0 and with `int.MaxValue` and assert the effective interval.

**Fix risk.** Low.

---

### F7 · The suite contains culture-sensitive assertions and will fail on a comma-decimal or Turkish machine
**Severity** High · **Confidence** Confirmed · **Category** F · **Location** `tests\ScratchpadLite.App.Tests\PhaseEightDialogTests.cs:217-220`; `tests\ScratchpadLite.App.Tests\PhaseNineTests.cs:244-249`, `:272-275`; `tests\ScratchpadLite.App.Tests\FormatCommandsTests.cs:353-365`, `:367-376`

**What is wrong.** The dialogs parse and format every number with `CultureInfo.CurrentCulture` (`src\ScratchpadLite.App\UI\Dialogs\PageSetupDialog.xaml.cs:110`, `ParagraphDialog.xaml.cs:158,184,219`, `Preferences.xaml.cs:236,259,281`) using `NumberStyles.Float`, which permits `AllowDecimalPoint` but **not** `AllowThousands`. The tests feed invariant text:

- `PageSetupShowsInchesAndStoresPoints` sets `dialog.TopBox.Text = "0.5"` and asserts `dialog.Commit()` is true.
- `TheDialogRefusesAWordAndAnImpossibleNumber` sets `"1.5"` and asserts `Commit()` true with result 108 pt.
- `TheDialogTakesAutomaticAndATypedMultiple` sets `"1.3"` and asserts 1.3.

On `de-DE`/`fr-FR`, `.` is the group separator, `AllowThousands` is off, so `TryParse` fails, `Commit()` returns false, and all three fail.

Separately, `FormatCommands.ChangeCase` uses `text.ToUpper(CultureInfo.CurrentCulture)` (`src\ScratchpadLite.App\Editor\FormatCommands.cs:460-477`). On `tr-TR`, `"the quick BROWN fox".ToUpper()` yields `"THE QUİCK BROWN FOX"` (dotted capital I), so `ChangeCase_RewritesTheLetters` and `ChangeCase_Sentence_CapitalisesAfterEachFullStop` fail.

**How it fails.** The project ships with `<InvariantGlobalization>false</InvariantGlobalization>` — asserted deliberately at `ReleaseAuditTests.cs:175` — so the app genuinely runs under the user's culture. A European or Turkish contributor cloning this repo gets five red tests that have nothing to do with their change, and the suite's "987 passing" is a statement about one machine's regional settings. More to the point: the behaviour the tests *should* be pinning — that a German user can type `0,5` into the margin box — is not tested at all.

**Evidence.** Line references above, cross-checked against `grep -n "CurrentCulture" src/ScratchpadLite.App/UI/Dialogs/*.cs`.

**Recommended fix.** Give the test assembly a fixture that sets `CultureInfo.DefaultThreadCurrentCulture` explicitly for the duration of a run, and add one `[Theory]` per dialog that runs the same input under `en-US`, `de-DE` and `tr-TR`, with the expected text written per culture. This is also the test that would reveal whether the app is actually usable in `de-DE`, which nobody has checked.

**Fix risk.** Medium — pinning the culture may surface more failures than the five identified here.

---

### F8 · Tests write into the user's real data, font and recent-files folders
**Severity** High · **Confidence** Confirmed · **Category** F · **Location** `tests\ScratchpadLite.App.Tests\FontRegistryTests.cs:100-117` and `:139`; `tests\ScratchpadLite.App.Tests\FileOpsTests.cs:177-202`; `tests\ScratchpadLite.Core.Tests\FontEmbeddingSaveTests.cs:152-214`, `:275-293`; `tests\ScratchpadLite.App.Tests\EmbeddedFontTests.cs:41-49`

**What is wrong.** `AFontFolderFontBecomesUsableAndResolvesToItsCachedCopy` does this:

```csharp
AppPaths.Initialize();
Directory.CreateDirectory(AppPaths.FontDir);
var dropped = Path.Combine(AppPaths.FontDir, "sp-test-font.ttf");
File.Copy(source!, dropped, overwrite: true);
...
index.Save(AppPaths.FontIndexFile);
FontRegistry.StartBackgroundPreparation();
```

That is a copy of `arial.ttf` into the **real `fonts/` folder** — the folder `CLAUDE.md` declares untouchable because "the user puts font files there" — and an overwrite of the **real font index**. `FontEmbeddingSaveTests` and `EmbeddedFontTests` write into the real `data/font_cache`. `RecentFilesTests` (`FileOpsTests.cs:177`) adds and removes entries in the user's real recent-files store.

**How it fails.** Three ways. (1) `File.Copy(..., overwrite: true)` into `fonts/` will silently replace a user font named `sp-test-font.ttf` — unlikely, but the rule exists because the cost is somebody's file. (2) `index.Save(AppPaths.FontIndexFile)` overwrites the index built from the user's real fonts with one built from a temp scan; the next real launch pays a full rebuild, or shows a font list missing the user's fonts. (3) `RecentFiles.Add/Remove` mutate a list the user sees in the File menu; the `Remove` calls at `:200-201` are not in a `finally`, so an assertion failure anywhere above leaves two bogus GUID-named `.txt` paths in the user's recent files permanently.

Contrast `SpellCheckTests.InTempFile` (`SpellCheckTests.cs:348-374`), whose comment reads *"The real dictionary lives in the data folder and a test has no business writing there."* The project knows the rule; four files break it.

**Evidence.** Quoted. `MainWindowTests.cs:30-38` documents the same hazard explicitly and avoids it with `MeasureStartup: true`.

**Recommended fix.** Give `AppPaths` a test-scoped override (one already exists for the font dir — `AppPaths.OverrideFontDir`, used at `PlatformTests.cs:368`) and route every font/recovery/recent test through a temp root, as `RecoveryTests` already does with `new Recovery(_root.FullName, ...)`. At minimum, wrap the `RecentFiles` mutations in `try/finally`.

**Fix risk.** Low–medium: `FontRegistry` is static and its background preparation is global, so isolating it properly may need a seam.

---

### F9 · Nothing in the suite exercises document depth or size, in any format
**Severity** Critical · **Confidence** Confirmed · **Category** A, E · **Location** `tests\ScratchpadLite.Core.Tests\FormatTests.cs:312-330` (largest table tested through `TxtFormat`: 2×2, flat); `:155-187` (largest table through `IrFeatures.Used`: one cell); `tests\ScratchpadLite.Core.Tests\DocxTests.cs:277-319`; `tests\ScratchpadLite.Core.Tests\OdtTests.cs:234-272`; `tests\ScratchpadLite.App.Tests\ListAndTableTests.cs:608-617`

**What is wrong.** Across 712 test methods, the deepest structure anyone builds is a three-row table with a row span. **No test anywhere nests a table inside a table cell.** No test builds a document with more than ~400 blocks (`PhaseNineTests.cs:623`, and that one is a rendering-budget test, not a save). The only size-pressure test in the whole suite is `AnOutsizeTableIsClampedRatherThanBuilt` (`ListAndTableTests.cs:608`), which asks for 10,000×10,000 and asserts the *editor command* clamps it — it says nothing about what a **reader** will accept from a file.

**How it fails.** This is the single gap that lets both of the remaining proven defects through. `TxtFormat.Flatten` (`src\ScratchpadLite.Core\Formats\TxtFormat.cs:162`, recursing at `:214` and `:227-230`) and `IrFeatures.Scan` recurse per nesting level with no depth cap; 2,000 nested tables kills the process on save-as-`.txt`. The suite's deepest `TxtFormat` input is `ATableBecomesTabSeparatedRows` — two rows, two cells, no nesting. Likewise `OdtReader`'s `Descendants(table-row)` versus `DocxReader`'s `Elements<TableRow>()` produces 2^k duplication, and no test in `OdtTests.cs` ever nests a table, so the two readers' table handling is never compared on anything but a flat grid.

**Evidence.** `grep -rn "new Table" tests/` — every construction is a flat list of `Cell` containing only `Paragraph`s. `IrHelpers.cs` offers no nested-table helper.

**Recommended fix.** One parameterised test, applied to every reader and every writer: build a document with *k* nested tables (k = 1, 8, 64, 1000), save it, read it back, and assert either a clean round trip or a clean `InvalidDataException` — never a hang, never 2^k blocks, never a process exit. Add the same for a 50 MB text body and for 100,000 paragraphs. A depth cap in the IR, asserted once, would then be enforced everywhere.

**Fix risk.** Low for the tests; they will fail, loudly and by crashing the test host, which is itself a reporting problem the team should expect.

---

### F10 · Round-tripping is the only coverage for three readers that parse untrusted bytes
**Severity** High · **Confidence** Confirmed · **Category** B · **Location** `tests\ScratchpadLite.Core.Tests\DocxTests.cs:39-57` (`RoundTrip` helper, used by 24 of 27 methods); `tests\ScratchpadLite.Core.Tests\OdtTests.cs:40-55` (used by ~22 of 32); `tests\ScratchpadLite.Core.Tests\MarkdownTests.cs:31-47` (used by ~20 of 33); `tests\ScratchpadLite.App.Tests\BridgeRoundTripTests.cs:31-58` (36 of 37)

**What is wrong.** `CLAUDE.md` states that round-tripping "only proves this program agrees with itself". By that definition:

| Reader | Round-trip-only methods | Fed bytes this project did **not** write |
|---|---:|---|
| `DocxReader` | 24 / 27 | 1 (`"this is not a zip at all"`) |
| `OdtReader` | 22 / 32 | 2 (a non-zip, a zip with one `hello.txt`) |
| `MarkdownReader` | 20 / 33 | 6 (and Markdig, a third-party parser, does the parsing) |
| FlowDocument bridge | 36 / 37 | 0 |
| `RtfFormat.ReadToIr` | 14 / 22 | 5 — three hand-written foreign fixtures plus two malformed |

**Roughly 310 of 712 test methods (44%) are pure round trips,** and the proportion is higher by case count because the biggest `[Theory]` blocks (every underline kind, every number format, every paragraph style, in four files each) are all round trips.

`DocxReader`, `OdtReader` and the ODT `StyleTable` are the three places where bytes from a stranger's file become program state, and for all three the round trip is effectively the only oracle. `RtfTests` is the honourable exception — it hand-writes WordPad-, Word- and LibreOffice-shaped RTF (`RtfTests.cs:300`, `:336`, `:390`) precisely so the test is not measuring WPF against itself — and that file is the model the DOCX and ODT tests should have followed.

**How it fails.** A reader and writer that share a misunderstanding agree perfectly. The DOCX writer is validated against `OpenXmlValidator` (`DocxTests.cs:62-74`), which is a genuine external oracle for the *writer* — but there is no equivalent for the *reader*, and no `.docx` in the repository that Word produced. Word's own quirks (localised style IDs, `w:val="0"` three-valued flags, `altChunk`, `mc:AlternateContent`, vertical merge continuation cells written by other tools) are exercised only in the shapes this project's own writer emits. The reader is far more likely than the writer to be where a defect ships, and it is where coverage is weakest.

**Evidence.** Counted by call site of each file's private `RoundTrip` helper.

**Recommended fix.** Commit a small set of real `.docx` and `.odt` files produced by Word and LibreOffice (they are the project's own documents; licensing is not an obstacle the way it is for fonts) and read them with no writer involved, asserting against hand-written expectations. Where that is refused, follow the `RtfTests` precedent: hand-build the XML parts the way each foreign tool writes them.

**Fix risk.** Low. Adds fixtures; `build.ps1` already excludes `tests/Fixtures` from the source zip.

---

### F11 · Twenty tests step aside; the documented figure is twelve, and the omissions include the ones that matter
**Severity** High · **Confidence** Confirmed · **Category** D

Every early return in the suite, with a verdict:

| Location | Gate | Verdict |
|---|---|---|
| `Type1Tests.cs:192` | no `.pfm` fixture | Legitimate convention |
| `Type1Tests.cs:236` | no `.pfb` fixture | **Quietly not testing** — Type 1 parse |
| `Type1Tests.cs:272` | no `.pfb` fixture | **Quietly not testing** — Type 1 convert |
| `Type1Tests.cs:278` | documented Multiple-Master refusal | Legitimate |
| `Type1Tests.cs:305`, `:311` | no fixture / refusal | **Quietly not testing** — cmap reachability |
| `Type1Tests.cs:331` | no `.pfb` fixture | **Quietly not testing** — PFA/PFB equivalence |
| `FontPipelineTests.cs:658` | no `.pfa` fixture | **Quietly not testing** |
| `FontPipelineTests.cs:700` | no `.eot` fixture | **Quietly not testing** |
| `FontPipelineTests.cs:723` | no Multiple-Master `.PFB` | **Quietly not testing** — a hostile-input test |
| `FontPipelineTests.cs:754` | no `.pfa`+`.afm` pair | **Quietly not testing** |
| `FontPipelineTests.cs:811` | no `.pfa`+`.afm` pair | **Quietly not testing** |
| `FontDecoderTests.cs:157`, `:210` → `NoFixtures()` `:229-231` | no `.woff2` | **Quietly not testing**, and the empty-method form is worse than a bare `return` (F13) |
| `FontEmbeddingSaveTests.cs:229` | no Windows font | Legitimate |
| `FontEmbeddingSaveTests.cs:254` | Windows font forbids embedding | Legitimate and well-reasoned |
| `FontRegistryTests.cs:67` | no `.woff2` | **Quietly not testing** — WOFF2 through DirectWrite |
| `ConvertedFontTests.cs:50`, `:104` | no fixtures | **Quietly not testing** — the *only* DirectWrite check on converted fonts |
| `EmbeddedFontTests.cs:54, 76, 96, 115, 132` (5×) | no `arial.ttf` | Legitimate |
| `VariableFontTests.cs:71, 87` | no Bahnschrift | Legitimate |
| `PhaseNineTests.cs:327` | no glyph typeface for a system font | Legitimate, and the comment is the best in the suite |
| `BridgeRoundTripTests.cs:373` | no folder fonts registered | **Quietly not testing** — see below |
| `ReleaseAuditTests.cs:83, 105, 121, 137, 158, 180, 194, 217, 237` (9×) | repo root not found | **Conditionally dangerous** (F19) |

**Count: 20 fixture/environment gates plus 9 repo gates = 29 early returns**, against the "twelve" in `CLAUDE.md`.

Two deserve naming individually:

- **`BridgeRoundTripTests.AFontFromTheFontFolderIsRecordedByNameNotByPath`** (`:365-386`). Its comment says the thing it guards: *"Writing that into a saved document would put a path from this machine into the file."* It returns at `:373` whenever the font folder is empty — i.e. on every clean clone and on CI. This is a privacy guard that never runs on the machines where regressions are introduced.
- **`FontPipelineTests.AMultipleMasterFontIsReportedInTheIndexRatherThanCrashingThePass`** (`:715`). A hostile-input test, gated on a fixture whose filename must begin with `Z` (`:719`). It is counted in the hostile column of the table above; on CI it tests nothing.

**How it fails.** The convention itself is sound — a test that cannot get what it needs should not fail. The problem is that the convention has been applied to the project's *highest-risk* code (Type 1 conversion, WOFF2, DirectWrite loading) rather than only to its environment-dependent corners, and the result is that the components with the least coverage look identical, from a green build, to the components with the most.

**Recommended fix.** Three things, none large. (1) Make stepping aside *visible*: have each gate write to `ITestOutputHelper` and increment a counter that one summary test asserts against an expected number, so "444 instead of 456" becomes "12 skipped: here they are" rather than folklore in a markdown file. xUnit 2.9 has no runtime skip, but `Assert.Skip` exists in xUnit v3 and `SkippableFact` is a one-package alternative. (2) Build the fixtures the tests need rather than waiting for them — the suite already hand-builds a WOFF, a PFA, a Type 42 and a Mac resource fork, so a minimal `.pfb` and a minimal `.woff2` are in the same spirit. (3) Ungate `AFontFromTheFontFolderIsRecordedByNameNotByPath` by registering a temp font folder for it.

**Fix risk.** Low.

---

### F12 · Tests with no assertion
**Severity** Medium · **Confidence** Confirmed · **Category** C · **Location** `tests\ScratchpadLite.Core.Tests\FontDecoderTests.cs:364-368`; `tests\ScratchpadLite.App.Tests\RecoveryTests.cs:445-447`, `:480-492`; `tests\ScratchpadLite.App.Tests\SingleInstanceTests.cs:163-169`; `tests\ScratchpadLite.App.Tests\AutoSaveTests.cs:395-407`; `tests\ScratchpadLite.App.Tests\ListAndTableTests.cs:582-606`

Six tests whose pass condition is "no exception was thrown":

- `AnOrdinaryEntryNameIsAccepted` — calls `Limits.CheckEntryName(name)` and discards the result.
- `DiscardOnAFolderThatIsNotThereDoesNothing` — a bare expression-bodied call.
- `AWriteThatCannotHappenIsLoggedRatherThanThrown` — asserts `Claim()` is false, then calls `WriteNow` with nothing after it.
- `StartListeningTwiceIsHarmless` — two calls, no assertion.
- `StopLeavesNoTimerBehind` — three calls, no assertion; the name promises something about timer state that is never read.
- `TheTableCommandsDoNothingOutsideATable` — nine command calls, one unrelated assertion at `:602`.

**How it fails.** "Does nothing" and "is harmless" are claims about state, and none of these reads any state. `StopLeavesNoTimerBehind` is the clearest: a `Stop()` that left a `DispatcherTimer` running would pass it, and a leaked timer is exactly the bug the name describes. `TheTableCommandsDoNothingOutsideATable` would pass if one of those nine commands silently corrupted the document, as long as it did not throw.

**Recommended fix.** Each needs one observation. `StopLeavesNoTimerBehind` should assert the `DueForSave` event does not fire after `Stop()`. `TheTableCommandsDoNothingOutsideATable` should walk the document to IR before and after and assert equality. `AWriteThatCannotHappenIsLoggedRatherThanThrown` should assert no file appeared.

**Fix risk.** Low.

---

### F13 · Loose numeric assertions six-fold weaker than the requirement they cite
**Severity** Low · **Confidence** Confirmed · **Category** C · **Location** `tests\ScratchpadLite.App.Tests\SingleInstanceTests.cs:158-160`; `tests\ScratchpadLite.App.Tests\FontRegistryTests.cs:336-338`

`WithNobodyListeningTheHandOffGivesUp` asserts `clock.Elapsed < 20 seconds` with the message *"Section 6.15 asks for about three"*. `TheDropdownOpensUnderThreeHundredMilliseconds` asserts `elapsed < 2000` against a stated 300 ms target. Both print the real number, which is the right instinct — but a test named after a 300 ms budget that passes at 1999 ms is a test that will go on passing through a 6× regression. The project's own startup budget discipline (1.0 s warm, measured on a real PC by `build.ps1`) is much sharper than this.

**Recommended fix.** Keep the loose assertion as a hard failure gate, and add the measured value to the build's reported numbers alongside startup and idle memory, so a drift from 40 ms to 900 ms is visible even though no test fails.

**Fix risk.** None.

---

### F14 · A test asserts a fact about the machine it runs on, which the project's own rules forbid
**Severity** Low · **Confidence** Confirmed · **Category** F · **Location** `tests\ScratchpadLite.App.Tests\VariableFontTests.cs:100-110`

`AFontWithNoLightFaceFallsBackRatherThanThinningTheLetters` renders `"Arial"` at `FontWeights.Light` and at `FontWeights.Regular` and asserts the two bitmaps are byte-identical, with the message *"Arial has no Light face to show"*. That is a statement about the font set installed on the test machine, not about this program. On a machine with Arial Light installed — a common enough Office/Creative Cloud side effect — it fails, and the failure says nothing about the code. Its two neighbours in the same file correctly step aside when Bahnschrift is missing; this one does not check for Arial at all.

**Recommended fix.** Gate it on `new FontFamily("Arial").FamilyTypefaces` containing no Light face, and step aside if it does — the same shape as `Available()` at `:36`.

**Fix risk.** None.

---

### F15 · Global state is mutated and never restored
**Severity** Medium · **Confidence** Likely · **Category** F · **Location** `tests\ScratchpadLite.Core.Tests\PlatformTests.cs:365-371`; `tests\ScratchpadLite.App.Tests\FontRegistryTests.cs:192-210`; `tests\ScratchpadLite.App.Tests\ShellTests.cs:12-23`

`OverrideFontDir_ResolvesARelativePathAgainstTheProgramFolder` calls `AppPaths.OverrideFontDir("test-fonts")` and never puts it back. Every test that runs after it in the Core assembly sees `AppPaths.FontDir` pointing at a folder that does not exist. In the current ordering that happens to be harmless — `FontPreparerTests` passes explicit folder paths — but it is a latent order dependency, and `AssemblyInfo.cs:167` disables parallelisation precisely because this family of tests is "integration tests over shared global state".

`RecentlyUsedKeepsTheLastEightNewestFirst` leaves ten `"Font N"` entries in `FontRegistry`'s static recent list for the rest of the run. `StartupTimerTests.FirstRender_RecordsATimeOnce` relies on `StartupTimer` being unmarked when it runs.

**Mitigating.** The suite is explicitly serial in both assemblies (`Core.Tests\AssemblyInfo.cs:167`, `App.Tests\AssemblyInfo.cs:175`), with a well-written explanation. The risk is a future reorder or a decision to re-enable parallelism, not today's run.

**Recommended fix.** `IDisposable` on `AppPathsTests` restoring the font dir; a reset hook on `FontRegistry.Recent()` for tests.

**Fix risk.** Low.

---

### F16 · Leaked WPF windows and deliberately abandoned temp directories
**Severity** Low · **Confidence** Confirmed · **Category** F · **Location** `tests\ScratchpadLite.App.Tests\PhaseEightDialogTests.cs` (all 22 tests); `tests\ScratchpadLite.App.Tests\ConvertedFontTests.cs:164-181`

Every test in `PhaseEightDialogTests` constructs a `Preferences`, `PageSetupDialog` or `RecoveryDialog` — each a `Window` — and never closes it. `PhaseNineTests` does the same job correctly with `try { ... } finally { dialog.Close(); }` (`:186-199`), so the pattern is known. Twenty-two orphaned windows accumulate on the shared `AppHost` dispatcher thread for the remainder of the run.

`ConvertedFontTests.Load` (`:176-180`) creates a fresh `sp-conv-{guid}` directory per font and documents that it is never deleted, because WPF holds the file open. That is a correct diagnosis, but the consequence is that every developer run leaves permanent directories in `%TEMP%`, and nothing ever cleans them.

**Recommended fix.** `try/finally` close in `PhaseEightDialogTests`. For the font folders, sweep stale `sp-conv-*` directories older than a day at the start of the fixture — the app already does exactly this for unpacked embedded fonts (`FontEmbedding.TidyUnpacked`).

**Fix risk.** None.

---

### F17 · `ReleaseAuditTests` becomes nine silent passes if the solution file is ever renamed
**Severity** Medium · **Confidence** Confirmed · **Category** D · **Location** `tests\ScratchpadLite.App.Tests\ReleaseAuditTests.cs:39-54`, gates at `:83, :105, :121, :137, :158, :180, :194, :217, :237`

`RepoRoot()` walks up looking for the literal string `"ScratchpadLite.slnx"`. All nine tests begin `if (Manifest() is not { } manifest) return;` or equivalent. These tests guard the claims the release rests on: Per-Monitor V2 DPI awareness, `asInvoker`, `SelfContained`, `PublishSingleFile`, one `<Version>` in one place, and the presence of every shipped document.

**How it fails.** Rename the solution, move the test output, or run the tests from a published location, and nine tests reporting on the release configuration turn into nine no-ops that still appear in the green count. The one test among them that *would* notice — `TheManifestIsTheOneTheBuildEmbeds` (`:152`) — is itself gated the same way.

**Recommended fix.** One `[Fact]` that asserts `RepoRoot()` is not null when running from a `bin/` path under a git working tree, so the gate's own precondition is checked rather than assumed. Alternatively embed the manifest and csproj as `EmbeddedResource` in the test assembly, removing the filesystem dependency entirely.

**Fix risk.** Low.

---

### F18 · Four user-visible settings are round-tripped through a dialog and tested nowhere else
**Severity** Medium · **Confidence** Confirmed · **Category** E · **Location** `tests\ScratchpadLite.App.Tests\PhaseEightDialogTests.cs:52-55`; `tests\ScratchpadLite.Core.Tests\PlatformTests.cs:272`

`TxtWriteBom`, `MaxOpenFileBytes`, `RecentFilesCount` and `SuppressSaveWarning` appear in the tests exactly twice: once in the `Settings` literal of `PreferencesGivesBackWhatItWasGiven`, and once as `Assert.Equal(10, settings.RecentFilesCount)` in `Defaults_MatchTheBlueprint`. `grep -rn` across `src/` confirms the only consumers are `Preferences.xaml.cs:124-128` (display) and `:225-228` (collection). Nothing reads them to act on them.

**How it fails.** The tests prove the dialog carries these values to and from `settings.json` — which is all they are asked to prove, and they prove it correctly. The result is that four settings a user can change, including one that caps the size of a file the app will open (a Section 7.5 control), have full apparent test coverage while doing nothing. A test suite cannot be expected to notice an unused property on its own, but a test named `AFileOverTheConfiguredLimitIsRefused` would not exist to be written without someone noticing.

**Recommended fix.** One behavioural test per setting: a `.txt` save with `TxtWriteBom` on emits `EF BB BF`; an open of a file over `MaxOpenFileBytes` is refused; the recent list is truncated to `RecentFilesCount` (note `FileOpsTests.cs:188` hardcodes `RecentFiles.Load(10)`); a save warning the user suppressed does not reappear. All four will fail.

**Fix risk.** Low for tests, medium for the implementation they will demand.

---

### F19 · No test covers an oversize embedded font part or an oversize image on the read path
**Severity** Medium · **Confidence** Confirmed · **Category** A, E · **Location** `tests\ScratchpadLite.Core.Tests\DocxEmbeddingTests.cs:326-366`; `tests\ScratchpadLite.App.Tests\ImageAndLinkTests.cs:221-247`

`DocxEmbeddingTests` has two good tamper tests — a damaged `.odttf` part (`:326`) and a zero-length one (`:348`) — but never an *oversized* one. The DOCX font-size guard in the reader sits behind `if (stream.CanSeek)`, which is false for every OpenXML part stream, so the check never executes; no test would show that, because no test supplies a part large enough for it to matter.

On images, `AnOversizePictureFileIsRefusedBeforeItIsRead` (`ImageAndLinkTests.cs:221`) covers `ImageSupport.MaxImageBytes` — a 64 MB cap on the **editor's insert-from-file** path (`src\ScratchpadLite.App\Editor\ImageSupport.cs:53,77`). There is no equivalent cap, and no test, on image bytes arriving from inside a `.docx`, `.odt`, `.md` or `.rtf`.

**Recommended fix.** Add a `.docx` whose font part is `MaxDecodedFontBytes + 1` and assert refusal; add a reader test per format with a 200 MB image part. Both will fail, and the first will also demonstrate that the `CanSeek` branch is dead.

**Fix risk.** Low for the tests.

---

### F20 · `TheWrongKeyGivesBackSomethingThatIsNotAFont` asserts only inequality
**Severity** Low · **Confidence** Confirmed · **Category** C · **Location** `tests\ScratchpadLite.Core.Tests\DocxEmbeddingTests.cs:118-126`

The name claims the output "is not a font"; the body asserts `Assert.NotEqual(Font(), wrong)`. Any single changed byte satisfies it. The right assertion is that the first four bytes are no longer a recognised sfnt tag, or that `FontInspector.Read` refuses the result — which is the behaviour the reader actually depends on when it declines a mis-keyed part.

**Recommended fix.** Assert `FontInspector.Read(wrong)` throws.

**Fix risk.** None.

---

### F21 · A zero-width space inside a test method name
**Severity** Info · **Confidence** Confirmed · **Category** N · **Location** `tests\ScratchpadLite.Core.Tests\Type1Tests.cs:97`

The identifier is `EveryStandardNameIsOne\u200BTheGlyphListKnows` — `od -c` on line 97 shows `e I s O n e 342 200 213 T h e`, i.e. U+200B ZERO WIDTH SPACE between "One" and "The". C# permits it in an identifier, so it compiles and the test runs.

**How it fails.** `grep "EveryStandardNameIsOneTheGlyphListKnows"` returns nothing. `dotnet test --filter "FullyQualifiedName~EveryStandardNameIsOneThe"` matches nothing. Anyone who copies the name out of the test runner's output and searches for it will conclude the test does not exist. It is harmless until it is the test that fails.

**Recommended fix.** Delete the character. Consider an `.editorconfig` rule or a CI grep for non-ASCII in identifiers.

**Fix risk.** None.

---

### F22 · (G) The shared compile include is clean
**Severity** Info · **Confidence** Confirmed · **Category** G · **Location** `tests\Shared\IrHelpers.cs`; `tests\ScratchpadLite.Core.Tests\ScratchpadLite.Core.Tests.csproj:26-31`; `tests\ScratchpadLite.App.Tests\ScratchpadLite.App.Tests.csproj:24-27`

Checked all four hazards named in the brief:

- **Duplicate symbols.** None possible. `Ir` is `internal static` in `ScratchpadLite.Tests.Shared`; the two test projects are separate assemblies, so two `internal` copies never meet. Neither project references the other.
- **Divergent behaviour.** The file is pure functions over `ScratchpadLite.Core.Model` records with no static mutable state. `MinimalPng()` returns a fresh array per call (collection expression, not a cached static), so `ImageAndLinkTests.cs:114` calling `png.ToArray()` to get "a copy, same bytes" is working as intended and the two assemblies cannot drift.
- **WPF leaking into the `net10.0` Core test project.** It cannot happen silently. `Core.Tests` targets plain `net10.0` with no `UseWPF`, so any WPF type added to `tests/Shared` is a **compile error in Core.Tests**, not a runtime surprise. `IrHelpers.cs:18-24` states this as a deliberate constraint and names the three editor helpers (`InEditor`, `CellText`, `NewParagraph`) that are kept out for it. Verified: the only `using` is `ScratchpadLite.Core.Model`.
- **Internals access.** `InternalsVisibleTo` is declared correctly in `src\ScratchpadLite.Core\ScratchpadLite.Core.csproj:31-32` (both test projects) and `src\ScratchpadLite.App\ScratchpadLite.App.csproj:45`.

One caveat worth recording: the include is a glob, `<Compile Include="..\Shared\*.cs" />`. Any file dropped into `tests/Shared` is compiled into both projects automatically, including one intended only for the App side. The failure mode is a build error in Core.Tests rather than anything subtle, so this is a note, not a defect.

---

## Untested surfaces

Largest first. "Untested" means no test file references the type, and I could find no indirect path through a type that is tested. Where a type is reached indirectly I have said so rather than listing it.

1. **`src\ScratchpadLite.Core\Fonts\Type1\CharStringConverter.cs` — 597 lines.** No test names it. Reachable only through `Type1Converter`, every test of which steps aside without a `.pfb` fixture (F2). This is where the proven `seac` stack overflow lives.
2. **`src\ScratchpadLite.Core\Fonts\Type1\CffWriter.cs` — 506 lines.** Same gating; no direct test. Produces the CFF table of every converted Type 1 font.
3. **`src\ScratchpadLite.App\UI\MainWindow.Files.cs` — 777 lines.** The entire open/save/save-as/warn-on-lossy-format path. `MainWindowTests` loads and renders the window; `TabTests.InMainWindow` drives `NewTab` and `Find` through command bindings. Nothing opens or saves a file through the window. The save-warning decision (`FormatRegistry.WhatWouldBeLost`) is tested in isolation at `FormatTests.cs:111` and `MarkdownTests.cs:382`; the dialog that shows it (`SaveWarning.xaml.cs`, 68 lines) is untested.
4. **`src\ScratchpadLite.App\UI\MainWindow.Session.cs` — 644 lines.** Session save and restore. `SessionFiles.cs` (70 lines) is named by no test. Every window test passes `MeasureStartup: true` specifically to stop session restore running (`MainWindowTests.cs:30-38`), so the restore path is never exercised.
5. **`src\ScratchpadLite.Core\Fonts\SfntTables.cs` — 588 lines.** No test names it. Reached indirectly by `Sfnt.ReadTables` in the WOFF round trip, but its own table-building and checksum logic is not directly asserted.
6. **`src\ScratchpadLite.App\UI\MainWindow.Tools.cs` — 517 lines.** Font report, font folder preparation UI, Preferences application. `FontReport.xaml.cs` (207 lines) untested.
7. **`src\ScratchpadLite.Core\Fonts\Type1\Type2Writer.cs` — 185 lines.** No reference; same gate as (1) and (2).
8. **`src\ScratchpadLite.Core\Fonts\Woff2Reader.cs` — 158 lines.** No test names it; reached only through `Woff2Decoder`, whose fixture-driven tests step aside (F11).
9. **`src\ScratchpadLite.App\UI\Dialogs\ImageProperties.xaml.cs` — 148 lines.** The *command* behind it is tested (`ImageAndLinkTests.cs:161`); the dialog, including its `CurrentCulture` number parsing at `:102-132`, is not.
10. **`src\ScratchpadLite.App\UI\MainWindow.Embedding.cs` — 137 lines.** The glue between `FontEmbedding` (well tested) and the window (not).
11. **`src\ScratchpadLite.App\Editor\PasteFilter.cs` — 111 lines.** Nothing tests paste at all, including `Commands.PastePlainText`, whose *gesture* is asserted at `CommandsTests.cs:49` and whose *behaviour* is not. Paste is a primary route for untrusted content into the document.
12. **`src\ScratchpadLite.Core\Platform\Log.cs` — 101 lines.** Untested; several production paths swallow exceptions into `Log.Warn`, so a broken logger silences diagnostics.
13. **`src\ScratchpadLite.Core\Formats\PageFacts.cs` — 92 lines.** No reference.
14. **`src\ScratchpadLite.App\UI\Dialogs\InsertTable.xaml.cs` — 83 lines.** `TableCommands.Insert` is well tested; the dialog that supplies row/column counts, including its clamping at `:51-64`, is not.
15. **`src\ScratchpadLite.Core\Platform\CommandLine.cs` — 74 lines.** `CommandLineOptions.Parse` is tested (`PlatformTests.cs:210-257`); this separate file is not referenced.
16. **`src\ScratchpadLite.App\Services\SessionFiles.cs` — 70 lines.** No reference.
17. **`src\ScratchpadLite.App\UI\Dialogs\SaveWarning.xaml.cs` — 68 lines** and **`UnsavedChanges.xaml.cs` — 55 lines.** Both untested. `TabTests.InMainWindow` (`:489-498`) explicitly marks documents clean to *avoid* the unsaved-changes dialog, because an earlier version of the test hung on it — so the dialog is known to be reachable and is deliberately not exercised.
18. **`src\ScratchpadLite.App\Editor\FormatState.cs` — 57 lines**; **`ColorPicker`, `SizePicker`, `StylePicker`, `StatusBar`, `DarkTitleBar`.** All untested; the pickers are loaded as part of `MainWindowTests.TheWindowRendersAndCloses`, so a parse failure would be caught, but no behaviour is asserted.

**Cross-cutting gaps**, not attributable to one file:

- **Cancellation.** Every `IFormatHandler.Read`/`Write` takes a `CancellationToken`. Every call site in every test passes `CancellationToken.None`. No test ever cancels anything. The `ct` checks inside `TxtFormat.Flatten` (`:162`) and the font preparer are never exercised.
- **Nesting and size**, in any format — see F9.
- **The `.docx` reader against a file Word wrote** — see F10.
- **Concurrency.** `FontRegistry` is static with background preparation (`FontRegistryTests.cs:121-141` polls it for up to ten seconds); nothing tests two documents loading fonts at once.

---

## Checked and clean

It would be dishonest to report the above without saying what this suite does better than most I inspect.

- **`FontObfuscationTests.cs` is exemplary and should be the model for the rest of the project.** It holds `DocxFontEmbedder.Obfuscate` byte-for-byte against `System.Windows.Xps.Packaging.XpsFont.ObfuscateFontData` — Microsoft's own implementation of the same ECMA-376 obfuscation, shipping in ReachFramework — across four GUIDs including all-zeros and all-FFs (`:45-60`), and checks the reverse direction too (`:81-91`). The XML comment explains that the specification sentence admits three readings and that the question was settled by measurement rather than by reading harder. `:62-79` then documents, as a test, the one place the two implementations *deliberately* differ and why. This is a genuine external oracle, and `DocxEmbeddingTests.cs:142-155` pins the same answer on the Core side so a change breaks in both places. It is the best piece of testing in the repository.

- **The DOCX writer is validated against a real schema validator.** `DocxTests.Validate` (`:62-74`) runs `OpenXmlValidator` over every file every test writes and fails on any error — not just in the tests named after validation. `DocxEmbeddingTests` does the same. The XML comment at `:14-29` states precisely why: a file can round-trip perfectly through this app and still be one Word refuses to open.

- **The ODT structural checks are written against the spec, not against the writer.** `OdtTests.cs:20-24` spells out the namespace URIs by hand rather than importing `OdtXml`, with the reasoning that a test using the writer's own constants cannot catch a wrong namespace. `TheMimetypeIsAtTheOffsetTheSpecPromises` (`:470`) reads byte 38 of the raw file. `EveryStyleAParagraphOrRunNamesExists` (`:502`) and `NoPartDeclaresTheSameStyleTwice` (`:562`) catch the two commonest causes of a LibreOffice repair prompt. `CheckTheZipRules` runs on every file any test in the class writes, not only the ones named after it.

- **Tests that refuse to prove things the easy way.** `PrintingTests.APaginatedDocumentComesOutInOneColumn` (`:127`) does not read `ColumnWidth` back — it lays the page out, walks the visual tree for `GlyphRunDrawing` baseline origins, and asserts none landed past the midpoint; and `:157` is the control test proving WPF really does column-break when asked, without which the first proves nothing. `FormattingMarksTests` renders to a `RenderTargetBitmap` and counts marks from a real paint (`:530-542`). `VariableFontTests` compares pixels because advance widths give the wrong answer (`:22-26`). `ConvertedFontTests` asks `GlyphTypeface` for actual outline bounds rather than trusting a glyph count (`:194-204`). These are the right instincts, consistently applied.

- **`AppHost.cs` is an unusually honest piece of test infrastructure.** Its comments record four separate hard-won facts: that a detached `RichTextBox` silently keeps no undo history, that `Selection.Select` does nothing on one, that `Visibility.Hidden` prevents focus so the window must be positioned off-screen instead, and that `UpdateLayout` is not enough because `Loaded` comes from the dispatcher queue. Every one of those is a trap that produces a *passing* test proving nothing, and the project found and documented all four.

- **`RecoveryTests.AFolderLockedByAProcessThatIsKilledBecomesAbandoned`** (`:167-217`) spawns a real PowerShell process holding a real `FileShare.None` handle, synchronises on `"ready"` on stdout rather than sleeping, kills it, and asserts the state change on both sides. That is a genuine integration test of an OS mechanism, done properly.

- **`EotDecoderTests.cs` is 8-for-8 on hostile input** and is explicitly designed to need no fixture, so it runs on a clean clone — "which is where a font that reads past the end of a buffer would otherwise go unnoticed" (`:536-538`). That is exactly the right reasoning; it simply has not been applied to the Type 1 and WOFF2 decoders, which need it more.

- **`IrHelpers.cs` fixed a real problem properly.** Seven copies of `MinimalPng` that disagreed about what the image was became one, with the actual decoded value (1×1 Bgr24, `00 00 FF`) checked rather than inherited (`:63-73`).

- **The test-naming convention is excellent** — `ARunThatIsDeliberatelyNotBoldInsideABoldStyleStaysNotBold`, `AFamilyThatGetsOneFaceThroughIsNotAlsoReportedAsLeftBehind`, `ADamagedFileDoesNotHideAGoodOneBesideIt`. These read as specifications. That is also why the handful of names that over-claim (F3, F5, F6, F12) are worth flagging: in a suite where names are this reliable, a reader will believe them.

---

## Not verified

- **Whether the suite is actually green.** I did not run `dotnet test`. Everything here is read from source. F7 in particular predicts failures on a non-invariant-decimal machine that I have not observed.
- **The exact 987 figure and the 456/531 split.** My counts are of test *methods* (712) plus `[InlineData]`/`[MemberData]` cases; `[MemberData]` arity depends on fixtures present at run time, so the case total is machine-dependent by construction. Running `dotnet test --list-tests` on a clean clone and on a fixture-populated machine would settle both numbers and the "twelve step aside" claim at once.
- **Whether the gated Type 1 / WOFF2 / EOT tests pass when fixtures *are* present.** F2 and F11 say they do not run on CI; they may well be thorough on the author's machine. That is the distinction between "untested" and "untested where it matters", and only a run on a populated machine distinguishes them.
- **Whether `OdtReader`'s `Limits.CheckZip` call is reached before the expensive parsing.** I read the call site (`OdtReader.cs:41`) but did not trace the whole read path; a test of the kind F1 recommends would settle it.
- **The three proven defects.** I did not re-execute them. I confirmed the code they live in (`CharStringConverter.cs:91,485-530`; `TxtFormat.cs:162,214,227`) and confirmed the corresponding test gaps, which is what this audit was asked for.
- **`MainWindow.Files.cs` and `MainWindow.Session.cs` coverage.** I established that no test names them and that every window test suppresses their startup work via `MeasureStartup: true`. I did not trace whether some narrower helper inside them is reached from a tested path; a coverage run (`dotnet test --collect:"XPlat Code Coverage"`) would turn my file-level inference into line-level fact, and would also settle the `DocxReader`/`OdtReader`/`MarkdownReader` indirect-coverage question in F10 and the untested-surfaces list generally. That is the single highest-value next step and costs one command.
