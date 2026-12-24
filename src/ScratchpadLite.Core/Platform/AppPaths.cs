namespace ScratchpadLite.Core.Platform;

/// <summary>
/// Where everything lives (Section 6.1).
/// </summary>
/// <remarks>
/// In a single-file app <c>Assembly.Location</c> is empty, so the program folder
/// always comes from <see cref="AppContext.BaseDirectory"/>.
/// <para>
/// Portable mode: <c>data/</c> sits next to the .exe when that folder is
/// writable. When it is not, settings fall back to LocalAppData and
/// <see cref="IsPortable"/> is false so the window can show a one-time notice.
/// </para>
/// </remarks>
public static class AppPaths
{
    public const string FontFolderName = "fonts";
    public const string DataFolderName = "data";

    /// <summary>The folder that holds the .exe.</summary>
    public static string ProgramDir { get; } = AppContext.BaseDirectory;

    /// <summary>
    /// The font folder. Never deleted or overwritten; created empty when
    /// missing. Overridable with <c>--fonts &lt;path&gt;</c>.
    /// </summary>
    /// <remarks>
    /// The README that explains the folder to the user is not written here:
    /// <c>build.ps1</c> copies it into the zip at packaging time, so a user who
    /// deletes it does not get it back. Nothing at runtime writes into this
    /// folder at all, which is what keeps the Section 0 promise that the
    /// user's fonts are only ever read.
    /// </remarks>
    /// <remarks>
    /// A path, and nothing else. The getter used to call
    /// <c>Directory.CreateDirectory</c> on every read, so merely showing the
    /// About window performed a filesystem mutation and one statement in the
    /// Font Report created the folder twice (IA-065). A property whose name
    /// promises a path and which writes to disk reads as safe and is not.
    /// Where the folder genuinely has to exist, call
    /// <see cref="EnsureFontDir"/>.
    /// </remarks>
    public static string FontDir => _fontDirOverride ?? Path.Combine(ProgramDir, FontFolderName);

    /// <summary>
    /// <see cref="FontDir"/>, created if it is not there. For the two callers
    /// that need it present: the folder watcher, which cannot watch a missing
    /// folder, and the "open the font folder" command, where creating it on a
    /// first run is the point.
    /// </summary>
    /// <remarks>
    /// Creating the folder is the only thing this program ever does to it.
    /// Section 0's rule that <c>fonts/</c> is never written, renamed or
    /// deleted is about its contents, and they are only ever read.
    /// </remarks>
    public static string EnsureFontDir()
    {
        var dir = FontDir;
        TryEnsureDir(dir);

        return dir;
    }

    /// <summary>Set by <see cref="Initialize"/>. Empty until then.</summary>
    public static string DataDir { get; private set; } = "";

    public static bool IsPortable { get; private set; }

    private static string? _fontDirOverride;

    /// <summary>
    /// Set by <see cref="OverrideForTests"/>, so a later
    /// <see cref="Initialize"/> cannot point the paths back at the real data
    /// and font folders. Several tests call Initialize themselves.
    /// </summary>
    private static bool _overriddenForTests;

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string StylesFile => Path.Combine(DataDir, "styles.json");
    public static string RecentFilesFile => Path.Combine(DataDir, "recent-files.json");
    public static string FontUsageFile => Path.Combine(DataDir, "font-usage.json");
    public static string UserDictionaryFile => Path.Combine(DataDir, "user-dictionary.lex");
    public static string FontCacheDir => Path.Combine(DataDir, "font_cache");
    public static string FontIndexFile => Path.Combine(FontCacheDir, "index.json");
    public static string RecoveryDir => Path.Combine(DataDir, "recovery");
    public static string LogDir => Path.Combine(DataDir, "logs");

