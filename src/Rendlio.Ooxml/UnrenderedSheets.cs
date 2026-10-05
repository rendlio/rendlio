using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §4.9's rule for the three <see cref="SheetKind"/>s that carry no cell grid — chartsheet,
/// dialog sheet, macro sheet — applied to a <b>resolved</b> print selection: W1024, and a status
/// that turns on whether the sheet was going to be printed.
/// </summary>
/// <remarks>
/// <para><b>The selection is an input, never a guess.</b> FS-10's <c>--sheets</c> defaults to
/// "all-with-print-content" and FS-03 §4.3 owns what that resolves to; parse time knows neither.
/// So this helper takes the answer and reports against it. Calling it with an empty selection is
/// meaningful and not a mistake: it says every non-worksheet in the workbook was left out, which
/// §4.9 makes <c>skipped</c>.</para>
/// <para><b>Status, not warning, is what the selection changes.</b> W1024's own "when" column
/// names a dialog/macro sheet unconditionally, and its sentence — "Sheet 'X' (kind) not
/// rendered." — is true of an unselected one too, so the warning is emitted for every sheet of
/// these kinds. What §4.9 makes conditional is the compat status: <c>unsupported</c> (exit 2)
/// when the sheet was selected and therefore something the run was asked for and did not
/// produce, <c>skipped</c> when it was not. FS-01 states only the selected case for a chartsheet;
/// the unselected one is read the same way as a dialog sheet's, and recorded as FS-01
/// <b>OPEN-27</b>.</para>
/// <para><b>Feature ids.</b> §4.9 names <c>F-LAY-chartsheet</c> for chartsheets and names none
/// for dialog or macro sheets, so those take <c>F-PARSE-workbook</c> — the feature that produced
/// the sheet list, and already the id <see cref="WorkbookReader"/> uses for a <c>sheet</c> entry
/// that yields nothing renderable. FS-01 <b>OPEN-26</b>.</para>
/// </remarks>
public static class UnrenderedSheets
{
    /// <summary>W1024's <c>{kind}</c> for <see cref="SheetKind.Chartsheet"/>.</summary>
    public const string ChartsheetKind = "chartsheet";

    /// <summary>W1024's <c>{kind}</c> for <see cref="SheetKind.DialogSheet"/>.</summary>
    public const string DialogSheetKind = "dialog sheet";

    /// <summary>W1024's <c>{kind}</c> for <see cref="SheetKind.MacroSheet"/>.</summary>
    public const string MacroSheetKind = "macro sheet";

    private const string ChartsheetSelectedDetail =
        "A chartsheet is in the print selection and charts are not enabled at this milestone "
        + "(FS-01 §4.9). FS-03 §4.3 gives a chartsheet one full page from M1S; until then the "
        + "sheet contributes no page at all.";

    private const string ChartsheetSkippedDetail =
        "A chartsheet is present and outside the print selection (FS-01 §4.9). Nothing was asked "
        + "of it, so nothing that would have printed is missing.";

    private const string SelectedDetail =
        "A dialog or Excel 4.0 macro sheet is in the print selection (FS-01 §4.9). Neither is "
        + "ever rendered — they are out of scope, not deferred — so the sheet contributes no "
        + "page.";

    private const string SkippedDetail =
        "A dialog or Excel 4.0 macro sheet is present and outside the print selection "
        + "(FS-01 §4.9). Neither is ever rendered; nothing was asked of this one.";

    /// <summary>
    /// Reports every sheet in <paramref name="sheets"/> that this milestone does not render.
    /// </summary>
    /// <param name="sheets">The workbook's sheets, from <see cref="WorkbookModel.Sheets"/>.</param>
    /// <param name="selection">
    /// The resolved print selection as a set of <see cref="Sheet.Index"/> values — workbook
    /// positions, not positions in <paramref name="sheets"/>, which differ where FS-01 OPEN-20
    /// dropped an entry.
    /// </param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// Worksheets are not this helper's business at all: whether one prints is FS-03's answer and
    /// is reported through the <c>sheets[]</c> array of FS-09 §2, not as a feature occurrence.
    /// </remarks>
    public static void Report(IReadOnlyList<Sheet> sheets, IReadOnlySet<int> selection, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(report);

        foreach (Sheet sheet in sheets)
        {
            if (sheet.Kind == SheetKind.Worksheet)
            {
                continue;
            }

            bool selected = selection.Contains(sheet.Index);
            var location = ReportLocation.ForSheet(sheet.Name);
            FeatureStatus status = selected ? FeatureStatus.Unsupported : FeatureStatus.Skipped;

            report.Warn(
                ParseWarnings.SheetNotRendered,
                WarningSeverity.Warn,
                [sheet.Name, KindOf(sheet.Kind)],
                location);

            // Two call sites rather than one with a chosen id: RENDLIO003 requires the feature id
            // at the call site to be a generated Features.* member, so that the id a stage reports
            // is greppable from the source rather than computed at run time.
            if (sheet.Kind == SheetKind.Chartsheet)
            {
                report.Add(Features.F_LAY_Chartsheet, status, location, Detail(sheet.Kind, selected));
            }
            else
            {
                report.Add(Features.F_PARSE_Workbook, status, location, Detail(sheet.Kind, selected));
            }
        }
    }

    /// <summary>The word W1024's <c>{kind}</c> hole takes for a sheet kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The word, or the empty string for <see cref="SheetKind.Worksheet"/>.</returns>
    /// <remarks>
    /// FS-01 spells no vocabulary for the hole, so these are §4.1's and §4.9's own words for the
    /// three kinds, lower-cased to sit inside the sentence. A worksheet has no word because W1024
    /// never names one — it is the kind that <em>is</em> rendered. FS-01 OPEN-26.
    /// </remarks>
    public static string KindOf(SheetKind kind) => kind switch
    {
        SheetKind.Chartsheet => ChartsheetKind,
        SheetKind.DialogSheet => DialogSheetKind,
        SheetKind.MacroSheet => MacroSheetKind,
        _ => string.Empty,
    };

    private static string Detail(SheetKind kind, bool selected) => kind switch
    {
        SheetKind.Chartsheet => selected ? ChartsheetSelectedDetail : ChartsheetSkippedDetail,
        _ => selected ? SelectedDetail : SkippedDetail,
    };
}
