using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchpadLite.Core.Platform;

namespace ScratchpadLite.Core.Model;

/// <summary>One named paragraph style (Section 6.5).</summary>
public sealed record ParagraphStyle
{
    public string Name { get; init; } = "Normal";

    /// <summary>null means inherit, which for every style here means Normal's font.</summary>
    public string? Family { get; init; }

    public double SizePt { get; init; } = 11;
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public string? Color { get; init; }
    public string? Shading { get; init; }
    public double IndentLeftPt { get; init; }
    public double SpaceBeforePt { get; init; }
    public double SpaceAfterPt { get; init; }
    public double LineSpacing { get; init; } = 1.0;

    /// <summary>1 to 6 for Heading 1 to 6. Used for DOCX outline levels and Markdown.</summary>
    public int? OutlineLevel { get; init; }

    /// <summary>
    /// This style with every measurement forced into a range the layout engine
    /// will accept.
    /// </summary>
    /// <remarks>
    /// data/styles.json is a file the user is invited to edit, and the values
    /// in it reach WPF unchanged. WPF rejects a FontSize of zero, a negative
    /// one, or a non-finite one with an ArgumentException, and it throws the
    /// same for a LineHeight of zero or less. Thrown during window
    /// construction, that is not a bad document - it is an application that
    /// will not start, on this launch or any later one, with no message naming
    /// the file and no way to repair it from inside the app. One mistyped digit
    /// did it. Clamping belongs here, at the one point every style passes
    /// through, rather than at the fifty-odd places that consume one.
    /// </remarks>
    internal ParagraphStyle Checked() => this with
    {
        SizePt = Clamp(SizePt, StyleSheet.MinSizePt, StyleSheet.MaxSizePt, 11),
        LineSpacing = Clamp(LineSpacing, 0.1, 10, 1.0),
        IndentLeftPt = Finite(IndentLeftPt),
        SpaceBeforePt = Finite(SpaceBeforePt),
        SpaceAfterPt = Finite(SpaceAfterPt),
        OutlineLevel = OutlineLevel is { } level && level is >= 1 and <= 6 ? level : null,
    };

    /// <summary>
    /// NaN and the infinities are not "out of range" - they fail every
    /// comparison, so Math.Clamp would hand them straight back. They have to be
    /// tested for first and replaced with the built-in default.
    /// </summary>
    private static double Clamp(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    private static double Finite(double value) => double.IsFinite(value) ? value : 0;
}

/// <summary>
/// The paragraph style sheet (Section 6.5). Shipped inside the .exe as
/// <c>default-styles.json</c> and copied to <c>data/styles.json</c> on first
/// run, so a user can change the styles without a new build.
/// </summary>
/// <remarks>
/// Applying a style sets the paragraph properties and the base run formatting
/// for that paragraph. Direct formatting the user added on top of it stays, the
/// way it does in Word; Clear Formatting is what removes that and returns the
/// paragraph to its style.
/// </remarks>
public sealed class StyleSheet
{
    /// <summary>Every style name, in the order the style picker shows them.</summary>
    public static readonly string[] StyleNames =
    [
        "Normal", "Title", "Subtitle",
        "Heading 1", "Heading 2", "Heading 3", "Heading 4", "Heading 5", "Heading 6",
        "Quote", "Code",
    ];

    public const string NormalStyleName = "Normal";

    /// <summary>
    /// The range a point size has to be inside for the layout engine to accept
    /// it. Defined here, beside the model, because both the style sheet loader
    /// and the font-size command need the same answer and the audit found that
    /// one concept with two homes drifts.
    /// </summary>
    public const double MinSizePt = 1;

    /// <inheritdoc cref="MinSizePt"/>
    public const double MaxSizePt = 1638;

    private readonly Dictionary<string, ParagraphStyle> _styles;

    private StyleSheet(IEnumerable<ParagraphStyle> styles)
    {
        _styles = new Dictionary<string, ParagraphStyle>(StringComparer.OrdinalIgnoreCase);
        foreach (var style in styles)
        {
            // Checked(), not style: every path that builds a sheet arrives
            // here, including the user's hand-edited data/styles.json.
            _styles[style.Name] = style.Checked();
        }

        // Normal is the fallback for every unknown style name, so it has to
        // exist even if someone edited it out of styles.json.
        if (!_styles.ContainsKey(NormalStyleName))
        {
            _styles[NormalStyleName] = new ParagraphStyle { Name = NormalStyleName };
        }
    }

    /// <summary>The style sheet built into the .exe.</summary>
    /// <remarks>
    /// Lazy. As a field initializer it ran the moment anything touched this
    /// class, which on the startup path is <see cref="WriteDefaultIfMissing"/>
    /// - so every launch read the embedded resource and parsed its JSON even
    /// when <c>data/styles.json</c> was present and this sheet was never used,
    /// and the result was thrown away four lines later (IA-225). Section 2.1
    /// allows the single-instance check, paths, settings, theme and window
    /// before the first frame, and nothing else.
    /// </remarks>
    public static StyleSheet Default => Embedded.Value;

