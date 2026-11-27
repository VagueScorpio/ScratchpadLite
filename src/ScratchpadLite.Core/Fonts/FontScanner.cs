using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.Core.Fonts;

/// <summary>
/// Walks the font folder recursively and sorts every file by type
/// (Section 6.6). It only lists and classifies: nothing is read, hashed or
/// converted here, so the folder check stays cheap when nothing changed.
/// </summary>
/// <remarks>
/// "Cheap" is the whole point. On a launch where nothing has changed, this is
/// all that runs: one recursive directory listing for names, sizes and times,
/// compared against the index. No font is opened and nothing is hashed, so a
/// folder of 500 fonts costs a few milliseconds on a background thread
/// (Section 6.6.1).
/// <para>
/// The one exception is the first 64 bytes of a file whose size or timestamp
/// has changed, which is what the type is decided from - extensions lie.
/// </para>
/// </remarks>
public static class FontScanner
{
    /// <summary>One file found in the font folder, with its size and timestamp.</summary>
    public sealed record Found(string Path, FontFileKind Kind, long Length, DateTime ModifiedUtc)
    {
        /// <summary>The path relative to the font folder, which is the index key.</summary>
        public string RelativePath { get; init; } = Path;
    }

    /// <param name="fontDir">The folder to walk.</param>
    /// <param name="ct">Cancellation.</param>
    /// <param name="remembered">
    /// What a previous pass already decided about a file, given its path
    /// relative to <paramref name="fontDir"/>, its length and its modified
    /// time: the kind, or null when the file is new or has changed and must be
    /// opened. Omit it to classify everything, which is what a build-time
    /// errand with no index wants.
    /// </param>
    public static IReadOnlyList<Found> Scan(
        string fontDir,
        CancellationToken ct,
        Func<string, long, DateTime, FontFileKind?>? remembered = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(fontDir);

        if (!Directory.Exists(fontDir))
        {
            return [];
        }

        var found = new List<Found>();

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System,
        };

        foreach (var path in Directory.EnumerateFiles(fontDir, "*", options))
        {
            ct.ThrowIfCancellationRequested();

            FileInfo info;
            try
            {
                info = new FileInfo(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            var relative = Path.GetRelativePath(fontDir, path);

            // The remark above promises that on a launch where nothing has
            // changed no font is opened, and the one exception is "a file whose
            // size or timestamp has changed". Classify was called for every
            // file before anything knew whether it had changed, so 500 fonts
            // meant 500 FileStream opens and 500 header reads on every launch
            // and every watcher-triggered reload - the dominant cost of exactly
            // the path the cache exists to make free, and worse on a
            // network-mounted folder (IA-171). The caller hands in what the
            // index already knows, and the documented design is the
            // implemented one.
            var kind = remembered?.Invoke(relative, info.Length, info.LastWriteTimeUtc)
                       ?? Classify(path);

            if (kind == FontFileKind.Ignored)
            {
                continue;
            }

            found.Add(new Found(path, kind, info.Length, info.LastWriteTimeUtc)
            {
                RelativePath = relative,
            });
        }

        Log.Debug($"font folder scan: {found.Count} candidate files");

        return found;
    }

    /// <summary>
    /// Reads the first bytes of the file and classifies it. Returns
    /// <see cref="FontFileKind.Ignored"/> rather than throwing when the file
    /// cannot be opened, since a locked file is not an error worth reporting.
    /// </summary>
    public static FontFileKind Classify(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        // Decided without reading anything, so a design file or a bitmap font
        // never costs an open.
        if (FontTypeDetector.RefusalFor(path) is not null)
        {
            return FontFileKind.Unsupported;
        }

        Span<byte> header = stackalloc byte[FontTypeDetector.HeaderBytes];
        var read = 0;

        try
        {
            using var stream = new FileStream(
                path,
                new FileStreamOptions
                {
                    Mode = FileMode.Open,
                    Access = FileAccess.Read,
                    Share = FileShare.ReadWrite | FileShare.Delete,
                });

            read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FontFileKind.Ignored;
        }

        return FontTypeDetector.Classify(path, header[..read]);
    }
}
