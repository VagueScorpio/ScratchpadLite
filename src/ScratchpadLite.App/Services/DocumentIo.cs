using System.IO;
using System.IO.Compression;
using System.Windows.Documents;
using ScratchpadLite.App.Bridge;
using ScratchpadLite.Core.Fonts;
using ScratchpadLite.Core.Formats;
using ScratchpadLite.Core.Model;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.App.Services;

/// <summary>
/// Opening and saving a document, following the flow in Section 4.4.
/// </summary>
/// <remarks>
/// The division of labour is what keeps the window responsive. Reading or
/// writing a file is work on a background thread and produces or consumes IR
/// only; building a FlowDocument from that IR, or walking one into IR, happens
/// on the UI thread because a FlowDocument belongs to the thread that owns the
/// window.
/// <para>
/// So the slow part - parsing a large .docx, zipping one up - never blocks
/// typing, and the part that must be on the UI thread is a tree copy with no
/// I/O in it.
/// </para>
/// </remarks>
internal static class DocumentIo
{
    /// <summary>What came back from reading a file.</summary>
    internal sealed record Opened(
        SpDocument Document,
        IReadOnlyList<string> Warnings,
        FileOps.Stamp? Stamp)
    {
        /// <summary>The fonts the file carried with it (Section 7.4).</summary>
        public IReadOnlyList<EmbeddedFont> EmbeddedFonts { get; init; } = [];
    }

    /// <summary>Why a file could not be opened, in words meant for a person.</summary>
    internal sealed class OpenException(string message, Exception? inner = null)
        : Exception(message, inner);

