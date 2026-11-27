using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScratchpadLite.Core.Platform;

public enum ThemeChoice { Light, Dark, FollowWindows }

public enum PageViewMode { PageWidth, FullWidth }

/// <summary>
/// Everything the user can change (Section 6.2), saved to
/// <c>data/settings.json</c>. One small file, source-generated JSON, no
/// reflection, so loading it before the first frame costs almost nothing.
/// </summary>
public sealed record Settings
{
    // Appearance
    public ThemeChoice Theme { get; init; } = ThemeChoice.FollowWindows;
    public bool DarkPaper { get; init; }
    public PageViewMode PageView { get; init; } = PageViewMode.PageWidth;
    public double Zoom { get; init; } = 1.0;
    public bool ShowFormattingMarks { get; init; }
    public bool ShowStatusBar { get; init; } = true;
    public bool ShowToolbarRow1 { get; init; } = true;
    public bool ShowToolbarRow2 { get; init; } = true;

    // Typing defaults
    public string DefaultFontFamily { get; init; } = "Calibri";
    public double DefaultFontSizePt { get; init; } = 11;
    public string DefaultParagraphStyle { get; init; } = "Normal";

    // Fonts
    /// <summary>Draw each font name in its own font in the picker (Section 2.1).</summary>
    public bool PreviewFontNamesInOwnFont { get; init; } = true;

    /// <summary>
    /// Put the fonts a document uses inside it when saving as .docx or .odt
    /// (Section 7.4).
    /// </summary>
    /// <remarks>
    /// Off by default, like AutoSave and for the same kind of reason. Turning
    /// it on copies somebody else's font file into a document that may then
    /// be sent anywhere, which is a decision about a licence rather than
    /// about a file format, and not one to make on the user's behalf. Only
    /// fonts from the <c>fonts/</c> folder whose own fsType permits it are
    /// ever embedded, and the ones left behind are named.
    /// </remarks>
    public bool EmbedFontsOnSave { get; init; }

    // Spell check
    public bool SpellCheckEnabled { get; init; } = true;
    public string SpellCheckLanguage { get; init; } = "en-US";

    /// <summary>
    /// Leave spell check off on a document longer than this many characters.
    /// Zero, the default, means no limit.
    /// </summary>
    /// <remarks>
    /// Section 6.11 asked for this switch in case checking a 300-page document
    /// made typing lag. It was measured in Phase 7 and it does not: at 300
    /// pages a keystroke settles in 18.7 ms with spell check on and 18.9 ms
    /// with it off. What is slow at that size is WPF's rich text control
    /// itself, and switching spell check off would cost a feature and fix
    /// nothing. So the switch is here for anyone who wants it, and the default
    /// leaves spell check on at every size.
    /// </remarks>
    public int SpellCheckMaxCharacters { get; init; }

    // Crash recovery (always on) and AutoSave (opt-in) - Section 6.13

    /// <summary>How often every open document is copied for recovery.</summary>
    /// <remarks>
    /// Section 6.13 asks for minutes, with a default of 2 and a range of 1 to
    /// 30. This field is in seconds, which is finer than the blueprint asks
    /// for, and the floor is 15 seconds rather than 60: a recovery write is a
    /// walk and a small JSON file, so someone who would rather lose fifteen
    /// seconds of work than a minute of it should be able to say so. The
    /// default is the blueprint's two minutes.
    /// </remarks>
    public int RecoveryIntervalSeconds { get; init; } = 120;

    public bool AutoSaveEnabled { get; init; }
    public int AutoSaveIntervalSeconds { get; init; } = 120;
    public bool AutoSaveOnFocusLoss { get; init; } = true;
    public bool KeepBakFile { get; init; } = true;

    // Files

    /// <summary>
    /// One running copy owns the window, and a second launch hands it the
    /// files (Section 6.15).
    /// </summary>
    public bool SingleInstance { get; init; } = true;

