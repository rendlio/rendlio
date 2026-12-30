using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.Text.Tests;

/// <summary>
/// The evidence trail behind FS-06 OPEN-2's oracle sweep (RE-479) — eight workbooks desktop Excel
/// authored, one per Normal-style font size, and what it stored in each as
/// <c>sheetFormatPr/@defaultRowHeight</c>.
/// </summary>
/// <remarks>
/// <para>
/// The readings are the only reason FS-06 §5 says anything at all about how its derivation compares
/// to Excel, and they live in three places that can drift apart: the committed bytes, the probe
/// record the unpublished oracle-probe record FS-06-open-2-row-padding, and the fixture README.
/// This class is the double entry, on the model of
/// <c>Rendlio.Ooxml.Tests.Fs04Open9ProbeEvidenceTests</c>.
/// </para>
/// <para>
/// <b>Nothing here refits <c>ROW_PADDING_PX</c>, and that is the finding rather than an omission.</b>
/// The sweep box was at 168 dpi and Excel stores a whole number of <em>device</em> pixels, so these
/// readings are not on the 96-dpi pixel grid §5's rule is written in —
/// <see cref="Every_reading_is_a_whole_number_of_device_pixels_at_the_authoring_dpi_FS06_OPEN2"/> is
/// that claim, executed. The shipped constant is pinned where it always was, by
/// <c>DefaultRowHeightTests.The_provisional_padding_is_two_pixels</c>.
/// </para>
/// <para>
/// The one conclusion that survives any display is
/// <see cref="The_derivation_cannot_distinguish_two_faces_with_one_summed_extent_FS06_OPEN2"/>:
/// Excel gave Arial 52 device pixels and Times New Roman 53 at 18 pt, and §5's rule reads nothing
/// that tells those two faces apart. That test asserts the second half — that the rule really
/// cannot — from synthesised metrics carrying the two faces' real design numbers, because a test
/// may not read <c>C:\Windows\Fonts</c>: FS-00 §3 R4 rules out an assertion whose answer depends on
/// the host, and CI's Linux leg has neither face.
/// </para>
/// </remarks>
public sealed class Fs06Open2ProbeEvidenceTests
{
    private const string Fixture = "TXT/default-row-height-excel-sweep";

    private const string ProbeRecord = "the unpublished oracle-probe record FS-06-open-2-row-padding";

    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";

    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    private const string FixtureReadme = "spec/fixtures/TXT/default-row-height-excel-sweep/README.md";

    private const string Driver = "tools/oracle-probe/fs06-open-2.ps1";

    /// <summary>
    /// The display DPI the readings were taken at, which is part of the reading and not a property
    /// of the box that happens to run this suite. Excel computes the default row height in whole
    /// device pixels, so the same font and size store a different number from a differently-scaled
    /// display — see the record §7.
    /// </summary>
    private const int AuthoringDpi = 168;

    /// <summary>
    /// The vendored Carlito's summed vertical extent in design units — <c>hhea</c> 1950 + 550 + 0,
    /// which is real Calibri's too under FS-06 §5's rule 1 though the two faces reach it from
    /// different trios (record §9). Named rather than inlined so that <see cref="LineHeightPx"/>
    /// cannot go on describing itself as "over the vendored Carlito" after a revendoring moves the
    /// face. What holds the face to these two numbers is <c>FontMetricsTests</c>, which reads them out
    /// of the file, and <c>DefaultRowHeightTests</c> over <c>spec/fixtures/TXT/metrics-default-row-height</c>;
    /// either of those reds first, and this pair is then the second place to look.
    /// </summary>
    private const double CarlitoSummedExtentDu = 2500.0;

    /// <summary>
    /// The vendored Carlito's <c>head.unitsPerEm</c> — the denominator of
    /// <see cref="CarlitoSummedExtentDu"/>.
    /// </summary>
    private const double CarlitoUnitsPerEm = 2048.0;

    /// <summary>
    /// Arial's and Times New Roman's <em>shared</em> summed vertical extent in design units:
    /// 1854 + 434 + 67 and 1825 + 443 + 87, both over a 2048 em. This equality is the whole of
    /// record §8's argument and of the sentence FS-06 §5 now carries — "both sum to 2355 design
    /// units over a 2048 em" — so
    /// <see cref="The_derivation_cannot_distinguish_two_faces_with_one_summed_extent_FS06_OPEN2"/>
    /// asserts it directly rather than only asserting what follows from it.
    /// </summary>
    /// <remarks>
    /// The consequence alone is not a proxy for the premise. FS-06 §5 ceils the line height to a
    /// whole pixel, so a face whose extent differs by a design unit or two still derives the same
    /// row height at every size in <see cref="Readings"/> — measured: moving Times' <c>lineGap</c>
    /// from 87 to 88 makes the two sums 2355 and 2356 and leaves the per-size equality loop green.
    /// A trio mistyped here, or corrected in one document and not the other, would then read as a
    /// demonstration of a claim the numbers no longer support.
    /// </remarks>
    private const double ArialTimesSummedExtentDu = 2355.0;

    /// <summary>
    /// The em <see cref="DesignMetrics"/> states its trios over, and the one both faces of record §8
    /// declare. Not <see cref="CarlitoUnitsPerEm"/> under another name: that one is the vendored
    /// face's and moves if the face is revendored, where this is a property of the two faces being
    /// cited.
    /// </summary>
    private const double DesignUnitsPerEm = 2048.0;

    /// <summary>The spreadsheetml main namespace, which none of these parts declare a prefix for.</summary>
    private static readonly XNamespace Main =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// One row of the record's §6 table, and the whole of what the sweep measured: the Normal-style
    /// font size, the file Excel's answer for it is committed as, the answer itself in points, and
    /// the integer device-pixel count §7's model says it is.
    /// </summary>
    private static readonly (double SizePt, string File, decimal StoredPt, int DevicePx)[] Readings =
    [
        (8.0, "input-8pt.xlsx", 10.75m, 25),
        (9.0, "input-9pt.xlsx", 12m, 28),
        (10.0, "input-10pt.xlsx", 12.9m, 30),
        (11.0, "input.xlsx", 14.6m, 34),
        (12.0, "input-12pt.xlsx", 15.9m, 37),
        (14.0, "input-14pt.xlsx", 18.45m, 43),
        (18.0, "input-18pt.xlsx", 23.15m, 54),
        (24.0, "input-24pt.xlsx", 30.9m, 72),
    ];

