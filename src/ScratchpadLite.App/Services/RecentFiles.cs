using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.App.Services;

/// <summary>
/// The File, Open Recent list, kept in the data folder
/// (Section 5.2). Entries that no longer exist are shown greyed and removed
/// when clicked.
/// </summary>
/// <remarks>
/// Written on every open and save, so it survives a crash: a list that is only
/// written at exit is empty exactly when it would have been most useful.
/// Failures are logged and swallowed - a recent-files list that cannot be
/// written is not a reason to stop someone saving their work.
/// </remarks>
internal static class RecentFiles
{
    /// <summary>How many paths the file on disk holds.</summary>
    /// <remarks>
    /// Deliberately above <see cref="Settings.RecentFilesCount"/>, which is how
    /// many the MENU shows: raising the shown count should not have to go and
    /// find paths that were already discarded. Before the audit these were
    /// three separate numbers - a setting of 10 that nothing read, this 20, and
    /// a literal 10 at the one call site - so a user changing the setting got
    /// no effect and two code paths disagreed about the answer.
    /// </remarks>
    private const int Keep = 20;

    internal static IReadOnlyList<string> Load(int max)
    {
        try
        {
            if (!File.Exists(AppPaths.RecentFilesFile))
            {
                return [];
            }

            using var stream = File.OpenRead(AppPaths.RecentFilesFile);
            var list = JsonSerializer.Deserialize(stream, RecentFilesJson.Default.ListString);

            return list is null ? [] : list.Take(max).ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"the recent files list could not be read: {ex.Message}");
            return [];
        }
    }

    internal static void Add(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var full = Path.GetFullPath(path);
            var list = Load(Keep).ToList();

            // Moved to the front rather than added again, so opening the same
            // file twice does not fill the list with one name.
            list.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, full);

            if (list.Count > Keep)
            {
                list.RemoveRange(Keep, list.Count - Keep);
            }

            Save(list);
        }
        catch (Exception ex) when (ex is IOException
                                      or UnauthorizedAccessException
                                      or ArgumentException
                                      or FileOps.SaveException)
        {
            Log.Warn($"the recent files list could not be written: {ex.Message}");
        }
    }

    /// <summary>
    /// Writes the list through the same atomic path the documents use.
    /// </summary>
    /// <remarks>
    /// <see cref="Remove"/> used to call <c>File.WriteAllText</c> straight at
    /// the live file - no temp, no rename - so a crash mid-write left a
    /// truncated or empty list. <see cref="Add"/> did temp-and-rename by hand
    /// with no flush and no cleanup if the move failed, which stranded a
    /// <c>recent-files.json.&lt;guid&gt;.tmp</c> in <c>data/</c> for good
    /// (IA-186). <c>FileOps.AtomicWrite</c> was three files away in the same
    /// folder and does all of it, which is what <c>SessionFiles.Save</c>
    /// already uses.
    /// <para>
    /// This is a list of names rather than anybody's document, which is why
    /// the finding is Medium - but there is no reason for the program to have
    /// two answers to "write a small file safely".
    /// </para>
    /// </remarks>
    private static void Save(List<string> list)
    {
        Directory.CreateDirectory(AppPaths.DataDir);

        FileOps.AtomicWrite(
            AppPaths.RecentFilesFile,
            stream => JsonSerializer.Serialize(stream, list, RecentFilesJson.Default.ListString),
            keepBak: false);
    }

    internal static void Remove(string path)
    {
        try
        {
            var list = Load(Keep).ToList();

            if (list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) == 0)
            {
                return;
            }

            Save(list);
        }
        catch (Exception ex) when (ex is IOException
                                      or UnauthorizedAccessException
                                      or FileOps.SaveException)
        {
            Log.Warn($"the recent files list could not be updated: {ex.Message}");
        }
    }
}

/// <summary>
/// Source-generated JSON, so reading the list loads no reflection machinery
/// (Section 2.1).
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(List<string>))]
internal sealed partial class RecentFilesJson : JsonSerializerContext;
