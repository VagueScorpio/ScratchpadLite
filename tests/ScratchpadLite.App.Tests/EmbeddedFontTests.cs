using System.IO;
using System.Windows.Documents;
using ScratchpadLite.App.Bridge;
using ScratchpadLite.App.Fonts;
using ScratchpadLite.Core.Fonts;
using ScratchpadLite.Core.Model;
using ScratchpadLite.Core.Platform;
using Xunit;

using IrParagraph = ScratchpadLite.Core.Model.Paragraph;
using WpfParagraph = System.Windows.Documents.Paragraph;

namespace ScratchpadLite.App.Tests;

/// <summary>
/// A font that came inside a document, loaded for that document alone
/// (Section 7.4).
/// </summary>
/// <remarks>
/// <para>The rule being tested is the one that is easy to get wrong and
/// quiet when it is: an embedded font belongs to the document it arrived in.
/// Two documents can carry different fonts under the same family name, and
/// a font the user never installed must not turn up in the picker or apply
/// itself to another tab.</para>
///
/// <para>A real font file is needed, because WPF will not register a family
/// it cannot read, so these borrow one of Windows' own. Nothing is copied
/// into the repository and nothing is redistributed: the bytes go to a temp
/// folder and are deleted.</para>
/// </remarks>
[Collection(nameof(AppHost))]
public class EmbeddedFontTests : IDisposable
{
    private static readonly string WindowsFont =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "arial.ttf");

    private readonly List<Guid> _documents = [];

    /// <summary>
    /// A family name no PC and no font folder can supply, for the tests that
    /// assert what happens <em>outside</em> the document that embedded it.
    /// </summary>
    /// <remarks>
    /// The two tests below used "Arial", and that made them depend on the
    /// order the suite happens to run in. Their assertion is that a family
    /// resolves to the bare name once you step outside the document carrying
    /// it - true only while nothing else in the process claims that name, and
    /// <c>FontRegistryTests.AFontFolderFontBecomesUsableAndResolvesToItsCachedCopy</c>
    /// claims exactly this one. It copies Windows' arial.ttf into the font
    /// folder as "sp-test-font.ttf", commented "named so it cannot collide
    /// with an installed font" - but renaming a file does not rename the
    /// family inside it. The font is still Arial, the folder scan indexes it
    /// under that name, and from then on <c>Resolve("Arial")</c> returns the
    /// folder copy for the rest of the process. Whichever class ran first
    /// decided whether these two passed.
    /// <para>
    /// The folder font cannot simply be cleaned up afterwards: the registry
    /// has no operation that forgets one. <c>CheckFolder</c> only registers,
    /// and <c>FolderFamilies</c> is never pruned, so a reload after deleting
    /// the file changes nothing - measured, over a hundred reloads.
    /// </para>
    /// <para>
    /// Changing the name here is not papering over that. A folder font
    /// outranking the system font of the same name is reasonable behaviour -
    /// arguably the point of having a font folder - so the wrong assumption
    /// was the test's. What these two are actually about is that an embedded
    /// font does not escape its document, and a name nobody else can claim
    /// tests that and nothing else.
    /// </para>
    /// <para>
    /// The tests that assert what happens <em>inside</em> the owning document
    /// still use "Arial" on purpose: an embedded font has to win there even
    /// when the name is one the PC also has, which is the harder case and the
    /// one worth keeping.
    /// </para>
    /// </remarks>
    private const string UnclaimableFamily = "Sp Test Embedded Only";

    private static bool Available() => File.Exists(WindowsFont);

    private IReadOnlyList<(EmbeddedFont Font, string Path)> Unpack(Guid document, string family)
    {
        AppPaths.Initialize();
        _documents.Add(document);

        var bytes = File.ReadAllBytes(WindowsFont);

        return FontEmbedding.Unpack([new EmbeddedFont(family, FontFace.Regular, bytes)], document);
    }

    [StaFact]
    public void AnEmbeddedFontResolvesForItsOwnDocument()
    {
        if (!Available())
        {
            return;
        }

        var document = Guid.NewGuid();

        var loaded = AppHost.Run(() => FontRegistry.UseEmbedded(document, Unpack(document, "Arial")));

        Assert.Equal(1, loaded);

        var family = AppHost.Run(() => FontRegistry.Resolve("Arial", document));

        // A family loaded from a file says so in its source: "./file.ttf#Arial"
        // relative to the folder it was unpacked into.
        Assert.Contains("#", family.Source, StringComparison.Ordinal);
        Assert.EndsWith("#Arial", family.Source, StringComparison.Ordinal);
    }

    [StaFact]
    public void AnotherDocumentDoesNotSeeIt()
    {
        if (!Available())
        {
            return;
        }

        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();

        AppHost.Run(() => FontRegistry.UseEmbedded(mine, Unpack(mine, UnclaimableFamily)));

        var owner = AppHost.Run(() => FontRegistry.Resolve(UnclaimableFamily, mine));
        var elsewhere = AppHost.Run(() => FontRegistry.Resolve(UnclaimableFamily, theirs));
        var nowhere = AppHost.Run(() => FontRegistry.Resolve(UnclaimableFamily));

        // "#" is the marker: a family loaded from a file says so in its
        // source, as "./file.ttf#Family". Asserting on that rather than on a
        // particular fallback name is what makes this independent of what is
        // installed on the PC and what some earlier test left in the font
        // folder - and Resolve falls back to the default family, not to the
        // name asked for, so there is no fixed string to compare against
        // anyway.
        Assert.Contains("#", owner.Source, StringComparison.Ordinal);
        Assert.DoesNotContain("#", elsewhere.Source, StringComparison.Ordinal);
        Assert.DoesNotContain("#", nowhere.Source, StringComparison.Ordinal);
    }

    [StaFact]
    public void ClosingTheDocumentStopsItResolving()
    {
        if (!Available())
        {
            return;
        }

        var document = Guid.NewGuid();

        AppHost.Run(() => FontRegistry.UseEmbedded(document, Unpack(document, UnclaimableFamily)));
        Assert.True(FontRegistry.HasEmbedded(document));

        // Resolving before the close is half the test: without it, "no longer
        // loaded from a file" would also pass had it never loaded at all.
        Assert.Contains(
            "#",
            AppHost.Run(() => FontRegistry.Resolve(UnclaimableFamily, document)).Source,
            StringComparison.Ordinal);

        FontRegistry.ForgetEmbedded(document);

        Assert.False(FontRegistry.HasEmbedded(document));
        Assert.DoesNotContain(
            "#",
            AppHost.Run(() => FontRegistry.Resolve(UnclaimableFamily, document)).Source,
            StringComparison.Ordinal);
    }

    [StaFact]
    public void AnEmbeddedFontIsNotOfferedInThePicker()
    {
        if (!Available())
        {
            return;
        }

        var document = Guid.NewGuid();

        AppHost.Run(() => FontRegistry.UseEmbedded(document, Unpack(document, "Sp Test Embedded")));

        // It is the document's font, not something the user installed. The
        // folder list is what the picker shows under "Font folder".
        Assert.DoesNotContain("Sp Test Embedded", AppHost.Run(FontRegistry.FolderFamilyNames));
    }

    [StaFact]
    public void TheDocumentIsBuiltWithTheFontItCarried()
    {
        if (!Available())
        {
            return;
        }

        var document = Guid.NewGuid();

        AppHost.Run(() => FontRegistry.UseEmbedded(document, Unpack(document, "Arial")));

        var ir = new SpDocument(
            [new IrParagraph { Inlines = [new TextRun("hello", new CharStyle { Family = "Arial" })] }],
            new Dictionary<string, string>(),
            new PageSetup(),
            new HashSet<string> { "Arial" });

        var source = AppHost.Run(() =>
        {
            var flow = FlowBuilder.Build(ir, StyleSheet.Default, document);

            return flow.Blocks.OfType<WpfParagraph>()
                .SelectMany(p => p.Inlines.OfType<Run>())
                .First()
                .FontFamily.Source;
        });

        // The whole point: the run uses the file that came in the document,
        // not the Arial that happens to be on this PC.
        Assert.EndsWith("#Arial", source, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);

        foreach (var document in _documents)
        {
            FontRegistry.ForgetEmbedded(document);

            try
            {
                // WPF holds the file open once the family is registered, so
                // this often cannot be deleted until the process ends - which
                // is exactly why the app tidies these at launch instead.
                Directory.Delete(FontEmbedding.FolderFor(document), recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
