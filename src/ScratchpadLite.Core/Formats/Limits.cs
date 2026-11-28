using System.IO.Compression;
using System.Xml;

namespace ScratchpadLite.Core.Formats;

/// <summary>
/// Opened files are untrusted (Section 7.5): size caps, zip-bomb guards, path
/// traversal checks, and safe XML settings.
/// </summary>
/// <remarks>
/// Phase 2 fills in the parts the font folder needs - the size caps and the
/// zip guards, because a .zip of fonts is the first untrusted archive the app
/// opens. The document formats use the same methods from Phase 4.
/// </remarks>
public static class Limits
{
    public const long MaxFileBytes = 200L * 1024 * 1024;
    public const int MaxZipEntries = 10_000;
    public const long MaxUncompressedBytes = 1024L * 1024 * 1024;
    public const long MaxDecodedFontBytes = 100L * 1024 * 1024;

    /// <summary>A single font file this large is not worth opening (Section 6.6.2).</summary>
    public const long MaxFontFileBytes = 50L * 1024 * 1024;

    /// <summary>A .zip of fonts this large is not worth opening (Section 6.6.2).</summary>
    public const long MaxFontZipBytes = 200L * 1024 * 1024;

    /// <summary>
    /// An entry that inflates by more than this is treated as a zip bomb. Font
    /// and text files do not reach it; a file of zeros does.
    /// </summary>
    public const long MaxCompressionRatio = 200;

    /// <summary>
    /// How deeply one block may sit inside another - a table in a cell of a
    /// table, and so on.
    /// </summary>
    /// <remarks>
    /// Nothing used to bound this, and at least nine production recursions walk
    /// the block tree. Four were executed to destruction: the WPF bridge dies
    /// between 800 and 1,000 levels, flattening to .txt at 2,000, and the
    /// lossy-save check at about 4,000. None of those is survivable - a
    /// StackOverflowException cannot be caught in .NET, so the crash handlers
    /// and the recovery snapshot never run and every other tab's unsaved work
    /// goes with it. Around 2,000 levels is roughly 60 KB of XML, a few KB
    /// compressed: small enough to arrive by email.
    /// <para>
    /// 100 is far above anything a person produces - Word's own editor stops
    /// nesting tables well before it - and far below the lowest ceiling
    /// measured, which is what a cap needs to be.
    /// </para>
    /// </remarks>
    public const int MaxBlockDepth = 100;

    /// <summary>
    /// How deeply the XML inside a document may nest, as a bound on parsers
    /// this program does not own.
    /// </summary>
    /// <remarks>
    /// Derived from <see cref="MaxBlockDepth"/> rather than chosen, so there is
    /// still one depth limit and this one moves with it. It is not a second
    /// content rule: <see cref="MaxBlockDepth"/> decides what a document may
    /// contain, and the message a user sees for an ordinarily too-deep file
    /// still comes from the reader that counts blocks. This is the bound that
    /// keeps a recursive-descent XML parser off the cliff before that reader
    /// gets to speak - which the DOCX reader needs, because the Open XML SDK
    /// builds the whole DOM by recursion inside
    /// <c>MainDocumentPart.get_Document()</c>, upstream of every guard this
    /// program has. Measured: a 4.3 KB .docx of 5,000 nested tables killed the
    /// released .exe with STATUS_STACK_OVERFLOW and wrote nothing to the log,
    /// because a StackOverflowException cannot be caught.
    /// <para>
    /// The factor is the worst ratio of XML elements to counted block levels in
    /// either reader: three elements - table, row, cell - per two levels for a
    /// nested table, and two - sdt, sdtContent - per one level for a content
    /// control. So no document the block limit accepts can reach this, and the
    /// remainder covers the paragraph, run and text elements at the bottom.
    /// </para>
    /// </remarks>
    public const int MaxXmlDepth = (MaxBlockDepth * 3) + 16;

    /// <summary>
    /// How many rows or columns one cell may span.
    /// </summary>
    /// <remarks>
    /// A span arrives from the document - ODF's number-columns-spanned, Word's
    /// gridSpan - and was read as an unbounded integer, then used to size
    /// allocations and to walk the resolved grid. A cell claiming a span of
    /// 1,000,000,000 is not a wide cell; it is a hang or an
    /// OutOfMemoryException, from a file of a few hundred bytes. No real table
    /// approaches a thousand.
    /// </remarks>
    public const int MaxTableSpan = 1000;

