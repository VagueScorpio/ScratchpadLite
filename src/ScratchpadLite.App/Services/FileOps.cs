using System.IO;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.App.Services;

/// <summary>
/// Safe saving (Section 6.14). The new content goes to a temporary file in
/// the same folder, is flushed to disk, and only then replaces the original
/// through a replace that keeps the old copy as a bak file when that setting
/// is on. An interrupted save therefore never leaves a half-written
/// document.
///
/// Read-only files, files on a disconnected network share and files another
/// program has locked each produce a plain sentence with a Details expander
/// (Section 9), not an exception dialog.
/// </summary>
/// <remarks>
/// The temporary file goes in the <em>same folder</em> as the target, not in
/// the system temp folder. That is the whole point: a move within one volume
/// is a directory operation the filesystem completes or does not, while a move
/// across volumes is a copy, and a copy can be interrupted half way - which is
/// the failure this is meant to prevent.
/// </remarks>
internal static class FileOps
{
    /// <summary>What a file looked like when it was opened (Section 6.14).</summary>
    /// <remarks>
    /// Kept so a save can notice that something else changed the file in the
    /// meantime and ask before overwriting someone else's work.
    /// </remarks>
    internal sealed record Stamp(DateTime WriteTimeUtc, long Length)
    {
        internal static Stamp? Of(string path)
        {
            try
            {
                var info = new FileInfo(path);

                return info.Exists ? new Stamp(info.LastWriteTimeUtc, info.Length) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>Why a save could not be done, in words meant for the user.</summary>
    internal sealed class SaveException(string message, Exception? inner = null)
        : Exception(message, inner);

    /// <summary>
    /// Writes a file so that an interruption cannot damage the old one.
    /// </summary>
    /// <remarks>
    /// The stream handed to <paramref name="writeContent"/> is opened
    /// <c>ReadWrite</c>, and that one word is the difference between Save As
    /// .docx working and not working at all.
    /// <para>
    /// A .docx is an OPC package, and the packaging layer reads back what it
    /// has written - it keeps the archive's central directory and the
    /// relationship parts in the stream rather than in memory. So
    /// <c>WordprocessingDocument.Create</c> tests <c>CanRead</c> on its first
    /// line and throws "The stream was not opened for reading", which this
    /// method turned into "&lt;name&gt;.docx could not be saved." with nothing
    /// a user could act on.
    /// </para>
    /// <para>
    /// It had been <c>FileAccess.Write</c> since Phase 4, so Save As .docx had
    /// failed in every release from v1.4 to v1.15 - the one format the Save As
    /// dropdown calls "Word Document". .odt, .md and .txt were unaffected,
    /// which is what hid it: a zip through System.IO.Compression and a
    /// StreamWriter write forwards and never read. .rtf never comes here at
    /// all.
    /// </para>
    /// <para>
    /// No test caught it because every DOCX test writes to a MemoryStream,
    /// which is readable, and this temporary file is the only stream the
    /// program itself ever hands a writer. Nor was it an audit finding: three
    /// inspection passes and a verification pass read the line and saw nothing
    /// wrong, because nothing is wrong with it until you know what the caller
    /// does with the stream. It took a user reporting it, on 2026-12-02.
    /// </para>
    /// <para>
    /// Read access costs nothing: the file was created by this process, a
    /// moment ago, in a folder it has just proved it can write to.
    /// </para>
    /// </remarks>
    /// <param name="path">The file to write.</param>
    /// <param name="writeContent">Writes the new content to the stream given.</param>
    /// <param name="keepBak">Keep the previous version as <c>.bak</c>.</param>
    internal static void AtomicWrite(string path, Action<Stream> writeContent, bool keepBak)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(writeContent);

        var folder = Path.GetDirectoryName(Path.GetFullPath(path));

        if (string.IsNullOrEmpty(folder))
        {
            throw new SaveException($"'{path}' is not a path this can save to.");
        }

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Explain(path, ex);
        }

        var temp = Path.Combine(folder, $"{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var stream = new FileStream(
                       temp,
                       new FileStreamOptions
                       {
                           Mode = FileMode.CreateNew,

                           // ReadWrite, not Write: the OPC packaging layer
                           // behind .docx reads back what it writes, and this
                           // is the only stream the program ever hands a
                           // format writer. See the remarks above before
                           // narrowing it. Not a permission left too wide.
                           Access = FileAccess.ReadWrite,
                           Share = FileShare.None,
                       }))
            {
                writeContent(stream);

                // Flush(true) asks the OS to put it on the disk rather than
                // leaving it in a write cache, which is what makes the replace
                // below safe across a power loss as well as a crash.
                stream.Flush(flushToDisk: true);
            }

            Swap(temp, path, keepBak);
        }
        catch (Exception ex)
        {
            TryDelete(temp);

            throw ex is SaveException ? ex : Explain(path, ex);
        }

