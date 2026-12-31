using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// FS-09 §5's format-code pass: FS-02's compile-time diagnostics for the code of every cell that
/// carries a value, once per code per run, with no value formatted and no page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a diagnose owes these</b> (RE-1458, FS-09 §5, FS-09 OPEN-6). FS-02's
/// <c>DiagnosticKind</c> members that carry a status are decided while a code is
/// <em>compiled</em> — a CJK era modifier, a Thai calendar modifier, a bracketed modifier the
/// grammar does not recognise — so <c>F-NUM-cjk-era</c>, <c>F-NUM-thai-calendar</c> and
/// <c>F-NUM-lang-modifier</c> are facts about a code a producer wrote into <c>styles.xml</c> and a
/// cell that names it, and not about any cell's value. They were nonetheless reachable only from a
/// conversion, which meant a workbook whose only unsupported construct was a format code exited 2
/// from <c>convert</c> and 0 from <c>diagnose</c>: FS-09 §4 gives exit 2 one meaning, "this file
/// contains content Rendlio Sheets would not fully render", and two verdicts for one file is the
/// silence FS-00 §7 calls a defect.
/// </para>
/// <para>
/// <b>It is the conversion's own seam, asked a question with no value in it.</b>
/// <c>CellDisplayFormatter</c> is FS-03 §8's adapter onto FS-02 and already publishes a compiled
/// program's diagnostics exactly once per distinct code per run (FS-02 §5's "Caching vs
/// diagnostics"), attributed to the first cell that carried the code; what this pass adds is the
/// walk that hands it the cells when no page will. So the mapping from a <c>DiagnosticKind</c> to a
/// <c>Features.*</c> id is written once, in the switch FS-02 §1 asks for, and a member that grows a
/// status is a hard failure on both paths rather than on one.
/// </para>
/// <para>
/// <b>Which cells: every cell of a worksheet that carries a value.</b> A conversion reports a
/// code's diagnostics when a cell carrying it is laid out, and never for a blank — FS-02 §13
/// renders a blank as nothing whatever its code — so the set a diagnose may compile is the codes
/// its non-blank cells name through FS-01 §6.2's <c>s(cell)</c> and §6.3's ladder, and nothing
/// wider: a code the file declares and no cell names, or that only blank cells name, is a code no
/// conversion compiles, and refusing a workbook for one would be this same disagreement pointing
/// the other way. It is not narrower either: which cells a page lays out — the print area, a hidden
/// row or column, a merged range's non-anchor members — is FS-03 §4's answer and a render's, so a
/// code carried only by a cell no page lays out is reported here and by no conversion, which
/// compiles such a code at most while FS-03 §3.2 measures the cell's row, into an accumulator it
/// drops (<c>AutoHeightCells</c>). FS-09 §5 states that as one of the places the two verbs part. A
/// sheet that is not a worksheet carries no cell for a code to be compiled for — a chartsheet, a
/// dialog or a macro sheet — and is skipped: a chartsheet's page draws no cell (FS-03 §4.3), and
/// FS-01 §4.9's unrendered-sheet pass is what the report owes the other two.
/// </para>
/// <para>
/// <b>One instance per run, and that is the cadence.</b> FS-02 §5 publishes a code once per run,
/// not once per sheet, so the set of codes already published has to outlive one sheet; the
/// instance holds it, and <see cref="Classify"/> is called once per sheet so that the caller's
/// per-sheet checkpoint still falls between two sheets' cells. <c>CfEvaluator.Create</c> is the
/// precedent for the shape: a public type with no public constructor, made by a factory. Inside a
/// sheet the walk is row processing in a pass metered under <see cref="PipelineStage.Layout"/>, so
/// it keeps FS-12 §6 item 2's cadence — a checkpoint every
/// <see cref="ResourceGovernor.RowCheckpointInterval"/> rows, counted across the run's sheets by one
/// <see cref="CheckpointCounter"/> — and a sheet at FS-12 §5's cell cap unwinds at the deadline
/// rather than at the end of the sheet.
/// </para>
/// <para>
/// <b>What it cannot report, and why that is right.</b> A diagnostic that belongs to an
/// <em>occurrence</em> — FS-02's reading of a particular value under a particular code — is not
/// reachable without formatting the value, and this pass does not. <c>F-NUM-locale</c> reaches the
/// report from either side, because <c>LocaleHighBitsStripped</c> and <c>SystemFormatExpanded</c> are
/// compile-time facts; anything FS-02 attributes to a value stays a conversion's.
/// </para>
/// <para>
/// <b>Privacy (ENG-12, FS-09 §5).</b> A value is read for one bit — whether the cell is blank — and
/// no part of it reaches the report. FS-02's templates interpolate the format code's own characters
/// — W2102's <c>{token}</c>, a modifier a producer wrote into <c>styles.xml</c> — which is the
/// markup-token class §5 admits, and the locations are the sheet and the cell, two of the kinds
/// FS-09 §2's own shape requires.
/// </para>
/// </remarks>
public sealed class NumberFormatInspection
{
    private readonly StyleTable _styles;
    private readonly CellDisplayFormatter _formatter;
    private readonly CheckpointCounter _rows;

