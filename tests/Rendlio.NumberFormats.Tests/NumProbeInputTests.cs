using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The FS-02 probe-tier inputs — the seven workbooks <see cref="NumFixtures.ProbeInputs"/> writes
/// into the git-ignored <c>corpus/probe/FS-02/</c> for the open decisions queued to the FS-13 §2
/// rig — held to the record of the bytes desktop Excel was asked to load.
/// <para>
/// Nothing under <c>corpus/</c> is committed, so the only durable evidence that an input exists is
/// its generator, and the only evidence about what Excel did with it is a SHA-256 in
/// <see cref="LoadRecord"/> §13 beside a verdict. This class is the double entry between the two:
/// the generator has to reproduce every hash the record states, under a hostile ambient culture
/// as well as the invariant one, and the record has to state one for every input the generator
/// owns. Without it a regenerated input would silently stop being the file the record describes —
/// which is the failure the FS-01 front actually had when its probe drivers were lost
/// (the unpublished oracle-probe record FS-01-open-1-6-7-9 §7).
/// </para>
/// <para>
/// It asserts <b>no rendering</b>. Every one of these inputs carries a cell whose expectation is
/// deliberately unpinned — that is why they are probe inputs and not fixtures — and an assertion
/// on the engine's output for one would be the unmeasured reading arriving as a fixture by another
/// door. What is pinned is the markup: that each workbook still asks the question its record says
/// it asks.
/// </para>
/// </summary>
public sealed class NumProbeInputTests
{
    private const string OptIn = "RENDLIO_WRITE_PROBE_INPUTS";

    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    /// <summary>The load record whose §13 table states each input's bytes and Excel's verdict.</summary>
    private const string LoadRecord = "unpublished oracle-probe record FS-02-num-fixture-load";

    /// <summary>The refusal record whose §4.4 says which input serves which row, and why in this tier.</summary>
    private const string RefusalRecord = "unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9";

    /// <summary>
    /// One row of the load record's probe-tier table: the input's repo-relative path, the SHA-256
    /// of its bytes, and the verdict Excel gave them.
    /// </summary>
    private static readonly Regex RecordRow = new(
        @"^\|\s*`corpus/probe/FS-02/(?<id>[a-z0-9-]+)/input\.xlsx`\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|\s*\*\*(?<verdict>[a-z]+)\*\*",
        RegexOptions.Multiline);

    /// <summary>
    /// One row of §13.1's bisection table: the format code, an optional parenthesised note that
    /// marks a control, the value kind and value of the cell it was probed on, and the verdict.
    /// </summary>
    private static readonly Regex BisectionRow = new(
        @"^\|\s*`(?<code>[^`]+)`(?<note>[^|]*)\|\s*(?<kind>text|number)\s+`(?<value>[^`]*)`\s*\|\s*\**(?<verdict>opens|refuses)\**\s*\|$",
        RegexOptions.Multiline);

