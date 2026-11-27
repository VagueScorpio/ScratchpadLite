using System.Xml.Linq;

namespace ScratchpadLite.Core.Formats.Odt;

/// <summary>
/// The OpenDocument namespaces and the small helpers both the reader and the
/// writer need (Section 7.2).
/// </summary>
/// <remarks>
/// ODT is namespace-heavy: a single paragraph touches four of them, and an
/// attribute in the wrong namespace is silently ignored rather than rejected -
/// which makes a mistake here show up as a property that quietly does nothing.
/// So every name used anywhere is defined once, here.
/// </remarks>
internal static class OdtXml
{
    internal static readonly XNamespace Office =
        "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    internal static readonly XNamespace Style =
        "urn:oasis:names:tc:opendocument:xmlns:style:1.0";

    internal static readonly XNamespace Text =
        "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    internal static readonly XNamespace Table =
        "urn:oasis:names:tc:opendocument:xmlns:table:1.0";

    internal static readonly XNamespace Draw =
        "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";

    internal static readonly XNamespace Fo =
        "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";

    internal static readonly XNamespace Svg =
        "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";

    internal static readonly XNamespace Xlink = "http://www.w3.org/1999/xlink";

    internal static readonly XNamespace Meta =
        "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";

    internal static readonly XNamespace Manifest =
        "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    internal static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    internal const string MimeType = "application/vnd.oasis.opendocument.text";

    /// <summary>The namespace declarations every ODT part carries.</summary>
    internal static XAttribute[] Declarations() =>
    [
        new(XNamespace.Xmlns + "office", Office.NamespaceName),
        new(XNamespace.Xmlns + "style", Style.NamespaceName),
        new(XNamespace.Xmlns + "text", Text.NamespaceName),
        new(XNamespace.Xmlns + "table", Table.NamespaceName),
        new(XNamespace.Xmlns + "draw", Draw.NamespaceName),
        new(XNamespace.Xmlns + "fo", Fo.NamespaceName),
        new(XNamespace.Xmlns + "svg", Svg.NamespaceName),
        new(XNamespace.Xmlns + "xlink", Xlink.NamespaceName),
        new(XNamespace.Xmlns + "meta", Meta.NamespaceName),
        new(XNamespace.Xmlns + "dc", Dc.NamespaceName),
    ];

    /// <summary>A length in points, as ODT writes it.</summary>
    internal static string Points(double value) =>
        value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "pt";

    /// <summary>
    /// Reads an ODT length into points.
    /// </summary>
    /// <remarks>
    /// ODT allows any CSS unit, and real files use all of them: LibreOffice
    /// writes centimetres or inches depending on the locale it was set up in,
    /// and a file from a converter may use millimetres or pixels. Reading only
    /// points would silently ignore most files' measurements.
    /// </remarks>
    internal static double? ToPoints(string? length)
    {
        if (string.IsNullOrWhiteSpace(length))
        {
            return null;
        }

        var text = length.Trim();
        var digits = text.Length;

        while (digits > 0 && !char.IsAsciiDigit(text[digits - 1]) && text[digits - 1] != '.')
        {
            digits--;
        }

        // Trimmed, so "1.5 cm" works. Only the ends of the whole string were
        // trimmed before, which left the unit as " cm" and the measurement was
        // dropped (IA-182).
        var unit = text[digits..].Trim().ToLowerInvariant();

        if (!double.TryParse(
                text.AsSpan(0, digits),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var value))
        {
            return null;
        }

        return unit switch
        {
            "pt" or "" => value,
            "cm" => value * 72 / 2.54,
            "mm" => value * 72 / 25.4,
            "in" => value * 72,
            "pc" => value * 12,
            "px" => value * 72 / 96,
            _ => null,
        };
    }

    /// <summary>
    /// An ODT length that may be relative - <c>115%</c>, <c>1.2em</c> - read
    /// into points against <paramref name="reference"/>.
    /// </summary>
    /// <remarks>
    /// Both units are legal in ODF and both were dropped silently, and
    /// <c>fo:font-size="115%"</c> is what LibreOffice writes for its own
    /// heading styles - so the size fell back to whatever was inherited, with
    /// nothing said (IA-182). They are resolved only where a reference value
    /// is genuinely known, which for a font size is the size inherited from
    /// the parent style. A relative margin or column width has no such
    /// reference here and is still dropped.
    /// <para>
    /// <c>ex</c> is treated as half an em, which is the usual approximation
    /// when the font's x-height is not to hand.
    /// </para>
    /// </remarks>
    internal static double? ToPointsRelative(string? length, double reference)
    {
        if (string.IsNullOrWhiteSpace(length) || reference <= 0)
        {
            return ToPoints(length);
        }

        var text = length.Trim();

        if (text.EndsWith('%')
            && double.TryParse(
                text.AsSpan(0, text.Length - 1),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var percent))
        {
            return percent > 0 ? reference * percent / 100 : null;
        }

        foreach (var (unit, factor) in new[] { ("em", 1.0), ("ex", 0.5) })
        {
            if (!text.EndsWith(unit, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (double.TryParse(
                    text.AsSpan(0, text.Length - unit.Length).Trim(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var multiple))
            {
                return multiple > 0 ? reference * multiple * factor : null;
            }
        }

        return ToPoints(length);
    }

    /// <summary>A colour as ODT writes it, or null.</summary>
    /// <remarks>
    /// ODF requires <c>#rrggbb</c>. The test used to be <c>Length: 7</c>,
    /// using the length as a proxy for the shape - and "magenta" is seven
    /// characters, as is "#12345Z", so both were written into the file as
    /// colours (IA-101). Reachable from a hand-edited <c>data/styles.json</c>,
    /// which FormatCommands already treats as a place typos live.
    /// </remarks>
    internal static string? Color(string? color)
    {
        var normalized = Model.IrNormalizer.NormalizeColor(color);

        if (normalized is not { Length: 7 } || normalized[0] != '#')
        {
            return null;
        }

        for (var i = 1; i < 7; i++)
        {
            if (!char.IsAsciiHexDigit(normalized[i]))
            {
                return null;
            }
        }

        return normalized.ToLowerInvariant();
    }

    /// <summary>An ODT colour as an IR colour, or null for "transparent".</summary>
    internal static string? FromColor(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Model.IrNormalizer.NormalizeColor(value);
    }
}
