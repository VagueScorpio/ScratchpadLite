using System.Xml.Linq;
using ScratchpadLite.Core.Fonts;
using ScratchpadLite.Core.Model;

namespace ScratchpadLite.Core.Formats.Odt;

/// <summary>
/// The named styles an ODT carries, and the mapping between their names and
/// the app's own style sheet (Section 7.2).
/// </summary>
/// <remarks>
/// ODT's convention is "Heading_20_1" - a space encoded as <c>_20_</c>,
/// because a style name is also an XML identifier. Translating that both ways
/// is most of what this class does; the rest is the named styles, the page
/// layout and the list definitions that <see cref="OdtWriter"/> refers to by
/// name.
/// </remarks>
internal static class OdtStyleMap
{
    internal const string RuleStyleName = "SpHorizontalRule";

    /// <summary>
    /// The ODT style name for one of the app's styles.
    /// </summary>
    internal static string StyleNameFor(string? styleName) =>
        Encode(string.IsNullOrWhiteSpace(styleName) ? StyleSheet.NormalStyleName : styleName);

    /// <summary>
    /// The app's style name for an ODT style name, or null when it is not one
    /// of ours.
    /// </summary>
    internal static string? AppStyleFor(string? odtName, StyleSheet styles)
    {
        if (string.IsNullOrWhiteSpace(odtName))
        {
            return null;
        }

        var decoded = Decode(odtName);

        if (styles.Contains(decoded))
        {
            return decoded;
        }

        // LibreOffice and Word write "Heading 1" and "heading 1" and
        // "Heading_20_1" at different times, so the comparison is loose.
        foreach (var known in StyleSheet.StyleNames)
        {
            if (string.Equals(decoded, known, StringComparison.OrdinalIgnoreCase)
                || string.Equals(
                    decoded.Replace(" ", "", StringComparison.Ordinal),
                    known.Replace(" ", "", StringComparison.Ordinal),
                    StringComparison.OrdinalIgnoreCase))
            {
                return known;
            }
        }

        return null;
    }

    /// <summary>
    /// A style name as ODT spells it. <c>style:name</c> is an NCName, so every
    /// character outside that set becomes <c>_xx_</c> - a space being
    /// <c>_20_</c>, which is the form ODF documents already use.
    /// </summary>
    /// <remarks>
    /// Only the space was escaped before, and everything else passed through:
    /// a style a user adds to <c>data/styles.json</c> as "My Style!" was
    /// written as <c>style:name="My_20_Style!"</c>, which is not a valid
    /// NCName and can draw a repair prompt (IA-107). The app's own eleven
    /// style names are all safe, so this needs a hand-edited styles.json to
    /// reach.
    /// <para>
    /// An NCName cannot start with a digit, a dot or a hyphen, so a first
    /// character that is not a letter is escaped even though the same
    /// character would pass anywhere else. That keeps <see cref="Decode"/> the
    /// exact inverse, which a bare prefix would not: "1st Heading" becomes
    /// <c>_31_st_20_Heading</c> and comes back whole.
    /// </para>
    /// </remarks>
    internal static string Encode(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var encoded = new System.Text.StringBuilder(name.Length + 8);

        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            var allowed = i == 0
                ? char.IsAsciiLetter(c)
                : char.IsAsciiLetterOrDigit(c) || c is '-' or '.';

            if (allowed)
            {
                encoded.Append(c);
            }
            else
            {
                encoded.Append('_')
                    .Append(((int)c).ToString("x2", System.Globalization.CultureInfo.InvariantCulture))
                    .Append('_');
            }
        }