    /// <summary>One picture inside a document this large is not worth reading.</summary>
    /// <remarks>
    /// There was no image cap at all, in any form - the only aggregate guard
    /// was the 1 GB uncompressed total, and a ratio of up to 200 is permitted,
    /// so roughly 4.5 MB on disk could honestly declare ~900 MB in a single
    /// image entry and pass every check. Both readers then buffered it whole
    /// through a MemoryStream and a ToArray, which peaks at about three times
    /// the entry. Measured: a 257 KB file declaring 33.5 MB grew the managed
    /// heap by 75.7 MB. 64 MB is far above any picture a word processor has
    /// business embedding and far below the point where this hurts.
    /// </remarks>
    public const long MaxImageBytes = 64L * 1024 * 1024;

    /// <summary>
    /// Reads a stream whole, refusing to exceed <paramref name="maxBytes"/>.
    /// </summary>
    /// <remarks>
    /// The cap is enforced on the bytes that actually arrive, not on the length
    /// the archive declares. A declared length is attacker-supplied: the guards
    /// in <see cref="CheckZip"/> are computed from it, and a forged one makes
    /// the ratio zero under integer division and the running total tiny, so it
    /// passes both. On .NET 10 a forged entry happens to truncate at the
    /// declared length and amplify nothing - but relying on that is relying on
    /// a runtime detail to cover a hole in a guard. Counting the real bytes
    /// does not.
    /// <para>
    /// The bytes are kept in a list of fixed chunks and copied once into an
    /// array of exactly the right size, which peaks at twice the payload. A
    /// <see cref="MemoryStream"/> cannot: it doubles its buffer, so it holds up
    /// to twice the payload before <c>ToArray</c> allocates the payload again -
    /// about three times over, which is the cost the image cap above was
    /// measured against. Measured, both paths over the same 32 MB arriving 8 KB
    /// at a time, the way a deflate stream delivers: 96.1 MB allocated through
    /// the MemoryStream against 64.1 MB here, 3.00x against 2.00x, with
    /// identical bytes out. A buffer sized from the cap instead would be worse
    /// still, since the caps here run to 100 MB for a font and the usual read
    /// is a few kilobytes.
    /// </para>
    /// <para>
    /// The remark used to claim the buffer was already sized from the cap. It
    /// was not - the code below the comment allocated a growing
    /// <see cref="MemoryStream"/> and called <c>ToArray</c> - so the comment
    /// described the very peak it said had been removed, which an independent
    /// verification pass found by reading the two together (<c>IV-002</c>).
    /// </para>
    /// </remarks>
    public static byte[] ReadAtMost(Stream stream, long maxBytes, string what)
    {
        ArgumentNullException.ThrowIfNull(stream);

        const int chunkSize = 81920;

        var chunks = new List<(byte[] Bytes, int Filled)>();
        long total = 0;

        while (true)
        {
            var chunk = new byte[chunkSize];
            var filled = 0;

            // Each chunk is filled before another is taken. A deflate stream
            // hands back what it has rather than what was asked for, so reading
            // once per chunk would spend an 80 KB allocation on a handful of
            // bytes and inflate the peak this method exists to keep down.
            while (filled < chunkSize)
            {
                var read = stream.Read(chunk, filled, chunkSize - filled);

                if (read <= 0)
                {
                    break;
                }

                filled += read;
            }

            if (filled == 0)
            {
                break;
            }

            total += filled;

            if (total > maxBytes)
            {
                throw new FileTooLargeException(
                    $"{what} is larger than the {Describe(maxBytes)} limit");
            }

            chunks.Add((chunk, filled));

            if (filled < chunkSize)
            {
                break;
            }
        }

        var result = new byte[total];
        var at = 0;

        foreach (var (bytes, filled) in chunks)
        {
            Array.Copy(bytes, 0, result, at, filled);
            at += filled;
        }

        return result;
    }

    /// <summary>
    /// Throws when blocks nest deeper than <see cref="MaxBlockDepth"/>.
    /// </summary>
    /// <remarks>
    /// Walked with an explicit stack rather than by recursion, deliberately: a
    /// recursive depth checker is the very thing it is here to prevent, and it
    /// would die on the same document a moment before reporting it. Called at
    /// the boundary where a document becomes IR, so every walker downstream -
    /// the WPF bridge, the .txt flattener, the lossy-save check - inherits the
    /// guarantee instead of each needing its own guard that can drift.
    /// </remarks>
    public static void CheckDepth(IReadOnlyList<Model.Block> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        var pending = new Stack<(IReadOnlyList<Model.Block> Blocks, int Depth)>();
        pending.Push((blocks, 1));

        while (pending.Count > 0)
        {
            var (level, depth) = pending.Pop();

            if (depth > MaxBlockDepth)
            {
                throw new DocumentTooDeepException();
            }

            foreach (var block in level)
            {
                if (block is not Model.Table table)
                {
                    continue;
                }

                foreach (var row in table.Rows)
                {
                    foreach (var cell in row)
                    {
                        if (cell.Blocks.Count > 0)
                        {
                            pending.Push((cell.Blocks, depth + 1));
                        }
                    }
                }
            }
        }
    }