    /// <summary>
    /// The <c>cellXfs</c> indices already handed to the formatter, so a sheet of a million cells
    /// sharing three <c>xf</c>s resolves three codes rather than a million. The formatter's own set
    /// is keyed on the code and is what decides the cadence; this one only spares the lookups.
    /// </summary>
    private readonly HashSet<int> _classified = [];

    private NumberFormatInspection(StyleTable styles, CellDisplayFormatter formatter, CheckpointCounter rows)
    {
        _styles = styles;
        _formatter = formatter;
        _rows = rows;
    }

    /// <summary>
    /// The pass for one run: the style table, culture and date system every code is compiled
    /// under, the report its entries land in, and the governor its row cadence answers to.
    /// </summary>
    /// <param name="styles">The workbook's style table — <c>cellXfs</c> and its <c>numFmts</c>.</param>
    /// <param name="culture">The run's culture (FS-02 §15.4's snapshot).</param>
    /// <param name="dateSystem">The workbook's date system (FS-01 §4.4).</param>
    /// <param name="report">The run accumulator; FS-02's warnings and occurrences land here.</param>
    /// <param name="governor">The run's governor, checkpointed every FS-12 §6 item 2 rows.</param>
    /// <returns>The pass, holding no sheet yet.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// No <c>regionalProfile</c> parameter, because FS-10 §3 gives <c>diagnose</c> no such row: the
    /// run resolves FS-02 §16's pinned codes, which is the same value <c>WorkbookLoading.Load</c> was
    /// handed for this run's style read, so the code this pass compiles is the code that read
    /// reported.
    /// </remarks>
    public static NumberFormatInspection Create(
        StyleTable styles,
        CultureSpec culture,
        DateSystem dateSystem,
        ReportBuilder report,
        ResourceGovernor governor)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(governor);

        return new NumberFormatInspection(
            styles,
            new CellDisplayFormatter(styles, culture, dateSystem, report),
            CheckpointCounter.PerRow(governor, PipelineStage.Layout));
    }

    /// <summary>
    /// Compiles the code of every cell of one sheet that carries a value, publishing FS-02's
    /// compile-time diagnostics for each code the run has not met before.
    /// </summary>
    /// <param name="sheet">The sheet, whose rows and <c>cols</c> spans are read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run at a row checkpoint (FS-12 §9).</exception>
    /// <exception cref="ResourceLimitException">The deadline or the memory cap was passed at a row checkpoint (FS-12 §7, §8).</exception>
    public void Classify(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        // A sheet that is not a worksheet has no cell for either verb to compile a code for: a
        // chartsheet's page draws none (FS-03 §4.3), and FS-01 §4.9 reports the other two whole.
        if (sheet.Kind != SheetKind.Worksheet)
        {
            return;
        }

        foreach (Row row in sheet.Rows)
        {
            // FS-12 §6 item 2's layout-row cadence, counted per row the model holds whatever the
            // row carries, so where a run checkpoints is a function of the file and never of time.
            _rows.Advance();

            foreach (Cell cell in row.Cells)
            {
                // CellDisplayFormatter.Display's own guard, taken before the code is resolved: a
                // blank is never compiled, so its code is not this pass's to report.
                if (cell.Value is ModelValue.Blank)
                {
                    continue;
                }

                // FS-01 §6.2's s(cell) — the cell's @s, else a customFormat row's, else a covering
                // cols span's — which is PageContent's own call for the cell it lays out.
                int index = StyleTable.StyleIndexFor(cell, row, sheet.Columns);
                if (_classified.Add(index))
                {
                    _formatter.ClassifyCode(
                        _styles.Resolve(index),
                        ReportLocation.ForCell(sheet.Name, cell.Ref.ToA1()));
                }
            }
        }
    }
}
