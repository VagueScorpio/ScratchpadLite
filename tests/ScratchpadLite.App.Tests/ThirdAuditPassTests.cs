using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using ScratchpadLite.App.Bridge;
using ScratchpadLite.Core.Formats;
using ScratchpadLite.Core.Formats.Markdown;
using ScratchpadLite.Core.Model;
using Xunit;
using static ScratchpadLite.Tests.Shared.Ir;

namespace ScratchpadLite.App.Tests;

/// <summary>
/// The third pass over <c>audit/AUDIT_REPORT_v1.0.md</c>: the findings still
/// open after the second pass, where checking them needs the editor.
/// </summary>
[Collection(nameof(AppHost))]
public class ThirdAuditPassTests
{
    private static readonly StyleSheet Styles = StyleSheet.Default;

    private static SpDocument Walked(SpDocument document) =>
        AppHost.Run(() => FlowWalker.Walk(FlowBuilder.Build(document, Styles), Styles));

    /// <summary>
    /// IA-189. The walker's own remarks promise a run is recorded as the
    /// difference between its effective values and its paragraph style.
    /// Family and size honoured that; bold and italic compared against a
    /// constant, so every run of a Heading 1 came back claiming bold of its
    /// own.
    /// </summary>
    [Fact]
    public void AHeadingRunDoesNotClaimBoldOfItsOwn()
    {
        Assert.True(Styles["Heading 1"].Bold, "the fixture needs a bold heading style");

        var run = FirstRun(Walked(Document(Text("Chapter One", styleName: "Heading 1"))));

        Assert.Null(run.Style.Bold);
    }

    /// <summary>
    /// IA-189, the other half: a run the user really did bold inside a plain
    /// paragraph still says so, or the fix has traded one wrong answer for
    /// another.
    /// </summary>
    [Fact]
    public void ARunBoldedAgainstItsStyleStillSaysSo()
    {
        var run = FirstRun(Walked(Document(Text("loud", new CharStyle { Bold = true }))));

        Assert.True(run.Style.Bold);
    }

    /// <summary>
    /// IA-189, the case that could not be expressed at all before: a run the
    /// user un-bolded inside a heading. <c>false</c> here used to be
    /// indistinguishable from "inherits a style that is not bold".
    /// </summary>
    [Fact]
    public void ARunUnboldedInsideAHeadingSaysSoRatherThanInheriting()
    {
        var run = FirstRun(Walked(
            Document(Text("quiet", new CharStyle { Bold = false }, "Heading 1"))));

        Assert.False(run.Style.Bold);
    }

