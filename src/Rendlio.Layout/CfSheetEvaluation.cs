using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One cell's share of FS-04 §7's <c>EmitResolved(cell, claimed, bar, icon)</c> — the address, and
/// what the sheet's rules decided for it.
/// </summary>
/// <param name="Cell">
/// The address, as it was handed to the walk. The cell's own address and not its merge anchor: §3
/// evaluates a merged region against the anchor's cached value, and FS-03 applies the formatting to
/// the region — so the anchor is an input to <see cref="Facets"/> and never a substitute for the
/// cell being painted.
/// </param>
/// <param name="Facets">
/// §6's composition for the cell, from <see cref="CfEvaluator.Evaluate(CellRef)"/>. May be
/// <see cref="CfResolvedFacets.IsEmpty"/>: §7 emits for every cell some rule's range contains,
/// including one every candidate declined.
/// </param>
public sealed record CfResolvedCell(CellRef Cell, CfResolvedFacets Facets);

/// <summary>
/// FS-04 §7's <c>EvaluateSheet</c>: the sheet's rules collected, sorted and indexed once, then
/// walked over the cells that are rendered.
/// </summary>
/// <remarks>
/// <para><b>The cells are injected, and that is the FS-03 seam.</b> §7 iterates
/// <c>sheet.RenderedCells</c> — "cells on any printed page" — which FS-03 §4 and §6 decide from the
/// print area, the used-range trim and the pagination. None of those exists in this module yet, so
/// the pipeline takes the cell sequence as an argument: the sheet-level assembly, the index, the
/// caps' ordering and the emission are all testable against a stated cell list, and the day FS-03's
/// pagination lands the only change here is who supplies it. Supplying a pagination of this front's
/// own instead would be a second answer to a question FS-03 owns.</para>
/// <para><b>Hidden rows and columns are the caller's exclusion and not this walk's.</b> §7 excludes
/// them from rendering, by their absence from <c>RenderedCells</c>, while §4 keeps their values in a
/// rule's statistics — <see cref="CfDomain"/> reads FS-01 §3's used range and knows nothing about
/// row visibility, which is that contract already in force. So a caller that leaves a hidden row out
/// of the sequence gets exactly §7's answer, and the thresholds every rule resolves against are
/// unmoved by the omission.</para>
/// <para><b>A walk is a §7 pass and spends §8's budget.</b> <see cref="Walk"/> is a streaming
/// iterator wherever it can be, so it holds no list of the sheet's rendered cells; each enumeration
/// is a fresh pass, and the evaluation counter <see cref="CfCaps"/> meters is spent again by it — the
/// same as calling <see cref="CfEvaluator.Evaluate(CellRef)"/> twice for one cell, which §8 also
/// charges twice. §7 describes one pass per sheet.</para>
/// <para><b>The one sheet it cannot stream is one with a computed formula on it.</b> FS-11 §2.7 (b)
/// puts the evaluation of an <c>expression</c> rule and a computed <c>cellIs</c> operand
/// <em>ahead</em> of this walk, over each rule's whole cell list, so on such a sheet the sequence is
/// materialised once and <see cref="CfEvaluator.RunFormattingPass"/> runs before the first cell is
/// matched. The engine part of that work is then charged once (f), and a second enumeration
/// re-walks the cells without re-asking the engine — the pass is per sheet, not per enumeration.</para>
/// <para><b>Almost nothing is reported here.</b> Every warning and every feature occurrence FS-04
/// owes is raised while the sheet's rules are collected — W2502, W2503, W2504, W2505, W2509, W2510,
/// W2511, W2513, W2514 and their occurrences — because each of them is a fact about a <em>rule</em>,
/// and a rule covering ten thousand cells owes the report one entry rather than ten thousand. There
/// are exactly two exceptions, and both are facts about a rule that can only be discovered at a
/// cell: §8's W2512, raised by the meter at the cell that passed the cap, and FS-04 <b>Open 43</b>'s
/// one <c>approximated</c> occurrence, raised at the first cell whose condition answers with a Text
/// or an Empty. Neither repeats per cell.</para>
/// </remarks>
public sealed class CfSheetEvaluation
{
    private CfSheetEvaluation(CfEvaluator evaluator)
    {
        Evaluator = evaluator;
    }

