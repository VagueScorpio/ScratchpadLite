namespace ScratchpadLite.Core.Formats;

/// <summary>
/// What an image's own bytes say it is.
/// </summary>
/// <remarks>
/// Both document readers took an image's type from the name or the declaration
/// inside the package, and an unknown extension defaulted to <c>image/png</c>
/// (IA-108). So arbitrary bytes labelled PNG reached a WPF/WIC decoder - which
/// is where image-parsing bugs live - and were written back out under the wrong
/// type on the next save, since the ODT writer picks the extension and the
/// manifest entry from it.
/// <para>
/// The asymmetry is what made it a defect rather than a decision: an embedded
/// <em>font</em> has been sniffed before being accepted since Phase 6
/// (<c>LooksLikeAFont</c> in both readers), and a picture out of the same hostile
/// archive was not.
/// </para>
/// <para>
/// Section 7.5: an opened document is hostile. The name inside it is the
/// attacker's, the bytes are too - but only the bytes have to agree with
/// themselves.
/// </para>
/// </remarks>
internal static class ImageBytes
{
    /// <summary>
    /// The MIME type these bytes are, or null if they are not an image this
    /// program will pass to a decoder.
    /// </summary>
    internal static string? MimeOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 12)
        {
            return null;
        }

        if (bytes[0] == 0x89
            && bytes[1] == 0x50
            && bytes[2] == 0x4E
            && bytes[3] == 0x47
            && bytes[4] == 0x0D
            && bytes[5] == 0x0A
            && bytes[6] == 0x1A
            && bytes[7] == 0x0A)
        {
            return "image/png";
        }

        // SOI plus the first marker. Every JPEG variant - JFIF, Exif, raw -
        // starts this way.
        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }

        if (bytes.StartsWith("BM"u8))
        {
            return "image/bmp";
        }

        // Byte order mark then the magic 42, little- and big-endian.
        if ((bytes[0] == 0x49 && bytes[1] == 0x49 && bytes[2] == 0x2A && bytes[3] == 0x00)
            || (bytes[0] == 0x4D && bytes[1] == 0x4D && bytes[2] == 0x00 && bytes[3] == 0x2A))
        {
            return "image/tiff";
        }

        // RIFF container with a WEBP chunk: the four size bytes in between are
        // not part of the signature.
        if (bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }
}
