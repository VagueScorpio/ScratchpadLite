using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using ScratchpadLite.Core.Model;

namespace ScratchpadLite.Core.Formats.Odt;

/// <summary>
/// Flattens an ODT's styles, resolving <c>style:parent-style-name</c>
/// inheritance (Section 7.2).
/// </summary>
/// <remarks>
/// Both parts' styles go in one table: the named styles from
/// <c>styles.xml</c>, which carry the document's design, and the automatic
/// styles from <c>content.xml</c>, which carry every piece of direct
/// formatting. A document refers to them by the same kind of name and does not
/// say which part a name came from, so keeping them apart would mean looking
/// in two places for every lookup and getting it wrong when a file reuses a
/// name.
/// </remarks>
internal sealed class StyleTable
{
    private readonly Dictionary<string, XElement> _definitions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Resolved> _resolved = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ListKind> _listKinds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _listFormats = new(StringComparer.Ordinal);
    private readonly StyleSheet _sheet;

    private StyleTable(StyleSheet sheet) => _sheet = sheet;

    /// <summary>What a style resolves to, after inheritance.</summary>
    internal sealed record Resolved
    {
        internal string AppStyleName { get; init; } = StyleSheet.NormalStyleName;

        internal string? Family { get; init; }

        internal double? SizePt { get; init; }

        internal bool? Bold { get; init; }

        internal bool? Italic { get; init; }

        internal UnderlineKind? Underline { get; init; }

        internal bool? Strike { get; init; }

        internal VAlign? Vertical { get; init; }

        internal bool? SmallCaps { get; init; }

        internal bool? AllCaps { get; init; }

        internal double? LetterSpacingPt { get; init; }

        internal string? Color { get; init; }

        internal string? Highlight { get; init; }

        internal Align Align { get; init; }

        internal double? IndentLeftPt { get; init; }

        internal double? IndentRightPt { get; init; }

        internal double? FirstLinePt { get; init; }

        internal double? SpaceBeforePt { get; init; }

        internal double? SpaceAfterPt { get; init; }

        internal double? LineSpacing { get; init; }

        internal bool PageBreakBefore { get; init; }

        /// <summary>True when the only border is at the bottom - a rule.</summary>
        internal bool BorderBottomOnly { get; init; }

        internal string? CellShading { get; init; }

        /// <summary>Whether the cell draws a border on any side.</summary>
        internal bool CellBordered { get; init; }

        internal double? ColumnWidthPt { get; init; }

        /// <summary>
        /// This style's character formatting as IR, with anything matching the
        /// app's own paragraph style left out.
        /// </summary>
        internal CharStyle Character(ParagraphStyle sheetStyle, StyleSheet sheet) =>
            ApplyTo(new CharStyle(), sheetStyle, sheet);

        /// <summary>
        /// This style's character formatting applied over an inherited set.
        /// </summary>
        internal CharStyle ApplyTo(CharStyle inherited, ParagraphStyle sheetStyle, StyleSheet sheet)
        {
            var family = Family ?? inherited.Family;
            var size = SizePt ?? inherited.SizePt;

            return inherited with
            {
                // Only what differs from the app's own style becomes direct
                // formatting - the same rule the bridge and the .docx reader
                // follow.
                Family = Same(family, sheet.FamilyFor(sheetStyle)) ? null : family,
                SizePt = size is { } actual && Math.Abs(actual - sheetStyle.SizePt) < 0.01 ? null : size,

                // Bold and italic are subtracted the same way. An ODT style
                // chain is flattened before it gets here, so a paragraph of
                // Heading 3 arrives already bold: keeping that would turn the
                // style's own weight into direct formatting on every run, and
                // the next save would write it out as both.
                //
                // This used to be `&& !sheetStyle.Bold`, with a note that the
                // cost was a run deliberately set to normal weight inside a
                // bold style coming back bold, because "the IR has no third
                // value to say otherwise". It has one now (IA-189), so the
                // note is gone and so is the cost - and so is the worse half
                // nobody had noticed: the false this wrote for every heading
                // run reached the bridge as an explicit Normal, which opened
                // the heading with its text not bold.
                // The fallback is the sheet style's own weight, not false. A
                // style that says nothing and an inherited set that says
                // nothing both mean "inherit", and defaulting that to false
                // would turn it into a denial - which is the whole defect
                // this is here to fix.
                Bold = CharStyle.Differs((Bold ?? inherited.Bold) ?? sheetStyle.Bold, sheetStyle.Bold),
                Italic = CharStyle.Differs(
                    (Italic ?? inherited.Italic) ?? sheetStyle.Italic, sheetStyle.Italic),
                Underline = Underline ?? inherited.Underline,
                Strike = Strike ?? inherited.Strike,
                Vertical = Vertical ?? inherited.Vertical,
                SmallCaps = SmallCaps ?? inherited.SmallCaps,
                AllCapsPreserved = AllCaps ?? inherited.AllCapsPreserved,
                LetterSpacingPtPreserved = LetterSpacingPt ?? inherited.LetterSpacingPtPreserved,
                Color = SameColor(Color ?? inherited.Color, sheetStyle.Color)
                    ? null
                    : Color ?? inherited.Color,
                Highlight = SameColor(Highlight ?? inherited.Highlight, sheetStyle.Shading)
                    ? null
                    : Highlight ?? inherited.Highlight,
            };
        }

