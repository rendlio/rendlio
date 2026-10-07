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
    /// The evidence a freshly-discovered row carries until a human replaces it. Long enough to load
    /// (so a second probe run is not blocked by the first one's output) and rejected by the gate
    /// (so it cannot ship).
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

        var byPath = rows.ToDictionary(row => row.Path, StringComparer.Ordinal);
        var refreshed = new List<VerdictRow>();
        int probed = 0;
        int skipped = 0;
        int changed = 0;
        bool needsAttention = false;

        foreach (CommittedWorkbook workbook in census)
        {
            byPath.TryGetValue(workbook.Path, out VerdictRow? existing);

            if (existing is not null && !string.Equals(existing.Sha256, workbook.Sha256, StringComparison.Ordinal))
            {
                stdout.WriteLine(Message.ProbeRehashed(workbook.Path, workbook.Sha256));
            }

            bool selected = pathFilter is null
                ? existing is null || includeUnsafe || !existing.UnsafeToProbe
                : string.Equals(workbook.Path, pathFilter, StringComparison.Ordinal);

            if (!selected)
            {
                // A row we did not open keeps the verdict it was declared with; only its hash moves.
                stdout.WriteLine(Message.ProbeSkippedUnsafe(workbook.Path));
                skipped++;
                refreshed.Add(existing! with { Sha256 = workbook.Sha256 });
                continue;
            }

            OpenOutcome outcome = session.Open(RepoLocator.Absolute(repoRoot, workbook.Path));
            probed++;
            stdout.WriteLine(outcome.Opened
                ? Message.ProbeOpened(workbook.Path)
                : Message.ProbeRefused(workbook.Path, outcome.Detail));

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
                    session.Build,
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
                ExcelBuild = session.Build,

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

        stdout.WriteLine(Message.ProbeSummary(probed, skipped, changed, session.Build));
        return Write(repoRoot, refreshed, stdout, stderr, needsAttention);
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
