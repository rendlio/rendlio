using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The seven workbooks <see cref="NumFixtures.ProbeInputs"/> writes into the git-ignored
/// <c>corpus/probe/FS-02/</c>, for questions only desktop Excel can answer.
/// <para>
/// No rendering is asserted: each input carries a cell whose result is not known yet. What is pinned is that
/// each workbook still asks its question, and that the generator writes the same bytes in every culture.
/// </para>
/// </summary>
public sealed class NumProbeInputTests
{
    private const string OptIn = "RENDLIO_WRITE_PROBE_INPUTS";

    public static TheoryData<string> Inputs => [.. NumFixtures.ProbeInputs];

    [Fact]
    public void Writes_the_probe_inputs_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            // The default path asserts what keeps the tier a tier: the directory the inputs land in
            // is git-ignored, so a probe workbook cannot become a committed one by accident, and no
            // input id is also a fixture id, so the two tiers cannot name one artefact (FS-13 §1.1).
            RepoPaths.Lines(".gitignore").ShouldContain(
                "corpus/",
                "corpus/ is no longer git-ignored, so a probe-tier input written there would be "
                    + "committed — the one thing that tier exists to avoid.");

            foreach (string probe in NumFixtures.ProbeInputs)
            {
                NumFixtures.All.ShouldNotContain(
                    "NUM/" + probe,
                    $"'{probe}' is both a probe-tier input and a fixture id; an artefact lives in one tier.");
            }

