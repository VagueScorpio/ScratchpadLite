using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchpadLite.App.Services;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.App.Fonts;

/// <summary>
/// Which fonts the user picks, and how often: the "Recently used" and
/// "Commonly used" groups at the top of the font picker.
/// </summary>
/// <remarks>
/// Kept in a file of its own rather than in <c>settings.json</c>, because
/// settings are read before the first frame and nothing may be added to that
/// path (Section 2.1). This is read the first time the picker is opened or a
/// font is picked, whichever is first.
/// <para>
/// Until v1.18 the recent list lived in <c>FontRegistry</c>, in memory only, so
/// it was empty at every launch.
/// </para>
/// </remarks>
internal static class FontUsage
{
    /// <summary>How many "Recently used" shows (Section 6.7).</summary>
    internal const int RecentLimit = 8;

    /// <summary>How many "Commonly used" shows.</summary>
    internal const int CommonLimit = 6;

    /// <summary>
    /// How many families the file remembers. More than are shown, so a font
    /// that drops out of the recent list still has its count.
    /// </summary>
    private const int Keep = 40;

    /// <summary>
    /// Picks before a font counts as commonly used. One pick is a font somebody
    /// tried.
    /// </summary>
    private const int CommonFrom = 2;

    /// <summary>
    /// What "Commonly used" is topped up with while there is little history,
    /// so it is useful on the first day. The everyday fonts Windows and Office
    /// come with; any this PC does not have are left out.
    /// </summary>
    private static readonly string[] Everyday =
    [
        "Calibri", "Arial", "Times New Roman", "Cambria", "Georgia", "Verdana",
        "Segoe UI", "Courier New", "Tahoma", "Consolas",
    ];

    private static readonly Lock Gate = new();

    /// <summary>Newest first. Null until the file has been read. Guarded by <see cref="Gate"/>.</summary>
    private static List<Entry>? _entries;

    /// <summary>
    /// Goes up with every pick, so the picker can tell whether the rows it
    /// built are out of date.
    /// </summary>
    internal static int Version { get; private set; }

    /// <summary>The last eight families picked that this PC can show, newest first.</summary>
    internal static IReadOnlyList<string> Recent(Func<string, bool> isAvailable)
    {
        lock (Gate)
        {
            return RecentOf(isAvailable);
        }
    }

    /// <summary>
    /// The families picked most often, then the everyday ones, leaving out
    /// anything already under <see cref="Recent"/>.
    /// </summary>
    /// <remarks>
    /// Leaving those out is what makes the second group worth having. The fonts
    /// used most are nearly always among the fonts used last, so without it the
    /// two groups would be the same names twice.
    /// </remarks>
    internal static IReadOnlyList<string> Common(Func<string, bool> isAvailable)
    {
        lock (Gate)
        {
            var recent = RecentOf(isAvailable);

            // OrderBy is stable, so fonts picked equally often stay in the
            // order they were last used.
            return Loaded()
                .Where(e => e.Count >= CommonFrom)
                .OrderByDescending(e => e.Count)
                .Select(e => e.Name)
                .Concat(Everyday)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Except(recent, StringComparer.OrdinalIgnoreCase)
                .Where(isAvailable)
                .Take(CommonLimit)
                .ToList();
        }
    }

    /// <summary>Counts one pick and writes the list.</summary>
    /// <remarks>
    /// Written on every pick rather than at exit, so it survives a crash, as
    /// the recent-files list does. A failure is logged and swallowed: it is not
    /// a reason to stop somebody changing a font.
    /// </remarks>
    internal static void Note(string familyName)
    {
        if (string.IsNullOrWhiteSpace(familyName))
        {
            return;
        }

        var name = familyName.Trim();

        lock (Gate)
        {
            var entries = Loaded();
            var at = entries.FindIndex(e => Same(e.Name, name));
            var count = 1;

            if (at >= 0)
            {
                count = entries[at].Count == int.MaxValue ? int.MaxValue : entries[at].Count + 1;
                entries.RemoveAt(at);
            }

            entries.Insert(0, new Entry(name, count));

            if (entries.Count > Keep)
            {
                entries.RemoveRange(Keep, entries.Count - Keep);
            }

            Version++;
            Save(entries);
        }
    }

    /// <summary>
    /// Drops what is in memory, so the next question reads the file again the
    /// way a new launch does. For the tests.
    /// </summary>
    internal static void Unload()
    {
        lock (Gate)
        {
            _entries = null;
            Version++;
        }
    }

    private static List<string> RecentOf(Func<string, bool> isAvailable) =>
        Loaded().Select(e => e.Name).Where(isAvailable).Take(RecentLimit).ToList();

    private static bool Same(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static List<Entry> Loaded() => _entries ??= Load();

    private static List<Entry> Load()
    {
        try
        {
            if (!File.Exists(AppPaths.FontUsageFile))
            {
                return [];
            }

            using var stream = File.OpenRead(AppPaths.FontUsageFile);
            var read = JsonSerializer.Deserialize(stream, FontUsageJson.Default.ListEntry) ?? [];

            // The file is one the user can edit, so a null row, a missing name
            // and the same font twice are all things it can hold.
            return read
                .Where(e => !string.IsNullOrWhiteSpace(e?.Name))
                .DistinctBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .Take(Keep)
                .ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"the font usage list could not be read: {ex.Message}");
            return [];
        }
    }

    private static void Save(List<Entry> entries)
    {
        try
        {
            FileOps.AtomicWrite(
                AppPaths.FontUsageFile,
                stream => JsonSerializer.Serialize(stream, entries, FontUsageJson.Default.ListEntry),
                keepBak: false);
        }
        catch (Exception ex) when (ex is IOException
                                      or UnauthorizedAccessException
                                      or FileOps.SaveException)
        {
            Log.Warn($"the font usage list could not be written: {ex.Message}");
        }
    }

    /// <summary>One family and how many times it has been picked.</summary>
    internal sealed record Entry(string Name, int Count);
}

/// <summary>Source-generated JSON, so reading the list loads no reflection machinery.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<FontUsage.Entry>))]
internal sealed partial class FontUsageJson : JsonSerializerContext;