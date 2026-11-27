using System.IO.Compression;
using System.Text;
using ScratchpadLite.Core.Formats;
using ScratchpadLite.Core.Model;
using Xunit;

namespace ScratchpadLite.Core.Tests;

/// <summary>
/// The format registry (Section 7.1).
/// </summary>
public class FormatRegistryTests
{
    [Fact]
    public void BuildingTheOpenFilterLoadsNoFormatPackage()
    {
        // The Section 2.1 rule, as a test. Mentioning a format type anywhere
        // the registry touches while building a filter would make .NET load
        // that assembly, and the Open dialog would stall while the Open XML
        // SDK was loaded and JIT-compiled.
        var before = Loaded();

        var open = FormatRegistry.OpenFilter();
        var save = FormatRegistry.SaveFilter();
        var all = FormatRegistry.All;

        Assert.NotEmpty(open);
        Assert.NotEmpty(save);
        Assert.NotEmpty(all);

        var newlyLoaded = Loaded().Except(before).ToList();

        Assert.DoesNotContain("DocumentFormat.OpenXml", newlyLoaded);
        Assert.DoesNotContain("DocumentFormat.OpenXml.Framework", newlyLoaded);
        Assert.DoesNotContain("Markdig", newlyLoaded);
    }

    [Fact]
    public void TheOpenFilterStartsWithAllSupportedFiles()
    {
        var filter = FormatRegistry.OpenFilter();

        Assert.StartsWith("All supported files|", filter, StringComparison.Ordinal);
        Assert.Contains("*.docx", filter, StringComparison.Ordinal);
        Assert.Contains("*.odt", filter, StringComparison.Ordinal);
        Assert.Contains("*.rtf", filter, StringComparison.Ordinal);
        Assert.Contains("*.md", filter, StringComparison.Ordinal);
        Assert.Contains("*.txt", filter, StringComparison.Ordinal);
        Assert.EndsWith("|All files|*.*", filter, StringComparison.Ordinal);

        // A dialog filter is pairs of name and pattern, so the count of parts
        // is always even.
        Assert.Equal(0, filter.Split('|').Length % 2);
    }

    [Fact]
    public void TheSaveFilterHasOnlyWritableFormats()
    {
        var filter = FormatRegistry.SaveFilter();

        Assert.Equal(0, filter.Split('|').Length % 2);
        Assert.DoesNotContain("All files", filter, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".DOCX")]
    [InlineData("docx")]
    [InlineData(".txt")]
    [InlineData(".odt")]
    [InlineData(".md")]
    [InlineData(".markdown")]
    public void AHandlerIsFoundForAnExtensionHoweverItIsSpelled(string extension) =>
        Assert.NotNull(FormatRegistry.For(extension));

