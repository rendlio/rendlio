using System.Globalization;

namespace Rendlio.Tools.TestGate;

/// <summary>
/// Every finding this tool can emit, with its code. One place, so the codes cannot collide and the
/// README's table can be checked against the source.
/// </summary>
/// <remarks>
/// A finding always names the assembly it is about. The whole point of the gate is that a
/// solution-wide run's console output does not — the abort line and the affected assembly's
/// misleading <c>Passed!</c> summary can be forty lines apart in a twenty-four-assembly log.
/// </remarks>
internal static class Message
{
    /// <summary>TRN001 — there is nothing to read, so nothing can be concluded.</summary>
    /// <param name="results">The directory that was searched.</param>
    /// <returns>The finding.</returns>
    internal static string NoResults(string results) =>
        "TRN001: no .trx file under '" + results
            + "' — a gate with nothing to read cannot pass. Run dotnet test with"
            + " --logger trx --results-directory <dir> first.";

    /// <summary>TRN002 — a results file could not be read.</summary>
    /// <param name="file">The file.</param>
    /// <param name="reason">What stopped the read.</param>
    /// <returns>The finding.</returns>
    internal static string UnreadableTrx(string file, string reason) =>
        "TRN002: " + file + " could not be read as a TRX — " + reason;

    /// <summary>
    /// TRN003 — the run did not complete and nothing in its counters says why. The crash detector,
    /// and the reason this tool reads the TRX rather than the console: a host that dies mid-run
    /// still prints <c>Passed!  - Failed: 0, …</c> for the batches that had already reported.
    /// </summary>
    /// <param name="subject">The assembly, or the file when it attributes to none.</param>
    /// <param name="outcome">The outcome the file records.</param>
    /// <param name="executed">How many tests had reported before it stopped.</param>
    /// <returns>The finding.</returns>
    internal static string DidNotComplete(string subject, string outcome, int executed) =>
        "TRN003: " + subject + " did not complete — ResultSummary/@outcome is '" + outcome
            + "' after " + Count(executed) + ", and no failing test explains it. The console prints"
            + " 'Passed!' for the batches that reported before the host died; the tests that never"
            + " ran are in no count at all. Re-run this assembly on its own to see them.";

    /// <summary>
    /// The finding for a results file that cannot become a manifest row: <c>TRN004</c> when it
    /// names no assembly, <c>TRN011</c> when it names one but did not run out of a target framework
    /// directory. One method, because both <c>check</c> and <c>update</c> must say the same thing
    /// about the same file.
    /// </summary>
    /// <param name="report">The file.</param>
    /// <returns>The finding.</returns>
    internal static string NamesNoRow(TrxReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return report.Assembly is null
            ? Unattributed(report.File)
            : NotAFrameworkDirectory(report.File, report.Assembly, report.OutputDirectory ?? "?");
    }

    /// <summary>TRN004 — a results file that attributes to no assembly.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The finding.</returns>
    internal static string Unattributed(string file) =>
        "TRN004: " + file + " reported no test result, so which assembly it covers is unknowable."
            + " A run that dies before its first batch leaves exactly this.";

    /// <summary>TRN005 — an expected assembly produced no results at all.</summary>
    /// <param name="subject">The declared assembly.</param>
    /// <returns>The finding.</returns>
    internal static string NoResultsForAssembly(string subject) =>
        "TRN005: " + subject + " is declared in " + TestAssemblyManifest.RelativePath
            + " but produced no results. Nothing in the results directory can say so — an assembly"
            + " that never reported leaves nothing behind — which is why the expected set is"
            + " committed rather than inferred from the run.";

    /// <summary>TRN006 — fewer tests ran than the manifest records.</summary>
    /// <param name="subject">The assembly.</param>
    /// <param name="executed">What ran.</param>
    /// <param name="minimum">What the manifest records.</param>
    /// <returns>The finding.</returns>
    internal static string Short(string subject, int executed, int minimum) =>
        "TRN006: " + subject + " executed " + Number(executed) + " tests, below the recorded "
            + Number(minimum) + ". Either tests were lost, or the floor is stale — refresh it with"
            + " `test-gate update` in the same commit that removes them.";

    /// <summary>TRN007 — results for an assembly the manifest does not declare.</summary>
    /// <param name="subject">The assembly.</param>
    /// <returns>The finding.</returns>
    internal static string Undeclared(string subject) =>
        "TRN007: " + subject + " reported results but is not in " + TestAssemblyManifest.RelativePath
            + ", so nothing floors it and its absence from a later run would go unnoticed."
            + " Add it with `test-gate update`.";

