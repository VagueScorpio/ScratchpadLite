# Independent Inspector — Batch: every dialog and every custom control

Scope: `src/ScratchpadLite.App/UI/Dialogs/` and `src/ScratchpadLite.App/UI/Controls/` — 34 files, 4,108 lines, all read line by line including the XAML. Every "dead code" claim below was grepped across the whole repository including all `.xaml` files; nothing was changed on disk.

## Files read

| File | Lines | Status |
|---|---|---|
| `src/ScratchpadLite.App/UI/Dialogs/About.xaml` | 43 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/About.xaml.cs` | 88 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/FindReplaceBar.xaml` | 133 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/FindReplaceBar.xaml.cs` | 172 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/FontReport.xaml` | 97 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/FontReport.xaml.cs` | 207 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/ImageProperties.xaml` | 102 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/ImageProperties.xaml.cs` | 148 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/InsertLink.xaml` | 58 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/InsertLink.xaml.cs` | 119 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/InsertTable.xaml` | 75 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/InsertTable.xaml.cs` | 83 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/PageSetupDialog.xaml` | 105 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/PageSetupDialog.xaml.cs` | 138 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/ParagraphDialog.xaml` | 133 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/ParagraphDialog.xaml.cs` | 255 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/Preferences.xaml` | 222 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/Preferences.xaml.cs` | 306 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/RecoveryDialog.xaml` | 69 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/RecoveryDialog.xaml.cs` | 167 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/SaveWarning.xaml` | 55 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/SaveWarning.xaml.cs` | 68 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/SpecialChars.xaml` | 94 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/SpecialChars.xaml.cs` | 183 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/UnsavedChanges.xaml` | 54 | FULLY READ |
| `src/ScratchpadLite.App/UI/Dialogs/UnsavedChanges.xaml.cs` | 55 | FULLY READ |
| `src/ScratchpadLite.App/UI/Controls/ColorPicker.xaml` | 122 | FULLY READ |
| `src/ScratchpadLite.App/UI/Controls/ColorPicker.xaml.cs` | 187 | FULLY READ |
| `src/ScratchpadLite.App/UI/Controls/FontPicker.xaml` | 90 | FULLY READ |
| `src/ScratchpadLite.App/UI/Controls/FontPicker.xaml.cs` | 264 | FULLY READ |
| `src/ScratchpadLite.App/UI/Controls/SizePicker.xaml` | 16 | FULLY READ |
| `src/ScratchpadLite.App/UI/Controls/SizePicker.xaml.cs` | 92 | FULLY READ |
| `src/ScratchpadLite.App/UI/Controls/StylePicker.xaml` | 24 | FULLY READ |
| `src/ScratchpadLite.App/UI/Controls/StylePicker.xaml.cs` | 84 | FULLY READ |

There is no `KeyboardShortcuts` dialog in this folder. `Commands.KeyboardShortcuts` is served by a `MessageBox` built inline at `MainWindow.xaml.cs:1280`. Supporting files read to check claims: `Services/Printing.cs`, `Core/Formats/PageFacts.cs`, `Core/Platform/Settings.cs`, `Core/Formats/TxtFormat.cs`, `Core/Formats/Limits.cs`, `Editor/CharacterPalette.cs`, `Editor/FormatCommands.cs`, `Editor/TableCommands.cs`, `Services/RecentFiles.cs`, `Services/FileOps.cs`, `UI/Toolbars.xaml.cs`, `UI/MainWindow.xaml.cs`, `UI/MainWindow.Session.cs`, `UI/MainWindow.Files.cs`, `UI/MainWindow.Tools.cs`, `tests/.../PhaseNineTests.cs`.

## Findings

### 1. `Settings.TxtWriteBom` is shown, saved, and read by nothing
**Severity** High · **Confidence** Confirmed · **Category** D
**Location** `UI/Dialogs/Preferences.xaml:206-209` (the check box), `Preferences.xaml.cs:126`, `Preferences.xaml.cs:227`; `Core/Platform/Settings.cs:97`; the consumer that should exist is `Core/Formats/TxtFormat.cs:131-136`.
**What is wrong** The Files tab offers "Write a byte-order mark in .txt files" with a tooltip explaining when to use it. `TxtFormat.Write` decides the BOM from the document's own metadata instead: `withBom = doc.Meta[EncodingKey] == "utf-8-bom"`. The setting is never consulted anywhere.
**How it fails** Ticking the box changes nothing. A new untitled document saved as `.txt` is always written without a BOM; a file that was *read* with a BOM is always written with one, whether the box is ticked or not. The user who ticked it believes the opposite.
**Evidence** Repo-wide grep for `TxtWriteBom` returns exactly four hits: the property declaration, the two Preferences lines, and one test (`tests/ScratchpadLite.App.Tests/PhaseEightDialogTests.cs:54`) that only checks the dialog round-trips its own value. No file in the save path mentions it.
**Recommended fix** Either pass the setting into `TxtFormat.Write` through `WriteOptions` as the default for a document with no stored encoding (keeping the round-trip rule for files that had a BOM), or delete the check box. Do not leave it visible.
**Fix risk** Low for deletion; low-medium for wiring it, since `WriteOptions` already exists as the channel.

### 2. `Settings.MaxOpenFileBytes` is shown, saved, and read by nothing
**Severity** High · **Confidence** Confirmed · **Category** D
**Location** `UI/Dialogs/Preferences.xaml:211-216`, `Preferences.xaml.cs:128`, `Preferences.xaml.cs:178`, `Preferences.xaml.cs:228`; `Core/Platform/Settings.cs:98`; the real limit is `Core/Formats/Limits.cs:17` and `:35`, applied at `Services/DocumentIo.cs:86`.
**What is wrong** "Refuse to open files over __ MB" is clamped to 1-2048 and saved. The open path calls `Limits.CheckFileSize(path)` with no argument, so it always uses the compile-time `Limits.MaxFileBytes = 200 MB`.
**How it fails** Setting the limit to 5 MB does not stop a 190 MB file from being loaded; setting it to 2048 MB does not allow a 300 MB one. The two numbers agree only because the default happens to be 200 MB in both places — which is exactly the kind of coincidence that hides the bug.
**Evidence** `CheckFileSize` has three other call sites, all of which pass a limit explicitly (`FontPreparer.cs:204`, `ZipFontSource.cs:79`, `MarkdownReader.cs:377`); the document open path at `DocumentIo.cs:86` is the only one that relies on the default, and it is the only one the setting was meant for.
**Recommended fix** `Limits.CheckFileSize(path, settings.MaxOpenFileBytes)` at `DocumentIo.cs:86`, or remove the control.
**Fix risk** Low. One argument. Keep a floor so a 0 cannot lock the user out.

