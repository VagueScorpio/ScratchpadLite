using ScratchpadLite.Core.Model;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.Core.Formats.Markdown;

/// <summary>
/// Markdown (Section 7.2). Read with Markdig, written by hand. Created only
/// by the lazy FormatRegistry, so Markdig is not loaded at startup
/// (Section 2.1).
/// </summary>
/// <remarks>
/// The only handler that writes more than one file: images go to a sidecar
/// folder beside the document, because Markdown has no way to carry them. That
/// means a save can leave files behind that a later save does not overwrite, so
/// the folder is cleared of the images this app wrote before the new ones go
/// in - and nothing else in it is touched, in case the user put something
/// there.
/// </remarks>
public sealed class MarkdownFormat : IFormatHandler, IStyledFormat
{
    public StyleSheet Styles { get; set; } = StyleSheet.Default;

    public string Name => "Markdown";

    public IReadOnlyList<string> Extensions => [".md", ".markdown"];

    public bool CanRead => true;

    public bool CanWrite => true;

    /// <summary>
    /// What survives: bold, italic, strikethrough, headings, lists, tables,
    /// images and links. Not fonts, sizes, colours, underline, super- and
    /// subscript, or page setup (Section 7.3).
    /// </summary>
    public Capabilities Capabilities =>
        Capabilities.CharFormat | Capabilities.Headings | Capabilities.Lists
        | Capabilities.Tables | Capabilities.Images | Capabilities.Links;

    public ReadResult Read(Stream input, string sourcePath, CancellationToken ct) =>
        MarkdownReader.Read(input, sourcePath, ct);

    public void Write(
        SpDocument doc,
        Stream output,
        string targetPath,
        CancellationToken ct,
        WriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(output);

        var (text, images) = MarkdownWriter.Write(doc, targetPath, Styles, ct);

        using (var writer = new StreamWriter(output, new System.Text.UTF8Encoding(false), leaveOpen: true))
        {
            writer.Write(text);
            writer.Flush();
        }

        WriteSidecarImages(images, targetPath);
    }

    /// <summary>
    /// Writes the images beside the document (Section 7.2).
    /// </summary>
    /// <remarks>
    /// Not written through FileOps: these are not the document, and a failure
    /// to write one must not fail the save of the text itself. The Markdown
    /// file is what the user asked to save; a missing picture is a warning.
    /// <para>
    /// <strong>Known ordering limitation.</strong> This runs while the Markdown
    /// text is still only in <c>&lt;name&gt;.md.&lt;guid&gt;.tmp</c>, so the
    /// pictures change before <c>FileOps.Swap</c> has decided whether the save
    /// happened at all. If the swap then fails - file locked, disk full,
    /// permissions - the user keeps their old .md beside the new pictures
    /// (IA-185). Putting this after the commit needs a post-commit step on
    /// <c>IFormatHandler</c>, and the handlers are singletons handed out by
    /// FormatRegistry, so carrying the sidecars between the two calls would
    /// mean mutable state shared across threads - which is IA-114, an open
    /// finding of its own. Left as a documented limitation rather than traded
    /// for a race.
    /// </para>
    /// </remarks>
    private static void WriteSidecarImages(
        IReadOnlyList<MarkdownWriter.Sidecar> images,
        string targetPath)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(targetPath)) ?? "";
        var imageFolder = Path.Combine(folder, MarkdownWriter.ImageFolderFor(targetPath));

        // No early return on an empty list. It used to return at once, so
        // deleting the last picture from a document left every old sidecar
        // sitting in the folder, still referenced by nothing (IA-185). The
        // folder is only created when there is something to put in it.
        if (images.Count == 0 && !Directory.Exists(imageFolder))
        {
            return;
        }

        try
        {
            if (images.Count > 0)
            {
                Directory.CreateDirectory(imageFolder);
            }

            var keep = images
                .Select(i => Path.GetFileName(i.RelativePath))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var old in Directory.EnumerateFiles(imageFolder))
            {
                var name = Path.GetFileName(old);

                if (!OwnSidecarName(name) || keep.Contains(name))
                {
                    continue;
                }

                try
                {
                    File.Delete(old);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Debug($"an old sidecar image could not be removed: {ex.Message}");
                }
            }

            foreach (var image in images)
            {
                var path = Path.Combine(folder, image.RelativePath.Replace('/', Path.DirectorySeparatorChar));

                File.WriteAllBytes(path, image.Data);
            }

            Log.Info($"wrote {images.Count} sidecar images to {imageFolder}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            Log.Warn($"the sidecar images could not be written: {ex.Message}");
        }
    }

    /// <summary>
    /// Whether this is a file name this app's own sidecar naming produces -
    /// <c>image1.png</c> and the like, and nothing else.
    /// </summary>
    /// <remarks>
    /// The cleanup used to enumerate <c>"image*.*"</c>, which deletes
    /// <c>image-of-the-dog.png</c> and <c>images-list.txt</c> as readily as
    /// this app's own files - flatly against the comment beside it, which
    /// promised that a README or a picture the user put there survives a save
    /// (IA-185). The app's own names come from MarkdownWriter: "image", a
    /// number, and an extension.
    /// </remarks>
    private static bool OwnSidecarName(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(
            name,
            @"^image\d+\.[A-Za-z0-9]+$",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));
}