        return encoded.ToString();
    }

    /// <summary>An ODT style name with its escapes undone.</summary>
    /// <remarks>
    /// Undoes <see cref="Encode"/>, and leaves an <c>_xx_</c> it does not
    /// recognise alone. The old pair turned any literal <c>A_20_B</c> in a
    /// document into "A B"; that is unchanged for a name this program did not
    /// write, since the two are indistinguishable once in the file.
    /// </remarks>
    internal static string Decode(string name)
    {
        if (string.IsNullOrEmpty(name) || !name.Contains('_', StringComparison.Ordinal))
        {
            return name;
        }

        var decoded = new System.Text.StringBuilder(name.Length);

        for (var i = 0; i < name.Length; i++)
        {
            if (name[i] == '_'
                && i + 3 < name.Length
                && name[i + 3] == '_'
                && int.TryParse(
                    name.AsSpan(i + 1, 2),
                    System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var code))
            {
                decoded.Append((char)code);
                i += 3;
                continue;
            }

            decoded.Append(name[i]);
        }

        return decoded.ToString();
    }

    /// <summary>
    /// A list definition with one marker, for all nine levels.
    /// </summary>
    /// <remarks>
    /// The numbering format belongs to the definition rather than to the list
    /// that uses it, which is why the writer declares one of these per distinct
    /// marker instead of one for numbers and one for bullets.
    /// </remarks>
    internal static XElement ListStyle(string name, ListKind kind, string numberFormat)
    {
        var bullet = kind == ListKind.Bullet;

        var style = new XElement(
            OdtXml.Text + "list-style",
            new XAttribute(OdtXml.Style + "name", name));

        for (var level = 1; level <= 9; level++)
        {
            var properties = new XElement(
                OdtXml.Style + "list-level-properties",
                new XAttribute(OdtXml.Text + "list-level-position-and-space-mode", "label-alignment"),
                new XElement(
                    OdtXml.Style + "list-level-label-alignment",
                    new XAttribute(OdtXml.Text + "label-followed-by", "listtab"),
                    new XAttribute(OdtXml.Fo + "margin-left", OdtXml.Points(18 * level)),
                    new XAttribute(OdtXml.Fo + "text-indent", OdtXml.Points(-18))));

            if (bullet)
            {
                style.Add(new XElement(
                    OdtXml.Text + "list-level-style-bullet",
                    new XAttribute(OdtXml.Text + "level", level),
                    new XAttribute(
                        OdtXml.Text + "bullet-char",
                        ((level - 1) % 3) switch { 0 => "•", 1 => "◦", _ => "▪" }),
                    properties));
            }
            else
            {
                style.Add(new XElement(
                    OdtXml.Text + "list-level-style-number",
                    new XAttribute(OdtXml.Text + "level", level),
                    new XAttribute(OdtXml.Style + "num-suffix", "."),
                    new XAttribute(OdtXml.Style + "num-format", NumFormatFor(numberFormat)),
                    properties));
            }
        }

        return style;
    }

    /// <summary>
    /// The IR's numbering format as ODT spells it. ODT names a format by an
    /// example of its first value, so "a" means lower-case letters.
    /// </summary>
    internal static string NumFormatFor(string? numberFormat) => numberFormat switch
    {
        "lowerLetter" => "a",
        "upperLetter" => "A",
        "lowerRoman" => "i",
        "upperRoman" => "I",
        _ => "1",
    };

    /// <summary>The IR's name for an ODT numbering format.</summary>
    internal static string NumberFormatFrom(string? numFormat) => numFormat switch
    {
        "a" => "lowerLetter",
        "A" => "upperLetter",
        "i" => "lowerRoman",
        "I" => "upperRoman",
        _ => "decimal",
    };

    /// <summary>
    /// The font faces the document refers to. ODT wants them declared, and an
    /// embedded font is declared here too, pointing at the file inside the
    /// package (Section 7.4).
    /// </summary>
    /// <remarks>
    /// <para>The regular face of an embedded family is declared under the
    /// family's own name, because that is the name every run in the document
    /// already refers to through <c>style:font-name</c>. The other three get
    /// names of their own - a declaration's name has to be unique - and are
    /// tied back to the family by <c>svg:font-family</c> together with the
    /// weight and the slant, which is how a reader picks the bold file for
    /// bold text.</para>
    ///
    /// <para>Unlike DOCX, ODT does not obfuscate: the font goes into the
    /// package as itself. That is the format's decision, not this program's,
    /// and it is why the rights check before embedding matters just as
    /// much.</para>
    /// </remarks>
    /// <remarks>
    /// Deduplicated by <c>style:name</c>, which ODF requires to be unique, and
    /// the embedded faces win.
    /// <para>
    /// The two built-in declarations used to be emitted unconditionally, and an
    /// embedded family's Regular face is declared under the bare family name -
    /// so embedding Calibri, this app's own default font, produced two
    /// <c>style:font-face</c> elements called "Calibri" (IA-178). That is
    /// invalid ODF, and a reader takes the first: the one with no
    /// <c>svg:font-face-src</c>. The embedded file was then ignored and the
    /// feature silently did nothing - on the most ordinary document there is.
    /// The careful reasoning about uniqueness among the four faces, below,
    /// never considered the two constants.
    /// </para>
    /// </remarks>
    internal static XElement FontFaceDeclarations(IEnumerable<EmbeddedFont>? embedded = null)
    {
        var declarations = new XElement(OdtXml.Office + "font-face-decls");
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The embedded faces go in first, so a built-in name that collides
        // with one is the declaration that gets dropped.
        foreach (var font in embedded ?? [])
        {
            var face = EmbeddedFace(font);

            if (face.Attribute(OdtXml.Style + "name")?.Value is { } name && named.Add(name))
            {
                declarations.Add(face);
            }
        }

        foreach (var builtIn in new[] { "Calibri", "Consolas" })
        {
            if (!named.Add(builtIn))
            {
                continue;
            }

            declarations.Add(new XElement(
                OdtXml.Style + "font-face",
                new XAttribute(OdtXml.Style + "name", builtIn),
                new XAttribute(OdtXml.Svg + "font-family", builtIn)));
        }

        return declarations;
    }

    /// <summary>The folder embedded fonts live in inside an .odt package.</summary>
    internal const string FontFolder = "Fonts/";

    private static XElement EmbeddedFace(EmbeddedFont font)
    {
        var bold = font.Face is FontFace.Bold or FontFace.BoldItalic;
        var italic = font.Face is FontFace.Italic or FontFace.BoldItalic;

        return new XElement(
            OdtXml.Style + "font-face",
            new XAttribute(
                OdtXml.Style + "name",
                font.Face == FontFace.Regular ? font.Family : $"{font.Family} {font.Face}"),
            new XAttribute(OdtXml.Svg + "font-family", font.Family),
            new XAttribute(OdtXml.Svg + "font-style", italic ? "italic" : "normal"),
            new XAttribute(OdtXml.Svg + "font-weight", bold ? "bold" : "normal"),
            new XElement(
                OdtXml.Svg + "font-face-src",
                new XElement(
                    OdtXml.Svg + "font-face-uri",
                    new XAttribute(OdtXml.Xlink + "href", FontFolder + font.FileName),
                    new XAttribute(OdtXml.Xlink + "type", "simple"),
                    new XAttribute(OdtXml.Xlink + "actuate", "onRequest"),
                    new XElement(
                        OdtXml.Svg + "font-face-format",
                        new XAttribute(
                            OdtXml.Svg + "string",
                            font.Extension == ".otf" ? "opentype" : "truetype")))));
    }

    /// <summary>The media type for a font file inside the package.</summary>
    internal static string MediaTypeFor(string extension) =>
        extension.Equals(".otf", StringComparison.OrdinalIgnoreCase)
            ? "application/x-font-otf"
            : "application/x-font-ttf";

    /// <summary>The app's style sheet as ODT named styles.</summary>
    internal static XElement NamedStyles(StyleSheet styles)
    {
        var element = new XElement(OdtXml.Office + "styles");

        foreach (var style in styles.All)
        {
            element.Add(NamedStyle(style, styles));
        }

        // The paragraph style a horizontal rule uses.
        element.Add(new XElement(
            OdtXml.Style + "style",
            new XAttribute(OdtXml.Style + "name", RuleStyleName),
            new XAttribute(OdtXml.Style + "family", "paragraph"),
            new XAttribute(OdtXml.Style + "parent-style-name", StyleNameFor(StyleSheet.NormalStyleName)),
            new XElement(
                OdtXml.Style + "paragraph-properties",
                new XAttribute(OdtXml.Fo + "border-bottom", "0.5pt solid #808080"),
                new XAttribute(OdtXml.Fo + "padding-bottom", "0.04in"),
                new XAttribute(OdtXml.Fo + "margin-bottom", "0.08in"))));

        return element;
    }

    private static XElement NamedStyle(ParagraphStyle style, StyleSheet styles)
    {
        var textProperties = new XElement(
            OdtXml.Style + "text-properties",
            new XAttribute(OdtXml.Fo + "font-size", OdtXml.Points(style.SizePt)));

        if (styles.FamilyFor(style) is { } family)
        {
            textProperties.Add(new XAttribute(OdtXml.Style + "font-name", family));
            textProperties.Add(new XAttribute(OdtXml.Fo + "font-family", family));
        }

        if (style.Bold)
        {
            textProperties.Add(new XAttribute(OdtXml.Fo + "font-weight", "bold"));
        }

        if (style.Italic)
        {
            textProperties.Add(new XAttribute(OdtXml.Fo + "font-style", "italic"));
        }

        if (OdtXml.Color(style.Color) is { } color)
        {
            textProperties.Add(new XAttribute(OdtXml.Fo + "color", color));
        }

        if (OdtXml.Color(style.Shading) is { } shading)
        {
            textProperties.Add(new XAttribute(OdtXml.Fo + "background-color", shading));
        }

        var paragraphProperties = new XElement(
            OdtXml.Style + "paragraph-properties",
            new XAttribute(OdtXml.Fo + "margin-top", OdtXml.Points(style.SpaceBeforePt)),
            new XAttribute(OdtXml.Fo + "margin-bottom", OdtXml.Points(style.SpaceAfterPt)),
            new XAttribute(
                OdtXml.Fo + "line-height",
                (style.LineSpacing * 100).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%"));

        if (style.IndentLeftPt != 0)
        {
            paragraphProperties.Add(new XAttribute(OdtXml.Fo + "margin-left", OdtXml.Points(style.IndentLeftPt)));
        }

        var result = new XElement(
            OdtXml.Style + "style",
            new XAttribute(OdtXml.Style + "name", Encode(style.Name)),
            new XAttribute(OdtXml.Style + "family", "paragraph"),
            paragraphProperties,
            textProperties);

        if (style.OutlineLevel is { } outline)
        {
            result.Add(new XAttribute(OdtXml.Style + "default-outline-level", outline));
        }

        if (style.Name != StyleSheet.NormalStyleName)
        {
            result.Add(new XAttribute(
                OdtXml.Style + "parent-style-name",
                Encode(StyleSheet.NormalStyleName)));
        }

        return result;
    }

    /// <summary>The page layout, from the IR's page setup.</summary>
    internal static XElement PageLayout(PageSetup page)
    {
        var width = Docx.DocxWriter.PaperWidthPt(page.Paper);
        var height = Docx.DocxWriter.PaperHeightPt(page.Paper);

        return new XElement(
            OdtXml.Office + "automatic-styles",
            new XElement(
                OdtXml.Style + "page-layout",
                new XAttribute(OdtXml.Style + "name", "SpPage"),
                new XElement(
                    OdtXml.Style + "page-layout-properties",
                    new XAttribute(OdtXml.Fo + "page-width", OdtXml.Points(page.Landscape ? height : width)),
                    new XAttribute(OdtXml.Fo + "page-height", OdtXml.Points(page.Landscape ? width : height)),
                    new XAttribute(
                        OdtXml.Style + "print-orientation",
                        page.Landscape ? "landscape" : "portrait"),
                    new XAttribute(OdtXml.Fo + "margin-top", OdtXml.Points(page.MarginTopPt)),
                    new XAttribute(OdtXml.Fo + "margin-bottom", OdtXml.Points(page.MarginBottomPt)),
                    new XAttribute(OdtXml.Fo + "margin-left", OdtXml.Points(page.MarginLeftPt)),
                    new XAttribute(OdtXml.Fo + "margin-right", OdtXml.Points(page.MarginRightPt)))));
    }

    /// <summary>
    /// The master page that points at <see cref="PageLayout"/>.
    /// </summary>
    /// <remarks>
    /// Without this the page layout is written and nothing refers to it. ODF
    /// applies page geometry through a master page, so every other reader fell
    /// back to its own default - save A4 landscape with custom margins, open it
    /// in LibreOffice, and get Letter portrait. This program alone honoured the
    /// setting, because its reader looks the layout up directly, which is how
    /// the gap stayed invisible: round-tripping proved only that it agreed with
    /// itself.
    /// <para>
    /// Named "Standard" because that is the name ODF's own default paragraph
    /// style expects to find.
    /// </para>
    /// </remarks>
    internal static XElement MasterStyles() =>
        new(
            OdtXml.Office + "master-styles",
            new XElement(
                OdtXml.Style + "master-page",
                new XAttribute(OdtXml.Style + "name", "Standard"),
                new XAttribute(OdtXml.Style + "page-layout-name", "SpPage")));
}
