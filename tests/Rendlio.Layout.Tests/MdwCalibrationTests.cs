using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §2.1 — the calibration table, and the three-step <c>MeasureMdw</c> that consults it.
/// </summary>
/// <remarks>
/// <para>
/// <b>One pixel here is every column in the sheet.</b> §2.1 says so and it is why the table exists
/// at all: the same formula that gives Excel's Calibri 11 an MDW of 7 gives the metric substitute
/// Rendlio actually draws — Carlito 11 — an MDW of 8, because GDI hinted where HarfBuzz does not.
/// That gap is not hypothetical here; it is measured in this repo, by
/// <c>Rendlio.Text.Tests.MaxDigitWidthTests</c>, and it is reproduced below so that a change which
/// closed the table would fail with the number that made it necessary in the message.
/// </para>
/// <para>
/// The row's value is read out of FS-03 rather than duplicated, on the same terms as
/// <see cref="LayoutConstantsTests"/>: it is a measurement of Excel's behaviour, and a measurement
/// nudged to make a fixture pass is the exact failure CONTRIBUTING.md's first hard rule forbids.
/// </para>
/// </remarks>
public sealed class MdwCalibrationTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";
    private const string ProbeRecord = "docs/internal/oracle-probes/FS-03-open-1-mdw.md";

    /// <summary>
    /// The MDW FS-06 §4's formula yields for Carlito 11 — the face a Calibri workbook actually
    /// resolves to. Pinned in <c>MaxDigitWidthTests.The_ceiling_is_the_only_rounding</c>, quoted
    /// here as the number the calibration table exists to override.
    /// </summary>
    private const int MeasuredCarlitoElevenMdwPx = 8;

    [Fact]
    public void The_table_is_exactly_the_rows_FS03_prints()
    {
        // The census, and the successor to the one-row assertion this test used to make. That
        // assertion's job was to make an invented row impossible before OPEN-1's rig had reported;
        // the rig reported on 2026-11-28, so the job passes to a double entry — §2.1 prints the
        // whole 126-row table and this parses it back out, so a row that moves in code and not in
        // the FS (or the other way) fails here with the family and the size in the message.
        //
        // Parsed rather than restated on purpose. A third copy of the numbers in this file would
        // make the FS and the code agree with *it* instead of with each other, and would pass a
        // transcription error straight through.
        List<(string Family, double SizePt, bool Bold, int MdwPx)> stated = [];

        foreach (Match row in Regex.Matches(
            Section(Fs03, "### 2.1 ", "### 2.2 "),
            @"^\| (?<family>[A-Za-z ]+) \| (?<slope>regular|bold) \| (?<px>[0-9]+(?: \| [0-9]+)*) \|$",
            RegexOptions.Multiline))
        {
            int[] pixels = [.. row.Groups["px"].Value
                .Split(" | ")
                .Select(static cell => int.Parse(cell, System.Globalization.CultureInfo.InvariantCulture))];

            pixels.Length.ShouldBe(
                CalibratedSizesPt.Length,
                $"FS-03 §2.1's {row.Groups["family"].Value} row must state one MDW per calibrated size.");

            for (int i = 0; i < pixels.Length; i++)
            {
                stated.Add((
                    row.Groups["family"].Value,
                    CalibratedSizesPt[i],
                    row.Groups["slope"].Value == "bold",
                    pixels[i]));
            }
        }

        stated.Count.ShouldBe(
            126,
            "FS-03 §2.1's calibration table is nine families at seven sizes in two slopes; a row or "
            + "a column that stopped matching the pattern would silently shrink this census instead "
            + "of failing it.");

        MdwCalibration.Rows
            .Select(static row => (row.Family, row.SizePt, row.Bold, row.MdwPx))
            .ShouldBe(stated, ignoreOrder: true);

        // No italic row, at all: OPEN-1's discovery task named the bold variants, the sweep measured
        // no italic face, and an italic Normal font therefore takes §2.1 step 3.
        MdwCalibration.Rows.ShouldAllBe(static row => !row.Italic);

        // And the row every worked example downstream is built on is in it, unchanged.
        stated.ShouldContain(("Calibri", 11.0, false, 7));
    }

    /// <summary>
    /// The sizes FS-03 §2.1's calibration table states, in the order its columns state them. Read
    /// out of the FS's own header row rather than declared here, so a column added or reordered
    /// there moves this with it instead of silently mis-keying every row of the census above.
    /// </summary>
    private static readonly double[] CalibratedSizesPt =
    [
        .. Regex
            .Matches(Section(Fs03, "### 2.1 ", "### 2.2 "), @"\| ([0-9]+) pt ")
            .Select(static match =>
                double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)),
    ];

    [Fact]
    public void Every_calibrated_row_cites_where_its_number_came_from()
    {
        // A calibration constant with no provenance is indistinguishable from one tuned to make a
        // width come out right, and the widths in this module are exactly the kind that invite it.
        // Enforced as a property of the table so it holds for the rows OPEN-1 adds too.
        foreach (MdwCalibration.Row row in MdwCalibration.Rows)
        {
            row.Evidence.Trim().ShouldNotBeEmpty(row.Family);
            row.MdwPx.ShouldBeGreaterThanOrEqualTo(1, row.Family);
            row.SizePt.ShouldBeGreaterThan(0.0, row.Family);
        }
    }

    [Fact]
    public void The_table_is_keyed_on_the_requested_family_not_the_face_that_will_be_drawn()
    {
        // The reading decision §2.1 leaves to be inferred, made falsifiable. A Calibri workbook on
        // a machine with no Calibri resolves to Carlito, so the two readings give different
        // answers on the same input — and the difference is not a rounding, it is 7 versus 8, which
        // is 75 px versus 86 for the FS's own worked-example column.
        //
        // The rig settled which way Excel goes, and it goes the other way: given ONE stored width
        // of 10.69140625 Excel reports 59.5714 pt while the Normal record names Calibri and 64.2857
        // pt for the same bytes with the name changed to one the machine cannot resolve. So Excel
        // re-runs §2.2 on open against the face it resolved, and Rendlio deliberately does not —
        // FS-00 §3 R4 makes the IR a pure function of (model, options), and this is the assertion
        // that says so out loud rather than leaving it to be inferred a second time.
        ResolvedFont calibriOnCarlito = Font(requested: "Calibri", used: "Carlito");

        SheetGridBuilder.MeasureMdw(calibriOnCarlito, 11.0).ShouldBe(
            7,
            "the calibrated row keys on ResolvedFont.Requested.Family, so a substituted face still "
            + "gets Excel's own MDW — and every column width stays a function of the file rather "
            + "than of the host's font inventory (FS-00 §3 R4).");

        // The control: the same physical bytes, requested under their own name, are NOT calibrated
        // and fall through to §2.1 step 3's measurement. Without this the assertion above would
        // also pass on an implementation that had simply hard-coded 7.
        SheetGridBuilder.MeasureMdw(Font(requested: "Carlito", used: "Carlito"), 11.0)
            .ShouldBe(MeasuredCarlitoElevenMdwPx);

        // And the gap the table exists to bridge is the one FS-03 §2.1 warns about in prose.
        Section(Fs03, "### 2.1 ", "### 2.2 ").ShouldContain(
            "Hinting differences between GDI (what Excel measured with) and unhinted HarfBuzz "
            + "metrics can shift MDW by ±1 px");

        // FS-06 §3's metric substitution is what makes Calibri arrive as Carlito at all, so the
        // scenario above is the ordinary case rather than a contrived one.
        RepoPaths.Text(Fs06).ShouldContain("Carlito");
    }

    [Theory]
    [InlineData("calibri")]
    [InlineData("CALIBRI")]
    [InlineData("CaLiBrI")]
    public void The_family_fold_is_ordinal_and_case_insensitive(string family) =>
        SheetGridBuilder.MeasureMdw(Font(requested: family, used: "Carlito"), 11.0).ShouldBe(7);

    [Theory]

    // Inside the calibrated band, each size is its own reading and the neighbours are not it: the
    // sweep measured Calibri at 12 pt as 8 px where step 3 measures Carlito at 9.
    [InlineData(10.0, 7)]
    [InlineData(12.0, 8)]

    // Outside 8..14 pt there is no row and step 3 answers, over the face that will be drawn. These
    // two are the boundary: 7 pt is one below the table and 15 pt one above, and Carlito measures
    // 5 and 11 there. Without them the assertion above would also pass on a table that had been
    // quietly extrapolated past the sizes the rig ran.
    [InlineData(7.0, 5)]
    [InlineData(15.0, 11)]

    // A size the rig cannot have measured, because Excel's own font-size control does not offer it.
    // Step 3, again: FS-03 §1's EPS is a tolerance for representation, not a nearest-row search.
    [InlineData(11.5, 8)]

    // Within EPS of 11 is 11: the size is a double off an xsd:double attribute, and a hashed key
    // would turn one representation step into the whole ±1 px cliff.
    [InlineData(11.0 + 1e-12, 7)]
    [InlineData(11.0 - 1e-12, 7)]
    public void The_size_is_matched_within_the_modules_own_tolerance(double sizePt, int expected) =>
        SheetGridBuilder.MeasureMdw(Font(requested: "Calibri", used: "Carlito"), sizePt).ShouldBe(expected);

    [Fact]
    public void A_bold_Calibri_is_calibrated_and_an_italic_one_is_not()
    {
        // §2.1 step 2's key is a four-tuple, and the sweep filled two of its four slopes. The bold
        // row is now a reading — Excel measures Calibri's bold digits at the same advance as its
        // regular ones, which is what a tabular-figures design does and is why this assertion looks
        // like the regular one.
        SheetGridBuilder.MeasureMdw(Font("Calibri", "Carlito", bold: true), 11.0).ShouldBe(7);

        // Italic is not, and must keep taking step 3's measurement of the face that will be drawn.
        // This is the guard on the thing the table is most exposed to: an italic row interpolated
        // from the regular one would be an invented Excel measurement, and it would be invisible.
        SheetGridBuilder.MeasureMdw(Font("Calibri", "Carlito", italic: true), 11.0)
            .ShouldBe(MeasuredCarlitoElevenMdwPx);

        RepoPaths.Text(Fs03).ShouldContain(
            "An **italic** Normal font, a size **outside 8–14 pt**, and a family not listed all take "
            + "step 3",
            customMessage: "FS-03 §2.1 states what the table deliberately does not cover; a row "
                + "added outside that is an invented measurement.");
    }

    [Fact]
    public void An_uncalibrated_font_is_measured_by_FS06_and_floored_at_one_pixel()
    {
        // §2.1 step 3 is `MDW = max(1, Ceiling(max(advPx)))`, and the max(1, …) is FS-03's own:
        // FontMeasurement.MeasureMaxDigitWidthPx states and returns the ceiling alone. Zero is
        // reachable — a face whose digit advances are zero — and it would divide by zero in §2.2's
        // Truncate(128 / MDW), so this is the line that stops it.
        ResolvedFont zeroAdvance = Font("Nothing At All", "Nothing At All", bytes: ZeroAdvanceFace.Build());

        FontMeasurement.MeasureMaxDigitWidthPx(zeroAdvance, 11.0).ShouldBe(
            0, "the face has to actually measure zero, or the floor below is not being exercised.");
        SheetGridBuilder.MeasureMdw(zeroAdvance, 11.0).ShouldBe(1);

        // At every size, since the ceiling of zero is zero however large the size gets.
        foreach (double sizePt in (double[])[1.0, 11.0, 72.0, 400.0])
        {
            SheetGridBuilder.MeasureMdw(zeroAdvance, sizePt).ShouldBe(1);
        }

        Section(Fs03, "### 2.1 ", "### 2.2 ").ShouldContain("`MDW = max(1, Ceiling(max(advPx)))`");
    }

    [Fact]
    public void The_bundled_faces_all_measure_at_least_one_pixel_through_the_seam()
    {
        // The ordinary path, over every face the engine can actually resolve to (FS-06 §2's eight)
        // at the sizes the corpus is full of. None of them needs the floor, which is the point: the
        // floor is for the pathological face, and the ordinary ones must reach step 3's measurement
        // unchanged rather than being clamped by it.
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            ResolvedFont resolved = Font(face.Family, face.Family, face.Bold, face.Italic, face.ReadBytes());

            foreach (double sizePt in (double[])[6.0, 8.0, 10.0, 11.0, 12.0, 18.0, 24.0])
            {
                SheetGridBuilder.MeasureMdw(resolved, sizePt).ShouldBe(
                    FontMeasurement.MeasureMaxDigitWidthPx(resolved, sizePt),
                    $"{face.Family} bold={face.Bold} italic={face.Italic} at {sizePt} pt");
            }
        }
    }

    [Fact]
    public void The_probe_record_carries_the_readings_the_table_rests_on()
    {
        // Every row of the table is a rig reading, and the readings live in one file. The three
        // things that have to agree — §2.1's table, MdwCalibration.Rows, and §4 of the record — are
        // held pairwise: the census above holds the first two to each other, and this holds the
        // third to both, so a row cannot move anywhere without its evidence moving with it.
        string probe = RepoPaths.Text(ProbeRecord);

        // Every family the table calibrates has to appear in the record, which is where its seven
        // numbers were read. Taken from the table rather than listed, so a family added to one and
        // not the other fails here rather than going unnoticed.
        foreach (string family in MdwCalibration.Rows.Select(static row => row.Family).Distinct())
        {
            probe.ShouldContain(family, customMessage: $"the record has to carry {family}'s readings.");
        }

        // And the record has to say what the code does with them, or a later rig operator is
        // comparing readings against nothing.
        probe.ShouldContain(nameof(MdwCalibration));
        probe.ShouldContain("OPEN-1");

        // The row is resolved, and FS-03's table is where that is recorded. The date is in the
        // assertion because a resolution with no date is not one: the record states the Excel build
        // and the rig it ran on for that day, and the two are read together or neither means
        // anything.
        Regex.IsMatch(
                RepoPaths.Text(Fs03),
                @"^\| OPEN-1 \| \*\*Resolved 2026-11-28\.\*\* MDW calibration for non-Calibri Normal fonts",
                RegexOptions.Multiline)
            .ShouldBeTrue("FS-03's OPEN-1 row records the resolution; the record below is its evidence.");

        probe.ShouldContain("16.0.20326.20132");
    }

    [Fact]
    public void The_probe_record_states_the_126_readings_the_table_transcribes()
    {
        // The third side of the triangle, and the one nothing held. §2.1's printed table and
        // MdwCalibration.Rows are pinned to each other by the census above; §4 of the record — the
        // rig's own readings, and the only place any of these numbers came from — was checked for
        // the nine family *names* and not for a single pixel, so a digit mistyped on the way out of
        // the rig and into either of the other two was caught by eye and by eye only once.
        //
        // A table whose entire authority is "these are measurements, and here is the run that took
        // them" cannot leave the run's record out of the machine's reach.
        string section = Section(ProbeRecord, "## 4. The table", "## 5. ");

        section.ShouldContain(
            "Sizes are 8, 9, 10, 11, 12, 13, 14 pt in that order throughout.",
            customMessage: "§4's nine tables carry no size header of their own — this sentence is "
                + "what keys their seven columns, so the parse below rests on it.");

        List<Reading> readings = ProbeRecordReadings();

        readings.Count.ShouldBe(
            126,
            "§4 is nine families at seven sizes in two slopes; a table that stopped matching the "
            + "row pattern would silently shrink this census instead of failing it.");

        MdwCalibration.Rows
            .Select(static row => (row.Family, row.SizePt, row.Bold, row.MdwPx))
            .ShouldBe(
                readings.Select(static reading =>
                    (reading.Family, reading.SizePt, reading.Bold, reading.NinetySixDpiPx)),
                ignoreOrder: true);
    }

    [Fact]
    public void The_probe_records_step_3_column_is_what_the_engine_still_measures()
    {
        // §4's Δ column is the whole argument for the table's existence: it is the distance between
        // what Excel measured and what this engine measures unaided, and "49 of the 126 cells move"
        // is the sentence that made a nine-family sweep worth running rather than OPEN-1's four.
        // Both were arithmetic done by hand, once, by two readers.
        //
        // Here the middle column is re-measured — over the very faces §4 names, through the very
        // method §2.1 step 3 calls — so the record cannot quietly stop being true about this tree.
        // It is the bundled faces that make it possible: all five substitutes §4 names ship in
        // FS-06 §2's set, so nothing here depends on the rig or on a font the box happens to have.
        List<Reading> readings = ProbeRecordReadings();
        readings.Count.ShouldBe(126);

        foreach (Reading reading in readings)
        {
            string what =
                $"{reading.Family} {reading.SizePt} pt bold={reading.Bold}, over {reading.StepThreeFace}";

            FontMeasurement.MeasureMaxDigitWidthPx(SubstituteFace(reading), reading.SizePt)
                .ShouldBe(reading.StepThreePx, what);

            (reading.NinetySixDpiPx - reading.StepThreePx).ShouldBe(
                reading.DeltaPx,
                customMessage: $"§4's Δ is (96-dpi reading − step 3) and it says so; {what}");
        }

        // And §4.10's two cardinals, which are the record's own summary of the column above and are
        // stated in prose that no gate reached.
        readings.Count(static reading => reading.DeltaPx != 0).ShouldBe(49);
        Section(ProbeRecord, "### 4.10 ", "## 5. ").ShouldContain("**49 of the 126 cells move**");

        (string Family, bool Bold)[] unchanged =
        [
            .. readings
                .GroupBy(static reading => (reading.Family, reading.Bold))
                .Where(static pair => pair.All(static reading => reading.DeltaPx == 0))
                .Select(static pair => pair.Key)
                .OrderBy(static key => key.Family, StringComparer.Ordinal),
        ];

        unchanged.ShouldBe(
            [("Times New Roman", true)],
            customMessage: "§4.10 calls this the control that says the other seventeen (family, "
                + "slope) pairs are measuring something real rather than an artefact.");

        Section(ProbeRecord, "### 4.10 ", "## 5. ").ShouldContain(
            "Only **one** of the eighteen (family, slope) pairs is unchanged end to end: Times New "
            + "Roman bold");
    }

    [Fact]
    public void Every_calibrated_row_is_reached_through_the_seam_for_its_own_family()
    {
        // The census holds the table as data. This holds it as behaviour, which is a different
        // claim: before the rig reported, exactly one tuple had ever crossed SheetGridBuilder's
        // seam, so the lookup has never been exercised at a size other than 11, for a bold key, or
        // for a family whose name carries a space — and four of the nine carry one.
        List<string> discriminating = [];

        foreach (MdwCalibration.Row row in MdwCalibration.Rows)
        {
            string what = $"{row.Family} {row.SizePt} pt bold={row.Bold}";
            ResolvedFont asked = Font(requested: row.Family, used: "Carlito", bold: row.Bold);

            SheetGridBuilder.MeasureMdw(asked, row.SizePt).ShouldBe(row.MdwPx, what);

            // The control that stops the assertion above from passing on a table nobody consults.
            // The same request under a name the table cannot hold falls through to §2.1 step 3 over
            // the face that will actually be drawn, so wherever the two answers differ the
            // assertion above is reading the table rather than coinciding with the measurement.
            int measured = SheetGridBuilder.MeasureMdw(
                Font(requested: row.Family + " Nonesuch", used: "Carlito", bold: row.Bold),
                row.SizePt);

            measured.ShouldBe(
                Math.Max(1, FontMeasurement.MeasureMaxDigitWidthPx(asked, row.SizePt)),
                what);

            if (measured != row.MdwPx)
            {
                discriminating.Add(row.Family);
            }
        }

        discriminating.Distinct().OrderBy(static family => family, StringComparer.Ordinal).ShouldBe(
            MdwCalibration.Rows
                .Select(static row => row.Family)
                .Distinct()
                .OrderBy(static family => family, StringComparer.Ordinal),
            customMessage: "every family needs at least one size where Excel's reading and this "
                + "engine's own measurement disagree, or that family's fourteen rows could be "
                + "deleted outright with the assertions above still green.");
    }

    [Fact]
    public void The_acceptance_sheets_column_A_fits_its_page_on_the_Arial_11_row()
    {
        // RE-1158's acceptance, held as arithmetic instead of as a report. The workbook it names is
        // a third-party template and is not committed (licence; RE-1156 is the filed item for a
        // protected home), so what is pinned is the sheet's own column spec, read out of its parts
        // and recorded beside the rig's reading in the internal test notes §2:
        //
        //   About   xl/worksheets/sheet2.xml  <col min="1" max="1" width="87" customWidth="1"/>
        //   Normal  xl/styles.xml fonts[0]    Arial, sz 11, non-italic (cellStyleXfs[0] → fontId 0)
        //   Excel   ColumnWidth 86.36 chars, Width 522 pt; body 540 pt (Letter 612, margins 36/36)
        //
        // Before OPEN-1's sweep this column was laid out from §2.1 step 3's measurement of the face
        // that would be drawn — 9 px for the real Arial on the operator's box — and the sheet
        // overflowed the page at 587 pt. The row the rig measured is 8 px, and 8 px is Excel's 522.
        SheetGrid grid = SheetGridBuilder.Build(
            AcceptanceSheet(),
            new CellRange(new CellRef(1, 1), new CellRef(1, 1)),
            Font(requested: "Arial", used: "Liberation Sans"),
            AcceptanceNormalSizePt,
            new ReportBuilder(WarningMessageTable.Empty));

        grid.MdwPx.ShouldBe(
            8, "the Arial 11 row of §2.1 step 2's table is the one this sheet's Normal font asks for");
        grid.Cols.ShouldHaveSingleItem().WidthPt.ShouldBe(
            ExcelAcceptanceColumnAWidthPt,
            customMessage: "Excel prints this column at 522 pt and the rig read it there; a table "
                + "row that moved would move this sheet with it.");
        grid.Cols[0].WidthPt.ShouldBeLessThan(
            AcceptanceBodyWidthPt,
            customMessage: "the acceptance is that column A fits the body of the page Excel prints "
                + "it on, not merely that it is 522 pt.");

        // The arm that says why the row is load-bearing rather than decorative: the same stored
        // width under the MDW the miss path produced does not fit, and misses by the 587 pt the
        // operator's report measured. Same formula, one pixel apart (§2.1's own ±1 px warning).
        double missPath = GridMath.PointsFromPixels(
            GridMath.PixelsFromCharacters(AcceptanceColumnAWidthChars, mdwPx: 9));

        missPath.ShouldBe(587.25);
        missPath.ShouldBeGreaterThan(AcceptanceBodyWidthPt);
    }

    /// <summary>The acceptance sheet's Normal size — <c>xl/styles.xml</c> <c>fonts[0]/sz/@val</c>.</summary>
    private const double AcceptanceNormalSizePt = 11.0;

    /// <summary>The acceptance sheet's column A, in stored character units.</summary>
    private const double AcceptanceColumnAWidthChars = 87.0;

    /// <summary>
    /// What Excel itself prints that column at, read on the rig (<c>Range.Width</c>, 2026-11-28).
    /// </summary>
    private const double ExcelAcceptanceColumnAWidthPt = 522.0;

    /// <summary>
    /// The body of the page Excel prints it on: Letter 612 pt less the sheet's own 36 pt side
    /// margins, read on the rig with the width above.
    /// </summary>
    private const double AcceptanceBodyWidthPt = 540.0;

    /// <summary>
    /// The acceptance sheet reduced to what FS-03 §2 reads: one column span stating the width the
    /// workbook stores for column A, and one row stating nothing.
    /// </summary>
    /// <returns>The sheet.</returns>
    private static Sheet AcceptanceSheet() => new(
        Index: 0,
        SheetId: 1,
        Name: "About",
        SheetKind.Worksheet,
        SheetVisibility.Visible,
        RightToLeft: false,
        new SheetFormat(
            DefaultRowHeightPt: 12.45,
            CustomHeight: false,
            BaseColumnWidth: null,
            DefaultColumnWidthChars: 9.0,
            ZeroHeight: false),
        [new ColumnSpan(
            1, 1, AcceptanceColumnAWidthChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
        [new Row(
            1,
            HeightPt: null,
            Hidden: false,
            CustomHeight: false,
            StyleXf: 0,
            CustomFormat: false,
            OutlineLevel: 0,
            Cells: [])],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        SheetDetections.None,
        Drawings: []);

    [Fact]
    public void Nothing_in_the_tree_still_says_the_calibration_table_is_one_row()
    {
        // OPEN-1's rig turned one row into 126, and every sentence in the tree that counted the
        // table counted it at one. Two sweeps have already gone after that class on this change —
        // the first found "the single row" and fixed five sites, the second reported the class
        // clear — and both matched a phrase where the claim is a pattern, so "the one calibrated
        // row" and "one M1 row" walked straight through both.
        //
        // A test rather than a grep because the sentences are load-bearing: each one tells a reader
        // why a committed expectation is the number it is, and a reader who believes it goes
        // looking for a table with one row in it.
        Regex.IsMatch("MDW 7 is the one calibrated row", TableIsOneRow).ShouldBeTrue(
            "the pattern's own file is excluded from the sweep below, so without this a broken "
            + "pattern and a clean tree are the same green.");
        Regex.IsMatch("is one row of the calibration table FS-03 §2.1 step 2 states", TableIsOneRow)
            .ShouldBeFalse("the corrected shape must pass, or the fix cannot be written.");

        List<string> stale = [];

        foreach (string path in ProseFiles())
        {
            string text = System.IO.File.ReadAllText(path);

            // Flattened rather than read line by line: prose and comment wrapping puts a newline in
            // the middle of a sentence, which is how a sweep of this very class has already been
            // defeated in this repo. Newlines become spaces one for one, so the offsets still index
            // the original and the line number below is the real one.
            string flattened = text.Replace('\r', ' ').Replace('\n', ' ');

            foreach (Match match in Regex.Matches(flattened, TableIsOneRow))
            {
                int line = text.Take(match.Index).Count(static character => character == '\n') + 1;
                stale.Add($"{RepoPaths.Relative(path)}:{line}: {match.Value}");
            }
        }

        stale.ShouldBeEmpty(
            $"FS-03 §2.1 step 2's table holds {MdwCalibration.Rows.Count} rows since OPEN-1's sweep. "
            + "Every line below still describes it as one; the shape a corrected sentence takes is "
            + "spec/fixtures/LAY/col-width-mdw/README.md's \"is one row of the calibration table "
            + "FS-03 §2.1 step 2 states\"."
            + Environment.NewLine
            + string.Join(Environment.NewLine, stale));
    }

    [Fact]
    public void No_prose_file_repeats_a_wording_that_called_FS03_OPEN_1_unanswered()
    {
        // The other sentence the rig run falsified, and one the pattern above cannot see: OPEN-1 is
        // resolved, so a file that still calls it open sends a reader off to wait for a measurement
        // that has already been taken. It survived in a file this branch had itself rewritten.
        //
        // Literal wordings rather than a pattern, in the shape
        // tests/Rendlio.Cli.Tests/LicencePackagingWiringTests.cs uses for the same kind of claim:
        // "this is still open" has no bounded phrasing, and a regex loose enough to reach every
        // paraphrase would report a green that means less than this one does. What this holds is
        // narrow and says so — that the two sentences the tree actually carried do not come back,
        // which is what a replay can do to them, since the side of a conflict they sit on is the
        // side that predates the sweep.
        Section(Fs03, "| OPEN-1 |", "| OPEN-2 |")
            .Contains("**Resolved", StringComparison.Ordinal)
            .ShouldBeTrue(
                "the premise of the sweep below: FS-03's own row is what makes the wordings false. "
                + "If OPEN-1 is ever reopened they become true again and this test is what to "
                + "delete.");

        List<string> stale = [];

        foreach (string path in ProseFiles())
        {
            string flattened = System.IO.File.ReadAllText(path)
                .Replace('\r', ' ')
                .Replace('\n', ' ');

            stale.AddRange(OpenOneUnanswered
                .Where(claim => flattened.Contains(claim, StringComparison.Ordinal))
                .Select(claim => $"{RepoPaths.Relative(path)}: {claim}"));
        }

        stale.ShouldBeEmpty(
            "FS-03 OPEN-1 was resolved by the sweep this table came from, and the rig's readings "
            + "are §2.1 step 2's table. Every line below still describes that measurement as one "
            + "the rig has yet to take."
            + Environment.NewLine
            + string.Join(Environment.NewLine, stale));
    }

    [Fact]
    public void No_prose_file_still_says_W5001_names_column_widths_as_drifting()
    {
        // The third sentence-class this table falsified at a distance, and the only one of the
        // three without a guard — which is why a sweep that went looking for it still left a
        // copy standing in a normative FS. W5001 stopped promising drifted column widths on
        // 2026-11-28: for a family §2.1's table holds, the grid is Excel's own reading and the
        // substitute's advances do not reach it.
        //
        // Every wording below sits on a line this branch does not otherwise touch, so each one
        // is reachable again by a replay taking the side of a conflict that predates the
        // change — which is exactly how the FS-06 copy outlived two sweeps.
        //
        // Literal wordings rather than a pattern, for the reason OpenOneUnanswered gives: a
        // true sentence about drift has no bounded phrasing, and a regex loose enough to reach
        // every paraphrase would report a green meaning less than this one does.
        Section(Fs06, "| W5001 |", "| W5002 |")
            .Contains("column widths follow Excel's own metrics", StringComparison.Ordinal)
            .ShouldBeTrue(
                "the premise of the sweep below: FS-06 §7's own template is what makes these "
                + "wordings false. If W5001 ever goes back to promising drift, they become "
                + "true again and this test is what to delete.");

        List<string> stale = [];

        foreach (string path in ProseFiles())
        {
            string flattened = System.IO.File.ReadAllText(path)
                .Replace('\r', ' ')
                .Replace('\n', ' ');

            stale.AddRange(W5001NamesDriftingWidths
                .Where(claim => flattened.Contains(claim, StringComparison.Ordinal))
                .Select(claim => $"{RepoPaths.Relative(path)}: {claim}"));
        }

        stale.ShouldBeEmpty(
            "W5001 names drifting glyph shapes and line breaks, and says column widths follow "
            + "Excel's own metrics where FS-03 §2.1's table has measured them. Every line "
            + "below still describes it as the warning that promised drifting column widths."
            + Environment.NewLine
            + string.Join(Environment.NewLine, stale));
    }

    /// <summary>
    /// The wordings that called FS-03 OPEN-1 unanswered, one per sentence the tree carried. Both
    /// are <c>spec/fixtures/LAY/col-width-mdw/README.md</c>'s, the fixture whose whole subject is
    /// the constant the sweep measured — which is why the claim outlived the rig run there and not
    /// anywhere else.
    /// </summary>
    private static readonly string[] OpenOneUnanswered =
    [
        "FS-03 OPEN-1 is open",
        "What the rig has to collect to close that",
    ];

    /// <summary>
    /// The wordings that described W5001 as the warning promising drifted column widths — one
    /// per sentence the tree carried before the message changed on 2026-11-28. Four are from
    /// the sweep that changed it (FS-06 §3 and §3.1, <c>TXT/resolve-aptos</c>'s README and
    /// <c>FontResolver.MetricSubstitutionDetail</c>); the fifth is FS-06 OPEN-20's, which that
    /// sweep missed because the row carrying it needed no edit to become false.
    /// </summary>
    private static readonly string[] W5001NamesDriftingWidths =
    [
        "the harm W5001 names (column widths and line breaks drifting)",
        "that column widths and line breaks \"will drift from",
        "states that column widths and line breaks may drift",
        "that widths and breaks will drift",
        "so column widths and line breaks may drift",
    ];

    /// <summary>
    /// The claim class OPEN-1's sweep falsified everywhere at once: <b>that FS-03 §2.1 step 2's
    /// table is one row</b>. Anchored on the quantifier, then one of the table's own words, then
    /// the noun, in that order — which is what leaves the two shapes a <em>corrected</em> sentence
    /// takes alone, since both of those put the noun first.
    /// </summary>
    private const string TableIsOneRow =
        @"\b(?:one|single|only)\b[^.\n]{0,20}\b(?:calibrated|calibration|M1)\b[^.\n]{0,10}\brow\b";

    /// <summary>This file, which has to spell out the phrase it forbids everywhere else.</summary>
    private const string SweepExcludes = "MdwCalibrationTests.cs";

    /// <summary>
    /// Every file in the tree that carries prose about the engine. Markdown, C# and project files
    /// only — goldens and workbooks are machine-written and hold no sentences — and
    /// <c>docs/internal/</c> is excluded on purpose: those are dated records of what was true when
    /// they were written, not claims about this tree.
    /// </summary>
    /// <returns>Absolute paths, in a stable order.</returns>
    private static string[] ProseFiles()
    {
        HashSet<string> extensions = new(
            [".md", ".cs", ".csproj", ".ps1"], StringComparer.OrdinalIgnoreCase);
        List<string> files = [];

        foreach (string root in (string[])["spec", "src", "tests", "tools", "docs/FS", "docs/adr"])
        {
            string directory = RepoPaths.File(root);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            files.AddRange(Directory
                .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Where(path =>
                    extensions.Contains(Path.GetExtension(path))
                    && !path.Contains(
                        $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                        StringComparison.Ordinal)
                    && !path.Contains(
                        $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
                        StringComparison.Ordinal)
                    && !string.Equals(Path.GetFileName(path), SweepExcludes, StringComparison.Ordinal)));
        }

        files.Count.ShouldBeGreaterThan(
            1000, "the sweep has to reach the tree, not an empty enumeration.");

        return [.. files.Order(StringComparer.Ordinal)];
    }

    /// <summary>One cell of §4 of the probe record: one family, one slope, one size.</summary>
    /// <param name="Family">The family the rig measured, from the section heading.</param>
    /// <param name="StepThreeFace">The face §2.1 step 3 measures instead, from the column header.</param>
    /// <param name="SizePt">The size, keyed by column position.</param>
    /// <param name="Bold">Whether the row is the bold one.</param>
    /// <param name="NinetySixDpiPx">Excel's MDW at 96 dpi — the number the table transcribes.</param>
    /// <param name="StepThreePx">What unhinted HarfBuzz measures over <paramref name="StepThreeFace"/>.</param>
    /// <param name="DeltaPx">The record's own Δ, which it states as the first minus the second.</param>
    private sealed record Reading(
        string Family,
        string StepThreeFace,
        double SizePt,
        bool Bold,
        int NinetySixDpiPx,
        int StepThreePx,
        int DeltaPx);

    /// <summary>Parses §4's nine tables out of the probe record.</summary>
    /// <returns>One entry per (family, slope, size).</returns>
    private static List<Reading> ProbeRecordReadings()
    {
        string section = Section(ProbeRecord, "## 4. The table", "## 5. ");
        List<Reading> readings = [];

        foreach (Match block in Regex.Matches(
            section,
            @"^### 4\.[0-9]+ (?<family>[^—\r\n]+?) — (?<body>.*?)(?=^### |\z)",
            RegexOptions.Multiline | RegexOptions.Singleline))
        {
            string family = block.Groups["family"].Value;
            string body = block.Groups["body"].Value;

            Match face = Regex.Match(body, @"\| step 3 \((?<face>[^)]+)\) \|");
            face.Success.ShouldBeTrue(
                $"§4's {family} table has to name the face step 3 measures, in its own header.");

            foreach (Match row in Regex.Matches(
                body,
                @"^\| (?<slope>regular|bold) \| (?<dpi96>[^|]+) \| [^|]+ \| (?<step3>[^|]+) \| (?<delta>[^|]+) \|",
                RegexOptions.Multiline))
            {
                int[] ninetySix = Cells(row.Groups["dpi96"].Value);
                int[] stepThree = Cells(row.Groups["step3"].Value);
                int[] delta = Cells(row.Groups["delta"].Value);

                foreach (int[] cells in (int[][])[ninetySix, stepThree, delta])
                {
                    cells.Length.ShouldBe(
                        CalibratedSizesPt.Length,
                        $"§4's {family} {row.Groups["slope"].Value} row must state one value per "
                        + "calibrated size in every column.");
                }

                for (int i = 0; i < CalibratedSizesPt.Length; i++)
                {
                    readings.Add(new Reading(
                        family,
                        face.Groups["face"].Value,
                        CalibratedSizesPt[i],
                        row.Groups["slope"].Value == "bold",
                        ninetySix[i],
                        stepThree[i],
                        delta[i]));
                }
            }
        }

        return readings;
    }

    /// <summary>Reads one cell of a §4 row: seven whole numbers, some emphasised, some signed.</summary>
    /// <param name="cell">The cell's markdown.</param>
    /// <returns>The numbers it states.</returns>
    private static int[] Cells(string cell) =>
    [
        .. cell
            .Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace('−', '-')
            .Replace("+", string.Empty, StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(static text => int.Parse(text, System.Globalization.CultureInfo.InvariantCulture)),
    ];

    /// <summary>The bundled face §4 names as what step 3 measures for a reading's family.</summary>
    /// <param name="reading">The reading.</param>
    /// <returns>A resolved font carrying that face's bytes.</returns>
    private static ResolvedFont SubstituteFace(Reading reading) => Font(
        requested: reading.Family,
        used: reading.StepThreeFace,
        bold: reading.Bold,
        bytes: SubstituteBytes.GetOrAdd(
            (reading.StepThreeFace, reading.Bold),
            static key => BundledFonts.Faces
                .Single(face => face.Family == key.Family && face.Bold == key.Bold && !face.Italic)
                .ReadBytes()));

    /// <summary>The substitute faces, read once each rather than 126 times.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Family, bool Bold), byte[]>
        SubstituteBytes = new();

    /// <summary>
    /// A resolved font, as FS-06 §1 would have produced it: a family the workbook asked for, a
    /// family that was actually found, and the bytes of the face that will be drawn.
    /// </summary>
    /// <param name="requested">The family the workbook's Normal font record names.</param>
    /// <param name="used">The family FS-06 §1 resolved to.</param>
    /// <param name="bold">Whether both are bold.</param>
    /// <param name="italic">Whether both are italic.</param>
    /// <param name="bytes">
    /// The face's bytes, or null for the Carlito face a Calibri workbook resolves to under FS-06 §3.
    /// </param>
    /// <returns>The resolved font.</returns>
    internal static ResolvedFont Font(
        string requested,
        string used,
        bool bold = false,
        bool italic = false,
        byte[]? bytes = null) => new(
        IrFontId: 0,
        Requested: new FontKey(requested, bold, italic),
        UsedFamily: used,
        UsedBold: bold,
        UsedItalic: italic,
        Source: FontSource.Bundled,
        SubstitutionReason: null,
        FontBytes: bytes ?? CarlitoRegular.Value,
        SourceSha256: string.Empty,
        Synthetic: SyntheticStyle.None);

    /// <summary>
    /// The bundled Carlito Regular, read once — the face FS-06 §3 substitutes for Calibri, and the
    /// one every measured expectation in this file is taken over.
    /// </summary>
    private static readonly Lazy<byte[]> CarlitoRegular = new(static () =>
        BundledFonts.Faces
            .Single(static face => face.Family == "Carlito" && !face.Bold && !face.Italic)
            .ReadBytes());

    private static string Section(string document, string from, string to)
    {
        string text = RepoPaths.Text(document);
        int start = text.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = text.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? text[start..] : text[start..end];
    }
}
