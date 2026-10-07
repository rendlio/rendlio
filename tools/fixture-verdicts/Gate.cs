namespace Rendlio.Tools.FixtureVerdicts;

/// <summary>
/// The <c>check</c> verb: pure file checks over the committed tree, with no Excel anywhere near
/// them. This is what CI runs (through <c>tools/fixture-verdicts.Tests</c>, which
/// <c>dotnet test rendlio.sln</c> covers) and it is the whole point of the ledger — a recorded
/// verdict that nothing re-checks decays into a comment.
/// </summary>
internal static class Gate
{
    /// <summary>What one gate run concluded.</summary>
    /// <param name="Findings">One line per problem, in ordinal order, ready for stderr.</param>
    /// <param name="Workbooks">Committed workbooks the walk found.</param>
    /// <param name="Opens">Rows recorded as opening in Excel.</param>
    /// <param name="ByDesign">Rows recorded as refused on purpose.</param>
    /// <param name="Undeclared">Rows recorded as refused with nothing declaring it.</param>
    internal sealed record Result(
        IReadOnlyList<string> Findings,
        int Workbooks,
        int Opens,
        int ByDesign,
        int Undeclared);

    /// <summary>
    /// Cross-checks the ledger against the committed bytes. Five rules, all of them cheap:
    /// every committed workbook has exactly one row; every row names a committed file; every row's
    /// recorded hash equals the bytes' hash; no row still carries the probe's TODO evidence
    /// placeholder; and each row is internally coherent (the loader's job, already done by the time
    /// this is called).
    /// </summary>
    /// <param name="rows">The validated ledger rows.</param>
    /// <param name="census">Every workbook committed under <c>spec/</c>, hashed.</param>
    /// <returns>The findings and the counts behind the summary line.</returns>
    internal static Result Check(IReadOnlyList<VerdictRow> rows, IReadOnlyList<CommittedWorkbook> census)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(census);

        var findings = new List<string>();
        var byPath = rows.ToDictionary(row => row.Path, StringComparer.Ordinal);
        var covered = new HashSet<string>(StringComparer.Ordinal);

        foreach (CommittedWorkbook workbook in census)
        {
            if (!byPath.TryGetValue(workbook.Path, out VerdictRow? row))
            {
                findings.Add(Message.Xlv030NoRow(workbook.Path));
                continue;
            }

            covered.Add(workbook.Path);

            // The one check the whole mechanism exists for: the verdict is pinned to BYTES, not to
            // a filename. Regenerate a fixture and the row stops describing it, so the gate stops
            // the commit until somebody re-probes it.
            if (!string.Equals(row.Sha256, workbook.Sha256, StringComparison.Ordinal))
            {
                findings.Add(Message.Xlv032ShaMismatch(workbook.Path, row.Sha256, workbook.Sha256));
            }
        }

        foreach (VerdictRow row in rows.Where(row => !covered.Contains(row.Path)))
        {
            findings.Add(Message.Xlv031NoFile(row.Path));
        }

        // The probe's own TODO placeholder — a row it discovered and nobody has declared yet. This
        // is a shippability rule, which is why it lives with the gate and not with the loader: the
        // row is well-formed, it just has no human's judgement against it. The loader rejecting it
        // would take the probe verb down with it (see VerdictLedger.Validate), and "the tool filled
        // the field in" must never read as "somebody declared it".
        foreach (VerdictRow row in rows.Where(row => ProbeRun.IsPlaceholderEvidence(row.Evidence)))
        {
            findings.Add(Message.Xlv023Placeholder(row.Path));
        }

        findings.Sort(StringComparer.Ordinal);

        return new Result(
            findings,
            census.Count,
            rows.Count(row => string.Equals(row.Verdict, Verdict.Opens, StringComparison.Ordinal)),
            rows.Count(row => string.Equals(row.Verdict, Verdict.RefusesByDesign, StringComparison.Ordinal)),
            rows.Count(row => string.Equals(row.Verdict, Verdict.RefusesUndeclared, StringComparison.Ordinal)));
    }
}
