using System.Text;

namespace ScratchpadLite.Core.Formats;

/// <summary>
/// The table of formats, and the one place the Open/Save As dialog filters come
/// from (Section 7.1).
/// </summary>
/// <remarks>
/// Speed rule (Section 2.1): names and extensions live in a static table and no
/// handler is created until one is asked for, so building a dialog filter loads
/// no format package. Nothing here may touch a format library type, or .NET
/// loads that assembly at startup.
/// <para>
/// That is not a style preference, it is the difference between an Open dialog
/// that appears at once and one that stalls while the Open XML SDK is loaded
/// and JIT-compiled. The rule is enforced by a test which opens the dialog
/// filter and then checks the loaded assemblies.
/// </para>
/// <para>
/// A deliberate deviation from the blueprint, which names
/// <see cref="Lazy{T}"/>: the table holds a <see cref="Func{T}"/> instead, for
/// the reason set out on <c>Entry</c> below - a Lazy handed every caller the
/// same mutable handler. The deferral the blueprint asked for is what matters
/// and it is intact; this paragraph is here because this remark used to say
/// "created through Lazy" while the code three screens down said, at length,
/// that it must not be, and a reader had no way to know which was current
/// (<c>IV-007</c>).
/// </para>
/// </remarks>
public static class FormatRegistry
{
    /// <summary>A format identity, available without creating its handler.</summary>
    /// <param name="Name">Display name.</param>
    /// <param name="Extensions">Extensions including the dot.</param>
    /// <param name="CanRead">Whether the format can be opened.</param>
    /// <param name="CanWrite">Whether the format can be saved.</param>
    /// <param name="Capabilities">What survives a save, for the save warning.</param>
    public sealed record FormatInfo(
        string Name,
        IReadOnlyList<string> Extensions,
        bool CanRead,
        bool CanWrite,
        Capabilities Capabilities)
    {
        /// <summary>
        /// True for a format handled on the FlowDocument instead of the IR -
        /// which is RTF and only RTF (Section 7.1).
        /// </summary>
        /// <remarks>
        /// It is listed here so the dialog filters and the save warning know
        /// about it, but <see cref="For"/> returns no handler for it: WPF's
        /// RTF converter only speaks FlowDocument, so the handler lives in the
        /// App project and the open and save flow routes around the IR for it.
        /// </remarks>
        public bool HandledOnTheFlowDocument { get; init; }
    }

    /// <summary>
    /// The formats, with how to make each one's handler.
    /// </summary>
    /// <remarks>
    /// The factory is a lambda rather than a type reference so that nothing in
    /// this table mentions a format type at all - mentioning one would be
    /// enough for the runtime to load its assembly when the table is first
    /// touched, which happens when the Open dialog is built.
    /// </remarks>
    /// <remarks>
    /// A factory, not a Lazy (IA-114). A Lazy handed every caller the same
    /// object, and DocumentIo sets its Styles immediately before giving it to
    /// Task.Run - so an open in one tab and an AutoSave write in another
    /// wrote and read one process-wide field with no synchronisation. Benign
    /// only because every writer stored the same reference, which stops being
    /// true the moment there are per-document style sheets or a second
    /// window. The handlers hold nothing but that property, so one per call
    /// costs an allocation and removes the question.
    /// </remarks>
    private sealed record Entry(FormatInfo Info, Func<IFormatHandler>? Handler);

    private static readonly Entry[] Formats =
    [
        new(
            new FormatInfo(
                "Word Document",
                [".docx"],
                CanRead: true,
                CanWrite: true,
                Capabilities.CharFormat | Capabilities.Underline | Capabilities.Fonts
                | Capabilities.Colors | Capabilities.Headings | Capabilities.Lists
                | Capabilities.Tables | Capabilities.Images | Capabilities.Links
                | Capabilities.PageSetup),
            () => new Docx.DocxFormat()),

        new(
            new FormatInfo(
                "OpenDocument Text",
                [".odt"],
                CanRead: true,
                CanWrite: true,
                Capabilities.CharFormat | Capabilities.Underline | Capabilities.Fonts
                | Capabilities.Colors | Capabilities.Headings | Capabilities.Lists
                | Capabilities.Tables | Capabilities.Images | Capabilities.Links
                | Capabilities.PageSetup),
            () => new Odt.OdtFormat()),

        new(
            new FormatInfo(
                "Rich Text Format",
                [".rtf"],
                CanRead: true,
                CanWrite: true,
                Capabilities.CharFormat | Capabilities.Underline | Capabilities.Fonts
                | Capabilities.Colors | Capabilities.Lists | Capabilities.Tables
                | Capabilities.Images | Capabilities.Links)
            {
                HandledOnTheFlowDocument = true,
            },
            Handler: null),

        new(
            new FormatInfo(
                "Markdown",
                [".md", ".markdown"],
                CanRead: true,
                CanWrite: true,
                Capabilities.CharFormat | Capabilities.Headings | Capabilities.Lists
                | Capabilities.Tables | Capabilities.Images | Capabilities.Links),
            () => new Markdown.MarkdownFormat()),

        new(
            new FormatInfo(
                "Plain Text",
                [".txt"],
                CanRead: true,
                CanWrite: true,
                Capabilities.None),
            () => new TxtFormat()),
    ];

    /// <summary>Every registered format, in dialog order.</summary>
    public static IReadOnlyList<FormatInfo> All { get; } = Formats.Select(f => f.Info).ToList();

    /// <summary>What the registry knows about an extension.</summary>
    public enum HandlerKind
    {
        /// <summary>No format in the table claims this extension.</summary>
        Unsupported,

        /// <summary>A format claims it and a handler does the work.</summary>
        Handler,

