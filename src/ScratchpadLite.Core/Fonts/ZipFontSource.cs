using ScratchpadLite.Core.Platform;
using System.IO.Compression;
using ScratchpadLite.Core.Formats;

namespace ScratchpadLite.Core.Fonts;

/// <summary>
/// Fonts inside a .zip dropped into the font folder (Section 6.6.3). Entries
/// are checked against Limits first (entry count, uncompressed total,
/// compression ratio, and names that climb out of the archive), then each
/// font entry is extracted to memory and handed to the normal pipeline.
/// </summary>
/// <remarks>
/// Nothing is ever written into <c>fonts/</c>: a zip of 300 fonts stays one
/// file on disk and its contents live only as long as it takes to prepare
/// them. That is also why the entry name is carried through as
/// <c>pack.zip!inner/path.otf</c> - the index has to be able to name something
/// that is not a file.
/// </remarks>
public static class ZipFontSource
{
    /// <summary>Separates the archive from the entry inside it, in index paths.</summary>
    public const char EntrySeparator = '!';

    /// <summary>One font found inside an archive.</summary>
    public sealed record Member(string EntryName, byte[] Bytes, FontFileKind Kind);

    /// <summary>
    /// Reads every font entry out of the archive. Non-font entries are left
    /// out; licence files are returned so the licence generator can read them.
    /// </summary>
    /// <remarks>
    /// The `int depth = 0` parameter this used to take was never read and never
    /// passed by any caller; the one-level-only rule is enforced in
    /// ForEachMember instead. An `Extract` wrapper beside it had no references
    /// anywhere, not even in tests (IA-093).
    /// </remarks>
    internal static IReadOnlyList<Member> Read(string zipPath, CancellationToken ct)
    {
        var members = new List<Member>();
        ForEachMember(zipPath, ct, members.Add);

        return members;
    }

    /// <summary>
    /// Hands each font entry to <paramref name="onMember"/> one at a time.
    /// </summary>
    /// <remarks>
    /// Preferred over <see cref="Read"/> for the preparation pass, because a
    /// zip may be up to 200 MB and holding every member at once would mean
    /// holding all of it. One entry is in memory at a time here.
    /// </remarks>
    public static void ForEachMember(string zipPath, CancellationToken ct, Action<Member> onMember)
    {
        ArgumentNullException.ThrowIfNull(onMember);

        ForEachMember(zipPath, ct, (member, _) => onMember(member));
    }

    /// <summary>
    /// As <see cref="ForEachMember(string, CancellationToken, Action{Member})"/>,
    /// but also hands over a way to read another entry of the same archive.
    /// </summary>
    /// <remarks>
    /// For the Type 1 converter, which needs the <c>.pfm</c> or <c>.afm</c>
    /// sitting beside the font - and inside a .zip, "beside" means another
    /// entry rather than another file. The archive is already open, so a
    /// lookup costs nothing; reading ahead to collect them all would mean
    /// holding the whole archive, which is what this method exists to avoid.
    /// </remarks>
    internal static void ForEachMember(
        string zipPath,
        CancellationToken ct,
        Action<Member, SiblingFiles> onMember)
    {
        ArgumentException.ThrowIfNullOrEmpty(zipPath);
        ArgumentNullException.ThrowIfNull(onMember);

        Limits.CheckFileSize(zipPath, Limits.MaxFontZipBytes);

        using var archive = ZipFile.OpenRead(zipPath);
        Limits.CheckZip(archive);

        // Built once for the whole archive. A sibling lookup used to scan every
        // entry linearly, which inside a 10,000-entry zip cost four such scans
        // per metrics member (IA-167).
        var byName = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in archive.Entries)
        {
            byName.TryAdd(candidate.FullName, candidate);
        }

        ZipArchiveEntry? Find(string wanted) =>
            byName.GetValueOrDefault(wanted.Replace(Path.DirectorySeparatorChar, '/'));

        var siblings = new SiblingFiles(
            wanted =>
            {
                if (Find(wanted) is not { } candidate
                    || candidate.Length > Limits.MaxFontFileBytes)
                {
                    return null;
                }

                try
                {
                    return Read(candidate);
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException)
                {
                    return null;
                }
            },
            wanted => Find(wanted) is { } candidate
                      && candidate.Length <= Limits.MaxFontFileBytes);

        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();

            // A directory entry, which has no name after the last slash.
            if (entry.Length == 0 && entry.Name.Length == 0)
            {
                continue;
            }

            if (entry.Length > Limits.MaxFontFileBytes)
            {
                continue;
            }

            byte[] bytes;
            try
            {
                bytes = Read(entry);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException)
            {
                Log.Warn($"{Path.GetFileName(zipPath)}!{entry.FullName} could not be read: {ex.Message}");
                continue;
            }

            var kind = FontTypeDetector.Classify(
                entry.FullName,
                bytes.AsSpan(0, Math.Min(FontTypeDetector.HeaderBytes, bytes.Length)));

            // Zips inside zips: one level only (Section 6.6.3). Deeper than
            // that is a packaging mistake, not a font collection, and following
            // it is how a decompression bomb gets its leverage.
            if (kind == FontFileKind.ZipArchive)
            {
                continue;
            }

            if (kind is FontFileKind.Ignored)
            {
                continue;
            }

            onMember(new Member(entry.FullName, bytes, kind), siblings);
        }
    }

    /// <summary>Builds the index path for an entry: <c>pack.zip!inner/font.otf</c>.</summary>
    public static string PathFor(string zipRelativePath, string entryName) =>
        $"{zipRelativePath}{EntrySeparator}{entryName}";

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();

        // The capacity hint is clamped to something a font really is, rather
        // than to the cap. It used to be min(entry.Length, 50 MB), and
        // entry.Length is the number the comment below says must not be
        // trusted - so an entry declaring 50 MB took a 50 MB allocation up
        // front and then delivered a hundred bytes. An archive of ten thousand
        // such entries did that ten thousand times. The copy below grows the
        // buffer when a font really is bigger; that costs one reallocation in
        // the rare case instead of a huge one in every case.
        const int CapacityHint = 256 * 1024;

        using var buffer = new MemoryStream(
            capacity: (int)Math.Clamp(entry.Length, 0, CapacityHint));

        // Copied with its own cap rather than trusting entry.Length, which is
        // taken from the archive's own directory and need not be true.
        var remaining = Limits.MaxFontFileBytes;
        var chunk = new byte[81920];
        int read;

        while (remaining > 0
               && (read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, remaining))) > 0)
        {
            buffer.Write(chunk, 0, read);
            remaining -= read;
        }

        // Asked after the budget is spent, not while spending it. The old
        // check threw as soon as `remaining` reached zero, so an entry of
        // exactly MaxFontFileBytes - a legal font, right on the limit - was
        // rejected for being one byte too big. One more byte available here is
        // the only thing that actually proves it is over.
        if (stream.ReadByte() >= 0)
        {
            throw new InvalidDataException("the entry is larger than its directory claims");
        }

        return buffer.ToArray();
    }
}