        private static bool Same(string? a, string? b) =>
            string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        private static bool SameColor(string? value, string? styleColor)
        {
            if (value is null)
            {
                return true;
            }

            var left = IrNormalizer.NormalizeColor(value);
            var right = IrNormalizer.NormalizeColor(styleColor);

            // A style with no colour renders black, so black text in such a
            // paragraph is not direct formatting.
            return left == (right ?? (styleColor is null ? "#000000" : null));
        }
    }

    internal static StyleTable From(OdtParts parts, StyleSheet sheet)
    {
        var table = new StyleTable(sheet);

        foreach (var part in new[] { "styles.xml", "content.xml" })
        {
            var document = parts.Get(part);

            if (document?.Root is null)
            {
                continue;
            }

            foreach (var container in document.Root.Elements())
            {
                if (container.Name != OdtXml.Office + "styles"
                    && container.Name != OdtXml.Office + "automatic-styles")
                {
                    continue;
                }

                foreach (var style in container.Elements(OdtXml.Style + "style"))
                {
                    if (style.Attribute(OdtXml.Style + "name")?.Value is { } name)
                    {
                        // TryAdd, not an indexer: styles.xml is loaded first
                        // and content.xml second, so an automatic style in
                        // content.xml named Standard or Heading_20_1 used to
                        // replace the real named style for the whole
                        // document, and every paragraph referring to that
                        // name lost the design it carried (IA-183). Not
                        // something a sane writer produces; one line of XML
                        // to reach deliberately.
                        table._definitions.TryAdd(name, style);
                    }
                }

                foreach (var list in container.Elements(OdtXml.Text + "list-style"))
                {
                    if (list.Attribute(OdtXml.Style + "name")?.Value is { } name)
                    {
                        var numbered = list.Elements()
                            .FirstOrDefault(e => e.Name == OdtXml.Text + "list-level-style-number");

                        // First definition wins, as above (IA-183).
                        if (!table._listKinds.TryAdd(
                                name, numbered is null ? ListKind.Bullet : ListKind.Number))
                        {
                            continue;
                        }

                        if (numbered is not null)
                        {
                            // The format comes from the first numbered level.
                            // ODT allows a different one per level and the IR
                            // does not, so the shallowest wins.
                            table._listFormats[name] = OdtStyleMap.NumberFormatFrom(
                                numbered.Attribute(OdtXml.Style + "num-format")?.Value);
                        }
                    }
                }
            }
        }

        return table;
    }

    // The private Load that used to sit here was byte-identical to OdtReader's,
    // and between them they inflated styles.xml three times per open. Both are
    // now OdtParts.Get (IA-106).

    /// <summary>What a style name resolves to, following its parents.</summary>
    internal Resolved Resolve(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return new Resolved();
        }

        if (_resolved.TryGetValue(name, out var cached))
        {
            return cached;
        }

        var result = Flatten(name, depth: 0);
        _resolved[name] = result;

