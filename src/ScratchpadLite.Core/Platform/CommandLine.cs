namespace ScratchpadLite.Core.Platform;

/// <summary>
/// The command line the app understands. Parsed before the first frame
/// (Section 4.3), so it stays allocation-light and does no I/O.
/// </summary>
/// <param name="Files">Files to open, in order. The first one becomes the active tab.</param>
/// <param name="MeasureStartup">
/// <c>--measure-startup</c>: render once, print the time to stdout and the log, exit
/// (Section 2.1). <c>build.ps1</c> runs this five times and reports the median.
/// </param>
/// <param name="Debug"><c>--debug</c>: log at Debug level.</param>
/// <param name="FontDirOverride"><c>--fonts &lt;path&gt;</c>, or null.</param>
public sealed record CommandLineOptions(
    IReadOnlyList<string> Files,
    bool MeasureStartup,
    bool Debug,
    string? FontDirOverride)
{
    /// <summary>
    /// <c>--font-licenses &lt;path&gt;</c>: write FONT_LICENSES.txt from the
    /// font folder and exit (Section 6.6.6).
    /// </summary>
    /// <remarks>
    /// An init property rather than another constructor parameter, so adding
    /// it does not change every call site that builds one of these.
    /// <para>
    /// It exists because the licences have to be read out of the fonts' own
    /// name tables, and build.ps1 is PowerShell - this is how the build script
    /// borrows the reader rather than growing a second one.
    /// </para>
    /// </remarks>
    public string? FontLicensesOutput { get; init; }

    /// <summary>
    /// Arguments that were not understood, in the words to put in front of
    /// someone. Empty for a command line that was entirely understood.
    /// </summary>
    /// <remarks>
    /// A flag whose value was missing used to fail its <c>when</c> guard, fall
    /// through to the default case, match <c>StartsWith("--")</c> and be
    /// dropped - no error, no log, no exit code. So <c>--font-licenses</c> with
    /// no path opened an editor window instead of writing the file and exiting,
    /// which in a build step looks like a hang rather than a mistake (IA-063).
    /// Unknown flags went the same way.
    /// <para>
    /// Collected rather than thrown, because this is parsed before the first
    /// frame and the right response differs: a batch flag should fail loudly,
    /// while a stray argument on a desktop shortcut should not stop the editor
    /// from opening. The list is only allocated when there is something in it.
    /// </para>
    /// </remarks>
    public IReadOnlyList<string> Problems { get; init; } = [];

    /// <summary>
    /// True when an option that needs a value was given without one, so the
    /// errand it asked for cannot be carried out at all. The caller's cue to
    /// fail rather than carry on into the editor.
    /// </summary>
    public bool IncompleteOption { get; init; }

    public static CommandLineOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var files = new List<string>();
        List<string>? problems = null;
        var incomplete = false;
        var measure = false;
        var debug = false;
        string? fontDir = null;
        string? licenses = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--measure-startup":
                    measure = true;
                    break;
                case "--debug":
                    debug = true;
                    break;
                case "--fonts" when i + 1 < args.Length:
                    fontDir = args[++i];
                    break;
                case "--font-licenses" when i + 1 < args.Length:
                    licenses = args[++i];
                    break;

                // The same two flags with nothing after them. Reached only when
                // the guards above fail, which is the case that used to vanish.
                case "--fonts":
                case "--font-licenses":
                    (problems ??= []).Add($"{args[i]} needs a path after it, and there was none.");
                    incomplete = true;
                    break;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal))
                    {
                        (problems ??= []).Add($"{args[i]} is not an option this program knows.");
                    }
                    else
                    {
                        files.Add(args[i]);
                    }

                    break;
            }
        }

        return new CommandLineOptions(files, measure, debug, fontDir)
        {
            FontLicensesOutput = licenses,
            Problems = problems ?? (IReadOnlyList<string>)[],
            IncompleteOption = incomplete,
        };
    }
}
