using System.Text;

namespace Rendlio.Tools.FixtureVerdicts;

/// <summary>
/// The <c>probe</c> verb: refresh the ledger from what local desktop Excel actually does.
/// Windows + a licensed Excel only, dev/operator-run, never CI.
/// </summary>
/// <remarks>
/// <para><strong>What it may and may not decide.</strong> Excel can tell you whether a file loads.
/// It cannot tell you whether a refusal was intended — that lives in the fixture's README. So the
/// probe writes the observation and PRESERVES the declaration: a workbook already recorded as
/// <c>refuses-by-design</c> that Excel still refuses keeps that verdict, while one recorded as
/// <c>opens</c> that Excel now refuses becomes <c>refuses-undeclared</c>, which is a gate failure
/// until a human either declares the intent or files the fix. Nothing here can quietly turn a
/// discovered defect into a documented feature.</para>
/// <para><strong>Hashes are refreshed for every row, verdicts only for probed ones.</strong>
/// Hashing is a file read, so it needs no Excel and no opinion; an unsafe-to-probe fixture whose
/// bytes were regenerated can therefore be re-pinned without ever handing it to Office.</para>
/// <para><strong>Refusal rows are re-probed by default, and that is deliberate.</strong> Only rows
/// flagged <c>unsafeToProbe</c> are skipped — not every <c>refuses-by-design</c> row. Skipping known
/// refusals would be cheaper and would have hidden the four SEC fixtures whose assumed intent said
/// "Excel refuses this" while Excel in fact loads them (see spec/fixtures/README.md); a ledger that
/// only ever re-checks the rows it already agrees with is not a check.</para>
/// <para>Not itself platform-annotated: the Windows-only surface is <see cref="ExcelSession"/>, and
/// the OperatingSystem.IsWindows guard below is what makes reaching it legal. That keeps
/// <c>Program</c> — which dispatches both verbs — free of a platform annotation it would then have
/// to put on the CI-facing <c>check</c> path too.</para>
/// </remarks>
internal static class ProbeRun
{
    /// <summary>
    /// The evidence a freshly-discovered row carries until a human replaces it. A string rather than
    /// an empty field so the row LOADS — the probe verb has to be able to read back its own output,
    /// or a run that discovered two fixtures could not be repeated until both placeholders had been
    /// hand-edited. What it cannot do is ship: <see cref="Gate.Check"/> rejects it as
    /// <c>XLV023</c>. Those are two different questions, answered in two different places on
    /// purpose.
    /// </summary>
    internal const string EvidencePlaceholder =
        "TODO — declare this workbook's expected Excel verdict and point at where it is written "
        + "down (spec/fixtures/README.md)";

    /// <summary>.editorconfig wants UTF-8 without a BOM, and the format gate enforces it.</summary>
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Runs the probe.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="rows">The validated ledger rows.</param>
    /// <param name="census">Every workbook committed under <c>spec/</c>, hashed.</param>
    /// <param name="includeUnsafe">Whether to hand hazardous containers to Excel as well.</param>
    /// <param name="pathFilter">When set, the single repo-relative workbook to probe.</param>
    /// <param name="stdout">Where the per-workbook log goes.</param>
    /// <param name="stderr">Where divergence notices go.</param>
    /// <returns>The tool exit code.</returns>
    internal static int Run(
        string repoRoot,
        IReadOnlyList<VerdictRow> rows,
        IReadOnlyList<CommittedWorkbook> census,
        bool includeUnsafe,
        string? pathFilter,
        TextWriter stdout,
        TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(census);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        // Before the platform check, deliberately: a mistyped path is a usage error on every OS, and
        // reporting it as "this needs Windows" on the CI box would be actively misleading.
        if (pathFilter is not null && !census.Any(w => string.Equals(w.Path, pathFilter, StringComparison.Ordinal)))
        {
            stderr.WriteLine(Message.UsageUnknownPath(pathFilter));
            return ExitCode.Usage;
        }

        if (!OperatingSystem.IsWindows())
        {
            stderr.WriteLine(Message.Xlv040NotWindows(Environment.OSVersion.Platform.ToString()));
            return ExitCode.Unreadable;
        }

        using var session = ExcelSession.Start(out string? failure);
        if (session is null)
        {
            stderr.WriteLine(failure);
            return ExitCode.Unreadable;
        }

        return Refresh(
            repoRoot,
            rows,
            census,
            includeUnsafe,
            pathFilter,
            session.Build,
            session.Open,
            stdout,
            stderr);
    }