    /// <summary>
    /// Picks the data folder and creates its subfolders. Runs before the first
    /// frame (Section 4.3) and must stay cheap: a few directory probes only.
    /// </summary>
    public static void Initialize()
    {
        if (_overriddenForTests)
        {
            return;     // a test run has already pointed these somewhere safe
        }

        var portable = Path.Combine(ProgramDir, DataFolderName);
        var localAppData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ScratchpadLite");

        if (IsWritable(portable))
        {
            DataDir = portable;
            IsPortable = true;
        }
        else
        {
            DataDir = localAppData;
            IsPortable = false;
        }

        // The subfolders decide too, not just the probe. A program folder that
        // takes a file but refuses a directory left Initialize reporting
        // success with no recovery/, logs/ or font_cache/ (IA-133), which the
        // consumers then each discovered in their own way - logging by writing
        // nothing at all. One fallback, taken here, where there is still
        // somewhere to fall back to.
        if (!EnsureSubfolders() && IsPortable)
        {
            Log.Warn($"portable mode is off: {DataDir} would not take its subfolders");
            DataDir = localAppData;
            IsPortable = false;
            EnsureSubfolders();
        }
    }

    /// <summary>
    /// Creates the three subfolders of <see cref="DataDir"/>. False if any of
    /// them is not there afterwards.
    /// </summary>
    private static bool EnsureSubfolders()
    {
        var ok = TryEnsureDir(DataDir);

        foreach (var sub in new[] { "font_cache", "recovery", "logs" })
        {
            ok &= TryEnsureDir(Path.Combine(DataDir, sub));
        }

        return ok;
    }

    /// <summary>
    /// Applies <c>--fonts &lt;path&gt;</c> (development and tests). A relative
    /// path resolves against <see cref="ProgramDir"/>.
    /// </summary>
    public static void OverrideFontDir(string path)
    {
        _fontDirOverride = Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(ProgramDir, path));
    }

    /// <summary>
    /// Points the data folder and the font folder somewhere disposable, for a
    /// test run (audit IA-055).
    /// </summary>
    /// <remarks>
    /// The suite used to call <see cref="Initialize"/> and then write through
    /// the real paths, so <c>dotnet test</c> edited the developer's own
    /// settings, recent-files list, font cache and index - and created files
    /// inside <c>fonts/</c>, which Section 0 states must never be written to.
    /// What the tests put there happened to be harmless; the rule exists so
    /// that nobody has to check.
    /// <para>
    /// Deliberately explicit rather than detecting a test host: a guess about
    /// where the code is running would be a worse thing to rely on than a call
    /// the test fixture makes on purpose.
    /// </para>
    /// </remarks>
    public static void OverrideForTests(string dataDir, string fontDir)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDir);
        ArgumentException.ThrowIfNullOrEmpty(fontDir);

        DataDir = Path.GetFullPath(dataDir);
        IsPortable = true;
        _overriddenForTests = true;

        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(FontCacheDir);
        Directory.CreateDirectory(RecoveryDir);
        Directory.CreateDirectory(LogDir);

        OverrideFontDir(Path.GetFullPath(fontDir));
    }

    /// <summary>The notice shown when portable mode could not be used.</summary>
    public static string NonPortableNotice =>
        $"Portable mode is off because the program folder is read-only. Settings are stored in {DataDir}.";

    /// <summary>
    /// Creates <paramref name="path"/>, reporting whether it is now there.
    /// </summary>
    /// <remarks>
    /// It used to swallow the failure and return the path regardless, so
    /// <see cref="Initialize"/> reported success while <c>recovery/</c>,
    /// <c>logs/</c> and <c>font_cache/</c> might not exist - and every later
    /// consumer discovered that separately, <see cref="Log"/> by silently
    /// writing nothing (IA-133).
    /// </remarks>
    private static bool TryEnsureDir(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a file can be created in <paramref name="dir"/> <em>now</em>.
    /// </summary>
    /// <remarks>
    /// A point-in-time answer, and deliberately described as one: a USB stick
    /// pulled out, a disk filled or an ACL changed after startup leaves
    /// <see cref="IsPortable"/> true and <see cref="NonPortableNotice"/>
    /// unshown while saves fail one at a time. Surfacing that at the moment a
    /// save fails belongs to the save path, which already reports the failure
    /// to the user; re-probing here would only move the guess.
    /// </remarks>
    private static bool IsWritable(string dir)
    {
        var probe = Path.Combine(dir, $".write-probe-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(probe, []);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }

        // The write is the verdict. Cleaning up is not: a File.Delete that
        // threw used to demote the folder to LocalAppData even though the
        // write had just succeeded, and left the probe file in data/ for good
        // (IA-133).
        try
        {
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Log.Warn($"could not remove the write probe {probe}");
        }

        return true;
    }
}