    /// <summary>TRN008 — an assembly reported failures, and which.</summary>
    /// <param name="report">The assembly's results.</param>
    /// <returns>
    /// The finding, then one line for each of the first failed tests. Those lines are indented: build.yml
    /// looks for codes at the start of a line, and a test's own message may quote one.
    /// </returns>
    internal static string Failures(TrxReport report) =>
        "TRN008: " + report.Subject + " reported " + Number(report.Failed) + " failing test"
            + (report.Failed == 1 ? string.Empty : "s") + "."
            + string.Concat(report.FailedTests.Select(test =>
                "\n  " + test.Name + (test.Reason.Length == 0 ? string.Empty : ": " + test.Reason)))
            + (report.Failed > report.FailedTests.Count && report.FailedTests.Count > 0
                ? "\n  and " + Number(report.Failed - report.FailedTests.Count) + " more"
                : string.Empty);

    /// <summary>TRN009 — two results files claim the same assembly.</summary>
    /// <param name="subject">The assembly.</param>
    /// <param name="files">The files, in the order they were read.</param>
    /// <returns>The finding.</returns>
    internal static string Duplicate(string subject, IEnumerable<string> files) =>
        "TRN009: " + subject + " has results in more than one file (" + string.Join(", ", files)
            + "), so this directory holds more than one run and no count in it belongs to a single"
            + " one. Give each run its own --results-directory.";

    /// <summary>TRN010 — the manifest itself cannot be trusted.</summary>
    /// <param name="reason">What is wrong with it.</param>
    /// <returns>The finding.</returns>
    internal static string InvalidManifest(string reason) =>
        "TRN010: " + TestAssemblyManifest.RelativePath + " is invalid — " + reason;

    /// <summary>TRN010 — the manifest could not be read at all.</summary>
    /// <param name="reason">What stopped the read.</param>
    /// <returns>The finding.</returns>
    internal static string UnreadableManifest(string reason) =>
        "TRN010: " + TestAssemblyManifest.RelativePath + " could not be read — " + reason;

    /// <summary>TRN011 — an assembly that did not run out of a target framework directory.</summary>
    /// <param name="file">The file.</param>
    /// <param name="assembly">The assembly it names.</param>
    /// <param name="directory">The directory it ran out of.</param>
    /// <returns>The finding.</returns>
    internal static string NotAFrameworkDirectory(string file, string assembly, string directory) =>
        "TRN011: " + file + " records " + assembly + " running out of '" + directory
            + "', which is not a target framework directory, so there is no row it can be matched"
            + " to. Output is always bin/<Configuration>/<TFM>/ (Directory.Build.props, FS-00 §5);"
            + " a RID-scoped or re-rooted run is not the run "
            + TestAssemblyManifest.RelativePath + " describes.";

    /// <summary>
    /// TRN012 — the volume the results directory sits on is below the floor. The one finding about
    /// the machine rather than the run, and the reason it is worth a code of its own: every other
    /// shape a full volume produces here blames the tree.
    /// </summary>
    /// <param name="results">The results directory, repo-relative.</param>
    /// <param name="available">Mebibytes available on its volume.</param>
    /// <param name="floor">The floor, in mebibytes.</param>
    /// <returns>The finding.</returns>
    internal static string OutOfSpace(string results, long available, long floor) =>
        "TRN012: " + Number(available) + " MiB free on the volume holding '" + results
            + "', below the " + Number(floor) + " MiB floor. A run cannot be recorded faithfully on"
            + " a volume with no room: a TRX truncated mid-write reads as TRN002, one never written"
            + " as TRN005, one that stopped early as TRN006 — and none of those is a fact about this"
            + " tree. Reclaim space first; re-running into the same volume asks the same question"
            + " of the same box. Set the floor with --min-free-mb, or --min-free-mb 0 to read an"
            + " archive on a box whose free space says nothing about the run that produced it.";

    /// <summary>The one line a green run prints, so a reader need not open anything.</summary>
    /// <param name="assemblies">How many assemblies reported.</param>
    /// <param name="executed">How many tests ran across all of them.</param>
    /// <returns>The summary line.</returns>
    internal static string Verdict(int assemblies, int executed) =>
        "test-gate: " + Number(assemblies) + " assemblies reported, " + Number(executed)
            + " tests executed, none aborted, none short.";

    /// <summary>The line <c>space</c> prints when the volume is above the floor.</summary>
    /// <param name="results">The results directory, repo-relative.</param>
    /// <param name="available">Mebibytes available, or null when the volume could not be read.</param>
    /// <param name="floor">The floor, in mebibytes.</param>
    /// <returns>The summary line.</returns>
    internal static string SpaceVerdict(string results, long? available, long floor) =>
        available is null
            ? "test-gate: the volume holding '" + results + "' could not be measured, so the "
                + Number(floor) + " MiB floor was not applied."
            : "test-gate: " + Number(available.Value) + " MiB free on the volume holding '" + results
                + "', at or above the " + Number(floor) + " MiB floor.";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Count(int executed) =>
        Number(executed) + (executed == 1 ? " test had reported" : " tests had reported");
}
