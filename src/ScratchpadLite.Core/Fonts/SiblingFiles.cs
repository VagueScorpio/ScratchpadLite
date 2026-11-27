namespace ScratchpadLite.Core.Fonts;

/// <summary>
/// The files sitting beside a font - its <c>.pfm</c>, its <c>.afm</c>, its
/// <c>.pfb</c> - as two questions rather than one.
/// </summary>
/// <param name="Read">The file's bytes, or null when there is no such file.</param>
/// <param name="Exists">Whether there is such a file, without reading it.</param>
/// <remarks>
/// There used to be only <paramref name="Read"/>, and
/// <c>FontPreparer.OutlineBeside</c> called it four times per metrics file to
/// answer a yes-or-no question and threw the bytes away each time (IA-167). On
/// disk that was four full directory enumerations and up to four
/// <c>File.ReadAllBytes</c> calls - a <c>.pfb</c> can be tens of megabytes -
/// just to decide which <c>Skipped</c> message to print. A fonts/ folder with
/// 500 metrics files among 2,000 entries paid 2,000 enumerations of 2,000
/// entries each. Inside a zip it was four linear scans of every entry per
/// metrics member.
/// <para>
/// <c>Read</c> is unchanged, so <c>Type1.Type1Converter</c> still takes exactly
/// what it took before.
/// </para>
/// </remarks>
internal sealed record SiblingFiles(
    Func<string, byte[]?> Read,
    Func<string, bool> Exists)
{
    /// <summary>
    /// Nothing beside it - for a font extracted from a container, where the
    /// idea of a file next door does not apply.
    /// </summary>
    internal static SiblingFiles None { get; } = new(_ => null, _ => false);
}
