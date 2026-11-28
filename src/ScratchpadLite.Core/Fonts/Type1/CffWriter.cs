using System.Globalization;
using System.Buffers.Binary;
using System.Text;

namespace ScratchpadLite.Core.Fonts.Type1;

/// <summary>
/// Writes the CFF table a converted Type 1 font needs: header, Name INDEX,
/// Top DICT, String INDEX, CharStrings INDEX, charset and Private DICT
/// (Section 6.6.4, step 4).
/// </summary>
/// <remarks>
/// CFF is a compact format with one awkward property: the Top DICT holds byte
/// offsets to the charset, the CharStrings INDEX and the Private DICT, and
/// those offsets depend on how large the Top DICT is, which depends on how
/// large the offsets are. The usual answer is to iterate until it settles;
/// this writer instead makes every offset a fixed five-byte operand (the
/// 29 encoding, a full 32-bit integer), so the Top DICT's size is known before
/// the offsets are, and one pass is enough. A handful of wasted bytes in a
/// cache file is a good trade for not having a convergence loop.
/// </remarks>
public static class CffWriter
{
    /// <summary>One glyph as the writer needs it.</summary>
    public sealed record Glyph(string Name, byte[] CharString);

    /// <summary>What the Top DICT says about the font.</summary>
    public sealed record Info
    {
        public string FontName { get; init; } = "Converted";

        public string? FullName { get; init; }

        public string? FamilyName { get; init; }

        public string? Weight { get; init; }

        public string? Notice { get; init; }

        public double ItalicAngle { get; init; }

        public bool IsFixedPitch { get; init; }

        public double UnderlinePosition { get; init; } = -100;

        public double UnderlineThickness { get; init; } = 50;

        public double[] FontBBox { get; init; } = [0, 0, 1000, 1000];

        public double[] BlueValues { get; init; } = [];

        public double[] OtherBlues { get; init; } = [];

        public double StdHw { get; init; }

        public double StdVw { get; init; }

        /// <summary>Units per em, which Type 1's FontMatrix usually makes 1000.</summary>
        public int UnitsPerEm { get; init; } = 1000;
    }

    // Top DICT operators.
    private const int OpNotice = 1;
    private const int OpFullName = 2;
    private const int OpFamilyName = 3;
    private const int OpWeight = 4;
    private const int OpFontBBox = 5;
    private const int OpCharset = 15;
    private const int OpCharStrings = 17;
    private const int OpPrivate = 18;

    // Two-byte Top DICT operators (12 x).
    private const int OpIsFixedPitch = 1;
    private const int OpItalicAngle = 2;
    private const int OpUnderlinePosition = 3;
    private const int OpUnderlineThickness = 4;
    private const int OpFontMatrix = 7;

    // Private DICT operators.
    private const int OpBlueValues = 6;
    private const int OpOtherBlues = 7;
    private const int OpStdHw = 10;
    private const int OpStdVw = 11;
    private const int OpDefaultWidthX = 20;
    private const int OpNominalWidthX = 21;

    /// <summary>The number of names CFF has built in; anything else is a SID we add.</summary>
    private const int StandardStringCount = 391;

