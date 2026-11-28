using System.Globalization;
using System.Text;
using ScratchpadLite.Core.Fonts.Type1;
using Xunit;

namespace ScratchpadLite.Core.Tests;

/// <summary>
/// The ItalicAngle operand in the CFF Top DICT (audit IA-060, IV-005, IV-006).
/// </summary>
/// <remarks>
/// No test in the repository executed this branch. The only fonts the suite can
/// count on having are upright, so <c>ItalicAngle != 0</c> was never true while
/// the suite ran, and IA-060 changed the bytes this program writes into every
/// converted italic font with nothing watching. These read the operand back out
/// of the font rather than asking the writer what it wrote: round-tripping
/// through one's own encoder proves agreement with oneself and nothing else.
/// <para>
/// What a test cannot reach from here is whether DirectWrite, and Word, accept a
/// real operand where an integer is usual. That needs a person with an italic
/// Type 1 font, and it is the reason <c>IV-005</c> prefers the integer form for
/// whole degrees: the narrower the deviation from what every other font does,
/// the less there is for anyone to accept.
/// </para>
/// </remarks>
public class CffItalicAngleTests
{
    private static byte[] Font(double angle) =>
        CffWriter.Write(
            new CffWriter.Info { FontName = "Probe", ItalicAngle = angle },
            [new CffWriter.Glyph(".notdef", [14])]);

    /// <summary>
    /// A fractional angle survives as a real, which is what IA-060 was for: it
    /// used to round, while the same angle went into <c>post</c> as 16.16 fixed
    /// point, so one file said two different things about one font.
    /// </summary>
    [Theory]
    [InlineData(-9.5)]
    [InlineData(15.25)]
    [InlineData(-0.75)]
    public void AFractionalAngleIsWrittenAsARealAndReadsBackExactly(double angle)
    {
        var found = TopDict.ItalicAngle(Font(angle));

        Assert.NotNull(found);
        Assert.Equal(angle, found.Value.Value, 6);
        Assert.Equal("real", found.Value.Encoding);
    }

    /// <summary>
    /// And a whole angle - the common case by far - goes out as an integer
    /// operand, which is shorter and the path every parser has worn smooth.
    /// </summary>
    [Theory]
    [InlineData(-12.0)]
    [InlineData(-15.0)]
    [InlineData(10.0)]
    public void AWholeAngleIsWrittenAsAnIntegerAndReadsBackExactly(double angle)
    {
        var found = TopDict.ItalicAngle(Font(angle));

        Assert.NotNull(found);
        Assert.Equal(angle, found.Value.Value, 6);
        Assert.Equal("integer", found.Value.Encoding);
    }

    /// <summary>
    /// An upright font writes no operator at all, so CFF's own default of zero
    /// stands. This is the case the rest of the suite was testing by accident.
    /// </summary>
    [Fact]
    public void AnUprightFontWritesNoItalicAngleOperator()
    {
        Assert.Null(TopDict.ItalicAngle(Font(0)));
    }

    /// <summary>
    /// A font whose angle is not a number writes no operator either, rather
    /// than nibbles spelling "NaN" into a file this program signs its name to.
    /// </summary>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ANonFiniteAngleIsNotWrittenAtAll(double angle)
    {
        Assert.Null(TopDict.ItalicAngle(Font(angle)));
    }

    /// <summary>
    /// Walks a CFF Top DICT far enough to find operator <c>12 2</c> and decode
    /// the operand in front of it.
    /// </summary>
    /// <remarks>
    /// Deliberately a second implementation rather than a call into the writer's
    /// own helpers. It is here to disagree with them if they are wrong.
    /// </remarks>
    private static class TopDict
    {
        internal static (double Value, string Encoding)? ItalicAngle(byte[] font)
        {
            int at = font[2];                       // past the header
            at = SkipIndex(font, at);               // past the Name INDEX

            var (dataStart, dataEnd) = FirstEntry(font, at);

            var operands = new List<(double Value, string Encoding)>();
            var i = dataStart;

            while (i < dataEnd)
            {
                var b = font[i];

                if (b == 12)
                {
                    var second = font[i + 1];
                    i += 2;

                    if (second == 2)
                    {
                        return operands.Count > 0 ? operands[^1] : null;
                    }

                    operands.Clear();
                    continue;
                }

                if (b <= 21)
                {
                    i++;
                    operands.Clear();
                    continue;
                }

                switch (b)
                {
                    case 28:
                        operands.Add(((short)((font[i + 1] << 8) | font[i + 2]), "integer"));
                        i += 3;
                        break;

                    case 29:
                        operands.Add((
                            (font[i + 1] << 24) | (font[i + 2] << 16) | (font[i + 3] << 8) | font[i + 4],
                            "integer"));
                        i += 5;
                        break;

                    case 30:
                        operands.Add((Real(font, ref i), "real"));
                        break;

                    case >= 32 and <= 246:
                        operands.Add((b - 139, "integer"));
                        i++;
                        break;

                    case >= 247 and <= 250:
                        operands.Add((((b - 247) * 256) + font[i + 1] + 108, "integer"));
                        i += 2;
                        break;

                    case >= 251 and <= 254:
                        operands.Add((-((b - 251) * 256) - font[i + 1] - 108, "integer"));
                        i += 2;
                        break;

                    default:
                        i++;
                        break;
                }
            }

            return null;
        }

        /// <summary>CFF Table 5, nibble by nibble.</summary>
        private static double Real(byte[] font, ref int i)
        {
            var text = new StringBuilder();
            i++;

            var done = false;

            while (!done && i < font.Length)
            {
                foreach (var nibble in new[] { font[i] >> 4, font[i] & 0xF })
                {
                    if (nibble <= 9) { text.Append((char)('0' + nibble)); }
                    else if (nibble == 0xA) { text.Append('.'); }
                    else if (nibble == 0xB) { text.Append('E'); }
                    else if (nibble == 0xC) { text.Append("E-"); }
                    else if (nibble == 0xE) { text.Append('-'); }
                    else if (nibble == 0xF) { done = true; break; }
                }

                i++;
            }

            return double.Parse(text.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private static int SkipIndex(byte[] font, int at)
        {
            var count = (font[at] << 8) | font[at + 1];

            if (count == 0)
            {
                return at + 2;
            }

            var offSize = font[at + 2];
            var offsets = at + 3;
            var last = 0;

            for (var k = 0; k < offSize; k++)
            {
                last = (last << 8) | font[offsets + (count * offSize) + k];
            }

            return offsets + ((count + 1) * offSize) + last - 1;
        }

        private static (int Start, int End) FirstEntry(byte[] font, int at)
        {
            var count = (font[at] << 8) | font[at + 1];
            var offSize = font[at + 2];
            var offsets = at + 3;

            var first = 0;
            var second = 0;

            for (var k = 0; k < offSize; k++)
            {
                first = (first << 8) | font[offsets + k];
                second = (second << 8) | font[offsets + offSize + k];
            }

            var data = offsets + ((count + 1) * offSize) - 1;

            return (data + first, data + second);
        }
    }
}
