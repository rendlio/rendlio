using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §6.1 — one sheet's print titles: the rows repeated at the top of every page whose first body
/// row is after them, and the columns repeated at the left of every strip that starts after them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Resolved once per sheet, read once per area.</b> §6.1 states the titles per sheet
/// (<c>_xlnm.Print_Titles</c> is sheet-scoped, FS-01 §4.6) and §6.3 applies them per print area, so
/// the bands live here and <see cref="PaginationAxis"/> decides per area whether any page can repeat
/// them at all. Where an area ends inside or above the title band no page starts after it, and the
/// axis carries no titles for that area — which is §6.1's own rule ("pages that naturally contain the
/// title rows do not duplicate them; pages entirely above/left of the titles get none") reached
/// before a single page is cut.
/// </para>
/// <para>
/// <b>Hidden title rows and columns are not dropped here.</b> §6.1: "hidden title rows/cols have
/// size 0 (effectively skipped)". They stay in the band and the grid gives them zero extent, so the
/// sum §6.1's budget rule takes is right without a second rule about hidden rows.
/// </para>
/// <para>
/// <b>Invalid titles are a decision of this module</b>, and are reported here rather than by FS-01:
/// <see cref="PrintNames.TitlesUnresolved"/> carries the fact and <see cref="PrintNames"/>'s own
/// remarks send the report entry to §6.1, "because ignoring titles is a pagination decision, so it is
/// recorded where it is made". <c>W3012</c> is the row, and the feature occurrence is
/// <see cref="FeatureStatus.Approximated"/> on the same reading <c>PrintRegions</c> takes for
/// <c>W3006</c>: the sheet still prints, without something the file asked for, and the detail says
/// which.
/// </para>
/// </remarks>
/// <param name="Rows">
/// The title rows as a band, or <see langword="null"/> when the sheet repeats none. A row range
/// (<c>$1:$2</c>) spans every column, so only its rows are meaningful here.
/// </param>
/// <param name="Columns">
/// The title columns as a band, or <see langword="null"/> when the sheet repeats none.
/// </param>
internal sealed record PrintTitles(PageBand? Rows, PageBand? Columns)
{
    /// <summary>The detail beside an <c>F-LAY-titles</c> occurrence that fell back (§6.1, W3012).</summary>
    internal const string InvalidTitlesDetail =
        "The sheet's print titles could not be read; no row or column is repeated on its pages.";

    /// <summary>The detail where the titles are the whole sheet (§6.1).</summary>
    internal const string EverythingRepeatedDetail =
        "The sheet repeats every one of its rows or columns. Excel's own PDF of such a sheet has no page at all; here it "
        + "prints and repeats none of them.";

    /// <summary>A sheet that repeats nothing — the result for most sheets.</summary>
    internal static PrintTitles None { get; } = new(Rows: null, Columns: null);

    /// <summary>Resolves one sheet's print titles (§6.1).</summary>
    /// <param name="sheet">The sheet being paginated.</param>
    /// <param name="definedNames">
    /// The workbook's defined names (<c>WorkbookModel.DefinedNames</c>), read through
    /// <see cref="PrintNames.For"/> — FS-01 §4.6's own reader, so nothing here re-parses a reference.
    /// </param>
    /// <param name="report">The accumulator, written to at the moment the decision is made.</param>
    /// <returns>The titles, or <see cref="None"/>.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal static PrintTitles Resolve(Sheet sheet, IReadOnlyList<DefinedName> definedNames, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(definedNames);
        ArgumentNullException.ThrowIfNull(report);

        var names = PrintNames.For(definedNames, sheet.Index);
        var location = ReportLocation.ForSheet(sheet.Name);

        if (names.TitlesUnresolved)
        {
            // §6.1: "Invalid → W3012, titles ignored". FS-01 §4.6 decides what "invalid" is — a text
            // that is not a reference union, or a union that is not at most one row range and one
            // column range — and PrintNames carries the verdict; only the {ref} hole is read back
            // off the name list, because PrintNames carries the bands a name produced and not the
            // text they came from.
            report.Warn(
                LayoutWarnings.InvalidPrintTitles,
                LayoutWarnings.Severity(LayoutWarnings.InvalidPrintTitles),
                [DeclaredText(definedNames, sheet.Index)],
                location);
            report.Add(Features.F_LAY_Titles, FeatureStatus.Approximated, location, InvalidTitlesDetail);
            return None;
        }

        PageBand? rows = Band(names.TitleRows, sheet.Name, report, static range => new PageBand(range.From.Row1, range.To.Row1), CellRef.MaxRow);
        PageBand? columns = Band(names.TitleColumns, sheet.Name, report, static range => new PageBand(range.From.Col1, range.To.Col1), CellRef.MaxColumn);

        return rows is null && columns is null ? None : new PrintTitles(rows, columns);
    }

    /// <summary>One title range as a band, recorded as a faithful occurrence where the sheet states one.</summary>
    private static PageBand? Band(
        NameArea? area,
        string sheetName,
        ReportBuilder report,
        Func<CellRange, PageBand> select,
        int every)
    {
        if (area is null)
        {
            return null;
        }

        // FS-01 §4.6 already clamps a row range to columns 1..16 384 and a column range to rows
        // 1..1 048 576, and orders the corners, so the band's ends are addressable and in order.
        var location = ReportLocation.ForCell(sheetName, area.Range.From.ToA1() + ":" + area.Range.To.ToA1());
        PageBand band = select(area.Range);
        if (band.Count == every)
        {
            report.Add(Features.F_LAY_Titles, FeatureStatus.Approximated, location, EverythingRepeatedDetail);
            return null;
        }

        report.Add(Features.F_LAY_Titles, FeatureStatus.Rendered, location);
        return band;
    }

    /// <summary>The text of the sheet-scoped <c>_xlnm.Print_Titles</c>, for W3012's <c>{ref}</c> hole.</summary>
    /// <remarks>
    /// The same selection <see cref="PrintNames.For"/> makes — sheet-scoped, matched on
    /// <c>@localSheetId</c>, first in document order — so it is the text of the very name the flag
    /// was raised about. Empty only if called when the flag is clear, which the one call site never does.
    /// </remarks>
    private static string DeclaredText(IReadOnlyList<DefinedName> names, int sheetIndex)
    {
        foreach (DefinedName name in names)
        {
            if (name.LocalSheetId == sheetIndex
                && string.Equals(name.Name, DefinedName.PrintTitles, StringComparison.Ordinal))
            {
                return name.Text;
            }
        }

        return string.Empty;
    }
}