### 3. `Settings.RecentFilesCount` is shown, saved, and read by nothing — the sibling pattern continues
**Severity** Medium · **Confidence** Confirmed · **Category** D
**Location** `UI/Dialogs/Preferences.xaml:194-198`, `Preferences.xaml.cs:124`, `:177`, `:225`; `Core/Platform/Settings.cs:96`; the hard-coded consumer is `UI/MainWindow.Files.cs:729` — `var recent = RecentFiles.Load(10);`.
**What is wrong** "Remember __ recent files" is validated to 0-40 and saved; the menu builder passes the literal `10` to a method that exists specifically to take that number (`Services/RecentFiles.cs:23`, `Load(int max)`).
**How it fails** The recent list is always ten entries. Setting it to 40 shows ten; setting it to 0 still shows ten. The dialog's upper bound of 40 is also unreachable in principle: `RecentFiles.Keep = 20` (`RecentFiles.cs:21`) means only twenty are ever stored.
**Evidence** Grep for `RecentFilesCount` outside `Settings.cs` and `Preferences.xaml.cs`: zero hits.
**Recommended fix** Pass `_settings.RecentFilesCount` at `MainWindow.Files.cs:729` and lower the dialog's maximum to `RecentFiles.Keep`, or raise `Keep`. One of the two numbers must move.
**Fix risk** Low.

### 4. `Settings.SuppressSaveWarning` is never written or read; "Don't warn me again" lasts only until exit
**Severity** Medium · **Confidence** Confirmed · **Category** D
**Location** `UI/Dialogs/SaveWarning.xaml:31-33` (the check box), `SaveWarning.xaml.cs:30` (`Silence`); `Core/Platform/Settings.cs:114-116`; the actual store is `Services/DocumentSession.cs:137` (`static HashSet<string> SilencedWarnings`) used at `MainWindow.Files.cs:533` and `:552`.
**What is wrong** The settings record carries a documented per-format dictionary for exactly this ("Per-format 'don't warn me again' flags for lossy saves (Section 7.1)"). Nothing reads or writes it. The answer goes into a process-lifetime static set instead.
**How it fails** The check box says "Don't warn me again for this format" with no time limit. It is forgotten when the app closes, so the user is warned again next session having been told they would not be. The dead dictionary in `Settings` also serialises an empty object into `settings.json` for ever.
**Evidence** Repo-wide grep for `SuppressSaveWarning`: one hit, the declaration.
**Recommended fix** Decide one way: persist through `Settings.SuppressSaveWarning`, or delete the dictionary and reword the check box to "for the rest of this session".
**Fix risk** Low.

### 5. Page Setup silently rewrites a Tabloid document to Letter
**Severity** Medium-High · **Confidence** Confirmed · **Category** B, A
**Location** `UI/Dialogs/PageSetupDialog.xaml.cs:53-57` (the fallback) and `:98` (the write-back); caller `UI/MainWindow.Session.cs:461-480`; the five-paper reader is `Core/Formats/PageFacts.cs:30-50`; `DocxWriter.cs:702,711` can write Tabloid.
**What is wrong** `Show` does `FindIndex(...)` over the four names in `Printing.Papers` and falls back to `PaperBox.SelectedIndex = 0` — Letter — when the document's paper is not in the list. `Commit` then reads the box back: `PaperBox.SelectedItem as string ?? "Letter"`. There is no "keep what the document says" state, and nothing tells the user a substitution happened.
**How it fails** Open a genuinely Tabloid `.docx` (the reader identifies it correctly), open Page Setup to change a margin, press OK. The paper silently becomes Letter, `Session.Page` is replaced, the document is marked edited, and the Tabloid size — which the DOCX writer was perfectly capable of preserving — is gone from the file on the next save. The status line then says "Page set to Letter", which is the only hint, and it reads as confirmation rather than as a loss.
**Evidence** `Printing.Papers` (`Services/Printing.cs:276-282`) holds Letter, Legal, A4, A5 only; `PageFacts.PaperFor` holds those four plus Tabloid and its own remark at `PageFacts.cs:24-28` acknowledges the mismatch for *printing* but not for this write-back path.
**Recommended fix** When the document's paper is not in the list, add it to `PaperBox` as a fifth item for this one dialog instance (it can carry a "not supported for printing" note), so OK cannot destroy it. Cheapest alternative: if `index < 0`, leave `Result.Paper` as the incoming value in `Commit` instead of reading the combo box.
**Fix risk** Low. Entirely inside the dialog.

### 6. The 4-inch margin cap is never checked against the paper, so A5 can be given margins wider than the page
**Severity** Medium · **Confidence** Confirmed (the validation gap) / Suspected (the print-time symptom) · **Category** B
**Location** `UI/Dialogs/PageSetupDialog.xaml.cs:25` (`MaxMarginInches = 4`, commented "The widest margin that still leaves a page to type on"), `:108-131` (`TryRead`, per-edge only), `:97-103` (`Commit`); consumed at `Services/Printing.cs:191-195`.
**What is wrong** Each edge is validated on its own against 4 inches. Nothing checks left+right against the paper width or top+bottom against its height, and nothing re-validates when the paper changes.
**How it fails** A5 is 419.5 × 595.3 pt (`Printing.cs:281`), i.e. 5.83 × 8.27 inches. Left = right = 4 inches is accepted, giving 576 pt of horizontal padding on a 419.5 pt page — 156.5 pt of overflow and a negative content width handed to `FlowDocument.PagePadding` at `Printing.cs:191`. Landscape A5 does the same vertically. A4 survives by 19.3 pt (0.27 in). The comment on line 25 is therefore false for A5, which is the finding: the constant was chosen for Letter and never re-examined.
**Evidence** The arithmetic above, from `Printing.Papers` and `MaxMarginInches`. I could not run WPF to see whether the paginator throws, clamps to zero or loops; what is certain is that nothing in this dialog prevents it.
**Recommended fix** Validate against the selected paper: require `left + right <= width - 1 inch` and `top + bottom <= height - 1 inch`, using `Printing.WidthOf`/`HeightOf` with the orientation applied, and re-run the check when the paper or orientation changes.
**Fix risk** Low-medium. It will reject some setups that are accepted today, which is the point; keep the message specific ("A5 is only 5.8 inches wide").