        SweepAbandonedTemps(folder);
    }

    /// <summary>
    /// Removes temporary files an earlier run left in this folder.
    /// </summary>
    /// <remarks>
    /// The temp goes beside the target deliberately - the remarks above say
    /// why - and if the process dies between the flush and the swap it stays
    /// there. Nothing swept for them (IA-187), so every crash, kill or power
    /// loss during a save, an AutoSave every two minutes or a recovery write
    /// every fifteen seconds left a <c>MyLetter.docx.a1b2c3....tmp</c> beside
    /// the user's documents - junk they cannot identify and will not dare
    /// delete. <c>Recovery.TidyEmptyAbandonedFolders</c> exists because this
    /// was thought through for <c>data/recovery</c>; the same reasoning was
    /// never applied here.
    /// <para>
    /// Run after a successful save rather than at startup, because the startup
    /// path may not touch the filesystem (Section 2.1), and a save is already
    /// doing I/O in this very folder. Only names this program's own pattern
    /// produces are considered, and only those at least a day old, so a temp
    /// belonging to another copy of the app saving right now is left alone.
    /// </para>
    /// </remarks>
    private static void SweepAbandonedTemps(string folder)
    {
        try
        {
            var cutoff = DateTime.UtcNow - TimeSpan.FromDays(1);

            foreach (var candidate in Directory.EnumerateFiles(folder, "*.tmp"))
            {
                if (!TempName.IsMatch(Path.GetFileName(candidate)))
                {
                    continue;
                }

                if (File.GetLastWriteTimeUtc(candidate) > cutoff)
                {
                    continue;
                }

                TryDelete(candidate);
                Log.Info($"removed an abandoned save temp: {Path.GetFileName(candidate)}");
            }
        }
        catch (Exception ex) when (ex is IOException
                                      or UnauthorizedAccessException
                                      or DirectoryNotFoundException)
        {
            // Housekeeping. A folder that cannot be listed is not a failed
            // save, and the save has already happened by now.
        }
    }

    /// <summary>
    /// The shape <see cref="AtomicWrite"/> gives its temporary files: the
    /// target's own name, a dot, a GUID in 32 hex digits, and <c>.tmp</c>.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex TempName =
        new(
            @"\.[0-9a-f]{32}\.tmp$",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant
            | System.Text.RegularExpressions.RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(1));

    private static void Swap(string temp, string path, bool keepBak)
    {
        // There is a window between this test and the move in which another
        // process could create the file, and the move then throws rather than
        // overwriting it (IA-115). That is deliberate and is the conservative
        // answer: overwrite: true here would silently destroy a file that
        // appeared under us, and the caller turns the throw into "could not be
        // saved", which is the truth. Recorded because it reads like an
        // oversight and is not.
        if (!File.Exists(path))
        {
            File.Move(temp, path);
            return;
        }

        var bak = path + ".bak";

        // Captured before the attempt, because the verification below runs in a
        // branch where the temporary file is already gone.
        long expectedLength;
        DateTime expectedWriteUtc;

        try
        {
            var info = new FileInfo(temp);
            expectedLength = info.Length;
            expectedWriteUtc = info.LastWriteTimeUtc;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Explain(path, ex);
        }

        try
        {
            // File.Replace is one operation and takes the backup in the same
            // call, which is why it is preferred over delete-then-move: there
            // is no instant at which neither file exists.
            File.Replace(temp, path, keepBak ? bak : null, ignoreMetadataErrors: true);
        }
        catch (PlatformNotSupportedException)
        {
            // The Unix implementation's way of saying it. Kept for that, but it
            // is not what Windows raises - see the filter below.
            Fallback();
        }
        catch (IOException ex) when (File.Exists(temp) && CannotReplaceHere(ex))
        {
            // Replace needs a filesystem that supports it. A network share or
            // a FAT-formatted USB stick may not, and a portable app lives on
            // USB sticks, so the fallback matters.
            //
            // It mattered and it could not run: this used to sit behind
            // PlatformNotSupportedException alone, and on Windows File.Replace
            // maps every failure through Win32Marshal to IOException or
            // UnauthorizedAccessException. Probed against six scenarios on a
            // real exFAT volume and it never appeared once.
            //
            // Narrow on purpose. Only the codes that mean "this filesystem
            // cannot do that" fall through here, because the fallback is a
            // delete-then-move and is NOT atomic the way Replace is - using it
            // for a merely locked destination would risk the user's file to
            // work around something that is not wrong with the filesystem.
            Log.Warn(
                $"File.Replace is not supported for {Path.GetFileName(path)} "
                + $"(0x{ex.HResult:X8}); falling back to copy and move");

            Fallback();
        }
        catch (IOException ex) when (!File.Exists(temp))
        {
            // Replace failed and the temporary file is gone. That does NOT
            // prove the content landed: antivirus quarantine, a sync client, a
            // disk cleaner, or ReplaceFile failing after it had already
            // consumed the temp all arrive here too. This used to return
            // normally on that assumption, and a normal return is how the
            // caller decides the document is saved - it then clears the dirty
            // flag, stops the exit prompt asking, and DELETES the recovery
            // copy. Getting it wrong lost the edit silently while the status
            // bar said "Saved", so verify rather than infer.
            if (!Landed(path, expectedLength, expectedWriteUtc))
            {
                throw Explain(path, ex);
            }
        }

        void Fallback()
        {
            if (keepBak)
            {
                TryCopy(path, bak);
            }

            File.Move(temp, path, overwrite: true);
        }
    }

    /// <summary>
    /// Whether this failure means the filesystem cannot do a replace at all,
    /// rather than that something is temporarily in the way.
    /// </summary>
    /// <remarks>
    /// FAT32 and some SMB and WebDAV redirectors do not implement ReplaceFile
    /// and answer with ERROR_NOT_SUPPORTED or ERROR_INVALID_FUNCTION. A locked
    /// or read-only destination answers with something else and must NOT reach
    /// the fallback, because that path is not atomic.
    /// <para>
    /// Honest gap: no FAT32 volume could be mounted to confirm the fallback
    /// then succeeds. exFAT was tested and supports ReplaceFile fine, so it
    /// never takes this route.
    /// </para>
    /// </remarks>
    private static bool CannotReplaceHere(IOException ex) =>
        ex.HResult is unchecked((int)0x80070032)        // ERROR_NOT_SUPPORTED
            or unchecked((int)0x80070001);             // ERROR_INVALID_FUNCTION

    /// <summary>
    /// Whether the destination really holds what was just written.
    /// </summary>
    /// <remarks>
    /// Length alone is not enough - a replacement can be the same size as what
    /// it replaces - so the write time has to agree as well. A destination that
    /// was never touched keeps its old, earlier timestamp. Any failure to read
    /// the destination counts as "did not land": on this path the caller is
    /// about to throw the user's only other copy away, so an unanswerable
    /// question has to be answered no.
    /// </remarks>
    private static bool Landed(string path, long expectedLength, DateTime expectedWriteUtc)
    {
        try
        {
            var now = new FileInfo(path);

            return now.Exists
                && now.Length == expectedLength
                && now.LastWriteTimeUtc >= expectedWriteUtc;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether the file changed on disk since it was opened
    /// (Section 6.14).
    /// </summary>
    internal static bool ChangedOnDisk(string path, Stamp? opened)
    {
        if (opened is null)
        {
            return false;        // it did not exist when opened
        }

        var now = Stamp.Of(path);

        return now is not null && now != opened;
    }

    /// <summary>
    /// Turns a file exception into something worth showing a person
    /// (Section 9).
    /// </summary>
    internal static SaveException Explain(string path, Exception ex)
    {
        var name = Path.GetFileName(path);

        return ex switch
        {
            UnauthorizedAccessException when IsReadOnly(path) => new SaveException(
                $"{name} is marked read-only. Clear that in its Properties, or save under a new name.",
                ex),

            UnauthorizedAccessException => new SaveException(
                $"Windows would not let this save {name}. "
                + "It may be in a protected folder - try saving somewhere else.",
                ex),

            // Sharing violation and lock violation: another program has it.
            IOException io when io.HResult is HResultSharingViolation or HResultLockViolation =>
                new SaveException(
                    $"{name} is open in another program. Close it there, or Save As a new name.",
                    ex),

            IOException io when io.HResult == HResultDiskFull => new SaveException(
                $"There is not enough room on the disk to save {name}.",
                ex),

            DirectoryNotFoundException => new SaveException(
                $"The folder for {name} is not there any more. "
                + "If it is on a network drive or a USB stick, check it is still connected.",
                ex),

            // "may be" and the explanation, because it might not be the
            // user's path at all (IA-115). The temporary file this save writes
            // first adds 37 characters to the target's name, so a path that is
            // perfectly legal can fail here - and the message used to tell the
            // user to shorten a name that was never too long.
            PathTooLongException => new SaveException(
                $"The path to {name} is too long for Windows. Saving writes a temporary file "
                + "beside it first, whose name is longer again, so a path close to the limit "
                + "can fail here. Try a shorter name or a folder closer to the top.",
                ex),

            IOException => new SaveException($"{name} could not be saved: {ex.Message}", ex),

            _ => new SaveException($"{name} could not be saved.", ex),
        };
    }

    // The Win32 error codes, as HRESULTs, that matter for a clear message.
    private const int HResultSharingViolation = unchecked((int)0x80070020);
    private const int HResultLockViolation = unchecked((int)0x80070021);
    private const int HResultDiskFull = unchecked((int)0x80070070);

    private static bool IsReadOnly(string path)
    {
        try
        {
            return File.Exists(path) && new FileInfo(path).IsReadOnly;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryCopy(string from, string to)
    {
        try
        {
            File.Copy(from, to, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A backup that cannot be written must not stop the save itself.
            Log.Warn($"the .bak copy could not be written: {ex.Message}");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"a temporary save file was left behind: {path} ({ex.Message})");
        }
    }
}
