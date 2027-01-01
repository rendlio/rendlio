using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One row of FS-03's Warning-codes table, as plain data.
/// </summary>
/// <remarks>
/// Severity rides in the row because <see cref="ReportBuilder.Warn"/> takes it and FS-03's table is
/// where it is decided — a call site choosing its own severity would be a second, unversioned copy
/// of that column. Internal, because every emitter of a W3xxx code is a sibling FS-03 child inside
/// this assembly; what leaves the assembly is <see cref="LayoutWarnings.Messages"/>, which is all an
/// engine composing the tables needs.
/// </remarks>
/// <param name="Code">The W30xx code.</param>
/// <param name="Severity">The severity FS-03's table assigns the row.</param>
/// <param name="Template">The message template, as a composite format string.</param>
internal sealed record LayoutWarning(string Code, WarningSeverity Severity, string Template);

/// <summary>
/// The FS-03 warning table: every code the module owns, with the wording FS-03 publishes for it.
/// FS-03 owns <b>W3xxx</b>, the layout/print range (FS-00 §8).
/// </summary>
/// <remarks>
/// <para><b>Registered exactly once, and complete.</b> All twenty-two of FS-03's rows are here, not
/// only the five §5 raises, for the reason <c>Rendlio.Ooxml.ParseWarnings</c> states from the same
/// position: <see cref="WarningMessageTable.Create"/> throws on a duplicate code and
/// <see cref="WarningMessageTable.Combine"/> throws rather than picking a winner, so a second FS-03
/// table carrying any of these rows is a hard failure at composition. The sibling children of this
/// front therefore <em>emit</em> these codes; they do not re-register them.</para>
/// <para><b>In-module rather than a leaf's row list.</b> <c>Rendlio.NumberFormats</c> publishes its
/// rows as plain triples and lets a referencing project build the table, because it is a leaf
/// library that cannot see <c>Rendlio.Report</c> (FS-00 §4). This project references it — FS-03 §1
/// threads the <see cref="ReportBuilder"/> through the whole stage — so the table is built here,
/// which is the shape <c>ParseWarnings</c> already takes.</para>
/// <para><b>Templates are the FS text verbatim.</b> The only mechanical change is the placeholder
/// spelling: FS-03 writes named holes (<c>{code}</c>, <c>{value}</c>) and
/// <see cref="WarningMessageTable.Format"/> is
/// <see cref="string.Format(IFormatProvider, string, object?[])"/>, so they become positional in FS
/// order. Nothing else is reworded, including the en dash in W3002 and the ampersands in W3008 and
/// W3020 — <c>LayoutWarningsTests</c> compares every row against FS-03's own table.</para>
/// </remarks>
public static class LayoutWarnings
{
    /// <summary>§5.1: an unknown <c>@paperSize</c> with no explicit dimensions; Letter substituted.</summary>
    public const string UnknownPaperSize = "W3001";

    /// <summary>§5.3 step 1: <c>@scale</c> outside 10–400, clamped.</summary>
    public const string ScaleClamped = "W3002";

    /// <summary>§6.6: a column wider than the printable width; cut as Excel cuts it.</summary>
    public const string ColumnExceedsPrintableWidth = "W3003";

    /// <summary>§6.6: a row higher than the printable height; cut as Excel cuts it.</summary>
    public const string RowExceedsPrintableHeight = "W3004";

    /// <summary>§5.3 step 3: manual page breaks ignored because fit-to-page is active.</summary>
    public const string ManualBreaksIgnoredInFitMode = "W3005";

    /// <summary>§4.1: a print area that does not resolve; the used range is substituted.</summary>
    public const string InvalidPrintArea = "W3006";

    /// <summary>§11.5: a header/footer picture (<c>&amp;G</c>) that cannot be drawn, and why.</summary>
    public const string HeaderFooterPictureNotRendered = "W3008";

    /// <summary>
    /// §11.4: <c>alignWithMargins=0</c> treated as <c>1</c>. <b>No longer emitted since 2026-12-30</b>, when
    /// OPEN-6 was measured. Allocated, not reused.
    /// </summary>
    public const string AlignWithMarginsTreatedAsTrue = "W3009";

    /// <summary>
    /// §8.2/§8.3: an alignment approximated by another. <b>No longer emitted since 2026-12-31</b>, when justified and
    /// distributed text was built. Allocated, not reused.
    /// </summary>
    public const string AlignmentApproximated = "W3010";

    /// <summary>§8.7 step 4: shrink-to-fit reached its floor and the text is clipped.</summary>
    public const string ShrinkToFitFloorReached = "W3011";

    /// <summary>§6.1: print titles that do not resolve; ignored.</summary>
    public const string InvalidPrintTitles = "W3012";

    /// <summary>§8.9: a merged range crossing a page break, drawn clipped per page.</summary>
    public const string MergeCrossesPageBreak = "W3013";

    /// <summary>§5.3 step 7: a fit-to-page target unreachable even at 10%.</summary>
    public const string FitTargetUnreachable = "W3014";

    /// <summary>§10: a sheet background image, which Excel never prints either.</summary>
    public const string BackgroundImageNotPrinted = "W3015";

    /// <summary>§5.5 and §16: <c>@cellComments</c> asks for notes, and not all of them print as in Excel.</summary>
    public const string CellCommentsNotSupported = "W3016";

    /// <summary>§8.6 step 5: rotated runs emitted as outlines, so not text-extractable.</summary>
    public const string RotatedRunsOutlined = "W3017";

    /// <summary>
    /// §5.5: <c>@blackAndWhite</c> or <c>@draft</c>. <b>No longer emitted since 2026-12-31</b>, when both were
    /// measured and are followed. Allocated, not reused.
    /// </summary>
    public const string PrintOptionIgnored = "W3018";

