namespace ScratchpadLite.Core.Platform;

public enum LogLevel { Debug, Info, Warn, Error }

/// <summary>
/// Rolling file log (Section 9): <c>data/logs/scratchpad-YYYYMMDD.log</c>,
/// 7 days kept, 1 MB per file. Info by default, Debug with <c>--debug</c>.
/// </summary>
/// <remarks>
/// Opened lazily on the first write so startup pays nothing for it
/// (Section 4.3 step 3). File names are logged, never file content.
/// </remarks>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private const int KeepDays = 7;

    /// <summary>
    /// How many log files to keep, whatever their age.
    /// </summary>
    /// <remarks>
    /// At <see cref="MaxBytes"/> each, thirty files is thirty megabytes - a
    /// generous ceiling for a diagnostic folder in a portable app, and a real
    /// one, which seven days on its own was not.
    /// </remarks>
    private const int MaxFiles = 30;

    private static readonly Lock Gate = new();
    private static bool _pruned;

    public static LogLevel MinLevel { get; set; } = LogLevel.Info;

    public static void Debug(string message) => Write(LogLevel.Debug, message, null);

    public static void Info(string message) => Write(LogLevel.Info, message, null);

    public static void Warn(string message) => Write(LogLevel.Warn, message, null);

    public static void Error(string message, Exception? ex = null) => Write(LogLevel.Error, message, ex);

    private static void Write(LogLevel level, string message, Exception? ex)
    {
        if (level < MinLevel || AppPaths.DataDir.Length == 0)
        {
            return;
        }

        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}"
                   + (ex is null ? "" : Environment.NewLine + ex);

        lock (Gate)
        {
            try
            {
                if (!_pruned)
                {
                    // Set BEFORE pruning, and whatever pruning does.
                    //
                    // It used to be set afterwards, so a Prune that threw -
                    // one old log file held open by another copy of the app, or
                    // read-only - left the flag false AND skipped the write
                    // below, because both are inside the same try. Every later
                    // call then retried the same failing prune and lost its own
                    // line too. One undeletable file switched off all logging,
                    // permanently, with nothing recorded to say so, and logging
                    // is what the crash handlers write to.
                    _pruned = true;

                    // On a background thread, because the FIRST log call is
                    // normally "window created" - before the first frame - and
                    // pruning is a directory enumeration, a GetLastWriteTime
                    // per entry, possible deletes and a roll, all of it on the
                    // startup path the speed rule keeps short (IA-225).
                    // Housekeeping over old files has no reason to be in front
                    // of the user, and Gate is taken again inside Prune so a
                    // concurrent write still serialises.
                    System.Threading.Tasks.Task.Run(Prune);
                }

                var path = CurrentFile();
                Roll(path);
                Append(path, line);
            }
            catch (Exception ioEx) when (ioEx is IOException or UnauthorizedAccessException)
            {
                // Logging must never take the app down.
            }
        }
    }

    /// <summary>
    /// Today's log file, for the crash message to point at (Section 9).
    /// </summary>
    /// <remarks>
    /// Section 6.13.1 asks the crash message to name the log. Telling someone
    /// a log exists without telling them where is the same as not telling
    /// them.
    /// </remarks>
    public static string FilePath => CurrentFile();

    private static string CurrentFile() =>
        Path.Combine(AppPaths.LogDir, $"scratchpad-{DateTime.Now:yyyyMMdd}.log");

    /// <summary>
    /// Appends one line, in a way a second running copy can do at the same
    /// time.
    /// </summary>
    /// <remarks>
    /// <c>Gate</c> is a lock inside one process, and the log file name is one
    /// per day shared by every copy. <c>File.AppendAllText</c> opens with
    /// <c>FileShare.Read</c>, so a second copy writing at the same moment got
    /// a sharing violation - which the caller's catch swallows, because
    /// logging must never take the app down. The line was simply lost, in
    /// silence. Five <c>--measure-startup</c> launches from build.ps1 are
    /// exactly that case, and Settings.Save already carries a comment about
    /// the same scenario.
    /// <para>
    /// FileShare.ReadWrite lets both copies hold the file. Each line is one
    /// write to a handle opened in append mode, which Windows serialises, so
    /// lines interleave rather than overwrite.
    /// </para>
    /// </remarks>
    private static void Append(string path, string line)
    {
        using var stream = new FileStream(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Append,
                Access = FileAccess.Write,
                Share = FileShare.ReadWrite,
            });

        var bytes = System.Text.Encoding.UTF8.GetBytes(line + Environment.NewLine);

        stream.Write(bytes, 0, bytes.Length);
    }

    /// <summary>
    /// Deletes all but the newest <paramref name="keep"/> log files.
    /// </summary>
    private static void TrimToNewest(int keep)
    {
        var files = new List<FileInfo>();

        foreach (var path in Directory.EnumerateFiles(AppPaths.LogDir, "scratchpad-*.log"))
        {
            try
            {
                files.Add(new FileInfo(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Cannot be measured, so it cannot be ranked; leave it.
            }
        }

        foreach (var file in files
                     .OrderByDescending(f => f.LastWriteTimeUtc)
                     .Skip(Math.Max(1, keep)))
        {
            // Per file, like the age pass: one that will not delete must not
            // stop the others. This IS the logger, so there is nowhere to
            // report it.
            try
            {
                file.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <remarks>
    /// The rolled name used to be <c>HHmmss</c> with <c>overwrite: true</c>, so
    /// two rolls inside the same second destroyed the earlier one's whole
    /// megabyte (IA-132). Milliseconds make a collision far less likely and
    /// the retry loop makes it harmless: if the name is taken, the next one is
    /// tried rather than the file being overwritten.
    /// </remarks>
    private static void Roll(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length <= MaxBytes)
        {
            return;
        }

        var stamp = DateTime.Now;

        for (var attempt = 0; attempt < 100; attempt++)
        {
            var rolled = Path.ChangeExtension(
                path,
                $".{stamp.AddMilliseconds(attempt):HHmmssfff}.log");

            if (File.Exists(rolled))
            {
                continue;
            }

            File.Move(path, rolled);

            return;
        }

        // A hundred taken names in one second is not a case worth a third
        // behaviour: the log stays where it is and the next write rolls it.
    }

    /// <remarks>
    /// Takes <c>Gate</c>, because this runs on a background thread now (see the
    /// call site, IA-225) and TrimToNewest deletes files a writer may be
    /// rolling onto. The lock is reentrant, so a caller that already holds it
    /// is unaffected.
    /// </remarks>
    private static void Prune()
    {
        if (!Directory.Exists(AppPaths.LogDir))
        {
            return;
        }

        lock (Gate)
        {
            PruneInsideGate();
        }
    }

    private static void PruneInsideGate()
    {

        var cutoff = DateTime.Now.AddDays(-KeepDays);

        // Bounded by count as well as by age. Seven days was the only limit,
        // and a chatty session rolls a new file every megabyte - so one busy
        // afternoon could leave dozens of them, all well inside the cutoff and
        // none of them pruned. A second copy spinning on the single-instance
        // pipe wrote a warning per iteration, which is how that stops being
        // hypothetical.
        TrimToNewest(MaxFiles);

        foreach (var file in Directory.EnumerateFiles(AppPaths.LogDir, "scratchpad-*.log"))
        {
            // Per file. One log that cannot be deleted - held open by another
            // copy of the app, or read-only - used to abandon the whole prune,
            // leaving every later file behind as well.
            try
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Nothing to do and nowhere to say it: this IS the logger.
            }
        }
    }
}
