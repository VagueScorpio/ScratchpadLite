using System.Globalization;
using ScratchpadLite.App.Services;
using ScratchpadLite.App.UI.Dialogs;
using ScratchpadLite.Core.Model;
using ScratchpadLite.Core.Platform;
using Xunit;

namespace ScratchpadLite.App.Tests;

/// <summary>
/// The three dialogs Phase 8 builds: Preferences (Section 6.2), Page Setup
/// (Section 6.17) and Recover Documents (Section 6.13.1).
/// </summary>
/// <remarks>
/// Each one is tested through the method the OK or Restore button calls rather
/// than by clicking. Setting <c>DialogResult</c> on a window that was not shown
/// with <c>ShowDialog</c> throws, so a test that pressed the button would be
/// testing WPF's rules about dialogs instead of what the dialog reads and
/// decides.
/// </remarks>
/// <remarks>
/// <para>
/// The windows are closed after every test (IA-118). None of the 28 tests in
/// here closed the <c>Window</c> it built, and <c>AppHost</c> carries a real
/// <see cref="System.Windows.Application"/> - so each one was rooted in
/// <c>Application.Current.Windows</c> and stayed there for the rest of the
/// run. <c>PhaseNineTests</c> already did this correctly with
/// <c>try/finally</c>, so the pattern was known; it is done here in one place
/// instead, because xUnit builds a fresh instance of this class per test and
/// the clean-up then covers tests added later without each of them having to
/// remember.
/// </para>
/// <para>
/// The constructor asserts the clean-up worked, which is what stops this
/// being a comment. It runs before each test and so reports on the previous
/// one's <see cref="Dispose"/>, in whatever order xUnit chose.
/// </para>
/// </remarks>
[Collection(nameof(AppHost))]
public class PhaseEightDialogTests : IDisposable
{
    private static readonly IReadOnlyList<string> SomeLanguages = ["en-US", "en-GB", "de-DE"];

    public PhaseEightDialogTests() =>
        Assert.Empty(AppHost.Run(() => Strays().Select(w => w.GetType().Name).ToList()));

