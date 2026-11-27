using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using ScratchpadLite.Core.Fonts;
using ScratchpadLite.Core.Model;
using ScratchpadLite.Core.Platform;
using IrBlock = ScratchpadLite.Core.Model.Block;
using IrParagraph = ScratchpadLite.Core.Model.Paragraph;
using IrTable = ScratchpadLite.Core.Model.Table;

namespace ScratchpadLite.Core.Formats.Odt;

/// <summary>
/// Reads an OpenDocument text file into the IR (Section 7.2).
/// </summary>
/// <remarks>
/// The same shape of problem as .docx: formatting is in styles, and a style
/// may be based on another, so the definitions have to be flattened before the
/// content means anything. ODT splits them across two parts - the named styles
/// in <c>styles.xml</c> and the automatic styles for direct formatting in
/// <c>content.xml</c> - and a document refers to both by the same kind of
/// name, so both are loaded into one table.
/// <para>
/// Read with <see cref="XDocument"/> through <see cref="Limits.SafeXml"/>: an
/// ODT is untrusted input, and an XML parser with DTD processing left on is an
/// entity-expansion attack waiting to happen (Section 7.5).
/// </para>
/// </remarks>
internal static class OdtReader
{
    /// <summary>How many embedded font faces one document may carry (Section 7.5).</summary>
    private const int MaxEmbeddedFaces = 64;

    internal static ReadResult Read(Stream input, StyleSheet styles, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(styles);

        using var zip = new ZipArchive(input, ZipArchiveMode.Read);

        Limits.CheckZip(zip);
        CheckMimeType(zip);

        var warnings = new List<string>();

        // One cache for the whole read: styles.xml used to be inflated and
        // parsed three times and content.xml twice (IA-106).
        var parts = new OdtParts(zip);
        var resolver = StyleTable.From(parts, styles);
        var content = parts.Get("content.xml")
                      ?? throw new InvalidDataException("this .odt has no content.xml");

        var body = content.Root?
            .Element(OdtXml.Office + "body")?
            .Element(OdtXml.Office + "text");

        if (body is null)
        {
            return new ReadResult(SpDocument.Empty, warnings);
        }

        var context = new Context(zip, resolver, styles, warnings, ct);
        var blocks = ReadBlocks(body, context, listLevel: -1, depth: 0);

        if (blocks.Count == 0)
        {
            blocks = [new IrParagraph()];
        }

        var fonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        PageFacts.CollectFonts(blocks, fonts);

        return new ReadResult(
            new SpDocument(blocks, ReadMeta(parts), ReadPage(parts, warnings), fonts),
            warnings)
        {
            EmbeddedFonts = ReadEmbeddedFonts(parts, content, warnings),
        };
    }

    /// <summary>
    /// The fonts the package carries (Section 7.4), declared in
    /// <c>office:font-face-decls</c> and stored as files beside the content.
    /// </summary>
    /// <remarks>
    /// Both content.xml and styles.xml may declare them, and a file written
    /// by this program declares them in both, so what comes back is deduped
    /// by the file each declaration points at. Everything here came out of
    /// somebody else's zip, so the href is checked for the usual escapes
    /// before anything is opened (Section 7.5).
    /// </remarks>
    private static IReadOnlyList<EmbeddedFont> ReadEmbeddedFonts(
        OdtParts parts, XDocument content, List<string> warnings)
    {
        var declarations = new List<XElement>();

        foreach (var document in new[] { content, parts.Get("styles.xml") })
        {
            if (document?.Root?.Element(OdtXml.Office + "font-face-decls") is { } decls)
            {
                declarations.AddRange(decls.Elements(OdtXml.Style + "font-face"));
            }
        }

        var found = new List<EmbeddedFont>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var face in declarations)
        {
            if (found.Count >= MaxEmbeddedFaces)
            {
                warnings.Add(
                    $"this document embeds more than {MaxEmbeddedFaces} font faces; "
                    + "the rest were left out");

                break;
            }

            var href = face
                .Element(OdtXml.Svg + "font-face-src")?
                .Element(OdtXml.Svg + "font-face-uri")?
                .Attribute(OdtXml.Xlink + "href")?.Value;

            if (string.IsNullOrWhiteSpace(href) || !seen.Add(href))
            {
                continue;
            }

            var family = face.Attribute(OdtXml.Svg + "font-family")?.Value
                         ?? face.Attribute(OdtXml.Style + "name")?.Value;

            if (string.IsNullOrWhiteSpace(family))
            {
                continue;
            }

            if (ReadFontFile(parts.Zip, href!, family!, FaceOf(face), warnings) is { } font)
            {
                found.Add(font);
            }
        }