    public bool RestoreLastSession { get; init; } = true;
    public int RecentFilesCount { get; init; } = 10;
    public bool TxtWriteBom { get; init; }
    public long MaxOpenFileBytes { get; init; } = 200L * 1024 * 1024;

    /// <summary>
    /// The characters picked in the Special Character dialog lately, newest
    /// first (Section 8.1).
    /// </summary>
    /// <remarks>
    /// A list of strings rather than of characters, because a character the
    /// dialog offers may be a surrogate pair, and because
    /// <c>System.Text.Json</c> writes a char as a one-letter string anyway.
    /// IReadOnlyList is safe to read back, unlike the IReadOnlySet that Phase
    /// 8 found in the IR; there is a test for that in PlatformTests either
    /// way, because being sure costs one test and being wrong cost a phase.
    /// </remarks>
    public IReadOnlyList<string> RecentCharacters { get; init; } = [];

    /// <summary>Per-format "don't warn me again" flags for lossy saves (Section 7.1).</summary>
    public IReadOnlyDictionary<string, bool> SuppressSaveWarning { get; init; }
        = new Dictionary<string, bool>();

    // Window placement - restored only if it lands on a connected monitor.
    public double? WindowLeft { get; init; }
    public double? WindowTop { get; init; }
    public double? WindowWidth { get; init; }
    public double? WindowHeight { get; init; }
    public bool WindowMaximized { get; init; }

    /// <summary>
    /// The ranges the numeric settings have to be inside, in the one place
    /// that both <see cref="Checked"/> and the consumers can see them.
    /// </summary>
    /// <remarks>
    /// The bounds already existed, as constants on <c>AutoSave</c>,
    /// <c>Recovery</c> and <c>EditorView</c> in the App project, with the
    /// Preferences dialog's own literals beside them. Core cannot reference
    /// those, and a clamp here with numbers of its own would have been a
    /// second opinion about the same range - the shape of defect this audit
    /// found repeatedly. They live here and the App constants point at them,
    /// which is what was done for <c>MinSizePt</c> in IA-006.
    /// </remarks>
    public const int MinIntervalSeconds = 15;

    /// <summary>See <see cref="MinIntervalSeconds"/>.</summary>
    public const int MaxIntervalSeconds = 30 * 60;

    /// <summary>
    /// The most the menu can be asked to show. It matches the number
    /// RecentFiles keeps on disk: the Preferences dialog used to accept 40
    /// while the list kept 20, so a setting above 20 silently did less than it
    /// said (IA-042, second sighting).
    /// </summary>
    public const int MaxRecentFilesCount = 20;

    /// <summary>See <see cref="MinIntervalSeconds"/>.</summary>
    public const double MinZoom = 0.5;

    /// <summary>See <see cref="MinIntervalSeconds"/>.</summary>
    public const double MaxZoom = 4.0;

    /// <summary>See <see cref="MinIntervalSeconds"/>. One megabyte.</summary>
    public const long MinOpenFileBytes = 1024L * 1024;

    /// <summary>See <see cref="MinIntervalSeconds"/>. Two gigabytes.</summary>
    public const long MaxOpenFileBytesAllowed = 2048L * 1024 * 1024;

