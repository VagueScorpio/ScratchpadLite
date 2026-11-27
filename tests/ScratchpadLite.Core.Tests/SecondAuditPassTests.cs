using System.Text;
using ScratchpadLite.Core.Formats;
using ScratchpadLite.Core.Formats.Odt;
using ScratchpadLite.Core.Model;
using ScratchpadLite.Core.Platform;
using Xunit;

namespace ScratchpadLite.Core.Tests;

/// <summary>
/// Regressions for the second pass over the inspection report - the Medium,
/// Low and Info findings left open after v1.12's first batch.
/// </summary>
/// <remarks>
/// One file rather than scattered additions, so the pass can be read as a
/// whole. Each test names the finding it stands for, because a test whose
/// reason is not written down is the first thing a later change deletes.
/// </remarks>
public class SecondAuditPassTests
{
    /// <summary>IA-101: length 7 was standing in for the shape of #rrggbb.</summary>
    [Theory]
    [InlineData("#ff00ff", "#ff00ff")]
    [InlineData("#FF00FF", "#ff00ff")]
    [InlineData("magenta", null)]      // seven characters, and not a colour
    [InlineData("#12345Z", null)]      // seven characters, and not hex
    [InlineData("red", null)]
    public void AColourIsWrittenOnlyWhenItReallyIsOne(string input, string? expected) =>
        Assert.Equal(expected, OdtXml.Color(input));

    /// <summary>IA-182: only the ends of the whole string were trimmed.</summary>
    [Fact]
    public void ALengthWithASpaceBeforeItsUnitIsRead()
    {
        Assert.Equal(72 * 1.5 / 2.54, OdtXml.ToPoints("1.5 cm")!.Value, 6);
        Assert.Equal(72 * 1.5 / 2.54, OdtXml.ToPoints("1.5cm")!.Value, 6);
    }

    /// <summary>
    /// IA-182: fo:font-size="115%" is what LibreOffice writes for its own
    /// headings, and it was being dropped.
    /// </summary>
    [Theory]
    [InlineData("115%", 10, 11.5)]
    [InlineData("1.2em", 10, 12)]
    [InlineData("2ex", 10, 10)]
    [InlineData("12pt", 10, 12)]
    public void ARelativeLengthResolvesAgainstItsReference(string length, double reference, double expected) =>
        Assert.Equal(expected, OdtXml.ToPointsRelative(length, reference)!.Value, 6);

    /// <summary>
    /// IA-107: style:name is an NCName, and only the space was escaped.
    /// </summary>
    [Theory]
    [InlineData("Normal")]
    [InlineData("My Style")]
    [InlineData("My Style!")]
    [InlineData("Heading 1")]
    [InlineData("a/b:c d")]
    public void AStyleNameSurvivesEncodingAndComesBack(string name)
    {
        var encoded = OdtStyleMap.Encode(name);

        // An NCName may not start with a digit, a dot or a hyphen, and may
        // hold only letters, digits, '.', '-' and '_'.
        Assert.Matches("^[A-Za-z_][A-Za-z0-9._-]*$", encoded);
        Assert.Equal(name, OdtStyleMap.Decode(encoded));
    }

    /// <summary>IA-107: a name that cannot start an NCName gets a prefix.</summary>
    [Fact]
    public void AStyleNameStartingWithADigitIsStillAnNcName()
    {
        var encoded = OdtStyleMap.Encode("1st Heading");

        Assert.Matches("^[A-Za-z_][A-Za-z0-9._-]*$", encoded);
        Assert.Equal("1st Heading", OdtStyleMap.Decode(encoded));
    }

