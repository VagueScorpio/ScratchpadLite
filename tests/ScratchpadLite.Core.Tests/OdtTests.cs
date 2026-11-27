using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using ScratchpadLite.Core.Formats.Odt;
using ScratchpadLite.Core.Model;
using Xunit;
using Xunit.Abstractions;
using static ScratchpadLite.Tests.Shared.Ir;

namespace ScratchpadLite.Core.Tests;

/// <summary>
/// OpenDocument text (Section 7.2), checked the same two ways as .docx.
/// </summary>
/// <remarks>
/// There is no OpenXmlValidator for ODT, so the structural half of the check is
/// written out by hand here: the zip rules LibreOffice enforces, every part
/// being well-formed XML, and every style a paragraph or run names actually
/// existing. Those three are what a repair prompt in LibreOffice usually means.
/// <para>
/// The namespace URIs below are spelled out rather than taken from
/// <c>OdtXml</c> on purpose. A test that uses the writer's own constants cannot
/// catch a wrong namespace, because it would be wrong in both places at once.
/// </para>
/// </remarks>
public class OdtTests(ITestOutputHelper output)
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private const string StyleNs = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private const string TableNs = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    private const string Mimetype = "application/vnd.oasis.opendocument.text";

    private static readonly OdtFormat Format = new() { Styles = StyleSheet.Default };

    // --- the round trip ----------------------------------------------------

    private SpDocument RoundTrip(SpDocument document)
    {
        using var file = Written(document);

        CheckTheZipRules(file);

        file.Position = 0;
        var result = Format.Read(file, "test.odt", CancellationToken.None);

        foreach (var warning in result.Warnings)
        {
            output.WriteLine("warning: " + warning);
        }

        return result.Document;
    }

    private void Same(SpDocument before, SpDocument after)
    {
        var empty = new HashSet<string>();

        var expected = IrNormalizer.Normalize(before) with { FontsUsed = empty };
        var actual = IrNormalizer.Normalize(after) with { FontsUsed = empty };

        if (!IrComparer.Exactly(expected, actual))
        {
            output.WriteLine("=== written ===");
            output.WriteLine(IrNormalizer.Describe(expected));
            output.WriteLine("=== read back ===");
            output.WriteLine(IrNormalizer.Describe(actual));

            Assert.Fail("the document changed on the way through an .odt; see the output above");
        }
    }

    [Fact]
    public void AnEmptyDocumentIsWellFormed()
    {
        using var file = Written(SpDocument.Empty);

        CheckTheZipRules(file);
    }

    [Fact]
    public void PlainTextSurvives()
    {
        var document = Document(Text("Hello, world."));

        Same(document, RoundTrip(document));
    }

    [Theory]
    [InlineData("Normal")]
    [InlineData("Title")]
    [InlineData("Subtitle")]
    [InlineData("Heading 1")]
    [InlineData("Heading 3")]
    [InlineData("Heading 6")]
    [InlineData("Quote")]
    [InlineData("Code")]
    public void EveryParagraphStyleSurvivesByName(string styleName)
    {
        var document = Document(Text("text", styleName: styleName));

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void CharacterFormattingSurvives()
    {
        var document = Document(new Paragraph
        {
            Inlines =
            [
                new TextRun("bold", new CharStyle { Bold = true }),
                new TextRun("italic", new CharStyle { Italic = true }),
                new TextRun("struck", new CharStyle { Strike = true }),
                new TextRun("under", new CharStyle { Underline = UnderlineKind.Single }),
            ],
        });

        Same(document, RoundTrip(document));
    }

    [Theory]
    [InlineData(UnderlineKind.Single)]
    [InlineData(UnderlineKind.Double)]
    [InlineData(UnderlineKind.Dotted)]
    [InlineData(UnderlineKind.Dashed)]
    [InlineData(UnderlineKind.Wavy)]
    public void EveryUnderlineKindSurvives(UnderlineKind kind)
    {
        var document = Document(Text("text", new CharStyle { Underline = kind }));

        Same(document, RoundTrip(document));
    }

    [Theory]
    [InlineData(VAlign.Super)]
    [InlineData(VAlign.Sub)]
    public void SuperscriptAndSubscriptSurvive(VAlign vertical)
    {
        var document = Document(Text("x", new CharStyle { Vertical = vertical }));

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void FontsSizesAndColoursSurvive()
    {
        var document = Document(Text(
            "text",
            new CharStyle
            {
                Family = "Georgia",
                SizePt = 13.5,
                Color = "#C00000",
                Highlight = "#FFFF00",
            }));

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void AlignmentIndentsAndSpacingSurvive()
    {
        var document = Document(
            Text("centred") with { Align = Align.Center },
            Text("justified") with { Align = Align.Justify },
            Text("indented") with
            {
                IndentLeftPt = 36,
                IndentRightPt = 18,
                SpaceBeforePt = 12,
                SpaceAfterPt = 6,
                LineSpacing = 1.5,
            });

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void APageBreakSurvives()
    {
        var document = Document(Text("one"), Text("two") with { PageBreakBefore = true });

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void ListsSurvive()
    {
        var document = Document(
            Text("one") with { List = new ListInfo(ListKind.Bullet, 0) },
            Text("nested") with { List = new ListInfo(ListKind.Bullet, 1) },
            Text("two") with { List = new ListInfo(ListKind.Bullet, 0) });

        Same(document, RoundTrip(document));
    }

    [Theory]
    [InlineData("decimal")]
    [InlineData("lowerLetter")]
    [InlineData("upperLetter")]
    [InlineData("lowerRoman")]
    [InlineData("upperRoman")]
    public void EveryNumberFormatSurvives(string format)
    {
        var document = Document(
            Text("item") with { List = new ListInfo(ListKind.Number, 0, format) });

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void ANumberedListThatStartsPartWayThroughSurvives()
    {
        var document = Document(
            Text("seven") with { List = new ListInfo(ListKind.Number, 0, "decimal", 7) });

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void ABulletedListFollowedByANumberedOneStaysTwoLists()
    {
        var document = Document(
            Text("bullet") with { List = new ListInfo(ListKind.Bullet, 0) },
            Text("number") with { List = new ListInfo(ListKind.Number, 0) });

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void ATableSurvives()
    {
        var document = Document(new Table(
            [
                [new Cell([Text("a")]), new Cell([Text("b")])],
                [new Cell([Text("c")]), new Cell([Text("d")])],
            ],
            ColWidthsPt: [120, 80]));

        var table = Assert.IsType<Table>(RoundTrip(document).Blocks[0]);

        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("a", FirstText(table.Rows[0][0]));
        Assert.Equal("d", FirstText(table.Rows[1][1]));
        Assert.NotNull(table.ColWidthsPt);
        Assert.Equal(120, table.ColWidthsPt![0], 1);
    }

    [Fact]
    public void ATableWithSpansAndShadingSurvives()
    {
        var document = Document(new Table(
            [
                [new Cell([Text("wide")], ColSpan: 2, Shading: "#EEEEEE")],
                [new Cell([Text("tall")], RowSpan: 2), new Cell([Text("x")])],
                [new Cell([Text("y")])],
            ],
            ColWidthsPt: null));

        var table = Assert.IsType<Table>(RoundTrip(document).Blocks[0]);

        Assert.Equal(2, table.Rows[0][0].ColSpan);
        Assert.Equal("#EEEEEE", table.Rows[0][0].Shading);
        Assert.Equal(2, table.Rows[1][0].RowSpan);

        // ODT writes a covered-table-cell for the rest of a vertical merge, and
        // the reader must not hand it back as a cell.
        Assert.Single(table.Rows[2]);
    }

    [Fact]
    public void AnImageSurvivesWithItsExactBytes()
    {
        var png = MinimalPng();
        var document = Document(new Paragraph
        {
            Inlines = [new ImageRun(png, "image/png", 48, 24, "a red dot")],
        });

        var paragraph = Assert.IsType<Paragraph>(RoundTrip(document).Blocks[0]);
        var image = Assert.IsType<ImageRun>(paragraph.Inlines[0]);

        Assert.Equal(png, image.Data);
        Assert.Equal("image/png", image.Mime);
        Assert.Equal(48, image.WidthPt, 1);
        Assert.Equal(24, image.HeightPt, 1);
        Assert.Equal("a red dot", image.Alt);
    }

    [Fact]
    public void AnImageIsListedInTheManifest()
    {
        // LibreOffice will open a file whose picture is missing from the
        // manifest, and show a blank frame instead of the picture.
        var document = Document(new Paragraph
        {
            Inlines = [new ImageRun(MinimalPng(), "image/png", 32, 32)],
        });

        using var file = Written(document);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);

        var picture = Assert.Single(
            zip.Entries,
            e => e.FullName.StartsWith("Pictures/", StringComparison.Ordinal));
        var manifest = Xml(zip, "META-INF/manifest.xml");

        var listed = manifest.Root!
            .Elements(XName.Get("file-entry", ManifestNs))
            .Select(e => e.Attribute(XName.Get("full-path", ManifestNs))?.Value)
            .ToList();

        Assert.Contains(picture.FullName, listed);
        Assert.Contains("/", listed);
        Assert.Contains("content.xml", listed);
    }

    [Fact]
    public void ALinkSurvives()
    {
        var document = Document(Text(
            "a link",
            new CharStyle { Link = "https://example.com/page" }));

        var paragraph = Assert.IsType<Paragraph>(RoundTrip(document).Blocks[0]);
        var run = Assert.IsType<TextRun>(paragraph.Inlines[0]);

        Assert.Equal(
            IrNormalizer.NormalizeLink("https://example.com/page"),
            run.Style.Link);
    }

    [Fact]
    public void ALineBreakSurvives()
    {
        var document = Document(new Paragraph
        {
            Inlines =
            [
                new TextRun("before", new CharStyle()),
                new LineBreak(),
                new TextRun("after", new CharStyle()),
            ],
        });

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void AHorizontalRuleSurvives()
    {
        var document = Document(Text("above"), new HorizontalRule(), Text("below"));

        Same(document, RoundTrip(document));
    }

    [Fact]
    public void PageSetupAndMetadataSurvive()
    {
        var document = new SpDocument(
            [Text("content")],
            new Dictionary<string, string> { ["title"] = "A Title", ["author"] = "Someone" },
            new PageSetup("A4", Landscape: true, 36, 36, 54, 54),
            new HashSet<string>());

        var after = RoundTrip(document);

        Assert.Equal("A4", after.Page.Paper);
        Assert.True(after.Page.Landscape);
        Assert.Equal(36, after.Page.MarginTopPt, 1);
        Assert.Equal(54, after.Page.MarginLeftPt, 1);
        Assert.Equal("A Title", after.Meta["title"]);
        Assert.Equal("Someone", after.Meta["author"]);
    }

    [Fact]
    public void RunsOfSpacesAreNotCollapsed()
    {
        // ODT folds whitespace like HTML does, so a run of spaces has to go out
        // as <text:s text:c="n"/> or the words move.
        var document = Document(Text("one     two"));

        // On the way back the spaces arrive as their own run, so the text is
        // compared after the normalizer has merged them again.
        Assert.Equal("one     two", AllText(RoundTrip(document)));
    }

    [Fact]
    public void ATabSurvives()
    {
        var document = Document(Text("before	after"));

        Assert.Equal("before	after", AllText(RoundTrip(document)));
    }

    [Fact]
    public void EverythingAtOnceSurvives()
    {
        var document = new SpDocument(
            [
                Text("The Title", styleName: "Title"),
                Text("Heading", styleName: "Heading 1"),
                new Paragraph
                {
                    Inlines =
                    [
                        new TextRun("Mixed ", new CharStyle()),
                        new TextRun("bold", new CharStyle { Bold = true }),
                        new TextRun(", ", new CharStyle()),
                        new TextRun("wavy", new CharStyle { Underline = UnderlineKind.Wavy }),
                        new TextRun(", ", new CharStyle()),
                        new TextRun("x", new CharStyle { Vertical = VAlign.Super }),
                        new TextRun(" and a ", new CharStyle()),
                        new TextRun("link", new CharStyle { Link = "https://example.com" }),
                        new TextRun(".", new CharStyle()),
                    ],
                },
                Text("quoted", styleName: "Quote"),
                Text("bullet") with { List = new ListInfo(ListKind.Bullet, 0) },
                Text("numbered") with { List = new ListInfo(ListKind.Number, 0) },
                new HorizontalRule(),
                new Table(
                    [[new Cell([Text("one")]), new Cell([Text("two")])]],
                    ColWidthsPt: [100, 100]),
                new Paragraph { Inlines = [new ImageRun(MinimalPng(), "image/png", 32, 32)] },
                Text("The end.") with { Align = Align.Center },
            ],
            new Dictionary<string, string> { ["title"] = "Everything" },
            new PageSetup(),
            new HashSet<string>());

        var after = RoundTrip(document);

        Assert.Equal("Title", ((Paragraph)after.Blocks[0]).StyleName);
        Assert.Equal("Heading 1", ((Paragraph)after.Blocks[1]).StyleName);

        var mixed = (Paragraph)after.Blocks[2];
        Assert.True(((TextRun)mixed.Inlines[1]).Style.Bold);
        Assert.Equal(UnderlineKind.Wavy, ((TextRun)mixed.Inlines[3]).Style.Underline);
        Assert.Equal(VAlign.Super, ((TextRun)mixed.Inlines[5]).Style.Vertical);

        Assert.Equal("Everything", after.Meta["title"]);
        Assert.Contains(after.Blocks, b => b is HorizontalRule);
        Assert.Contains(after.Blocks, b => b is Table);
        Assert.Contains(after.Blocks, b => b is Paragraph { Inlines: [ImageRun, ..] });
    }

    // --- the structural rules ----------------------------------------------

    [Fact]
    public void TheMimetypeEntryIsFirstAndStored()
    {
        using var file = Written(Document(Text("anything")));
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);

        // Both halves matter. LibreOffice will open a file whose mimetype entry
        // is compressed, but a desktop that sniffs the file by reading the
        // fixed offset the spec promises will not know what it is.
        Assert.Equal("mimetype", zip.Entries[0].FullName);
        Assert.Equal(zip.Entries[0].Length, zip.Entries[0].CompressedLength);

        using var reader = new StreamReader(zip.Entries[0].Open());

        Assert.Equal(Mimetype, reader.ReadToEnd());
    }

    [Fact]
    public void TheMimetypeIsAtTheOffsetTheSpecPromises()
    {
        // The strongest form of the rule, and the reason for the one above:
        // the media type is meant to be readable from byte 38 of the file
        // without unzipping anything.
        using var file = Written(Document(Text("anything")));
        var bytes = file.ToArray();

        Assert.Equal(Mimetype, System.Text.Encoding.ASCII.GetString(bytes, 38, Mimetype.Length));
    }

    [Fact]
    public void EveryPartIsPresentAndWellFormed()
    {
        using var file = Written(Document(Text("anything")));
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);

        foreach (var required in new[]
                 {
                     "META-INF/manifest.xml", "content.xml", "styles.xml", "meta.xml",
                 })
        {
            Assert.NotNull(zip.GetEntry(required));

            // Throws on anything malformed, which is the check.
            var xml = Xml(zip, required);

            Assert.NotNull(xml.Root);
        }
    }

    [Fact]
    public void EveryStyleAParagraphOrRunNamesExists()
    {
        // A dangling style name is the other common cause of a repair prompt:
        // the file parses, and then the name resolves to nothing.
        var document = new SpDocument(
            [
                Text("The Title", styleName: "Title"),
                Text("Heading", styleName: "Heading 2"),
                Text("centred", new CharStyle { Bold = true, Family = "Georgia", SizePt = 14 })
                    with { Align = Align.Center, SpaceBeforePt = 18 },
                Text("bullet") with { List = new ListInfo(ListKind.Bullet, 0) },
                Text("numbered") with { List = new ListInfo(ListKind.Number, 1, "lowerRoman") },
                new Table(
                    [[new Cell([Text("a")], Shading: "#EEEEEE"), new Cell([Text("b")])]],
                    ColWidthsPt: [90, 90]),
                new Paragraph { Inlines = [new ImageRun(MinimalPng(), "image/png", 20, 20)] },
            ],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string>());

        using var file = Written(document);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);

        var content = Xml(zip, "content.xml");
        var styles = Xml(zip, "styles.xml");

        var declared = Declared(content).Concat(Declared(styles)).ToHashSet(StringComparer.Ordinal);

        output.WriteLine($"{declared.Count} styles declared");

        var referenced = content.Descendants()
            .SelectMany(e => e.Attributes())
            .Where(a => a.Name.NamespaceName is TextNs or TableNs or StyleNs
                        && a.Name.LocalName is "style-name" or "text-style-name"
                            or "default-cell-style-name" or "parent-style-name")
            .Select(a => a.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(referenced);

        foreach (var name in referenced)
        {
            Assert.True(declared.Contains(name), $"content.xml names a style that no part declares: {name}");
        }

        // And the lists point at a list style that exists too.
        var listStyles = content.Descendants(XName.Get("list", TextNs))
            .Select(e => e.Attribute(XName.Get("style-name", TextNs))?.Value)
            .Where(n => n is not null)
            .Distinct(StringComparer.Ordinal);

        foreach (var name in listStyles)
        {
            Assert.True(declared.Contains(name!), $"a list names a style that no part declares: {name}");
        }
    }

    [Fact]
    public void NoPartDeclaresTheSameStyleTwice()
    {
        // Two automatic styles with one name is how a de-duplicating style
        // table goes wrong, and LibreOffice silently keeps whichever it read
        // last.
        var document = Document(
            Text("one", new CharStyle { Bold = true }),
            Text("two", new CharStyle { Bold = true }),
            Text("three", new CharStyle { Italic = true }));

        using var file = Written(document);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);

        foreach (var part in new[] { "content.xml", "styles.xml" })
        {
            var names = Declared(Xml(zip, part)).ToList();

            Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Fact]
    public void TwoRunsWithTheSameFormattingShareOneStyle()
    {
        // Not a correctness rule, a size one: a page of bold text should not
        // produce a page of identical style definitions.
        var document = Document(
            Text("one", new CharStyle { Bold = true }),
            Text("two", new CharStyle { Bold = true }),
            Text("three", new CharStyle { Bold = true }));

        using var file = Written(document);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);

        var content = Xml(zip, "content.xml");

        var textStyles = content.Descendants(XName.Get("style", StyleNs))
            .Count(e => e.Attribute(XName.Get("family", StyleNs))?.Value == "text");

        Assert.Equal(1, textStyles);
    }

    [Fact]
    public void SomethingThatIsNotAnOdtIsRefusedRatherThanCrashing()
    {
        using var notAnOdt = new MemoryStream("this is not a zip at all"u8.ToArray());

        AssertRefusedNotCrashed(
            () => Format.Read(notAnOdt, "broken.odt", CancellationToken.None));
    }

    /// <summary>
    /// The call fails in a way the open path can explain, rather than in any
    /// way at all (audit IA-052).
    /// </summary>
    /// <remarks>
    /// These tests used ThrowsAny&lt;Exception&gt;, which a
    /// NullReferenceException satisfies just as well as a refusal - so a test
    /// named "refused rather than crashing" passed when the reader crashed.
    /// The set below is the one DocumentIo.Explain actually handles, so
    /// anything outside it reaches the user as "could not be opened" with no
    /// reason, or not at all.
    /// </remarks>
    private static void AssertRefusedNotCrashed(Action read)
    {
        var refusal = Assert.ThrowsAny<Exception>(read);

        Assert.True(
            refusal is InvalidDataException
                or System.IO.FileFormatException
                or ScratchpadLite.Core.Formats.ContentRefusedException
                or System.Xml.XmlException,
            $"refused with {refusal.GetType().Name}, which the open path does not explain: "
            + refusal.Message);
    }

    [Fact]
    public void AZipThatIsNotAnOdtIsRefusedRatherThanCrashing()
    {
        using var file = new MemoryStream();

        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("hello.txt").Open());
            writer.Write("not a document");
        }

        file.Position = 0;

        AssertRefusedNotCrashed(() => Format.Read(file, "broken.odt", CancellationToken.None));
    }

    // --- helpers ------------------------------------------------------------

    /// <summary>
    /// The zip-level rules, checked on every file any test in here writes
    /// rather than only in the tests named after them.
    /// </summary>
    private void CheckTheZipRules(MemoryStream file)
    {
        file.Position = 0;

        using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);

        Assert.Equal("mimetype", zip.Entries[0].FullName);
        Assert.Equal(zip.Entries[0].Length, zip.Entries[0].CompressedLength);
        Assert.NotNull(zip.GetEntry("content.xml"));

        file.Position = 0;
    }

    /// <summary>All the text of a document, runs joined back together.</summary>
    private static string AllText(SpDocument document) =>
        string.Concat(
            IrNormalizer.Normalize(document).Blocks
                .OfType<Paragraph>()
                .SelectMany(p => p.Inlines)
                .OfType<TextRun>()
                .Select(r => r.Text));

    private static IEnumerable<string> Declared(XDocument part) =>
        part.Descendants()
            .Where(e => e.Name == XName.Get("style", StyleNs)
                        || e.Name == XName.Get("list-style", TextNs))
            .Select(e => e.Attribute(XName.Get("name", StyleNs))?.Value)
            .Where(n => !string.IsNullOrEmpty(n))
            .Select(n => n!);

    private static XDocument Xml(ZipArchive zip, string path)
    {
        using var stream = zip.GetEntry(path)!.Open();

        // No DTD, no external resolution: the same settings the reader uses.
        using var reader = XmlReader.Create(
            stream,
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });

        return XDocument.Load(reader);
    }

    private static MemoryStream Written(SpDocument document)
    {
        var file = new MemoryStream();
        Format.Write(document, file, "test.odt", CancellationToken.None);
        file.Position = 0;

        return file;
    }

}