### 7. `SizePicker`: Escape blanks the size box instead of restoring it, and the comment claims the opposite
**Severity** Medium · **Confidence** Confirmed · **Category** B, N
**Location** `UI/Controls/SizePicker.xaml.cs:59-65`. Compare the correct version at `UI/Controls/FontPicker.xaml.cs:171-175`.
**What is wrong** The comment says "Escape puts the box back to the real size rather than leaving a half-typed number sitting there". The code is `Box.Text = string.Empty;`. `SizePicker` keeps no `_shown` field to put back, unlike `FontPicker`, which stores it at `FontPicker.xaml.cs:61` and calls `Show(_shown)`.
**How it fails** Type `1` into the size box, press Escape: the box goes blank. Blank is the documented signal that the selection spans several sizes (`SizePicker.xaml:6-7`), so the control now lies about the document. It stays blank until the next `UpdateFrom` — and `OnLostFocus` → `CommitTypedValue` returns early on whitespace, so tabbing away does not restore it either.
**Evidence** The two controls side by side; `SizePicker` has no field equivalent to `_shown`.
**Recommended fix** Add `private double? _shown;`, set it in `Show`, and make Escape call `Show(_shown)`.
**Fix risk** Low.

### 8. `FontPicker`'s type-to-filter is never cleared, so the next dropdown opens filtered
**Severity** Medium · **Confidence** Likely · **Category** K
**Location** `UI/Controls/FontPicker.xaml.cs:189-207` (`Filter` sets `view.Filter`), `:153` (`OnDropDownOpened` only calls `EnsureLoaded`), `:56-77` (`Show` does not touch the view), `:84-93` (`Refresh`, the only path that builds a fresh unfiltered view).
**What is wrong** `Filter` installs a predicate on the shared `ICollectionView`. Nothing removes it when the dropdown closes, when a font is chosen, or when `Show` repaints the box. The predicate is only replaced on the next keystroke *while the dropdown is open*, and only cleared when the typed text is empty at that moment.
**How it fails** Open the font dropdown, type `ari`, pick Arial. Later click the dropdown arrow without typing: the list still contains only families matching "ari", including the group headers for empty groups. The user sees a font list that has lost almost every font, with no indication why.
**Evidence** Code reading; `view.Filter` is assigned at one place and never set back to `null` outside that same assignment's own `text.Length == 0` branch. Marked Likely rather than Confirmed only because I could not drive the control.
**Recommended fix** Clear the filter in `DropDownClosed` (or at the top of `OnDropDownOpened`): `if (Box.ItemsSource is ICollectionView v) v.Filter = null;`.
**Fix risk** Low.