    public static byte[] Write(Info info, IReadOnlyList<Glyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(glyphs);

        if (glyphs.Count == 0)
        {
            throw new FontFormatException("a CFF font needs at least one glyph");
        }

        if (glyphs[0].Name != ".notdef")
        {
            throw new FontFormatException("glyph 0 of a CFF font must be .notdef");
        }

        var strings = new StringTable();

        // Glyph names become SIDs, in glyph order, which is what the charset
        // records. Glyph 0 is .notdef and is never in the charset.
        var charsetSids = new ushort[glyphs.Count - 1];
        for (var i = 1; i < glyphs.Count; i++)
        {
            charsetSids[i - 1] = strings.IdFor(glyphs[i].Name);
        }

        // The private dictionary is built once and its length handed to the
        // Top DICT, which used to build a second copy just to measure it
        // (IA-125). That also coupled correctness to determinism: if the
        // builder ever became order-dependent, the declared size and the
        // written dictionary would disagree and the font would be invalid with
        // nothing to point at.
        var privateDict = BuildPrivateDict(info);
        var topDict = BuildTopDict(
            info, strings, privateDict.Length,
            out var charsetSlot, out var charStringsSlot, out var privateSlot);

        // Encoded so that two names that differ stay different. These came out
        // of the private dictionary as Latin-1, and Encoding.ASCII.GetBytes
        // replaces every byte above 0x7F with '?' - so two glyph names
        // differing only in a high byte became the same charset string, and a
        // font named with an accent got a mangled PostScript name (IA-124).
        // Nothing checked for the characters a PostScript name may not contain
        // either.
        var nameIndex = BuildIndex([PostScriptName(info.FontName)]);
        var stringIndex = BuildIndex(strings.Added.Select(PostScriptName).ToArray());
        var globalSubrIndex = BuildIndex([]);
        var charset = BuildCharset(charsetSids);
        var charStringsIndex = BuildIndex(glyphs.Select(g => g.CharString).ToArray());

        var header = new byte[] { 1, 0, 4, 2 };          // major, minor, hdrSize, offSize

        // The Top DICT's own INDEX is measured before the offsets are known,
        // which is safe only because every reserved offset is a fixed five
        // bytes: patching one cannot change the DICT's length, so it cannot
        // change the length of the INDEX wrapping it.
        var topDictIndexLength = BuildIndex([topDict]).Length;

        var charsetOffset = header.Length + nameIndex.Length + topDictIndexLength
                            + stringIndex.Length + globalSubrIndex.Length;
        var charStringsOffset = charsetOffset + charset.Length;
        var privateOffset = charStringsOffset + charStringsIndex.Length;

        PatchOffset(topDict, charsetSlot, charsetOffset);
        PatchOffset(topDict, charStringsSlot, charStringsOffset);
        PatchOffset(topDict, privateSlot, privateOffset);

        // Built AFTER the patching, and this is the whole reason the order
        // matters: BuildIndex copies the bytes it is given, so an INDEX made
        // before the patch carries the unpatched DICT. The font then names a
        // CharStrings offset of zero, and DirectWrite rejects it with nothing
        // more specific than "Invalid file format".
        var topDictIndex = BuildIndex([topDict]);

        using var cff = new MemoryStream();
        cff.Write(header);
        cff.Write(nameIndex);
        cff.Write(topDictIndex);
        cff.Write(stringIndex);
        cff.Write(globalSubrIndex);
        cff.Write(charset);
        cff.Write(charStringsIndex);
        cff.Write(privateDict);

        return cff.ToArray();
    }

    private static byte[] BuildTopDict(
        Info info,
        StringTable strings,
        int privateDictSize,
        out int charsetSlot,
        out int charStringsSlot,
        out int privateSlot)
    {
        var dict = new List<byte>(128);

        void AddString(int op, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                AddOperand(dict, strings.IdFor(value));
                dict.Add((byte)op);
            }
        }

        AddString(OpNotice, info.Notice);
        AddString(OpFullName, info.FullName);
        AddString(OpFamilyName, info.FamilyName);
        AddString(OpWeight, info.Weight);

        foreach (var value in info.FontBBox)
        {
            AddOperand(dict, (int)Math.Round(value));
        }

        dict.Add(OpFontBBox);

        if (info.IsFixedPitch)
        {
            AddOperand(dict, 1);
            dict.Add(12);
            dict.Add(OpIsFixedPitch);
        }

