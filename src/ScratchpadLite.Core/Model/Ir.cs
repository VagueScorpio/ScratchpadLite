using System.Text.Json.Serialization;

namespace ScratchpadLite.Core.Model;

// The "shipping pallet" (Section 4.1 / 6.3). Plain records, no WPF types, so
// this can be built on a background thread and tested without a window.
// Colors are "#RRGGBB" strings. Sizes are points.

public enum UnderlineKind { None, Single, Double, Dotted, Dashed, Wavy }

public enum VAlign { Normal, Super, Sub }

public enum Align { Left, Center, Right, Justify }

public enum ListKind { Bullet, Number }

public sealed record CharStyle
{
    /// <summary>null = inherit from the paragraph style.</summary>
    public string? Family { get; init; }
    public double? SizePt { get; init; }

    /// <summary>
    /// null = inherit from the paragraph style, as <see cref="Family"/> and
    /// <see cref="SizePt"/> have always meant it.
    /// </summary>
    /// <remarks>
    /// These were <c>bool</c> until v1.12 (IA-189), and the whole IR rests on
    /// a run carrying only what <em>differs</em> from its paragraph style - so
    /// a plain <c>false</c> had to stand for both "inherits a style that is
    /// not bold" and "deliberately not bold inside a style that is". Three
    /// places in this program had already written that cost down in a comment
    /// rather than fixing it: <c>StyleTable</c>'s "the IR has no third value
    /// to say otherwise", <c>FlowWalker</c>'s remarks about reading effective
    /// values, and <c>StyleResolver</c>'s "otherwise every run in a heading
    /// would carry the heading's size and bold as its own" - which it did for
    /// size and did not for bold.
    /// <para>
    /// It was not only untidy. A reader that resolved the paragraph style's
    /// weight down onto the run and then subtracted it again wrote
    /// <c>Bold = false</c>, which the bridge applied as an explicit
    /// <c>FontWeights.Normal</c> - so a Markdown or ODT heading opened in the
    /// editor with its text not bold. There is a test for each.
    /// </para>
    /// <para>
    /// Old <c>.spd</c> files are unaffected: a missing property reads as null,
    /// and null is the better of the two readings of the <c>false</c> they
    /// used to omit.
    /// </para>
    /// </remarks>
    public bool? Bold { get; init; }

    /// <inheritdoc cref="Bold"/>
    public bool? Italic { get; init; }

    public UnderlineKind Underline { get; init; }
    public bool Strike { get; init; }
    public VAlign Vertical { get; init; }
    public bool SmallCaps { get; init; }

    /// <summary>Kept for round-trip, not displayed (Section 6.8: WPF has no all-caps).</summary>
    public bool AllCapsPreserved { get; init; }

    /// <summary>Kept for round-trip, not displayed (Section 6.8: WPF has no letter spacing).</summary>
    public double? LetterSpacingPtPreserved { get; init; }

    /// <summary>null = automatic.</summary>
    public string? Color { get; init; }
    public string? Highlight { get; init; }
    public string? Link { get; init; }

    /// <summary>
    /// An effective bold or italic as the IR records it: null when it matches
    /// the paragraph style, so the style can later change under it.
    /// </summary>
    /// <remarks>
    /// One rule in one place, because four producers need it and they used to
    /// each have their own idea: the DOCX resolver applied it to size and not
    /// to weight, the ODT table used <c>&amp;&amp; !sheetStyle.Bold</c>, and
    /// the bridge's walker compared against a constant.
    /// </remarks>
    public static bool? Differs(bool effective, bool fromStyle) =>
        effective == fromStyle ? null : effective;

    /// <summary>This run's bold, with the paragraph style's where it inherits.</summary>
    public bool BoldOver(bool fromStyle) => Bold ?? fromStyle;

    /// <inheritdoc cref="BoldOver"/>
    public bool ItalicOver(bool fromStyle) => Italic ?? fromStyle;
}

[JsonDerivedType(typeof(TextRun), "text")]
[JsonDerivedType(typeof(ImageRun), "image")]
[JsonDerivedType(typeof(LineBreak), "break")]
public abstract record Inline;

public sealed record TextRun(string Text, CharStyle Style) : Inline;

public sealed record ImageRun(byte[] Data, string Mime, double WidthPt, double HeightPt, string Alt = "") : Inline;

public sealed record LineBreak : Inline;

public sealed record ListInfo(ListKind Kind, int Level, string NumberFormat = "decimal", int Start = 1);

[JsonDerivedType(typeof(Paragraph), "p")]
[JsonDerivedType(typeof(Table), "table")]
[JsonDerivedType(typeof(HorizontalRule), "hr")]
public abstract record Block;

public sealed record Paragraph : Block
{
    public string StyleName { get; init; } = "Normal";
    public Align Align { get; init; }
    public double IndentLeftPt { get; init; }
    public double IndentRightPt { get; init; }
    public double FirstLinePt { get; init; }
    public double? SpaceBeforePt { get; init; }
    public double? SpaceAfterPt { get; init; }

    /// <summary>A multiple, for example 1.15.</summary>
    public double? LineSpacing { get; init; }

    public ListInfo? List { get; init; }
    public bool PageBreakBefore { get; init; }
    public IReadOnlyList<Inline> Inlines { get; init; } = [];
}

public sealed record Cell(IReadOnlyList<Block> Blocks, int ColSpan = 1, int RowSpan = 1, string? Shading = null);

public sealed record Table(
    IReadOnlyList<IReadOnlyList<Cell>> Rows,
    IReadOnlyList<double>? ColWidthsPt,
    bool Borders = true) : Block;

public sealed record HorizontalRule : Block;

public sealed record PageSetup(
    string Paper = "Letter",
    bool Landscape = false,
    double MarginTopPt = 72,
    double MarginBottomPt = 72,
    double MarginLeftPt = 72,
    double MarginRightPt = 72);

public sealed record SpDocument(
    IReadOnlyList<Block> Blocks,
    IReadOnlyDictionary<string, string> Meta,
    PageSetup Page,

    /// <summary>The fonts the document asks for.</summary>
    /// <remarks>
    /// The converter is not decoration: System.Text.Json writes an
    /// IReadOnlySet happily and will not read one back. See
    /// <see cref="ReadOnlyStringSetConverter"/>.
    /// </remarks>
    [property: JsonConverter(typeof(ReadOnlyStringSetConverter))]
    IReadOnlySet<string> FontsUsed)
{
    /// <summary>One empty document, shared by every reader that opens one.</summary>
    /// <remarks>
    /// Every part of it is genuinely immutable, not merely handed out behind a
    /// read-only interface. It used to hold a real <c>Dictionary</c>, a real
    /// <c>HashSet</c> and a bare <c>Paragraph[]</c>: those interfaces prevent
    /// accidents and not deliberate casts, and this one instance is shared by
    /// every empty document the app opens, so a single cast anywhere would
    /// change what every other tab sees (IA-071). Nothing exploited it - the
    /// one consumer, DocumentSession.Meta, replaces rather than mutates - which
    /// is the sort of thing worth being sure of rather than lucky about.
    /// </remarks>
    public static SpDocument Empty { get; } = new(
        new System.Collections.ObjectModel.ReadOnlyCollection<Block>([new Paragraph()]),
        System.Collections.Frozen.FrozenDictionary<string, string>.Empty,
        new PageSetup(),
        System.Collections.Frozen.FrozenSet<string>.Empty);
}