### 9. `RecoveryDialog`: "Restore" with nothing ticked closes the dialog and does nothing, silently
**Severity** Medium · **Confidence** Confirmed · **Category** K
**Location** `UI/Dialogs/RecoveryDialog.xaml.cs:112` (`DialogResult = ChooseRestore()`), `:123-141` (returns false and sets `Result = Later`), caller `UI/MainWindow.Session.cs:222-258`.
**What is wrong** `ChooseRestore` treats "nothing ticked" as `Later` and returns false; `OnRestore` assigns that false to `DialogResult`, which closes the window. The comment explains the *decision* ("a request to restore, not a request to lose everything") but not the *behaviour*: the dialog vanishes with no message.
**How it fails** A user who unticks the rows to look at them, then presses the default button, loses the dialog. The recovery files survive (good) but nothing on screen says so, and the dialog is only offered again on the next launch — so the work looks gone. This is the one dialog in the app where a silent no-op is most expensive.
**Evidence** `OnRestore` has no branch for the false return; `MainWindow.Session.cs` only acts on `Answer.Restore` and `Answer.Discard`, so a `Later` produces no status message either.
**Recommended fix** Do not close on an empty selection: show "Tick the documents to restore." in the dialog and return without setting `DialogResult`. Alternatively disable Restore while no row is ticked (the rows' `Checked`/`Unchecked` events are free — `RestoreButton.IsEnabled` is already managed at `:71`).
**Fix risk** Low.

### 10. `ParagraphDialog`'s line-spacing combo mixes `ComboBoxItem` objects with `IsEditable="True"`
**Severity** Medium · **Confidence** Suspected · **Category** K, A
**Location** `UI/Dialogs/ParagraphDialog.xaml:101-109` (five `ComboBoxItem` children, `IsEditable="True"`), read back as a string at `ParagraphDialog.xaml.cs:203` and `:210`.
**What is wrong** An editable `ComboBox` derives its text from the selected *item* via `TextSearch`. With `ComboBoxItem` objects rather than plain strings, that text is the item's `ToString()` — `ContentControl.ToString()` returns `"System.Windows.Controls.ComboBoxItem: Automatic"`. Every other editable combo in this batch uses plain strings (`Preferences.xaml.cs:40`, `:145`; `SizePicker.xaml.cs:20`), which is why they are safe.
**How it fails** If the behaviour is as I believe, picking "Automatic" or "1.5" from the dropdown with the mouse puts a type name in the edit box, `TryLineSpacing` fails to parse it, and OK refuses with "Give the line spacing as a multiple such as 1.5" — for a value the user selected from the dialog's own list. Typing the value works, which is why this can survive testing.
**Evidence** The existing test (`tests/ScratchpadLite.App.Tests/PhaseNineTests.cs:258-285`) sets `box.Text` programmatically and so never exercises the selection path. I could not run WPF here, hence Suspected.
**Recommended fix** Replace the five `ComboBoxItem` children with plain strings (`<sys:String>` entries or an `ItemsSource`), which is what the other three combos already do. Then add a test that sets `box.SelectedIndex = 0` and commits.
**Fix risk** Low. Settle it first: open Format ▸ Paragraph, pick Automatic with the mouse, press OK.

### 11. "Don't warn me again for this format" is honoured even when the user presses Cancel
**Severity** Low-Medium · **Confidence** Confirmed · **Category** B
**Location** `UI/Dialogs/SaveWarning.xaml.cs:30` (`Silence`), `:63-67` (`OnCancel`); caller `UI/MainWindow.Files.cs:548-553`.
**What is wrong** The caller reads `dialog.Silence` unconditionally, before looking at `dialog.Result`. `Silence` is just the check box state, so it is true after a Cancel as well.
**How it fails** Tick the box, think again, press Cancel. The save is abandoned but the warning is suppressed for the rest of the session, so the *next* save to that format loses content with no warning at all. That inverts the dialog's own stated purpose.
**Evidence** `MainWindow.Files.cs:550` sits above the `switch` on `dialog.Result` at `:555`.
**Recommended fix** Move the `Silence` read inside the non-cancel branches, or have `SaveWarning.Silence` return false unless `Result != Answer.Cancel`.
**Fix risk** Very low.

### 12. `ColorPicker` keeps its recent colours in a `static` list, shared by three pickers and refreshed in only one
**Severity** Low-Medium · **Confidence** Confirmed (sharing) / Likely (the stale view) · **Category** F, K
**Location** `UI/Controls/ColorPicker.xaml.cs:18` (`private static readonly List<Swatch> RecentColors`), `:24` (bound per instance), `:127-140` (`RememberRecent` re-binds only `this`). Three live instances: `UI/Toolbars.xaml:60` (text colour), `:61` (highlight), and `UI/MainWindow.xaml.cs:973` (cell shading).
**What is wrong** One process-wide list behind three independent controls, exposed to WPF as a plain `List<Swatch>` with no change notification. The instance that made the choice fixes its own view by null-and-rebind; the other two are never told.
**How it fails** Two symptoms. (a) A highlight colour appears in the text-colour picker's "Recent" row and vice versa — they are not the same kind of colour and the row is misleading. (b) After choosing a colour in the toolbar, the cell-shading picker (and the other toolbar picker) still show the previous contents of the list, because an `ItemsControl` over a plain `List` does not observe mutation. The recents are also never persisted, unlike the Special Character dialog's, which do go into settings.
**Evidence** `static` on line 18; the comment on line 137 ("needs telling") shows the author knew the list does not notify, and only told one instance.
**Recommended fix** Make it an `ObservableCollection<Swatch>` so all bound instances update, and give text colour and highlight separate lists (an instance field, or a keyed static keyed on the picker's role).
**Fix risk** Low.

### 13. `ColorPicker.CurrentSwatch` is dead in the toolbar: nothing ever reads the colour at the caret
**Severity** Low · **Confidence** Confirmed · **Category** D
**Location** `UI/Controls/ColorPicker.xaml:20-26` (the 12×12 `CurrentSwatch`), `ColorPicker.xaml.cs:47-60` (`ShowCurrent`, documented "Shows the colour currently in force under the button"). The only caller is `UI/MainWindow.xaml.cs:980`, for cell shading.
**What is wrong** `Toolbars.UpdateFrom` (`UI/Toolbars.xaml.cs:84-134`) refreshes every other indicator — bold, italic, underline, alignment, font, size, style — and never calls `TextColorBox.ShowCurrent` or `HighlightBox.ShowCurrent`. It could not: `FormatState` (`Editor/FormatState.cs:20-40`) carries no colour at all.
**How it fails** The swatch beside the two toolbar colour glyphs is an empty bordered box for the lifetime of the app. It looks like a broken indicator rather than a decoration, and the user gets no read-back of the text colour or highlight at the caret.
**Evidence** Grep for `ShowCurrent`: declaration plus one call site, the cell-shading window.
**Recommended fix** Either add `Foreground`/`Highlight` to `FormatState` and call `ShowCurrent` from `UpdateFrom`, or remove `CurrentSwatch` from the two toolbar instances. Leaving an indicator that never indicates is the one option to reject.
**Fix risk** Low either way.

### 14. The whole `About` window is dead code; Help ▸ About is a `MessageBox` that the window's own comment argues against
**Severity** Medium · **Confidence** Confirmed · **Category** D
**Location** `UI/Dialogs/About.xaml` (43 lines) and `UI/Dialogs/About.xaml.cs` (88 lines), including `Add`, `OnOpenDataFolder` and the `Version` property. What actually runs is `UI/MainWindow.xaml.cs:1296-1318`, bound at `:541`.
**What is wrong** Nothing in the repository constructs `Dialogs.About`. The command handler builds the same five facts into a `MessageBox` string. The dead window's header comment (`About.xaml:13-15`) explains that it exists *because* a `MessageBox` cannot have selectable paths — so the feature it was written to provide is the feature that is missing, and the "Open Data Folder" button does not exist for the user.
**How it fails** No runtime failure; it ships as unreachable BAML plus code in a product whose first rule is size and startup discipline, and the two copies of the About facts can now drift (the window shows `AppPaths.NonPortableNotice` and `ProgramDir`, the live `MessageBox` shows neither).
**Evidence** Repo-wide grep for `Dialogs.About`, `new About`, `About.Version` across `.cs`, `.xaml`, `.props`, `.ps1`: only the declarations and the unrelated `MainWindow` method.
**Recommended fix** Wire the window up (`new Dialogs.About { Owner = this }.ShowDialog()` at `:1296`, deleting the inline string) or delete both files. The first is the behaviour the comment promised.
**Fix risk** Low. If wired up, the `Add` loop and `OnOpenDataFolder` have never been executed, so give them one manual pass.

### 15. `ImageProperties`: the aspect lock jams the dialog shut on a zero-sized picture
**Severity** Low · **Confidence** Likely · **Category** A, B
**Location** `UI/Dialogs/ImageProperties.xaml.cs:56` (`_ratio = widthPt > 0 ? heightPt / widthPt : 1`), `:95-110` (`OnWidthChanged`), `:112-128` (`OnHeightChanged`), `:130-144` (`TryRead` rejects anything below 1); caller `UI/MainWindow.xaml.cs:1013-1018`, which falls back to `image.ActualWidth`/`ActualHeight` when `Width`/`Height` are `NaN`.
**What is wrong** If the caller supplies `heightPt == 0` with `widthPt > 0`, `_ratio` becomes 0. With "Keep the picture's shape" ticked (default), typing in Width writes `width * 0` → "0" into Height, and `TryRead` then rejects 0 with "Give a size in points between 1 and 20000". `OnHeightChanged` refuses to help because of its own `_ratio <= 0` guard.
**How it fails** The dialog cannot be accepted at all until the user notices they must untick the lock or press "Original Size". A zero arrives whenever `ActualHeight` is 0 — an image not yet laid out, or a failed decode.
**Evidence** The arithmetic above; `TryRead`'s range is `>= 1`, and `_ratio` is only recomputed in `Describe` and `OnOriginalSize`.
**Recommended fix** Treat a non-positive ratio as 1 in `Describe` (`_ratio = widthPt > 0 && heightPt > 0 ? heightPt / widthPt : 1`), and have `OnWidthChanged` skip when `_ratio <= 0`, mirroring `OnHeightChanged`.
**Fix risk** Very low.

### 16. Four of the five validating dialogs never hide the red error message again
**Severity** Low · **Confidence** Confirmed · **Category** K
**Location** `UI/Dialogs/ImageProperties.xaml.cs:138-139`, `UI/Dialogs/InsertLink.xaml.cs:58-59`, `UI/Dialogs/InsertTable.xaml.cs:75-79`, `UI/Dialogs/PageSetupDialog.xaml.cs:133-137`, `UI/Dialogs/Preferences.xaml.cs:301-305`. Only `ParagraphDialog.Commit` resets it, at `ParagraphDialog.xaml.cs:116`.
**What is wrong** `Problem.Visibility` is set to `Visible` and never set back to `Collapsed` on a later successful read. `Preferences` collapses it once in a `Loaded` handler (`Preferences.xaml.cs:43`), which is before any error can exist.
**How it fails** Mild but real: after a complaint about the top margin, fixing it and hitting a second complaint replaces the text, but a `Problem` that has been answered keeps showing a stale red sentence. In the resizable `Preferences` window the message also stays while the user moves to a different tab, where it makes no sense. (In `SizeToContent="Height"` dialogs it additionally grows the window and never shrinks it back.)
**Evidence** No `Collapsed` assignment in any `Complain`/`Refuse` sibling except `ParagraphDialog`.
**Recommended fix** Collapse `Problem` at the top of every `Commit`/`OnOk`, as `ParagraphDialog` already does. Five one-line additions.
**Fix risk** None.

### 17. `InsertTable` both clamps and refuses, and the class comment says it does not
**Severity** Low · **Confidence** Confirmed · **Category** N, K
**Location** `UI/Dialogs/InsertTable.xaml.cs:12-16` (the comment: "clamped rather than merely complained about ... a limit that only scolds is a limit the user has to satisfy by guessing") against `:61-70`.
**What is wrong** The out-of-range branch complains, rewrites the box to `max`, sets `value = max` — and then returns `false`, so Insert does nothing and must be pressed again. The `value = max` assignment on line 67 is dead: every caller discards the `out` value when the method returns false (`:37-41`).
**How it fails** No data loss; the first Insert press is swallowed. The behaviour contradicts the documented design, and the dead assignment invites a future reader to believe the value was used.
**Evidence** `OnInsert` returns immediately on a false `TryRead`; nothing reads `rows`/`columns` in that path. Note also that `TableCommands.Insert` clamps again at `Editor/TableCommands.cs:49-50`, so returning `true` here would be safe.
**Recommended fix** Pick one. Either return `true` after clamping (matching the comment and `Preferences.TryReadSeconds`), or keep the refusal and correct the comment. Delete line 67 either way.
**Fix risk** Very low.

### 18. `Preferences` clamps intervals and limits with no feedback the user can see
**Severity** Low · **Confidence** Confirmed · **Category** K
**Location** `UI/Dialogs/Preferences.xaml.cs:257-277` (`TryReadSeconds`), `:279-299` (`TryReadInt`).
**What is wrong** Both methods clamp, write the clamped value back into the `TextBox`, and return `true` — whereupon `OnOk` sets `DialogResult = true` and the window closes in the same breath. The rewritten text is never on screen long enough to be read.
**How it fails** Typing 5 seconds and pressing OK saves 15 with no indication; typing 9999 MB saves 2048. The remark at `:248-256` defends clamping over refusing, which is reasonable — but it assumes the user finds out, and they cannot.
**Evidence** `OnOk` (`:151-157`) closes immediately on a true return.
**Recommended fix** When a clamp actually changed something, show it in `Problem` ("AutoSave cannot be more often than every 15 seconds — set to 15.") and return `false` once so the user sees the number they are getting; or report it in the status bar after the dialog closes.
**Fix risk** Low.

### 19. `SpecialChars` hands its live mutable list straight into the immutable `Settings` record
**Severity** Low · **Confidence** Confirmed · **Category** O, N
**Location** `UI/Dialogs/SpecialChars.xaml.cs:27` (`private readonly List<string> _recent`), `:52` (`internal IReadOnlyList<string> Recent => _recent`), `:91-106` (`InsertSelected` does `_recent.Clear(); _recent.AddRange(kept);`); caller `UI/MainWindow.xaml.cs:843` — `Apply(_settings with { RecentCharacters = dialog.Recent })`.
**What is wrong** `Recent` returns the field itself behind a read-only interface. The `Settings` record — a `sealed record` whose whole contract is immutability, and which is serialised on a debounce — now holds a reference to a list the still-open modeless dialog keeps clearing and refilling.
**How it fails** `_settings.RecentCharacters` changes without anything calling `Apply`, so what lands in `settings.json` is whatever the dialog held at write time, not what was applied. It is benign today because both are on the UI thread and the intent is the same, but it is a live alias into persisted state, and a `Clear()` immediately followed by serialisation would write an empty list.
**Evidence** The three lines above. Contrast `CharacterPalette.Remember` (`Editor/CharacterPalette.cs:126-142`), which correctly returns a fresh collection.
**Recommended fix** `internal IReadOnlyList<string> Recent => [.. _recent];`, or pass `kept` out with the `CharacterChosen` event.
**Fix risk** None.

### 20. `FontPicker.FontEntry.NameStyle` is a constant bound into the template
**Severity** Low · **Confidence** Confirmed · **Category** D
**Location** `UI/Controls/FontPicker.xaml.cs:262` (`public FontStyle NameStyle { get; } = FontStyles.Normal;`), bound at `UI/Controls/FontPicker.xaml:60`.
**What is wrong** The property is initialised to `Normal` and never set from anything. The italic treatment the class documents for a missing font is applied to the edit box instead (`FontPicker.xaml.cs:70`), not to rows.
**How it fails** A binding that can never change anything, in the one data template the design notes call out as performance-critical. A reader looking for "where does a row become italic" finds a property that promises it and a value that cannot deliver.
**Evidence** Grep for `NameStyle`: the declaration and the binding, nothing else.
**Recommended fix** Delete the property and the binding, or set it from `FontRegistry.IsAvailable(name)` if row italics were intended.
**Fix risk** None.

### 21. The ad-hoc Cell Shading window is the only dialog with no themed background
**Severity** Low · **Confidence** Confirmed · **Category** K
**Location** `UI/MainWindow.xaml.cs:982-991`.
**What is wrong** Every dialog in this batch sets `Background="{DynamicResource WindowBackground}"` and `Foreground="{DynamicResource WindowForeground}"`. The window built in code to host a `Controls.ColorPicker` sets neither, so it uses the system default.
**How it fails** In the Dark theme the Cell Shading window opens light grey with the picker's dark popup inside it. Reported here because the hosted control is in this batch and the picker was reused specifically to avoid a "second place for them to disagree".
**Evidence** The object initialiser lists `Title`, `Owner`, `Content`, `SizeToContent`, `ResizeMode`, `WindowStartupLocation`, `ShowInTaskbar` — and no brushes.
**Recommended fix** Add the two `SetResourceReference` calls, or move the window into a small XAML file like every other dialog.
**Fix risk** None.

### 22. `FontReport`: Copy to Clipboard ignores the user's sort, and the folder path is overwritten by status text
**Severity** Low · **Confidence** Confirmed · **Category** K, N
**Location** `UI/Dialogs/FontReport.xaml.cs:168` (`foreach (var row in (IEnumerable<Row>)Rows.ItemsSource)`), `:66`, `:181`, `:188`, `:202` (all four writers of `Hint.Text`); `FontReport.xaml:44-45` enables sorting and reordering.
**What is wrong** (a) The grid's columns are sortable, but sorting acts on the view while the copy iterates `ItemsSource`, so the clipboard gets the original `OrderBy(SourcePath)` order rather than what is on screen. The column order the user chose is ignored too. (b) `Hint` is the font-folder path *and* the status line; after "Copied." or an error the path is gone until the window is reopened.
**How it fails** Minor, but a user who sorts by Status to copy the failures gets an unsorted list, and the path they opened the window for disappears the moment they use a button.
**Evidence** `Apply()` assigns a `List<Row>`; `DataGrid` sorting does not replace `ItemsSource`. The hard cast on line 168 is safe only because `Apply()` runs in the constructor — a second `ItemsSource = null` anywhere would make it a `NullReferenceException`.
**Recommended fix** Iterate `Rows.Items` (the view, in display order) and give the status its own `TextBlock`.
**Fix risk** Low.

### 23. `InsertLink.WithScheme` turns a Windows drive path into an `https://` address
**Severity** Low · **Confidence** Confirmed · **Category** B
**Location** `UI/Dialogs/InsertLink.xaml.cs:113-118`.
**What is wrong** The test is `contains "://"`, or starts with `mailto:`, or starts with `\\`. `C:\Users\me\notes.docx` matches none of them, so it becomes `https://C:\Users\me\notes.docx`.
**How it fails** A local-file link silently becomes a nonsense web address. The note under the box even says "Windows may not be able to open this address", which is accurate but reads as a warning about the user's typing rather than about the dialog's rewrite. UNC paths are handled; drive paths are not.
**Evidence** The three conditions on lines 114-116.
**Recommended fix** Add a drive-letter test (`typed.Length > 2 && char.IsAsciiLetter(typed[0]) && typed[1] == ':'`) and leave such input alone, letting the existing scheme confirmation (Section 6.9) do its job.
**Fix risk** Low.

### 24. `SpecialChars` builds the character grid twice on every open, the first time for the wrong font
**Severity** Low · **Confidence** Confirmed · **Category** N
**Location** `UI/Dialogs/SpecialChars.xaml.cs:40` (`GroupBox.SelectedIndex = 0` in the constructor, which raises `OnGroupChanged` → `FillGrid` at `:108`), then `:58-71` (`Show` sets `_family` and calls `FillGrid` again).
**What is wrong** At constructor time `_family` is still the hard-coded `"Calibri"` (`:29`), so the first grid is built for Calibri and thrown away, including a `GlyphTypeface` lookup and up to ~80 button allocations.
**How it fails** No wrong output — `Show` overwrites it before the window is visible — but twice the work on a dialog whose design notes make a point of opening instantly, and the hard-coded `"Calibri"` fallback appears twice (`:29`, `:62`).
**Evidence** `FillGrid` has no guard against running before `Show`.
**Recommended fix** Set `GroupBox.SelectedIndex` in `Show`, or guard `FillGrid` with a "described yet" flag.
**Fix risk** Very low.

### 25. Two non-resizable dialogs can be taller than a small screen's work area
**Severity** Low · **Confidence** Suspected · **Category** K
**Location** `UI/Dialogs/RecoveryDialog.xaml:7-8` (`MaxHeight="560"`, `ResizeMode="NoResize"`), `UI/Dialogs/UnsavedChanges.xaml:7-8` (`MaxHeight="520"`, `ResizeMode="NoResize"`).
**What is wrong** Both grow with their list up to a fixed maximum in DIPs and cannot be resized. On a 1366×768 laptop at 150% scaling the work area is roughly 1024×500 DIP, below both maxima.
**How it fails** With enough recovered documents or enough modified tabs, the button row — docked to the bottom — can sit below the bottom of the screen, on the two dialogs where the buttons matter most (restore my work / do not lose my work). The inner `ScrollViewer` caps the *list* at 320/300 DIP, so the overflow comes from the fixed text above plus chrome; it is close rather than certain, which is why this is Suspected.
**Evidence** The attribute values; neither window consults `SystemParameters.WorkArea`.
**Recommended fix** Cap against `SystemParameters.WorkArea.Height` (minus chrome) instead of a constant, or allow resizing. Settle it by running at 1366×768 / 150% with five recovery files.
**Fix risk** Low.

### 26. Info cluster — small things, listed once, no individual fix urgency
- `UnsavedChanges.Describe` (`UnsavedChanges.xaml.cs:33-41`) appends to `Names.Items` without clearing first; harmless only because each instance is described once (`MainWindow.xaml.cs:1186`). `RecoveryDialog.Describe` does clear (`:55`).
- Three dialogs declare an `internal void Show(...)` overload beside `Window.Show()` (`PageSetupDialog.xaml.cs:47`, `Preferences.xaml.cs:59`, `ParagraphDialog.xaml.cs:60`, `SpecialChars.xaml.cs:58`). It compiles and the callers resolve correctly, and `MainWindow.xaml.cs:850-851` really does call both in sequence — but a method named `Show` that does not show the window is a trap. `Describe(...)`, as used by five other dialogs in the same folder, is the name that already exists for this.
- `InsertLink.xaml:25` names a `TextBox` control `TextBox`, shadowing the type inside the class; `InsertLink.xaml.cs:44` reads `TextBox.Text` on the field. Legal, and one line of unrelated code away from a confusing error.
- `FontReport.xaml:93` gives one button `IsDefault`, `IsCancel` *and* a `Click` handler that calls `Close()`; `SaveWarning.xaml:49-52` and `UnsavedChanges.xaml:39-42` pair `IsCancel` with a handler that sets `DialogResult` itself. Two mechanisms for one action. `UnsavedChanges` is exercised on every exit with unsaved work, so this evidently does not throw; it is still one mechanism too many.
- `Preferences.xaml.cs:128` divides with integer `long` arithmetic: a `MaxOpenFileBytes` that is not a whole number of MB is displayed and then saved rounded down. Only reachable by hand-editing `settings.json` — and, today, harmless, since nothing reads the value at all (finding 2).
- Outside this batch but found while chasing finding 2: `Core/Formats/Markdown/MarkdownReader.cs:377` size-checks a Markdown file against `Limits.MaxFontFileBytes`. A font limit on a text file is at best a coincidence; worth a look by whoever owns `Limits`.

## Settings audit

Every setting the dialogs in this batch read or write, against whether anything in the app consumes it. Consumers were found by repo-wide grep excluding `Settings.cs` and `Preferences.xaml.cs`.

| Setting | Dialog control | Consumed by | Verdict |
|---|---|---|---|
| `Theme` | `ThemeLight/Dark/Follow` | `MainWindow.Session.cs:515` → `ThemeManager.Apply` (+9 more) | Live |
| `DarkPaper` | `DarkPaperBox` | `MainWindow.Session.cs:519` → `EditorView.DarkPaper` | Live |
| `PageView` | `PageWidthButton` / `FullWidthButton` | `MainWindow.Session.cs:520`, `EditorView.xaml.cs:245` | Live |
| `ShowStatusBar` | `StatusBarBox` | `MainWindow.Session.cs:523` | Live |
| `ShowToolbarRow1` | `Toolbar1Box` | `MainWindow.Session.cs:525` → `Toolbars.ShowRow1` | Live |
| `ShowToolbarRow2` | `Toolbar2Box` | `MainWindow.Session.cs:526` | Live |
| `DefaultFontFamily` | `FontBox` | `EditorView.xaml.cs:156`, `MainWindow.xaml.cs:672,727,858` | Live |
| `DefaultFontSizePt` | `SizeBox` | `EditorView.xaml.cs:158` (new documents only) | Live |
| `DefaultParagraphStyle` | `StyleBox` | `EditorView.xaml.cs:154` (new documents only) | Live |
| `PreviewFontNamesInOwnFont` | `PreviewFontsBox` | `MainWindow.Session.cs:524`, `Toolbars.xaml.cs:66` → `FontPicker` | Live |
| `SpellCheckEnabled` | `SpellCheckBox` | `MainWindow.Tools.cs`, `SpellSupport` (6 hits) | Live |
| `SpellCheckLanguage` | `LanguageBox` | `SpellSupport` (7 hits) | Live |
| `SpellCheckMaxCharacters` | `SpellLimitBox` | `MainWindow.Tools.cs:309` → `SpellSupport.IsTooLarge` | Live |
| `RecoveryIntervalSeconds` | `RecoveryIntervalBox` | `MainWindow.Session.cs:102,542` → `Recovery.Start` | Live |
| `AutoSaveEnabled` | `AutoSaveBox` | `MainWindow.Session.cs`, `Files.cs:326` | Live |
| `AutoSaveIntervalSeconds` | `AutoSaveIntervalBox` | `MainWindow.Session.cs:106,545` → `AutoSave.Start` | Live |
| `AutoSaveOnFocusLoss` | `AutoSaveOnFocusLossBox` | `MainWindow.Session.cs:412` | Live |
| `KeepBakFile` | `KeepBakBox` | `MainWindow.Files.cs:326` → `FileOps.AtomicWrite` | Live |
| `EmbedFontsOnSave` | `EmbedFontsBox` | `MainWindow.Embedding.cs:49` | Live |
| `RestoreLastSession` | `RestoreSessionBox` | `MainWindow.Files.cs:47` | Live |
| `SingleInstance` | `SingleInstanceBox` | `App.xaml.cs` / `SingleInstance.cs` (9 hits) | Live (next launch) |
| **`RecentFilesCount`** | `RecentCountBox` | **nothing** — `MainWindow.Files.cs:729` hard-codes `RecentFiles.Load(10)` | **DEAD (finding 3)** |
| **`TxtWriteBom`** | `TxtBomBox` | **nothing** — `TxtFormat.cs:131` uses the document's metadata | **DEAD (finding 1)** |
| **`MaxOpenFileBytes`** | `MaxOpenMbBox` | **nothing** — `DocumentIo.cs:86` uses `Limits.MaxFileBytes` | **DEAD (finding 2)** |
| **`SuppressSaveWarning`** | `SaveWarning.DoNotWarn` (intended) | **nothing** — the answer goes to `DocumentSession.SilencedWarnings` | **DEAD (finding 4)** |
| `RecentCharacters` | `SpecialChars` recent row | `MainWindow.xaml.cs:832,843,850` | Live (but aliased — finding 19) |
| `Zoom` | not in any dialog | `EditorView`, `StatusBar` (17 hits) | Live, set from View/status bar |
| `ShowFormattingMarks` | not in any dialog | `EditorView`, `MainWindow` (6 hits) | Live, set from the View menu |
| `WindowLeft/Top/Width/Height`, `WindowMaximized` | not in any dialog | window placement on start/exit | Live |

Four dead settings, all on the write side of a dialog, three of them sitting next to each other on the Files tab and the fourth on its own check box. The pattern is the same each time: the dialog, the record property and a round-trip test exist, and the one line in the consuming path was never written.

## Checked and clean

Things I specifically tried to break and could not:

- **Culture handling, every numeric field.** All typed input parses and formats with `CultureInfo.CurrentCulture`, which is correct, and storage goes through `System.Text.Json` (invariant), which is also correct. Checked individually: `PageSetupDialog` margins (`:69` format, `:110` parse), `ParagraphDialog` indents/spacing/line spacing (`:91,:95,:158,:184,:219`), `Preferences` size and every integer (`:40,:82,:113,:115,:118,:124,:236,:259,:281`), `ImageProperties` (`:102,:119,:132,:147`), `InsertTable` (`:51,:64`), `SizePicker` (`:36,:82`), `FindReplaceBar` count (`:91`), `RecoveryDialog` timestamp (`:105`). `ColorPicker` is the one deliberate `InvariantCulture` (`:108,:130`) and it is right: hex digits and a stored swatch name are not culture-dependent. I found **no** culture mismatch anywhere in this batch — the comma-decimal machine is handled.
- **Thousands separators and signs.** Every parse uses `NumberStyles.Float` or `NumberStyles.Integer`, neither of which includes `AllowThousands`, so `1,000` / `1.000` is refused rather than silently misread. `AllowLeadingSign` means `+3` works and `-3` is caught by the explicit range tests. No `Convert.*` or bare `Parse` in the batch; every conversion is `TryParse`.
- **`bool?` from `ShowDialog()`.** Every call site compares `== true` or `!= true` (`MainWindow.xaml.cs:797,813,1020,1036`, `MainWindow.Session.cs:467,491`, `MainWindow.Files.cs:548`). No `!= false`. Every `IsChecked` read is `== true`, so an indeterminate check box cannot read as checked.
- **`Window.Owner`.** Set on all eleven dialog constructions (`MainWindow.Session.cs:222,463,487`, `MainWindow.Files.cs:545`, `MainWindow.xaml.cs:763,795,809,838,985,1009,1032,1186`). Nothing can hide behind the main window.
- **The character palette's null.** The lead was half right and the risk is not there: `CharacterPalette.FaceFor` returns null, but `CharactersIn` (`CharacterPalette.cs:63-87`) returns a `List<string>` and treats a null face as "offer the range unfiltered" (`:80`). `SpecialChars.FillGrid` (`:112-133`) can therefore never dereference a null list, and the empty case is handled by `NothingHere`. Clean.
- **`NaN` comparisons in the paragraph dialog.** The lead's concern is real in principle and already handled. `FormatCommands.Round` (`FormatCommands.cs:686`) converts a `Thickness(NaN)` margin to 0 before the dialog ever sees it — with a comment saying this was found the hard way — and `ParagraphDialog.Show:84` matches `double.IsNaN` with a pattern rather than `==`. `FormatCommands.Same` (`:697-701`) explicitly makes two automatics agree. I checked every comparison in `ParagraphDialog` (`:153,:163,:179,:189,:205,:210,:226`): none can receive a `NaN` except the line-spacing one, which tests for it first.
- **Blank versus zero.** `TryInches`/`TryPoints` (`ParagraphDialog.xaml.cs:149-197`) test `string.IsNullOrWhiteSpace` *before* parsing and return `null`, while a typed `0` returns `0`. `ApplyParagraph` (`FormatCommands.cs:730-741`) distinguishes them with `is { }` patterns. Whitespace-only is blank, as it should be. The convention holds end to end, and a test already pins it (`PhaseNineTests.cs:204-228`).
- **Table bounds.** `InsertTable` refuses 0 and negatives, and `MaxLength="3"` plus `MaxRows = 500` / `MaxColumns = 64` are mutually reachable; `TableCommands.Insert` clamps again (`TableCommands.cs:49-50`). A table of 0 rows cannot be produced.
- **Font size bounds.** `SizePicker` (`:87`) and `Preferences.TryReadSize` (`:237`) both bound to 1-1638, matching `FormatCommands.MinSizePt`/`MaxSizePt`, and `SetFontSize` re-checks (`FormatCommands.cs:367`). A size of 0 cannot reach the document.
- **Hex colour input.** `#FFF`, `12345g`, `FF FFF`, empty and over-long all land on the error hint rather than an exception; `MaxLength="7"` plus the explicit `text.Length == 7` test means the shift arithmetic at `:110-113` cannot overflow.
- **A missing font.** `FontPicker.CommitTypedValue` (`:226-235`) asks `FontRegistry.IsAvailable` and restores the previous name rather than applying a font that does not exist; `StylePicker.StylePreview` (`:75`) falls back to `"Segoe UI"` for a null family; `SpecialChars.Cell` (`:158`) goes through `FontRegistry.Resolve`.
- **Event-handler lifetime.** No `async void` handler anywhere in the batch. The per-cell `Click` and `PreviewMouseLeftButtonDown` closures in `SpecialChars.Cell` die with the buttons when the grid is cleared. The modeless `SpecialChars` unregisters itself through `Closed` (`MainWindow.xaml.cs:846`). No timer or `FileSystemWatcher` is created by any dialog. The `_echo` re-entrancy guard in `ImageProperties` is correct, including the `_echo = false` in every path.
- **`FindReplaceBar` is fully wired and fully consumed.** All five events and all four readable members have live consumers (`MainWindow.Tools.cs:41-45,86,98,117,125,144,238,247,256,269`). Escape is handled on the control rather than the boxes, for the reason the comment gives, and that reasoning checks out. Nothing dead here.
- **"Reload Fonts"**, referenced by `FontReport.xaml.cs:63` and `FontPicker.xaml:88`, really exists (`Commands.cs:277`, `MainWindow.xaml:154,261`). Claim verified rather than assumed.

## Not verified

- **Finding 10 (`ComboBoxItem` + `IsEditable`).** Needs a run: open Format ▸ Paragraph, pick "Automatic" from the dropdown with the mouse, press OK. If the error appears, it is Confirmed. The existing test sets `.Text` directly and cannot see it.
- **Finding 6, the symptom.** What WPF actually does when `PagePadding` exceeds `PageWidth` — throw, clamp, or paginate forever. Settle it by setting A5 with 4-inch left and right margins and printing to PDF. The missing validation is confirmed regardless.
- **Finding 8 and 12b.** Both rest on WPF binding behaviour I could not exercise (a stale `ICollectionView.Filter`; an `ItemsControl` over a mutated plain `List`). Both are five-minute manual checks.
- **Finding 25.** Needs a 1366×768 display at 150% scaling with five or more recovery files to see whether the buttons actually fall off the screen.
- **DPI and scaling generally.** Every dialog is sized in DIPs with no per-monitor logic; I could not test 125%/150%/200% or a monitor change while a dialog is open.
- **Focus and tab order.** Reading the XAML, tab order follows declaration order and looks sane everywhere, and initial focus is set deliberately in six dialogs (`About` excepted, which is dead). I could not verify that `Preferences`' tab control leaves focus somewhere sensible when a tab is switched, nor that the `Problem` text block is announced by a screen reader — no dialog in this batch sets `AutomationProperties` or associates its error text with the offending field, so a screen-reader user is told nothing when OK does nothing.
- **Whether `About` was ever reachable.** Git history would say when `ShowAbout` replaced the window, and that would settle whether the window is an abandoned draft or a regression. I did not look at history, only at the code as it stands.
