namespace Rendlio.Layout;

/// <summary>
/// FS-03 §2.1 step 2's built-in calibration table: the Maximum Digit Width, in whole 96-dpi pixels,
/// that <b>Excel</b> measured for a Normal font — used in preference to measuring the face ourselves.
/// </summary>
/// <remarks>
/// <para>
/// <b>This type is data.</b> Every row lives in <see cref="Rows"/> and nothing else in the module
/// knows a family name or a pixel count, so growing the table under OPEN-1 was an edit to the nine
/// <c>Add</c> lines <see cref="BuildRows"/> expands and never a change to any code path. That is
/// deliberate: OPEN-1's discovery task produced a list of measurements, and a list of measurements
/// should land as a list.
/// </para>
/// <para>
/// <b>Why a table at all.</b> §2.1 step 3 can measure any face — that is what
/// <c>FontMeasurement.MeasureMaxDigitWidthPx</c> is for — but it measures the <em>font's own
/// tables</em>, unhinted, while Excel measured through GDI with hinting on. §2.1 says the two can
/// differ by ±1 px, and one pixel of MDW moves every column in the sheet. The tree can show the gap
/// rather than assert it: Excel's MDW for Calibri 11 is 7 px (the row below, and the arithmetic
/// FS-03 §2.2's and §2.3's worked examples are built on), while the same formula over the metric
/// substitute Rendlio actually draws — Carlito 11 — yields 7.43359375 px, which ceils to <b>8</b>
/// (<c>MaxDigitWidthTests.The_ceiling_is_the_only_rounding</c>). Without this table the FS's own
/// worked example would not reproduce.
/// </para>
/// <para>
/// <b>The key is the font the workbook asked for, and Excel's is the face that gets drawn — the
/// two differ, and the difference is measured.</b> §2.1 leaves this to be inferred; the rig settled
/// it and settled it <em>against</em> the natural reading. Given one stored width of
/// <c>10.69140625</c>, Excel reports 59.5714 pt for it while the Normal font names Calibri and
/// 64.2857 pt for the same bytes with the name changed to a family the machine cannot resolve — so
/// Excel re-derives §2.2's <c>px(w)</c> on <em>open</em>, from whatever face it resolved, and a
/// workbook's printed column widths are a function of the reading machine's font inventory.
/// (the unpublished oracle-probe record <c>FS-03-open-1-mdw</c> §5.)
/// </para>
/// <para>
/// Rendlio keys on the requested family anyway, and that is a deliberate divergence rather than an
/// approximation of Excel: <b>FS-00 §3 R4</b> makes the IR a pure function of (model, options).
/// Keyed on the resolved face a Calibri workbook would get MDW 7 on a box with Calibri installed and
/// MDW 8 on one without, so every column width and every page break would move with the host — which
/// is exactly what Excel does and exactly what R4 forbids. The reader is told at the moment it can
/// matter: FS-06 §3's substitution warning says that the column grid follows the requested family's
/// Excel metrics while the glyphs are the substitute's.
/// </para>
/// <para>
/// <b>No row may be tuned to make a fixture pass.</b> §2.1's ±1 px note is precisely the temptation:
/// a width that comes out one pixel wrong can always be corrected by moving an MDW, and the
/// correction would be an invented Excel measurement — CONTRIBUTING.md's first hard rule, in the place it
/// is easiest to break. Every row below is a rig reading and moves only when the rig is re-run.
/// </para>
/// </remarks>
internal static class MdwCalibration
{
    /// <summary>
    /// One calibrated Normal font, keyed as FS-03 §2.1 step 2 keys it.
    /// </summary>
    /// <param name="Family">
    /// The family the workbook's Normal font record names — compared with
    /// <see cref="StringComparer.OrdinalIgnoreCase"/>, which is FS-06 §1's family fold and is
    /// culture-independent by construction (the Turkish dotted/dotless <c>i</c> is the pair a
    /// culture-aware comparer would fold differently).
    /// </param>
    /// <param name="SizePt">The size in points, matched within FS-03 §1's <c>EPS</c>.</param>
    /// <param name="Bold">Whether the calibrated font is bold.</param>
    /// <param name="Italic">Whether the calibrated font is italic.</param>
    /// <param name="MdwPx">Excel's Maximum Digit Width for it, in whole 96-dpi pixels.</param>
    /// <param name="Evidence">
    /// Where the number came from. Every row carries one and
    /// <c>MdwCalibrationTests.Every_calibrated_row_cites_where_its_number_came_from</c> enforces it:
    /// a calibration constant with no provenance is indistinguishable from a tuned one, which is the
    /// failure this table's remarks are about.
    /// </param>
    internal sealed record Row(
        string Family,
        double SizePt,
        bool Bold,
        bool Italic,
        int MdwPx,
        string Evidence);

    /// <summary>
    /// Where every row below came from. One string, because every row came from one run.
    /// </summary>
    private const string RigEvidence =
        "FS-03 OPEN-1's sweep, run on the FS-13 §2.1 rig (DEV-PC, Excel 16.0.20326.20132-CC) "
        + "on 2026-11-28 and recorded in the unpublished oracle-probe record FS-03-open-1-mdw §4. Desktop "
        + "Excel authored 126 workbooks, one per (family, size, slope), each with seven columns typed "
        + "to exact character widths; GDI was then shown to reproduce Excel's own reading on all 126 "
        + "(§3) and read again at the 96 dpi §2.1 defines MDW in (§4). Calibri 11 regular reproduces "
        + "§2.1 step 2's 7 px and Arial 10 regular reproduces the 7 px the compat report attributes "
        + "to Excel — the two controls that were known before the run.";

