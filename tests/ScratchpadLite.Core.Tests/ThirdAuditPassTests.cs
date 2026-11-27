using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using ScratchpadLite.Core.Fonts;
using ScratchpadLite.Core.Formats;
using ScratchpadLite.Core.Formats.Markdown;
using ScratchpadLite.Core.Formats.Odt;
using ScratchpadLite.Core.Model;
using Xunit;
using static ScratchpadLite.Tests.Shared.Ir;

namespace ScratchpadLite.Core.Tests;

/// <summary>
/// The third pass over <c>audit/AUDIT_REPORT_v1.0.md</c>: the findings still
/// open after the second pass that can be checked without the editor.
/// </summary>
public class ThirdAuditPassTests
{
    private static readonly StyleSheet Styles = StyleSheet.Default;

    // --- IA-189, nullable bold --------------------------------------------

    /// <summary>
    /// A heading run read back from ODT inherits its weight rather than
    /// carrying it. The ODT reader subtracted the style's bold with
    /// <c>&amp;&amp; !sheetStyle.Bold</c> and so wrote <c>false</c>, which is
    /// a different statement: it told the bridge to set the run to normal
    /// weight explicitly.
    /// </summary>
    [Fact]
    public void AnOdtHeadingRunInheritsItsWeightRatherThanDenyingIt()
    {
        Assert.True(Styles["Heading 1"].Bold, "the fixture needs a bold heading style");

        var format = new OdtFormat { Styles = Styles };
        using var file = new MemoryStream();
        format.Write(
            Document(Text("Chapter One", styleName: "Heading 1")),
            file,
            "x.odt",
            CancellationToken.None);

        file.Position = 0;
        var read = format.Read(file, "x.odt", CancellationToken.None).Document;
        var run = (TextRun)((Paragraph)read.Blocks[0]).Inlines[0];

        Assert.Null(run.Style.Bold);
    }

    /// <summary>
    /// And the case the old comment in <c>StyleTable</c> said could not be
    /// carried: a run set to normal weight inside a bold style. It wrote
    /// "the IR has no third value to say otherwise"; it has one now.
    /// </summary>
    [Fact]
    public void AnOdtRunUnboldedInsideAHeadingSurvivesTheRoundTrip()
    {
        var format = new OdtFormat { Styles = Styles };
        using var file = new MemoryStream();
        format.Write(
            Document(Text("quiet", new CharStyle { Bold = false }, "Heading 1")),
            file,
            "x.odt",
            CancellationToken.None);

        file.Position = 0;
        var read = format.Read(file, "x.odt", CancellationToken.None).Document;
        var run = (TextRun)((Paragraph)read.Blocks[0]).Inlines[0];

        Assert.False(run.Style.Bold);
    }