    public void Dispose()
    {
        AppHost.Run(() =>
        {
            foreach (var window in Strays())
            {
                window.Close();
            }
        });

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// The dialogs this class builds that are still open. Deliberately only
    /// these three types: the collection fixture is shared, and closing a
    /// window another test class is holding would be a worse bug than the one
    /// being fixed.
    /// </summary>
    private static List<System.Windows.Window> Strays() =>
        System.Windows.Application.Current.Windows
            .OfType<System.Windows.Window>()
            .Where(w => w is Preferences or PageSetupDialog or RecoveryDialog)
            .ToList();

    // ------------------------------------------------- Preferences: 6.2 ----

    [Fact]
    public void PreferencesGivesBackWhatItWasGiven() =>
        AppHost.Run(() =>
        {
            var settings = new Settings
            {
                Theme = ThemeChoice.Dark,
                DarkPaper = true,
                PageView = PageViewMode.FullWidth,
                ShowStatusBar = false,
                ShowToolbarRow1 = false,
                ShowToolbarRow2 = true,
                DefaultFontFamily = "Georgia",
                DefaultFontSizePt = 13,
                DefaultParagraphStyle = "Heading 1",
                PreviewFontNamesInOwnFont = false,
                SpellCheckEnabled = false,
                SpellCheckLanguage = "en-GB",
                SpellCheckMaxCharacters = 500_000,
                RecoveryIntervalSeconds = 90,
                AutoSaveEnabled = true,
                AutoSaveIntervalSeconds = 300,
                AutoSaveOnFocusLoss = false,
                KeepBakFile = false,
                RestoreLastSession = false,
                RecentFilesCount = 7,
                SingleInstance = false,
                TxtWriteBom = true,
                MaxOpenFileBytes = 64L * 1024 * 1024,
            };

            var dialog = new Preferences();

            dialog.Describe(settings, StyleSheet.Default, SomeLanguages);

            Assert.True(dialog.Commit());

            // Opening Preferences and pressing OK must change nothing. Every
            // setting that failed to make the round trip would be silently
            // reset the first time somebody looked at the dialog.
            Assert.Equal(settings, dialog.Result);
        });

    [Fact]
    public void PreferencesChangesTheSettingTheUserChanged() =>
        AppHost.Run(() =>
        {
            var dialog = new Preferences();

            dialog.Describe(new Settings(), StyleSheet.Default, SomeLanguages);

            Assert.False(dialog.Result.AutoSaveEnabled);

            dialog.AutoSaveBox.IsChecked = true;

            Assert.True(dialog.Commit());
            Assert.True(dialog.Result.AutoSaveEnabled);
        });

    [Fact]
    public void AnIntervalBelowTheFloorIsRaisedToIt() =>
        AppHost.Run(() =>
        {
            var dialog = new Preferences();

            dialog.Describe(new Settings(), StyleSheet.Default, SomeLanguages);

            dialog.RecoveryIntervalBox.Text = "2";
            dialog.AutoSaveIntervalBox.Text = "0";

            Assert.True(dialog.Commit());

            Assert.Equal(Recovery.MinIntervalSeconds, dialog.Result.RecoveryIntervalSeconds);
            Assert.Equal(AutoSave.MinIntervalSeconds, dialog.Result.AutoSaveIntervalSeconds);
        });

    [Fact]
    public void AnIntervalAboveTheCeilingIsLoweredToIt() =>
        AppHost.Run(() =>
        {
            var dialog = new Preferences();

            dialog.Describe(new Settings(), StyleSheet.Default, SomeLanguages);

            dialog.RecoveryIntervalBox.Text = "999999";

            Assert.True(dialog.Commit());
            Assert.Equal(Recovery.MaxIntervalSeconds, dialog.Result.RecoveryIntervalSeconds);

            // And it says so. Clamping is right - this test is the decision -
            // but the dialog closed in the same breath, so the rewritten box
            // was never on screen long enough to read and typing 5 seconds
            // saved 15 with no indication (IA-081). The caller shows these in
            // the status bar after the window has gone.
            Assert.NotEmpty(dialog.Adjustments);
            Assert.Contains(
                Recovery.MaxIntervalSeconds.ToString(CultureInfo.CurrentCulture),
                string.Join(" ", dialog.Adjustments),
                StringComparison.Ordinal);
        });

    /// <summary>A number inside its range is not reported as adjusted.</summary>
    [Fact]
    public void AnIntervalInsideItsRangeIsNotReportedAsChanged() =>
        AppHost.Run(() =>
        {
            var dialog = new Preferences();

            dialog.Describe(new Settings(), StyleSheet.Default, SomeLanguages);

            dialog.RecoveryIntervalBox.Text = "120";

            Assert.True(dialog.Commit());
            Assert.Equal(120, dialog.Result.RecoveryIntervalSeconds);
            Assert.Empty(dialog.Adjustments);
        });

    [Fact]
    public void AnIntervalThatIsNotANumberIsRefused() =>
        AppHost.Run(() =>
        {
            var dialog = new Preferences();

            dialog.Describe(new Settings(), StyleSheet.Default, SomeLanguages);

            dialog.RecoveryIntervalBox.Text = "soon";

            // Refused rather than clamped: there is no obvious number this
            // means, so guessing one would be worse than asking again.
            Assert.False(dialog.Commit());
        });

    [Fact]
    public void AnEmptyFontNameIsRefused() =>
        AppHost.Run(() =>
        {
            var dialog = new Preferences();

            dialog.Describe(new Settings(), StyleSheet.Default, SomeLanguages);

            dialog.FontBox.Text = "   ";

            Assert.False(dialog.Commit());
        });

    [Fact]
    public void ALanguageThisPcDoesNotHaveIsKeptRatherThanDropped() =>
        AppHost.Run(() =>
        {
            // settings.json may have come from another PC, or from a USB stick.
            // Opening Preferences must not quietly change the language.
            var settings = new Settings { SpellCheckLanguage = "is-IS" };

            var dialog = new Preferences();

            dialog.Describe(settings, StyleSheet.Default, SomeLanguages);

            Assert.True(dialog.Commit());
            Assert.Equal("is-IS", dialog.Result.SpellCheckLanguage);
        });

    [Fact]
    public void AParagraphStyleThatNoLongerExistsFallsBackToNormal() =>
        AppHost.Run(() =>
        {
            // styles.json is editable, so a style named in settings may be gone.
            var settings = new Settings { DefaultParagraphStyle = "Shouting" };

            var dialog = new Preferences();

            dialog.Describe(settings, StyleSheet.Default, SomeLanguages);

            Assert.True(dialog.Commit());
            Assert.Equal(StyleSheet.NormalStyleName, dialog.Result.DefaultParagraphStyle);
        });

    [Fact]
    public void TheSpellCheckLimitStaysOffByDefault() =>
        AppHost.Run(() =>
        {
            var dialog = new Preferences();

            dialog.Describe(new Settings(), StyleSheet.Default, SomeLanguages);

            Assert.True(dialog.Commit());

            // Phase 7 measured it: spell check costs nothing per keystroke, so
            // the switch exists and is off.
            Assert.Equal(0, dialog.Result.SpellCheckMaxCharacters);
        });

    // -------------------------------------------------- Page Setup: 6.17 ---

    [Fact]
    public void PageSetupGivesBackWhatItWasGiven() =>
        AppHost.Run(() =>
        {
            var page = new PageSetup("A4", Landscape: true, 36, 54, 72, 18);

            var dialog = new PageSetupDialog();

            dialog.Describe(page);

            Assert.True(dialog.Commit());
            Assert.Equal(page, dialog.Result);
        });

    [Fact]
    public void PageSetupShowsInchesAndStoresPoints() =>
        AppHost.Run(() =>
        {
            var dialog = new PageSetupDialog();

            dialog.Describe(new PageSetup(MarginTopPt: 72));

            Assert.Equal("1", dialog.TopBox.Text);

            dialog.TopBox.Text = "0.5";

            Assert.True(dialog.Commit());
            Assert.Equal(36, dialog.Result.MarginTopPt, 1);
        });

    [Fact]
    public void PageSetupRefusesAMarginThatIsNotANumber() =>
        AppHost.Run(() =>
        {
            var dialog = new PageSetupDialog();

            dialog.Describe(new PageSetup());
            dialog.LeftBox.Text = "wide";

            Assert.False(dialog.Commit());
        });

    [Fact]
    public void PageSetupRefusesAMarginWiderThanThePage() =>
        AppHost.Run(() =>
        {
            var dialog = new PageSetupDialog();

            dialog.Describe(new PageSetup());
            dialog.LeftBox.Text = "40";

            Assert.False(dialog.Commit());
        });

    [Fact]
    public void PageSetupKeepsOrientation() =>
        AppHost.Run(() =>
        {
            var dialog = new PageSetupDialog();

            dialog.Describe(new PageSetup());

            Assert.True(dialog.PortraitButton.IsChecked);

            dialog.LandscapeButton.IsChecked = true;

            Assert.True(dialog.Commit());
            Assert.True(dialog.Result.Landscape);
        });

    [Fact]
    public void APaperNameFromSomeoneElsesFileDoesNotBreakTheDialog() =>
        AppHost.Run(() =>
        {
            var dialog = new PageSetupDialog();

            dialog.Describe(new PageSetup("Executive"));

            Assert.True(dialog.Commit());

            // Shown as Letter, because that is the only honest thing a list of
            // four papers can do with a fifth.
            Assert.Equal("Letter", dialog.Result.Paper);
        });

    /// <summary>
    /// A paper the app knows but the dialog does not list is kept, not
    /// rewritten (audit IA-139).
    /// </summary>
    /// <remarks>
    /// Tabloid is in the IR and both readers produce it, while Page Setup
    /// offers four papers. Opening Page Setup on a Tabloid document and
    /// pressing OK - changing nothing - used to write Letter over its page
    /// size, silently. Contrast the test above: "Executive" is a name this app
    /// has no dimensions for, so falling back to Letter is the honest answer
    /// there, and still is.
    /// </remarks>
    [Fact]
    public void APaperTheAppKnowsIsKeptEvenWhenTheDialogDoesNotListIt() =>
        AppHost.Run(() =>
        {
            var dialog = new PageSetupDialog();

            dialog.Describe(new PageSetup("Tabloid"));

            Assert.True(dialog.Commit());
            Assert.Equal("Tabloid", dialog.Result.Paper);
        });

    /// <summary>
    /// Margins that leave no page are refused (audit IA-140).
    /// </summary>
    /// <remarks>
    /// The four-inch cap is per margin and says nothing about the pair. A5 is
    /// 5.83 inches across, so four inches left and four inches right passed
    /// every check and produced a document with no width to write in.
    /// </remarks>
    [Fact]
    public void MarginsWiderThanThePaperAreRefused() =>
        AppHost.Run(() =>
        {
            var dialog = new PageSetupDialog();

            dialog.Describe(new PageSetup("A5"));

            dialog.LeftBox.Text = "4";
            dialog.RightBox.Text = "4";

            Assert.False(dialog.Commit(), "A5 accepted eight inches of horizontal margin");
        });

    [Fact]
    public void OrdinaryMarginsAreStillAccepted() =>
        AppHost.Run(() =>
        {
            // The guard must not refuse a normal page.
            var dialog = new PageSetupDialog();

            dialog.Describe(new PageSetup("A5"));

            dialog.LeftBox.Text = "0.75";
            dialog.RightBox.Text = "0.75";
            dialog.TopBox.Text = "1";
            dialog.BottomBox.Text = "1";

            Assert.True(dialog.Commit());
        });

    [Fact]
    public void MarginsThatFitLetterButNotA5DependOnThePaper() =>
        AppHost.Run(() =>
        {
            // 3 inches each side is 6 inches: fine on Letter's 8.5, impossible
            // on A5's 5.83. The check has to read the selected paper rather
            // than a fixed number.
            var onLetter = new PageSetupDialog();
            onLetter.Describe(new PageSetup("Letter"));
            onLetter.LeftBox.Text = "3";
            onLetter.RightBox.Text = "3";

            Assert.True(onLetter.Commit(), "Letter rejected six inches of margin");

            var onA5 = new PageSetupDialog();
            onA5.Describe(new PageSetup("A5"));
            onA5.LeftBox.Text = "3";
            onA5.RightBox.Text = "3";

            Assert.False(onA5.Commit(), "A5 accepted six inches of margin");
        });

    [Fact]
    public void ATabloidDocumentIsLaidOutAtTabloidSize() =>
        AppHost.Run(() =>
        {
            // The other half of the same defect: with no entry in Printing's
            // table, SizeOf fell back to Letter, so a Tabloid document was laid
            // out and printed at the wrong size.
            var letter = Services.Printing.WidthOf(new PageSetup("Letter"));
            var tabloid = Services.Printing.WidthOf(new PageSetup("Tabloid"));

            Assert.True(
                tabloid > letter,
                $"Tabloid came out {tabloid} wide against Letter's {letter}");
        });

    // ----------------------------------------- Recover Documents: 6.13.1 ---

    private static Recovery.Leftover Leftover(string title, string? path, int minutesAgo) =>
        new(
            $@"C:\data\recovery\abc\{title}.json",
            @"C:\data\recovery\abc",
            title,
            path,
            "DOCX",
            DateTime.UtcNow.AddMinutes(-minutesAgo));

    [Fact]
    public void TheRecoveryDialogListsEverythingItWasGiven() =>
        AppHost.Run(() =>
        {
            var dialog = new RecoveryDialog();

            dialog.Describe([
                Leftover("notes.docx", @"C:\work\notes.docx", 3),
                Leftover("Untitled 2", null, 9),
            ]);

            Assert.Equal(2, dialog.All.Count);
            Assert.Equal(2, dialog.Items.Items.Count);
        });

    [Fact]
    public void EverythingStartsTickedSoRestoreMeansRestoreEverything() =>
        AppHost.Run(() =>
        {
            var dialog = new RecoveryDialog();

            dialog.Describe([
                Leftover("one.docx", @"C:\work\one.docx", 1),
                Leftover("two.docx", @"C:\work\two.docx", 2),
            ]);

            Assert.True(dialog.ChooseRestore());
            Assert.Equal(RecoveryDialog.Answer.Restore, dialog.Result);
            Assert.Equal(2, dialog.Chosen.Count);
        });

    [Fact]
    public void UntickingOneLeavesItBehind() =>
        AppHost.Run(() =>
        {
            var dialog = new RecoveryDialog();

            dialog.Describe([
                Leftover("wanted.docx", @"C:\work\wanted.docx", 1),
                Leftover("not-wanted.docx", @"C:\work\not-wanted.docx", 2),
            ]);

            ((System.Windows.Controls.CheckBox)dialog.Items.Items[1]!).IsChecked = false;

            Assert.True(dialog.ChooseRestore());

            var chosen = Assert.Single(dialog.Chosen);

            Assert.Equal("wanted.docx", chosen.Title);
        });

    [Fact]
    public void RestoreAllIgnoresTheTicks() =>
        AppHost.Run(() =>
        {
            var dialog = new RecoveryDialog();

            dialog.Describe([
                Leftover("one.docx", @"C:\work\one.docx", 1),
                Leftover("two.docx", @"C:\work\two.docx", 2),
            ]);

            ((System.Windows.Controls.CheckBox)dialog.Items.Items[0]!).IsChecked = false;
            ((System.Windows.Controls.CheckBox)dialog.Items.Items[1]!).IsChecked = false;

            Assert.True(dialog.ChooseRestore(everything: true));
            Assert.Equal(2, dialog.Chosen.Count);
        });

    [Fact]
    public void RestoreWithNothingTickedIsTreatedAsLater() =>
        AppHost.Run(() =>
        {
            var dialog = new RecoveryDialog();

            dialog.Describe([Leftover("one.docx", @"C:\work\one.docx", 1)]);

            ((System.Windows.Controls.CheckBox)dialog.Items.Items[0]!).IsChecked = false;

            // Pressing Restore having ticked nothing is a mistake, not an
            // instruction to throw the work away.
            Assert.False(dialog.ChooseRestore());
            Assert.Equal(RecoveryDialog.Answer.Later, dialog.Result);
            Assert.Empty(dialog.Chosen);
        });

    [Fact]
    public void ClosingTheDialogKeepsEverything() =>
        AppHost.Run(() =>
        {
            var dialog = new RecoveryDialog();

            dialog.Describe([Leftover("one.docx", @"C:\work\one.docx", 1)]);

            // Later is the default answer, which is what Escape gives. A dialog
            // whose Escape key threw away unsaved work would eventually throw
            // away somebody's.
            Assert.Equal(RecoveryDialog.Answer.Later, dialog.Result);
        });

    [Fact]
    public void AnUntitledDocumentSaysSoRatherThanShowingABlankPath() =>
        AppHost.Run(() =>
        {
            var dialog = new RecoveryDialog();

            dialog.Describe([Leftover("Untitled 3", null, 4)]);

            var row = (System.Windows.Controls.CheckBox)dialog.Items.Items[0]!;

            Assert.Equal("This document had never been saved.", row.ToolTip);
        });
}

/// <summary>
/// The address shown before handing a link to Windows (audit IA-147).
/// </summary>
/// <remarks>
/// Section 7.5 requires a link scheme beyond http, https and mailto to be
/// shown in full and confirmed first. The dialog truncated the address at 200
/// characters from the front, under a comment claiming the full address was
/// shown - so a target padded past 200 characters displayed a harmless prefix
/// and hid what Windows would actually be given. The prompt existed to let
/// someone judge the address and removed the part worth judging.
/// </remarks>
public class LinkConfirmationTests
{
    [Fact]
    public void AnOrdinaryAddressIsShownExactly()
    {
        const string target = @"file:///C:/Users/someone/Documents/report.docx";

        Assert.Equal(target, ScratchpadLite.App.Editor.LinkSupport.ForConfirmation(target));
    }

