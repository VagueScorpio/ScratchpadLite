using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using ScratchpadLite.App.Services;
using ScratchpadLite.App.UI;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.App;

/// <summary>
/// The startup sequence (Section 4.3) and the crash handlers.
/// </summary>
/// <remarks>
/// Section 2.1 is the rule this file exists to protect: before the first frame
/// it does the single-instance check, paths, settings, the theme, and the window
/// with one empty tab. Nothing else. Fonts, recovery, spell check and the
/// timers all start after <c>ContentRendered</c>.
/// <para>
/// Adding work to <see cref="OnStartup"/> is how the startup budget gets lost,
/// so new work belongs in <see cref="OnFirstRender"/> unless it is on that
/// short list.
/// </para>
/// </remarks>
public partial class App : Application
{
    private CommandLineOptions _options = new([], false, false, null);
    private Settings _settings = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // ---- Before the first frame. Keep this list short. ----
        _options = CommandLineOptions.Parse(e.Args);

        // 0. Crash handlers, before anything that can crash.
        //
        //    These used to be installed at step 3, after the mutex claim and
        //    after AppPaths.Initialize - and Initialize is the single most
        //    likely thing here to throw, because it probes the program folder
        //    for writability and creates subfolders. A read-only folder, a
        //    disconnected USB stick or a path the user has no rights to
        //    produced a raw .NET crash with no log line and no message, which
        //    is precisely the case these handlers exist for.
        //
        //    Logging needs AppPaths for its folder, so a failure this early
        //    may have nowhere good to write - but the handler still runs, the
        //    user still gets told, and the process still ends tidily. That is
        //    strictly better than the alternative.
        Log.MinLevel = _options.Debug ? LogLevel.Debug : LogLevel.Info;

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        // 1. Single instance (Section 6.15). One mutex, which is all the
        //    startup path can afford: whether to act on the answer needs the
        //    settings, and the settings need the paths, so the claim happens
        //    here and the decision at step 4a.
        var isFirstCopy = SingleInstance.Claim();

        // 2. Paths, including the --fonts override for development and tests.
        if (_options.FontDirOverride is { } fontDir)
        {
            AppPaths.OverrideFontDir(fontDir);
        }

        AppPaths.Initialize();

        // 3. Crash handlers are at step 0 now. The log file opens lazily on its
        //    first write, so nothing here had to move with them.

        // 3a. Anything on the command line that was not understood. Said out
        //     loud here rather than dropped: an option given without its value
        //     used to be discarded in silence, so --font-licenses with no path
        //     opened an editor window and build.ps1 waited for a file that was
        //     never going to arrive (IA-063). A stray argument is only logged,
        //     because it should not stop the editor opening.
        if (_options.Problems.Count > 0)
        {
            foreach (var problem in _options.Problems)
            {
                Log.Warn($"command line: {problem}");
            }

            if (_options.IncompleteOption)
            {
                Log.Error("Nothing was done: an option was given without the value it needs.");
                Shutdown(2);

                return;
            }
        }

        // A build-script errand rather than a launch: read the fonts' licence
        // names, write the file and leave. No window, no theme, no settings
        // (Section 6.6.6).
        if (_options.FontLicensesOutput is { } licensesPath)
        {
            WriteFontLicensesAndExit(licensesPath);
            return;
        }

        // 4. Settings.
        _settings = Settings.Load(AppPaths.SettingsFile);

        // 4a. Hand the files to the running copy and leave (Section 6.15).
        //     --measure-startup is exempt: build.ps1 runs five launches in a
        //     row and the second one forwarding to the first would measure
        //     nothing at all.
        if (!isFirstCopy && _settings.SingleInstance && !_options.MeasureStartup)
        {
            if (SingleInstance.ForwardFiles(_options.Files))
            {
                Shutdown();

                return;
            }

            // The running copy could not be reached in three seconds - it may
            // be starting, or stuck. A window of our own is better than a
            // launch that appears to do nothing at all.
            Log.Warn("another copy is running but did not answer, so this one is showing its own window");
        }

        // 5. Theme. One merged dictionary, so this loads the theme in use and
        //    nothing else (Section 6.16).
        UI.Themes.ThemeManager.Apply(_settings.Theme);