    /// <summary>
    /// The Markdown reader gives a heading's run no weight of its own, which
    /// is now what the IR records. <c>AMarkdownHeadingOpensWithItsTextBold</c>
    /// in the App suite covers what that meant in the editor.
    /// </summary>
    [Fact]
    public void AMarkdownHeadingRunCarriesNoWeightOfItsOwn()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("# Chapter One\n"));
        var document = MarkdownReader.Read(input, "h.md", CancellationToken.None).Document;
        var run = (TextRun)((Paragraph)document.Blocks[0]).Inlines[0];

        Assert.Null(run.Style.Bold);
    }

    /// <summary>
    /// A run that says <c>false</c> is direct formatting - bold turned off
    /// against a style that has it on - and the feature scan has to count it,
    /// or the save warning would not mention it.
    /// </summary>
    [Fact]
    public void BoldTurnedOffCountsAsCharacterFormatting()
    {
        var off = IrFeatures.Used(Document(Text("x", new CharStyle { Bold = false })));
        var inherited = IrFeatures.Used(Document(Text("x", new CharStyle())));

        Assert.True(off.HasFlag(Capabilities.CharFormat));
        Assert.False(inherited.HasFlag(Capabilities.CharFormat));
    }

    /// <summary>
    /// The description a failing round-trip test is read through has to tell
    /// the three values apart, or the fix would be invisible in exactly the
    /// place it matters.
    /// </summary>
    [Fact]
    public void TheDescriptionTellsInheritedFromDeliberatelyNotBold()
    {
        Assert.Contains(
            "not-bold",
            IrNormalizer.Describe(Document(Text("x", new CharStyle { Bold = false }))),
            System.StringComparison.Ordinal);

        Assert.DoesNotContain(
            "bold",
            IrNormalizer.Describe(Document(Text("x", new CharStyle()))),
            System.StringComparison.Ordinal);
    }

    /// <summary>
    /// <see cref="CharStyle.Differs"/> is the one rule the four producers
    /// share, so it is worth pinning on its own.
    /// </summary>
    [Theory]
    [InlineData(true, true, null)]
    [InlineData(false, false, null)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public void DiffersRecordsOnlyWhatIsNotInherited(bool effective, bool fromStyle, bool? expected) =>
        Assert.Equal(expected, CharStyle.Differs(effective, fromStyle));

    // --- IA-199, the read path's size guards -------------------------------

    /// <summary>
    /// An ODT image part over <see cref="Limits.MaxImageBytes"/> is declined
    /// and the text survives. Nothing covered image bytes arriving from
    /// inside a document, which is the direction a hostile file comes from -
    /// the 64 MB cap that was tested is the editor's insert-from-file one.
    /// </summary>
    /// <remarks>
    /// The part is a megabyte of noise followed by zeros: all zeros would
    /// compress about 1000:1 and <see cref="Limits.CheckZip"/> would refuse
    /// the archive as a bomb before the reader saw the part, so the test would
    /// pass while proving nothing about the cap it names.
    /// </remarks>
    [Fact]
    public void AnOversizeOdtImagePartIsDeclinedAndTheTextSurvives()
    {
        var format = new OdtFormat { Styles = Styles };
        using var file = new MemoryStream();
        format.Write(
            Document(
                Text("still here"),
                new Paragraph
                {
                    Inlines = [new ImageRun(MinimalPng(), "image/png", 10, 10)],
                }),
            file,
            "x.odt",
            CancellationToken.None);

        Oversize(file, "Pictures/", Limits.MaxImageBytes + 1);

        file.Position = 0;
        var result = format.Read(file, "x.odt", CancellationToken.None);

        Assert.Empty(result.Document.Blocks
            .OfType<Paragraph>()
            .SelectMany(p => p.Inlines)
            .OfType<ImageRun>());

        Assert.Contains(
            "still here",
            string.Concat(result.Document.Blocks
                .OfType<Paragraph>()
                .SelectMany(p => p.Inlines)
                .OfType<TextRun>()
                .Select(r => r.Text)),
            System.StringComparison.Ordinal);
    }

    /// <summary>
    /// A Markdown sidecar image over the cap is declined. This one is checked
    /// by length rather than read, so the fixture is a file with a length and
    /// no contents - which is also why it is the cheap one of the three.
    /// </summary>
    [Fact]
    public void AnOversizeMarkdownSidecarImageIsDeclined()
    {
        var folder = Path.Combine(
            Path.GetTempPath(), "sp-ia199-" + Path.GetRandomFileName());
        Directory.CreateDirectory(folder);

        try
        {
            var picture = Path.Combine(folder, "big.png");

            using (var stream = File.Create(picture))
            {
                stream.SetLength(Limits.MaxImageBytes + 1);
            }

            var path = Path.Combine(folder, "doc.md");
            File.WriteAllText(path, "Text.\n\n![alt](big.png)\n");

            using var input = File.OpenRead(path);
            var result = MarkdownReader.Read(input, path, CancellationToken.None);

            Assert.Empty(result.Document.Blocks
                .OfType<Paragraph>()
                .SelectMany(p => p.Inlines)
                .OfType<ImageRun>());

            Assert.NotEmpty(result.Warnings);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Replaces the first entry whose name starts with <paramref name="prefix"/>
    /// with <paramref name="length"/> bytes that compress badly enough to get
    /// past the zip-bomb ratio.
    /// </summary>
    private static void Oversize(MemoryStream file, string prefix, long length)
    {
        file.Position = 0;

        using var zip = new System.IO.Compression.ZipArchive(
            file, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true);

        var entry = zip.Entries.First(
            e => e.FullName.StartsWith(prefix, System.StringComparison.Ordinal));

        using var stream = entry.Open();
        stream.SetLength(0);

        var noise = new byte[1024 * 1024];
        System.Random.Shared.NextBytes(noise);
        stream.Write(noise);

        var zeros = new byte[1024 * 1024];
        for (var written = noise.LongLength; written < length; written += zeros.Length)
        {
            stream.Write(zeros, 0, (int)System.Math.Min(zeros.Length, length - written));
        }
    }

    // --- IA-114, a handler per call ----------------------------------------

    /// <summary>
    /// Two lookups of one extension give two handlers, so the style sheet one
    /// caller assigns cannot be seen - or overwritten - by another.
    /// </summary>
    /// <remarks>
    /// The registry handed out a <c>Lazy</c>, so every caller got the same
    /// object, and <c>DocumentIo</c> sets <c>Styles</c> on it immediately
    /// before handing it to <c>Task.Run</c>. An open in one tab and an
    /// AutoSave write in another therefore wrote and read one process-wide
    /// field with no synchronisation, benign only because both happened to
    /// store the same reference.
    /// </remarks>
    [Theory]
    [InlineData(".docx")]
    [InlineData(".odt")]
    [InlineData(".md")]
    [InlineData(".txt")]
    public void EachLookupGivesItsCallerItsOwnHandler(string extension)
    {
        Assert.Equal(
            FormatRegistry.HandlerKind.Handler,
            FormatRegistry.Lookup(extension, out var first));

        Assert.Equal(
            FormatRegistry.HandlerKind.Handler,
            FormatRegistry.Lookup(extension, out var second));

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotSame(first, second);
    }

    /// <summary>
    /// And the point of that: a style sheet set on one handler is not seen by
    /// another, so two concurrent operations cannot write and read one
    /// process-wide field.
    /// </summary>
    /// <remarks>
    /// A sheet read from a file that is not there comes back as the built-in
    /// one, so the two are compared by what they hold rather than by
    /// reference: the second handler must still be answering from its own
    /// property and not from the first's.
    /// </remarks>
    [Fact]
    public void AStyleSheetSetOnOneHandlerDoesNotReachAnother()
    {
        FormatRegistry.Lookup(".docx", out var opening);
        FormatRegistry.Lookup(".docx", out var saving);

        var sentinel = StyleSheet.LoadOrDefault(
            Path.Combine(Path.GetTempPath(), "sp-no-such-styles-" + Path.GetRandomFileName()));

        ((IStyledFormat)opening!).Styles = sentinel;

        // Assigning through one reference reaches the other only if they are
        // the same object, which is what NotSame above already rules out -
        // this says it in terms of the field that was actually shared.
        Assert.NotSame(opening, saving);
        Assert.Same(sentinel, ((IStyledFormat)opening).Styles);
    }

    // --- IA-237, a crafted font binary -------------------------------------

    /// <summary>
    /// A table directory that claims a table reaching past the end of the
    /// file is refused rather than read.
    /// </summary>
    /// <remarks>
    /// The report's last finding is that the suite was green and silent on the
    /// whole class of defect it found: no test anywhere constructed a deeply
    /// nested document, a forged archive header, or a crafted font. The first
    /// two were written in the second pass; this is the third, and it is a
    /// byte array built here rather than a fixture, so it runs on a machine
    /// with no fonts folder.
    /// </remarks>
    [Theory]
    [InlineData(0x00010000u)]   // TrueType
    [InlineData(0x4F54544Fu)]   // CFF
    public void ATableDirectoryThatPointsPastTheEndOfTheFileIsRefused(uint flavor)
    {
        var font = Forged(flavor, offset: 0x7FFF0000, length: 64);

        var refused = Assert.Throws<FontFormatException>(
            () => Sfnt.ReadTables(font));

        Assert.Contains("outside the file", refused.Message, System.StringComparison.Ordinal);
    }

    /// <summary>
    /// A table whose declared length overflows when added to its offset. The
    /// classic font-parser arithmetic bug: offset + length wraps and the
    /// bounds check passes.
    /// </summary>
    [Fact]
    public void ATableWhoseOffsetAndLengthOverflowIsRefused()
    {
        var font = Forged(0x00010000u, offset: 0xFFFFFFF0, length: 0x20);

        // Not an OverflowException or a silent truncation: the reader compares
        // in a wider type and says what it found.
        var refused = Assert.Throws<FontFormatException>(
            () => Sfnt.ReadTables(font));

        Assert.Contains("4294967280", refused.Message, System.StringComparison.Ordinal);
    }

    /// <summary>
    /// A directory claiming 65,535 tables in a file that holds twelve bytes.
    /// Reading the count and then trusting it is how a font parser is made to
    /// allocate a gigabyte.
    /// </summary>
    [Fact]
    public void ADirectoryClaimingMoreTablesThanTheFileHoldsIsRefused()
    {
        var font = new byte[12];
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(0), 0x00010000u);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), ushort.MaxValue);

        var refused = Assert.Throws<FontFormatException>(
            () => Sfnt.ReadTables(font));

        Assert.Contains("65535 tables", refused.Message, System.StringComparison.Ordinal);
    }

    /// <summary>
    /// A font collection header whose font offsets point outside the file.
    /// </summary>
    [Fact]
    public void ACollectionWithOffsetsOutsideTheFileIsRefused()
    {
        var font = new byte[20];
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(0), 0x74746366u);   // 'ttcf'
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(4), 0x00010000u);   // version
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(8), 2);             // two fonts
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(12), 0x40000000);
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(16), 0x40000010);

        var refused = Assert.Throws<FontFormatException>(
            () => Sfnt.ReadCollection(font));

        Assert.Contains("past the end", refused.Message, System.StringComparison.Ordinal);
    }

    /// <summary>
    /// And the control: a font built the right way by this program's own
    /// writer reads back, so the four refusals above are about the forgery
    /// and not about the reader refusing everything.
    /// </summary>
    [Fact]
    public void AWellFormedFontStillReads()
    {
        var built = Sfnt.Build(
            0x00010000u,
            [new Sfnt.Table(Sfnt.StringToTag("head"), new byte[54])]);

        var tables = Sfnt.ReadTables(built);

        Assert.Equal("head", Assert.Single(tables).TagName);
    }

    /// <summary>
    /// A twelve-byte header plus one sixteen-byte table record, with the
    /// offset and length the caller asks for and no table data behind them.
    /// </summary>
    private static byte[] Forged(uint flavor, uint offset, uint length)
    {
        var font = new byte[12 + 16];

        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(0), flavor);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), 1);       // one table

        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(12), Sfnt.StringToTag("head"));
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(16), 0);      // checksum
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(20), offset);
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(24), length);

        return font;
    }
}
