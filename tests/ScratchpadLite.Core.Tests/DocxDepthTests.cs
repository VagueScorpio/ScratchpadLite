using System.IO.Compression;
using System.Text;
using ScratchpadLite.Core.Formats;
using ScratchpadLite.Core.Formats.Docx;
using ScratchpadLite.Core.Model;
using Xunit;

namespace ScratchpadLite.Core.Tests;

/// <summary>
/// The DOCX reader against a document built to nest past what any parser can
/// hold (Section 7.5).
/// </summary>
/// <remarks>
/// There was no test here at all, which is how the gap survived three passes of
/// an audit that had already found the same mistake twice in other layers. The
/// reader's own <c>CheckNesting</c> was added and verified, and it does bound
/// the reader; what nobody checked was what runs before it. The Open XML SDK
/// builds the whole DOM by recursive descent inside
/// <c>MainDocumentPart.get_Document()</c>, so the guard never got a turn:
/// measured on the released .exe, a 4.3 KB file of 5,000 nested tables ended
/// the process with STATUS_STACK_OVERFLOW (<c>0xC00000FD</c>) and wrote nothing
/// to the log, taking every other tab's unsaved work with it.
/// <para>
/// A test at 5,000 or 20,000 levels is only safe to run because the refusal now
/// happens in a streaming pre-scan: a test that reaches its assertion has
/// proved the guard fires upstream of the recursion rather than inside it. If
/// this file ever kills the test host instead of failing, that is the finding.
/// </para>
/// </remarks>
public class DocxDepthTests
{
    private static readonly StyleSheet Styles = StyleSheet.Default;

    /// <summary>
    /// The sizes measured against the released .exe: the first three were
    /// refused correctly by the reader's own guard, and the rest killed it.
    /// </summary>
    [Theory]
    [InlineData(1_400)]
    [InlineData(3_500)]
    [InlineData(5_000)]
    [InlineData(20_000)]
    public void ADocxNestedPastEveryParserIsRefusedRatherThanCrashing(int levels)
    {
        using var file = NestedTables(levels);

        var format = new DocxFormat { Styles = Styles };

        var refused = Assert.Throws<DocumentTooDeepException>(
            () => format.Read(file, "deep.docx", CancellationToken.None));

        Assert.Contains("nests its markup", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// And a refusal, not a failure - so the one arm in <c>DocumentIo</c> that
    /// turns a Section 7.5 refusal into a sentence catches it.
    /// </summary>
    [Fact]
    public void TheRefusalIsAContentRefusal()
    {
        using var file = NestedTables(5_000);

        var format = new DocxFormat { Styles = Styles };

        Assert.Throws<DocumentTooDeepException>(
            () => format.Read(file, "deep.docx", CancellationToken.None));

        Assert.True(typeof(ContentRefusedException).IsAssignableFrom(typeof(DocumentTooDeepException)));
    }

    /// <summary>
    /// The pre-scan does not narrow what opens. Thirty nested tables is far
    /// past anything Word's own editor will build and well inside the block
    /// limit, so it has to read.
    /// </summary>
    [Fact]
    public void NestingWellInsideTheLimitStillReads()
    {
        using var file = NestedTables(30);

        var format = new DocxFormat { Styles = Styles };
        var document = format.Read(file, "nested.docx", CancellationToken.None).Document;

        var depth = 0;
        var blocks = document.Blocks;

        while (blocks.Count > 0 && blocks[0] is Table table)
        {
            depth++;
            blocks = table.Rows[0][0].Blocks;
        }

        Assert.Equal(30, depth);
    }

    /// <summary>
    /// The pre-scan never gets there first for a document the block limit is
    /// the right judge of.
    /// </summary>
    /// <remarks>
    /// This is what ties <c>MaxXmlDepth</c> to <c>MaxBlockDepth</c> instead of
    /// to a guess. The reader counts two levels per nested table - the table,
    /// then the blocks in its cell - and each of those costs three XML
    /// elements, so a cap on elements set too low would quietly start refusing
    /// documents with a message about markup where the honest answer is about
    /// nesting. Rather than hard-code where the boundary falls, this walks up
    /// to it and asserts whose words the refusal is in.
    /// </remarks>
    [Fact]
    public void TheXmlScanNeverPreemptsTheReadersOwnRefusal()
    {
        var format = new DocxFormat { Styles = Styles };
        DocumentTooDeepException? refused = null;
        var deepestThatRead = 0;

        for (var levels = 1; levels <= 80 && refused is null; levels++)
        {
            using var file = NestedTables(levels);

            try
            {
                format.Read(file, "nested.docx", CancellationToken.None);
                deepestThatRead = levels;
            }
            catch (DocumentTooDeepException ex)
            {
                refused = ex;
            }
        }

        Assert.True(deepestThatRead > 0, "some nesting has to read");
        Assert.NotNull(refused);
        Assert.Contains("nests its elements", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A part that is damaged is still reported by whoever reads it properly,
    /// not by the depth scan.
    /// </summary>
    /// <remarks>
    /// The scan sees every part before the SDK does, so if it threw on
    /// malformed XML it would quietly take over the error message for the most
    /// common kind of damage there is - a truncated download.
    /// </remarks>
    [Fact]
    public void ATruncatedPartIsNotTheDepthScansToReport()
    {
        using var file = NestedTables(2, truncate: true);

        var format = new DocxFormat { Styles = Styles };

        var thrown = Record.Exception(
            () => format.Read(file, "broken.docx", CancellationToken.None));

        Assert.NotNull(thrown);
        Assert.IsNotType<DocumentTooDeepException>(thrown);
    }

    /// <summary>
    /// Builds a real package with this program's own writer, then replaces
    /// <c>word/document.xml</c> with the nested one.
    /// </summary>
    /// <remarks>
    /// Written this way rather than by hand so that everything except the one
    /// part under test is a file the app itself produced and the SDK itself
    /// validates elsewhere.
    /// </remarks>
    private static MemoryStream NestedTables(int levels, bool truncate = false)
    {
        var file = new MemoryStream();

        new DocxFormat { Styles = Styles }.Write(
            new SpDocument(
                [new Paragraph { Inlines = [new TextRun("seed", new CharStyle())] }],
                new Dictionary<string, string>(),
                new PageSetup(),
                new HashSet<string>()),
            file,
            "seed.docx",
            CancellationToken.None);

        var xml = new StringBuilder();
        xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        xml.Append("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>");

        for (var i = 0; i < levels; i++)
        {
            xml.Append("<w:tbl><w:tr><w:tc>");
        }

        xml.Append("<w:p><w:r><w:t>bottom</w:t></w:r></w:p>");

        if (!truncate)
        {
            for (var i = 0; i < levels; i++)
            {
                xml.Append("</w:tc></w:tr></w:tbl>");
            }

            xml.Append("</w:body></w:document>");
        }

        file.Position = 0;

        using (var archive = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            var part = archive.GetEntry("word/document.xml")
                       ?? throw new InvalidOperationException("the writer produced no document part");

            using var stream = part.Open();
            stream.SetLength(0);

            var bytes = Encoding.UTF8.GetBytes(xml.ToString());
            stream.Write(bytes, 0, bytes.Length);
        }

        file.Position = 0;

        return file;
    }
}
