using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using ScratchpadLite.Core.Fonts;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.App.Fonts;

/// <summary>
/// Turns what Core prepared into WPF FontFamily objects, and is the only
/// place that knows how a cached font file becomes a usable family
/// (Section 6.6).
///
/// Startup order (Section 4.3): nothing here runs before the first frame.
/// Right after it, a background task reads the font index, registers every
/// cached font, then checks the font folder for new, changed and removed
/// files and processes only those, raising FontsChanged when it finishes.
/// The Windows font list is fetched when the picker first opens or at idle
/// priority, whichever comes first.
/// </summary>
/// <remarks>
/// The two things to keep true here:
/// <list type="bullet">
///   <item>
///     <b>Registering a family opens no font file.</b> The family name comes
///     out of the index and goes into a <see cref="FontFamily"/> as a URI plus
///     a name; WPF reads the file only when text is actually drawn in it. That
///     is what makes a folder of 500 fonts cost nothing at startup.
///   </item>
///   <item>
///     <b>Nothing here is called before the first frame.</b> Section 2.1 says
///     so, and it is the single largest piece of work the app can be tricked
///     into doing early.
///   </item>
/// </list>
/// </remarks>
internal static class FontRegistry
{
    /// <summary>At most one picker rebuild per second while fonts are preparing (Section 6.7).</summary>
    private static readonly TimeSpan ChangeBatch = TimeSpan.FromSeconds(1);

    /// <summary>How long to wait after a font folder change before acting (Section 6.6.7).</summary>
    private static readonly TimeSpan WatcherDebounce = TimeSpan.FromSeconds(1);

    private static readonly TaskCompletionSource IndexLoaded =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static readonly Lock Gate = new();

    /// <summary>Family name to the family built from the cache. Guarded by <see cref="Gate"/>.</summary>
    private static readonly Dictionary<string, FontFamily> FolderFamilies =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Fonts that came inside a document, per document (Section 7.4). Guarded
    /// by <see cref="Gate"/>.
    /// </summary>
    /// <remarks>
    /// Kept apart from <see cref="FolderFamilies"/> rather than merged into
    /// it, for two reasons. Two documents can embed different fonts under the
    /// same family name, and whichever was opened second would otherwise take
    /// the name for both. And an embedded font belongs to the document it
    /// came in: it is not something the user installed, so it does not appear
    /// in the font picker and cannot be applied to anything else.
    /// </remarks>
    private static readonly Dictionary<Guid, Dictionary<string, FontFamily>> EmbeddedFamilies = [];

    private static readonly List<string> RecentlyUsed = [];

    private static HashSet<string>? _windowsFamilies;
    private static FontIndex _index = new();
    private static FileSystemWatcher? _watcher;
    private static CancellationTokenSource? _work;
    private static Timer? _debounce;
    private static DateTime _lastChangeRaised = DateTime.MinValue;
    private static bool _changePending;

    /// <summary>Completes once the font index has been read, in milliseconds.</summary>
    internal static Task IndexReady => IndexLoaded.Task;

    /// <summary>Raised on the UI thread when the folder check adds or changes families.</summary>
    internal static event EventHandler? FontsChanged;

    /// <summary>Raised on the UI thread while fonts are being prepared.</summary>
    internal static event EventHandler<FontPreparer.Progress>? PreparationProgress;

    /// <summary>The index, for the Font Report. Its rows are read, never edited.</summary>
    internal static FontIndex Index => _index;

    /// <summary>The family used when a document asks for something unavailable.</summary>
    internal static string DefaultFamily { get; set; } = "Calibri";

    /// <summary>Starts the background index load and folder check (after the first frame).</summary>
    internal static void StartBackgroundPreparation()
    {
        var work = StartWork();

        // Below normal, so preparing 500 fonts cannot make typing stutter.
        var thread = new Thread(() => Run(work.Token))
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "font preparation",
        };