    /// <summary>Throws when the file is larger than the cap.</summary>
    public static void CheckFileSize(string path, long maxBytes = MaxFileBytes)
    {
        var length = new FileInfo(path).Length;
        if (length > maxBytes)
        {
            throw new FileTooLargeException(
                $"{Path.GetFileName(path)} is {Describe(length)}, over the "
                + $"{Describe(maxBytes)} limit");
        }
    }

    /// <summary>
    /// A byte count in the unit a person would use for it.
    /// </summary>
    /// <remarks>
    /// Every message here used to divide by 1 MB with integer arithmetic, so a
    /// 900 KB file was "0 MB" and any limit below 1 MB read as "over the 0 MB
    /// limit" (IA-067). A refusal that names no number is worse than no
    /// message.
    /// </remarks>
    internal static string Describe(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => string.Create(
            System.Globalization.CultureInfo.CurrentCulture,
            $"{bytes / 1024.0:0.#} KB"),
        _ => string.Create(
            System.Globalization.CultureInfo.CurrentCulture,
            $"{bytes / (1024.0 * 1024.0):0.#} MB"),
    };

    /// <summary>
    /// Checks entry count, total uncompressed size, per-entry compression ratio,
    /// and entry names that climb out of the archive or are absolute.
    /// </summary>
    public static void CheckZip(ZipArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);

        if (archive.Entries.Count > MaxZipEntries)
        {
            throw new FileTooLargeException(
                $"the archive holds {archive.Entries.Count} entries, over the {MaxZipEntries} limit");
        }

        long total = 0;
        foreach (var entry in archive.Entries)
        {
            CheckEntryName(entry.FullName);

            total += entry.Length;
            if (total > MaxUncompressedBytes)
            {
                throw new FileTooLargeException(
                    $"the archive unpacks to more than {Describe(MaxUncompressedBytes)}");
            }

            // A directory entry and a stored (uncompressed) entry both have a
            // ratio of about 1, so only a genuinely suspicious entry trips this.
            if (entry.CompressedLength > 0
                && entry.Length / entry.CompressedLength > MaxCompressionRatio)
            {
                throw new FileTooLargeException(
                    $"'{entry.FullName}' inflates {entry.Length / entry.CompressedLength} times, "
                    + "which looks like a zip bomb");
            }
        }
    }

    /// <summary>
    /// Throws when a decoder's output would be over the cap. Checked before the
    /// buffer is allocated, since the point is not to allocate it.
    /// </summary>
    public static void CheckDecodedFontSize(long bytes)
    {
        if (bytes is < 0 or > MaxDecodedFontBytes)
        {
            throw new FileTooLargeException(
                $"the decoded font would be {bytes} bytes, over the "
                + $"{Describe(MaxDecodedFontBytes)} limit");
        }
    }

    /// <summary>
    /// Rejects an entry name that is absolute or climbs out of the archive.
    /// Nothing here extracts to disk, but entry names are also shown in the
    /// Font Report and used as index keys, so they are checked anyway.
    /// </summary>
    public static void CheckEntryName(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        if (Path.IsPathRooted(name)
            || name.Contains(':', StringComparison.Ordinal)
            || name.Split('/', '\\').Contains(".."))
        {
            throw new UnsafeEntryNameException($"'{name}' is not a safe entry name");
        }
    }

    /// <summary>
    /// Streams one XML part and refuses it when elements nest past
    /// <see cref="MaxXmlDepth"/>, without building anything.
    /// </summary>
    /// <remarks>
    /// For a parser that cannot be asked to stop. Every other depth guard in
    /// this program sits in code it owns and can therefore count as it goes;
    /// the Open XML SDK does not offer that, so the only place left to stand is
    /// in front of it, on the bytes. <see cref="XmlReader"/> is iterative, so
    /// this walk cannot die on what it is checking.
    /// <para>
    /// A malformed part is not this method's business: the parser that actually
    /// reads it says so in its own words, and if this threw first the message a
    /// user saw would depend on which guard happened to notice. Depth is still
    /// caught, because the refusal fires at the byte where the nesting goes too
    /// far, which in one pass over one part is always before any later parse
    /// error in it.
    /// </para>
    /// </remarks>
    public static void CheckXmlDepth(Stream xml, string what)
    {
        ArgumentNullException.ThrowIfNull(xml);

        var settings = SafeXml();

        // A forged entry length makes CheckZip's arithmetic pass, so the scan
        // needs its own stop rather than trusting the archive about how much
        // there is to read.
        settings.MaxCharactersInDocument = MaxUncompressedBytes;

        using var reader = XmlReader.Create(xml, settings);

        try
        {
            while (reader.Read())
            {
                if (reader.Depth > MaxXmlDepth)
                {
                    throw DocumentTooDeepException.Markup(what);
                }
            }
        }
        catch (XmlException)
        {
        }
    }

    /// <summary>Reader settings with DTD processing prohibited and no resolver.</summary>
    public static XmlReaderSettings SafeXml() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CloseInput = false,
    };
}