        // Non-finite is checked, not assumed: the angle arrives from a parsed
        // font, and writing "NaN" or "Infinity" through AddReal would produce
        // nibbles no parser can read, in a file this program signs its name to.
        // Dropping the operator leaves CFF's own default of 0.
        if (double.IsFinite(info.ItalicAngle) && info.ItalicAngle != 0)
        {
            // A real, so the fraction survives (IA-060). This rounded to a
            // whole degree while SfntTables writes the same angle into `post`
            // as 16.16 fixed point - so a font at -9.5 degrees reported -10
            // here and -9.5 there, two different answers about one font in one
            // file this program wrote.
            //
            // But only where there is a fraction to save. IA-060 reached for
            // AddReal unconditionally, so a plain -12 went out as the real
            // "-12" - correct, and it round-trips, but longer than the integer
            // operand and a less travelled path through other people's parsers
            // for the commonest case there is (IV-005).
            if (info.ItalicAngle == Math.Truncate(info.ItalicAngle)
                && info.ItalicAngle is >= int.MinValue and <= int.MaxValue)
            {
                AddOperand(dict, (int)info.ItalicAngle);
            }
            else
            {
                AddReal(dict, info.ItalicAngle);
            }

            dict.Add(12);
            dict.Add(OpItalicAngle);
        }

        AddOperand(dict, (int)Math.Round(info.UnderlinePosition));
        dict.Add(12);
        dict.Add(OpUnderlinePosition);

        AddOperand(dict, (int)Math.Round(info.UnderlineThickness));
        dict.Add(12);
        dict.Add(OpUnderlineThickness);

        // A FontMatrix is only needed when the em is not 1000 units, which is
        // CFF's default.
        if (info.UnitsPerEm != 1000)
        {
            AddReal(dict, 1.0 / info.UnitsPerEm);
            AddOperand(dict, 0);
            AddOperand(dict, 0);
            AddReal(dict, 1.0 / info.UnitsPerEm);
            AddOperand(dict, 0);
            AddOperand(dict, 0);
            dict.Add(12);
            dict.Add(OpFontMatrix);
        }

        charsetSlot = ReserveOffset(dict, OpCharset);
        charStringsSlot = ReserveOffset(dict, OpCharStrings);

        // Private takes two operands - size then offset - and only the offset
        // needs patching.
        AddOperand(dict, privateDictSize);
        privateSlot = ReserveOffset(dict, OpPrivate);

