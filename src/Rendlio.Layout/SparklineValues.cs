using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §9.3: one sparkline's points, read out of the workbook's cached cell values.
/// </summary>
/// <remarks>
/// <para><b>Cached only, and no formula is evaluated</b> — here or anywhere at M1 (FS-11 off mode,
/// ADR-002). <c>xm:f</c> reached the model as a parsed <em>reference</em>
/// (<c>Rendlio.Ooxml.SparklineFormula</c>); this type does nothing but look up the cells it names.
/// </para>
/// <para><b>The classification is §9.3's, not a coercion.</b> Only <see cref="CellValue.Number"/>
/// contributes a point; <c>Text</c>, <c>Boolean</c>, <c>Error</c> and <c>Blank</c> are all
/// <em>empty</em>, which is what <see cref="SparklineEmptyCells"/> then decides the meaning of. A
/// boolean read as 1 or a numeric string read as its digits would be this module inventing a
/// coercion §9.3 does not state.</para>
/// <para><b>Reading order is row-major</b>, which §9.3 states and which matters only for a
/// rectangle taller and wider than one cell — Excel's own UI authors 1×n and n×1 sources.</para>
/// </remarks>
internal static class SparklineValues
{
    /// <summary>
    /// The sparkline's points in reading order, or <see langword="null"/> when its range does not
    /// resolve to cells this workbook holds.
    /// </summary>
    /// <param name="sparkline">The sparkline.</param>
    /// <param name="ownSheet">
    /// The sheet the sparkline is on — what an unqualified <c>xm:f</c> means (§9.1).
    /// </param>
    /// <param name="sheets">
    /// The workbook's sheets, for a qualified reference's target. A list rather than a
    /// <c>WorkbookModel</c> because that is all §9.3 needs: nothing here reads a date system, a
    /// defined name or a doc property, and a narrower argument is one fewer thing a caller has to
    /// have on hand.
    /// </param>
    /// <returns>
    /// One entry per cell of the range, <see langword="null"/> where the cell holds no number; or
    /// <see langword="null"/> overall when <see cref="Sparkline.Source"/> is null (the reference was
    /// outside §9.1's grammar) or names a sheet the workbook does not hold. Both are §9.6's
    /// <c>unsupported</c>, and the caller tells them from a drawable sparkline by this null.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<double?>? Of(
        Sparkline sparkline,
        Sheet ownSheet,
        IReadOnlyList<Sheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(sparkline);
        ArgumentNullException.ThrowIfNull(ownSheet);
        ArgumentNullException.ThrowIfNull(sheets);

        if (sparkline.Source is not CellRange source)
        {
            return null;
        }

        Sheet? sheet = Target(sparkline.SheetName, ownSheet, sheets);
        if (sheet is null)
        {
            return null;
        }

        var values = new CfSheetValues(sheet.Rows);
        var points = new List<double?>();
        for (int row = source.From.Row1; row <= source.To.Row1; row++)
        {
            for (int column = source.From.Col1; column <= source.To.Col1; column++)
            {
                points.Add(values.At(new CellRef(row, column)) is CellValue.Number number
                    ? number.Value
                    : null);
            }
        }

        return points;
    }

    /// <summary>The sheet a reference names, or null when the workbook holds no such sheet.</summary>
    /// <remarks>
    /// Ordinal comparison, which is what FS-01 §4.1 leaves a sheet name as — the element's text,
    /// unescaped, with no folding stated anywhere. Two sheets cannot share a name in a workbook
    /// Excel wrote, so the first match is the only one.
    /// </remarks>
    private static Sheet? Target(string? name, Sheet ownSheet, IReadOnlyList<Sheet> sheets)
    {
        if (name is null)
        {
            return ownSheet;
        }

        foreach (Sheet sheet in sheets)
        {
            if (string.Equals(sheet.Name, name, StringComparison.Ordinal))
            {
                return sheet;
            }
        }

        return null;
    }
}