    /// <summary>
    /// A hash row of the record's §6 table: the fixture file and the SHA-256 the document says the
    /// readings were taken from.
    /// </summary>
    private static readonly Regex HashRow = new(
        @"^\|\s*`(?<file>input[-0-9a-z]*\.xlsx)`\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    [Fact(Skip = "Reads an unpublished maintainer record that this repository does not carry.")]
    public void The_probe_records_hashes_are_the_committed_fixtures_hashes()
    {
        // What makes a re-run meaningful. Re-authoring on a display at a different scale produces
        // different bytes and different readings — legitimately, that being the finding — so the
        // record has to identify the bytes its table describes. Without this it could go on citing
        // measurements of files that no longer exist, and every other test here would still pass
        // because they read whatever is committed.
        MatchCollection rows = HashRow.Matches(TextRepoPaths.Doc(ProbeRecord));

        rows.Count.ShouldBe(
            Readings.Length,
            $"{ProbeRecord} §6 must state one sha256 row per probe workbook.");

        foreach (Match row in rows)
        {
            string file = row.Groups["file"].Value;
            Sha256(TextRepoPaths.FixtureFile(Fixture, file)).ShouldBe(
                row.Groups["sha"].Value,
                $"{Fixture}/{file}: the committed bytes are not the ones {ProbeRecord} measured.");
        }

        // Set equality with the table this file carries, so a workbook added to the fixture or
        // dropped from the record is caught rather than silently unmeasured.
        rows.Select(row => row.Groups["file"].Value)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                Readings.Select(static reading => reading.File).Order(StringComparer.Ordinal),
                $"{ProbeRecord} §6's hash table and this file's Readings table name different workbooks.");
    }

    [Fact]
    public void Each_probe_workbook_states_the_Normal_font_its_name_claims()
    {
        // The inputs of the measurement, held to the bytes. Every number in this class is a reading
        // OF a Normal style at a size, and the file name is the only thing that says which — so a
        // workbook re-authored at the wrong size, or with the font set on a cell instead of on the
        // style, would leave the whole table describing something else.
        //
        // Walked as markup and via the FS-01 §6.1 three-hop resolution, not "the first font":
        // first-font is a property of how Excel happened to write these files, not of what the
        // derivation is keyed to.
        foreach ((double sizePt, string file, _, _) in Readings)
        {
            using ZipArchive package = ZipFile.OpenRead(TextRepoPaths.FixtureFile(Fixture, file));
            XElement font = NormalStyleFont(ReadPart(package, "xl/styles.xml", file));

            Attribute(font.Element(Main + "name"), "val").ShouldBe(
                "Calibri",
                $"{Fixture}/{file}: the Normal cell style's typeface (FS-01 §6.1).");
            Attribute(font.Element(Main + "sz"), "val").ShouldBe(
                sizePt.ToString("0.##", CultureInfo.InvariantCulture),
                $"{Fixture}/{file}: the Normal cell style's font size.");
        }
    }

    [Fact]
    public void Each_probe_workbook_stores_the_reading_the_record_tables()
    {
        // The readings themselves, out of the committed packages. Read as the stored attribute and
        // never as Excel's UI value: Worksheet.StandardHeight answers 10.8 where the package says
        // 10.75 and 18.5 where it says 18.45, so four of these eight would be wrong off the object
        // model. Parsed as decimal rather than double because the assertion is about an exact
        // twentieth of a point and 12.9 is not a binary fraction.
        foreach ((_, string file, decimal storedPt, _) in Readings)
        {
            StoredDefaultRowHeight(file).ShouldBe(
                storedPt,
                $"{Fixture}/{file}: sheetFormatPr/@defaultRowHeight. If this moved because the "
                + $"fixture was re-authored, {ProbeRecord} §6 and {FixtureReadme} move with it — and "
                + "note the DPI it was re-authored at, which is part of the reading.");
        }
    }

    [Fact]
    public void Every_reading_is_a_whole_number_of_device_pixels_at_the_authoring_dpi_FS06_OPEN2()
    {
        // The record §7's model, executed: storedPt = ceilToTwip(N × 72/dpi) for an integer N.
        //
        // This is the test that stops the eight readings being mistaken for a refutation of
        // ROW_PADDING_PX. Excel rounded to a whole DEVICE pixel at 168 dpi, and 72/168 pt is not a
        // whole 96-dpi pixel, so the padding these readings imply against FS-06 §5's 96-dpi grid is
        // the difference between two grids. Evaluate the same model at 96 dpi and it collapses to
        // N × 0.75 — a whole number of 96-dpi pixels, which is exactly §5's shape.
        //
        // Computed in integer arithmetic. The double form (N × 1440.0 / dpi) lands a hair either
        // side of an integer for the N that divide exactly — 28 × 1440 / 168 gives
        // 239.99999999999997 — and Math.Ceiling then answers 240 by luck rather than by rule.
        foreach ((double sizePt, string file, decimal storedPt, int devicePx) in Readings)
        {
            int expectedTwips = ((devicePx * 1440) + AuthoringDpi - 1) / AuthoringDpi;

            (storedPt * 20m).ShouldBe(
                (decimal)expectedTwips,
                $"{Fixture}/{file} at {sizePt} pt: {devicePx} device px at {AuthoringDpi} dpi is "
                + $"{expectedTwips} twips, and the package stores {storedPt} pt. A reading that no "
                + "integer pixel count reproduces would break the record §7's model, which is what "
                + "explains why this sweep cannot measure a 96-dpi padding.");
        }
    }

