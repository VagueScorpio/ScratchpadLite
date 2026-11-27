using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace ScratchpadLite.Core.Formats.Odt;

/// <summary>
/// The XML parts of one .odt, each inflated and parsed once.
/// </summary>
/// <remarks>
/// <see cref="OdtReader"/> and <see cref="StyleTable"/> held byte-identical
/// private <c>Load</c> methods, and between them opened <c>styles.xml</c> three
/// times and <c>content.xml</c> twice for one document - so opening a large ODT
/// did roughly twice the XML work it needed to, at correspondingly higher peak
/// memory, directly against the project's speed-first rule (IA-106).
/// <para>
/// One instance lives for one read. It is not thread-safe and does not need to
/// be: a read happens on one thread.
/// </para>
/// </remarks>
internal sealed class OdtParts(ZipArchive zip)
{
    private readonly Dictionary<string, XDocument?> _loaded = new(StringComparer.Ordinal);

    /// <summary>The archive these parts come from.</summary>
    internal ZipArchive Zip { get; } = zip;

    /// <summary>
    /// The named part as XML, or null when the archive has no such entry.
    /// </summary>
    /// <remarks>
    /// DTD processing prohibited and no resolver: an opened file is untrusted
    /// (Section 7.5).
    /// </remarks>
    internal XDocument? Get(string path)
    {
        if (_loaded.TryGetValue(path, out var cached))
        {
            return cached;
        }

        var document = Load(path);
        _loaded[path] = document;

        return document;
    }

    private XDocument? Load(string path)
    {
        var entry = Zip.GetEntry(path);

        if (entry is null)
        {
            return null;
        }

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, Limits.SafeXml());

        return XDocument.Load(reader);
    }
}