    /// <summary>
    /// The sheet's evaluator — §7's <c>rules</c>, their lazy <c>Stats</c> slots and the interval
    /// index, all built once for the sheet.
    /// </summary>
    /// <remarks>
    /// Published rather than hidden because the per-cell question is legitimately asked outside this
    /// walk: FS-03 §4.2(d) has to know whether CF paints a cell <em>before</em> it knows which cells
    /// are rendered, which is the mutual reference <see cref="IConditionalFormatFacets"/> records.
    /// One evaluator answers both, so the caps meter one budget and the statistics are computed once.
    /// </remarks>
    public CfEvaluator Evaluator { get; }

    /// <summary>
    /// §7's first three lines: <c>CollectRules</c> (§3, the §1 twin merge included), the per-rule
    /// lazy <c>Stats</c> slot (§4) and the interval index.
    /// </summary>
    /// <param name="sheet">The sheet, from the FS-01 §4.1 model.</param>
    /// <param name="styles">The workbook's style table, for §3 step 6's <c>@dxfId</c> resolution.</param>
    /// <param name="report">The run accumulator; every code §3 and §5 decide per rule lands here.</param>
    /// <param name="context">
    /// §5.7's resolved reference date and the workbook's date system — see
    /// <see cref="ContextFor"/> for the plumbing, and FS-04 Open 22 for why it is not read off
    /// <see cref="RenderOptions"/>.
    /// </param>
    /// <param name="limits">FS-12 §5's registry, already resolved for the run (FS-04 §8's three caps).</param>
    /// <param name="twinMerge">FS-04 §1's twin-merge pre-pass; <see langword="null"/> takes §1's own.</param>
    /// <param name="expressions">
    /// FS-04 §5.11's external engine (FS-11 §2.7); <see langword="null"/> is §2.7 (g) case 1, and
    /// every evaluated condition, computed operand and formula threshold is then refused per rule
    /// with the cause named. See <see cref="CfEvaluator.Create"/>.
    /// </param>
    /// <returns>The pipeline, with nothing walked yet.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="sheet"/>, <paramref name="styles"/>, <paramref name="report"/>,
    /// <paramref name="context"/> or <paramref name="limits"/> is null.
    /// </exception>
    public static CfSheetEvaluation Create(
        Sheet sheet,
        StyleTable styles,
        ReportBuilder report,
        CfEvaluationContext context,
        ResourceLimits limits,
        ICfTwinMerge? twinMerge = null,
        ICfExpressionEvaluator? expressions = null) =>
        new(CfEvaluator.Create(sheet, styles, report, context, limits, twinMerge, expressions));

