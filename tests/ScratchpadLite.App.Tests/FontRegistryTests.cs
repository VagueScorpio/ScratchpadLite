using System.Diagnostics;
using System.IO;
using ScratchpadLite.App.Fonts;
using ScratchpadLite.App.UI.Controls;
using ScratchpadLite.Core.Fonts;
using ScratchpadLite.Core.Platform;
using Xunit;
using Xunit.Abstractions;

namespace ScratchpadLite.App.Tests;

/// <summary>
/// The font system, through WPF (Section 6.6).
/// </summary>
/// <remarks>
/// These tests are what finally settle whether the decoders are right. Core's
/// tests check that a decoded font is internally consistent; here DirectWrite
/// reads it, which is the thing that has to work. A font that parses and does
/// not load is still a broken font.
/// </remarks>
[Collection(nameof(AppHost))]
public class FontRegistryTests
{
    private static readonly string WindowsFontDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");

    private static string? AnyWindowsFont() =>
        new[] { "arial.ttf", "segoeui.ttf", "times.ttf" }
            .Select(name => Path.Combine(WindowsFontDir, name))
            .FirstOrDefault(File.Exists);

    private static IReadOnlyList<string> DroppedWoff2()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Fonts");

        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.woff2") : [];
    }

    [Fact]
    public void WpfLoadsAFontDecodedFromWoff()
    {
        var source = AnyWindowsFont();
        Assert.NotNull(source);

        var original = File.ReadAllBytes(source!);
        var woff = ToWoff(original);

        using var input = new MemoryStream(woff);
        var decoded = WoffDecoder.ToSfnt(input);

        var (families, glyphs) = AppHost.Run(() => LoadThroughWpf(decoded, ".ttf"));
        var (originalFamilies, originalGlyphs) = AppHost.Run(() => LoadThroughWpf(original, ".ttf"));

        // Same font, repackaged and unpacked: WPF must see exactly what it saw
        // in the original.
        Assert.Equal(originalFamilies, families);
        Assert.Equal(originalGlyphs, glyphs);
        Assert.True(glyphs > 0);
    }

    [Fact]
    public void WpfLoadsEveryFontDecodedFromWoff2()
    {
        var fixtures = DroppedWoff2();
        if (fixtures.Count == 0)
        {
            // No .woff2 files in tests/Fixtures/Fonts. See the note in
            // Core's FontDecoderTests: this is deliberate so a clean clone
            // stays green, and the Phase 2 report says so.
            return;
        }

        foreach (var path in fixtures)
        {
            byte[] decoded;
            using (var input = File.OpenRead(path))
            {
                decoded = Woff2Decoder.ToSfnt(input);
            }

            var extension = FontInspector.Read(decoded).IsCff ? ".otf" : ".ttf";
            var (families, glyphs) = AppHost.Run(() => LoadThroughWpf(decoded, extension));

            Assert.True(
                families.Count > 0,
                $"{Path.GetFileName(path)} decoded but WPF found no families in it");

            Assert.True(
                glyphs > 0,
                $"{Path.GetFileName(path)} decoded but WPF found no glyphs in it");
        }
    }

    [Fact]
    public async Task AFontFolderFontBecomesUsableAndResolvesToItsCachedCopy()
    {
        var source = AnyWindowsFont();
        Assert.NotNull(source);

        AppPaths.Initialize();
        Directory.CreateDirectory(AppPaths.FontDir);

        // The file name is unique; the FAMILY is not, and the comment that
        // used to sit here said otherwise. It claimed this "cannot collide
        // with an installed font", but renaming a file does not rename the
        // font inside it: this is Windows' own arial.ttf, the folder scan
        // reads "Arial" out of its name table, and from here to the end of
        // the process Resolve("Arial") returns this copy instead of the one
        // on the PC.
        //
        // That is left standing, for two reasons. It is arguably right - a
        // font the user put in the font folder outranking the system font of
        // the same name is close to the point of having a font folder - and
        // it cannot be undone anyway: the registry has no operation that
        // forgets a folder family. CheckFolder only ever registers, and
        // FolderFamilies is never pruned, so deleting the file below and
        // reloading changes nothing. Measured over a hundred reloads.
        //
        // What it must not do is decide another test's result. It did:
        // EmbeddedFontTests.AnotherDocumentDoesNotSeeIt and
        // .ClosingTheDocumentStopsItResolving asserted that "Arial" resolves
        // to the system font outside the document that embedded it, so
        // whichever class xunit ran first won. They no longer name a family
        // anything else can claim; see the remark on UnclaimableFamily there.
        var dropped = Path.Combine(AppPaths.FontDir, "sp-test-font.ttf");
        File.Copy(source!, dropped, overwrite: true);

        try
        {
            var index = new FontIndex();
            FontPreparer.CheckFolder(AppPaths.FontDir, index, null, null, CancellationToken.None);

            var entry = index.Entries.FirstOrDefault(e => e.SourcePath == "sp-test-font.ttf");
            Assert.NotNull(entry);
            Assert.True(entry!.IsUsable, $"the dropped font was {entry.Status}: {entry.Message}");

            index.Save(AppPaths.FontIndexFile);

            // Now take the path the app takes: read the index back and register
            // the families from the stored names, opening no font file.
            var ready = FontRegistry.IndexReady;
            FontRegistry.StartBackgroundPreparation();

            await ready.WaitAsync(TimeSpan.FromSeconds(30));

            // The registry is static and another test may already have run the
            // first pass, in which case IndexReady was already complete and the
            // folder scan for this font is still in flight. Wait for the family
            // rather than assuming the order tests run in.
            var family = entry.Families[0];

            for (var waited = 0; waited < 100; waited++)
            {
                if (FontRegistry.FolderFamilyNames().Contains(family, StringComparer.OrdinalIgnoreCase))
                {
                    break;
                }

                FontRegistry.Reload();
                await Task.Delay(100);
            }

            Assert.Contains(family, FontRegistry.FolderFamilyNames(), StringComparer.OrdinalIgnoreCase);

            var resolved = AppHost.Run(() => FontRegistry.Resolve(family));

            // The telling assertions: a folder font resolves to a family built
            // from its cache file - named by content hash, not by the source
            // file's name - rather than to a bare name WPF would fail to find.
            Assert.Equal($"./{entry.CachedFile}#{family}", resolved.Source);
            Assert.Contains(entry.Sha1, resolved.Source, StringComparison.Ordinal);
            Assert.Equal(
                AppPaths.FontCacheDir.TrimEnd('\\', '/'),
                resolved.BaseUri!.LocalPath.TrimEnd('\\', '/'));

            // And it is genuinely loadable, which is the only test that counts.
            var glyphs = AppHost.Run(() => resolved.GetTypefaces()
                .Select(t => t.TryGetGlyphTypeface(out var gt) ? gt.GlyphCount : 0)
                .DefaultIfEmpty(0)
                .Max());

            Assert.True(glyphs > 0, "WPF could not read the cached copy of the dropped font");
        }
        finally
        {
            File.Delete(dropped);
        }
    }

    [Fact]
    public void AnUnknownFontResolvesToSomethingRatherThanNothing()
    {
        var resolved = AppHost.Run(() => FontRegistry.Resolve("No Such Font At All"));

        Assert.NotNull(resolved);
        Assert.False(string.IsNullOrEmpty(resolved.Source));
    }

    [Fact]
    public void AMissingFontWithASubstituteIsNotReportedAsMissing()
    {
        var missing = AppHost.Run(() =>
            FontRegistry.MissingFrom(["Helvetica", "Arial", "Some Designer Font"]));

        // Helvetica substitutes to Arial, so it is not something the user has
        // to do anything about. The designer font is.
        Assert.DoesNotContain("Helvetica", missing);
        Assert.DoesNotContain("Arial", missing);
        Assert.Contains("Some Designer Font", missing);
    }

    /// <summary>
    /// Loads raw sfnt bytes through WPF and reports what it found.
    /// </summary>
    /// <remarks>
    /// Written to a file because that is the only way WPF will read a font:
    /// <c>Fonts.GetFontFamilies</c> takes a URI, and there is no stream
    /// overload.
    /// </remarks>
    private static (IReadOnlyList<string> Families, int Glyphs) LoadThroughWpf(byte[] sfnt, string extension)
    {
        var path = Path.Combine(Path.GetTempPath(), $"sp-wpf-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, sfnt);

        try
        {
            var families = new List<string>();
            var glyphs = 0;

            foreach (var family in System.Windows.Media.Fonts.GetFontFamilies(new Uri(path)))
            {
                families.Add(FontRegistry.DisplayName(family));

                foreach (var typeface in family.GetTypefaces())
                {
                    if (typeface.TryGetGlyphTypeface(out var glyphTypeface))
                    {
                        glyphs = Math.Max(glyphs, glyphTypeface.GlyphCount);
                    }
                }
            }

            return (families, glyphs);
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // WPF keeps a font file open once it has read it, so the temp
                // file may outlive the test. Harmless.
            }
        }
    }


    private static byte[] ToWoff(byte[] sfnt)
    {
        // The same minimal WOFF packer Core's tests use. Duplicated rather than
        // shared because the two test projects target different frameworks.
        var (flavor, tables) = Sfnt.ReadTablesAt(sfnt, 0);
        var sorted = tables.OrderBy(t => t.Tag).ToList();

        var directorySize = 44 + (sorted.Count * 20);
        using var body = new MemoryStream();
        var records = new List<(uint Tag, uint Offset, uint Length, uint Original)>();

        foreach (var table in sorted)
        {
            var offset = (uint)(directorySize + body.Length);
            records.Add((table.Tag, offset, (uint)table.Data.Length, (uint)table.Data.Length));

            body.Write(table.Data);
            while (body.Length % 4 != 0)
            {
                body.WriteByte(0);
            }
        }

        var file = new byte[directorySize + body.Length];
        var span = file.AsSpan();

        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(span, 0x774F4646);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(span[4..], flavor);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(span[8..], (uint)file.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(span[12..], (ushort)sorted.Count);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(
            span[16..],
            (uint)(12 + (sorted.Count * 16) + sorted.Sum(t => (t.Data.Length + 3) & ~3)));

        for (var i = 0; i < records.Count; i++)
        {
            var record = span[(44 + (i * 20))..];
            var (tag, offset, length, original) = records[i];

            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(record, tag);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(record[4..], offset);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(record[8..], length);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(record[12..], original);
        }

        body.GetBuffer().AsSpan(0, (int)body.Length).CopyTo(span[directorySize..]);

        return file;
    }
}

