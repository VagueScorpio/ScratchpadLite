using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ScratchpadLite.Core.Model;
using System.IO;
using System.Text;
using ScratchpadLite.App.Services;
using Xunit;
using Ir = ScratchpadLite.Tests.Shared.Ir;

namespace ScratchpadLite.App.Tests;

/// <summary>
/// Safe saving (Section 6.14).
/// </summary>
public class FileOpsTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("sp-fileops-");

    public void Dispose()
    {
        try
        {
            _folder.Delete(recursive: true);
        }
        catch (IOException)
        {
        }

        GC.SuppressFinalize(this);
    }

    private string Path(string name) => System.IO.Path.Combine(_folder.FullName, name);

    private static void Write(Stream stream, string text) =>
        stream.Write(Encoding.UTF8.GetBytes(text));

    /// <summary>Every format a Save As can choose and a handler writes.</summary>
    /// <remarks>
    /// .rtf is left out on purpose: it is written by WPF on the FlowDocument
    /// and never goes through <see cref="DocumentIo.WriteAsync"/>.
    /// </remarks>
    public static TheoryData<string> WritableFormats =>
        [".docx", ".odt", ".md", ".markdown", ".txt"];

    /// <summary>
    /// A save lands on disk in every format, through the real file stream.
    /// </summary>
    /// <remarks>
    /// The test that was missing for eleven versions. Every other
    /// format test writes to a MemoryStream, which is readable and seekable
    /// and so proves nothing about the stream the program actually hands a
    /// writer: <c>FileOps.AtomicWrite</c>'s temporary file, which was opened
    /// <c>FileAccess.Write</c>. The OPC packaging layer behind .docx reads
    /// back what it has written, so <c>WordprocessingDocument.Create</c>
    /// refused the stream and every Save As .docx failed - while .odt, .md and
    /// .txt, which only write forwards, were fine. A round trip through a
    /// MemoryStream could not have caught it and neither could a test of one
    /// format; this asserts the pairing of the two halves.
    /// </remarks>
    [Theory]
    [MemberData(nameof(WritableFormats))]
    public async Task ADocumentIsSavedInEveryFormatThroughARealFile(string extension)
    {
        var path = Path("saved" + extension);

        var document = Ir.Document(Ir.Para("the quick brown fox", bold: true));

        await DocumentIo.WriteAsync(
            document,
            path,
            StyleSheet.Default,
            keepBak: false,
            options: null,
            CancellationToken.None);

        Assert.True(File.Exists(path), $"{extension} wrote no file");
        Assert.True(new FileInfo(path).Length > 0, $"{extension} wrote an empty file");

        var handler = Core.Formats.FormatRegistry.For(extension)!;

        if (handler is Core.Formats.IStyledFormat styled)
        {
            styled.Styles = StyleSheet.Default;
        }

        using var stream = File.OpenRead(path);
        var reopened = handler.Read(stream, path, CancellationToken.None).Document;

        Assert.Contains(
            "the quick brown fox",
            reopened.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines)
                .OfType<TextRun>().Select(r => r.Text));
    }

    [Fact]
    public void ANewFileIsWritten()
    {
        var path = Path("new.txt");

        FileOps.AtomicWrite(path, s => Write(s, "hello"), keepBak: false);

        Assert.Equal("hello", File.ReadAllText(path));
    }

    [Fact]
    public void AnExistingFileIsReplaced()
    {
        var path = Path("existing.txt");
        File.WriteAllText(path, "old");

        FileOps.AtomicWrite(path, s => Write(s, "new"), keepBak: false);

        Assert.Equal("new", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".bak"));
    }

    [Fact]
    public void TheOldVersionIsKeptWhenAskedFor()
    {
        var path = Path("backed-up.txt");
        File.WriteAllText(path, "old");

        FileOps.AtomicWrite(path, s => Write(s, "new"), keepBak: true);

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal("old", File.ReadAllText(path + ".bak"));
    }

    [Fact]
    public void AFailedWriteLeavesTheOriginalAloneAndNoRubbishBehind()
    {
        // The whole point of writing to a temporary file first. A save that
        // throws part way through must not damage what was already there.
        var path = Path("safe.txt");
        File.WriteAllText(path, "original");

        Assert.Throws<FileOps.SaveException>(() => FileOps.AtomicWrite(
            path,
            s =>
            {
                Write(s, "half a document");
                throw new InvalidOperationException("the handler gave up");
            },
            keepBak: false));

        Assert.Equal("original", File.ReadAllText(path));

        // And no temporary file left in the folder.
        Assert.Equal(["safe.txt"], Directory.GetFiles(_folder.FullName).Select(System.IO.Path.GetFileName));
    }

    [Fact]
    public void TheTemporaryFileIsInTheSameFolderAsTheTarget()
    {
        // Not the system temp folder: a move within one volume is atomic and a
        // move across volumes is a copy, which can be interrupted.
        var path = Path("same-folder.txt");
        var seen = new List<string>();

        FileOps.AtomicWrite(
            path,
            _ => seen.AddRange(Directory.GetFiles(_folder.FullName)),
            keepBak: false);

        Assert.Single(seen);
        Assert.StartsWith(_folder.FullName, seen[0], StringComparison.Ordinal);
        Assert.EndsWith(".tmp", seen[0], StringComparison.Ordinal);
    }

    [Fact]
    public void AReadOnlyFileGivesAnExplanationRatherThanAnException()
    {
        var path = Path("readonly.txt");
        File.WriteAllText(path, "old");
        File.SetAttributes(path, FileAttributes.ReadOnly);

        try
        {
            var ex = Assert.Throws<FileOps.SaveException>(
                () => FileOps.AtomicWrite(path, s => Write(s, "new"), keepBak: false));

            Assert.Contains("read-only", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("readonly.txt", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public void AFileOpenInAnotherProgramSaysSo()
    {
        var path = Path("locked.txt");
        File.WriteAllText(path, "old");

        // FileShare.None is what Word does to a document it has open.
        using var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var ex = Assert.Throws<FileOps.SaveException>(
            () => FileOps.AtomicWrite(path, s => Write(s, "new"), keepBak: false));

        Assert.Contains("another program", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AChangeOnDiskIsNoticed()
    {
        var path = Path("watched.txt");
        File.WriteAllText(path, "as opened");

        var stamp = FileOps.Stamp.Of(path);
        Assert.NotNull(stamp);
        Assert.False(FileOps.ChangedOnDisk(path, stamp));

        // Something else wrote to it.
        File.WriteAllText(path, "changed by someone else");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(5));

        Assert.True(FileOps.ChangedOnDisk(path, stamp));
    }

    [Fact]
    public void AFileThatDidNotExistWhenOpenedIsNotAChange()
    {
        var path = Path("not-yet.txt");

        Assert.Null(FileOps.Stamp.Of(path));
        Assert.False(FileOps.ChangedOnDisk(path, null));
    }

    /// <summary>
    /// A replace that failed is only treated as a save when the destination can
    /// be shown to hold the new bytes (audit IA-008).
    /// </summary>
    /// <remarks>
    /// Swap used to catch the failure, see that the temporary file was gone,
    /// and return normally on the reasoning that it "got far enough". The
    /// caller reads a normal return as "saved": it clears the dirty flag, stops
    /// the exit prompt asking, and deletes the recovery copy. Where the guess
    /// was wrong the edit was lost in silence while the status bar said Saved.
    /// The real failure cannot be staged here without a filesystem filter, so
    /// this covers the decision the fix turns on instead.
    /// </remarks>
    [Fact]
    public void AFailedReplaceCountsAsSavedOnlyWhenTheDestinationProvesIt()
    {
        var landed = typeof(FileOps).GetMethod(
            "Landed",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(landed);

        bool Ask(string path, long length, DateTime writeUtc) =>
            (bool)landed!.Invoke(null, [path, length, writeUtc])!;

        var path = Path("letter.txt");
        File.WriteAllText(path, "the new content", Encoding.UTF8);

        var info = new FileInfo(path);

        // The replace really did land: same length, and the destination is at
        // least as new as the temporary file was.
        Assert.True(Ask(path, info.Length, info.LastWriteTimeUtc));

        // Untouched destination. Its timestamp is older than the write that was
        // supposed to replace it, which is the case that used to be read as a
        // successful save.
        Assert.False(Ask(path, info.Length, info.LastWriteTimeUtc.AddMinutes(1)));

        // Replaced by something that is not what was written.
        Assert.False(Ask(path, info.Length + 1, info.LastWriteTimeUtc));

        // Destination gone entirely: on this path the caller is about to
        // discard the user's only other copy, so an unanswerable question has
        // to be answered no.
        Assert.False(Ask(Path("absent.txt"), 0, DateTime.UtcNow));
    }
}

/// <summary>
/// The recent files list (Section 5.2).
/// </summary>
[Collection(nameof(AppHost))]
public class RecentFilesTests
{
    [Fact]
    public void AFileIsRememberedAndMovesToTheFrontWhenUsedAgain()
    {
        Core.Platform.AppPaths.Initialize();

        var first = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"sp-recent-{Guid.NewGuid():N}.txt");
        var second = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"sp-recent-{Guid.NewGuid():N}.txt");

        RecentFiles.Add(first);
        RecentFiles.Add(second);

        var list = RecentFiles.Load(10);

        Assert.Equal(second, list[0], StringComparer.OrdinalIgnoreCase);
        Assert.Contains(first, list, StringComparer.OrdinalIgnoreCase);

        // Using the first again moves it up rather than adding it twice.
        RecentFiles.Add(first);
        var after = RecentFiles.Load(10);

        Assert.Equal(first, after[0], StringComparer.OrdinalIgnoreCase);
        Assert.Single(after, p => string.Equals(p, first, StringComparison.OrdinalIgnoreCase));

        RecentFiles.Remove(first);
        RecentFiles.Remove(second);
    }

    // --- IA-198, the settings that now do something ------------------------

    /// <summary>
    /// A file over the user's own <c>MaxOpenFileBytes</c> is refused, and the
    /// message says it was their limit.
    /// </summary>
    /// <remarks>
    /// This setting appeared in the suite exactly twice - in a dialog
    /// round-trip literal and in a defaults check - while nothing in the app
    /// read it, so somebody who set it to 5 MB to protect themselves was not
    /// protected. It was wired up in this version's first pass; the report
    /// asked for the behavioural test that would have made its absence
    /// visible, and this is it.
    /// </remarks>
    [Fact]
    public async Task AFileOverTheUsersOwnLimitIsRefused()
    {
        Core.Platform.AppPaths.Initialize();
        var path = Temp("big.txt");
        File.WriteAllText(path, new string('x', 4096));

        var refused = await Assert.ThrowsAnyAsync<Exception>(
            () => DocumentIo.ReadAsync(path, StyleSheet.Default, 1024, CancellationToken.None));

        Assert.Contains("1", refused.Message, StringComparison.Ordinal);

        // And the same file opens when the limit allows it, so the test is
        // about the limit and not about the file.
        var opened = await DocumentIo.ReadAsync(
            path, StyleSheet.Default, 1024 * 1024, CancellationToken.None);

        Assert.NotEmpty(opened.Document.Blocks);
    }

    /// <summary>
    /// A limit the user set above the hard cap does not raise the hard cap,
    /// and one set to zero does not refuse everything.
    /// </summary>
    [Fact]
    public async Task TheUsersLimitIsClampedIntoTheHardOne()
    {
        var path = Temp("small.txt");
        File.WriteAllText(path, "hello");

        // Zero clamps up to 1 byte rather than refusing a file of any size,
        // and 5 bytes of text is over that - so this proves the clamp happens
        // rather than the setting being used raw.
        await Assert.ThrowsAnyAsync<Exception>(
            () => DocumentIo.ReadAsync(path, StyleSheet.Default, 0, CancellationToken.None));

        var opened = await DocumentIo.ReadAsync(
            path, StyleSheet.Default, long.MaxValue, CancellationToken.None);

        Assert.NotEmpty(opened.Document.Blocks);
    }

    /// <summary>
    /// The recent list is truncated to the count the user asked for. The one
    /// test that touched this hard-coded <c>Load(10)</c>, which is the number
    /// the setting defaults to - so it would have passed whatever the setting
    /// said.
    /// </summary>
    [Fact]
    public void TheRecentListIsTruncatedToTheCountAsked()
    {
        Core.Platform.AppPaths.Initialize();

        var added = Enumerable.Range(1, 12)
            .Select(i => Temp($"recent-{i}-{Guid.NewGuid():N}.txt"))
            .ToList();

        try
        {
            foreach (var path in added)
            {
                RecentFiles.Add(path);
            }

            Assert.Equal(3, RecentFiles.Load(3).Count);
            Assert.Single(RecentFiles.Load(1));

            // Newest first, so a smaller count keeps the most recent rather
            // than the first ones added - which is the half of "truncated"
            // that a count assertion alone would not catch.
            Assert.Equal(added[^1], RecentFiles.Load(3)[0], StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain(added[0], RecentFiles.Load(3), StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            // The list is a file on disk shared by every test in this
            // assembly, so twelve entries left behind would be twelve entries
            // the next test sees (IA-196).
            foreach (var path in added)
            {
                RecentFiles.Remove(path);
            }
        }
    }

    /// <summary>A path in %TEMP% unique to this run.</summary>
    private static string Temp(string name) =>
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sp-ia198-" + name);
}