    [Fact]
    public void The_padding_these_readings_imply_is_neither_two_nor_constant_FS06_OPEN2()
    {
        // OPEN-2's actual question, answered as far as these bytes can answer it: fit
        // ROW_PADDING_PX per size and see whether one value serves. None does, and none is near 2.
        //
        // Asserted so that the record's central number cannot rot into prose, and stated as a
        // SPREAD rather than as eight literals: the claim is "no constant fits", and a spread of
        // zero is the only reading under which one would.
        double[] implied = [.. Readings.Select(static reading =>
            ((double)reading.StoredPt / 0.75) - LineHeightPx(reading.SizePt))];

        double spread = implied.Max() - implied.Min();

        spread.ShouldBeGreaterThan(
            1.0,
            "the padding FS-06 §5 would need to reproduce these readings varies by more than a "
            + "whole pixel across the eight sizes, so no constant fits them. Read the record §7 "
            + "before concluding anything about ROW_PADDING_PX from that: these readings are on a "
            + "168-dpi device grid, and the constant is not refitted from them.");

        implied.ShouldAllBe(
            pad => pad < FontMeasurement.RowPaddingPx,
            $"every implied padding is below the shipped {FontMeasurement.RowPaddingPx} px — the "
            + "sweep's box stores SHORTER rows than §5 derives, not taller ones. If this direction "
            + "ever flips, the record's §7 reasoning about which grid is which needs re-reading.");
    }

    [Fact]
    public void The_derivation_cannot_distinguish_two_faces_with_one_summed_extent_FS06_OPEN2()
    {
        // The record §8, and the half of it that is a statement about THIS repo rather than about
        // Excel. Arial declares hhea 1854/-434/67 and Times New Roman 1825/-443/87, both over a
        // 2048 em; both take FS-06 §5's rule 1, and both sum to 2355 design units. So §5 derives
        // one line height for them at every size — asserted here — while Excel gave them 52 and 53
        // device pixels at 18 pt, 24 and 25 at 8 pt, 70 and 71 at 24 pt.
        //
        // A rule of the form f(lineHeight) + pad is a function of the line height, so one line
        // height must give one row height. Therefore no value of ROW_PADDING_PX, constant across
        // sizes or not, makes §5 reproduce Excel across families. That conclusion needs no display
        // and no re-take, which is why it is the finding OPEN-2 now carries.
        //
        // Synthesised from the two faces' real design numbers rather than read from the installed
        // fonts: FS-00 §3 R4 rules out an assertion whose answer depends on the host, and CI's
        // Linux leg has neither face. The numbers themselves are evidence and live in the record.
        FontMetrics arial = DesignMetrics(ascender: 1854, descender: -434, lineGap: 67);
        FontMetrics times = DesignMetrics(ascender: 1825, descender: -443, lineGap: 87);

        arial.Ascent.ShouldNotBe(times.Ascent, "the two faces really do differ in what they declare.");

        // The premise, before what follows from it. §5's ceiling absorbs a design unit or two, so
        // the per-size loop below stays green even where the two sums part company — see
        // ArialTimesSummedExtentDu. Exact equality is right here rather than a tolerance: every
        // term is a whole number of 2048ths, which is a dyadic rational and therefore exact in
        // binary floating point, so a mistyped trio moves this by at least 1/2048 and never by a
        // representation error.
        double summedExtentEm = ArialTimesSummedExtentDu / DesignUnitsPerEm;

        (arial.Ascent + arial.Descent + arial.LineGap).ShouldBe(
            summedExtentEm,
            $"Arial's hhea 1854/−434/67 must sum to {ArialTimesSummedExtentDu} design units over a "
            + "2048 em — the number record §8 and FS-06 §5 both state, and the only reason §5 "
            + "cannot tell this face from Times New Roman.");

        (times.Ascent + times.Descent + times.LineGap).ShouldBe(
            summedExtentEm,
            $"Times New Roman's hhea 1825/−443/87 must sum to the same {ArialTimesSummedExtentDu} "
            + "design units as Arial's. If the two ever part company, OPEN-2 (b) is no longer a "
            + "finding about the rule's shape and record §8 has to be re-derived.");

        foreach ((double sizePt, _, _, _) in Readings)
        {
            FontMeasurement.DefaultRowHeightPt(arial, sizePt).ShouldBe(
                FontMeasurement.DefaultRowHeightPt(times, sizePt),
                $"at {sizePt} pt: FS-06 §5 derives one row height for Arial and Times New Roman "
                + "because it reads only their summed extent, which is 2355 for both. Excel does "
                + "not agree with itself here — that is FS-06 OPEN-2 (b), a finding about the "
                + "rule's shape. If this ever stops holding, §5's inputs changed and the record's "
                + "§8 argument has to be re-derived.");
        }
    }

    [Fact]
    public void Every_document_in_the_trail_states_the_readings_the_bytes_carry()
    {
        // The record and the fixture README both table the eight readings in prose, where no
        // compiler and no format gate can see them. A number wrong in either is not a typo: the
        // record IS the evidence FS-06 §5 and FS-03 §3.1/OPEN-3 now cite, and the README is what a
        // reader arriving at the workbooks first will believe.
        //
        // Matched as whole table ROWS and not as substrings of the document. A bare
        // ShouldContain(devicePx) is worth nothing here: "25" occurs 46 times in the record — in
        // 2500, in every sha256, in the years — so the device-pixel column, which is the single
        // column §7's whole model rests on, could be wrong in every row and this test would pass.
        // Measured, before this was tightened: moving the record's 18 pt row from 54 to 55 device
        // px left the suite green, while the same edit to the README reddened it. Binding the four
        // cells to each other removes the difference between the two documents.
        foreach (string document in new[] { FixtureReadme })
        {
            ReadingTable(TextRepoPaths.Doc(document), document).ShouldBe(
                Readings.Select(static reading => (
                    SizePt: reading.SizePt.ToString("0.##", CultureInfo.InvariantCulture),
                    StoredPt: reading.StoredPt.ToString(CultureInfo.InvariantCulture),
                    Twips: (reading.StoredPt * 20m).ToString("0.##", CultureInfo.InvariantCulture),
                    DevicePx: reading.DevicePx.ToString(CultureInfo.InvariantCulture))),
                $"{document}'s reading table no longer states the readings the committed bytes "
                + "carry, row for row. The four bound columns are the size, Excel's stored "
                + "@defaultRowHeight, that height in twips, and its device-pixel count at "
                + $"{AuthoringDpi} dpi; the derived columns between them are checked by "
                + $"{nameof(Every_reading_is_a_whole_number_of_device_pixels_at_the_authoring_dpi_FS06_OPEN2)} "
                + $"and {nameof(The_padding_these_readings_imply_is_neither_two_nor_constant_FS06_OPEN2)}. "
                + "If a fixture was re-authored, both documents move together — and note the DPI it "
                + "was re-authored at, which is part of the reading.");
        }
    }

