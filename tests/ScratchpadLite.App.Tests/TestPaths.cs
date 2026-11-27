using System.Runtime.CompilerServices;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.App.Tests;

/// <summary>
/// Points the data and font folders at a disposable place before any test runs
/// (audit IA-055).
/// </summary>
/// <remarks>
/// The suite used to run against the real paths, so <c>dotnet test</c> edited
/// the developer's own settings, recent-files list, font cache and index, and
/// created files inside <c>fonts/</c> - the one folder Section 0 says must
/// never be written to. What it wrote happened to be harmless, which is not
/// the same as safe: the rule exists so nobody has to check.
/// <para>
/// A module initializer rather than a fixture, because it has to run before
/// the first test touches <see cref="AppPaths"/>, and several tests call
/// <c>AppPaths.Initialize()</c> themselves - which is why
/// <c>OverrideForTests</c> makes that call a no-op afterwards.
/// </para>
/// <para>
/// The folder is left behind deliberately. It lives under the system temp
/// directory, it is named so it is obvious where it came from, and deleting it
/// here would race the font cache's own background writes. Windows clears it.
/// </para>
/// </remarks>
internal static class TestPaths
{
    [ModuleInitializer]
    internal static void Redirect()
    {
        var root = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"scratchpad-lite-tests-{Environment.ProcessId}");

        AppPaths.OverrideForTests(
            System.IO.Path.Combine(root, "data"),
            System.IO.Path.Combine(root, "fonts"));

        PinCulture();
    }

    /// <summary>
    /// Runs the suite in one known culture (audit IA-054).
    /// </summary>
    /// <remarks>
    /// Several assertions compare formatted numbers, and some comparisons go
    /// through the current culture's casing rules. Those pass on a machine set
    /// to English and fail on one set to German or French, where the decimal
    /// separator is a comma, or Turkish, where "I" does not lower-case to "i" -
    /// so a contributor's first run of the suite failed for reasons that had
    /// nothing to do with their change.
    /// <para>
    /// This makes the suite deterministic. It does NOT make the program
    /// culture-correct, and deliberately does not pretend to: pinning here
    /// means the suite can no longer stumble over a production culture bug by
    /// accident, so culture behaviour has to be tested on purpose. There is a
    /// test that does exactly that, and <c>IrNormalizer.Describe</c> still has
    /// two places that fall into the current culture - audit IA-073, open.
    /// </para>
    /// </remarks>
    private static void PinCulture()
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;

        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = invariant;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = invariant;
        System.Threading.Thread.CurrentThread.CurrentCulture = invariant;
        System.Threading.Thread.CurrentThread.CurrentUICulture = invariant;
    }
}
