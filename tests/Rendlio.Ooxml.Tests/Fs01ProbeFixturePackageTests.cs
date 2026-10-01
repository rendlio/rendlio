using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The four fixtures that resolved FS-01's OPEN-1, OPEN-6, OPEN-7 and OPEN-9:
/// <c>STY/xf-apply-flags</c>, <c>STY/theme-sysclr-no-lastclr</c>,
/// <c>STY/fill-color-defaults</c> and <c>PARSE/sheetdata-unordered</c>.
/// <para>
/// The parser does not exist yet, so these cannot assert resolved styles. What they CAN
/// assert — and what actually protects the spec — is that each committed package still
/// contains the construct its recorded ground truth is about. The truth tables in
/// <c>docs/internal/oracle-probes/FS-01-open-1-6-7-9.md</c> and in the normative FS text were
/// observed against these exact bytes; if a fixture were regenerated without the loud master
/// style, or without the `solid`-with-only-`bgColor` cell, or with its rows quietly sorted,
/// the FS would go on citing a truth table that no longer describes the file and nothing
/// would notice. Every assertion therefore reads the construct out of the package instead of
/// hard-coding it, so the assertion is about the fixture and not about this test file.
/// </para>
/// <para>
/// These become end-to-end style-resolution assertions when FS-01 parsing lands; the
/// package-integrity checks stay, because they are what keeps the cited evidence honest.
/// </para>
/// </summary>
public sealed class Fs01ProbeFixturePackageTests
{
    private const string ApplyFlags = "STY/xf-apply-flags";
    private const string SysClr = "STY/theme-sysclr-no-lastclr";
    private const string FillDefaults = "STY/fill-color-defaults";
    private const string Unordered = "PARSE/sheetdata-unordered";

    // ---- OPEN-1: the matrix must still offer an inheritance opportunity to decline ----

    [Fact]
    public void Apply_flags_fixture_declares_a_master_that_is_loud_in_all_six_groups()
    {
        string styles = Part(ApplyFlags, "input.xlsx", "xl/styles.xml");
        string cellStyleXfs = Between(styles, "<cellStyleXfs", "</cellStyleXfs>");

        // The whole point of OPEN-1 is that this master never wins. If a future edit flattened
        // it, every "MASTER never appears" assertion would pass vacuously.
        cellStyleXfs.ShouldContain("numFmtId=\"164\"");
        cellStyleXfs.ShouldContain("fontId=\"1\"");
        cellStyleXfs.ShouldContain("fillId=\"2\"");
        cellStyleXfs.ShouldContain("borderId=\"1\"");
        cellStyleXfs.ShouldContain("<alignment horizontal=\"center\" vertical=\"top\"/>");
        cellStyleXfs.ShouldContain("<protection locked=\"0\" hidden=\"0\"/>");

        // ...and a cell must actually be pointed at it, or @xfId would be untested.
        styles.ShouldContain("<cellStyle name=\"ProbeMaster\" xfId=\"1\"/>");
        Between(styles, "<cellXfs", "</cellXfs>").ShouldContain("xfId=\"1\"");
    }

    [Theory]
    [InlineData("applyNumberFormat")]
    [InlineData("applyFont")]
    [InlineData("applyFill")]
    [InlineData("applyBorder")]
    [InlineData("applyAlignment")]
    [InlineData("applyProtection")]
    public void Apply_flags_fixture_covers_both_flag_values_for_every_group(string flag)
    {
        string cellXfs = Between(Part(ApplyFlags, "input.xlsx", "xl/styles.xml"), "<cellXfs", "</cellXfs>");

        // Both halves of the truth table's flag axis: the flag is set once with the group's own
        // value present and once with it absent. "1" appears a third time on the all-own
        // CONTROL-O xf, which is what makes that control a control.
        Regex.Count(cellXfs, Regex.Escape(flag) + "=\"0\"").ShouldBe(2);
        Regex.Count(cellXfs, Regex.Escape(flag) + "=\"1\"").ShouldBe(3);
    }