    /// <summary>
    /// §5.7's evaluation context for a run, from the options the engine was called with.
    /// </summary>
    /// <param name="options">The run's render options (FS-03 §13).</param>
    /// <param name="dateSystem">The workbook's date system (FS-01 §4.4), which is not on the options.</param>
    /// <param name="statedReferenceDate">
    /// <c>--reference-date</c> <b>as the operator stated it</b>, or <see langword="null"/> when the
    /// run stated none. Separate from <paramref name="options"/> on purpose: FS-10 §7.1 has the host
    /// fold "the stated date" and "today UTC" into <see cref="RenderOptions.ReferenceDateTime"/>
    /// before the engine is called, so that property cannot tell §5.7's first branch from its third
    /// and this parameter is the only place the difference survives.
    /// </param>
    /// <param name="hostTodayUtc">
    /// Today's UTC date, read by the composition root. §5.7's last branch, and FS-00 §3 R3 forbids
    /// this module to read a clock — RENDLIO002 fails the build on the ambient APIs — so it arrives
    /// as a value. Ignored unless both branches above decline.
    /// </param>
    /// <returns>The context to pass to <see cref="Create"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <remarks>
    /// <para><b>This is the plumbing, not the reconciliation.</b> The one value it takes off
    /// <paramref name="options"/> is <see cref="RenderOptions.Deterministic"/>, which §5.7 names in
    /// its second branch; <see cref="RenderOptions.ReferenceDateTime"/> is deliberately <em>not</em>
    /// read, because FS-03 §11.2 gives the same flag a meaning §5.7 contradicts — a
    /// <c>--deterministic --reference-date 2024-01-17</c> run prints 2000-01-01 in the page header
    /// and evaluates <c>timePeriod</c> against 2024-01-17. Both divergences are <b>FS-04 Open 22</b>,
    /// and neither is this front's to settle: the precedence below is §5.7's, verbatim.</para>
    /// <para>Two parameters and not one options object, because neither of them is on
    /// <see cref="RenderOptions"/> and putting them there would be answering Open 22 by moving a
    /// field. The date system is the workbook's, and the host's clock reading is the host's.</para>
    /// </remarks>
    public static CfEvaluationContext ContextFor(
        RenderOptions options,
        DateSystem dateSystem,
        DateOnly? statedReferenceDate,
        DateOnly hostTodayUtc)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new CfEvaluationContext(
            CfReferenceDate.Resolve(statedReferenceDate, options.Deterministic, hostTodayUtc),
            dateSystem);
    }

    /// <summary>
    /// §7's loop: <c>for cell in sheet.RenderedCells</c>, in the order given, emitting what each one
    /// resolved to.
    /// </summary>
    /// <param name="renderedCells">
    /// The cells on printed pages, in the order §7 evaluates them — FS-03's, once its pagination
    /// lands. The order is load-bearing and not a convenience: §8's third cap is a budget for the
    /// <em>sheet</em>, so which rule it trips on is a function of the sequence, and a capped run's
    /// report is only reproducible because §7 fixes one.
    /// </param>
    /// <returns>
    /// One <see cref="CfResolvedCell"/> per cell some rule's range contains — §7's
    /// <c>if cand.IsEmpty: continue</c>, so a cell no rule covers yields nothing while a cell every
    /// candidate declined yields an empty record, which is what §7's <c>EmitResolved</c> is handed.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="renderedCells"/> is null.</exception>
    public IEnumerable<CfResolvedCell> Walk(IEnumerable<CellRef> renderedCells)
    {
        ArgumentNullException.ThrowIfNull(renderedCells);
        return Walked(renderedCells);
    }

    /// <summary>The iterator behind <see cref="Walk"/>, split off so the guard runs at the call.</summary>
    private IEnumerable<CfResolvedCell> Walked(IEnumerable<CellRef> renderedCells)
    {
        // FS-11 §2.7 (b): for an `expression` rule or a computed `cellIs` operand the answer §5
        // gives at a cell is a value that section produced, so "the evaluation happens ahead of that
        // walk rather than inside it, rules taken in FS-04 §3 step 2's ascending priority order and
        // each rule's batches held whole before the next rule is started". A rule's cell list is
        // every cell of its applied range the run renders — which is this sequence — so the pass
        // needs it whole, and only a sheet that has such a rule pays for materialising it. Every
        // other sheet keeps the streaming walk this method's remarks describe.
        if (Evaluator.HasPreparedExpressions)
        {
            List<CellRef> ordered = [.. renderedCells];
            Evaluator.RunFormattingPass(ordered);
            renderedCells = ordered;
        }

        foreach (CellRef cell in renderedCells)
        {
            CfResolvedFacets facets = Evaluator.Evaluate(cell, out bool covered);

            // §7 continues past a cell no rule's range contains, and emits for every other one. The
            // two are not the same set: a cell whose candidates all declined has an empty record and
            // is still emitted, which is what lets a consumer tell "no rule reaches here" from "the
            // rules that reach here said nothing about this value".
            if (!covered)
            {
                continue;
            }

            yield return new CfResolvedCell(cell, facets);
        }
    }
}
