namespace Rendlio.Tools.TestGate;

/// <summary>
/// Decides one run: the reports a results directory holds, against the assemblies
/// <c>spec/test-assemblies.json</c> says a full run executes.
/// </summary>
/// <remarks>
/// The order of the checks is the order a reader wants them. An aborted host explains a short
/// count, and a missing assembly explains both, so the structural findings come before the
/// arithmetic ones and a log read top-down tells the story in the right direction.
/// </remarks>
internal static class Gate
{
    /// <summary>What one gate run concluded.</summary>
    /// <param name="Findings">Everything wrong, in reading order. Empty means the run is sound.</param>
    /// <param name="Assemblies">How many assemblies reported.</param>
    /// <param name="Executed">How many tests ran across all of them.</param>
    internal sealed record Result(IReadOnlyList<string> Findings, int Assemblies, int Executed);

    /// <summary>Checks a set of reports against the manifest.</summary>
    /// <param name="manifest">The declared assemblies and their floors.</param>
    /// <param name="reports">Every TRX the results directory held, in file-name order.</param>
    /// <returns>The verdict.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Check(TestAssemblyManifest manifest, IReadOnlyList<TrxReport> reports)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(reports);

        var findings = new List<string>();

        // 1. Runs that did not finish for a reason their own counters do not explain. First
        //    because everything below is arithmetic on counts an aborted run has already
        //    invalidated.
        foreach (TrxReport report in reports.Where(candidate => candidate.AbortedWithCleanCounters))
        {
            findings.Add(Message.DidNotComplete(report.Subject, report.Outcome, report.Executed));
        }

        // 2. Files that name no assembly. They cannot be matched to a row either way, so they are
        //    reported here rather than silently dropped before the set comparison below.
        foreach (TrxReport report in reports.Where(candidate => candidate.Assembly is null))
        {
            findings.Add(Message.Unattributed(report.File));
        }

        var bySubject = reports
            .Where(report => report.Assembly is not null)
            .GroupBy(report => report.Subject, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        // 3. A directory holding two runs. Checked before the floors, because with two runs mixed
        //    together no count in the directory belongs to a single one.
        foreach ((string subject, List<TrxReport> duplicates) in bySubject
            .Where(entry => entry.Value.Count > 1)
            .OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            findings.Add(Message.Duplicate(subject, duplicates.Select(report => report.File)));
        }

        // 4. The set comparison. The only check that can see an assembly which reported nothing
        //    at all: a project that failed to build inside the run, one MSBuild never reached, or
        //    a runner that died before writing. Nothing in the directory records their absence.
        foreach (TestAssemblyRow row in manifest.Rows.Where(row => !bySubject.ContainsKey(row.Subject)))
        {
            findings.Add(Message.NoResultsForAssembly(row.Subject));
        }

        HashSet<string> declared = new(manifest.Rows.Select(row => row.Subject), StringComparer.Ordinal);
        foreach (string subject in bySubject.Keys
            .Where(subject => !declared.Contains(subject))
            .OrderBy(subject => subject, StringComparer.Ordinal))
        {
            findings.Add(Message.Undeclared(subject));
        }

        // 5. The floors, for the assemblies that did report exactly once.
        foreach (TestAssemblyRow row in manifest.Rows)
        {
            if (bySubject.TryGetValue(row.Subject, out List<TrxReport>? matches)
                && matches.Count == 1
                && matches[0].Executed < row.MinimumExecuted)
            {
                findings.Add(Message.Short(row.Subject, matches[0].Executed, row.MinimumExecuted));
            }
        }

        // 6. Ordinary failures. Last: `dotnet test` already says this loudly, and the gate's own
        //    subject is the far quieter question of what did not run at all. Reported anyway so
        //    one command is the whole verdict.
        foreach (TrxReport report in reports.Where(candidate => candidate.Failed > 0))
        {
            findings.Add(Message.Failures(report.Subject, report.Failed));
        }

        return new Result(findings, bySubject.Count, reports.Sum(report => report.Executed));
    }

    /// <summary>
    /// The manifest a clean run implies: one row per assembly that reported, floored at what it
    /// executed.
    /// </summary>
    /// <param name="reports">The reports of a run that completed everywhere.</param>
    /// <returns>The rows, sorted as the file holds them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reports"/> is null.</exception>
    internal static IReadOnlyList<TestAssemblyRow> Derive(IReadOnlyList<TrxReport> reports)
    {
        ArgumentNullException.ThrowIfNull(reports);

        return TestAssemblyManifest.Sorted(
            reports
                .Where(report => report.Assembly is not null && report.Framework is not null)
                .Select(report => new TestAssemblyRow(report.Assembly!, report.Framework!, report.Executed)));
    }
}