    [Fact]
    public void RtfIsListedButHasNoCoreHandler()
    {
        // WPF's RTF converter only speaks FlowDocument, so the handler lives
        // in the App project. The registry still has to know the format exists,
        // for the dialog filters and the save warning (Section 7.1).
        var info = FormatRegistry.InfoFor(".rtf");

        Assert.NotNull(info);
        Assert.True(info!.HandledOnTheFlowDocument);
        Assert.True(info.CanRead);
        Assert.True(info.CanWrite);
        Assert.Null(FormatRegistry.For(".rtf"));

        // And it appears in both dialog filters.
        Assert.Contains("*.rtf", FormatRegistry.OpenFilter(), StringComparison.Ordinal);
        Assert.Contains("*.rtf", FormatRegistry.SaveFilter(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".xyz")]
    [InlineData(".doc")]
    [InlineData("")]
    public void AnUnregisteredExtensionHasNoHandler(string extension) =>
        Assert.Null(FormatRegistry.For(extension));

    [Fact]
    public void TheOldWordFormatIsRecognisedAndRefused()
    {
        Assert.True(FormatRegistry.IsLegacyWord("report.doc"));
        Assert.True(FormatRegistry.IsLegacyWord(@"C:\somewhere\REPORT.DOC"));
        Assert.False(FormatRegistry.IsLegacyWord("report.docx"));
        Assert.Null(FormatRegistry.For(".doc"));
        Assert.Contains(".docx", FormatRegistry.LegacyWordMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatWouldBeLostNamesOnlyTheThingsTheDocumentActuallyUses()
    {
        var used = Capabilities.CharFormat | Capabilities.Colors;
        var lost = FormatRegistry.WhatWouldBeLost(used, Capabilities.None);

        Assert.Equal(2, lost.Count);
        Assert.Contains("colours and highlighting", lost);

        // Nothing is lost saving to a format that supports what is used.
        Assert.Empty(FormatRegistry.WhatWouldBeLost(used, used));

        // And nothing is reported for a feature the document does not use.
        Assert.DoesNotContain(
            "tables",
            FormatRegistry.WhatWouldBeLost(used, Capabilities.None));
    }

    private static HashSet<string> Loaded() =>
        AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetName().Name ?? "")
            .ToHashSet(StringComparer.Ordinal);
}

/// <summary>
/// The archive guards every opened package passes through (Section 7.5,
/// audit IA-010).
/// </summary>
/// <remarks>
/// These did not exist. CheckZip is the project's central guard against a
/// hostile archive and had no test anywhere in the solution: deleting the one
/// line that calls it left all 987 tests passing. Its correctness rested on
/// nobody touching it.
/// </remarks>
public class ZipGuardTests
{
    [Fact]
    public void AnOrdinaryArchiveIsAccepted()
    {
        using var archive = Build(("content.xml", new string('a', 2000)));

        Limits.CheckZip(archive);
    }

    [Fact]
    public void TooManyEntriesIsRefused()
    {
        using var archive = Build(
            Enumerable.Range(0, Limits.MaxZipEntries + 1)
                .Select(i => ($"f{i}.txt", "x"))
                .ToArray());

        var tooBig = Assert.Throws<FileTooLargeException>(() => Limits.CheckZip(archive));

        Assert.Contains("entries", tooBig.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEntryThatInflatesLikeABombIsRefused()
    {
        // A megabyte of one repeated byte compresses far past the ratio cap.
        using var archive = Build(("bomb.bin", new string('\0', 4 * 1024 * 1024)));

        var tooBig = Assert.Throws<FileTooLargeException>(() => Limits.CheckZip(archive));

        Assert.Contains("zip bomb", tooBig.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../escape.xml")]
    [InlineData("a/../../escape.xml")]
    [InlineData("..\\escape.xml")]
    public void AnEntryNameThatLeavesThePackageIsRefused(string name)
    {
        // Asked directly, because ZipArchive normalises some of these on the
        // way in and the guard would then never see what it is guarding
        // against.
        Assert.ThrowsAny<Exception>(() => Limits.CheckEntryName(name));
    }

    [Fact]
    public void AnOrdinaryEntryNameIsAccepted()
    {
        Limits.CheckEntryName("word/document.xml");
        Limits.CheckEntryName("content.xml");
    }

    private static ZipArchive Build(params (string Name, string Content)[] entries)
    {
        var buffer = new MemoryStream();

        using (var writing = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = writing.CreateEntry(name).Open();
                using var writer = new StreamWriter(stream, Encoding.UTF8);
                writer.Write(content);
            }
        }

        buffer.Position = 0;

        return new ZipArchive(buffer, ZipArchiveMode.Read);
    }
}

/// <summary>
/// The bound on how deeply blocks may nest (Section 7.5, audit IA-002).
/// </summary>
/// <remarks>
/// Four production walkers were measured dying on a document that nests past
/// them: the WPF bridge between 800 and 1,000 levels, flattening to .txt at
/// 2,000, and the lossy-save check at about 4,000. A StackOverflowException
/// cannot be caught in .NET, so none of those is a bad-document message - the
/// process goes, and every other tab's unsaved work with it.
/// </remarks>
public class BlockDepthTests
{
    [Fact]
    public void AnOrdinaryDocumentIsNotRefused()
    {
        Limits.CheckDepth([Nest(1)]);
        Limits.CheckDepth([Nest(5)]);
        Limits.CheckDepth([Nest(Limits.MaxBlockDepth - 1)]);
    }

    [Fact]
    public void NestingPastTheCapIsRefusedRatherThanCrashing()
    {
        var tooDeep = Assert.Throws<DocumentTooDeepException>(
            () => Limits.CheckDepth([Nest(Limits.MaxBlockDepth + 1)]));

        // The message has to name the limit, because the person holding the
        // file can do nothing with "could not be opened".
        Assert.Contains(
            Limits.MaxBlockDepth.ToString(System.Globalization.CultureInfo.InvariantCulture),
            tooDeep.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheCheckItselfSurvivesWhatItIsThereToCatch()
    {
        // The point of the guard is a document no recursive walker survives, so
        // a recursive guard would die a moment before reporting it - taking the
        // process with it and proving nothing. 20,000 is five times the
        // deepest death measured.
        Assert.Throws<DocumentTooDeepException>(() => Limits.CheckDepth([Nest(20_000)]));
    }

    /// <summary>A table inside a cell of a table, <paramref name="depth"/> deep.</summary>
    private static Block Nest(int depth)
    {
        Block inner = new Paragraph { Inlines = [new TextRun("leaf", new CharStyle())] };

        for (var i = 0; i < depth; i++)
        {
            inner = new Table([[new Cell([inner])]], null);
        }

        return inner;
    }
}

/// <summary>
/// Which features a document uses, for the save warning (Section 7.1).
/// </summary>
public class IrFeaturesTests
{
    [Fact]
    public void APlainDocumentUsesNothing()
    {
        var document = new SpDocument(
            [new Paragraph { Inlines = [new TextRun("plain", new CharStyle())] }],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        Assert.Equal(Capabilities.None, IrFeatures.Used(document));
    }

    [Fact]
    public void EachFeatureIsNoticed()
    {
        var document = new SpDocument(
            [
                new Paragraph
                {
                    StyleName = "Heading 1",
                    Inlines =
                    [
                        new TextRun("b", new CharStyle { Bold = true }),
                        new TextRun("f", new CharStyle { Family = "Georgia" }),
                        new TextRun("c", new CharStyle { Color = "#FF0000" }),
                        new TextRun("l", new CharStyle { Link = "https://example.com" }),
                        new ImageRun([1, 2, 3], "image/png", 10, 10),
                    ],
                    List = new ListInfo(ListKind.Bullet, 0),
                },
                new Table([[new Cell([new Paragraph()])]], null),
            ],
            new Dictionary<string, string>(),
            new PageSetup("A4"),
            new HashSet<string>());

        var used = IrFeatures.Used(document);

        Assert.True(used.HasFlag(Capabilities.CharFormat));
        Assert.True(used.HasFlag(Capabilities.Fonts));
        Assert.True(used.HasFlag(Capabilities.Colors));
        Assert.True(used.HasFlag(Capabilities.Headings));
        Assert.True(used.HasFlag(Capabilities.Lists));
        Assert.True(used.HasFlag(Capabilities.Tables));
        Assert.True(used.HasFlag(Capabilities.Images));
        Assert.True(used.HasFlag(Capabilities.Links));
        Assert.True(used.HasFlag(Capabilities.PageSetup));
    }
}

/// <summary>
/// Plain text (Section 7.2).
/// </summary>
public class TxtFormatTests
{
    private static readonly TxtFormat Format = new();

    private static SpDocument Read(byte[] bytes, out IReadOnlyList<string> warnings)
    {
        using var input = new MemoryStream(bytes);
        var result = Format.Read(input, "test.txt", CancellationToken.None);

        warnings = result.Warnings;
        return result.Document;
    }

    private static string Write(SpDocument document)
    {
        using var output = new MemoryStream();
        Format.Write(document, output, "test.txt", CancellationToken.None);

        return Encoding.UTF8.GetString(output.ToArray());
    }

    /// <summary>
    /// Only the three real line endings split a line (audit IA-126).
    /// </summary>
    /// <remarks>
    /// The reader used ReplaceLineEndings, which also replaces the form feed,
    /// NEL, LINE SEPARATOR and PARAGRAPH SEPARATOR. Those became paragraph
    /// breaks and were then written back as CRLF, so the character was gone
    /// for good. A form feed is the conventional page separator in plain text.
    /// </remarks>
    [Theory]
    [InlineData('\f')]              // form feed: a page break in a .txt
    [InlineData('\u0085')]          // NEL
    [InlineData((char)0x2028)]      // LINE SEPARATOR
    [InlineData((char)0x2029)]      // PARAGRAPH SEPARATOR
    [InlineData('\v')]              // vertical tab
    public void ACharacterThatIsNotALineEndingSurvives(char oddity)
    {
        var text = $"before{oddity}after";
        var document = Read(Encoding.UTF8.GetBytes(text), out _);

        // One paragraph, still holding the character.
        var paragraph = Assert.IsType<Paragraph>(Assert.Single(document.Blocks));
        var run = Assert.IsType<TextRun>(Assert.Single(paragraph.Inlines));

        Assert.Equal(text, run.Text);
        Assert.Contains(text, Write(document), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a\r\nb")]
    [InlineData("a\nb")]
    [InlineData("a\rb")]
    public void TheThreeRealLineEndingsDoSplit(string text)
    {
        var document = Read(Encoding.UTF8.GetBytes(text), out _);

        Assert.Equal(2, document.Blocks.Count);
    }

    /// <summary>
    /// A UTF-16 file is saved as UTF-16, not quietly converted (audit IA-127).
    /// </summary>
    [Fact]
    public void AUtf16FileKeepsItsEncoding()
    {
        var original = Encoding.Unicode.GetBytes("hello");
        var withBom = Encoding.Unicode.GetPreamble().Concat(original).ToArray();

        var document = Read(withBom, out _);

        using var output = new MemoryStream();
        Format.Write(document, output, "test.txt", CancellationToken.None);

        var written = output.ToArray();

        // A UTF-16 preamble, and text that reads back as UTF-16 rather than as
        // UTF-8 bytes that happen to look like words.
        Assert.True(
            written.Length >= 2 && written[0] == 0xFF && written[1] == 0xFE,
            "the file lost its UTF-16 byte order mark");

        Assert.Contains("hello", Encoding.Unicode.GetString(written), StringComparison.Ordinal);
    }

    [Fact]
    public void AUtf8FileIsStillWrittenAsUtf8()
    {
        var document = Read("plain"u8.ToArray(), out _);

        Assert.Contains("plain", Write(document), StringComparison.Ordinal);
    }

    [Fact]
    public void OneLineBecomesOneParagraph()
    {
        var document = Read("first\r\nsecond\r\nthird"u8.ToArray(), out _);

        Assert.Equal(3, document.Blocks.Count);
        Assert.Equal("second", ((TextRun)((Paragraph)document.Blocks[1]).Inlines[0]).Text);
    }

    [Theory]
    [InlineData("a\r\nb", "\r\n")]
    [InlineData("a\nb", "\n")]
    [InlineData("a\rb", "\r")]
    [InlineData("no endings at all", "\r\n")]
    public void TheLineEndingIsDetected(string text, string expected)
    {
        var document = Read(Encoding.UTF8.GetBytes(text), out _);

        Assert.Equal(expected, document.Meta[TxtFormat.LineEndingKey]);
    }

    [Fact]
    public void AFilesOwnLineEndingsAreKeptOnSave()
    {
        // Rewriting every line of a file because it was opened and saved makes
        // a mess of someone else's diff.
        var document = Read("a\nb\nc"u8.ToArray(), out _);

        Assert.Equal("a\nb\nc", Write(document));
    }

    [Fact]
    public void AUtf8BomIsRecognisedAndNotTreatedAsText()
    {
        var bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
        bytes.AddRange("hello"u8);

        var document = Read(bytes.ToArray(), out _);

        Assert.Equal("hello", ((TextRun)((Paragraph)document.Blocks[0]).Inlines[0]).Text);
    }

    [Fact]
    public void Utf8WithoutABomIsReadAsUtf8()
    {
        var document = Read(Encoding.UTF8.GetBytes("caf\u00e9 na\u00efve \u4e2d\u6587"), out var warnings);

        Assert.Equal(
            "caf\u00e9 na\u00efve \u4e2d\u6587",
            ((TextRun)((Paragraph)document.Blocks[0]).Inlines[0]).Text);

        Assert.Empty(warnings);
    }

    [Fact]
    public void SomethingThatIsNotUtf8IsReadAsWindows1252AndSaidSo()
    {
        // 0xE9 alone is not valid UTF-8, and is e-acute in Windows-1252. This
        // is the case the whole encoding guess exists for.
        var bytes = new byte[] { (byte)'c', (byte)'a', (byte)'f', 0xE9 };

        var document = Read(bytes, out var warnings);

        Assert.Equal("caf\u00e9", ((TextRun)((Paragraph)document.Blocks[0]).Inlines[0]).Text);
        Assert.Single(warnings);
        Assert.Contains("Windows-1252", warnings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void AFileEndingInANewlineDoesNotGainAParagraph()
    {
        var document = Read("one\r\ntwo\r\n"u8.ToArray(), out _);

        Assert.Equal(2, document.Blocks.Count);
    }

    [Fact]
    public void ListsGetAMarkerBecausePlainTextHasNoOtherWay()
    {
        var document = new SpDocument(
            [
                Para("first") with { List = new ListInfo(ListKind.Bullet, 0) },
                Para("one") with { List = new ListInfo(ListKind.Number, 0) },
                Para("two") with { List = new ListInfo(ListKind.Number, 0) },
                Para("nested") with { List = new ListInfo(ListKind.Number, 1) },
            ],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        var text = Write(document);

        Assert.Contains("\u2022 first", text, StringComparison.Ordinal);
        Assert.Contains("1. one", text, StringComparison.Ordinal);
        Assert.Contains("2. two", text, StringComparison.Ordinal);
        Assert.Contains("  1. nested", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ATableBecomesTabSeparatedRows()
    {
        var document = new SpDocument(
            [
                new Table(
                    [
                        [new Cell([Para("a")]), new Cell([Para("b")])],
                        [new Cell([Para("c")]), new Cell([Para("d")])],
                    ],
                    null),
            ],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        // Tab-separated, so it pastes into a spreadsheet as columns.
        Assert.Equal("a\tb\r\nc\td", Write(document));
    }

    [Fact]
    public void AnImageBecomesItsAltText()
    {
        var document = new SpDocument(
            [new Paragraph { Inlines = [new ImageRun([1], "image/png", 10, 10, "a chart")] }],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        Assert.Equal("[a chart]", Write(document));
    }

    [Fact]
    public void PreservedAllCapsIsWrittenAsCapitals()
    {
        // Plain text has no formatting, so the only way to carry "this was all
        // caps" is to write it in capitals.
        var document = new SpDocument(
            [
                new Paragraph
                {
                    Inlines = [new TextRun("shouting", new CharStyle { AllCapsPreserved = true })],
                },
            ],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        Assert.Equal("SHOUTING", Write(document));
    }

    [Fact]
    public void TextSurvivesARoundTrip()
    {
        var original = "First line\r\nSecond line\r\n\r\nFourth after a blank";

        var document = Read(Encoding.UTF8.GetBytes(original), out _);

        Assert.Equal(original, Write(document));
    }

    private static Paragraph Para(string text) => new()
    {
        Inlines = [new TextRun(text, new CharStyle())],
    };
}

/// <summary>
/// The formats behave the same in every culture (audit IA-054).
/// </summary>
/// <remarks>
/// The suite is pinned to the invariant culture so it is deterministic, which
/// means it can no longer trip over a culture bug by accident on a
/// contributor's machine. So culture is tested on purpose, here. A document's
/// measurements are written as XML attribute values and must use a full stop
/// whatever the machine's separator is: German and French write 1,5 for one and
/// a half, and a reader expecting 1.5 either refuses the file or reads the
/// wrong number.
/// </remarks>
public class CultureTests
{
    [Theory]
    [InlineData("de-DE")]       // comma decimal separator
    [InlineData("fr-FR")]       // comma, and a different group separator
    [InlineData("tr-TR")]       // dotless i: "I".ToLower() is not "i"
    public void ADocumentRoundTripsTheSameInAnyCulture(string culture)
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;

        try
        {
            System.Globalization.CultureInfo.CurrentCulture =
                new System.Globalization.CultureInfo(culture);

            var document = new SpDocument(
                [
                    new Paragraph
                    {
                        StyleName = "Normal",
                        LineSpacing = 1.5,
                        SpaceBeforePt = 10.5,
                        IndentLeftPt = 36.25,
                        Inlines = [new TextRun("measured", new CharStyle { SizePt = 11.5 })],
                    },
                ],
                new Dictionary<string, string>(),
                new PageSetup("A4", Landscape: true, 36.5, 36.5, 36.5, 36.5),
                new HashSet<string>());

            var odt = new ScratchpadLite.Core.Formats.Odt.OdtFormat { Styles = StyleSheet.Default };

            using var written = new MemoryStream();
            odt.Write(document, written, "test.odt", CancellationToken.None);
            written.Position = 0;

            var read = odt.Read(written, "test.odt", CancellationToken.None).Document;
            var paragraph = Assert.IsType<Paragraph>(read.Blocks[0]);

            // The numbers have to survive, not be rounded to whole points by a
            // parse that gave up at the comma.
            double lineSpacing = paragraph.LineSpacing ?? 0;
            double spaceBefore = paragraph.SpaceBeforePt ?? 0;

            Assert.Equal(1.5, lineSpacing, 2);
            Assert.Equal(10.5, spaceBefore, 2);
            Assert.Equal(36.25, paragraph.IndentLeftPt, 2);
            Assert.Equal("A4", read.Page.Paper);
            Assert.True(read.Page.Landscape);
            Assert.Equal(36.5, read.Page.MarginTopPt, 2);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }
}