/// <summary>
/// The page geometry other readers actually consult (audit IA-022).
/// </summary>
/// <remarks>
/// The writer emitted a style:page-layout and nothing that referred to it. ODF
/// applies page size and margins through a master page, so every reader but
/// this one fell back to its own default: A4 landscape with custom margins
/// came back as Letter portrait in LibreOffice. This program's own reader looks
/// the layout up directly, which is exactly why the round-trip tests were happy
/// - they proved only that it agreed with itself.
/// </remarks>
public class OdtMasterPageTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string StyleNs = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";

    [Fact]
    public void TheWrittenPageLayoutIsReferencedByAMasterPage()
    {
        var document = new SpDocument(
            [new Paragraph { Inlines = [new TextRun("page setup", new CharStyle())] }],
            new Dictionary<string, string>(),
            new PageSetup("A4", Landscape: true, 36, 36, 36, 36),
            new HashSet<string>());

        var format = new OdtFormat { Styles = StyleSheet.Default };

        using var written = new MemoryStream();
        format.Write(document, written, "test.odt", CancellationToken.None);
        written.Position = 0;

        using var zip = new ZipArchive(written, ZipArchiveMode.Read);
        using var entry = zip.GetEntry("styles.xml")!.Open();

        var styles = XDocument.Load(entry);

        var layouts = styles.Descendants(XName.Get("page-layout", StyleNs))
            .Select(e => e.Attribute(XName.Get("name", StyleNs))?.Value)
            .Where(name => name is not null)
            .ToList();

        Assert.NotEmpty(layouts);

        var masters = styles.Descendants(XName.Get("master-page", StyleNs)).ToList();

        Assert.NotEmpty(masters);

        // Every master page has to point at a layout that is really there, and
        // at least one layout has to be pointed at - otherwise the geometry is
        // written and orphaned, which is the defect.
        var referenced = masters
            .Select(m => m.Attribute(XName.Get("page-layout-name", StyleNs))?.Value)
            .Where(name => name is not null)
            .ToList();

        Assert.NotEmpty(referenced);

        foreach (var name in referenced)
        {
            Assert.Contains(name, layouts);
        }

        // master-styles has to be a real part of the document, not loose.
        Assert.NotEmpty(styles.Descendants(XName.Get("master-styles", OfficeNs)));
    }
}