    /// <summary>
    /// IA-189's live consequence, and the reason it turned out to be worse
    /// than the report's own reading of it. The Markdown reader gives a
    /// heading's run no weight of its own; with a non-nullable
    /// <c>CharStyle.Bold</c> that arrived as an explicit <c>false</c>, which
    /// the bridge applied as <c>FontWeights.Normal</c> - so the heading was
    /// laid out in the editor with its text not bold, inside a paragraph that
    /// was.
    /// </summary>
    /// <remarks>
    /// Measured rather than argued: with the bridge's old
    /// <c>character.Bold != style.Bold</c> this reports
    /// <c>paragraph=Bold, run=Normal</c>.
    /// </remarks>
    [Fact]
    public void AMarkdownHeadingOpensWithItsTextBold()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("# Chapter One\n"));
        var document = MarkdownReader.Read(input, "h.md", CancellationToken.None).Document;

        Assert.Equal("Heading 1", Assert.IsType<Paragraph>(document.Blocks[0]).StyleName);

        var weights = AppHost.Run(() =>
        {
            var flow = FlowBuilder.Build(document, Styles);
            var paragraph = (System.Windows.Documents.Paragraph)flow.Blocks.FirstBlock;
            var run = (System.Windows.Documents.Run)paragraph.Inlines.FirstInline;

            return (Paragraph: paragraph.FontWeight, Run: run.FontWeight);
        });

        Assert.Equal(System.Windows.FontWeights.Bold, weights.Paragraph);
        Assert.Equal(System.Windows.FontWeights.Bold, weights.Run);
    }

    /// <summary>
    /// IA-189. A Markdown heading is written as <c>#</c>; a run that inherits
    /// its weight from the heading style must not also be wrapped in
    /// <c>**</c>.
    /// </summary>
    [Fact]
    public void AHeadingSavedAsMarkdownHasNoEmphasisMarkers()
    {
        var walked = Walked(Document(Text("Chapter One", styleName: "Heading 1")));
        var (text, _) = MarkdownWriter.Write(walked, "x.md", Styles, CancellationToken.None);

        Assert.Equal("# Chapter One", text.Trim());
    }

    // --- IA-192, the bridge's own depth ceiling ---------------------------

    /// <summary>
    /// The walker runs over a FlowDocument that no reader built - WPF's RTF
    /// converter hands it one directly - so Limits.CheckDepth, which guards
    /// the IR boundary, never sees it. Every recursion in it was uncapped.
    /// </summary>
    /// <remarks>
    /// This is the test the report said it could not write, because it needed
    /// "a FlowDocument built without the builder".
    /// <para>
    /// The depths are 300 and 150, not the 20,000 the reader tests use, and
    /// that is the finding rather than a compromise: WPF cannot hold a tree
    /// that deep at all. Adding a 20,000-level table to a FlowDocument dies
    /// inside BroadcastEventHelper.IsParentLoaded - measured, 8,718 frames -
    /// before the walker is reached. So the ceiling has to sit low, which is
    /// why sharing MaxBlockDepth with the readers is the right answer and a
    /// bridge-specific number would not have been.
    /// </para>
    /// </remarks>
    [Theory]
    [InlineData(300)]
    [InlineData(150)]
    public void ADeeplyNestedFlowDocumentIsRefusedRatherThanCrashing(int depth)
    {
        var thrown = AppHost.Run(() =>
        {
            var flow = NestedTables(depth);

            try
            {
                FlowWalker.Walk(flow, Styles);

                return null;
            }
            catch (ContentRefusedException ex)
            {
                return ex;
            }
        });

        Assert.NotNull(thrown);
        Assert.IsType<DocumentTooDeepException>(thrown);
    }

    /// <summary>
    /// And the limit is a limit, not a wall: a tree inside it still walks.
    /// </summary>
    [Fact]
    public void NestingWellInsideTheLimitStillWalks()
    {
        var walked = AppHost.Run(() => FlowWalker.Walk(NestedTables(20), Styles));

        Assert.IsType<Table>(walked.Blocks[0]);
    }

    /// <summary>
    /// The builder has the same ceiling, for IR that reaches it without
    /// having been read from a file - a hand-edited recovery file, a session
    /// restore. Same number as the readers and the walker.
    /// </summary>
    [Fact]
    public void TheBuilderRefusesIrThatNestsPastTheLimit()
    {
        var deep = NestedIrTables(5000);

        var thrown = AppHost.Run(() =>
        {
            try
            {
                FlowBuilder.Build(deep, Styles);

                return null;
            }
            catch (ContentRefusedException ex)
            {
                return ex;
            }
        });

        Assert.IsType<DocumentTooDeepException>(thrown);
    }

    /// <summary>A table inside a table inside a table, <paramref name="depth"/> deep.</summary>
    private static System.Windows.Documents.FlowDocument NestedTables(int depth)
    {
        var flow = new System.Windows.Documents.FlowDocument();
        var cell = new System.Windows.Documents.TableCell();
        var outermost = Wrap(cell);

        for (var i = 1; i < depth; i++)
        {
            var inner = new System.Windows.Documents.TableCell();
            cell.Blocks.Add(Wrap(inner));
            cell = inner;
        }

        cell.Blocks.Add(new System.Windows.Documents.Paragraph(
            new System.Windows.Documents.Run("bottom")));
        flow.Blocks.Add(outermost);

        return flow;

        static System.Windows.Documents.Table Wrap(System.Windows.Documents.TableCell cell)
        {
            var row = new System.Windows.Documents.TableRow();
            row.Cells.Add(cell);

            var group = new System.Windows.Documents.TableRowGroup();
            group.Rows.Add(row);

            var table = new System.Windows.Documents.Table();
            table.RowGroups.Add(group);

            return table;
        }
    }

    /// <summary>The same shape in IR, for the builder.</summary>
    private static SpDocument NestedIrTables(int depth)
    {
        IReadOnlyList<Block> blocks = [Text("bottom")];

        for (var i = 0; i < depth; i++)
        {
            blocks = [new Table([[new Cell(blocks)]], null, false)];
        }

        return Document([.. blocks]);
    }

    private static TextRun FirstRun(SpDocument document) =>
        Assert.IsType<TextRun>(Assert.IsType<Paragraph>(document.Blocks[0]).Inlines[0]);
}