    [Fact]
    public void ALongAddressStillShowsWhereItEnds()
    {
        // The shape of the attack: a scheme that looks dull, a great deal of
        // padding, and the real target at the very end.
        var padding = new string('a', 4000);
        var target = $"file:///C:/Users/someone/Documents/{padding}/payload.exe";

        var shown = ScratchpadLite.App.Editor.LinkSupport.ForConfirmation(target);

        Assert.Contains("file:///C:/Users/someone/Documents/", shown, StringComparison.Ordinal);

        // The part that decides whether this is safe.
        Assert.Contains("payload.exe", shown, StringComparison.Ordinal);

        // And it says that something was left out, rather than implying the
        // address simply ends there.
        Assert.Contains("more characters", shown, StringComparison.Ordinal);

        // Still small enough for a message box.
        Assert.True(shown.Length < 600, $"the address came back {shown.Length} characters long");
    }

    [Fact]
    public void AnAddressOfExactlyTheLimitIsNotCut()
    {
        var target = "https://example.com/" + new string('b', 400 - 20);

        Assert.Equal(target, ScratchpadLite.App.Editor.LinkSupport.ForConfirmation(target));
    }
}

/// <summary>
/// The toolbar's size box (audit IA-141).
/// </summary>
/// <remarks>
/// Escape blanked the box rather than restoring the size, which is the opposite
/// of what the comment above it said: abandoning a half-typed size left the
/// toolbar claiming the text had no size at all. FontPicker's Escape has always
/// restored its own shown value.
/// </remarks>
public class SizePickerTests
{
    [StaFact]
    public void EscapePutsTheRealSizeBack() =>
        AppHost.Run(() =>
        {
            var picker = new ScratchpadLite.App.UI.Controls.SizePicker();

            picker.Show(12);
            Assert.Equal("12", picker.Box.Text);

            // Half-typed, then abandoned.
            picker.Box.Text = "48";
            Escape(picker);

            Assert.Equal("12", picker.Box.Text);
        });