    [Fact]
    public void Both_FS_modules_and_the_probe_README_point_at_the_evidence()
    {
        // A record nothing links to is a record nobody reads. FS-06 §5 and its OPEN-2 row are what
        // sent a reader here; FS-03's OPEN-3 shares the padding and therefore the evidence; and
        // `tools/oracle-probe/README.md` is the index of which decisions have been measured at all.
        Normalised(TextRepoPaths.Doc(Fs06)).ShouldContain(
            Fixture,
            customMessage: $"{Fs06} no longer names the fixture the OPEN-2 sweep is committed as.");

        foreach (string document in new[] { Fs06, Fs03, "tools/oracle-probe/README.md", FixtureReadme })
        {
            Normalised(TextRepoPaths.Doc(document)).ShouldContain(
                "FS-06-open-2-row-padding",
                customMessage: $"{document} no longer links the probe record.");
        }

        File.Exists(Path.Combine(TextRepoPaths.Root, Driver.Replace('/', Path.DirectorySeparatorChar)))
            .ShouldBeTrue(
                $"{Driver} is the artifact that produced these readings; the oracle-probe README's "
                + "standing rule is that a keep-worthy driver is committed, so the record's "
                + "\"re-derive rather than trust\" claim depends on it existing.");
    }

    /// <summary>
    /// One of the two sets of Excel-authored workbooks in the tree that are <b>not</b> this sweep's:
    /// FS-03 OPEN-1's MDW sweep, added 2026-11-28.
    /// </summary>
    /// <remarks>
    /// They are here so the sweep below stays a <em>closed</em> set. This test's point is that an
    /// Excel save arriving under <c>spec/fixtures/</c> is a deliberate act with a record behind it,
    /// and the way to keep saying that once a second such act happens is to name it, not to loosen
    /// the assertion to "at least these eight". These eight measure a column width and carry no
    /// reading of a default row height at all — different question, different record
    /// (the unpublished oracle-probe record FS-03-open-1-mdw), same rule about their bytes.
    /// </remarks>
    private static readonly string[] Fs03Open1MdwProbes =
    [
        "LAY/mdw-probes/input-aptos-11-bold.xlsx",
        "LAY/mdw-probes/input-aptos-11.xlsx",
        "LAY/mdw-probes/input-arial-10-bold.xlsx",
        "LAY/mdw-probes/input-arial-10.xlsx",
        "LAY/mdw-probes/input-calibri-11-bold.xlsx",
        "LAY/mdw-probes/input-times-new-roman-12-bold.xlsx",
        "LAY/mdw-probes/input-times-new-roman-12.xlsx",
        "LAY/mdw-probes/input.xlsx",
    ];

    /// <summary>
    /// The Excel-authored workbooks under <c>spec/fixtures/</c> that are neither this sweep's nor
    /// the MDW sweep's nor FS-05's chart probes, with the reason each one has to be an Excel save.
    /// </summary>
    /// <remarks>
    /// FS-04 §5.11's two expression fixtures (RE-1153). Each carries a <em>helper block</em> holding
    /// Excel's own computed value for every (rule, cell) pair its CF rules cover — the fixture's
    /// whole expectation — and only an Excel save can carry one. They are readings of a CF
    /// condition, not of a row height, so they take nothing away from the claim below: this sweep
    /// is still the only measurement of a default row height in this repository.
    /// </remarks>
    private static readonly string[] ExcelAuthoredElsewhere =
    [
        "CF/defined-name-today/input.xlsx",
        "CF/expression-gantt/input.xlsx",
    ];

    /// <summary>
    /// FS-05's six M4 chart probes, added 2026-11-29 (RE-1163).
    /// </summary>
    /// <remarks>
    /// Same rule, same reason as <see cref="Fs03Open1MdwProbes"/> — an Excel save under
    /// <c>spec/fixtures/</c> is a deliberate act with a record behind it
    /// (the unpublished oracle-probe record FS-05-m4-features), and the way to keep saying so is to
    /// name it rather than loosen the assertion. These six measure chart constructs — data-label
    /// positions, a secondary axis, a date axis, a smoothed curve, a manual plot layout and pie
    /// explosion — and carry no reading of a row height or a column width at all.
    /// </remarks>
    private static readonly string[] Fs05M4ChartProbes =
    [
        "CHT/data-labels-defaults/input.xlsx",
        "CHT/date-axis/input.xlsx",
        "CHT/manual-layout/input.xlsx",
        "CHT/pie-explosion/input.xlsx",
        "CHT/secondary-axis/input.xlsx",
        "CHT/smooth-curves/input.xlsx",
    ];

    /// <summary>
    /// The fifth Excel-authored run in the tree: FS-05 Open 13's chartEx probe, added
    /// 2026-11-29 by RE-1240.
    /// </summary>
    /// <remarks>
    /// Listed for the same reason the MDW eight above are — to keep this set CLOSED rather than
    /// loosen the assertion to "at least these twenty-four". It is a different question again and
    /// says nothing about a row height or a column width: it is the one package in the tree that
    /// carries a <c>chartEx</c> part, and what it witnesses is the relationship type and content
    /// type Excel writes for one (the unpublished oracle-probe record FS-05-open-1-13 §13). It has
    /// to be an Excel save for the same reason the other twenty-four do — a hand-written package
    /// could only show that a reader reads back what we wrote, and the question is what Excel's
    /// writer emits.
    /// </remarks>
    private static readonly string[] Fs05Open13ChartEx = ["CHT/chartex/input.xlsx"];

