using System.IO;
using ScratchpadLite.App.Fonts;
using ScratchpadLite.Core.Platform;
using Xunit;

namespace ScratchpadLite.App.Tests;

/// <summary>
/// The "Recently used" and "Commonly used" lists. Made-up font names and a
/// made-up answer to "is it installed", so nothing here depends on the PC.
/// </summary>
[Collection(nameof(AppHost))]
public class FontUsageTests
{
    private static readonly Func<string, bool> Any = _ => true;

    /// <summary>
    /// Runs with no history and leaves none behind: the list is process-wide,
    /// so a test that fills it has to empty it (IA-196).
    /// </summary>
    internal static void WithEmptyUsage(Action test)
    {
        Clear();

        try
        {
            test();
        }
        finally
        {
            Clear();
        }
    }

    private static void Clear()
    {
        File.Delete(AppPaths.FontUsageFile);
        FontUsage.Unload();
    }

    private static void Note(string name, int times)
    {
        for (var i = 0; i < times; i++)
        {
            FontUsage.Note(name);
        }
    }

    [Fact]
    public void RecentKeepsTheLastEightNewestFirst() => WithEmptyUsage(() =>
    {
        foreach (var i in Enumerable.Range(1, 10))
        {
            FontUsage.Note($"Font {i}");
        }

        Assert.Equal(
            Enumerable.Range(3, 8).Reverse().Select(i => $"Font {i}"),
            FontUsage.Recent(Any));

        // Again moves it to the front rather than adding it twice.
        FontUsage.Note("font 5");
        Assert.Equal("font 5", FontUsage.Recent(Any)[0]);
        Assert.Single(FontUsage.Recent(Any), n => n.Equals("Font 5", StringComparison.OrdinalIgnoreCase));
    });

    [Fact]
    public void BothListsSurviveARestart() => WithEmptyUsage(() =>
    {
        Note("Often", 3);
        Enumerable.Range(1, 8).ToList().ForEach(i => FontUsage.Note($"Font {i}"));

        FontUsage.Unload();

        Assert.Equal("Font 8", FontUsage.Recent(Any)[0]);
        Assert.Equal("Often", FontUsage.Common(Any)[0]);
    });

    [Fact]
    public void CommonIsMostPickedFirstAndRepeatsNothingFromRecent() => WithEmptyUsage(() =>
    {
        Note("Twice", 2);
        Note("Five times", 5);
        Note("Once", 1);
        Enumerable.Range(1, 7).ToList().ForEach(i => FontUsage.Note($"Font {i}"));
        Note("Most of all", 9);

        var common = FontUsage.Common(Any);

        Assert.Equal(["Five times", "Twice"], common.Take(2));
        Assert.DoesNotContain("Once", common);
        Assert.Contains("Most of all", FontUsage.Recent(Any));
        Assert.DoesNotContain("Most of all", common);
        Assert.Equal(FontUsage.CommonLimit, common.Count);
    });

    [Fact]
    public void WithNoHistoryCommonIsTheEverydayFontsThisPcHas() => WithEmptyUsage(() =>
    {
        Assert.Empty(FontUsage.Recent(Any));
        Assert.Equal(["Arial", "Georgia"], FontUsage.Common(n => n is "Georgia" or "Arial"));
    });

    [Fact]
    public void AFontThatIsGoneIsNotOfferedAndDoesNotTakeAPlace() => WithEmptyUsage(() =>
    {
        Enumerable.Range(1, 9).ToList().ForEach(i => FontUsage.Note($"Font {i}"));

        var recent = FontUsage.Recent(n => n != "Font 9");

        Assert.DoesNotContain("Font 9", recent);
        Assert.Equal(8, recent.Count);
    });

    [Theory]
    [InlineData("not json at all", 0)]
    [InlineData("null", 0)]
    [InlineData("""[null, {}, {"name": " "}, {"name": "Good", "count": -4}, {"name": "good"}]""", 1)]
    public void ADamagedFileIsNotAReasonToFail(string contents, int expected) => WithEmptyUsage(() =>
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        File.WriteAllText(AppPaths.FontUsageFile, contents);

        Assert.Equal(expected, FontUsage.Recent(Any).Count);

        FontUsage.Note("Next");
        Assert.Equal("Next", FontUsage.Recent(Any)[0]);
    });
}