        return dict.ToArray();
    }

    /// <summary>
    /// Writes a five-byte integer operand and the operator, and returns where
    /// the operand's bytes start so the value can be filled in later.
    /// </summary>
    private static int ReserveOffset(List<byte> dict, int op)
    {
        dict.Add(29);
        var slot = dict.Count;

        dict.AddRange([0, 0, 0, 0]);
        dict.Add((byte)op);

        return slot;
    }

    private static void PatchOffset(byte[] dict, int slot, int value) =>
        BinaryPrimitives.WriteInt32BigEndian(dict.AsSpan(slot), value);

    private static byte[] BuildPrivateDict(Info info)
    {
        var dict = new List<byte>(64);

        if (info.BlueValues.Length > 0)
        {
            AddDelta(dict, info.BlueValues);
            dict.Add(OpBlueValues);
        }

        if (info.OtherBlues.Length > 0)
        {
            AddDelta(dict, info.OtherBlues);
            dict.Add(OpOtherBlues);
        }

        if (info.StdHw != 0)
        {
            AddOperand(dict, (int)Math.Round(info.StdHw));
            dict.Add(OpStdHw);
        }

        if (info.StdVw != 0)
        {
            AddOperand(dict, (int)Math.Round(info.StdVw));
            dict.Add(OpStdVw);
        }

        // Both zero, so every glyph's Type 2 charstring states its own width
        // as a plain leading number. See Type2Writer.
        AddOperand(dict, 0);
        dict.Add(OpDefaultWidthX);
        AddOperand(dict, 0);
        dict.Add(OpNominalWidthX);

        return dict.ToArray();
    }

    /// <summary>
    /// A delta-encoded array, which is how CFF stores the alignment zones:
    /// the first value, then the difference to each one after it.
    /// </summary>
    private static void AddDelta(List<byte> dict, double[] values)
    {
        var previous = 0.0;

        foreach (var value in values)
        {
            AddOperand(dict, (int)Math.Round(value - previous));
            previous = value;
        }
    }

    private static void AddOperand(List<byte> dict, int value)
    {
        switch (value)
        {
            case >= -107 and <= 107:
                dict.Add((byte)(value + 139));
                break;

            case >= 108 and <= 1131:
                var positive = value - 108;
                dict.Add((byte)(247 + (positive >> 8)));
                dict.Add((byte)(positive & 0xFF));
                break;

            case >= -1131 and <= -108:
                var negative = -value - 108;
                dict.Add((byte)(251 + (negative >> 8)));
                dict.Add((byte)(negative & 0xFF));
                break;

            case >= short.MinValue and <= short.MaxValue:
                dict.Add(28);
                dict.Add((byte)(value >> 8));
                dict.Add((byte)value);
                break;

            default:
                dict.Add(29);
                dict.Add((byte)(value >> 24));
                dict.Add((byte)(value >> 16));
                dict.Add((byte)(value >> 8));
                dict.Add((byte)value);
                break;
        }
    }

    /// <summary>
    /// A real number, in CFF's nibble-coded decimal form (CFF specification
    /// Table 5).
    /// </summary>
    /// <remarks>
    /// The exponent sign is part of the exponent nibble, not a nibble of its
    /// own: 0xB is "E" and 0xC is "E-". This used to emit 0xB for the E and
    /// then 0xC for the minus that followed it, so any value needing a
    /// negative exponent - which is every FontMatrix entry for a font with
    /// unitsPerEm above 10,000, since 1/unitsPerEm formats as 1E-05 - was
    /// written with two exponent markers and no conforming parser could read it
    /// back. Hence the look-ahead.
    /// </remarks>
    private static void AddReal(List<byte> dict, double value)
    {
        var text = value.ToString("G8", System.Globalization.CultureInfo.InvariantCulture);
        var nibbles = new List<byte>(text.Length + 2);

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            switch (c)
            {
                case >= '0' and <= '9':
                    nibbles.Add((byte)(c - '0'));
                    break;
                case '.':
                    nibbles.Add(0xA);
                    break;
                case 'E' or 'e':
                    // The sign immediately after the E belongs to this nibble.
                    if (i + 1 < text.Length && text[i + 1] == '-')
                    {
                        nibbles.Add(0xC);               // E-
                        i++;
                    }
                    else
                    {
                        nibbles.Add(0xB);               // E

                        if (i + 1 < text.Length && text[i + 1] == '+')
                        {
                            i++;                        // CFF has no E+
                        }
                    }

                    break;
                case '-':
                    // Only reached for the mantissa's own sign now, which is
                    // 0xE and can only be the first nibble.
                    nibbles.Add(0xE);
                    break;
                case '+':
                    break;
                default:
                    break;
            }
        }

        nibbles.Add(0xF);                               // end marker

        if (nibbles.Count % 2 != 0)
        {
            nibbles.Add(0xF);
        }

        dict.Add(30);

        for (var i = 0; i < nibbles.Count; i += 2)
        {
            dict.Add((byte)((nibbles[i] << 4) | nibbles[i + 1]));
        }
    }

    /// <summary>
    /// A CFF INDEX: a count, an offset size, count+1 offsets, then the data.
    /// </summary>
    /// <summary>
    /// A name as a CFF string: printable ASCII only, with everything a
    /// PostScript name may not hold escaped rather than replaced.
    /// </summary>
    /// <remarks>
    /// A PostScript name cannot contain whitespace, a control character, or any
    /// of <c>( ) &lt; &gt; [ ] { } / %</c>, and a CFF string is conventionally
    /// ASCII. Each offending byte becomes <c>_xx_</c>, which keeps two
    /// different names different - the point of the exercise, since the string
    /// table dedupes on the ORIGINAL name and a collision would only appear
    /// after encoding, where nothing was looking (IA-124).
    /// </remarks>
    private static byte[] PostScriptName(string name)
    {
        var encoded = new StringBuilder(name.Length + 8);

        foreach (var c in name)
        {
            if (c is >= '!' and <= '~' && !"()<>[]{}/%_".Contains(c, StringComparison.Ordinal))
            {
                encoded.Append(c);
            }
            else
            {
                encoded.Append('_')
                    .Append(((int)c).ToString("x2", CultureInfo.InvariantCulture))
                    .Append('_');
            }
        }

        return Encoding.ASCII.GetBytes(encoded.ToString());
    }

    private static byte[] BuildIndex(IReadOnlyList<byte[]> items)
    {
        if (items.Count == 0)
        {
            // An empty INDEX is just a zero count, with no offSize byte.
            return [0, 0];
        }

        var total = items.Sum(item => item.Length);

        // The offset size is chosen from how big the data is, which is the one
        // place CFF lets you save bytes without a convergence problem.
        //
        // The parentheses are not optional. "total + 1 switch { ... }" parses
        // as "total + (1 switch { ... })", so offSize came out as the size of
        // the whole INDEX rather than 1 to 4 - and every offset was written in
        // that many bytes. A 105 KB CharStrings INDEX became a 95 MB one, and
        // the font was still structurally valid, so nothing else caught it.
        var offSize = (total + 1) switch
        {
            <= 0xFF => 1,
            <= 0xFFFF => 2,
            <= 0xFFFFFF => 3,
            _ => 4,
        };

        using var index = new MemoryStream();

        // A CFF INDEX counts its items in two bytes, so this is a hard format
        // ceiling rather than a policy. The cast used to be unchecked: past
        // 65,535 the count wrapped and the result was a structurally valid CFF
        // describing the wrong font, with no exception anywhere. Silence is the
        // worst of the available failures here, so it is refused instead.
        if (items.Count > ushort.MaxValue)
        {
            throw new InvalidDataException(
                $"this font has {items.Count} entries in one CFF INDEX, over the {ushort.MaxValue} "
                + "the format can express");
        }

        Span<byte> count = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(count, (ushort)items.Count);
        index.Write(count);
        index.WriteByte((byte)offSize);

        var offset = 1;
        WriteOffset(index, offset, offSize);

        foreach (var item in items)
        {
            offset += item.Length;
            WriteOffset(index, offset, offSize);
        }

        foreach (var item in items)
        {
            index.Write(item);
        }

        return index.ToArray();
    }

    private static void WriteOffset(Stream target, int value, int offSize)
    {
        for (var shift = (offSize - 1) * 8; shift >= 0; shift -= 8)
        {
            target.WriteByte((byte)(value >> shift));
        }
    }

    /// <summary>
    /// The charset, as format 0: one SID per glyph after .notdef, in glyph
    /// order.
    /// </summary>
    private static byte[] BuildCharset(ushort[] sids)
    {
        var charset = new byte[1 + (sids.Length * 2)];
        charset[0] = 0;

        for (var i = 0; i < sids.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(charset.AsSpan(1 + (i * 2)), sids[i]);
        }

        return charset;
    }

    /// <summary>
    /// Hands out string IDs for glyph names and the dictionary's text.
    /// </summary>
    /// <remarks>
    /// CFF has 391 built-in strings, and most of a Latin font's glyph names are
    /// among them, so a writer can save a few hundred bytes by looking each name
    /// up there first. This does not: every name becomes a new SID. Carrying
    /// that table would be 391 strings that have to be in exactly the right
    /// order to avoid mislabelling glyphs, to save a byte or so per glyph in a
    /// file that lives in a cache. A custom SID is as valid as a standard one.
    /// </remarks>
    private sealed class StringTable
    {
        private readonly Dictionary<string, ushort> _ids = new(StringComparer.Ordinal);

        internal List<string> Added { get; } = [];

        internal ushort IdFor(string? name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return 0;
            }

            if (_ids.TryGetValue(name, out var existing))
            {
                return existing;
            }

            // A SID is two bytes. Wrapping here would quietly alias this glyph
            // name onto a standard string and rename a glyph.
            var next = StandardStringCount + Added.Count;

            if (next > ushort.MaxValue)
            {
                throw new InvalidDataException(
                    $"this font needs more than {ushort.MaxValue} CFF string identifiers");
            }

            var id = (ushort)next;
            Added.Add(name);
            _ids[name] = id;

            return id;
        }
    }
}