        return found;
    }

    private static FontFace FaceOf(XElement face)
    {
        var weight = face.Attribute(OdtXml.Svg + "font-weight")?.Value ?? "";
        var slant = face.Attribute(OdtXml.Svg + "font-style")?.Value ?? "";

        var bold = weight.Contains("bold", StringComparison.OrdinalIgnoreCase)
                   || (int.TryParse(
                           weight,
                           System.Globalization.NumberStyles.Integer,
                           System.Globalization.CultureInfo.InvariantCulture,
                           out var numeric)
                       && numeric >= 600);

        var italic = slant.Contains("italic", StringComparison.OrdinalIgnoreCase)
                     || slant.Contains("oblique", StringComparison.OrdinalIgnoreCase);

        return (bold, italic) switch
        {
            (true, true) => FontFace.BoldItalic,
            (true, false) => FontFace.Bold,
            (false, true) => FontFace.Italic,
            _ => FontFace.Regular,
        };
    }

    private static EmbeddedFont? ReadFontFile(
        ZipArchive zip, string href, string family, FontFace face, List<string> warnings)
    {
        try
        {
            var path = href.TrimStart('.', '/');

            Limits.CheckEntryName(path);

            if (zip.GetEntry(path) is not { } entry)
            {
                return null;
            }

            Limits.CheckDecodedFontSize(entry.Length);

            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);

            var bytes = buffer.ToArray();

            if (!LooksLikeAFont(bytes))
            {
                warnings.Add($"the embedded font file for {family} is not a font and was left out");

                return null;
            }

            return new EmbeddedFont(family, face, bytes)
            {
                Extension = FontEmbedding.ExtensionFor(bytes),
            };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException
                                      or ArgumentException or ContentRefusedException)
        {
            warnings.Add($"an embedded font for {family} could not be read: {ex.Message}");

            return null;
        }
    }

    private static bool LooksLikeAFont(ReadOnlySpan<byte> bytes) =>
        bytes.Length > 32
        && (bytes.StartsWith("\0\u0001\0\0"u8)
            || bytes.StartsWith("OTTO"u8)
            || bytes.StartsWith("true"u8)
            || bytes.StartsWith("ttcf"u8));

    private sealed record Context(
        ZipArchive Zip,
        StyleTable Styles,
        StyleSheet Sheet,
        List<string> Warnings,
        CancellationToken Ct);

    /// <summary>
    /// Refuses a document whose elements nest deeper than
    /// <see cref="Limits.MaxBlockDepth"/>.
    /// </summary>
    /// <remarks>
    /// Every structural walk in this reader recurses on XML nesting, and until
    /// now none of them counted. <see cref="Limits.CheckDepth"/> guards the
    /// walkers <em>downstream</em> of the reader - the WPF bridge, the .txt
    /// flattener, the lossy-save check - because it runs where a file becomes
    /// IR. That is after this reader has already recursed, so it could not
    /// help here: 20,000 nested <c>text:span</c> elements, a few hundred bytes
    /// after deflate, overflowed the stack inside
    /// <see cref="ReadInlines"/>/<see cref="ReadInlineElement"/> before any IR
    /// existed. A StackOverflowException cannot be caught in .NET, so
    /// DocumentIo's handler never ran and the process died with every other
    /// tab's unsaved work.
    /// <para>
    /// XDocument.Load itself survives that file: the Xml.Linq loader is
    /// iterative. It is this walk that was not.
    /// </para>
    /// <para>
    /// The same limit as the IR check, so a document cannot be refused by one
    /// and accepted by the other. Counted across blocks and inlines together,
    /// which is conservative and simpler to reason about than two counters.
    /// </para>
    /// </remarks>
    private static void CheckNesting(int depth)
    {
        if (depth > Limits.MaxBlockDepth)
        {
            throw new DocumentTooDeepException(
                $"This .odt nests its elements more than {Limits.MaxBlockDepth} deep, "
                + "which is past what can be opened safely.");
        }
    }

    /// <summary>
    /// Checks the <c>mimetype</c> entry, which is how an ODT says what it is
    /// (Section 7.2).
    /// </summary>
    private static void CheckMimeType(ZipArchive zip)
    {
        var entry = zip.GetEntry("mimetype");

        if (entry is null)
        {
            // A zip with no mimetype entry is not an ODT. It may well be a
            // .docx someone renamed, which is worth saying.
            throw new InvalidDataException(
                "this file has no mimetype entry, so it is not an OpenDocument file");
        }

        using var stream = entry.Open();
        using var reader = new StreamReader(stream);

        var declared = reader.ReadToEnd().Trim();

        if (!declared.Equals(OdtXml.MimeType, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"this is an OpenDocument file of type '{declared}', not a text document");
        }
    }

    private static List<IrBlock> ReadBlocks(XElement parent, Context context, int listLevel, int depth)
    {
        CheckNesting(depth);

        var blocks = new List<IrBlock>();

        foreach (var element in parent.Elements())
        {
            context.Ct.ThrowIfCancellationRequested();

            var name = element.Name;

            if (name == OdtXml.Text + "p" || name == OdtXml.Text + "h")
            {
                // A rule has to be recognised here rather than inside
                // ReadParagraph, which can only return a paragraph - and
                // returning an empty one is how a rule quietly became a blank
                // line on every round trip.
                blocks.Add(IsRule(element, context)
                    ? new HorizontalRule()
                    : ReadParagraph(element, context, list: null, depth));
            }
            else if (name == OdtXml.Text + "list")
            {
                blocks.AddRange(ReadList(element, context, listLevel + 1, depth + 1));
            }
            else if (name == OdtXml.Table + "table")
            {
                blocks.Add(ReadTable(element, context, depth + 1));
            }
            else if (name == OdtXml.Text + "section" || name == OdtXml.Text + "list-item")
            {
                blocks.AddRange(ReadBlocks(element, context, listLevel, depth + 1));
            }
        }

        return blocks;
    }

    private static IrParagraph ReadParagraph(XElement element, Context context, ListInfo? list, int depth)
    {
        var styleName = element.Attribute(OdtXml.Text + "style-name")?.Value;
        var resolved = context.Styles.Resolve(styleName);
        var sheetStyle = context.Sheet[resolved.AppStyleName];
        var inlines = ReadInlines(element, context, resolved, sheetStyle, depth + 1);

        return new IrParagraph
        {
            StyleName = resolved.AppStyleName,
            Align = resolved.Align,

            // A list item's indents come from the list style, not the
            // paragraph, so taking them would double them on the way out.
            // Elsewhere, an indent the app's own style already has is not
            // direct formatting - Quote is indented by the style sheet, and
            // reading that back as an indent on the paragraph would add it
            // again the next time the file was written.
            IndentLeftPt = list is not null || Near(resolved.IndentLeftPt, sheetStyle.IndentLeftPt)
                ? 0
                : resolved.IndentLeftPt ?? 0,
            IndentRightPt = resolved.IndentRightPt ?? 0,
            FirstLinePt = list is null ? resolved.FirstLinePt ?? 0 : 0,
            SpaceBeforePt = Near(resolved.SpaceBeforePt, sheetStyle.SpaceBeforePt)
                ? null
                : resolved.SpaceBeforePt,
            SpaceAfterPt = Near(resolved.SpaceAfterPt, sheetStyle.SpaceAfterPt)
                ? null
                : resolved.SpaceAfterPt,
            LineSpacing = Near(resolved.LineSpacing, sheetStyle.LineSpacing)
                ? null
                : resolved.LineSpacing,
            List = list,
            PageBreakBefore = resolved.PageBreakBefore,
            Inlines = inlines,
        };
    }

    /// <summary>
    /// Whether this paragraph is a horizontal rule.
    /// </summary>
    /// <remarks>
    /// ODT has no rule element, so every implementation writes one as an empty
    /// paragraph whose only border is at the bottom - the same convention
    /// .docx uses. "Empty" has to mean empty of anything at all, not just of
    /// text: a paragraph holding only a picture has no text either, and
    /// turning that into a rule would throw the picture away.
    /// </remarks>
    private static bool IsRule(XElement element, Context context)
    {
        var resolved = context.Styles.Resolve(element.Attribute(OdtXml.Text + "style-name")?.Value);

        return resolved.BorderBottomOnly
               && element.Value.Length == 0
               && !element.Elements().Any();
    }

    private static List<IrBlock> ReadList(XElement element, Context context, int level, int depth)
    {
        CheckNesting(depth);

        var blocks = new List<IrBlock>();
        var styleName = element.Attribute(OdtXml.Text + "style-name")?.Value;
        var kind = context.Styles.ListKindFor(styleName);

        var info = new ListInfo(
            kind,
            Math.Clamp(level, 0, 8),
            context.Styles.NumberFormatFor(styleName));

        foreach (var item in element.Elements(OdtXml.Text + "list-item"))
        {
            var first = true;

            // A start value belongs to the item it is on, not to the list, and
            // only the first item's can be carried: the IR says where a list
            // begins, not that it restarts in the middle.
            if (Int(item.Attribute(OdtXml.Text + "start-value")) is { } start
                && ReferenceEquals(item, element.Elements(OdtXml.Text + "list-item").First()))
            {
                info = info with { Start = start };
            }

            foreach (var inner in item.Elements())
            {
                if (inner.Name == OdtXml.Text + "p" || inner.Name == OdtXml.Text + "h")
                {
                    blocks.Add(ReadParagraph(
                        inner,
                        context,
                        first ? info : info with { Start = 1 },
                        depth + 1));

                    first = false;
                }
                else if (inner.Name == OdtXml.Text + "list")
                {
                    blocks.AddRange(ReadList(inner, context, level + 1, depth + 1));
                }
                else
                {
                    blocks.AddRange(ReadBlocks(inner, context, level, depth + 1));
                }
            }
        }

        return blocks;
    }

    /// <summary>
    /// This table's own rows, in document order.
    /// </summary>
    /// <remarks>
    /// Deliberately NOT <c>Descendants</c>. Descendants returns rows at every
    /// depth, so a nested table's rows were read as rows of the outer table AND
    /// again, correctly, through the cell that holds them. That duplicated the
    /// content and made the work 2^depth: a measured 736-byte file produced
    /// 16,777,215 rows and 8,388,608 copies of one paragraph in 91 seconds.
    /// The DOCX reader has always used the direct-children form; this is the
    /// same rule. ODF also allows rows inside table-header-rows, which are this
    /// table's rows too, so those are included - but only one level down, not
    /// through a nested table.
    /// </remarks>
    private static IEnumerable<XElement> DirectRows(XElement table)
    {
        foreach (var child in table.Elements())
        {
            if (child.Name == OdtXml.Table + "table-row")
            {
                yield return child;
            }
            else if (child.Name == OdtXml.Table + "table-header-rows")
            {
                foreach (var row in child.Elements(OdtXml.Table + "table-row"))
                {
                    yield return row;
                }
            }
        }
    }

    private static IrTable ReadTable(XElement element, Context context, int depth)
    {
        CheckNesting(depth);

        var rows = new List<IReadOnlyList<Cell>>();

        foreach (var row in DirectRows(element))
        {
            context.Ct.ThrowIfCancellationRequested();

            var cells = new List<Cell>();

            foreach (var cell in row.Elements())
            {
                // A covered cell is the hole left by a span above it, not a
                // cell of its own.
                if (cell.Name == OdtXml.Table + "covered-table-cell")
                {
                    continue;
                }

                if (cell.Name != OdtXml.Table + "table-cell")
                {
                    continue;
                }

                var colSpan = Int(cell.Attribute(OdtXml.Table + "number-columns-spanned")) ?? 1;
                var rowSpan = Int(cell.Attribute(OdtXml.Table + "number-rows-spanned")) ?? 1;
                var cellStyle = cell.Attribute(OdtXml.Table + "style-name")?.Value;

                cells.Add(new Cell(
                    ReadBlocks(cell, context, listLevel: -1, depth: depth + 1),
                    colSpan,
                    rowSpan,
                    context.Styles.CellShadingFor(cellStyle)));
            }

            if (cells.Count > 0)
            {
                rows.Add(cells);
            }
        }

        var widths = element.Elements(OdtXml.Table + "table-column")
            .Select(c => context.Styles.ColumnWidthFor(c.Attribute(OdtXml.Table + "style-name")?.Value) ?? 0)
            .ToList();

        // Borders come from the cells, since that is the only place ODT puts
        // them. A table counts as bordered when any of its cells is.
        var bordered = element.Descendants(OdtXml.Table + "table-cell")
            .Any(c => context.Styles.CellHasBorder(c.Attribute(OdtXml.Table + "style-name")?.Value));

        return new IrTable(
            rows,
            widths.Count > 0 && widths.Any(w => w > 0) ? widths : null,
            Borders: bordered);
    }

    private static List<Model.Inline> ReadInlines(
        XElement parent,
        Context context,
        StyleTable.Resolved paragraphStyle,
        ParagraphStyle sheetStyle,
        int depth,
        CharStyle? inherited = null,
        string? link = null)
    {
        CheckNesting(depth);

        var inlines = new List<Model.Inline>();
        var style = inherited ?? paragraphStyle.Character(sheetStyle, context.Sheet);

        foreach (var node in parent.Nodes())
        {
            switch (node)
            {
                case XText text:
                    if (text.Value.Length > 0)
                    {
                        inlines.Add(new TextRun(text.Value, style));
                    }

                    break;

                case XElement element:
                    ReadInlineElement(
                        element, context, paragraphStyle, sheetStyle, style, link, inlines, depth + 1);
                    break;
            }
        }

        return inlines;
    }

    private static void ReadInlineElement(
        XElement element,
        Context context,
        StyleTable.Resolved paragraphStyle,
        ParagraphStyle sheetStyle,
        CharStyle style,
        string? link,
        List<Model.Inline> inlines,
        int depth)
    {
        CheckNesting(depth);

        var name = element.Name;

        if (name == OdtXml.Text + "span")
        {
            var spanStyle = context.Styles.Resolve(element.Attribute(OdtXml.Text + "style-name")?.Value);
            var applied = spanStyle.ApplyTo(style, sheetStyle, context.Sheet);

            inlines.AddRange(ReadInlines(
                element, context, paragraphStyle, sheetStyle, depth + 1, applied with { Link = link }, link));
        }
        else if (name == OdtXml.Text + "a")
        {
            var target = element.Attribute(OdtXml.Xlink + "href")?.Value;

            inlines.AddRange(ReadInlines(
                element, context, paragraphStyle, sheetStyle, depth + 1, style with { Link = target }, target));
        }
        else if (name == OdtXml.Text + "s")
        {
            // text:s carries a run of spaces ODT would otherwise collapse.
            var count = Int(element.Attribute(OdtXml.Text + "c")) ?? 1;

            inlines.Add(new TextRun(new string(' ', Math.Clamp(count, 1, 1000)), style));
        }
        else if (name == OdtXml.Text + "tab")
        {
            inlines.Add(new TextRun("\t", style));
        }
        else if (name == OdtXml.Text + "line-break")
        {
            inlines.Add(new Model.LineBreak());
        }
        else if (name == OdtXml.Draw + "frame")
        {
            if (ReadImage(element, context) is { } image)
            {
                inlines.Add(image);
            }
        }
        else if (name == OdtXml.Text + "note" || name == OdtXml.Office + "annotation")
        {
            // Footnotes and comments, which the IR has no place for.
            Warn(context, "Footnotes and comments in this file were left out.");
        }
        else
        {
            // Something unknown that still holds text - a bookmark, a field,
            // a change-tracking marker. Its text is kept; the wrapper is not.
            inlines.AddRange(ReadInlines(
                element, context, paragraphStyle, sheetStyle, depth + 1, style, link));
        }
    }

    private static ImageRun? ReadImage(XElement frame, Context context)
    {
        var image = frame.Element(OdtXml.Draw + "image");
        var href = image?.Attribute(OdtXml.Xlink + "href")?.Value;

        if (href is null)
        {
            return null;
        }

        if (Uri.TryCreate(href, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https")
        {
            Warn(context, "Images from the web were not loaded.");
            return null;
        }

        var entry = context.Zip.GetEntry(href.TrimStart('.', '/'));

        if (entry is null)
        {
            Warn(context, "Some images could not be found inside the file.");
            return null;
        }

        byte[] bytes;

        try
        {
            using var stream = entry.Open();

            // Bounded on the bytes that arrive, not on the length the archive
            // declares. The embedded-FONT path here has always been capped;
            // the image path had no limit of any kind.
            bytes = Limits.ReadAtMost(stream, Limits.MaxImageBytes, "an image inside this document");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ContentRefusedException)
        {
            Log.Warn($"an image inside an .odt could not be read: {ex.Message}");
            Warn(context, "Some images inside the file could not be read.");

            return null;
        }

        // The bytes decide the type, not the href. See ImageBytes: the name
        // inside the package is the attacker's, and an unknown extension used
        // to default to image/png (IA-108).
        if (ImageBytes.MimeOf(bytes) is not { } mime)
        {
            Warn(context, "Something in this file that claimed to be a picture was not one.");

            return null;
        }

        return new ImageRun(
            bytes,
            mime,
            OdtXml.ToPoints(frame.Attribute(OdtXml.Svg + "width")?.Value) ?? 0,
            OdtXml.ToPoints(frame.Attribute(OdtXml.Svg + "height")?.Value) ?? 0,
            frame.Element(OdtXml.Svg + "desc")?.Value ?? "");
    }

    private static Dictionary<string, string> ReadMeta(OdtParts parts)
    {
        var meta = new Dictionary<string, string>();
        var document = parts.Get("meta.xml");
        var element = document?.Root?.Element(OdtXml.Office + "meta");

        if (element is null)
        {
            return meta;
        }

        if (element.Element(OdtXml.Dc + "title")?.Value is { Length: > 0 } title)
        {
            meta["title"] = title;
        }

        var author = element.Element(OdtXml.Dc + "creator")?.Value
                     ?? element.Element(OdtXml.Meta + "initial-creator")?.Value;

        if (author is { Length: > 0 })
        {
            meta["author"] = author;
        }

        if (element.Element(OdtXml.Dc + "subject")?.Value is { Length: > 0 } subject)
        {
            meta["subject"] = subject;
        }

        return meta;
    }

    private static PageSetup ReadPage(OdtParts parts, List<string> warnings)
    {
        var document = parts.Get("styles.xml");

        var layout = document?.Root?
            .Elements(OdtXml.Office + "automatic-styles")
            .Elements(OdtXml.Style + "page-layout")
            .FirstOrDefault()?
            .Element(OdtXml.Style + "page-layout-properties");

        if (layout is null)
        {
            return new PageSetup();
        }

        var width = OdtXml.ToPoints(layout.Attribute(OdtXml.Fo + "page-width")?.Value) ?? 612;
        var height = OdtXml.ToPoints(layout.Attribute(OdtXml.Fo + "page-height")?.Value) ?? 792;

        var landscape = layout.Attribute(OdtXml.Style + "print-orientation")?.Value
            is { } orientation && orientation.Equals("landscape", StringComparison.OrdinalIgnoreCase);

        var shortSide = Math.Min(width, height);
        var longSide = Math.Max(width, height);
        var paper = PageFacts.PaperFor(shortSide, longSide, out var recognised);

        if (!recognised)
        {
            warnings.Add(PageFacts.UnknownPaperWarning(shortSide, longSide));
        }

        return new PageSetup(
            paper,
            landscape,
            OdtXml.ToPoints(layout.Attribute(OdtXml.Fo + "margin-top")?.Value) ?? 72,
            OdtXml.ToPoints(layout.Attribute(OdtXml.Fo + "margin-bottom")?.Value) ?? 72,
            OdtXml.ToPoints(layout.Attribute(OdtXml.Fo + "margin-left")?.Value) ?? 72,
            OdtXml.ToPoints(layout.Attribute(OdtXml.Fo + "margin-right")?.Value) ?? 72);
    }

    private static void Warn(Context context, string message)
    {
        if (!context.Warnings.Contains(message, StringComparer.Ordinal))
        {
            context.Warnings.Add(message);
        }
    }

    /// <remarks>
    /// Invariant, like every <c>double</c> parse in these files. It used the
    /// ambient culture, which for ASCII digits every culture agrees on - the
    /// one real divergence being a culture whose negative sign is not "-", and
    /// a negative span or start value is nonsense anyway (IA-104). Consistency
    /// is the reason, not a defect anybody would hit.
    /// </remarks>
    private static int? Int(XAttribute? attribute) =>
        attribute?.Value is { } value
        && int.TryParse(
            value,
            System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : null;

    private static bool Near(double? a, double b) => a is null || Math.Abs(a.Value - b) < 0.01;
}