        // 6. The window, with one empty tab or the files from the command line.
        var window = new MainWindow(_settings, _options);
        window.ContentRendered += OnFirstRender;
        MainWindow = window;
        window.Show();
    }

    /// <summary>
    /// Writes FONT_LICENSES.txt and shuts down, for build.ps1
    /// (Section 6.6.6).
    /// </summary>
    private void WriteFontLicensesAndExit(string outputPath)
    {
        try
        {
            ScratchpadLite.Core.Fonts.FontLicenses.Write(AppPaths.FontDir, outputPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The build script checks whether the file appeared, so a failure
            // here has to be visible in the log rather than silent.
            Log.Error($"FONT_LICENSES.txt could not be written to {outputPath}", ex);
        }

        Shutdown();
    }

    /// <summary>
    /// Everything that was deliberately kept out of startup (Section 4.3, steps
    /// 7 to 11). This runs once, after the window is on screen and the user can
    /// already type.
    /// </summary>
    private void OnFirstRender(object? sender, EventArgs e)
    {
        if (sender is Window window)
        {
            window.ContentRendered -= OnFirstRender;
        }

        // 7. Startup time: logged on every launch, shown in Help, About.
        StartupTimer.MarkFirstRender();

        if (_options.MeasureStartup)
        {
            // The hidden measurement flag (Section 2.1): print and leave, so
            // build.ps1 can take a median of five runs.
            //
            // This is a WinExe, so it has no console of its own. Attaching to
            // the console of the launching process gets the number on screen
            // for a human running it from a prompt, but writing to a console
            // that way bypasses the pipe, so a script cannot capture it.
            // That is why the measurement also goes to a file, which is what
            // build.ps1 actually reads.
            var line = $"startup_ms={StartupTimer.ElapsedMs:F0}";

            if (AttachConsole(AttachParentProcess))
            {
                Console.WriteLine(line);
                Console.Out.Flush();
            }

            try
            {
                File.WriteAllText(Path.Combine(AppPaths.DataDir, "startup-measure.txt"), line);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn("the startup measurement could not be written to a file");
            }

            Shutdown();
            return;
        }

        // Steps 8 to 11 are not here, and the comment that used to say they
        // were "kept out of startup" and then listed them as commented-out
        // placeholders was wrong twice over (IA-112). They are real, they are
        // built, and they live where the window can reach the editors they
        // act on:
        //
        //   8. Fonts            MainWindow.xaml.cs, on ContentRendered
        //   9. Recovery offer   MainWindow.Session.cs
        //  10. Spell check      MainWindow.Session.cs
        //  11. The timers       MainWindow.Session.cs
        //
        // MainWindow subscribes to ContentRendered in its own constructor,
        // which runs before this class subscribes - so the old log line
        // saying background preparation "would start here" was printed after
        // it had already started. A future session following that comment
        // would have added the font work a second time.
        //
        // What is left for this handler is step 7 above, which has to be here
        // because the measurement is the application's own, not the window's.
        Log.Debug("first frame complete");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Theme, zoom, page view and the window geometry all change in the
        // window, so the copy to save is the window's, not the one loaded at
        // startup.
        var toSave = MainWindow is UI.MainWindow window ? window.CurrentSettings : _settings;
        toSave.Save(AppPaths.SettingsFile);

        Log.Info("exit");
        base.OnExit(e);
    }

    // ---- Crash handlers (Section 9) ----
    // A crash must leave the recovery files in place, so the next launch can
    // offer the user their work back.

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("unhandled exception on the UI thread", e.Exception);

        SaveEverythingForRecovery();

        MessageBox.Show(
            "Scratchpad Lite ran into a problem and has to close. Your open documents were saved for "
            + $"recovery and will be offered the next time you start it.\n\nThe log is at {Log.FilePath}.",
            "Scratchpad Lite",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = false;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Error("unhandled exception", e.ExceptionObject as Exception);

        SaveEverythingForRecovery();
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error("unobserved task exception", e.Exception);
        e.SetObserved();

        // Not a crash: the task is dead, the window is fine, and the user's
        // work is not in danger. Writing recovery copies here would mean a
        // background hiccup walked every open document.
    }

    /// <summary>
    /// One last recovery write of every open document (Section 6.13.1).
    /// </summary>
    /// <remarks>
    /// The window may be on another thread, mid-layout, or already gone, and
    /// this is running while an exception is on its way up - so it marshals
    /// with a timeout and swallows everything. A recovery write that threw
    /// would replace the real exception in the log with its own and leave
    /// nobody any the wiser about what actually went wrong.
    /// </remarks>
    private void SaveEverythingForRecovery()
    {
        if (_recoveryWritten || MainWindow is not UI.MainWindow window)
        {
            return;
        }

        _recoveryWritten = true;

        try
        {
            if (window.Dispatcher.CheckAccess())
            {
                window.WriteRecoveryNow();
            }
            else
            {
                window.Dispatcher.Invoke(window.WriteRecoveryNow, TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"the crash recovery write did not finish ({ex.GetType().Name})");
        }
    }

    /// <summary>
    /// Set once: a crash often raises two of the three handlers, and walking
    /// every document twice while the process is dying is time it may not have.
    /// </summary>
    private bool _recoveryWritten;

    private const uint AttachParentProcess = 0xFFFFFFFF;

    // DllImport rather than LibraryImport: the source-generated version needs
    // AllowUnsafeBlocks, and one boolean P/Invoke is not a reason to turn
    // unsafe code on for the whole project.
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(uint processId);
}