    /// <summary>The count §13.1 states for its own table, spelled out — the words this front uses.</summary>
    private static readonly string[] Cardinals =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
         "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen",
         "nineteen", "twenty", "twenty-one", "twenty-two", "twenty-three"];

    /// <summary>§13.1's stated variant count, which the table below has to agree with.</summary>
    private static readonly Regex StatedVariants = new(
        @"over these (?<word>[a-z-]+) variants",
        RegexOptions.None);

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

    [Fact(Skip = Unpublished)]
    public void The_load_record_states_the_bytes_of_every_probe_input_and_the_generator_still_writes_them()
    {
        Dictionary<string, (string Sha, string Verdict)> recorded = RecordedInputs();

        // Read before it is used: a table this regex could not parse would make the loop below
        // pass vacuously, and this record's earlier tables spell their rows the same way.
        recorded.Keys.Order(StringComparer.Ordinal).ShouldBe(
            NumFixtures.ProbeInputs.Order(StringComparer.Ordinal),
            $"{LoadRecord} §13 should state one row per probe-tier input the generator owns; it "
                + $"parsed as [{string.Join(", ", recorded.Keys.Order(StringComparer.Ordinal))}].");

        foreach (string probe in NumFixtures.ProbeInputs)
        {
            (string sha, string verdict) = recorded[probe];

            Sha256(NumFixtures.BuildProbeInput(probe)).ShouldBe(
                sha,
                $"{LoadRecord} §13 states SHA-256 {sha} for corpus/probe/FS-02/{probe}/input.xlsx and "
                    + "the generator now writes different bytes. The verdict beside that hash was "
                    + "observed on the recorded bytes and says nothing about these: re-run the load "
                    + "probe (tools/oracle-probe/fs02-probe-inputs.ps1 -Verb open) and move the row.");

            ((string[])["opens", "refuses"]).ShouldContain(
                verdict,
                $"{LoadRecord} §13 records '{verdict}' for {probe}; a load probe answers opens or refuses.");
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

    [Fact(Skip = Unpublished)]
    public void The_refusal_record_names_every_probe_input_and_the_generator_that_writes_it()
    {
        // §4.4 is where a reader of the refused run learns that the inputs now exist and where; an
        // input the generator gained without a paragraph there is an input nobody will run.
        string record = RepoPaths.Text(RefusalRecord);

        foreach (string probe in NumFixtures.ProbeInputs)
        {
            record.ShouldContain(
                $"`corpus/probe/FS-02/{probe}/`",
                Case.Sensitive,
                $"{RefusalRecord} §4.4 does not name the probe-tier input {probe}.");
        }

        record.ShouldContain(
            "tests/Rendlio.Harness/NumFixtures.ProbeInputs.cs",
            Case.Sensitive,
            $"{RefusalRecord} must name the generator that re-derives the probe-tier inputs.");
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

    [Fact(Skip = Unpublished)]
    public void The_text_sections_input_carries_the_codes_NUM_text_at_deliberately_does_not()
    {
        using ZipArchive workbook = Open(NumFixtures.TextSectionsProbe);
        IReadOnlyList<string> codes = Codes(Part(workbook, "xl/styles.xml"));

        codes.ShouldContain("0;@;@", "the row's own spelling.");

        // The verdict, pinned rather than merely accepted: desktop Excel refuses this file, and the
        // load record's §13.1 attributes the refusal to every two-text-section code it carries. An
        // Excel that opened it would be a changed loader and a printable input for OPEN-6 half (b)
        // at once — §13.1, FS-02's OPEN-6 clause and the refusal record's §4.4 all move with it.
        RecordedInputs()[NumFixtures.TextSectionsProbe].Verdict.ShouldBe(
            "refuses",
            $"{LoadRecord} §13 no longer records {NumFixtures.TextSectionsProbe} as refused.");
        codes.Count(static code => code.Split(';').Count(static section => section.Contains('@', StringComparison.Ordinal)) >= 2)
            .ShouldBeGreaterThanOrEqualTo(4, "codes holding two text sections.");

        // And none of them is a fixture's: the README of NUM/text-at declines a multi-text-section
        // cell in terms, and a probe input that duplicated a fixture cell would be measuring a
        // question the fixture already claims an answer to.
        string[] fixtureCodes = [.. NumFixtures.All.SelectMany(NumFixtures.Cells).Select(static cell => cell.Code)];
        foreach (string code in codes.Where(static code => code.Split(';').Count(static section => section.Contains('@', StringComparison.Ordinal)) >= 2))
        {
            fixtureCodes.ShouldNotContain(code, $"'{code}' is carried by a fixture.");
        }
    }

    [Fact(Skip = Unpublished)]
    public void The_bisection_tables_first_block_is_the_text_sections_input_cell_for_cell()
    {
        // §13.1 says its first rows are "the input's own cells … in row order" and then splits the
        // refusal by shape off the rest — so the second column is load-bearing twice over: the two
        // rows that show one code at both value kinds are what "the value kind moves nothing"
        // rests on, and the attribution that sentence carries is quoted into FS-02's OPEN-6 clause
        // and into the follow-up. The first version of that table stated `0;0;@;@` and `[<0]0;@;@`
        // at `text` where the generator carries them on numbers: the bisection's own kind, printed
        // where the input's belonged, and nothing in the tree could see the difference. This is
        // that check. It compares code, kind and value, in order, so a cell added to the generator
        // without a row here — or a row transcribed from the wrong probe — fails rather than
        // reads.
        (string Code, string Kind, string Value)[] rows = BisectionRows(control: false);
        (string Code, string Kind, string Value)[] controls = BisectionRows(control: true);

        // Read before it is used, as the §13 table is: a table this regex could not parse would
        // make the comparison below pass on two empty lists.
        rows.Length.ShouldBe(
            NumFixtures.TextSectionCells.Count,
            $"{LoadRecord} §13.1's table should open with one row per cell of the input it bisects, "
                + $"before the parenthesised controls; it parsed as [{Describe(rows)}].");
        controls.ShouldNotBeEmpty($"{LoadRecord} §13.1's table has no controls left.");

        rows.ShouldBe(
            [.. NumFixtures.TextSectionCells.Select(Row)],
            $"{LoadRecord} §13.1's first block is not corpus/probe/FS-02/text-sections/'s cells. "
                + "The generator is the artefact and the table is the transcript, so the table "
                + "moves: re-derive it with tools/oracle-probe/fs02-probe-inputs.ps1 -Verb bisect, "
                + "which reads these nine out of the input's own bytes and re-probes them.");

        // And the prose count the section draws its conclusion "over" is the table's own length,
        // so a row cannot be added or dropped and leave the sentence behind.
        Match stated = StatedVariants.Match(RepoPaths.Text(LoadRecord));
        stated.Success.ShouldBeTrue($"{LoadRecord} §13.1 no longer states how many variants it split.");
        Array.IndexOf(Cardinals, stated.Groups["word"].Value).ShouldBe(
            rows.Length + controls.Length,
            $"{LoadRecord} §13.1 says it split '{stated.Groups["word"].Value}' variants and its "
                + $"table has {rows.Length + controls.Length} rows.");
    }

    // ---- helpers ----

    /// <summary>
    /// §13.1's table rows — the controls, or the input's own cells. A control is marked in the
    /// record by a parenthesised note after the code, which is also what keeps the two blocks
    /// apart when a control repeats one of the input's codes at the other value kind.
    /// </summary>
    private static (string Code, string Kind, string Value)[] BisectionRows(bool control) =>
    [
        .. BisectionRow.Matches(RepoPaths.Text(LoadRecord))
            .Where(row => row.Groups["note"].Value.Contains('(', StringComparison.Ordinal) == control)
            .Select(static row =>
                (row.Groups["code"].Value, row.Groups["kind"].Value, row.Groups["value"].Value)),
    ];

    /// <summary>A generator cell as §13.1 spells it: the code, the value kind, the cached value.</summary>
    private static (string Code, string Kind, string Value) Row(NumFixtureCell cell) =>
    (
        cell.Code,
        cell.Kind == NumFixtureCellKind.Text ? "text" : "number",
        cell.Kind == NumFixtureCellKind.Text
            ? cell.Text!
            : cell.Number.ToString("R", CultureInfo.InvariantCulture)
    );

    private static string Describe((string Code, string Kind, string Value)[] rows) =>
        string.Join(", ", rows.Select(static row => $"{row.Code} / {row.Kind} {row.Value}"));

    private static Dictionary<string, (string Sha, string Verdict)> RecordedInputs()
    {
        var rows = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (Match row in RecordRow.Matches(RepoPaths.Text(LoadRecord)))
        {
            rows.TryAdd(row.Groups["id"].Value, (row.Groups["sha"].Value, row.Groups["verdict"].Value))
                .ShouldBeTrue($"{LoadRecord} states {row.Groups["id"].Value} twice.");
        }

        return rows;
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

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