    /// <summary>
    /// IA-108: an image's type came from the name inside the package, and an
    /// unknown extension defaulted to PNG.
    /// </summary>
    [Fact]
    public void ImageBytesAreIdentifiedByTheirContent()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0 };
        var junk = new byte[] { 0x4D, 0x5A, 0x90, 0, 0, 0, 0, 0, 0, 0, 0, 0 };   // an .exe

        Assert.Equal("image/png", ImageBytes.MimeOf(png));
        Assert.Equal("image/jpeg", ImageBytes.MimeOf(jpeg));
        Assert.Null(ImageBytes.MimeOf(junk));
        Assert.Null(ImageBytes.MimeOf(new byte[4]));
    }

    /// <summary>
    /// IA-067: a traversal attempt was reported as a size refusal, and both
    /// are still caught by one filter.
    /// </summary>
    [Fact]
    public void AnUnsafeNameAndAnOversizeFileAreDifferentRefusals()
    {
        var name = Assert.Throws<UnsafeEntryNameException>(
            () => Limits.CheckEntryName("../escape.ttf"));
        var size = Assert.Throws<FileTooLargeException>(
            () => Limits.CheckDecodedFontSize(Limits.MaxDecodedFontBytes + 1));

        // Distinguishable by type, and both still a ContentRefusedException,
        // which is what every catch filter in the readers now names.
        Assert.IsAssignableFrom<ContentRefusedException>(name);
        Assert.IsAssignableFrom<ContentRefusedException>(size);
    }

    /// <summary>IA-067: the message said "0 MB" for any limit under a megabyte.</summary>
    [Fact]
    public void ARefusalNamesASizeAPersonCanRead()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sp-limits-{Guid.NewGuid():N}.txt");

        try
        {
            File.WriteAllBytes(path, new byte[2048]);

            var refused = Assert.Throws<FileTooLargeException>(
                () => Limits.CheckFileSize(path, 1024));

            Assert.DoesNotContain("0 MB", refused.Message, StringComparison.Ordinal);
            Assert.Contains("KB", refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// IA-131: returning to a shallower level starts the deeper one over.
    /// </summary>
    [Fact]
    public void APlainTextSublistRestartsItsNumbering()
    {
        var document = new SpDocument(
            [
                Numbered("one", 0),
                Numbered("one point one", 1),
                Numbered("two", 0),
                Numbered("two point one", 1),
            ],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        var text = WriteTxt(document);

        // The second sublist is "1.", not "2." - which is what Word, Markdown
        // and the editor all do.
        Assert.Contains("1. one\r\n  1. one point one\r\n2. two\r\n  1. two point one", text, StringComparison.Ordinal);
    }

    /// <summary>IA-073: a .txt holding one newline saved back empty.</summary>
    [Fact]
    public void ATxtKeepsTheNewlineItsLastLineEndedWith()
    {
        var format = new TxtFormat();

        using var input = new MemoryStream(Encoding.UTF8.GetBytes("one\r\n"));
        var read = format.Read(input, "one.txt", CancellationToken.None);

        using var output = new MemoryStream();
        format.Write(read.Document, output, "one.txt", CancellationToken.None);

        Assert.Equal("one\r\n", Encoding.UTF8.GetString(output.ToArray()));
    }

    /// <summary>IA-073, the lone-newline case the trim used to eat.</summary>
    [Fact]
    public void ATxtOfOneNewlineDoesNotSaveBackEmpty()
    {
        var format = new TxtFormat();

        using var input = new MemoryStream(Encoding.UTF8.GetBytes("\n"));
        var read = format.Read(input, "blank.txt", CancellationToken.None);

        using var output = new MemoryStream();
        format.Write(read.Document, output, "blank.txt", CancellationToken.None);

        Assert.NotEmpty(output.ToArray());
    }

    /// <summary>
    /// IA-074: StyleSheet keys its styles without case, and this did not.
    /// </summary>
    [Theory]
    [InlineData("Normal", false)]
    [InlineData("normal", false)]
    [InlineData("NORMAL", false)]
    [InlineData("", false)]
    [InlineData("Heading 1", true)]
    public void OnlyARealNamedStyleCountsAsAHeading(string styleName, bool expected)
    {
        var document = new SpDocument(
            [new Paragraph { StyleName = styleName }],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        var used = IrFeatures.Used(document);

        Assert.Equal(expected, used.HasFlag(Capabilities.Headings));
    }

    /// <summary>
    /// IA-062: For() returned the same null for "cannot open that" and
    /// "handled somewhere else".
    /// </summary>
    [Fact]
    public void TheRegistryTellsTheTwoKindsOfNoHandlerApart()
    {
        Assert.Equal(
            FormatRegistry.HandlerKind.FlowDocument,
            FormatRegistry.Lookup(".rtf", out var rtf));
        Assert.Null(rtf);

        Assert.Equal(
            FormatRegistry.HandlerKind.Unsupported,
            FormatRegistry.Lookup(".xyz", out var unknown));
        Assert.Null(unknown);

        Assert.Equal(
            FormatRegistry.HandlerKind.Handler,
            FormatRegistry.Lookup(".txt", out var txt));
        Assert.NotNull(txt);
    }

    /// <summary>
    /// IA-063: an option given without its value was dropped in silence.
    /// </summary>
    [Fact]
    public void AnOptionWithNoValueIsReportedRatherThanDropped()
    {
        var incomplete = CommandLineOptions.Parse(["--font-licenses"]);

        Assert.True(incomplete.IncompleteOption);
        Assert.NotEmpty(incomplete.Problems);

        var unknown = CommandLineOptions.Parse(["--wat"]);

        Assert.False(unknown.IncompleteOption);
        Assert.NotEmpty(unknown.Problems);

        var fine = CommandLineOptions.Parse(["--debug", "a.txt"]);

        Assert.Empty(fine.Problems);
        Assert.Equal(["a.txt"], fine.Files);
    }

    /// <summary>IA-072: settings.json is a file the user is invited to edit.</summary>
    [Fact]
    public void SettingsFromTheFileAreBroughtInsideTheirRanges()
    {
        var wild = new Settings
        {
            Zoom = 99,
            DefaultFontSizePt = 0,
            RecentFilesCount = -4,
            AutoSaveIntervalSeconds = 1,
        }.Checked();

        Assert.Equal(Settings.MaxZoom, wild.Zoom);
        Assert.True(wild.DefaultFontSizePt >= StyleSheet.MinSizePt);
        Assert.Equal(0, wild.RecentFilesCount);
        Assert.Equal(Settings.MinIntervalSeconds, wild.AutoSaveIntervalSeconds);
    }

    /// <summary>
    /// IA-070: Uri.TryCreate succeeds for a drive-letter path, so a Windows
    /// path was being rewritten to a file:// URI.
    /// </summary>
    [Theory]
    [InlineData(@"C:\temp\x.txt", @"C:\temp\x.txt")]
    [InlineData("notes/other.md", "notes/other.md")]
    [InlineData("#bookmark", "#bookmark")]
    [InlineData("HTTP://Example.COM", "http://example.com/")]
    [InlineData("mailto:a@b.com", "mailto:a@b.com")]
    public void OnlyTheSchemesTheAppHonoursAreCanonicalised(string link, string expected) =>
        Assert.Equal(expected, IrNormalizer.NormalizeLink(link));

    /// <summary>
    /// IA-068: merging adjacent runs copied O(n^2) characters. The result is
    /// what matters here; the cost is covered by it not timing out.
    /// </summary>
    [Fact]
    public void ManyAdjacentRunsMergeIntoOne()
    {
        var style = new CharStyle();
        var runs = new List<Inline>();

        for (var i = 0; i < 20000; i++)
        {
            runs.Add(new TextRun("a", style));
        }

        var merged = IrNormalizer.NormalizeInlines(runs);

        var single = Assert.IsType<TextRun>(Assert.Single(merged));
        Assert.Equal(20000, single.Text.Length);
    }

    /// <summary>IA-068: a style change still breaks the run.</summary>
    [Fact]
    public void RunsOfDifferentStylesStaySeparate()
    {
        var merged = IrNormalizer.NormalizeInlines(
            [
                new TextRun("a", new CharStyle()),
                new TextRun("b", new CharStyle()),
                new TextRun("c", new CharStyle { Bold = true }),
                new TextRun("d", new CharStyle { Bold = true }),
                new TextRun("e", new CharStyle()),
            ]);

        Assert.Collection(
            merged,
            first => Assert.Equal("ab", Assert.IsType<TextRun>(first).Text),
            second => Assert.Equal("cd", Assert.IsType<TextRun>(second).Text),
            third => Assert.Equal("e", Assert.IsType<TextRun>(third).Text));
    }

    /// <summary>
    /// IA-198: four user-visible settings were round-tripped through a dialog
    /// and tested nowhere else. This is the one that lives in Core.
    /// </summary>
    /// <remarks>
    /// The setting decides only for a document with no encoding of its own,
    /// which is a new one - a file that arrived without a BOM keeps it that
    /// way.
    /// </remarks>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheTxtBomSettingDecidesForANewDocument(bool withBom)
    {
        var document = new SpDocument(
            [new Paragraph { Inlines = [new TextRun("hello", new CharStyle())] }],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        var format = new TxtFormat();

        using var output = new MemoryStream();
        format.Write(
            document,
            output,
            "new.txt",
            CancellationToken.None,
            new WriteOptions([]) { TxtWriteBom = withBom });

        var bytes = output.ToArray();
        var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

        Assert.Equal(withBom, hasBom);
    }

    /// <summary>
    /// IA-198, and the other half of IA-073: a file that arrived without a BOM
    /// does not gain one, whatever the setting says.
    /// </summary>
    [Fact]
    public void AFileWithoutABomKeepsItThatWayWhateverTheSettingSays()
    {
        var format = new TxtFormat();

        using var input = new MemoryStream(Encoding.UTF8.GetBytes("hello"));
        var read = format.Read(input, "plain.txt", CancellationToken.None);

        using var output = new MemoryStream();
        format.Write(
            read.Document,
            output,
            "plain.txt",
            CancellationToken.None,
            new WriteOptions([]) { TxtWriteBom = true });

        var bytes = output.ToArray();

        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
    }

    private static Paragraph Numbered(string text, int level) => new()
    {
        Inlines = [new TextRun(text, new CharStyle())],
        List = new ListInfo(ListKind.Number, level),
    };

    private static string WriteTxt(SpDocument document)
    {
        var format = new TxtFormat();

        using var output = new MemoryStream();
        format.Write(document, output, "out.txt", CancellationToken.None);

        return Encoding.UTF8.GetString(output.ToArray());
    }
}