    [Fact]
    public void Loud_normal_fixture_keeps_the_two_cases_that_settled_open_1()
    {
        string styles = Part(ApplyFlags, "input-loud-normal.xlsx", "xl/styles.xml");

        // Exactly one cellStyleXfs entry, it is the builtin Normal, and it is loud.
        Between(styles, "<cellStyleXfs", "</cellStyleXfs>").ShouldContain("numFmtId=\"164\" fontId=\"1\" fillId=\"2\" borderId=\"1\"");
        styles.ShouldContain("<cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/>");

        // The decisive case: an own fontId whose apply flag says "0". The previously-documented
        // rule predicted the Normal font here; Excel renders the own font.
        styles.ShouldContain("<xf fontId=\"2\" xfId=\"0\" applyFont=\"0\"/>");

        // And the out-of-range @xfId that W2007 covers.
        styles.ShouldContain("xfId=\"99\"");
    }

    // ---- OPEN-6: sysClr slots, a disagreeing lastClr, and the srgbClr tripwires ----

    [Fact]
    public void Sysclr_fixture_has_bare_sysclr_slots_a_disagreeing_lastclr_and_intact_tripwires()
    {
        string theme = Part(SysClr, "input.xlsx", "xl/theme/theme1.xml");

        theme.ShouldContain("<a:sysClr val=\"windowText\"/>");
        theme.ShouldContain("<a:sysClr val=\"window\"/>");

        // The precedence case: @lastClr present and disagreeing with @val. Excel ignores it.
        theme.ShouldContain("<a:sysClr val=\"windowText\" lastClr=\"FF0000\"/>");

        // The tripwires that prove the theme parsed rather than being repaired. Without these
        // the sysClr readings would be unfalsifiable.
        foreach (string tripwire in new[] { "00B0F0", "7030A0", "0563C1", "954F72" })
        {
            theme.ShouldContain($"<a:srgbClr val=\"{tripwire}\"/>");
        }

        // Every slot a cell can reference via @theme must be defined, or the index mapping
        // (including the dk/lt swap) would be only partly exercised.
        foreach (string slot in new[]
                 {
                     "dk1", "lt1", "dk2", "lt2", "accent1", "accent2",
                     "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink",
                 })
        {
            theme.ShouldContain($"<a:{slot}>");
        }
    }

    [Fact]
    public void Sysclr_out_of_enum_fixture_is_the_value_excel_refuses_and_carries_a_lastclr()
    {
        string theme = Part(SysClr, "input-out-of-enum.xlsx", "xl/theme/theme1.xml");

        // Excel rejects the whole workbook over this, which is why Rendlio rendering it at all
        // is a reported deviation (W2002) rather than a silent fallback. The @lastClr on one of
        // the two slots is what makes "lastClr is not a fallback path" testable.
        theme.ShouldContain("val=\"notARealColour\"");
        theme.ShouldContain("<a:sysClr val=\"notARealColour\" lastClr=\"00FF00\"/>");
    }

    // ---- OPEN-7: the colour-omission matrix, including the black-cell trap ----

    [Fact]
    public void Fill_defaults_fixture_contains_the_solid_omission_cases()
    {
        string fills = Between(Part(FillDefaults, "input.xlsx", "xl/styles.xml"), "<fills", "</fills>");

        // The headline case: solid carrying ONLY a bgColor. Excel prints this black.
        fills.ShouldContain("<patternFill patternType=\"solid\"><bgColor rgb=\"FFFF0000\"/></patternFill>");
        // ...and solid with neither colour.
        fills.ShouldContain("<patternFill patternType=\"solid\"/>");
        // ...against the controls that show fgColor winning and bgColor being ignored.
        fills.ShouldContain("<patternFill patternType=\"solid\"><fgColor rgb=\"FF00FF00\"/><bgColor rgb=\"FFFF0000\"/></patternFill>");
        fills.ShouldContain("<patternFill patternType=\"solid\"><fgColor rgb=\"FF00FF00\"/></patternFill>");
    }