/// <summary>
/// The ODT reader against documents it did not write (audit IA-056, IA-003).
/// </summary>
/// <remarks>
/// Every other test for this reader round-trips through this program's own
/// writer, which - as CLAUDE.md puts it - "only proves this program agrees with
/// itself". These packages are written by hand, so the expected answer comes
/// from the ODF specification rather than from the writer. The nested-table
/// case is the one that mattered: the reader collected rows with Descendants
/// instead of Elements, so a nested table's rows became the outer table's too
/// and the work was exponential in depth. 736 bytes produced 16,777,215 rows
/// and 8,388,608 copies of one paragraph. A round trip could not see it,
/// because the writer never produces the shape that triggers it.
/// </remarks>
public class OdtHandWrittenTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(12)]
    public void NestedTablesReadAsOneRowPerLevel(int levels)
    {
        using var file = Package(NestedTables(levels));

        var format = new OdtFormat { Styles = StyleSheet.Default };
        var document = format.Read(file, "nested.odt", CancellationToken.None).Document;

        // One table, one row, one cell, at every level - and exactly one
        // "LEAF" in the whole document however deep it goes.
        var table = Assert.IsType<Table>(Assert.Single(document.Blocks));

        var depth = 0;
        var current = table;

        while (true)
        {
            depth++;

            Assert.Single(current.Rows);
            Assert.Single(current.Rows[0]);

            var blocks = current.Rows[0][0].Blocks;

            if (blocks.Count == 1 && blocks[0] is Table inner)
            {
                current = inner;
                continue;
            }

            break;
        }

        Assert.Equal(levels, depth);
        Assert.Equal(1, CountLeaves(document.Blocks));
    }

    /// <summary>
    /// The reader's own recursion is bounded, not just the IR walkers
    /// downstream of it.
    /// </summary>
    /// <remarks>
    /// Limits.CheckDepth runs where a file becomes IR, which is after this
    /// reader has recursed, so it could not protect the reader. 20,000 nested
    /// text:span elements - a few hundred bytes after deflate - overflowed the
    /// stack inside ReadInlines/ReadInlineElement, and a
    /// StackOverflowException cannot be caught: the handlers never ran and the
    /// process died with every other tab's unsaved work.
    /// <para>
    /// 20,000 is five times past where the measured deaths began, so a test
    /// that reaches this assertion has also proved the checker itself survives
    /// what it catches.
    /// </para>
    /// </remarks>
    [Theory]
    [InlineData(20000)]
    [InlineData(500)]
    public void ADeeplyNestedSpanIsRefusedRatherThanCrashing(int levels)
    {
        using var file = Package(NestedSpans(levels));

        var format = new OdtFormat { Styles = StyleSheet.Default };

        var refused = Assert.Throws<ScratchpadLite.Core.Formats.DocumentTooDeepException>(
            () => format.Read(file, "deep.odt", CancellationToken.None));

        Assert.Contains(
            ScratchpadLite.Core.Formats.Limits.MaxBlockDepth.ToString(System.Globalization.CultureInfo.InvariantCulture),
            refused.Message,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// And the limit does not refuse a document anybody could really write.
    /// </summary>
    [Fact]
    public void NestingWellInsideTheLimitStillReads()
    {
        using var file = Package(NestedSpans(20));

        var format = new OdtFormat { Styles = StyleSheet.Default };
        var document = format.Read(file, "shallow.odt", CancellationToken.None).Document;

        Assert.Equal(1, CountLeaves(document.Blocks));
    }

    /// <summary>k levels of nested text:span around one word, in one paragraph.</summary>
    private static string NestedSpans(int levels)
    {
        var text = new System.Text.StringBuilder("<text:p>");

        for (var i = 0; i < levels; i++)
        {
            text.Append("<text:span>");
        }

        text.Append("LEAF");

        for (var i = 0; i < levels; i++)
        {
            text.Append("</text:span>");
        }

        return text.Append("</text:p>").ToString();
    }

    private static int CountLeaves(IReadOnlyList<Block> blocks)
    {
        var total = 0;

        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    total += paragraph.Inlines
                        .OfType<TextRun>()
                        .Count(r => r.Text.Contains("LEAF", StringComparison.Ordinal));
                    break;

                case Table table:
                    foreach (var row in table.Rows)
                    {
                        foreach (var cell in row)
                        {
                            total += CountLeaves(cell.Blocks);
                        }
                    }

                    break;

                default:
                    break;
            }
        }

        return total;
    }

    /// <summary>k levels of nested single-cell tables around one paragraph.</summary>
    private static string NestedTables(int levels)
    {
        var body = "<text:p>LEAF</text:p>";

        for (var i = 0; i < levels; i++)
        {
            body =
                $"<table:table table:name=\"T{i}\">"
                + "<table:table-row><table:table-cell>"
                + body
                + "</table:table-cell></table:table-row>"
                + "</table:table>";
        }

        return body;
    }

    /// <summary>A minimal, valid .odt around the given body XML.</summary>
    private static MemoryStream Package(string body)
    {
        const string ContentTemplate =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
            + "<office:document-content"
            + " xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\""
            + " xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\""
            + " xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\""
            + " office:version=\"1.3\">"
            + "<office:body><office:text>{0}</office:text></office:body>"
            + "</office:document-content>";

        var file = new MemoryStream();

        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            // mimetype first and uncompressed, as ODF requires.
            using (var mime = new StreamWriter(
                       zip.CreateEntry("mimetype", CompressionLevel.NoCompression).Open()))
            {
                mime.Write("application/vnd.oasis.opendocument.text");
            }

            using var content = new StreamWriter(zip.CreateEntry("content.xml").Open());
            content.Write(string.Format(
                System.Globalization.CultureInfo.InvariantCulture, ContentTemplate, body));
        }

        file.Position = 0;

        return file;
    }
}