    /// <summary>
    /// §11.1: a header/footer <c>&amp;K</c> that names no colour. <b>No longer emitted since 2026-12-30</b>,
    /// when OPEN-14 was measured: Excel prints the same characters. Allocated, not reused.
    /// </summary>
    public const string UnparseableHeaderFooterSequence = "W3019";

    /// <summary>§11.2: the <c>&amp;Z</c> path field, which is M4.</summary>
    public const string PathFieldEmpty = "W3020";

    /// <summary>§4.2: a sheet with nothing to print; skipped.</summary>
    public const string SheetHasNoPrintableContent = "W3021";

    /// <summary>
    /// §14.1: a picture construct layer 7 does not reproduce yet — a turn that is no multiple of 90°, a
    /// tile, a blip effect, an outline, a fill, a geometry or an effect — drawn by the documented
    /// fallback instead. Once per affected picture, naming every construct it carries. A crop, a
    /// mirror and a quarter turn are drawn.
    /// </summary>
    public const string PictureConstructNotApplied = "W3023";

    /// <summary>
    /// FS-03's Warning-codes table, in FS order. Compose <see cref="Messages"/> with the other
    /// modules' tables through <see cref="WarningMessageTable.Combine"/> before handing the result to
    /// <see cref="ReportBuilder"/>.
    /// </summary>
    internal static IReadOnlyList<LayoutWarning> Rows { get; } =
    [
        new(UnknownPaperSize, WarningSeverity.Warn, "Unknown paperSize {0}; Letter substituted"),
        new(ScaleClamped, WarningSeverity.Info, "scale {0} outside 10–400; clamped to {1}"),
        new(
            ColumnExceedsPrintableWidth,
            WarningSeverity.Info,
            "Column {0} ({1} pt) does not fit on its page; the part past the edge is not printed (matches Excel)"),
        new(
            RowExceedsPrintableHeight,
            WarningSeverity.Info,
            "Row {0} ({1} pt) does not fit on its page; the part past the edge is not printed (matches Excel)"),
        new(ManualBreaksIgnoredInFitMode, WarningSeverity.Info, "Manual page breaks ignored (fit-to-page active)"),
        new(InvalidPrintArea, WarningSeverity.Warn, "The print area is no plain range of this sheet and was not used; used range substituted"),
        new(
            HeaderFooterPictureNotRendered,
            WarningSeverity.Warn,
            "Header/footer picture (&G) not rendered: {0}"),
        new(
            AlignWithMarginsTreatedAsTrue,
            WarningSeverity.Info,
            "alignWithMargins=false treated as true"),
        new(AlignmentApproximated, WarningSeverity.Warn, "Alignment '{0}' is not drawn yet; '{1}' is used"),
        new(ShrinkToFitFloorReached, WarningSeverity.Info, "Shrink-to-fit floor reached in {0}; text clipped"),
        new(InvalidPrintTitles, WarningSeverity.Warn, "The print titles are no range of whole rows and columns of this sheet; ignored"),
        new(
            MergeCrossesPageBreak,
            WarningSeverity.Info,
            "Merged range {0} crosses a page break; drawn clipped per page"),
        new(
            FitTargetUnreachable,
            WarningSeverity.Warn,
            "Fit-to-page target {0}x{1} unreachable at 10%; emitting {2}x{3} pages"),
        new(
            BackgroundImageNotPrinted,
            WarningSeverity.Info,
            "Sheet background image not printed (matches Excel)"),
        new(
            CellCommentsNotSupported,
            WarningSeverity.Warn,
            "cellComments='{0}': not every note is printed as in Excel"),
        new(
            RotatedRunsOutlined,
            WarningSeverity.Info,
            "Rotated text emitted as outlines; not text-extractable; runs: {0}"),
        new(PrintOptionIgnored, WarningSeverity.Info, "The print option {0} is not supported yet and is ignored"),
        new(
            UnparseableHeaderFooterSequence,
            WarningSeverity.Warn,
            "Unparseable header/footer sequence '{0}' rendered literally"),
        new(PathFieldEmpty, WarningSeverity.Warn, "The &Z field (the folder of the workbook) prints nothing"),
        new(SheetHasNoPrintableContent, WarningSeverity.Info, "Sheet '{0}' has no printable content; skipped"),
        new(
            PictureConstructNotApplied,
            WarningSeverity.Info,
            "Picture '{0}': {1} not applied; the rest of the picture is drawn"),
    ];

    /// <summary>The FS-03 warning-code table (W3xxx), built from the rows FS-03 publishes.</summary>
    public static WarningMessageTable Messages { get; } = WarningMessageTable.Create(
        Rows.Select(static row => new WarningMessageDefinition(row.Code, row.Template)));

    /// <summary>
    /// The severity FS-03's table assigns a code, as <see cref="ReportBuilder.Warn"/> wants it.
    /// </summary>
    /// <param name="code">A W3xxx code.</param>
    /// <returns>The severity from FS-03's own row.</returns>
    /// <exception cref="ArgumentException">
    /// The code is not one FS-03 publishes. Looked up rather than spelled at the emit site for the
    /// reason the severity rides in the row at all: FS-03 owns the column, and a literal beside a
    /// <see cref="ReportBuilder.Warn"/> call would be a second, unversioned copy of it.
    /// </exception>
    internal static WarningSeverity Severity(string code)
    {
        foreach (LayoutWarning row in Rows)
        {
            if (string.Equals(row.Code, code, StringComparison.Ordinal))
            {
                return row.Severity;
            }
        }

        throw new ArgumentException(
            $"Warning code '{code}' is not in FS-03's table. FS-00 §8 gives W3xxx to FS-03; add the "
                + "row to FS-03's own Warning-codes table first, then here.",
            nameof(code));
    }
}