/// <summary>
/// A document that nests past <see cref="Limits.MaxBlockDepth"/>. A refusal to
/// read or write something, not a failure.
/// </summary>
/// <remarks>
/// This derived from <see cref="Exception"/> directly until the third audit
/// pass, which is why <c>DocumentIo</c> had to name it in a second catch arm
/// beside the one that already handles every other refusal, and why a test
/// catching <see cref="ContentRefusedException"/> around the bridge did not
/// catch it. It is a Section 7.5 refusal like all the others, so it is one of
/// them now; the declaration order below has it ahead of its own base, which
/// C# allows and which keeps this type where every reader expects to find it.
/// </remarks>
public sealed class DocumentTooDeepException : ContentRefusedException
{
    public DocumentTooDeepException()
        : this(Nests("This document", "opened"))
    {
    }

    public DocumentTooDeepException(string message)
        : base(message)
    {
    }

    public DocumentTooDeepException(string message, Exception inner)
        : base(message, inner)
    {
    }

    /// <summary>
    /// The one wording for nesting past <see cref="Limits.MaxBlockDepth"/>.
    /// <paramref name="verb"/> is "opened" or "saved".
    /// </summary>
    /// <remarks>
    /// There were four wordings for one refusal, in three different units:
    /// this class said "tables", both readers said "elements", and the bridge
    /// said "content" - all quoting the same 100. Each was accurate about its
    /// own counter and the set was not, because the counters differ: the
    /// readers charge three levels for a nested table (the table, its row, its
    /// cell) and the IR check charges one. So a user who nested fifty tables
    /// was refused by a message naming a limit of a hundred, and no wording
    /// that names a unit can be true for all four call sites
    /// (<c>IV-003</c>). "Levels" is what they all really count.
    /// </remarks>
    public static DocumentTooDeepException Nesting(string what, string verb) =>
        new(Nests(what, verb));

    /// <summary>
    /// For <see cref="Limits.CheckXmlDepth"/>, which counts XML elements
    /// against a different cap and has to say so.
    /// </summary>
    public static DocumentTooDeepException Markup(string what) =>
        new($"{what} nests its markup more than {Limits.MaxXmlDepth} elements deep, "
            + "which is past what can be opened safely.");

    private static string Nests(string what, string verb) =>
        $"{what} nests its content more than {Limits.MaxBlockDepth} levels deep, "
        + $"which is past what can be {verb} safely.";
}

/// <summary>
/// A refusal to read something, under one of the Section 7.5 rules. Not a
/// failure: it carries a message meant for the Font Report or the user rather
/// than a stack trace.
/// </summary>
/// <remarks>
/// This base exists so the two kinds of refusal can be told apart.
/// <see cref="Limits.CheckEntryName"/> threw <see cref="FileTooLargeException"/>
/// for a path-traversal attempt, so every catch filter naming that type read a
/// traversal attempt as a size refusal and the user was told an archive entry
/// was too large when it was actually trying to escape the folder (IA-067).
/// The filters name this base, so both are still handled in one place, and the
/// two are now distinguishable where that matters.
/// </remarks>
public abstract class ContentRefusedException : Exception
{
    protected ContentRefusedException(string message) : base(message)
    {
    }

    protected ContentRefusedException(string message, Exception inner) : base(message, inner)
    {
    }
}

/// <summary>A file, archive entry or decoder output over one of the size limits.</summary>
public sealed class FileTooLargeException : ContentRefusedException
{
    public FileTooLargeException(string message) : base(message)
    {
    }
}

/// <summary>
/// An archive entry whose name is rooted, carries a drive letter, or walks up
/// out of the folder it is being read into.
/// </summary>
public sealed class UnsafeEntryNameException : ContentRefusedException
{
    public UnsafeEntryNameException(string message) : base(message)
    {
    }
}
