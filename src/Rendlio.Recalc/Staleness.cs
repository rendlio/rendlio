using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc;

/// <summary>
/// What FS-11 §2.3's staleness check found. Returned rather than only warned about, so a caller
/// can tell "checked and clean" from "not checked at all" — which the single W6002 cannot say.
/// </summary>
/// <param name="FullCalcOnLoad">
/// Condition 1: <c>xl/workbook.xml</c> carries <c>calcPr/@fullCalcOnLoad="1"</c>.
/// </param>
/// <param name="CalcChainInconsistent">
/// Condition 2: <c>xl/calcChain.xml</c> exists and disagrees with the parsed sheets. Always
/// <see langword="false"/> when <see cref="CalcChainChecked"/> is false.
/// </param>
/// <param name="CalcChainChecked">
/// Whether condition 2 was evaluated at all. False when the package holds no calc chain, or the
/// part was malformed and skipped (W1005) — §2.3: "if <c>calcChain.xml</c> is absent the check is
/// skipped (absence alone is not an inconsistency)".
/// </param>
public readonly record struct StalenessCheck(
    bool FullCalcOnLoad,
    bool CalcChainInconsistent,
    bool CalcChainChecked)
{
    /// <summary>Whether either condition held, and therefore whether W6002 was emitted.</summary>
    public bool Stale => FullCalcOnLoad || CalcChainInconsistent;
}

/// <summary>
/// FS-11 §2.3's staleness detection: the single informational <b>W6002</b> that says the values
/// the file carries may not be the ones Excel would compute.
/// </summary>
/// <remarks>
/// <para>W6002 is informational and says so — it changes no rendering and no feature status, and
/// there is no report field for it: the warning entry is the surface. The
/// <c>F-REC-stale-detect</c> occurrence beside it is recorded <c>rendered</c> for the same
/// reason. FS-09 §3's <c>rendered</c> means "faithful per the FS rule for this feature", and the
/// feature here <b>is the detection</b> — the workbook's own cached values are rendered exactly
/// as saved, which is the rule. Giving it <c>approximated</c>, <c>unsupported</c> or
/// <c>skipped</c> would claim a deviation this file does not have, so the status follows §2.3's
/// silence rather than inventing one. FS-09 §3 shows <c>rendered</c> entries in diagnose mode
/// only, which is where a "what did you find in this file" answer belongs.</para>
/// <para><b>The exit code does not move.</b> FS-09 §4's ladder has a floor at <c>warn</c>, and
/// W6002 is <c>info</c> in FS-11 §5's table, so a workbook whose only entry is staleness is
/// <c>success</c> and exits 0 — the <c>rendered</c> occurrence is not one of §4's disjuncts and
/// the <c>info</c> warning does not reach the one it would have. This emitter is unchanged by
/// that and always has been: it never consulted the ladder, which is the point. §2.3 once read
/// "does not change rendering, statuses, or the exit code", a clause FS-11 <b>OPEN-8</b> withdrew
/// in FS-09 §4's favour; §4 then gained its floor (RE-1148) and the outcome the clause claimed is
/// what the ladder now produces — <em>by the ladder</em>, which is the distinction OPEN-8 was
/// about and which survives. <b>Nothing here may re-derive that:</b> a per-code exemption in
/// <c>ReportStatusLadder</c> is still refused, and the only argument available about W6002's
/// effect on a verdict is an argument about its severity, settled in FS-11 §5's table.</para>
/// <para>Reading <c>xl/calcChain.xml</c> here does not contradict FS-01 §2.2's "ignored silently
/// (no fidelity impact)": that row governs the part's <em>presence</em>, which raises no warning
/// and never will. §2.3 reads its content for this one check and nothing else — no cell order, no
/// dependency information, nothing that reaches the model. It goes through
/// <see cref="PartReader"/> like every other part, so it inherits FS-12 §4's hardening, and it is
/// <see cref="PartRequirement.Optional"/>: a malformed calc chain is W1005 and a skipped check,
/// never a failed conversion.</para>
/// <para><b>Memory.</b> §2.3 describes two sets and one comparison; only one set is built. The
/// formula cells of the model (set B) are materialised, and the chain (set A) is <em>streamed</em>
/// against them — an entry outside B is already an inconsistency, so the walk stops at the first
/// one, and B∖A falls out of counting how many distinct members of B the chain named. Peak memory
/// is therefore bounded by the model's own formula cells rather than by the length of a part a
/// hostile file controls.</para>
/// </remarks>
public static class Staleness
{
    private const string CellElement = "c";
    private const string ReferenceAttribute = "r";
    private const string SheetIdAttribute = "i";