    /// <summary>
    /// Everything the probe verb does once Excel is answering: walk the census, decide what to hand
    /// over, rewrite the ledger. Split out from <see cref="Run"/> so the part with all the branches
    /// — selection, bookkeeping, and the write of a committed file — is covered by
    /// <c>ProbeRunTests</c> against a stub opener, on any machine, with no Office anywhere near the
    /// assertion.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="rows">The validated ledger rows.</param>
    /// <param name="census">Every workbook committed under <c>spec/</c>, hashed.</param>
    /// <param name="includeUnsafe">Whether to hand hazardous containers to Excel as well.</param>
    /// <param name="pathFilter">When set, the single repo-relative workbook to probe.</param>
    /// <param name="build">The Excel that is answering, recorded on every row it observes.</param>
    /// <param name="open">Opens one workbook, by absolute path, and says what happened.</param>
    /// <param name="stdout">Where the per-workbook log goes.</param>
    /// <param name="stderr">Where divergence notices go.</param>
    /// <returns>The tool exit code.</returns>
    internal static int Refresh(
        string repoRoot,
        IReadOnlyList<VerdictRow> rows,
        IReadOnlyList<CommittedWorkbook> census,
        bool includeUnsafe,
        string? pathFilter,
        string build,
        Func<string, OpenOutcome> open,
        TextWriter stdout,
        TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(census);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        var byPath = rows.ToDictionary(row => row.Path, StringComparer.Ordinal);
        var refreshed = new List<VerdictRow>();

        // Counted apart, not as one "probed" total: most of this tree refuses on purpose, so a
        // summary that called every workbook it handed over "opened" would be false on every sweep.
        int opened = 0;
        int refused = 0;
        int skipped = 0;
        int notSelected = 0;
        int changed = 0;
        bool needsAttention = false;

        foreach (CommittedWorkbook workbook in census)
        {
            byPath.TryGetValue(workbook.Path, out VerdictRow? existing);

            if (existing is not null && !string.Equals(existing.Sha256, workbook.Sha256, StringComparison.Ordinal))
            {
                stdout.WriteLine(Message.ProbeRehashed(workbook.Path, workbook.Sha256));
            }

            if (existing is not null && IsPlaceholderEvidence(existing.Evidence))
            {
                // A placeholder carried in from an earlier run. The row loads — that is what the
                // placeholder is for — but it cannot ship, so this run does not end clean either,
                // however little it changed.
                stdout.WriteLine(Message.ProbeNeedsEvidence(workbook.Path));
                needsAttention = true;
            }

            // Two independent reasons not to open a workbook, and they are NOT the same statement.
            // --path names one file and naming it is itself the opt-in, so it overrides
            // unsafeToProbe for that row (README §2) and leaves every other row untouched; a row the
            // filter passed over was not declined as a hazard, and saying "skipped (unsafe)" about
            // every other row in the tree because the operator asked about one is a false claim
            // about a hazard.
            bool matchesFilter = pathFilter is null
                || string.Equals(workbook.Path, pathFilter, StringComparison.Ordinal);
            bool declinedAsUnsafe = pathFilter is null
                && !includeUnsafe
                && existing is not null
                && existing.UnsafeToProbe;

            if (!matchesFilter || declinedAsUnsafe)
            {
                if (declinedAsUnsafe)
                {
                    stdout.WriteLine(Message.ProbeSkippedUnsafe(workbook.Path));
                    skipped++;
                }
                else
                {
                    // Counted, not logged per row: under --path this branch is the whole rest of the
                    // tree, and one "not selected" line per row would bury the one line asked for.
                    // The count lands in the summary, so the run still says what it did not do.
                    notSelected++;
                }

                // A row we did not open keeps the verdict it was declared with; only its hash moves.
                // A workbook with NO row is not invented here: it has no declaration to preserve,
                // and leaving it out means the next `check` reports XLV030 for it, which is the
                // right outcome. Nothing may be written for it either — under --path this branch is
                // reached for workbooks the ledger has never seen, and dereferencing the row that
                // does not exist is exactly the crash the round-1 review found here.
                if (existing is not null)
                {
                    refreshed.Add(existing with { Sha256 = workbook.Sha256 });
                }

                continue;
            }

            OpenOutcome outcome = open(RepoLocator.Absolute(repoRoot, workbook.Path));

            if (outcome.Opened)
            {
                opened++;
                stdout.WriteLine(Message.ProbeOpened(workbook.Path));
            }
            else
            {
                refused++;
                stdout.WriteLine(Message.ProbeRefused(workbook.Path, outcome.Detail));
            }

            string verdict = Resolve(outcome, existing);

            if (existing is null)
            {
                stdout.WriteLine(Message.ProbeAdded(workbook.Path));
                needsAttention = true;
                refreshed.Add(new VerdictRow(
                    workbook.Path,
                    workbook.Sha256,
                    verdict,
                    UnsafeToProbe: false,
                    EvidencePlaceholder,
                    build,
                    Remediation: null));
                continue;
            }

            if (!string.Equals(existing.Verdict, verdict, StringComparison.Ordinal))
            {
                stderr.WriteLine(Message.Xlv100VerdictChanged(workbook.Path, existing.Verdict, verdict));
                changed++;
                needsAttention = true;
            }

            bool undeclared = string.Equals(verdict, Verdict.RefusesUndeclared, StringComparison.Ordinal);
            refreshed.Add(existing with
            {
                Sha256 = workbook.Sha256,
                Verdict = verdict,
                ExcelBuild = build,

                // A remediation pointer only means anything next to an undeclared refusal (XLV018).
                // Dropping it when the verdict moves off that value is what lets a fixed fixture
                // pass the gate without a second hand-edit.
                Remediation = undeclared ? existing.Remediation : null,
            });
        }

        foreach (VerdictRow orphan in rows.Where(row =>
            !census.Any(w => string.Equals(w.Path, row.Path, StringComparison.Ordinal))))
        {
            stdout.WriteLine(Message.ProbeDropped(orphan.Path));
            needsAttention = true;
        }

        stdout.WriteLine(Message.ProbeSummary(opened, refused, skipped, notSelected, changed, build));
        return Write(repoRoot, refreshed, stdout, stderr, needsAttention);
    }