    /// <summary>
    /// The sizes each family's two rows are measured at, in the order the pixel arrays state them.
    /// </summary>
    /// <remarks>
    /// 8..14 pt is the band a Normal font is actually found in; OPEN-1's row names 10, 11 and 12 and
    /// the sweep covers the whole band because one workbook per cell is what a rig run costs.
    /// </remarks>
    private static readonly double[] CalibratedSizesPt = [8.0, 9.0, 10.0, 11.0, 12.0, 13.0, 14.0];

    /// <summary>
    /// The table. Every row is a rig reading; <b>no row is interpolated, and no size outside
    /// 8..14 pt and no italic slope is listed at all</b> — those take §2.1 step 3's own measurement,
    /// which is the honest answer for a cell the rig did not measure.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Laid out one line per family rather than one line per row so that it can be read against §4
    /// of the probe record, which prints the same nine families as the same nine pairs of seven
    /// numbers. A 126-line collection initialiser could not be checked against anything by eye, and
    /// by-eye is how a transcription error in a measured table is caught.
    /// </para>
    /// <para>
    /// Two shapes in here are readings and not typos, and both look like copy-paste in a diff.
    /// <b>Four families have a bold row identical to their regular one at all seven sizes</b> —
    /// Calibri, Aptos, Aptos Narrow and Arial, whose digits are tabular and whose bold face keeps
    /// the advance. The other five do not: Century Gothic agrees at six sizes of seven, Times New
    /// Roman at four, Segoe UI and Cambria at three, and Verdana at none. And <b>Aptos Narrow's
    /// seven numbers are Calibri's seven numbers</b>, regular and bold: it is Microsoft's metric
    /// heir to Calibri and Excel measures the two as one. Aptos proper is not — 8 px at 11 pt where
    /// Calibri is 7 — which is what makes that coincidence checkable rather than suspicious.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<Row> Rows { get; } = BuildRows();

    /// <summary>
    /// Expands the nine families' measured pixel arrays into the flat row list.
    /// </summary>
    /// <returns>The calibration table.</returns>
    private static List<Row> BuildRows()
    {
        List<Row> rows = new(2 * 7 * 9);

        //                        8   9  10  11  12  13  14 pt
        Add("Calibri", /*      */ [6, 6, 7, 7, 8, 9, 10], [6, 6, 7, 7, 8, 9, 10]);
        Add("Aptos", /*        */ [6, 6, 7, 8, 9, 9, 10], [6, 6, 7, 8, 9, 9, 10]);
        Add("Aptos Narrow", /* */ [6, 6, 7, 7, 8, 9, 10], [6, 6, 7, 7, 8, 9, 10]);
        Add("Arial", /*        */ [6, 7, 7, 8, 9, 9, 11], [6, 7, 7, 8, 9, 9, 11]);
        Add("Segoe UI", /*     */ [6, 6, 7, 8, 9, 9, 10], [6, 7, 7, 9, 9, 10, 11]);
        Add("Verdana", /*      */ [7, 8, 8, 10, 10, 11, 12], [8, 9, 9, 11, 11, 12, 14]);
        Add("Century Gothic", /**/ [6, 7, 7, 8, 9, 9, 11], [6, 7, 7, 8, 9, 10, 11]);
        Add("Times New Roman", /**/ [6, 6, 6, 7, 8, 9, 9], [6, 6, 7, 8, 8, 9, 10]);
        Add("Cambria", /*      */ [6, 7, 7, 8, 9, 9, 11], [7, 7, 8, 9, 9, 10, 11]);

        return rows;

        void Add(string family, int[] regular, int[] bold)
        {
            for (int i = 0; i < CalibratedSizesPt.Length; i++)
            {
                rows.Add(new Row(family, CalibratedSizesPt[i], Bold: false, Italic: false, regular[i], RigEvidence));
                rows.Add(new Row(family, CalibratedSizesPt[i], Bold: true, Italic: false, bold[i], RigEvidence));
            }
        }
    }

    /// <summary>
    /// Looks up a Normal font as §2.1 step 2 does.
    /// </summary>
    /// <remarks>
    /// A scan rather than a hash lookup, because the size is a <see langword="double"/> and the
    /// module compares those within FS-03 §1's <c>EPS</c> — a hashed key would make
    /// <c>11.000000000000002</c> miss, and a miss here is not a small error but the ±1 px cliff the
    /// type's remarks describe. The table is 126 rows and is consulted <b>once per sheet</b>, so the
    /// scan is a few hundred comparisons per workbook and is not on any path a cap meters.
    /// </remarks>
    /// <param name="family">The family the workbook's Normal font record names.</param>
    /// <param name="sizePt">The size that record states, in points.</param>
    /// <param name="bold">Whether it is bold.</param>
    /// <param name="italic">Whether it is italic.</param>
    /// <param name="mdwPx">Excel's MDW in whole pixels, when the tuple is calibrated.</param>
    /// <returns><see langword="true"/> when the table has a row for the tuple.</returns>
    internal static bool TryLookup(string family, double sizePt, bool bold, bool italic, out int mdwPx)
    {
        foreach (Row row in Rows)
        {
            if (row.Bold == bold
                && row.Italic == italic
                && Math.Abs(row.SizePt - sizePt) <= LayoutConstants.Eps
                && string.Equals(row.Family, family, StringComparison.OrdinalIgnoreCase))
            {
                mdwPx = row.MdwPx;
                return true;
            }
        }

        mdwPx = 0;
        return false;
    }
}
