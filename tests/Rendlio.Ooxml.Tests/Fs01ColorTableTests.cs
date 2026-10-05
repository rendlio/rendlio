using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The three colour tables of FS-01 §6.7, pinned against the document that owns them rather than
/// against a second hand copy in this repo.
/// </summary>
/// <remarks>
/// <para>Same reasoning as <c>ParseWarningsTests.FsTable</c>: a transcription of a moving document
/// is exactly as trustworthy as the last time somebody re-read it, and an assertion that compares
/// one transcription to another stays green while both drift. So these tests read
/// <c>docs/FS/FS-01-parsing-model-styles.md</c> — the only normative copy — and compare the shipped
/// constants to it, index by index and name by name.</para>
/// <para>They live here rather than in <c>Rendlio.Model.Tests</c> because this project already
/// carries the repo-locating helper and the FS-parsing precedent, and because it multi-targets
/// <c>net8.0</c> as well, so the tables are checked on both halves of the shipped library.</para>
/// </remarks>
public sealed partial class Fs01ColorTableTests
{
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";
    private const string IndexedHeading = "#### 6.7.1 Indexed colours (legacy palette)";
    private const string ThemeHeading = "#### 6.7.2 Theme colours";

    /// <summary>Every <c>(index, RRGGBB)</c> cell of §6.7.1's four-column palette table.</summary>
    public static TheoryData<int, string> PaletteRows
    {
        get
        {
            var data = new TheoryData<int, string>();
            foreach ((int index, string rgb) in PaletteTable())
            {
                data.Add(index, rgb);
            }

            return data;
        }
    }

    /// <summary>Every <c>(name, sRGB)</c> cell of §6.7.2's three-column system-colour table.</summary>
    public static TheoryData<string, string> SystemColorRows
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach ((string name, string rgb) in SystemColorTable())
            {
                data.Add(name, rgb);
            }

