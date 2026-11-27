using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ScratchpadLite.Core.Model;

namespace ScratchpadLite.App.UI.Dialogs;

/// <summary>
/// Paper size, orientation and margins (Section 6.17). What it edits is the
/// document's <see cref="PageSetup"/>, which DOCX and ODT both store, so the
/// setting travels with the file rather than with the application.
/// </summary>
/// <remarks>
/// The margins are shown in inches and stored in points. Inches because that
/// is what the ruler on a page of paper is marked in and what every other word
/// processor asks for; points because that is what the file formats use, and
/// one conversion in one place is better than a unit the formats have to guess
/// at.
/// </remarks>
public partial class PageSetupDialog : Window
{
    private const double PointsPerInch = 72;

    /// <summary>The widest margin that still leaves a page to type on.</summary>
    private const double MaxMarginInches = 4;

    public PageSetupDialog()
    {
        InitializeComponent();

        foreach (var paper in Services.Printing.PaperNames)
        {
            PaperBox.Items.Add(paper);
        }

        PaperBox.SelectedIndex = 0;

        Describe(new PageSetup());

        Loaded += (_, _) => PaperBox.Focus();
    }

    /// <summary>The page setup as the dialog was left. Only valid on OK.</summary>
    internal PageSetup Result { get; private set; } = new();

    /// <summary>Fills the dialog from a document's current page setup.</summary>
    /// <remarks>
    /// Called <c>Show</c> until IA-138. It sat beside <see cref="Window.Show"/>
    /// and did not show the window, so <c>MainWindow</c> really did call
    /// <c>dialog.Show(page)</c> and then <c>dialog.ShowDialog()</c> one line
    /// later - legal, resolved correctly, and a trap for the next reader.
    /// <c>Describe</c> is the name five other dialogs in this folder already
    /// use for the same job.
    /// </remarks>
    internal void Describe(PageSetup page)
    {
        ArgumentNullException.ThrowIfNull(page);

        Result = page;

        var index = Services.Printing.PaperNames
            .ToList()
            .FindIndex(p => string.Equals(p, page.Paper, StringComparison.OrdinalIgnoreCase));

        if (index < 0 && Services.Printing.Knows(page.Paper))
        {
            // A paper the dialog does not list but the app DOES have
            // dimensions for - Tabloid, which the IR supports and both readers
            // produce. Falling back to the first entry selected Letter with
            // nothing to say so, and pressing OK then wrote Letter over the
            // document's real page size. It is added for this document so it
            // can be seen and kept; the standard list is unchanged for
            // everyone else.
            //
            // Knows() and not merely "not empty": a name this app has no size
            // for, like "Executive" from someone else's word processor, still
            // falls back to Letter. Keeping it would leave the document
            // claiming a size that would be rendered as Letter regardless,
            // which is worse than saying so. There is a test for that.
            for (var i = 0; i < PaperBox.Items.Count; i++)
            {
                if (PaperBox.Items[i] is string existing
                    && string.Equals(existing, page.Paper, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
            {
                index = PaperBox.Items.Add(page.Paper);
            }
        }

        PaperBox.SelectedIndex = index >= 0 ? index : 0;

        PortraitButton.IsChecked = !page.Landscape;
        LandscapeButton.IsChecked = page.Landscape;

        TopBox.Text = Inches(page.MarginTopPt);
        BottomBox.Text = Inches(page.MarginBottomPt);
        LeftBox.Text = Inches(page.MarginLeftPt);
        RightBox.Text = Inches(page.MarginRightPt);
    }

    private static string Inches(double points) =>
        (points / PointsPerInch).ToString("0.##", CultureInfo.CurrentCulture);

    private void OnOk(object sender, RoutedEventArgs e)
    {
        // The red sentence from a previous attempt goes first. It was set to
        // Visible and never set back, so a complaint the user had already
        // answered stayed on screen - and in the resizable Preferences window
        // it stayed while they moved to a tab where it made no sense
        // (IA-079).
        Problem.Visibility = Visibility.Collapsed;

        if (Commit())
        {
            DialogResult = true;
        }
    }

    /// <summary>
    /// Reads the controls into <see cref="Result"/>, or shows what is wrong.
    /// </summary>
    /// <remarks>
    /// Separate from the OK handler so a test can call it: setting
    /// <c>DialogResult</c> on a window that was not shown with
    /// <c>ShowDialog</c> throws.
    /// </remarks>
    internal bool Commit()
    {
        if (!TryRead(TopBox, "top", out var top)
            || !TryRead(BottomBox, "bottom", out var bottom)
            || !TryRead(LeftBox, "left", out var left)
            || !TryRead(RightBox, "right", out var right))
        {
            return false;
        }

        var paper = PaperBox.SelectedItem as string ?? "Letter";
        var landscape = LandscapeButton.IsChecked == true;

        // The four-inch cap is per margin, which says nothing about whether
        // the pair of them fits. A5 is 5.83 inches across, so four inches
        // left and four inches right passed every check above and left a
        // document with no width to write in - and A5 landscape is 8.27 by
        // 5.83, so the same applies to top and bottom. Checked against the
        // paper that is actually selected, including its orientation.
        var size = Services.Printing.PageSizePt(new PageSetup(paper, landscape));

        if (!Fits(LeftBox, "left and right", left + right, size.WidthPt)
            || !Fits(TopBox, "top and bottom", top + bottom, size.HeightPt))
        {
            return false;
        }

        Result = new PageSetup(
            paper,
            landscape,
            top * PointsPerInch,
            bottom * PointsPerInch,
            left * PointsPerInch,
            right * PointsPerInch);

        return true;
    }

    /// <summary>
    /// Whether a pair of margins leaves something to write on.
    /// </summary>
    private bool Fits(TextBox box, string which, double marginsInches, double pageSizePt)
    {
        // An inch is a floor rather than a preference: below it the text area
        // is too narrow for a word, and the document is unusable rather than
        // merely cramped.
        const double MinTextInches = 1;

        var available = (pageSizePt / PointsPerInch) - MinTextInches;

        if (marginsInches <= available)
        {
            return true;
        }

        Complain(
            $"The {which} margins add up to {marginsInches:0.##} inches, which leaves no room on "
            + $"{(PaperBox.SelectedItem as string ?? "this paper")}. Together they have to be under "
            + $"{available:0.##} inches.");

        box.Focus();
        box.SelectAll();

        return false;
    }

    private bool TryRead(TextBox box, string which, out double inches)
    {
        if (!double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out inches)
            || inches < 0)
        {
            Complain($"Give the {which} margin as a number of inches, 0 or more.");
            box.Focus();
            box.SelectAll();

            return false;
        }

        if (inches > MaxMarginInches)
        {
            Complain($"The {which} margin cannot be more than {MaxMarginInches} inches.");
            box.Text = Inches(MaxMarginInches * PointsPerInch);
            box.Focus();
            box.SelectAll();

            return false;
        }

        return true;
    }

    private void Complain(string message)
    {
        Problem.Text = message;
        Problem.Visibility = Visibility.Visible;
    }
}