    /// <summary>
    /// This, with every numeric field brought inside the range its consumer can
    /// use.
    /// </summary>
    /// <remarks>
    /// <c>settings.json</c> is a file the user is invited to edit, so every
    /// number in it arrives from outside the program. The consumers clamp,
    /// which is the right place for it, and all but one of them did - the
    /// editor's <c>ApplyDefaults</c> checked the style sheet's size and then
    /// fell back to <c>DefaultFontSizePt</c> unchecked, so
    /// <c>"defaultFontSizePt": 0</c> plus a Normal style with no positive size
    /// gave WPF a <c>FontSize</c> of 0 during window construction, which it
    /// rejects (IA-072). Clamped once, here, so the per-consumer clamps are
    /// belt-and-braces rather than load-bearing.
    /// <para>
    /// Applied on <see cref="Load"/> only. A <see cref="Settings"/> built in
    /// code is the program's own and is left alone, which is also what keeps
    /// this off the startup path for a first run with no file.
    /// </para>
    /// <para>
    /// NaN and infinity need no handling: JSON cannot express them, and an
    /// out-of-range literal makes <c>Deserialize</c> throw <c>JsonException</c>,
    /// which <see cref="Load"/>'s filter already turns into defaults. That is
    /// the serializer covering them rather than this code, which is worth
    /// knowing deliberately.
    /// </para>
    /// </remarks>
    public Settings Checked() => this with
    {
        Zoom = Math.Clamp(Zoom, MinZoom, MaxZoom),
        DefaultFontSizePt = Math.Clamp(
            DefaultFontSizePt, Model.StyleSheet.MinSizePt, Model.StyleSheet.MaxSizePt),
        RecoveryIntervalSeconds = Math.Clamp(
            RecoveryIntervalSeconds, MinIntervalSeconds, MaxIntervalSeconds),
        AutoSaveIntervalSeconds = Math.Clamp(
            AutoSaveIntervalSeconds, MinIntervalSeconds, MaxIntervalSeconds),
        RecentFilesCount = Math.Clamp(RecentFilesCount, 0, MaxRecentFilesCount),
        SpellCheckMaxCharacters = Math.Max(0, SpellCheckMaxCharacters),
        MaxOpenFileBytes = Math.Clamp(MaxOpenFileBytes, MinOpenFileBytes, MaxOpenFileBytesAllowed),
    };

    /// <summary>Loads settings, or returns defaults when the file is missing or damaged.</summary>
    public static Settings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new Settings();
            }

            using var stream = File.OpenRead(path);
            return (JsonSerializer.Deserialize(stream, SettingsJson.Default.Settings)
                    ?? new Settings())
                .Checked();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn($"settings.json could not be read; using defaults ({ex.GetType().Name})");
            return new Settings();
        }
    }

    /// <summary>
    /// Writes settings atomically (Section 6.14). Callers debounce by 500 ms and
    /// also save on exit.
    /// </summary>
    public void Save(string path)
    {
        try
        {
            var json = JsonSerializer.Serialize(this, SettingsJson.Default.Settings);

            // The temp name carries a GUID rather than being a fixed ".tmp":
            // two copies of the app exiting at the same moment would otherwise
            // collide on it and one of them would lose its settings. That is
            // not hypothetical - it showed up the first time build.ps1 ran five
            // --measure-startup launches without waiting between them.
            var temp = $"{path}.{Guid.NewGuid():N}.tmp";

            try
            {
                // Flushed to the disk before the swap, not just to the OS's
                // write cache. The doc comment on this method says "atomically"
                // and File.WriteAllText does not get there on its own: a power
                // loss just after the move could leave a settings.json of zero
                // length, which is worse than the old one - the file that was
                // being protected is gone and the replacement is empty.
                using (var stream = new FileStream(
                           temp,
                           new FileStreamOptions
                           {
                               Mode = FileMode.CreateNew,
                               Access = FileAccess.Write,
                               Share = FileShare.None,
                           }))
                {
                    var bytes = System.Text.Encoding.UTF8.GetBytes(json);

                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(flushToDisk: true);
                }

                File.Move(temp, path, overwrite: true);
            }
            catch
            {
                // The temp used to be left behind whenever the move failed,
                // accumulating one file per failed exit beside the user's
                // settings.
                try
                {
                    File.Delete(temp);
                }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    // The outer handler reports the real failure; a stray .tmp
                    // is not worth a second complaint.
                }

                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"settings.json could not be written ({ex.GetType().Name})");
        }
    }
}

/// <summary>Source-generated JSON context: no reflection at startup.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Settings))]
public partial class SettingsJson : JsonSerializerContext;