    /// <summary>
    /// FS-05's seven M6 chart-family probes, added 2026-12-04 (RE-1246, under RE-1163).
    /// </summary>
    /// <remarks>
    /// Same rule, same reason as <see cref="Fs05M4ChartProbes"/> — an Excel save under
    /// <c>spec/fixtures/</c> is a deliberate act with a record behind it
    /// (the unpublished oracle-probe record FS-05-m6-families), and the way to keep saying so is
    /// to name it rather than loosen the assertion. These seven measure the M6 families — the
    /// stacked and percentStacked groupings, the doughnut and ofPie plots, radar, bubble, stock,
    /// surface and the 3-D views — and carry no reading of a row height or a column width at all.
    /// Each had to be an Excel save for the reason the other twenty-six were: the question every
    /// one of them asks is what Excel's own writer emits and what its own exporter draws, and a
    /// hand-written package could only show that a reader reads back what we wrote.
    /// </remarks>
    private static readonly string[] Fs05M6FamilyProbes =
    [
        "CHT/bubble/input.xlsx",
        "CHT/doughnut-ofpie/input.xlsx",
        "CHT/radar/input.xlsx",
        "CHT/stacked-groupings/input.xlsx",
        "CHT/stock/input.xlsx",
        "CHT/surface/input.xlsx",
        "CHT/view3d/input.xlsx",
    ];

    /// <summary>
    /// FS-03 §8.1's hinting-budget fixture, added 2026-12-03 (RE-1368) — and the one entry here that
    /// is not a new Excel save at all.
    /// </summary>
    /// <remarks>
    /// <c>spec/fixtures/LAY/hash-hinting-budget/input.xlsx</c> is <b>byte-for-byte</b>
    /// <c>CHT/date-axis/input.xlsx</c> above: the same SHA-256, two rows in
    /// <c>spec/excel-verdicts.json</c> pointing at one hash, and no second reading of Excel behind
    /// it. It is committed twice because a fixture <em>directory</em> is the unit FS-03's Fixtures
    /// table and <c>LayGoldenTests</c> enumerate, and because what FS-03 §8.1 needs from it — a
    /// <c>cols/col</c> width Excel itself chose by AutoFit, written with <c>@bestFit="1"</c> — is
    /// destroyed by re-packing the package through anything but Excel. It measures a column width,
    /// not a row height, so it takes nothing from the claim below either.
    /// </remarks>
    private static readonly string[] Fs03Open57AutoFitColumn =
    [
        "LAY/hash-hinting-budget/input.xlsx",
    ];

    /// <summary>
    /// The seventh Excel-authored run in the tree: FS-11 §6 rule 1's formatting-profile certification,
    /// added 2026-12-04 by RE-1185 (RE-1153 phase 3e).
    /// </summary>
    /// <remarks>
    /// <para>Listed for the same reason every set above is — to keep this equality a CLOSED set
    /// rather than loosen it to "at least these thirty-three". It is a different question again and
    /// reads neither a row height nor a column width: six family workbooks and one 1904 variant
    /// whose cells carry, in column E, <b>the value desktop Excel computed and saved</b> for each
    /// expression. That saved value is the oracle the <c>formatting</c> scope of
    /// <c>spec/recalc-profile-v1.yaml</c> is certified against, and
    /// the unpublished discovery note RE-1153-certification is the record.</para>
    /// <para>They <b>have</b> to be Excel saves, for the reason FS-11 §6 rule 1 gives: the whole
    /// claim is "the engine reproduces what Excel computed", and a package this repository wrote
    /// could only show that the engine agrees with us.</para>
    /// </remarks>
    private static readonly string[] Fs11CertificationFixtures =
    [
        "REC/format-eval-certify-date/input-1904.xlsx",
        "REC/format-eval-certify-date/input.xlsx",
        "REC/format-eval-certify-logical/input.xlsx",
        "REC/format-eval-certify-lookup/input.xlsx",
        "REC/format-eval-certify-math/input.xlsx",
        "REC/format-eval-certify-operators/input.xlsx",
        "REC/format-eval-certify-text/input.xlsx",
    ];

    /// <summary>
    /// The eighth Excel-authored run in the tree: FS-03 §14.1's crop fixture, added 2026-10-11 by
    /// RE-1298 — and the first save from a second Excel build, 16.0.20430.
    /// </summary>
    /// <remarks>
    /// It reads neither a row height nor a column width: its evidence is the drawing markup Excel's
    /// own writer emits for an inset crop, an outset, a crop under <c>@flipH</c> and a crop across a
    /// manual break — <c>a:srcRect</c>, <c>a:xfrm</c> and the anchors together — which
    /// the unpublished oracle-probe record <c>FS-03-picture-crop</c> reads and layer 7 draws. A package
    /// this repository wrote could only show that the crop arm agrees with our own markup, so it has
    /// to be a save; <c>tools/oracle-probe/fs03-picture-crop.ps1 -Verb author</c> wrote it.
    /// </remarks>
    private static readonly string[] Fs03PictureCrop =
    [
        "IMG/picture-crop/input.xlsx",
    ];

    /// <summary>
    /// The ninth: FS-03 §14.1's and FS-19 §9.1's grouped pictures, added 2026-12-29 by RE-1857, from a
    /// third Excel build, 16.0.20625.
    /// </summary>
    /// <remarks>
    /// Its evidence is what Excel writes for a picture in a group that is stretched, turned, mirrored,
    /// nested or cut by a page, and where its own export puts one; it reads no row height either.
    /// <c>tools/oracle-probe/fs03-grouped-pictures.ps1 -Verb author</c> wrote it.
    /// </remarks>
    private static readonly string[] Fs03GroupedPictures =
    [
        "IMG/grouped-pictures/input.xlsx",
    ];