    [StaFact]
    public void EscapeOnAMixedSelectionLeavesTheBoxBlank() =>
        AppHost.Run(() =>
        {
            // A null is a real answer: the selection spans several sizes, and
            // the box is blank on purpose. Escape has to restore THAT, not a
            // number it never had.
            var picker = new ScratchpadLite.App.UI.Controls.SizePicker();

            picker.Show(null);
            picker.Box.Text = "48";
            Escape(picker);

            Assert.Equal(string.Empty, picker.Box.Text);
        });

    private static void Escape(ScratchpadLite.App.UI.Controls.SizePicker picker) =>
        picker.Box.RaiseEvent(new System.Windows.Input.KeyEventArgs(
            System.Windows.Input.Keyboard.PrimaryDevice,
            System.Windows.PresentationSource.FromVisual(picker)
                ?? new System.Windows.Interop.HwndSource(0, 0, 0, 0, 0, "t", nint.Zero),
            0,
            System.Windows.Input.Key.Escape)
        {
            RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent,
        });

    // --- IA-198, "don't warn me again" surviving a restart -----------------

    /// <summary>
    /// A format the user silenced is still silenced after a restart. The
    /// answer lives in a static <c>HashSet</c> that goes with the process, so
    /// persisting it is two halves - written at exit, read when the window is
    /// built - and the setting that carries it had one reference in the whole
    /// repository, its own declaration.
    /// </summary>
    /// <remarks>
    /// Both halves are checked by round-tripping the dictionary the window
    /// writes and reads, rather than by building a window: constructing
    /// <c>MainWindow</c> starts the session, AutoSave and recovery, which is a
    /// great deal of machinery to stand up for one flag, and the two halves
    /// are what broke.
    /// </remarks>
    [Fact]
    public void AFormatTheUserSilencedIsStillSilencedNextLaunch()
    {
        DocumentSession.SilencedWarnings.Clear();

        try
        {
            // What the dialog does when the box is ticked.
            DocumentSession.SilencedWarnings.Add(".md");

            // What the window writes at exit.
            var saved = new Settings
            {
                SuppressSaveWarning = DocumentSession.SilencedWarnings
                    .ToDictionary(name => name, _ => true, StringComparer.OrdinalIgnoreCase),
            };

            Assert.True(saved.SuppressSaveWarning[".md"]);

            // A restart: the static is empty again, and the window seeds it
            // from the setting.
            DocumentSession.SilencedWarnings.Clear();
            Assert.DoesNotContain(".md", DocumentSession.SilencedWarnings);

            foreach (var (format, silenced) in saved.SuppressSaveWarning)
            {
                if (silenced)
                {
                    DocumentSession.SilencedWarnings.Add(format);
                }
            }

            Assert.Contains(".md", DocumentSession.SilencedWarnings);

            // And the case the dictionary's comparer is for: the dialog and
            // the file need not agree on case.
            Assert.Contains(".MD", DocumentSession.SilencedWarnings);
        }
        finally
        {
            DocumentSession.SilencedWarnings.Clear();
        }
    }

    /// <summary>
    /// And a format the user did not silence stays noisy - a setting written
    /// as <c>false</c> must not be read as "silenced" just by being present.
    /// </summary>
    [Fact]
    public void AFormatLeftUnsilencedIsNotSilencedByBeingListed()
    {
        DocumentSession.SilencedWarnings.Clear();

        try
        {
            var saved = new Settings
            {
                SuppressSaveWarning = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
                {
                    [".md"] = false,
                },
            };

            foreach (var (format, silenced) in saved.SuppressSaveWarning)
            {
                if (silenced)
                {
                    DocumentSession.SilencedWarnings.Add(format);
                }
            }

            Assert.Empty(DocumentSession.SilencedWarnings);
        }
        finally
        {
            DocumentSession.SilencedWarnings.Clear();
        }
    }
}