    private static readonly Lazy<StyleSheet> Embedded =
        new(LoadEmbedded, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// The styles in <see cref="StyleNames"/> order, then anything the user
    /// added to styles.json.
    /// </summary>
    public IReadOnlyList<ParagraphStyle> All =>
    [
        ..StyleNames.Where(_styles.ContainsKey).Select(name => _styles[name]),
        .._styles.Values.Where(s => !StyleNames.Contains(s.Name, StringComparer.OrdinalIgnoreCase)),
    ];

    /// <summary>
    /// A style by name, falling back to Normal. An unknown name is not an
    /// error: a DOCX can carry any style name at all (Section 7.2), and those
    /// become Normal with their formatting applied directly.
    /// </summary>
    public ParagraphStyle this[string? name] =>
        name is not null && _styles.TryGetValue(name, out var style)
            ? style
            : _styles[NormalStyleName];

    public bool Contains(string name) => _styles.ContainsKey(name);

    /// <summary>
    /// The font a style actually uses: its own, or Normal's where it has none.
    /// </summary>
    /// <remarks>
    /// Most styles in the sheet leave <see cref="ParagraphStyle.Family"/> null,
    /// meaning "whatever Normal uses" - so a user who changes Normal to
    /// Georgia changes the headings too, which is what they would expect.
    /// <para>
    /// Both sides of the bridge have to resolve it the same way. Leaving null
    /// to mean "don't set it and let WPF decide" is not the same thing: the
    /// builder then produced a paragraph inheriting WPF's own default font,
    /// and the walker read that back as the run's font, so a heading came out
    /// of a round trip with a font nobody had chosen.
    /// </para>
    /// </remarks>
    public string? FamilyFor(ParagraphStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);

        return style.Family ?? _styles[NormalStyleName].Family;
    }

    /// <summary>
    /// Loads <c>data/styles.json</c>, or falls back to the built-in sheet when
    /// the file is missing or damaged. A damaged file is never overwritten
    /// silently: the user may have been editing it.
    /// </summary>
    public static StyleSheet LoadOrDefault(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return Default;
            }

            using var stream = File.OpenRead(path);
            var dto = JsonSerializer.Deserialize(stream, StyleSheetJson.Default.StyleSheetFile);
            if (dto?.Styles is not { Count: > 0 })
            {
                Log.Warn("styles.json held no styles; using the built-in sheet");
                return Default;
            }

            return new StyleSheet(dto.Styles);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn($"styles.json could not be read; using the built-in sheet ({ex.GetType().Name})");
            return Default;
        }
    }

    /// <summary>
    /// Writes the built-in sheet to <paramref name="path"/> if nothing is there
    /// yet, so the user has something to edit. Never overwrites.
    /// </summary>
    public static void WriteDefaultIfMissing(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                return;
            }

            using var source = EmbeddedStream();

            if (source is null)
            {
                return;        // already logged; the built-in sheet still works
            }

            // Written beside the target and moved into place. A direct
            // File.Create then CopyTo is not atomic, and this method's contract
            // is "never overwrites" while LoadOrDefault deliberately never
            // repairs a damaged file - so a crash, a full disk or a removed USB
            // stick part-way through left a truncated styles.json that would
            // never parse and never be rewritten. The user got a Log.Warn they
            // never see and the built-in sheet for ever.
            var temp = $"{path}.{Guid.NewGuid():N}.tmp";

            try
            {
                using (var target = File.Create(temp))
                {
                    source.CopyTo(target);
                    target.Flush(flushToDisk: true);
                }

                File.Move(temp, path);
                Log.Info("wrote the default styles.json");
            }
            catch
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    // Nothing more to try; the outer handler reports the real
                    // failure and a stray .tmp is not worth a second one.
                }

                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"styles.json could not be written ({ex.GetType().Name})");
        }
    }

    private static StyleSheet LoadEmbedded()
    {
        try
        {
            using var stream = EmbeddedStream();

            if (stream is not null)
            {
                var dto = JsonSerializer.Deserialize(stream, StyleSheetJson.Default.StyleSheetFile);
                if (dto?.Styles is { Count: > 0 })
                {
                    return new StyleSheet(dto.Styles);
                }
            }
        }
        catch (JsonException ex)
        {
            // A broken embedded resource is a build problem, not a user problem,
            // so it must not take the app down at startup. That now holds for a
            // MISSING resource too, not only an unparseable one.
            Log.Error("the built-in style sheet could not be parsed", ex);
        }

        return new StyleSheet([new ParagraphStyle { Name = NormalStyleName }]);
    }

    /// <summary>
    /// The built-in sheet's bytes, or null when the resource is not in the
    /// assembly.
    /// </summary>
    /// <remarks>
    /// Null rather than a throw. This used to throw InvalidOperationException,
    /// and <see cref="LoadEmbedded"/> catches only JsonException - so a build
    /// or packaging change that broke the resource's LogicalName produced an
    /// .exe that died on launch inside a static initializer, which is a
    /// TypeInitializationException with the real cause nested inside it. The
    /// comment in LoadEmbedded says a broken embedded resource "must not take
    /// the app down at startup"; it guarded the parse and not the absence.
    /// The diagnostic is still worth having, so it is logged.
    /// </remarks>
    private static Stream? EmbeddedStream()
    {
        var stream = typeof(StyleSheet).Assembly
            .GetManifestResourceStream("ScratchpadLite.Core.default-styles.json");

        if (stream is null)
        {
            Log.Error(
                "default-styles.json is missing from the assembly. Check the EmbeddedResource in "
                + "ScratchpadLite.Core.csproj; its LogicalName must be "
                + "ScratchpadLite.Core.default-styles.json. Falling back to the built-in Normal style.");
        }

        return stream;
    }
}

/// <summary>The shape of default-styles.json and data/styles.json.</summary>
public sealed class StyleSheetFile
{
    public List<ParagraphStyle> Styles { get; init; } = [];
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(StyleSheetFile))]
public partial class StyleSheetJson : JsonSerializerContext;