    /// <summary>
    /// The workbook of FS-01 §4.11 (RE-1921): five tables and two pivot tables, and beside it what Excel says of
    /// each. Made in Excel because the question is what Excel writes for them; it has nothing to say on a row height.
    /// </summary>
    private static readonly string[] Fs01Tables = ["PARSE/tables/input.xlsx"];

    [Fact]
    public void Every_Excel_authored_workbook_under_spec_fixtures_is_declared_and_eight_are_this_sweeps_FS06_OPEN2()
    {
        // Round 1 of this WI's review caught the probe record, both FS modules and this fixture's
        // README citing four committed workbooks as an Excel-measured witness for §5's
        // 20 px = 15.0 pt anchor. They are not Excel's. Three are the apps lane's playground
        // samples — their own README says "no capture from a real Excel install", and the 15 is
        // a string literal in the generator that rebuilds them — and `spec/excel-verdicts.json`
        // declares the fourth hand-authored. A 15 that someone wrote into our own generator, read
        // back out as an observation of Excel and promoted into two normative FS modules, is exactly
        // the laundering CONTRIBUTING.md's "never guess Excel behavior" exists to stop, so the corrected
        // claim is executed here rather than only written down.
        //
        // The discriminator is `docProps/app.xml` naming Microsoft Excel: an Excel save writes that
        // part and a generator has no reason to. Scoped to `spec/fixtures/`, which is the engine's
        // own surface and where a new Excel-authored fixture would land — walking the apps lane
        // is not this suite's business (`apps/README.md` rule 1).
        foreach ((_, string file, _, _) in Readings)
        {
            IsExcelAuthored(TextRepoPaths.FixtureFile(Fixture, file)).ShouldBeTrue(
                $"{Fixture}/{file} carries no `docProps/app.xml` naming Microsoft Excel, so the "
                + "record's claim that desktop Excel authored these eight is no longer supported by "
                + "the bytes. Re-author with the driver's `-Verb author` rather than editing the "
                + "record.");
        }

        string fixtures = Path.Combine(TextRepoPaths.Root, "spec", "fixtures");

        Directory.EnumerateFiles(fixtures, "*", SearchOption.AllDirectories)
            .Where(static path => Path.GetExtension(path) is ".xlsx" or ".xlsm")
            .Where(IsExcelAuthored)
            .Select(path => Path.GetRelativePath(fixtures, path).Replace(Path.DirectorySeparatorChar, '/'))

            // Whole workbooks, all of them made in Excel (spec/fixtures/REAL/README.md). What they measure is
            // the page beside Excel's PDF of it, and no reading of a single rule is taken from one.
            .Where(static path => !path.StartsWith("REAL/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                Readings.Select(static reading => $"{Fixture}/{reading.File}")
                    .Concat(Fs03Open1MdwProbes)
                    .Concat(ExcelAuthoredElsewhere)
                    .Concat(Fs05M4ChartProbes)
                    .Concat(Fs05Open13ChartEx)
                    .Concat(Fs05M6FamilyProbes)
                    .Concat(Fs03Open57AutoFitColumn)
                    .Concat(Fs11CertificationFixtures)
                    .Concat(Fs03PictureCrop)
                    .Concat(Fs03GroupedPictures)
                    .Concat(Fs01Tables)
                    .Order(StringComparer.Ordinal),
                "the set of Excel-authored workbooks under spec/fixtures/ has moved. An Excel save is "
                + "a measurement, so a new one here is a new claim about what Excel does and belongs "
                + "in Fs03Open1MdwProbes, ExcelAuthoredElsewhere, Fs05M4ChartProbes, "
                + "Fs05Open13ChartEx, Fs05M6FamilyProbes, Fs03Open57AutoFitColumn, "
                + "Fs11CertificationFixtures, Fs03PictureCrop, Fs03GroupedPictures or Fs01Tables with the reason "
                + "it had to be one — the point of the equality is that nobody can add one silently, "
                + "not that the set is frozen. This sweep's EIGHT are still the only Excel readings "
                + "of a default ROW HEIGHT in this repository, and all eight were authored at "
                + "168 dpi — which is why the record says FS-06 §5's anchor is PREDICTED by §7's "
                + "device-pixel model rather than observed. A ninth row-height workbook may well be "
                + "the 96-dpi re-take OPEN-2 (a) is waiting for; if it is, the record §7, FS-06 §5 "
                + "and FS-03 §3.1 all change with it. The LAY/mdw-probes eight, the CF/ two, the "
                + "CHT/ six M4 probes, CHT/chartex, the seven CHT/ M6 family probes, IMG/picture-crop, "
                + "IMG/grouped-pictures and the LAY/hash-hinting-budget copy of one of those six M4 probes are different "
                + "measurements and say nothing about row height; they are listed so this set "
                + "stays closed rather than open.");

        // The copy is still a copy. If LAY/hash-hinting-budget ever stopped hashing to the same
        // bytes as the CHT probe it was taken from, it would be an Excel reading nobody took — the
        // one shape this list's entry is not allowed to become.
        SameBytes("CHT/date-axis/input.xlsx", Fs03Open57AutoFitColumn.ShouldHaveSingleItem());

        // And the two in ExcelAuthoredElsewhere are still there, and still Excel's. A name that
        // stopped matching anything would let the equality above read as clean while covering less
        // than it says.
        foreach (string workbook in ExcelAuthoredElsewhere)
        {
            IsExcelAuthored(Path.Combine(fixtures, workbook.Replace('/', Path.DirectorySeparatorChar)))
                .ShouldBeTrue(
                    $"spec/fixtures/{workbook} is declared here as an Excel-authored workbook and "
                    + "carries no `docProps/app.xml` naming Microsoft Excel. Its helper block is only "
                    + "evidence while Excel wrote it: re-author with "
                    + "tools/oracle-probe/fs04-expression-fixtures.ps1 -Verb author.");
        }

        // And so is the chartEx probe, for the same reason: its provenance is the whole of its
        // evidence for what Excel's writer emits.
        foreach (string workbook in Fs05Open13ChartEx)
        {
            IsExcelAuthored(Path.Combine(fixtures, workbook.Replace('/', Path.DirectorySeparatorChar)))
                .ShouldBeTrue(
                    $"spec/fixtures/{workbook} is declared here as an Excel-authored workbook and "
                    + "carries no `docProps/app.xml` naming Microsoft Excel. It is only evidence of "
                    + "the chartEx relationship and content type while Excel wrote it: re-author with "
                    + "tools/oracle-probe/fs05-open-1-13.ps1 -Verb chartex -FixturePath <this file>.");
        }

        // The one declaration in this tree that says so in as many words, bound to its own row so a
        // second occurrence elsewhere could not stand in for it.
        using var ledger = JsonDocument.Parse(TextRepoPaths.Doc("spec/excel-verdicts.json"));

        JsonElement row = ledger.RootElement.GetProperty("workbooks")
            .EnumerateArray()
            .Single(entry => entry.GetProperty("path").GetString()
                == "spec/fixtures/CF/data-bar-classic-defaults/input.xlsx");

        string evidence = row.GetProperty("evidence").GetString()
            ?? throw new InvalidOperationException(
                "spec/excel-verdicts.json: the CF/data-bar-classic-defaults row states no evidence.");

        evidence.ShouldContain(
            "Hand-authored rather than Excel-written",
            customMessage:
                "spec/excel-verdicts.json no longer declares CF/data-bar-classic-defaults "
                + "hand-authored. The probe record §7 cites that declaration as one of the "
                + "four reasons the 20 px = 15.0 pt anchor has no Excel witness in this tree.");
    }

    /// <summary>Asserts two fixture workbooks are the same bytes, by digest.</summary>
    /// <param name="original">The <c>AREA/name/file.xlsx</c> id the bytes were taken from.</param>
    /// <param name="copy">The id they were copied to.</param>
    private static void SameBytes(string original, string copy)
    {
        string fixtures = Path.Combine(TextRepoPaths.Root, "spec", "fixtures");
        string Digest(string id) => Convert.ToHexString(
            SHA256.HashData(File.ReadAllBytes(
                Path.Combine(fixtures, id.Replace('/', Path.DirectorySeparatorChar)))));

        Digest(copy).ShouldBe(
            Digest(original),
            $"spec/fixtures/{copy} is declared here as a byte-for-byte copy of spec/fixtures/"
            + $"{original} and no longer hashes to the same bytes. Either restore the copy or give "
            + "it its own Excel probe and its own row in this census — a workbook that drifted from "
            + "the save it was taken from is an Excel reading nobody took.");
    }

    /// <summary>
    /// Whether a package carries Excel's own <c>docProps/app.xml</c>, naming <c>Microsoft Excel</c>
    /// as the application that wrote it.
    /// </summary>
    /// <param name="path">The workbook's absolute path.</param>
    /// <returns><see langword="true"/> when the package declares Excel as its application.</returns>
    /// <remarks>
    /// A package that will not open, or that carries no such part, answers <see langword="false"/>,
    /// which is the wanted answer rather than a swallowed error: <c>spec/fixtures/</c> deliberately
    /// holds workbooks that are not readable zips at all — <c>PARSE/encrypted-cfb</c>,
    /// <c>SEC/not-a-zip</c> and their siblings — and none of them is Excel-authored either.
    /// </remarks>
    private static bool IsExcelAuthored(string path)
    {
        try
        {
            using ZipArchive package = ZipFile.OpenRead(path);

            ZipArchiveEntry? entry = package.GetEntry("docProps/app.xml");
            if (entry is null)
            {
                return false;
            }

            using Stream content = entry.Open();
            return XElement.Load(content)
                .Elements()
                .Any(static element =>
                    element.Name.LocalName == "Application" && element.Value == "Microsoft Excel");
        }
        catch (Exception exception)
            when (exception is InvalidDataException or IOException or System.Xml.XmlException)
        {
            return false;
        }
    }

    /// <summary>FS-06 §5's first line, in whole 96-dpi pixels, over the vendored Carlito's extent.</summary>
    /// <param name="sizePt">The Normal style's font size in points.</param>
    /// <returns>The line height in whole pixels.</returns>
    private static double LineHeightPx(double sizePt) =>
        Math.Ceiling(CarlitoSummedExtentDu / CarlitoUnitsPerEm * sizePt * 96.0 / 72.0);

    /// <summary>
    /// Metrics carrying one face's declared <c>hhea</c> trio over a 2048 em, as FS-06 §5's rule 1
    /// reads them. Only the three vertical ratios matter to the derivation; the rest are filler.
    /// </summary>
    /// <param name="ascender">The face's <c>hhea.ascender</c>, in design units.</param>
    /// <param name="descender">The face's <c>hhea.descender</c>, negative, in design units.</param>
    /// <param name="lineGap">The face's <c>hhea.lineGap</c>, in design units.</param>
    /// <returns>The metrics record.</returns>
    private static FontMetrics DesignMetrics(int ascender, int descender, int lineGap) =>
        new(
            Ascent: ascender / DesignUnitsPerEm,
            Descent: -descender / DesignUnitsPerEm,
            LineGap: Math.Max(0, lineGap) / DesignUnitsPerEm,
            CapHeight: 0.7,
            XHeight: 0.5,
            UnderlinePos: -0.1,
            UnderlineThickness: 0.05,
            StrikePos: 0.25,
            StrikeThickness: 0.05);

    /// <summary>The stored <c>sheetFormatPr/@defaultRowHeight</c> of one probe workbook.</summary>
    /// <param name="file">The workbook's name inside the fixture directory.</param>
    /// <returns>The stored height in points.</returns>
    /// <exception cref="InvalidOperationException">The sheet states no such attribute.</exception>
    private static decimal StoredDefaultRowHeight(string file)
    {
        using ZipArchive package = ZipFile.OpenRead(TextRepoPaths.FixtureFile(Fixture, file));
        XElement sheet = ReadPart(package, "xl/worksheets/sheet1.xml", file);

        XElement format = sheet.Element(Main + "sheetFormatPr")
            ?? throw new InvalidOperationException(
                $"{Fixture}/{file}: no sheetFormatPr. These eight exist to say what Excel STORED, "
                + "so the element has to be there — the fixture that omits it is the sibling "
                + "TXT/metrics-default-row-height.");

        string value = Attribute(format, "defaultRowHeight")
            ?? throw new InvalidOperationException(
                $"{Fixture}/{file}: sheetFormatPr states no @defaultRowHeight.");

        return decimal.Parse(value, CultureInfo.InvariantCulture);
    }

    /// <summary>One part of a package, as its root element.</summary>
    /// <param name="package">The opened package.</param>
    /// <param name="partName">The part's name inside it.</param>
    /// <param name="file">The workbook's name, for the failure message.</param>
    /// <returns>The part's root element.</returns>
    /// <exception cref="InvalidOperationException">The package carries no such part.</exception>
    private static XElement ReadPart(ZipArchive package, string partName, string file)
    {
        ZipArchiveEntry entry = package.GetEntry(partName)
            ?? throw new InvalidOperationException(
                $"{Fixture}/{file}: the package carries no '{partName}' part.");

        using Stream content = entry.Open();
        return XElement.Load(content);
    }

    /// <summary>
    /// The <c>font</c> record the <c>Normal</c> cell style resolves to, walked the way FS-01 §6.1
    /// resolves it: <c>cellStyles/cellStyle[@name='Normal']/@xfId</c> indexes <c>cellStyleXfs</c>,
    /// whose <c>@fontId</c> indexes <c>fonts</c>.
    /// </summary>
    /// <param name="styles">The style part's root element.</param>
    /// <returns>The Normal style's font record.</returns>
    private static XElement NormalStyleFont(XElement styles)
    {
        XElement normal = styles.Element(Main + "cellStyles")!
            .Elements(Main + "cellStyle")
            .Single(style => Attribute(style, "name") == "Normal");

        int styleXfIndex = int.Parse(Attribute(normal, "xfId")!, CultureInfo.InvariantCulture);
        XElement styleXf = styles.Element(Main + "cellStyleXfs")!.Elements(Main + "xf").ElementAt(styleXfIndex);

        int fontIndex = int.Parse(Attribute(styleXf, "fontId")!, CultureInfo.InvariantCulture);
        return styles.Element(Main + "fonts")!.Elements(Main + "font").ElementAt(fontIndex);
    }

    /// <summary>One attribute's value, or <see langword="null"/> when the element does not state it.</summary>
    /// <param name="element">The element, or <see langword="null"/> when it is absent.</param>
    /// <param name="name">The attribute's local name — none of these are namespaced.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    private static string? Attribute(XElement? element, string name) => element?.Attribute(name)?.Value;

    /// <summary>
    /// The eight readings as one document states them, out of the single Markdown table in it whose
    /// header names both <c>twips</c> and <c>device px</c> — the record §6's table and the fixture
    /// README's, which carry the same eight columns.
    /// </summary>
    /// <param name="text">The document text.</param>
    /// <param name="document">The document's repo-relative path, for the failure messages.</param>
    /// <returns>
    /// The four bound cells of each data row, in the order the table writes them: the size, Excel's
    /// stored height, that height in twips, and the device-pixel count. The derived columns between
    /// twips and device px are deliberately not returned — they are arithmetic over these, and the
    /// tests that own them recompute rather than compare text.
    /// </returns>
    /// <remarks>
    /// The header is what locates the table, rather than a section number or a line offset: the
    /// record has a second eight-column table of size-keyed numbers (§3's pad-5-versus-pad-2
    /// comparison, whose second column is <c>lineHeightPt</c> and not a reading), so a parser keyed
    /// on shape alone would silently measure the wrong one. Both headers are asserted unique.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The document carries no such table, or carries more than one.
    /// </exception>
    private static (string SizePt, string StoredPt, string Twips, string DevicePx)[] ReadingTable(
        string text,
        string document)
    {
        string[] lines = [.. text.Split('\n').Select(static line => line.Trim())];

        int[] headers =
        [
            .. Enumerable.Range(0, lines.Length).Where(index =>
                lines[index].StartsWith('|')
                && lines[index].Contains("twips", StringComparison.Ordinal)
                && lines[index].Contains("device px", StringComparison.Ordinal))
        ];

        if (headers.Length != 1)
        {
            throw new InvalidOperationException(
                $"{document}: expected exactly one table whose header names both 'twips' and "
                + $"'device px' — the eight readings — and found {headers.Length}.");
        }

        // Past the header and its `|---|` separator, then every row until the table ends.
        return
        [
            .. lines.Skip(headers[0] + 2)
                .TakeWhile(static line => line.StartsWith('|'))
                .Select(line =>
                {
                    string[] cells =
                    [
                        .. line.Trim('|').Split('|').Select(static cell => cell.Trim())
                    ];

                    if (cells.Length < 4)
                    {
                        throw new InvalidOperationException(
                            $"{document}: the reading table has a row of {cells.Length} cells; the "
                            + "size, the stored height, the twips and the device pixels are four "
                            + "distinct columns.");
                    }

                    return (cells[0], cells[1], cells[2], cells[^1]);
                })
        ];
    }

    /// <summary>
    /// A document with every run of whitespace collapsed to one space, so a claim can be matched as
    /// the words it is made of rather than as the line breaks a Markdown wrap happened to put in it.
    /// </summary>
    /// <param name="text">The document text.</param>
    /// <returns>The normalised text.</returns>
    private static string Normalised(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The lower-case SHA-256 of a file, in the form every document in the trail writes.</summary>
    /// <param name="path">The file's absolute path.</param>
    /// <returns>The hash as 64 lower-case hex characters.</returns>
    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