/// <summary>
/// The font picker's dropdown (Section 6.7), including the timing the phase
/// gate asks for.
/// </summary>
[Collection(nameof(AppHost))]
public class FontPickerTests(ITestOutputHelper output)
{
    [Fact]
    public void TheDropdownOpensUnderThreeHundredMilliseconds()
    {
        // Section 6.7 sets 300 ms as the target and asks for the real number at
        // the Phase 2 gate. The assertion is looser than the target because a
        // test machine under load is not a measurement; the number printed
        // here is the one that gets reported.
        var elapsed = AppHost.Run(() =>
        {
            var picker = new FontPicker();

            var watch = Stopwatch.StartNew();
            picker.EnsureLoaded();
            watch.Stop();

            return watch.Elapsed.TotalMilliseconds;
        });

        output.WriteLine($"font picker first build: {elapsed:F0} ms (target 300 ms)");

        // 900 ms, not 2000. The target is 300, and a test named after it which
        // passes at 1999 ms would go on passing through a six-fold regression
        // (IA-116). Three times the target leaves room for a cold font cache
        // on a loaded machine; the measured value is printed above either way.
        Assert.True(elapsed < 900, $"the first build took {elapsed:F0} ms, which is far past the 300 ms target");
    }

    [Fact]
    public void TheUsageGroupsComeFirstAndTheNewestPickLeads()
    {
        FontUsageTests.WithEmptyUsage(() => AppHost.Run(() =>
        {
            var family = FontRegistry.AllFamilies[^1];
            var picker = new FontPicker();

            // Opened once before the pick: the rows used to be built on the
            // first open and never again, so a font picked afterwards did not
            // show up until the font folder changed.
            picker.Prepare();
            Assert.Equal("All fonts", picker.GroupNames()[^1]);
            Assert.DoesNotContain("Recently used", picker.GroupNames());

            FontUsage.Note(family);
            picker.Prepare();

            var expected = new[] { "Recently used", "Commonly used", "Font folder", "All fonts" };

            // A group with nothing in it has no header, so what is asserted is
            // the order of the ones that are there.
            Assert.Equal(expected.Where(picker.GroupNames().Contains), picker.GroupNames());
            Assert.Equal("Recently used", picker.GroupNames()[0]);
            Assert.Equal([family], picker.NamesIn("Recently used"));
            Assert.DoesNotContain(family, picker.NamesIn("Commonly used"));
            Assert.Contains(family, picker.NamesIn("All fonts"));

            return 0;
        }));
    }