    /// <summary>
    /// Whether an evidence pointer is still a TODO — <see cref="EvidencePlaceholder"/> or a human's
    /// own. One predicate, called by the probe that writes it and by the gate that refuses it, so a
    /// reworded placeholder cannot quietly start shipping.
    /// </summary>
    /// <param name="evidence">The row's evidence pointer.</param>
    /// <returns>True when nobody has written the evidence yet.</returns>
    internal static bool IsPlaceholderEvidence(string evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        return evidence.TrimStart().StartsWith("TODO", StringComparison.Ordinal);
    }

    /// <summary>
    /// Maps one observation onto the verdict enum, preserving whatever intent the row already
    /// declared. Exposed so <c>ProbeResolutionTests</c> can cover the four transitions without an
    /// Excel anywhere near the assertion.
    /// </summary>
    /// <param name="outcome">What Excel did.</param>
    /// <param name="existing">The row as the ledger recorded it, or null for a new workbook.</param>
    /// <returns>The verdict to record.</returns>
    internal static string Resolve(OpenOutcome outcome, VerdictRow? existing)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        if (outcome.Opened)
        {
            return Verdict.Opens;
        }

        // It refused. Only the ledger knows whether anything declared that, so a refusal already
        // recorded as by-design stays by-design, and everything else — including a row that used to
        // open — becomes the undeclared kind, which the gate will not let past without an owner.
        return existing is not null
            && string.Equals(existing.Verdict, Verdict.RefusesByDesign, StringComparison.Ordinal)
                ? Verdict.RefusesByDesign
                : Verdict.RefusesUndeclared;
    }

    private static int Write(
        string repoRoot,
        IReadOnlyList<VerdictRow> refreshed,
        TextWriter stdout,
        TextWriter stderr,
        bool needsAttention)
    {
        string rendered = VerdictLedger.Render(refreshed);
        string absolute = RepoLocator.Absolute(repoRoot, Message.LedgerRelativePath);

        string? current = null;
        try
        {
            current = File.ReadAllText(absolute).Replace("\r\n", "\n", StringComparison.Ordinal);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        if (string.Equals(current, rendered, StringComparison.Ordinal))
        {
            // The idempotency the contract promises: a probe run over an unchanged tree, on the same
            // Excel, leaves no diff at all.
            stdout.WriteLine(Message.ProbeUnchanged());
            return needsAttention ? ExitCode.Findings : ExitCode.Success;
        }

        try
        {
            File.WriteAllBytes(absolute, Utf8NoBom.GetBytes(rendered));
        }
        catch (IOException ex)
        {
            stderr.WriteLine(Message.Xlv001CannotRead(Message.LedgerRelativePath, ex.Message));
            return ExitCode.Unreadable;
        }
        catch (UnauthorizedAccessException ex)
        {
            stderr.WriteLine(Message.Xlv001CannotRead(Message.LedgerRelativePath, ex.Message));
            return ExitCode.Unreadable;
        }

        stdout.WriteLine(Message.ProbeWrote());
        return needsAttention ? ExitCode.Findings : ExitCode.Success;
    }
}
