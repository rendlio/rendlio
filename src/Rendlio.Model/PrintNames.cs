namespace Rendlio.Model;

/// <summary>
/// One sheet's print-related defined names, resolved out of the workbook's name list per
/// FS-01 §4.6: <c>_xlnm.Print_Area</c> as a list of rectangles and <c>_xlnm.Print_Titles</c> as at
/// most one row range and one column range.
/// </summary>
/// <param name="Area">
/// The print area's rectangles in the order written — a union of several is several print areas,
/// each paginated separately by FS-03 §4.1. Empty when the sheet declares no print area, and also
/// when the one it declares was unusable; <paramref name="AreaUnresolved"/> separates the two.
/// </param>
/// <param name="TitleRows">
/// The rows repeated at the top of every page, or <see langword="null"/> when there are none.
/// </param>
/// <param name="TitleColumns">
/// The columns repeated at the left of every page, or <see langword="null"/> when there are none.
/// </param>
/// <param name="AreaUnresolved">
/// A sheet-scoped <c>_xlnm.Print_Area</c> exists whose text is not a literal reference union,
/// nor a formula whose areas can be told. FS-01 has already reported the name (W1023); the flag is what lets FS-03 §4.1 tell "no print
/// area" from "a print area Rendlio could not read" and take its own W3006 path.
/// </param>
/// <param name="TitlesUnresolved">
/// A sheet-scoped <c>_xlnm.Print_Titles</c> exists that does not fit §4.6's shape — its text is
/// not a reference union, or it holds something other than at most one row range and one column
/// range. The report entry is FS-03 §6.1's (W3012): ignoring titles is a pagination decision, so
/// it is recorded where it is made.
/// </param>
public sealed record PrintNames(
    IReadOnlyList<NameArea> Area,
    NameArea? TitleRows,
    NameArea? TitleColumns,
    bool AreaUnresolved,
    bool TitlesUnresolved)
{
    /// <summary>A sheet with neither name — the result for most sheets.</summary>
    public static PrintNames None { get; } = new(
        Area: [],
        TitleRows: null,
        TitleColumns: null,
        AreaUnresolved: false,
        TitlesUnresolved: false);

    /// <summary>
    /// Resolves the two print names for one sheet.
    /// </summary>
    /// <param name="names">The workbook's defined names.</param>
    /// <param name="sheetIndex">The 0-based sheet index, as in <see cref="Sheet.Index"/>.</param>
    /// <returns>The sheet's print names.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> is null.</exception>
    /// <remarks>
    /// Only sheet-scoped names are considered: §4.6 states that both built-ins are "always
    /// sheet-scoped via <c>@localSheetId</c>", and FS-03 §4.1 looks for the name "with matching
    /// <c>@localSheetId</c>". A workbook-scoped <c>_xlnm.Print_Area</c> is therefore still on the
    /// model and still not a print area. Where a sheet somehow carries two of the same built-in,
    /// the first in document order wins — the format admits one, and preferring the first is the
    /// only choice that does not let a later duplicate overwrite what the file opened with.
    /// </remarks>
    public static PrintNames For(IReadOnlyList<DefinedName> names, int sheetIndex)
    {
        ArgumentNullException.ThrowIfNull(names);

        DefinedName? area = Find(names, DefinedName.PrintArea, sheetIndex);
        DefinedName? titles = Find(names, DefinedName.PrintTitles, sheetIndex);

        (NameArea? rows, NameArea? columns, bool titlesUnresolved) = ResolveTitles(titles);

        return new PrintNames(
            area?.Areas ?? [],
            rows,
            columns,
            AreaUnresolved: area is not null && !area.IsReferenceUnion,
            titlesUnresolved);
    }

    private static DefinedName? Find(IReadOnlyList<DefinedName> names, string name, int sheetIndex)
    {
        foreach (DefinedName candidate in names)
        {
            // Ordinal: a defined name is an XML attribute value, and the built-ins are a fixed
            // spelling the producer either wrote or did not.
            if (candidate.LocalSheetId == sheetIndex
                && string.Equals(candidate.Name, name, StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    private static (NameArea? Rows, NameArea? Columns, bool Unresolved) ResolveTitles(DefinedName? titles)
    {
        if (titles is null)
        {
            return (null, null, false);
        }

        NameArea? rows = null;
        NameArea? columns = null;
        foreach (NameArea reference in titles.Areas)
        {
            // "At most one row range and one column range, in either order" (§4.6). A second of
            // either kind, or a rectangle, is not a shape this rule describes — so nothing is
            // taken from the name at all rather than a subset of it being guessed at.
            switch (reference.Kind)
            {
                case NameAreaKind.RowRange when rows is null:
                    rows = reference;
                    break;
                case NameAreaKind.ColumnRange when columns is null:
                    columns = reference;
                    break;
                default:
                    return (null, null, true);
            }
        }

        // A name that failed the grammar has no areas, so both slots are still empty here: the
        // titles are as unresolved as a well-formed union of the wrong shape.
        return rows is null && columns is null
            ? (null, null, true)
            : (rows, columns, false);
    }
}