    /// <summary>
    /// Runs FS-11 §2.3 over a parsed workbook, emitting W6002 and the
    /// <c>F-REC-stale-detect</c> occurrence when either condition holds.
    /// </summary>
    /// <param name="package">The container, still open.</param>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="governor">The run's governor; the chain walk checkpoints against it.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="workbook">The model, as FS-01's parse left it.</param>
    /// <returns>What the check found.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static StalenessCheck Detect(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report,
        WorkbookModel workbook)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(workbook);

        // Condition 1. The flag was recorded by FS-01's workbook reader (§4.5 rule 4) — read from
        // the model rather than from the part again, so one file cannot be parsed twice and
        // disagree with itself.
        bool fullCalc = workbook.Detections.FullCalcOnLoad;

        OpcPart? chain = graph.OfRole(PartRole.CalcChain)
            .Select(static part => part.Part)
            .FirstOrDefault(static part => part is not null);

        bool inconsistent = false;
        bool checkedChain = false;

        if (chain is not null)
        {
            HashSet<ChainCell> formulaCells = FormulaCells(workbook);
            ChainVerdict? verdict = PartReader.Read(
                package,
                governor,
                report,
                chain,
                PartRequirement.Optional,
                reader => new ChainVerdict(Disagrees(reader, formulaCells, governor, report, chain.Name)));

            // Null means the part was malformed and skipped (W1005). §2.3 has no rule for a chain
            // that cannot be read; the one it does give — "if calcChain.xml is absent the check is
            // skipped" — is the nearest, and it is also the conservative direction: an
            // unreadable housekeeping part is not evidence that the values are stale.
            checkedChain = verdict is not null;
            inconsistent = verdict?.Inconsistent ?? false;
        }

        var result = new StalenessCheck(fullCalc, inconsistent, checkedChain);
        if (!result.Stale)
        {
            return result;
        }

        // "A single informational W6002 … once per workbook", even when both conditions hold. No
        // location: the finding is the workbook's, and the template names neither a sheet nor a
        // cell.
        report.Warn(RecalcWarnings.ValuesMayBeStale, WarningSeverity.Info, [], location: null);

        // One occurrence at the same decision point. The object id names the part that supplied
        // the evidence, which is FS-01 OPEN-12's reading of FS-09's location model for a
        // part-level finding.
        report.Add(
            Features.F_REC_StaleDetect,
            FeatureStatus.Rendered,
            ReportLocation.ForObject(null, Evidence(graph, chain, fullCalc)));

        return result;
    }

    /// <summary>
    /// The part that supplied the evidence, for the occurrence's <c>objectId</c>: the workbook
    /// part when the flag fired, the chain when the disagreement did. The flag wins when both
    /// hold, because it is the workbook's own explicit request.
    /// </summary>
    private static string Evidence(OpcPartGraph graph, OpcPart? chain, bool fullCalc) =>
        (fullCalc ? graph.Workbook?.Part?.Name : chain?.Name)

        // Unreachable: Detect is called with a graph that produced a model, and OpcPartGraph.Build
        // does not return one without a workbook part, nor a null chain once the caller has one.
        // Kept because ReportLocation refuses to exist with all three components null, and an
        // exception there would turn an informational finding into exit 5.
        ?? "xl/workbook.xml";

    /// <summary>
    /// Set B of §2.3: every formula cell of the parsed sheets, keyed the way the chain keys its
    /// own entries.
    /// </summary>
    private static HashSet<ChainCell> FormulaCells(WorkbookModel workbook)
    {
        var cells = new HashSet<ChainCell>();
        foreach (Sheet sheet in workbook.Sheets)
        {
            foreach (Row row in sheet.Rows)
            {
                foreach (Cell cell in row.Cells)
                {
                    if (cell.Formula is not null)
                    {
                        cells.Add(new ChainCell(sheet.SheetId, cell.Ref.ToA1()));
                    }
                }
            }
        }

        return cells;
    }

    /// <summary>
    /// Streams set A past set B and answers §2.3's question: is the chain inconsistent with the
    /// sheets?
    /// </summary>
    /// <remarks>
    /// The three clauses of "inconsistent" collapse into two tests. An entry <em>not</em> in B
    /// names either a sheet no <c>@sheetId</c> matches or a cell that is not a formula cell —
    /// §2.3's second and third clauses, and the walk can stop there. Counting the distinct
    /// members of B the chain did name answers the first: fewer than all of them means B∖A is
    /// non-empty.
    /// </remarks>
    private static bool Disagrees(
        XmlReader reader,
        HashSet<ChainCell> formulaCells,
        ResourceGovernor governor,
        ReportBuilder report,
        string partName)
    {
        var named = new HashSet<ChainCell>();

        // §2.3: "the inherited/explicit @i sheet id". A `c` carries @i only when it differs from
        // the previous one's, so the attribute is sticky down the chain. Null until the first one
        // appears — an entry before it names no sheet, which is the second clause.
        int? sheetId = null;
        int since = 0;

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !string.Equals(reader.LocalName, CellElement, StringComparison.Ordinal)
                || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal))
            {
                continue;
            }

            // FS-12 §6: a part a hostile file controls the length of is walked under the
            // governor's deadline and cancellation, not just its XML guards.
            if (++since >= ResourceGovernor.EntryCheckpointInterval)
            {
                since = 0;
                governor.Checkpoint(PipelineStage.Recalc);
            }

            if (reader.GetAttribute(SheetIdAttribute) is { } id)
            {
                // Present. NumberStyles.None is the lexical space of the unsigned integer @i is —
                // no sign, no separators, no whitespace — read in the invariant culture.
                //
                // A value outside it does NOT inherit the previous entry's id. "Unreadable
                // explicit value == absent" is the one reading FS-01 OPEN-19 rejects, and it is
                // the dangerous one here: inheriting would silently move the entry onto whatever
                // sheet the chain named last, which is how a disagreement disappears. It names no
                // sheet instead, so it matches nothing and §2.3's second clause catches it — and
                // it earns the same W2010 every other out-of-lexical-space attribute in the parser
                // earns.
                if (int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int declared))
                {
                    sheetId = declared;
                }
                else
                {
                    report.Warn(
                        ParseWarnings.UnknownEnumValue,
                        WarningSeverity.Warn,
                        [id, "calcChain/c/@i"],
                        ReportLocation.ForObject(null, partName));
                    sheetId = null;
                }
            }

            if (reader.GetAttribute(ReferenceAttribute) is not { Length: > 0 } cell)
            {
                // An entry that names no cell cannot name a formula cell either.
                return true;
            }

            var key = new ChainCell(sheetId, cell);
            if (!formulaCells.Contains(key))
            {
                return true;
            }

            named.Add(key);
        }

        governor.Checkpoint(PipelineStage.Recalc);
        return named.Count < formulaCells.Count;
    }

    /// <summary>
    /// One <c>(sheetId, ref)</c> pair — the key both of §2.3's sets are built on.
    /// </summary>
    /// <param name="SheetId">
    /// The sheet's <c>@sheetId</c>. Nullable on both sides: a <c>sheet</c> element that declared
    /// none (schema-invalid, already W2010) and a chain entry before the first <c>@i</c> both
    /// name no sheet, and neither can be matched to a real one.
    /// </param>
    /// <param name="Ref">
    /// The A1 reference, ordinal. The chain's spelling is compared against
    /// <see cref="CellRef.ToA1"/>'s, which is §4.2's own inverse — uppercase letters, no <c>$</c>
    /// markers — so a chain writing anything else names no cell in set B, which is the honest
    /// answer for markup that does not spell an A1 reference the way the format does.
    /// </param>
    private readonly record struct ChainCell(int? SheetId, string Ref)
    {
        // The file chooses the ids of its sheets; as the compiler's sum they could be chosen to follow each other in one list.
        public override int GetHashCode() => HashCode.Combine(SheetId, Ref);
    }

    /// <summary>
    /// The chain walk's answer, boxed in a reference type because
    /// <see cref="PartReader.Read{T}(GuardedPackage, ResourceGovernor, ReportBuilder, OpcPart, PartRequirement, Func{XmlReader, T}, bool)"/>
    /// uses <see langword="null"/> to mean "optional part skipped" and therefore constrains its
    /// result to a class. A <c>bool?</c> would collapse the two answers.
    /// </summary>
    private sealed record ChainVerdict(bool Inconsistent);
}
