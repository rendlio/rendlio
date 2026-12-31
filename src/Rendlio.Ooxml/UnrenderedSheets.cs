using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-01 §4.9's rule for the two <see cref="SheetKind"/>s that are never rendered — dialog sheet and
/// macro sheet — applied to a <b>resolved</b> print selection: W1024, and a status that turns on
/// whether the sheet was going to be printed.
/// </summary>
/// <remarks>
/// <para><b>The selection is an input, never a guess.</b> FS-10's <c>--sheets</c> defaults to
/// "all-with-print-content" and FS-03 §4.3 owns what that resolves to; parse time knows neither.
/// So this helper takes the answer and reports against it. Calling it with an empty selection is
/// meaningful and not a mistake: it says every dialog and macro sheet in the workbook was left out,
/// which §4.9 makes <c>skipped</c>.</para>
/// <para><b>Status, not warning, is what the selection changes.</b> W1024's own "when" column
/// names a dialog/macro sheet unconditionally, and its sentence — "Sheet 'X' (kind) not
/// rendered." — is true of an unselected one too, so the warning is emitted for every sheet of
/// these kinds. What §4.9 makes conditional is the compat status: <c>unsupported</c> (exit 2)
/// when the sheet was selected and therefore something the run was asked for and did not
/// produce, <c>skipped</c> when it was not.</para>
/// <para><b>A chartsheet is not this helper's business any more</b> (RE-1941). FS-03 §4.3 renders
/// one as a page of its own, so whether it prints is FS-03's answer — reported through FS-09 §2's
/// <c>sheets[]</c> and through the <c>F-LAY-chartsheet</c> occurrences the layout stage records at
/// the moment it decides — exactly as for a worksheet.</para>
/// <para><b>Feature ids.</b> §4.9 names none for dialog or macro sheets, so those take
/// <c>F-PARSE-workbook</c> — the feature that produced the sheet list, and already the id
/// <see cref="WorkbookReader"/> uses for a <c>sheet</c> entry that yields nothing renderable.
/// FS-01 <b>OPEN-26</b>.</para>
/// </remarks>
public static class UnrenderedSheets
{
    /// <summary>W1024's <c>{kind}</c> for <see cref="SheetKind.DialogSheet"/>.</summary>
    public const string DialogSheetKind = "dialog sheet";

    /// <summary>W1024's <c>{kind}</c> for <see cref="SheetKind.MacroSheet"/>.</summary>
    public const string MacroSheetKind = "macro sheet";

    private const string SelectedDetail =
        "A dialog or Excel 4.0 macro sheet is in the print selection (FS-01 §4.9). Neither is "
        + "ever rendered — they are out of scope, not deferred — so the sheet contributes no "
        + "page.";

    private const string SkippedDetail =
        "A dialog or Excel 4.0 macro sheet is present and outside the print selection "
        + "(FS-01 §4.9). Neither is ever rendered; nothing was asked of this one.";

    /// <summary>
    /// Reports every sheet in <paramref name="sheets"/> that is never rendered.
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
    /// Worksheets and chartsheets are not this helper's business at all: whether one prints is
    /// FS-03's answer and is reported through the <c>sheets[]</c> array of FS-09 §2.
    /// </remarks>
    public static void Report(IReadOnlyList<Sheet> sheets, IReadOnlySet<int> selection, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(report);

        foreach (Sheet sheet in sheets)
        {
            if (sheet.Kind is SheetKind.Worksheet or SheetKind.Chartsheet)
            {
                continue;
            }

            bool selected = selection.Contains(sheet.Index);
            var location = ReportLocation.ForSheet(sheet.Name);

            report.Warn(
                ParseWarnings.SheetNotRendered,
                WarningSeverity.Warn,
                [sheet.Name, KindOf(sheet.Kind)],
                location);

            report.Add(
                Features.F_PARSE_Workbook,
                selected ? FeatureStatus.Unsupported : FeatureStatus.Skipped,
                location,
                selected ? SelectedDetail : SkippedDetail);
        }
    }

    /// <summary>The word W1024's <c>{kind}</c> hole takes for a sheet kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>
    /// The word, or the empty string for <see cref="SheetKind.Worksheet"/> and
    /// <see cref="SheetKind.Chartsheet"/>.
    /// </returns>
    /// <remarks>
    /// FS-01 spells no vocabulary for the hole, so these are §4.1's and §4.9's own words for the
    /// two kinds, lower-cased to sit inside the sentence. A worksheet and a chartsheet have no word
    /// because W1024 never names either — they are the kinds that <em>are</em> rendered. FS-01 OPEN-26.
    /// </remarks>
    public static string KindOf(SheetKind kind) => kind switch
    {
        SheetKind.DialogSheet => DialogSheetKind,
        SheetKind.MacroSheet => MacroSheetKind,
        _ => string.Empty,
    };
}