        /// <summary>
        /// A format claims it and WPF's own converters do the work, on the
        /// FlowDocument, on the UI thread - which is RTF and only RTF.
        /// </summary>
        FlowDocument,
    }

    /// <summary>
    /// The handler for an extension, created on first use, and which of the
    /// three answers above this is.
    /// </summary>
    /// <remarks>
    /// <see cref="For"/> returns the same <c>null</c> for "this program cannot
    /// open that" and "that is handled somewhere else", and a caller who
    /// forgets the difference turns the second into the first - a message
    /// saying .rtf cannot be opened, which would be untrue (IA-062). This
    /// overload makes the distinction part of the answer rather than something
    /// to remember, and is what the open and save paths use.
    /// </remarks>
    public static HandlerKind Lookup(string extension, out IFormatHandler? handler)
    {
        handler = null;

        if (string.IsNullOrWhiteSpace(extension))
        {
            return HandlerKind.Unsupported;
        }

        var wanted = Normalize(extension);

        foreach (var format in Formats)
        {
            foreach (var candidate in format.Info.Extensions)
            {
                if (string.Equals(candidate, wanted, StringComparison.OrdinalIgnoreCase))
                {
                    if (format.Info.HandledOnTheFlowDocument)
                    {
                        return HandlerKind.FlowDocument;
                    }

                    handler = format.Handler?.Invoke();
                    return handler is null ? HandlerKind.Unsupported : HandlerKind.Handler;
                }
            }
        }

        return HandlerKind.Unsupported;
    }

    /// <summary>The handler for an extension, created on first use.</summary>
    /// <remarks>
    /// Prefer <see cref="Lookup"/> at a new call site: this returns
    /// <c>null</c> both for a format nothing can open and for one handled on
    /// the FlowDocument.
    /// </remarks>
    public static IFormatHandler? For(string extension)
    {
        Lookup(extension, out var handler);
        return handler;
    }

    /// <summary>The format for an extension, without creating its handler.</summary>
    public static FormatInfo? InfoFor(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return null;
        }

        var wanted = Normalize(extension);

        return All.FirstOrDefault(
            f => f.Extensions.Any(e => string.Equals(e, wanted, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Whether this is the old Word format, which is deliberately not
    /// supported (Section 7.2).
    /// </summary>
    public static bool IsLegacyWord(string path) =>
        Normalize(Path.GetExtension(path)) == ".doc";

    /// <summary>What to say about a .doc, which is refused rather than attempted.</summary>
    public const string LegacyWordMessage =
        "Old Word .doc files aren't supported. Open it in Word or LibreOffice and "
        + "save it as .docx, then open that.";

    /// <summary>
    /// The Open dialog filter. The first entry is "All supported files".
    /// Builds from the static table only, so no package loads.
    /// </summary>
    public static string OpenFilter()
    {
        var readable = All.Where(f => f.CanRead).ToList();

        var all = string.Join(
            ';',
            readable.SelectMany(f => f.Extensions).Select(e => "*" + e));

        var filter = new StringBuilder();
        filter.Append("All supported files|").Append(all);

        foreach (var format in readable)
        {
            filter.Append('|').Append(Describe(format));
        }

        filter.Append("|All files|*.*");

        return filter.ToString();
    }

    /// <summary>The Save As dialog filter, writable formats only.</summary>
    public static string SaveFilter() =>
        string.Join('|', All.Where(f => f.CanWrite).Select(Describe));

    /// <summary>
    /// Which format a Save As filter index means, so the chosen extension can
    /// be applied when the user did not type one.
    /// </summary>
    public static FormatInfo? SaveFormatAt(int oneBasedIndex)
    {
        var writable = All.Where(f => f.CanWrite).ToList();

        return oneBasedIndex >= 1 && oneBasedIndex <= writable.Count
            ? writable[oneBasedIndex - 1]
            : null;
    }

    /// <summary>
    /// What a save in this format would lose, as a list for the warning
    /// dialog (Section 7.1).
    /// </summary>
    public static IReadOnlyList<string> WhatWouldBeLost(Capabilities used, Capabilities supported)
    {
        var lost = used & ~supported;
        var names = new List<string>();

        if (lost.HasFlag(Capabilities.CharFormat))
        {
            names.Add("bold, italic and strikethrough");
        }

        if (lost.HasFlag(Capabilities.Underline))
        {
            names.Add("underline");
        }

        if (lost.HasFlag(Capabilities.Fonts))
        {
            names.Add("font names and sizes");
        }

        if (lost.HasFlag(Capabilities.Colors))
        {
            names.Add("colours and highlighting");
        }

        if (lost.HasFlag(Capabilities.Headings))
        {
            names.Add("heading styles");
        }

        if (lost.HasFlag(Capabilities.Lists))
        {
            names.Add("lists");
        }

        if (lost.HasFlag(Capabilities.Tables))
        {
            names.Add("tables");
        }

        if (lost.HasFlag(Capabilities.Images))
        {
            names.Add("images");
        }

        if (lost.HasFlag(Capabilities.Links))
        {
            names.Add("links");
        }

        if (lost.HasFlag(Capabilities.PageSetup))
        {
            names.Add("page setup");
        }

        return names;
    }

    private static string Describe(FormatInfo format) =>
        $"{format.Name} ({string.Join("; ", format.Extensions.Select(e => "*" + e))})"
        + $"|{string.Join(';', format.Extensions.Select(e => "*" + e))}";

    private static string Normalize(string extension)
    {
        var text = extension.Trim();

        return text.StartsWith('.') ? text.ToLowerInvariant() : "." + text.ToLowerInvariant();
    }
}