            return;
        }

        foreach (string probe in NumFixtures.ProbeInputs)
        {
            string path = RepoPaths.File(NumFixtures.ProbeInputPath(probe));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, NumFixtures.BuildProbeInput(probe));
        }
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void The_generator_writes_the_same_bytes_under_a_hostile_culture(string probe)
    {
        // The same sweep NumFixtureRegeneration runs over the fixtures, for the same reason: a
        // ToString or an interpolation that lost its provider writes different bytes on a German or
        // Turkish desktop, and the SHA-256 the record states would then be true on one machine only.
        byte[] invariant = NumFixtures.BuildProbeInput(probe);

        HostileCultures.InCommaDecimalCulture(() => NumFixtures.BuildProbeInput(probe))
            .ShouldBe(invariant, $"{probe} under a comma-decimal culture");
        HostileCultures.InTurkishCulture(() => NumFixtures.BuildProbeInput(probe))
            .ShouldBe(invariant, $"{probe} under tr-TR");
    }

    [Fact]
    public void The_pad_width_input_varies_the_font_and_nothing_else_between_its_two_halves()
    {
        // OPEN-1's question is a glyph width, so the one thing this workbook has that no fixture
        // has is a second font — and the row's task names both faces.
        using ZipArchive workbook = Open(NumFixtures.PadWidthProbe);
        XDocument styles = Part(workbook, "xl/styles.xml");

        Names(styles, "font").Select(static font => Child(font, "name")).ShouldBe(
            NumFixtures.PadWidthFonts,
            "the pad-width input declares its two fonts in fontId order.");

        // Every (code, font) pair is a cellXfs entry, so both fonts are reachable from a cell and
        // every code is carried under both.
        string[] xfFonts = [.. Names(styles, "cellXfs").Single().Elements().Select(static xf => Attribute(xf, "fontId")).Distinct()];
        xfFonts.Order(StringComparer.Ordinal).ShouldBe(["0", "1"]);

        Codes(styles).ShouldBe(
            ["??.??", "# ??/??", "???.???", "# ???/???", "0.0", "# ?/?", "00.0", "# 00/00"],
            "the pad-width input's codes, in first-appearance order: the pads, two pads a side, the "
                + "unpadded control and the digit-width reference, for each of the two families.");

        Widths(Part(workbook, "xl/worksheets/sheet1.xml")).ShouldBe(
            [NumFixtures.PadWidthColumnWidth, NumFixtures.PadWidthColumnWidth]);
    }

    [Fact]
    public void The_cond_nomatch_input_prints_the_no_match_code_at_three_widths_with_two_controls()
    {
        using ZipArchive workbook = Open(NumFixtures.CondNoMatchProbe);
        XDocument sheet = Part(workbook, "xl/worksheets/sheet1.xml");

        // Three columns, three distinct widths — the whole of what NUM/hash-fill's one width lacks.
        double[] widths = Widths(sheet);
        widths.ShouldBe(NumFixtures.CondNoMatchColumnWidths);
        widths.Distinct().Count().ShouldBe(widths.Length, "the three widths are three.");

        Codes(Part(workbook, "xl/styles.xml")).ShouldBe(
            ["[<5]\"low\";[<10]\"mid\"", "0.00"],
            "NUM/hash-fill A9's no-match code, and the hashing control's.");

        // Every row spans all three columns, so each width prints each of the three cases.
        foreach (XElement row in Names(sheet, "row"))
        {
            row.Elements().Select(static cell => Attribute(cell, "r")[0]).ShouldBe(['A', 'B', 'C'], Attribute(row, "r"));
        }

        Names(sheet, "row").Count().ShouldBe(3, "the no-match cell, the hashing control, the matching control.");
    }

    [Fact]
    public void The_one_character_input_is_NUM_hash_fill_at_the_width_OPEN_5_names()
    {
        using ZipArchive workbook = Open(NumFixtures.ErrorOneCharProbe);

        Widths(Part(workbook, "xl/worksheets/sheet1.xml")).ShouldBe([NumFixtures.OneCharacterColumnWidth]);

        // The same ten cells as the fixture — including A7's `#DIV/0!`, the row's subject — so the
        // only difference between this workbook and the one the ledger records as opening is the
        // width. A `t="e"` literal Excel refuses would make the whole input unprintable (the
        // fixture's README, and FS-02-num-fixture-load.md §9.2).
        Codes(Part(workbook, "xl/styles.xml")).ShouldBe(NumFixtures.DistinctCodes(NumFixtures.HashFillCells));
        ErrorLiterals(Part(workbook, "xl/worksheets/sheet1.xml")).ShouldBe(["#DIV/0!"]);
    }

    [Fact]
    public void The_double_fill_input_is_NUM_fill_skip_plus_the_bare_code_OPEN_8_names()
    {
        using ZipArchive workbook = Open(NumFixtures.DoubleFillProbe);

        // The committed spelling, moved out of the workbook Excel refuses: the same code and the same
        // value NUM/invalid-formats carries, so the two cells differ only in the file around them.
        NumFixtures.DoubleFillCells.Take(NumFixtures.FillSkipCells.Count).ShouldBe(NumFixtures.FillSkipCells);
        NumFixtures.InvalidFormatCodes.ShouldContain(NumFixtures.DoubleFillCells[^1].Code);
        NumFixtures.Cells(NumFixtures.InvalidFormats)
            .Single(cell => cell.Code == NumFixtures.DoubleFillCells[^1].Code).Number
            .ShouldBe(NumFixtures.DoubleFillCells[^1].Number);

        Codes(Part(workbook, "xl/styles.xml")).ShouldContain("*x0*y");
        Widths(Part(workbook, "xl/worksheets/sheet1.xml")).ShouldBe([NumFixtures.FillSkipColumnWidth]);
    }

    [Fact]
    public void The_system_time_input_is_NUM_locale_lcid_plus_the_fourth_code_OPEN_9_names()
    {
        using ZipArchive workbook = Open(NumFixtures.SystemTimeProbe);

        NumFixtures.SystemTimeCells.Take(NumFixtures.LocaleLcidCells.Count).ShouldBe(NumFixtures.LocaleLcidCells);
        Codes(Part(workbook, "xl/styles.xml"))[^1].ShouldBe("[$-F400]h:mm:ss AM/PM");

        // The one code no committed workbook carried — asserted against the fixtures rather than
        // stated, so a later fixture gaining it turns this input back into a duplicate on purpose.
        NumFixtures.All.SelectMany(NumFixtures.Cells).Select(static cell => cell.Code)
            .ShouldNotContain("[$-F400]h:mm:ss AM/PM");
    }

    [Fact]
    public void The_fraction_ties_input_carries_the_two_reachable_ties_and_their_controls()
    {
        using ZipArchive workbook = Open(NumFixtures.FractionTiesProbe);

        // The two exact ties a one-digit budget can reach from a 15-digit decimal, one behind an
        // integer part, then the controls under the two-digit budget and the exact convergent.
        NumFixtures.FractionTieCells.Select(static cell => (cell.Code, cell.Number)).ShouldBe(
        [
            ("# ?/?", 0.3875),
            ("# ?/?", 0.6125),
            ("# ?/?", 2.3875),
            ("# ??/??", 0.3875),
            ("# ??/??", 0.6125),
            ("# ??/??", 3.14159),
            ("# ?/?", 0.5),
        ]);

        Codes(Part(workbook, "xl/styles.xml")).ShouldBe(["# ?/?", "# ??/??"]);

        // The arithmetic the input rests on, asserted rather than trusted: 0.3875 and 0.6125 are
        // exactly halfway between §9 step 3's two candidates at Dmax = 9 (2/5 and 3/8, 3/5 and 5/8),
        // and exact at Dmax = 99 (31/80, 49/80) — so the wider code has no tie to break on them.
        Halfway(0.3875m, 2, 5, 3, 8).ShouldBeTrue();
        Halfway(0.6125m, 3, 5, 5, 8).ShouldBeTrue();
        (31m / 80m).ShouldBe(0.3875m);
        (49m / 80m).ShouldBe(0.6125m);
    }

    private static ZipArchive Open(string probe) =>
        new(new MemoryStream(NumFixtures.BuildProbeInput(probe)), ZipArchiveMode.Read);

    private static XDocument Part(ZipArchive workbook, string name)
    {
        using Stream part = (workbook.GetEntry(name) ?? throw new InvalidOperationException(name)).Open();
        return XDocument.Load(part);
    }

    private static IEnumerable<XElement> Names(XDocument document, string localName) =>
        document.Descendants().Where(element => element.Name.LocalName == localName);

    private static string Attribute(XElement element, string name) => element.Attribute(name)?.Value ?? string.Empty;

    private static string Child(XElement element, string localName) =>
        Attribute(element.Elements().Single(child => child.Name.LocalName == localName), "val");

    /// <summary>The styles part's format codes in <c>numFmtId</c> order — first-appearance order.</summary>
    private static IReadOnlyList<string> Codes(XDocument styles) =>
    [
        .. Names(styles, "numFmt")
            .OrderBy(static element => int.Parse(Attribute(element, "numFmtId"), CultureInfo.InvariantCulture))
            .Select(static element => Attribute(element, "formatCode")),
    ];

    /// <summary>Every declared column width, in column order.</summary>
    private static double[] Widths(XDocument sheet) =>
    [
        .. Names(sheet, "col")
            .OrderBy(static element => int.Parse(Attribute(element, "min"), CultureInfo.InvariantCulture))
            .Select(static element => double.Parse(Attribute(element, "width"), CultureInfo.InvariantCulture)),
    ];

    /// <summary>The literal of every <c>t="e"</c> cell.</summary>
    private static string[] ErrorLiterals(XDocument sheet) =>
    [
        .. Names(sheet, "c")
            .Where(static cell => Attribute(cell, "t") == "e")
            .Select(static cell => cell.Elements().Single().Value),
    ];

    /// <summary>Whether <paramref name="value"/> is exactly halfway between two fractions, in decimal arithmetic.</summary>
    private static bool Halfway(decimal value, int p1, int q1, int p2, int q2) =>
        ((decimal)p1 / q1) - value == value - ((decimal)p2 / q2);
}