        return result;
    }

    private Resolved Flatten(string name, int depth)
    {
        // A parent chain that loops is malformed but does happen.
        if (depth > 16 || !_definitions.TryGetValue(name, out var style))
        {
            return new Resolved();
        }

        var parentName = style.Attribute(OdtXml.Style + "parent-style-name")?.Value;

        var inherited = parentName is { Length: > 0 }
                        && !string.Equals(parentName, name, StringComparison.Ordinal)
            ? Flatten(parentName, depth + 1)
            : new Resolved();

        var result = Apply(inherited, style);

        // The app's style comes from this style's own name where it is one of
        // ours, otherwise from whatever it inherits.
        var mapped = OdtStyleMap.AppStyleFor(name, _sheet)
                     ?? (parentName is null ? null : OdtStyleMap.AppStyleFor(parentName, _sheet));

        return result with { AppStyleName = mapped ?? inherited.AppStyleName };
    }

    private static Resolved Apply(Resolved inherited, XElement style)
    {
        var result = inherited;

        if (style.Element(OdtXml.Style + "text-properties") is { } text)
        {
            result = ApplyText(result, text);
        }

        if (style.Element(OdtXml.Style + "paragraph-properties") is { } paragraph)
        {
            result = ApplyParagraph(result, paragraph);
        }

        if (style.Element(OdtXml.Style + "table-cell-properties") is { } cell)
        {
            var border = cell.Attribute(OdtXml.Fo + "border")?.Value;

            result = result with
            {
                CellShading = OdtXml.FromColor(cell.Attribute(OdtXml.Fo + "background-color")?.Value)
                              ?? result.CellShading,

                // "none" and a zero width both mean no border; anything else
                // is one. A file from another program may say it four times,
                // once per side, and any one of them showing is enough.
                // All four sides. It used to test fo:border, -left and
                // -top only, so a table whose cells carry just
                // fo:border-bottom - a common header underline, and what
                // LibreOffice writes for some table designs - read as
                // borderless, and ForCell then wrote fo:border="none" on
                // the next save: the borders were not merely mis-read,
                // they were erased (IA-180).
                CellBordered = Bordered(border)
                               || Bordered(cell.Attribute(OdtXml.Fo + "border-left")?.Value)
                               || Bordered(cell.Attribute(OdtXml.Fo + "border-top")?.Value)
                               || Bordered(cell.Attribute(OdtXml.Fo + "border-right")?.Value)
                               || Bordered(cell.Attribute(OdtXml.Fo + "border-bottom")?.Value)
                               || result.CellBordered,
            };
        }

        if (style.Element(OdtXml.Style + "table-column-properties") is { } column)
        {
            result = result with
            {
                ColumnWidthPt = OdtXml.ToPoints(column.Attribute(OdtXml.Style + "column-width")?.Value)
                                ?? result.ColumnWidthPt,
            };
        }

        return result;
    }

    private static Resolved ApplyText(Resolved result, XElement text)
    {
        if (text.Attribute(OdtXml.Style + "font-name")?.Value is { Length: > 0 } fontName)
        {
            result = result with { Family = fontName };
        }
        else if (text.Attribute(OdtXml.Fo + "font-family")?.Value is { Length: > 0 } family)
        {
            result = result with { Family = family.Trim('\'', '"') };
        }

        // Relative against the size inherited so far, because fo:font-size
        //="115%" is what LibreOffice writes for its own headings and it was
        // being dropped (IA-182).
        if (OdtXml.ToPointsRelative(
                text.Attribute(OdtXml.Fo + "font-size")?.Value,
                result.SizePt ?? 0) is { } size)
        {
            result = result with { SizePt = size };
        }

        if (text.Attribute(OdtXml.Fo + "font-weight")?.Value is { } weight)
        {
            result = result with { Bold = IsBold(weight) };
        }

        if (text.Attribute(OdtXml.Fo + "font-style")?.Value is { } fontStyle)
        {
            result = result with
            {
                // Without case, like the five sibling comparisons on this
                // same element. fo:font-style="Italic" read as not italic -
                // and because the attribute was present, it also overrode
                // an italic inherited from the parent style (IA-102).
                Italic = fontStyle.Equals("italic", StringComparison.OrdinalIgnoreCase)
                         || fontStyle.Equals("oblique", StringComparison.OrdinalIgnoreCase),
            };
        }

        if (text.Attribute(OdtXml.Style + "text-underline-style")?.Value is { } underline)
        {
            var kind = UnderlineFor(
                underline,
                text.Attribute(OdtXml.Style + "text-underline-type")?.Value);

            result = result with { Underline = kind };
        }

        if (text.Attribute(OdtXml.Style + "text-line-through-style")?.Value is { } strike)
        {
            result = result with { Strike = !strike.Equals("none", StringComparison.OrdinalIgnoreCase) };
        }

        if (text.Attribute(OdtXml.Style + "text-position")?.Value is { } position)
        {
            result = result with { Vertical = VerticalFor(position) };
        }

        if (text.Attribute(OdtXml.Fo + "font-variant")?.Value is { } variant)
        {
            result = result with
            {
                SmallCaps = variant.Equals("small-caps", StringComparison.OrdinalIgnoreCase),
            };
        }

        if (text.Attribute(OdtXml.Fo + "text-transform")?.Value is { } transform)
        {
            // Not displayed - WPF has no all-caps - but kept so a save does
            // not lose it (Section 6.8).
            result = result with
            {
                AllCaps = transform.Equals("uppercase", StringComparison.OrdinalIgnoreCase),
            };
        }

        if (text.Attribute(OdtXml.Fo + "letter-spacing")?.Value is { } spacing
            && OdtXml.ToPoints(spacing) is { } tracking)
        {
            result = result with { LetterSpacingPt = tracking };
        }

        if (OdtXml.FromColor(text.Attribute(OdtXml.Fo + "color")?.Value) is { } color)
        {
            result = result with { Color = color };
        }

        if (OdtXml.FromColor(text.Attribute(OdtXml.Fo + "background-color")?.Value) is { } highlight)
        {
            result = result with { Highlight = highlight };
        }

        return result;
    }

    private static Resolved ApplyParagraph(Resolved result, XElement paragraph)
    {
        if (paragraph.Attribute(OdtXml.Fo + "text-align")?.Value is { } align)
        {
            result = result with
            {
                Align = align switch
                {
                    "center" => Align.Center,

                    // "end" and "right" both appear; "end" is the correct one
                    // and "right" is what older tools wrote.
                    "end" or "right" => Align.Right,
                    "justify" => Align.Justify,
                    _ => Align.Left,
                },
            };
        }

        if (OdtXml.ToPoints(paragraph.Attribute(OdtXml.Fo + "margin-left")?.Value) is { } left)
        {
            result = result with { IndentLeftPt = left };
        }

        if (OdtXml.ToPoints(paragraph.Attribute(OdtXml.Fo + "margin-right")?.Value) is { } right)
        {
            result = result with { IndentRightPt = right };
        }

        if (OdtXml.ToPoints(paragraph.Attribute(OdtXml.Fo + "text-indent")?.Value) is { } indent)
        {
            result = result with { FirstLinePt = indent };
        }

        if (OdtXml.ToPoints(paragraph.Attribute(OdtXml.Fo + "margin-top")?.Value) is { } before)
        {
            result = result with { SpaceBeforePt = before };
        }

        if (OdtXml.ToPoints(paragraph.Attribute(OdtXml.Fo + "margin-bottom")?.Value) is { } after)
        {
            result = result with { SpaceAfterPt = after };
        }

        if (paragraph.Attribute(OdtXml.Fo + "line-height")?.Value is { } height)
        {
            result = result with { LineSpacing = LineSpacingFor(height) };
        }

        if (paragraph.Attribute(OdtXml.Fo + "break-before")?.Value is { } breakBefore)
        {
            result = result with
            {
                PageBreakBefore = breakBefore.Equals("page", StringComparison.OrdinalIgnoreCase),
            };
        }

        // Assigned only when this style says something about a border, like
        // every other property in this method. It used to be recomputed and
        // assigned unconditionally, so a child style carrying any
        // paragraph-properties at all reset its parent's rule-ness to false -
        // and a horizontal rule defined on a parent style and used through a
        // child came back as a blank paragraph, which is the regression
        // OdtReader's own comment says was fixed once already. Left and right
        // are excluded too: bordered bottom AND left is not a rule (IA-103).
        var bottom = paragraph.Attribute(OdtXml.Fo + "border-bottom")?.Value;
        var sides = new[] { "border", "border-top", "border-left", "border-right" };

        if (bottom is not null || sides.Any(s => paragraph.Attribute(OdtXml.Fo + s) is not null))
        {
            result = result with
            {
                BorderBottomOnly = Bordered(bottom)
                                   && sides.All(s => !Bordered(
                                       paragraph.Attribute(OdtXml.Fo + s)?.Value)),
            };
        }

        return result;
    }

    /// <summary>
    /// Whether a border shorthand describes a border that would be drawn.
    /// </summary>
    /// <remarks>
    /// The width token goes through <see cref="OdtXml.ToPoints"/>, which this
    /// file already has for exactly this. The old test was three StartsWith
    /// calls standing in for a width parse - it rejected "none", "0 ", "0pt"
    /// and "0in", and called 0cm, 0mm, 0px, 0.0pt and 0.000in borders, so a
    /// cell styled fo:border="0cm solid #000000" gained visible borders on the
    /// next save (IA-100).
    /// </remarks>
    private static bool Bordered(string? border)
    {
        if (border is not { Length: > 0 }
            || border.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // ODF's shorthand is "width style colour", in that order. A value with
        // no width token at all - just "solid" - still means a border, drawn
        // at the reader's default.
        var width = border.Split(
            [' ', '\t'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        if (width is null)
        {
            return false;
        }

        var points = OdtXml.ToPoints(width);

        return points is null || points > 0;
    }

    private static bool IsBold(string weight)
    {
        if (weight.Equals("bold", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // ODT also allows a numeric weight, the way CSS does.
        return int.TryParse(
                   weight,
                   System.Globalization.NumberStyles.Integer,
                   System.Globalization.CultureInfo.InvariantCulture,
                   out var value)
               && value >= 600;
    }

    private static UnderlineKind UnderlineFor(string style, string? type)
    {
        if (style.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return UnderlineKind.None;
        }

        if (type is { } actual && actual.Equals("double", StringComparison.OrdinalIgnoreCase))
        {
            return UnderlineKind.Double;
        }

        return style.ToLowerInvariant() switch
        {
            "dotted" or "dotted-dash" or "dot-dash" or "dot-dot-dash" => UnderlineKind.Dotted,
            "dash" or "long-dash" => UnderlineKind.Dashed,
            "wave" => UnderlineKind.Wavy,
            _ => UnderlineKind.Single,
        };
    }

    private static VAlign VerticalFor(string position)
    {
        var text = position.Trim().ToLowerInvariant();

        if (text.StartsWith("super", StringComparison.Ordinal))
        {
            return VAlign.Super;
        }

        if (text.StartsWith("sub", StringComparison.Ordinal))
        {
            return VAlign.Sub;
        }

        // ODT also allows a signed percentage: positive is raised, negative
        // lowered.
        var number = text.Split(' ')[0].TrimEnd('%');

        if (double.TryParse(
                number,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var value))
        {
            if (value > 5)
            {
                return VAlign.Super;
            }

            if (value < -5)
            {
                return VAlign.Sub;
            }
        }

        return VAlign.Normal;
    }

    private static double? LineSpacingFor(string height)
    {
        var text = height.Trim();

        if (text.EndsWith('%')
            && double.TryParse(
                text[..^1],
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var percent))
        {
            return percent / 100;
        }

        // A fixed line height in a length unit has no IR equivalent, since the
        // IR stores a multiple.
        return null;
    }

    /// <summary>Whether a list style is numbered or bulleted.</summary>
    internal ListKind ListKindFor(string? styleName) =>
        styleName is { } name && _listKinds.TryGetValue(name, out var kind) ? kind : ListKind.Bullet;

    /// <summary>A numbered list's format, as the IR names it.</summary>
    internal string NumberFormatFor(string? styleName) =>
        styleName is { } name && _listFormats.TryGetValue(name, out var format) ? format : "decimal";

    /// <summary>A table cell's shading, from its style.</summary>
    internal string? CellShadingFor(string? styleName) => Resolve(styleName).CellShading;

    /// <summary>Whether a cell style draws a border.</summary>
    internal bool CellHasBorder(string? styleName) => Resolve(styleName).CellBordered;

    /// <summary>A table column's width in points, from its style.</summary>
    internal double? ColumnWidthFor(string? styleName) => Resolve(styleName).ColumnWidthPt;
}
