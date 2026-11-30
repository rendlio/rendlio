using System.Text.RegularExpressions;
using Rendlio.Ir;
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