    [Fact]
    public void FillingTheListNeverSwapsTheBoxsSource()
    {
        // Assigning ItemsSource while the dropdown was opening shut it again,
        // so in every release up to v1.17 the first click on the font list did
        // nothing visible. Seen in the built .exe rather than here: a popup
        // needs a window on a screen, so what this holds is the cause.
        FontUsageTests.WithEmptyUsage(() => AppHost.Run(() =>
        {
            var picker = new FontPicker();
            var source = picker.Box.ItemsSource;

            Assert.NotNull(source);

            picker.Prepare();
            FontUsage.Note(FontRegistry.AllFamilies[0]);
            picker.Prepare();
            picker.Refresh();

            Assert.Same(source, picker.Box.ItemsSource);

            return 0;
        }));
    }

    [Fact]
    public void BringingTheListUpToDateLeavesWhatWasTypedAlone()
    {
        FontUsageTests.WithEmptyUsage(() => AppHost.Run(() =>
        {
            var picker = new FontPicker();
            picker.Prepare();
            picker.Box.Text = "cour";

            FontUsage.Note(FontRegistry.AllFamilies[0]);
            picker.Prepare();

            Assert.Equal("cour", picker.Box.Text);

            return 0;
        }));
    }

    [Fact]
    public void ArrowingThroughTheListCountsOnlyTheFontSettledOn()
    {
        FontUsageTests.WithEmptyUsage(() => AppHost.Run(() =>
        {
            var picker = new FontPicker();
            var chosen = new List<string>();
            picker.FontChosen += (_, family) => chosen.Add(family);
            picker.Prepare();

            var rows = picker.Box.Items.OfType<FontPicker.FontEntry>()
                .DistinctBy(r => r.Name).Take(3).ToList();

            if (rows.Count < 3)
            {
                return 0;       // a machine with fewer than three fonts
            }

            foreach (var row in rows)
            {
                picker.Box.SelectedItem = row;
            }

            picker.Box.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.UIElement.LostFocusEvent));

            // Each one was applied on the way past, which is the live preview;
            // only the last was used.
            Assert.Equal(rows.Select(r => r.Name), chosen);
            Assert.Equal([rows[2].Name], FontUsage.Recent(_ => true));

            return 0;
        }));
    }
}