            return data;
        }
    }

    [Fact]
    public void The_FS_document_still_holds_the_three_tables_these_tests_read()
    {
        // Read before anything is compared to it: a row parser that matched nothing would make
        // every theory below vacuous and all of them would pass.
        (int Index, string Rgb)[] palette = PaletteTable();
        (string Name, string Rgb)[] system = SystemColorTable();
        int[] themeIndices = ThemeIndexRow();

        palette.Length.ShouldBe(IndexedPalette.TableSize);
        palette.Select(static row => row.Index).ShouldBe(Enumerable.Range(0, IndexedPalette.TableSize));

        system.Length.ShouldBe(14);
        themeIndices.ShouldBe(Enumerable.Range(0, ResolvedTheme.SlotCount));
    }

    [Theory]
    [MemberData(nameof(PaletteRows))]
    public void Every_palette_index_the_FS_prints_is_the_shipped_default(int index, string rgb)
    {
        Rgba.TryParseRgb(rgb, out Rgba expected).ShouldBeTrue(rgb);

        IndexedPalette.Default.Table[index].ShouldBe(expected, FormattableString.Invariant($"index {index}"));
    }

    [Fact]
    public void The_two_system_indices_the_FS_states_in_prose_resolve_as_written()
    {
        // §6.7.1's last line, which is not in the table: "Index 64 = system foreground → FF000000
        // (as fill bgColor: opaque white FFFFFFFF); index 65 = system background → FFFFFFFF."
        string prose = Section(IndexedHeading);

        prose.ShouldContain("Index 64 = system foreground");
        prose.ShouldContain("index 65 = system background");

        Resolve(64, ColorContext.TextOrBorder).ShouldBe(Rgba.Black);
        Resolve(64, ColorContext.FillBackground).ShouldBe(Rgba.White);
        Resolve(65, ColorContext.TextOrBorder).ShouldBe(Rgba.White);
        Resolve(65, ColorContext.FillBackground).ShouldBe(Rgba.White);
    }

    [Fact]
    public void The_legacy_hand_off_is_the_fifty_six_entries_the_FS_names()
    {
        // "FS-01 passes the resolved 56-entry legacy palette (indices 0-55, including any
        // indexedColors override) to Compile(formatCode, culture, date1904, palette)".
        Section(IndexedHeading).ShouldContain("56-entry legacy palette");

        IndexedPalette.Default.Legacy.Count.ShouldBe(56);
        IndexedPalette.Default.Legacy.ShouldBe(IndexedPalette.Default.Table.Take(56));
    }

    [Theory]
    [MemberData(nameof(SystemColorRows))]
    public void Every_system_colour_name_the_FS_prints_resolves_to_its_pinned_value(string name, string rgb)
    {
        Rgba.TryParseRgb(rgb, out Rgba expected).ShouldBeTrue(rgb);

        ThemeColors.TryGetSystemColor(name, out Rgba color).ShouldBeTrue(name);
        color.ShouldBe(expected, name);
    }

    [Fact]
    public void The_shipped_system_colour_table_holds_exactly_the_FS_names()
    {
        // Both directions: a name the FS drops must stop resolving, and a name Rendlio invented
        // must fail here rather than at a corpus run.
        ThemeColors.SystemColors.Select(static row => row.Key)
            .ShouldBe(SystemColorTable().Select(static row => row.Name), ignoreOrder: true);
    }

    [Fact]
    public void The_theme_index_table_maps_as_the_FS_row_reads()
    {
        // §6.7.2's swap table is a two-row markdown table — one row of indices, one of slot names.
        // Both are read, so a reordering of either fails here.
        int[] indices = ThemeIndexRow();
        string[] slots = ThemeSlotRow();

        slots.Length.ShouldBe(indices.Length);
        for (int position = 0; position < indices.Length; position++)
        {
            ThemeColorSlot? slot = ThemeColors.SlotFor(indices[position]);

            slot.ShouldNotBeNull();
            ThemeSlotNames.NameOf(slot.Value).ShouldBe(slots[position], FormattableString.Invariant($"@theme {indices[position]}"));
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Resolution_never_reads_the_current_culture(string culture)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)". Three cultures that break a
        // naive parse in different ways: de-DE swaps the decimal separator, tr-TR has the dotless
        // 'i' that breaks case-insensitive comparison, ar-SA carries non-Latin digits.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            var theme = new ResolvedTheme(
                [.. Enumerable.Repeat((Rgba?)Rgba.FromRgb(0x44_72C4u), ResolvedTheme.SlotCount)],
                null,
                null);

            // "-0.25" must be a quarter and not minus twenty-five, and "12" must be an index.
            ColorResolver
                .Resolve(new ColorAttributes(null, null, "4", "-0.25", null), ColorContext.TextOrBorder, theme, IndexedPalette.Default)
                .ShouldBe(new ResolvedColor(Rgba.FromRgb(0x2F, 0x55, 0x97), ColorRule.Theme, ColorDeviations.None));

            ColorResolver
                .Resolve(new ColorAttributes(null, null, null, null, "12"), ColorContext.TextOrBorder, theme, IndexedPalette.Default)
                .ShouldBe(new ResolvedColor(Rgba.FromRgb(0x00_00FFu), ColorRule.Indexed, ColorDeviations.None));

            // A case-sensitive enumeration read under tr-TR: "TRUE" must stay outside
            // xsd:boolean's lexical space rather than lower-casing into "true".
            ColorResolver
                .Resolve(new ColorAttributes("TRUE", "FF112233", null, null, null), ColorContext.TextOrBorder, theme, IndexedPalette.Default)
                .Deviations.ShouldBe(ColorDeviations.MalformedAuto);

            // And the same for a system-colour name, which tr-TR's dotless 'i' would otherwise fold.
            ThemeColors.TryGetSystemColor("WINDOWTEXT", out _).ShouldBeFalse();
            ThemeColors.TryGetSystemColor("windowText", out Rgba windowText).ShouldBeTrue();
            windowText.ShouldBe(Rgba.Black);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static Rgba Resolve(int index, ColorContext context)
    {
        IndexedPalette.Default.TryGetColor(index, context, out Rgba color).ShouldBeTrue();
        return color;
    }

    /// <summary>One FS section, sliced out by heading so no other table can contribute rows.</summary>
    private static string Section(string heading)
    {
        string document = File.ReadAllText(
            Path.Combine(RepoPaths.Root, Fs01.Replace('/', Path.DirectorySeparatorChar)));

        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{heading}' is gone from {Fs01}");

        // "\n#" catches the next heading at any level, so a section never bleeds into its sibling.
        int end = document.IndexOf("\n#", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>
    /// §6.7.1's palette as <c>(index, RRGGBB)</c> pairs, ordered by index. The table is printed in
    /// four column pairs per row, so the cells are collected and then sorted rather than read in
    /// document order.
    /// </summary>
    private static (int Index, string Rgb)[] PaletteTable() =>
    [
        .. PaletteCell().Matches(Section(IndexedHeading))
            .Select(static cell => (
                int.Parse(cell.Groups["index"].Value, CultureInfo.InvariantCulture),
                cell.Groups["rgb"].Value))
            .OrderBy(static cell => cell.Item1),
    ];

    private static (string Name, string Rgb)[] SystemColorTable() =>
    [
        .. SystemColorCell().Matches(Section(ThemeHeading))
            .Select(static cell => (cell.Groups["name"].Value, cell.Groups["rgb"].Value)),
    ];

    private static int[] ThemeIndexRow()
    {
        Match row = ThemeIndexTableRow().Match(Section(ThemeHeading));
        row.Success.ShouldBeTrue("§6.7.2's `| @theme | 0 | 1 | ... |` row is gone");

        return [.. Cells(row.Groups["cells"].Value).Select(static cell => int.Parse(cell, CultureInfo.InvariantCulture))];
    }

    private static string[] ThemeSlotRow()
    {
        Match row = ThemeSlotTableRow().Match(Section(ThemeHeading));
        row.Success.ShouldBeTrue("§6.7.2's `| slot | lt1 | dk1 | ... |` row is gone");

        return [.. Cells(row.Groups["cells"].Value)];
    }

    private static string[] Cells(string row) => row
        .Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// One <c>index | RRGGBB</c> cell pair of §6.7.1's table. The header separator row is excluded
    /// by requiring six hex digits where it carries dashes.
    /// </summary>
    [GeneratedRegex(
        @"\|\s*(?<index>[0-9]{1,2})\s*\|\s*(?<rgb>[0-9A-F]{6})\s*(?=\|)",
        RegexOptions.ExplicitCapture)]
    private static partial Regex PaletteCell();

    /// <summary>One <c>`name` | `sRGB`</c> cell pair of §6.7.2's system-colour table.</summary>
    [GeneratedRegex(
        @"\|\s*`(?<name>[A-Za-z0-9]+)`\s*\|\s*`(?<rgb>[0-9A-F]{6})`\s*(?=\|)",
        RegexOptions.ExplicitCapture)]
    private static partial Regex SystemColorCell();

    /// <summary>§6.7.2's <c>@theme</c> header row.</summary>
    [GeneratedRegex(
        @"^\|\s*@theme\s*\|(?<cells>[^\r\n]*)",
        RegexOptions.ExplicitCapture | RegexOptions.Multiline)]
    private static partial Regex ThemeIndexTableRow();

    /// <summary>§6.7.2's <c>slot</c> body row.</summary>
    [GeneratedRegex(
        @"^\|\s*slot\s*\|(?<cells>[^\r\n]*)",
        RegexOptions.ExplicitCapture | RegexOptions.Multiline)]
    private static partial Regex ThemeSlotTableRow();
}
