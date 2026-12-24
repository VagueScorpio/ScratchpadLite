using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ScratchpadLite.App.Fonts;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.App.UI.Controls;

/// <summary>
/// The font picker (Section 6.7).
/// </summary>
/// <remarks>
/// Section 2.1 is why the list is empty until the dropdown is first opened:
/// the Windows font list enumerates every font installed on the PC, and doing
/// that during startup would spend the budget before the window appeared. The
/// first open pays for it, and only once.
/// <para>
/// Four groups, in this order: recently used, commonly used, the font folder,
/// then everything. Section 6.7 put the font folder first; the user asked for
/// the two usage groups above it in v1.18, so that order is deliberate.
/// </para>
/// </remarks>
public partial class FontPicker : UserControl
{
    private const string RecentGroup = "Recently used";
    private const string CommonGroup = "Commonly used";
    private const string FolderGroup = "Font folder";
    private const string AllGroup = "All fonts";

    /// <summary>
    /// Shown beside a font that cannot draw its own name. Han, hiragana and
    /// Hangul between them cover most of the fonts this applies to.
    /// </summary>
    private const string Sample = "文字 あ 가";

    /// <summary>
    /// Every row; empty until the dropdown is first opened. One list for the
    /// life of the picker, refilled in place, so that the box's ItemsSource is
    /// never swapped while its dropdown is opening.
    /// </summary>
    private readonly List<FontEntry> _entries = [];

    /// <summary>
    /// <see cref="_entries"/>, grouped. The grouping has to be on the view
    /// rather than done by hand, because that is what the combo box's
    /// GroupStyle and the virtualizing panel both work from.
    /// </summary>
    private readonly ListCollectionView _view;

    private bool _loaded;

    /// <summary>
    /// The font folder and "All fonts" rows. Kept apart from the usage rows,
    /// which change with every pick when these do not.
    /// </summary>
    private List<FontEntry> _families = [];

    /// <summary>The <see cref="FontUsage.Version"/> the rows were built from.</summary>
    private int _usageVersion;

    /// <summary>A font selected in the list and not yet counted as used.</summary>
    private string? _picked;

    private bool _suppress;
    private string? _shown;

