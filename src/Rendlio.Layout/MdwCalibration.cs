namespace Rendlio.Layout;

/// <summary>
/// FS-03 §2.1 step 2's built-in calibration table: the Maximum Digit Width, in whole 96-dpi pixels,
/// that <b>Excel</b> measured for a Normal font — used in preference to measuring the face ourselves.
/// </summary>
/// <remarks>
/// <para>
/// <b>This type is data.</b> Every row lives in <see cref="Rows"/> and nothing else in the module
/// knows a family name or a pixel count, so growing the table under OPEN-1 is an edit to one
/// collection initialiser and never a change to any code path. That is deliberate: OPEN-1's
/// discovery task produces a list of measurements, and a list of measurements should land as a list.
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
/// <b>The key is the font the workbook asked for, not the face that will be drawn.</b> This is the
/// one reading decision in §2.1 the text leaves to be inferred, and it goes the way it does for two
/// reasons that point the same direction. The table records <em>Excel's</em> measurement, and Excel
/// measured the family named in <c>styles.xml</c> — §2.1 step 1 derives the tuple
/// <c>(family, size pt, bold, italic)</c> from the font record there, and only then hands step 3 the
/// resolved physical face to shape. And FS-00 §3 R4 makes the IR a pure function of (model,
/// options): keyed on the resolved face, a Calibri workbook would get MDW 7 on a box with Calibri
/// installed and MDW 8 on one without, so every column width and every page break would depend on
/// the host's font inventory. Keyed on the requested family it does not.
/// </para>
/// <para>
/// Recorded for OPEN-1's rig in
/// <c>docs/internal/oracle-probes/FS-03-open-1-mdw.md</c> §2, because the rig can settle it: its
/// files are Excel-written, so the family they name and the family Excel drew are the same, and a
/// reading taken on a machine <em>without</em> the family installed would discriminate the two
/// readings directly.
/// </para>
/// <para>
/// <b>No row may be tuned to make a fixture pass.</b> §2.1's ±1 px note is precisely the temptation:
/// a width that comes out one pixel wrong can always be corrected by moving an MDW, and the
/// correction would be an invented Excel measurement — CONTRIBUTING.md's first hard rule, in the place it
/// is easiest to break. A row moves when OPEN-1's rig has reported, with the probe record cited.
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
    /// The table. <b>M1 holds exactly the one row FS-03 §2.1 step 2 prints</b>; OPEN-1's discovery
    /// task is what adds the rest, and until it has reported an unlisted font is measured by §2.1
    /// step 3 rather than guessed at from a neighbouring row.
    /// </summary>
    internal static IReadOnlyList<Row> Rows { get; } =
    [
        new Row(
            Family: "Calibri",
            SizePt: 11.0,
            Bold: false,
            Italic: false,
            MdwPx: 7,
            Evidence: "FS-03 §2.1 step 2 states the row; §2.2 and §2.3 are worked through with it "
                + "(width 10.7109375 → 75 px; 8×7+5 = 61 → 64 px, which is the (64−5)/7 = 8.43 "
                + "Excel displays as the default column width)."),
    ];

    /// <summary>
    /// Looks up a Normal font as §2.1 step 2 does.
    /// </summary>
    /// <remarks>
    /// A scan rather than a hash lookup, because the size is a <see langword="double"/> and the
    /// module compares those within FS-03 §1's <c>EPS</c> — a hashed key would make
    /// <c>11.000000000000002</c> miss, and a miss here is not a small error but the ±1 px cliff the
    /// type's remarks describe. The table is a handful of rows by construction and is consulted once
    /// per sheet.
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
