# UI batch (window, toolbars, tab strip, status bar, themes) — 18 files, 5,345 lines
23 findings. The three data-loss ones below I re-verified myself by reading the code.

## CRITICAL 1 — A pending tab loses its file; a later Ctrl+S writes an empty document over it

Confirmed by me at `MainWindow.Files.cs:84-88` and `:172-179`.

    // :84  "Cleared first: a read that fails must not leave the tab trying again"
    session.PendingPath = null;              // :86  cleared FIRST
    await ReadIntoAsync(session, path);      // :88

    private async Task ReadIntoAsync(...)    // :172
    {
        if (_busy) { return; }               // :176  returns BEFORE taking any state
        _busy = true;                        // :179

The busy window includes `FontRegistry.IndexReady.WaitAsync(TimeSpan.FromSeconds(10))` at `:189`,
so it is up to ten seconds wide on a cold font index. Restore-last-session opens N tabs; the user
clicks tab 3 during the wait; `PendingPath` is nulled, the read returns, and every caller gates on
`PendingPath is not null` so nothing ever retries. The tab shows an EMPTY editor, carries the real
`FilePath`, is not dirty, and reports no error. The user types and presses Ctrl+S: `SaveAsync` takes
the `path is not null` branch and `ConfirmOverwriteIfChangedOnDisk` returns true without asking
because `OpenedStamp` is null. **The real file is replaced by the empty one.**

Fix: move the `_busy` test above the clear, or restore `PendingPath` on that early return only.

## CRITICAL 2 — A failed open re-points the tab at the new file while showing the old document

Independently confirms the DOCX inspector's F5. `MainWindow.Files.cs:200-208` assigns `FilePath`,
`PendingPath`, `Meta`, `Page`, `OpenedStamp`, `OpenWarnings`, `FontsUsed`, `LastSavedIr`,
`FormatName`. The FlowDocument is built at `:220-221`. A throw from `ToFlowDocument` or
`LoadEmbeddedFonts` lands in `catch (Exception)` at `:245`, which logs and shows a status line and
rolls nothing back. Editor still shows report.docx; session says attack.docx; `LastSavedIr` and
`OpenedStamp` are the NEW file's. Ctrl+S writes the OLD content over attack.docx with no
changed-on-disk warning, because the stamp matches. Title bar and tab header both agree with the
wrong answer. Reachable from hostile input via the unvalidated `w:sz` finding.

## HIGH 3 — "Save as DOCX instead" overwrites an existing .docx with no prompt

Confirmed by me at `MainWindow.Files.cs:567-572`:

    if (!string.Equals(path, session.FilePath, OrdinalIgnoreCase))
        return true;        // "a different file; the dialog already asked"

True for Save-As (`SaveFileDialog.OverwritePrompt`). False for the `SaveAsDocx` answer at `:558`,
where `Path.ChangeExtension(path, ".docx")` produces a path no dialog ever vetted. Edit notes.txt,
Ctrl+S, choose "Save as DOCX" — an existing notes.docx is atomically replaced, no prompt.

## HIGH 4 — The Windows theme-change handler runs off the UI thread (Likely)

`Themes/ThemeManager.cs:136` subscribes to `SystemEvents.UserPreferenceChanged`, raised on its own
hidden-window thread. `:151-163` does the work inline: mutates
`Application.Current.Resources.MergedDictionaries` and raises `ThemeChanged`, whose subscriber
(`MainWindow.xaml.cs:117`) calls `DarkTitleBar.Apply` then `new WindowInteropHelper(window).Handle`
on a `DispatcherObject`. Nothing marshals. Default theme is `FollowWindows`, so it is live out of
the box. `DarkTitleBar`'s catch filter covers only `DllNotFoundException` and
`EntryPointNotFoundException`, against a doc comment claiming "Nothing here is allowed to throw".
The rest of the codebase does marshal (`FontRegistry.OnUi`, `SingleInstance`), so this is an
inconsistency rather than a convention.

## HIGH 5 — `_busy` does not serialize saves; it is claimed after the modal dialogs

`SaveAsync` tests `_busy` at `:279`, then opens `AskWhereToSave` (`:294`) and `ConfirmLossyFormat`
(`:308`), and only sets `_busy = true` at `:328`. A modal dialog pumps the dispatcher, and WPF
raises `OnDeactivated` when our own owned dialog takes activation — which fires
`_ = AutoSaveEverythingAsync()` (`Session.cs:408-416`). That inner save passes the `_busy` test and
its `finally` clears the flag while the outer write is still running. Last-writer-wins on the file
and the `.bak`; no corruption, because temp names are GUIDs.

## MEDIUM 6 — Nineteen fire-and-forget tasks; SaveAsync's riskiest work is outside its own try

No `async void` anywhere (good). But every async entry point is a `_ =` discard that nothing
observes, and `SaveAsync`'s `try` starts at `:330` while the document walk is at `:302`. A throw
there escapes into a discarded Task; `App.OnUnobservedTaskException` logs it only at GC finalisation
and deliberately does nothing else. On screen: Ctrl+S does nothing, the title keeps its asterisk,
no dialog, no status line.

## Findings 7-23, abbreviated

7  Med  Tab switch leaves word counts, the missing-fonts bar and the AutoSave tooltip from the
        previous document on screen (`MainWindow.xaml.cs:180-202` refreshes none of the three).
8  Med  `RecentFilesCount` does nothing — `:729` passes a literal 10. Third independent sighting.
9  Med  "Don't warn me again" is session-only; `Settings.SuppressSaveWarning` unused. Third sighting.
10 Med  Double-clicking the format painter CANCELS it. The button is three-state
        (`Shared.xaml:135`), so the cycle is false to true to null to false; the trailing `Click`
        sees `IsChecked == null` and calls `Cancel()`. Cycle proven by harness; the tooltip says
        "double-click to keep on". Event ordering is the one assumption, hence Likely.
11 Med  Window placement is tested against the VirtualScreen bounding box, not a real monitor, so an
        L-shaped arrangement restores the window into dead space — the exact symptom the doc comment
        says it prevents. Size is never clamped to the target monitor.
12 Med  Startup budget: two JSON parses, a directory enumeration and a synchronous file append run
        before the first frame. See the inventory below.
13 Med  AutoSave walks every document TWICE per save (`Session.cs:338` then `Files.cs:302`), and the
        "is this document slow" timing measures only half of what actually blocks the UI.
14 Low  `Commands.TextColor`, `Commands.Highlight`, `Commands.SetFontSize` and
        `Commands.SetFontFamily` have ZERO references anywhere; `ToggleAutoSave`'s binding is
        unreachable. All are constructed on the startup path by `Commands.All`.
15 Low  `_matchesFor` and `_matchesFrom` are written in five places and read in none.
16 Low  `PasteFilter.Attach` runs per document load, not per editor — a tab that has opened fifty
        files carries fifty-one pasting handlers; `Detach` removes one.
17 Low  Three static-event subscriptions are never removed (`ThemeChanged`, `FontsChanged`,
        `PreparationProgress`). Harmless in the product, accumulates across the test suite.
18 Low  The AutoSave tooltip never returns to its plain text — "Null keeps the plain explanation"
        keeps the LAST explanation instead.
19 Low  Word Count's "Paragraphs" counts top-level blocks: a table is 1, a list is 1, and the
        paragraphs inside them count as 0.
20 Low  Clicking a tab rebuilds the strip synchronously inside the mouse-down handler, then captures
        the mouse on the now-detached header. Drag-to-reorder from an inactive tab is unreliable.
21 Low  Any exception in a command handler terminates the app (`Bind` has no guard). Defensible per
        Section 9, except four commands already catch locally, so the window disagrees with itself
        about whether a failed action is fatal.
22 Low  Zoom is per-EditorView but seeded from `_settings.Zoom` and written back only in `OnClosing`
        from whichever tab was in front. A new tab opens at the STARTUP zoom, not the current one.
23 Info `Editor`/`Rtb`/`Session` dereference `_tabs.Active!`; it traced every path into the gap
        where `_active` is null, found no dispatcher pump, and called it latent rather than live.

## Startup path inventory (items outside the permitted list marked X)

App.OnStartup: CommandLine parse; `SingleInstance.Claim` (one mutex); `AppPaths.Initialize`
(6 filesystem operations, 2 of them writes); crash handlers; `Settings.Load` (1 read + 1 parse);
`ThemeManager.Apply` (registry read, 1 ResourceDictionary, SystemEvents subscription). All permitted.

MainWindow constructor:
  X  `Toolbars`' field initializer `Styles = StyleSheet.Default` forces `LoadEmbedded()` — embedded
     stream + JSON parse #1 — whose result is discarded four lines later by `LoadStyles`.
  X  `StyleSheet.WriteDefaultIfMissing` — `File.Exists`; on FIRST RUN also a create and a copy.
  X  `StyleSheet.LoadOrDefault` — `File.Exists` + `File.OpenRead` + JSON parse #2.
  X  `Log.Info("window created")` at `:129` is normally the process's FIRST log call, which triggers
     `Prune()`: `Directory.EnumerateFiles` plus a `File.GetLastWriteTime` per entry and possible
     deletes, then `Roll` and a blocking `File.AppendAllText`. Nobody had reported this one.
  Also: `Commands`' static constructor builds ~90 RoutedUICommands; `BindCommands` reflects over the
  type and allocates ~150 CommandBindings and ~40 KeyBindings.

Correctly OFF the path, verified: `AppPaths.FontDir` is read only from `OpenFontFolder` and
`ShowAbout`, both user-initiated; font preparation, spell check and startup-file opening are all in
`OnContentRendered`, and `--measure-startup` returns before them.

## Checked and clean (notable)

- No `async void` anywhere in the batch.
- `BindCommands` captures no tab-specific local — all 285 lines read; every registration reaches the
  editor through the `Rtb`/`Session` properties, read at execution time. The doc comment is accurate.
- No `Margin` comparison exists in this batch; every `Thickness` is an assignment. The one
  NaN-sensitive comparison handles it correctly with `double.IsNaN`.
- `RelayCommand.RaiseCanExecuteChanged` is load-bearing for the compiler — confirmed by grep AND by
  a build harness reproducing CS0067. Matches my own earlier finding independently.
- The dirty flag, the title and the tab header are one source read four ways, not four states.
- The two theme dictionaries define identical key sets, verified name by name.

## Its most useful "not verified" note

For the StackOverflow findings: `ReadIntoAsync`'s catch-all never runs, the CLR terminates without
unwinding, and **nothing takes a pre-emptive recovery snapshot before an open**. So every open of a
hostile file risks losing up to one recovery interval of unsaved work in EVERY OTHER TAB. The
cheapest mitigation is one existing method call — `WriteRecoveryForEverything()` immediately before
the read at `Files.cs:198`.