    public FontPicker()
    {
        InitializeComponent();

        _view = new ListCollectionView(_entries);
        _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FontEntry.Group)));
        Box.ItemsSource = _view;
    }

    /// <summary>Raised when the user picks or types a font family that exists.</summary>
    internal event EventHandler<string>? FontChosen;

    /// <summary>
    /// Whether each name is drawn in its own font (the Section 6.2 setting). Off
    /// makes the list instant on a PC with a very large font collection.
    /// </summary>
    internal bool PreviewInOwnFont { get; set; } = true;

    /// <summary>
    /// Shows the family at the caret. A null means the selection spans more
    /// than one font, and the box goes blank.
    /// </summary>
    internal void Show(string? family)
    {
        _suppress = true;
        try
        {
            _shown = family;
            Box.SelectedItem = null;
            Box.Text = family ?? string.Empty;

            // A font the document asked for and this PC does not have is shown
            // in italics with a warning glyph, rather than silently looking
            // like any other font (Section 6.7).
            var missing = family is not null && !FontRegistry.IsAvailable(family);

            Box.FontStyle = missing ? FontStyles.Italic : FontStyles.Normal;
            MissingGlyph.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _suppress = false;
        }
    }

    /// <summary>
    /// Rebuilds the list after the font folder check has added families
    /// (Section 6.7). Cheap, and batched by FontRegistry to at most once a
    /// second while fonts are still being prepared.
    /// </summary>
    internal void Refresh()
    {
        if (!_loaded)
        {
            return;        // never opened, so there is nothing to rebuild
        }

        Build();
        Show(_shown);
    }

    /// <summary>
    /// Loads the font list if it has not been loaded yet. Called on the first
    /// dropdown open.
    /// </summary>
    internal void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }

        var started = System.Diagnostics.Stopwatch.StartNew();

        Build();

        Log.Info(
            $"font picker: {_entries.Count} rows built in {started.ElapsedMilliseconds} ms "
            + $"(previews {(PreviewInOwnFont ? "on" : "off")})");
    }

    private void Build()
    {
        var folder = FontRegistry.FolderFamilyNames();
        var all = FontRegistry.AllFamilies;

        _families = new List<FontEntry>(folder.Count + all.Count);
        _families.AddRange(folder.Select(name => Row(name, FolderGroup)));
        _families.AddRange(all.Select(name => Row(name, AllGroup)));

        _loaded = true;
        BuildUsage();
    }

    /// <summary>
    /// Puts the two usage groups on top of the family rows. Cheap enough to do
    /// on opening the dropdown: a dozen rows, and the rest are reused.
    /// </summary>
    private void BuildUsage()
    {
        _usageVersion = FontUsage.Version;

        _entries.Clear();
        _entries.AddRange(FontUsage.Recent(FontRegistry.IsAvailable).Select(name => Row(name, RecentGroup)));
        _entries.AddRange(FontUsage.Common(FontRegistry.IsAvailable).Select(name => Row(name, CommonGroup)));
        _entries.AddRange(_families);

        _view.Refresh();
    }
    private FontEntry Row(string name, string group) =>
        new(name, group, PreviewInOwnFont, FontRegistry.HasLatinLetters(name));

    /// <summary>The group headers now in the list, in order. For the tests.</summary>
    internal IReadOnlyList<string> GroupNames() =>
        _view.Groups is { } groups
            ? groups.OfType<CollectionViewGroup>().Select(g => g.Name?.ToString() ?? "").ToList()
            : [];

    /// <summary>The names under one group header, in order. For the tests.</summary>
    internal IReadOnlyList<string> NamesIn(string group) =>
        _entries.Where(e => e.Group == group).Select(e => e.Name).ToList();

    /// <summary>
    /// Gets the list ready to be looked at: built if it never was, and with the
    /// usage groups brought up to date if a font has been picked since.
    /// </summary>
    internal void Prepare()
    {
        EnsureLoaded();

        if (_usageVersion == FontUsage.Version)
        {
            return;
        }

        // Swapping the rows must not disturb what is in the box, which may be
        // half a name somebody is typing.
        var text = Box.Text;
        _suppress = true;
        try
        {
            BuildUsage();
            Box.Text = text;
        }
        finally
        {
            _suppress = false;
        }
    }

    private void OnDropDownOpened(object sender, EventArgs e)
    {
        // Whatever was typed last time is not a filter for this time.
        //
        // Filter was set while typing and never cleared, so after narrowing
        // the list to "cour" and picking something, the next open still showed
        // only the fonts matching "cour" - which reads as most of the fonts
        // having disappeared, with nothing on screen explaining it and no
        // obvious way back. Cleared on open rather than on close, so that
        // however the drop-down was dismissed the list starts whole.
        ClearFilter();
        Prepare();

        // The list otherwise reopens wherever it was last scrolled to, which
        // after picking a font from "All fonts" is nowhere near the groups at
        // the top. After layout, because the rows may have just changed.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, ScrollToTop);
    }

    private void ScrollToTop()
    {
        if (Box.Template?.FindName("PART_Popup", Box) is Popup { Child: { } child }
            && FindScrollViewer(child) is { } scroller)
        {
            scroller.ScrollToTop();
        }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject from)
    {
        if (from is ScrollViewer found)
        {
            return found;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            if (FindScrollViewer(VisualTreeHelper.GetChild(from, i)) is { } inside)
            {
                return inside;
            }
        }

        return null;
    }

    private void ClearFilter()
    {
        if (_view.Filter is not null)
        {
            _view.Filter = null;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppress && Box.SelectedItem is FontEntry entry)
        {
            // Remembered here and counted in CountPicked. Arrowing down the
            // list selects every font on the way, and those were not used.
            _picked = entry.Name;
            FontChosen?.Invoke(this, entry.Name);
        }
    }

    private void OnDropDownClosed(object sender, EventArgs e) => CountPicked();

    /// <summary>Counts the font the user settled on, once.</summary>
    private void CountPicked()
    {
        if (_picked is { } name)
        {
            _picked = null;
            FontUsage.Note(name);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitTypedValue();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Show(_shown);
            e.Handled = true;
        }
        else
        {
            // Typing filters the list. Deferred to after the keystroke is
            // applied, so Box.Text already holds the new text.
            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                (Action)Filter);
        }
    }

    private void OnLostFocus(object sender, RoutedEventArgs e)
    {
        CommitTypedValue();

        // A selection made with the list closed has no closing to wait for.
        // With it open this is focus moving into the list, not a choice.
        if (!Box.IsDropDownOpen)
        {
            CountPicked();
        }
    }

    /// <summary>Case-insensitive contains match (Section 6.7).</summary>
    private void Filter()
    {
        if (!_loaded || !Box.IsDropDownOpen)
        {
            return;
        }

        var text = Box.Text.Trim();

        // Filtering the view rather than rebuilding it keeps the groups and
        // the virtualized rows in place.
        _view.Filter = text.Length == 0
            ? null
            : item => item is FontEntry entry
                      && entry.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>Applies the typed name if such a family exists.</summary>
    private void CommitTypedValue()
    {
        if (_suppress || string.IsNullOrWhiteSpace(Box.Text))
        {
            return;
        }

        var typed = Box.Text.Trim();

        if (string.Equals(typed, _shown, StringComparison.CurrentCultureIgnoreCase))
        {
            return;
        }

        // Asked of the registry rather than the dropdown list, so a name typed
        // before the list has ever been built still works.
        if (FontRegistry.IsAvailable(typed))
        {
            FontUsage.Note(typed);
            FontChosen?.Invoke(this, typed);
            return;
        }

        // Not a font on this PC: put back what was there rather than leaving a
        // name that does nothing.
        Show(_shown);
    }

    /// <summary>One row of the dropdown.</summary>
    internal sealed class FontEntry(string name, string group, bool previewInOwnFont, bool hasLatinLetters)
    {
        public string Name { get; } = name;

        public string Group { get; } = group;

        /// <summary>The family itself, for the sample text.</summary>
        public string OwnFamily { get; } = name;

        /// <summary>
        /// What the row's name is drawn in. With previews off, or for a font
        /// that has no Latin letters to draw its name with, this is the UI
        /// font - which also means WPF never opens the font file for that row.
        /// </summary>
        public string PreviewFamily { get; } =
            previewInOwnFont && hasLatinLetters ? name : "Segoe UI";

        /// <summary>A short sample, shown only for fonts that cannot draw their own name.</summary>
        public string Sample { get; } = previewInOwnFont && !hasLatinLetters ? FontPicker.Sample : "";

        public Visibility SampleVisibility { get; } =
            previewInOwnFont && !hasLatinLetters ? Visibility.Visible : Visibility.Collapsed;

    }
}