    /// <summary>
    /// Reads a file into IR, off the UI thread.
    /// </summary>
    internal static async Task<Opened> ReadAsync(
        string path,
        StyleSheet styles,
        long maxOpenBytes,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (FormatRegistry.IsLegacyWord(path))
        {
            throw new OpenException(FormatRegistry.LegacyWordMessage);
        }

        var extension = Path.GetExtension(path);

        // RTF is read on the UI thread, by WPF, straight onto a FlowDocument -
        // so it cannot go down this path at all (Section 7.2). The caller
        // handles it; this is here so a mistake is loud rather than silent.
        //
        // Asked as one question, because "no handler" used to mean either this
        // or "cannot be opened at all" and the two have different answers
        // (IA-062).
        var kind = FormatRegistry.Lookup(extension, out var handler);

        if (kind == FormatRegistry.HandlerKind.FlowDocument)
        {
            throw new InvalidOperationException(
                $"{extension} is read on the UI thread; use the flow-document path instead.");
        }

        if (handler is null)
        {
            throw new OpenException(
                $"Scratchpad Lite cannot open {extension} files. "
                + $"It opens {string.Join(", ", FormatRegistry.All.Where(f => f.CanRead).SelectMany(f => f.Extensions))}.");
        }

        // Any handler that takes a style sheet, not just DOCX. This used to
        // test for DocxFormat by name, so data/styles.json was honoured for
        // .docx and silently ignored for .odt and .md - the same document
        // saved in two formats came back looking different.
        if (handler is IStyledFormat styled)
        {
            styled.Styles = styles;
        }

        return await Task.Run(
            () =>
            {
                var stamp = FileOps.Stamp.Of(path);

                try
                {
                    // The user's own limit, never above the hard cap. This
                    // preference was shown in Preferences and saved to
                    // settings.json, and nothing read it: someone who set it to
                    // 5 MB to protect themselves was not protected.
                    Limits.CheckFileSize(
                        path,
                        Math.Clamp(maxOpenBytes, 1, Limits.MaxFileBytes));

                    using var stream = File.OpenRead(path);

                    // The archive guards of Section 7.5, applied once here
                    // rather than inside each reader. A reader declares
                    // IPackagedFormat and inherits them; it cannot forget to
                    // call them, which is what happened to DOCX - CheckZip had
                    // two call sites in the repository and neither was in it.
                    if (handler is IPackagedFormat)
                    {
                        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
                        {
                            Limits.CheckZip(archive);
                        }

                        stream.Position = 0;
                    }

                    var result = handler.Read(stream, path, ct);

                    // The boundary where a file becomes IR, and the one place
                    // every format passes through. Checked here so the WPF
                    // bridge, the .txt flattener and the lossy-save check all
                    // inherit the bound rather than each carrying its own:
                    // every one of those three was measured dying on a document
                    // that nests past it, uncatchably, taking the other tabs'
                    // unsaved work with it.
                    Limits.CheckDepth(result.Document.Blocks);

                    Log.Info(
                        $"opened {Path.GetFileName(path)} ({handler.Name}, "
                        + $"{result.Document.Blocks.Count} blocks, {result.Warnings.Count} warnings)");

                    return new Opened(result.Document, result.Warnings, stamp)
                    {
                        EmbeddedFonts = result.EmbeddedFonts,
                    };
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log.Error($"{Path.GetFileName(path)} could not be opened", ex);
                    throw Explain(path, handler.Name, ex);
                }
            },
            ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Writes IR to a file, off the UI thread, through the safe-save path.
    /// </summary>
    internal static async Task WriteAsync(
        SpDocument document,
        string path,
        StyleSheet styles,
        bool keepBak,
        WriteOptions? options,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrEmpty(path);

        var extension = Path.GetExtension(path);

        // Same distinction as the read path: .rtf is saved by WPF on the UI
        // thread, and reporting it here as a format that cannot be saved would
        // be untrue (IA-062).
        if (FormatRegistry.Lookup(extension, out var handler) == FormatRegistry.HandlerKind.FlowDocument)
        {
            throw new InvalidOperationException(
                $"{extension} is written on the UI thread; use the flow-document path instead.");
        }

        if (handler is null || !handler.CanWrite)
        {
            throw new FileOps.SaveException(
                $"Scratchpad Lite cannot save {extension} files.");
        }

        // Any handler that takes a style sheet, not just DOCX. This used to
        // test for DocxFormat by name, so data/styles.json was honoured for
        // .docx and silently ignored for .odt and .md - the same document
        // saved in two formats came back looking different.
        if (handler is IStyledFormat styled)
        {
            styled.Styles = styles;
        }

        await Task.Run(
            () =>
            {
                // The handler writes into the temporary file FileOps makes, so
                // the real file is only replaced once the whole thing is on
                // disk (Section 6.14).
                FileOps.AtomicWrite(
                    path,
                    stream => handler.Write(document, stream, path, ct, options),
                    keepBak);

                Log.Info($"saved {Path.GetFileName(path)} ({handler.Name})");
            },
            ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Builds a FlowDocument from IR. UI thread.
    /// </summary>
    internal static FlowDocument ToFlowDocument(
        SpDocument document, StyleSheet styles, Guid? documentId = null) =>
        FlowBuilder.Build(document, styles, documentId);

    /// <summary>
    /// Walks a FlowDocument into IR, keeping what the file carried that the
    /// FlowDocument cannot. UI thread.
    /// </summary>
    internal static SpDocument ToIr(FlowDocument flow, DocumentSession session, StyleSheet styles) =>
        FlowWalker.Walk(flow, styles, session.Meta, session.Page);

    private static OpenException Explain(string path, string format, Exception ex)
    {
        var name = Path.GetFileName(path);

        return ex switch
        {
            FileNotFoundException => new OpenException($"{name} is not there any more."),

            DirectoryNotFoundException => new OpenException(
                $"The folder for {name} is not there any more. "
                + "If it is on a network drive or a USB stick, check it is still connected."),

            UnauthorizedAccessException => new OpenException(
                $"Windows would not let this open {name}."),

            // Before the base, because it is one of them now and the more
            // specific arm has to come first. Says what is wrong with the
            // document rather than "could not be opened": a refusal the
            // reader can act on is the whole point of catching this instead of
            // dying on it.
            DocumentTooDeepException => new OpenException($"{name} could not be opened. {ex.Message}"),

            ContentRefusedException => new OpenException(ex.Message),

            IOException io when io.HResult == unchecked((int)0x80070020) => new OpenException(
                $"{name} is open in another program and cannot be read right now."),

            // A file that is not what its extension says, which is the common
            // case: a .docx that is really a .doc, or a truncated download.
            //
            // XmlException belongs here too. DtdProcessing.Prohibit is correct
            // and stays, but it means a document carrying even a harmless
            // <!DOCTYPE> throws - as does any malformed XML, which is the most
            // likely kind of damage there is. XmlException derives from
            // SystemException, so it used to fall through to the bare
            // "could not be opened" and this sentence, written for exactly that
            // case, never fired (IA-109).
            InvalidDataException or FileFormatException or System.Xml.XmlException => new OpenException(
                $"{name} is not a valid {format} file. It may be damaged, or it may be "
                + "a different format with the wrong name."),

            _ => new OpenException($"{name} could not be opened.", ex),
        };
    }
}
