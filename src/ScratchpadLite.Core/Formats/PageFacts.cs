using ScratchpadLite.Core.Model;

namespace ScratchpadLite.Core.Formats;

/// <summary>
/// Facts every format reader needs and none of them owns.
/// </summary>
/// <remarks>
/// <c>DocxReader</c> and <c>OdtReader</c> held byte-identical private copies of
/// both of these, so a paper size added to one silently did not exist in the
/// other. Markdown, RTF and TXT carry neither a page size nor a font list, so
/// two copies was the whole set.
/// </remarks>
public static class PageFacts
{
    /// <summary>
    /// The paper name for a page of these dimensions, or <c>"Letter"</c>.
    /// </summary>
    /// <remarks>
    /// Three points of tolerance, because a file stores its size in its own
    /// unit — twips in DOCX, centimetres in ODT — and the trip to points does
    /// not land exactly.
    /// <para>
    /// This knows one paper the rest of the app does not: <c>Printing.Papers</c>
    /// and the Page Setup dialog have Letter, Legal, A4 and A5, so a file that
    /// really is Tabloid reads as Tabloid and prints at Letter. Left as it was
    /// — dropping it or teaching the printer about it both change behaviour.
    /// </para>
    /// </remarks>
    internal static string PaperFor(double shortSide, double longSide) =>
        PaperFor(shortSide, longSide, out _);

    /// <summary>
    /// The paper name for a page of these dimensions. <paramref name="recognised"/>
    /// is false when none matched and <c>"Letter"</c> is a fallback rather than
    /// an answer.
    /// </summary>
    /// <remarks>
    /// The fallback is not merely a mislabelling: <see cref="PageSetup"/>
    /// carries a paper <em>name</em> and not a measurement, so the original
    /// size is unrecoverable and a round trip rewrites the document's page
    /// geometry. A B5 or Executive file opens, saves, and is Letter. Carrying
    /// explicit width and height in the IR is the real fix and a much larger
    /// change; until then both readers say so out loud, which is what their
    /// warnings list is for (IA-061).
    /// </remarks>
    internal static string PaperFor(double shortSide, double longSide, out bool recognised)
    {
        foreach (var (name, expectedShort, expectedLong) in Papers)
        {
            if (Math.Abs(shortSide - expectedShort) < 3 && Math.Abs(longSide - expectedLong) < 3)
            {
                recognised = true;
                return name;
            }
        }

        recognised = false;
        return "Letter";
    }

    /// <summary>
    /// Static so the five entries are built once rather than on every call.
    /// </summary>
    /// <summary>
    /// The one table of paper sizes in the program.
    /// </summary>
    /// <remarks>
    /// There were three: this one, DocxWriter.PaperWidthPt/PaperHeightPt and
    /// Printing.Papers (IA-236). The v1.11 consolidation that created this
    /// class stopped one copy short, and the remark below already recorded
    /// that the duplication had caused a bug once - which it then did again:
    /// Printing was missing Tabloid, so a Tabloid document printed at Letter.
    /// Public for that reason: the App project cannot see Core's internals,
    /// and a paper size is a fact rather than an implementation detail.
    /// </remarks>
    public static readonly (string Name, double Short, double Long)[] Papers =
    [
        ("Letter", 612, 792),
        ("A4", 595.3, 841.9),
        ("A5", 419.5, 595.3),
        ("Legal", 612, 1008),
        ("Tabloid", 792, 1224),
    ];

    /// <summary>
    /// The short and long side of a paper, in points, or Letter's when the name
    /// is not one this program knows.
    /// </summary>
    public static (double ShortPt, double LongPt) SizeOf(string? paper)
    {
        foreach (var (name, shortSide, longSide) in Papers)
        {
            if (string.Equals(name, paper, StringComparison.OrdinalIgnoreCase))
            {
                return (shortSide, longSide);
            }
        }

        return (612, 792);
    }

    /// <summary>Whether this program has real dimensions for this name.</summary>
    public static bool Knows(string? paper) =>
        !string.IsNullOrWhiteSpace(paper)
        && Papers.Any(p => string.Equals(p.Name, paper, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// What a reader adds to its warnings when <see cref="PaperFor"/> did not
    /// recognise the page. One wording, so the two readers cannot drift.
    /// </summary>
    internal static string UnknownPaperWarning(double shortSide, double longSide) =>
        string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            "This document's page size ({0:0.#} by {1:0.#} points) is not one Scratchpad Lite "
            + "knows, so it will be saved as Letter.",
            shortSide,
            longSide);

    /// <summary>
    /// Adds every font family named by a run in these blocks, and in any table
    /// cell inside them, to <paramref name="fonts"/>.
    /// </summary>
    /// <remarks>
    /// Fills the caller's set rather than returning one, because the caller
    /// owns the comparer: both readers pass
    /// <see cref="StringComparer.OrdinalIgnoreCase"/>, since a document saying
    /// "Calibri" in one run and "calibri" in the next uses one font.
    /// </remarks>
    internal static void CollectFonts(IReadOnlyList<Block> blocks, HashSet<string> fonts)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    foreach (var inline in paragraph.Inlines)
                    {
                        if (inline is TextRun { Style.Family: { } family })
                        {
                            fonts.Add(family);
                        }
                    }

                    break;

                case Table table:
                    foreach (var row in table.Rows)
                    {
                        foreach (var cell in row)
                        {
                            CollectFonts(cell.Blocks, fonts);
                        }
                    }

                    break;
            }
        }
    }
}