        thread.Start();
    }

    /// <summary>Re-runs the folder check for Tools, Reload Fonts.</summary>
    internal static void Reload()
    {
        if (!IndexLoaded.Task.IsCompleted)
        {
            return;        // the first pass has not finished; it will pick this up
        }

        var work = StartWork();

        var thread = new Thread(() => CheckFolder(work.Token))
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "font reload",
        };

        thread.Start();
    }

    /// <summary>
    /// Takes over as the current preparation pass, telling whatever was running
    /// before to stop.
    /// </summary>
    /// <remarks>
    /// Both callers used to assign <c>_work</c> straight over the top, which
    /// left the previous thread running: Tools, Reload Fonts during the first
    /// pass, or the folder watcher firing twice, put two passes on one
    /// unsynchronised index, each rewriting it and each saving it.
    /// <para>
    /// Cancelled but deliberately NOT disposed. The thread being cancelled is
    /// still reading its token, and a disposed source makes that an
    /// ObjectDisposedException on a background thread - trading a race for a
    /// crash. The sources are a handful per session and go with the process.
    /// </para>
    /// </remarks>
    private static CancellationTokenSource StartWork()
    {
        var work = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _work, work);

        previous?.Cancel();

        return work;
    }

    internal static void Stop()
    {
        _work?.Cancel();
        _debounce?.Dispose();
        _watcher?.Dispose();
        _watcher = null;
    }

    private static void Run(CancellationToken ct)
    {
        try
        {
            LoadIndexAndRegister(ct);
        }
        catch (OperationCanceledException)
        {
            // Shutdown, or a second font-folder change superseding this pass.
            // This used to fall into the catch below, so closing the program
            // during the font pass wrote "the font index could not be loaded"
            // to the log as an error - the one line a user looking for a real
            // fault would stop at (IA-115).
            Log.Debug("the font pass was cancelled");
        }
        catch (Exception ex)
        {
            Log.Error("the font index could not be loaded", ex);
        }
        finally
        {
            // Always completed, even on failure: anything waiting on this must
            // not wait forever because a font file was broken.
            IndexLoaded.TrySetResult();
        }

        if (ct.IsCancellationRequested)
        {
            return;
        }

        CheckFolder(ct);
        StartWatching();
    }

    /// <summary>
    /// Step 1 of Section 6.6.1: register every cached font straight from the
    /// stored names, opening nothing.
    /// </summary>
    private static void LoadIndexAndRegister(CancellationToken ct)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();

        _index = FontIndex.Load(AppPaths.FontIndexFile);

        var registered = 0;

        foreach (var entry in _index.Usable())
        {
            ct.ThrowIfCancellationRequested();

            if (Register(entry))
            {
                registered++;
            }
        }

        Log.Info(
            $"font index: {registered} families registered from {_index.Entries.Count} entries "
            + $"in {started.ElapsedMilliseconds} ms");

        if (registered > 0)
        {
            RaiseChanged(force: true);
        }
    }

    private static void CheckFolder(CancellationToken ct)
    {
        try
        {
            var result = FontPreparer.CheckFolder(
                AppPaths.FontDir,
                _index,
                onProgress: progress => OnUi(() => PreparationProgress?.Invoke(null, progress)),
                onFamiliesReady: entry =>
                {
                    if (Register(entry))
                    {
                        RaiseChanged(force: false);
                    }
                },
                ct);

            _index.Save(AppPaths.FontIndexFile);

            if (result.AnythingChanged)
            {
                RaiseChanged(force: true);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down, or a reload superseded this pass.
        }
        catch (Exception ex)
        {
            Log.Error("the font folder check failed", ex);
        }
    }

    /// <summary>
    /// Builds a <see cref="FontFamily"/> for one index entry without opening
    /// the file.
    /// </summary>
    /// <remarks>
    /// The URI form matters and is easy to get wrong: a base URI pointing at
    /// the cache folder, with a trailing slash, and a family string of
    /// "./file.ttf#Family Name". Written any other way WPF either throws or
    /// silently falls back to the default font, which looks like the font
    /// failing to load rather than the URI being wrong.
    /// </remarks>
    private static bool Register(FontIndex.Entry entry)
    {
        if (!entry.IsUsable)
        {
            return false;
        }

        var added = false;

        try
        {
            var baseUri = new Uri(AppPaths.FontCacheDir.TrimEnd('\\', '/') + Path.DirectorySeparatorChar);

            foreach (var family in entry.Families)
            {
                var fontFamily = new FontFamily(baseUri, $"./{entry.CachedFile}#{family}");

                lock (Gate)
                {
                    // First one wins, so a duplicate left in the index cannot
                    // replace the copy that was kept.
                    added |= FolderFamilies.TryAdd(family, fontFamily);
                }
            }
        }
        catch (Exception ex) when (ex is UriFormatException or ArgumentException)
        {
            Log.Warn($"{entry.SourcePath} could not be registered: {ex.Message}");
        }

        return added;
    }

    /// <summary>
    /// Makes a document's own embedded fonts resolvable while it is open
    /// (Section 7.4), and says how many faces WPF accepted.
    /// </summary>
    /// <remarks>
    /// The files have already been unpacked into the font cache by
    /// <see cref="FontEmbedding.Unpack"/>. WPF loads a family from a folder
    /// URI with the family name as the fragment, the same way the font folder
    /// is loaded, and holds the file open for as long as the family lives -
    /// which is why the unpacked folder is tidied at the next launch rather
    /// than when the tab closes.
    /// </remarks>
    internal static int UseEmbedded(Guid documentId, IEnumerable<(EmbeddedFont Font, string Path)> unpacked)
    {
        ArgumentNullException.ThrowIfNull(unpacked);

        var loaded = 0;

        foreach (var (font, path) in unpacked)
        {
            try
            {
                var folder = Path.GetDirectoryName(path);

                if (string.IsNullOrEmpty(folder))
                {
                    continue;
                }

                var family = new FontFamily(
                    new Uri(folder + Path.DirectorySeparatorChar), $"./{Path.GetFileName(path)}#{font.Family}");

                // Asking for the typefaces is what makes WPF open the file, so
                // a font that cannot be loaded is found now rather than as
                // blank text later.
                if (family.GetTypefaces().Count == 0)
                {
                    Log.Warn($"the embedded font {font.Family} ({font.Face}) has no typefaces");

                    continue;
                }

                lock (Gate)
                {
                    if (!EmbeddedFamilies.TryGetValue(documentId, out var families))
                    {
                        families = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
                        EmbeddedFamilies[documentId] = families;
                    }

                    // The regular face names the family; the others are found
                    // through it by weight and slant, as WPF does for any
                    // family in a folder.
                    families.TryAdd(font.Family, family);
                }

                loaded++;
            }
            catch (Exception ex) when (ex is IOException or UriFormatException
                                          or ArgumentException or NotSupportedException)
            {
                Log.Warn($"the embedded font {font.Family} could not be registered: {ex.Message}");
            }
        }

        return loaded;
    }

    /// <summary>Forgets a document's embedded fonts when its tab closes.</summary>
    /// <remarks>
    /// WPF will not release the files until the process ends, so this only
    /// stops the names resolving; the folder goes at the next launch.
    /// </remarks>
    internal static void ForgetEmbedded(Guid documentId)
    {
        lock (Gate)
        {
            EmbeddedFamilies.Remove(documentId);
        }
    }

    /// <summary>True when this document brought fonts of its own.</summary>
    internal static bool HasEmbedded(Guid documentId)
    {
        lock (Gate)
        {
            return EmbeddedFamilies.ContainsKey(documentId);
        }
    }

    /// <summary>
    /// A family name to a WPF family, falling back through Substitutions.
    /// </summary>
    /// <remarks>
    /// <para>A font-folder font wins over a Windows font of the same name
    /// (Section 6.6.7), because the user put it there on purpose.</para>
    ///
    /// <para>A font the document brought with it wins over both, but only for
    /// that document (Section 7.4). That is the order the user expects: a
    /// document that carries its own font should look the same here as it did
    /// where it was written, even on a PC that happens to have a different
    /// font of the same name.</para>
    /// </remarks>
    /// <param name="documentId">
    /// The document being built, if any, so its own embedded fonts are
    /// considered. Null means a document with none, or a question being asked
    /// outside any document.
    /// </param>
    internal static FontFamily Resolve(string familyName, Guid? documentId = null)
    {
        if (!string.IsNullOrWhiteSpace(familyName))
        {
            var name = familyName.Trim();

            lock (Gate)
            {
                if (documentId is { } id
                    && EmbeddedFamilies.TryGetValue(id, out var embedded)
                    && embedded.TryGetValue(name, out var embeddedFont))
                {
                    return embeddedFont;
                }

                if (FolderFamilies.TryGetValue(name, out var folderFont))
                {
                    return folderFont;
                }
            }

            if (WindowsFamilies().Contains(name))
            {
                return Installed(name);
            }

            if (Substitutions.Resolve(name, Available()) is { } substitute)
            {
                return Installed(substitute);
            }
        }

        return Installed(DefaultFamily);
    }

    /// <summary>
    /// A <see cref="FontFamily"/> for an installed font, kept rather than
    /// rebuilt.
    /// </summary>
    /// <remarks>
    /// <c>FlowBuilder</c> calls <see cref="Resolve"/> once per run, so opening
    /// a document with ten thousand runs allocated ten thousand
    /// <c>FontFamily</c> objects for what is almost always the same handful of
    /// names (IA-115). A <c>FontFamily</c> is immutable once constructed and
    /// is safe to share across the two or three families a document uses.
    /// <para>
    /// Not a cache of everything: it is keyed on the names documents actually
    /// ask for, which is small, and it holds no file handles - the heavy
    /// object is the <c>GlyphTypeface</c> WPF loads behind the name, and WPF
    /// caches that itself.
    /// </para>
    /// </remarks>
    private static FontFamily Installed(string name) =>
        InstalledByName.GetOrAdd(name, static n => new FontFamily(n));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, FontFamily>
        InstalledByName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The font-folder family with this name, without touching the Windows
    /// font list.
    /// </summary>
    /// <remarks>
    /// Exists for the one caller that must not pay for enumerating the
    /// installed fonts: the editor's default font is applied before the first
    /// frame, and re-applied once the folder check has run in case the default
    /// is a font from <c>fonts/</c> rather than an installed one.
    /// </remarks>
    internal static bool TryFolderFamily(string familyName, out FontFamily family)
    {
        lock (Gate)
        {
            return FolderFamilies.TryGetValue(familyName?.Trim() ?? "", out family!);
        }
    }

    /// <summary>True when the name is a font this machine can actually show.</summary>
    internal static bool IsAvailable(string familyName)
    {
        if (string.IsNullOrWhiteSpace(familyName))
        {
            return false;
        }

        var name = familyName.Trim();

        lock (Gate)
        {
            if (FolderFamilies.ContainsKey(name))
            {
                return true;
            }
        }

        return WindowsFamilies().Contains(name);
    }

    /// <summary>Every family the picker shows: Windows fonts plus the font folder.</summary>
    internal static IReadOnlyList<string> AllFamilies =>
        FolderFamilyNames()
            .Concat(WindowsFamilies())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>The font folder's families, which the picker shows in their own group.</summary>
    internal static IReadOnlyList<string> FolderFamilyNames()
    {
        lock (Gate)
        {
            return FolderFamilies.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    /// <summary>The last eight families used, newest first (Section 6.7).</summary>
    internal static IReadOnlyList<string> Recent()
    {
        lock (Gate)
        {
            return RecentlyUsed.ToList();
        }
    }

    /// <summary>
    /// Empties the recent list. For a test that fills it, so the ten
    /// <c>Font N</c> entries it adds do not sit in process-wide state for the
    /// rest of the run (IA-196).
    /// </summary>
    /// <remarks>
    /// Deliberately a method here rather than reflection in the test: the list
    /// is <c>private static readonly</c> behind <see cref="Gate"/>, and a test
    /// reaching past that would be a second way to mutate it with none of the
    /// locking.
    /// </remarks>
    internal static void ForgetRecent()
    {
        lock (Gate)
        {
            RecentlyUsed.Clear();
        }
    }

    internal static void NoteUsed(string familyName)
    {
        if (string.IsNullOrWhiteSpace(familyName))
        {
            return;
        }

        lock (Gate)
        {
            RecentlyUsed.RemoveAll(n => string.Equals(n, familyName, StringComparison.OrdinalIgnoreCase));
            RecentlyUsed.Insert(0, familyName);

            if (RecentlyUsed.Count > 8)
            {
                RecentlyUsed.RemoveRange(8, RecentlyUsed.Count - 8);
            }
        }
    }

    /// <summary>
    /// Whether a family can draw the Latin alphabet, so the picker knows
    /// whether to show the name in the font itself (Section 6.7).
    /// </summary>
    /// <remarks>
    /// For a font-folder font the answer is already in the index, worked out
    /// when the file was prepared, so this opens nothing. For a Windows font
    /// it is worked out on first ask and remembered for the session.
    /// </remarks>
    internal static bool HasLatinLetters(string familyName)
    {
        foreach (var entry in _index.Usable())
        {
            if (entry.Families.Contains(familyName, StringComparer.OrdinalIgnoreCase))
            {
                return entry.HasLatinLetters;
            }
        }

        return LatinByFamily.GetOrAdd(familyName, ProbeLatin);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> LatinByFamily =
        new(StringComparer.OrdinalIgnoreCase);

    private static bool ProbeLatin(string familyName)
    {
        try
        {
            foreach (var typeface in new FontFamily(familyName).GetTypefaces())
            {
                if (!typeface.TryGetGlyphTypeface(out var glyphTypeface))
                {
                    continue;
                }

                return glyphTypeface.CharacterToGlyphMap.ContainsKey('A')
                       && glyphTypeface.CharacterToGlyphMap.ContainsKey('a');
            }
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException)
        {
            // A font that will not open cannot preview itself; the picker falls
            // back to the UI font, which is the right answer anyway.
            Log.Debug($"could not read {familyName}: {ex.Message}");
        }

        return false;
    }

    /// <summary>
    /// The Windows font list, fetched on first use (Section 2.1) and then kept.
    /// </summary>
    /// <remarks>
    /// The fast path reads through <see cref="Volatile.Read{T}"/> and the
    /// publish writes through <see cref="Volatile.Write{T}"/> (IA-115). This
    /// was plain double-checked locking on a plain field: correct on x64,
    /// where stores are not reordered, and on ARM64 a reader outside the lock
    /// could see the reference before the <c>HashSet</c> it points at was
    /// finished being built. A Surface is a plausible machine for a portable
    /// program, and the failure would be a crash or a silently empty font
    /// list on one machine in a thousand launches.
    /// </remarks>
    internal static HashSet<string> WindowsFamilies()
    {
        if (Volatile.Read(ref _windowsFamilies) is { } cached)
        {
            return cached;
        }

        lock (Gate)
        {
            if (_windowsFamilies is { } already)
            {
                return already;
            }

            var started = System.Diagnostics.Stopwatch.StartNew();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var family in System.Windows.Media.Fonts.SystemFontFamilies)
            {
                names.Add(DisplayName(family));
            }

            Log.Info($"Windows font list: {names.Count} families in {started.ElapsedMilliseconds} ms");

            Volatile.Write(ref _windowsFamilies, names);

            return names;
        }
    }

    /// <summary>The English name of a family, or whatever name it does have.</summary>
    internal static string DisplayName(FontFamily family)
    {
        ArgumentNullException.ThrowIfNull(family);

        if (family.FamilyNames.TryGetValue(XmlLanguage.GetLanguage("en-us"), out var english))
        {
            return english;
        }

        return family.FamilyNames.Count > 0 ? family.FamilyNames.Values.First() : family.Source;
    }

    /// <summary>
    /// The families named by a document that this machine cannot show and has
    /// no substitute for (Section 6.6).
    /// </summary>
    internal static IReadOnlyList<string> MissingFrom(IEnumerable<string> requested)
    {
        ArgumentNullException.ThrowIfNull(requested);

        var available = Available();

        return requested
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Where(name => !IsAvailable(name) && Substitutions.Resolve(name, available) is null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static HashSet<string> Available()
    {
        var available = new HashSet<string>(WindowsFamilies(), StringComparer.OrdinalIgnoreCase);

        lock (Gate)
        {
            foreach (var name in FolderFamilies.Keys)
            {
                available.Add(name);
            }
        }

        return available;
    }

    /// <summary>
    /// A FileSystemWatcher on the font folder, created after the first frame
    /// (Section 6.6.7).
    /// </summary>
    private static void StartWatching()
    {
        if (_watcher is not null)
        {
            return;
        }

        try
        {
            var watcher = new FileSystemWatcher(AppPaths.EnsureFontDir())
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };

            watcher.Created += OnFolderChanged;
            watcher.Deleted += OnFolderChanged;
            watcher.Changed += OnFolderChanged;
            watcher.Renamed += OnFolderChanged;

            // Dropping 200 fonts in at once raises hundreds of events, and the
            // buffer overflowing is normal rather than an error - the debounced
            // rescan finds everything either way.
            watcher.Error += (_, e) => Log.Debug($"font folder watcher: {e.GetException().Message}");

            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"the font folder cannot be watched: {ex.Message}");
        }
    }

    private static void OnFolderChanged(object sender, FileSystemEventArgs e)
    {
        // Copying a font raises Created then several Changed events, and a
        // whole folder raises hundreds, so the rescan waits for quiet.
        lock (Gate)
        {
            _debounce?.Dispose();
            _debounce = new Timer(_ => Reload(), null, WatcherDebounce, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// Raises FontsChanged on the UI thread, at most once a second unless
    /// forced (Section 6.7).
    /// </summary>
    private static void RaiseChanged(bool force)
    {
        lock (Gate)
        {
            if (!force)
            {
                if (_changePending)
                {
                    return;
                }

                var since = DateTime.UtcNow - _lastChangeRaised;
                if (since < ChangeBatch)
                {
                    _changePending = true;

                    // The continuation catches its own throw (IA-115). It was
                    // discarded with `_ =`, so anything RaiseChanged threw
                    // became an unobserved task exception - reaching
                    // App.OnUnobservedTaskException, which is the handler that
                    // exists to notice this pattern rather than to be part of
                    // it.
                    _ = Task.Delay(ChangeBatch - since).ContinueWith(
                        _ =>
                        {
                            try
                            {
                                RaiseChanged(force: true);
                            }
                            catch (Exception ex)
                            {
                                Log.Error("the fonts-changed notification failed", ex);
                            }
                        },
                        TaskScheduler.Default);

                    return;
                }
            }

            _changePending = false;
            _lastChangeRaised = DateTime.UtcNow;
        }

        OnUi(() => FontsChanged?.Invoke(null, EventArgs.Empty));
    }

    /// <summary>
    /// Runs a UI callback on the UI thread, or not at all.
    /// </summary>
    /// <remarks>
    /// The "or not at all" is the point. This used to fall back to running the
    /// action inline when there was no Application - which is the state during
    /// <c>--measure-startup</c>, because that shuts down at the first frame. The
    /// callback then touched the status bar from the preparation thread, threw
    /// "the calling thread cannot access this object", and took the whole
    /// folder check down with it: the index was never saved, so every
    /// measurement run re-prepared the entire font folder from scratch.
    /// <para>
    /// There is no sensible inline fallback for a UI update. If there is no UI,
    /// there is nothing to tell.
    /// </para>
    /// </remarks>
    private static void OnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            return;
        }

        if (dispatcher.CheckAccess())
        {
            action();
            return;
        }

        try
        {
            dispatcher.BeginInvoke(action, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (TaskCanceledException)
        {
            // The dispatcher shut down between the check and the post. Normal
            // at exit.
        }
    }

    // OnFontsChanged used to be here: a public way to raise FontsChanged with
    // no dispatcher marshalling, called by nothing (IA-111). It was worse than
    // dead - RaiseChanged and OnUi a few hundred lines up go to some trouble
    // to marshal exactly this event, because this file has already been bitten
    // once by raising a UI-bound event off a background thread, and the first
    // caller of this one would have been bitten again.
}