    [Theory]
    [InlineData("solid")]
    [InlineData("none")]
    [InlineData("gray125")]
    [InlineData("lightGray")]
    [InlineData("mediumGray")]
    [InlineData("darkGrid")]
    [InlineData("lightHorizontal")]
    [InlineData("darkVertical")]
    public void Fill_defaults_fixture_covers_four_omission_variants_of_every_probed_pattern(string patternType)
    {
        string fills = Between(Part(FillDefaults, "input.xlsx", "xl/styles.xml"), "<fills", "</fills>");

        // fills[0] and fills[1] are the reserved `none` / `gray125` pair every styles.xml
        // carries, so those two patternTypes legitimately appear once more than the four
        // variants.
        bool reserved = patternType is "none" or "gray125";
        int expected = reserved ? 5 : 4;
        Regex.Count(fills, "patternType=\"" + Regex.Escape(patternType) + "\"").ShouldBe(expected);
    }

    // ---- OPEN-9: the orderings Excel refuses, and the implicit-@r control it accepts ----

    [Fact]
    public void Unordered_rows_fixture_really_declares_rows_out_of_order()
    {
        int[] rows = RowIndexes(Part(Unordered, "input.xlsx", "xl/worksheets/sheet1.xml"));

        rows.ShouldBe([3, 1, 2]);
        rows.ShouldNotBe([.. rows.Order()], "the fixture is only meaningful while it is unsorted");
    }

    [Fact]
    public void Unordered_cells_fixture_really_declares_one_rows_cells_out_of_order()
    {
        string sheet = Part(Unordered, "input-cells-unordered.xlsx", "xl/worksheets/sheet1.xml");

        // Rows are in order here: the ONLY deviation is the cell order inside row 1, which is
        // what makes the two REFUSED results attributable to one cause each.
        RowIndexes(sheet).ShouldBe([1, 2, 3]);
        CellRefs(sheet).ShouldBe(["C1", "A1", "B1", "A2", "A3"]);
    }

    [Fact]
    public void Implicit_r_fixture_omits_every_r_attribute()
    {
        string sheet = Part(Unordered, "input-implicit-r.xlsx", "xl/worksheets/sheet1.xml");

        // This is the accepted control. It pins that omitting @r is ordinary input, so an
        // implementation cannot satisfy W1030 by warning about implicit indices too.
        RowIndexes(sheet).ShouldBeEmpty();
        CellRefs(sheet).ShouldBeEmpty();
        sheet.ShouldContain("<row><c><v>11</v></c>");
    }

    [Fact]
    public void The_three_unordered_fixtures_differ_only_in_sheetdata()
    {
        // The OPEN-9 conclusion rests on each workbook deviating from the others in exactly one
        // respect. If styles or the workbook part drifted between them, "Excel refused because
        // of the ordering" would no longer follow.
        string[] names = ["input.xlsx", "input-cells-unordered.xlsx", "input-implicit-r.xlsx"];
        foreach (string part in new[] { "xl/styles.xml", "xl/workbook.xml", "[Content_Types].xml" })
        {
            string baseline = Part(Unordered, names[0], part);
            foreach (string other in names.Skip(1))
            {
                Part(Unordered, other, part).ShouldBe(baseline, $"{other} differs from {names[0]} in {part}");
            }
        }
    }

    // ---- helpers ----

    private static string Part(string fixture, string workbook, string partName)
    {
        using ZipArchive archive = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(fixture), workbook));
        ZipArchiveEntry entry = archive.GetEntry(partName)
            ?? throw new InvalidOperationException($"{fixture}/{workbook} has no '{partName}'.");
        using Stream stream = entry.Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Between(string xml, string startToken, string endToken)
    {
        int start = xml.IndexOf(startToken, StringComparison.Ordinal);
        int end = xml.IndexOf(endToken, StringComparison.Ordinal);
        if (start < 0 || end < start)
        {
            throw new InvalidOperationException($"Could not find '{startToken}'…'{endToken}'.");
        }

        return xml[start..end];
    }

    private static int[] RowIndexes(string sheetXml) =>
        [.. Regex.Matches(sheetXml, "<row r=\"(?<r>[0-9]+)\"").Select(m => int.Parse(m.Groups["r"].Value, CultureInfo.InvariantCulture))];

    private static string[] CellRefs(string sheetXml) =>
        [.. Regex.Matches(sheetXml, "<c r=\"(?<ref>[A-Z]+[0-9]+)\"").Select(m => m.Groups["ref"].Value)];
}
