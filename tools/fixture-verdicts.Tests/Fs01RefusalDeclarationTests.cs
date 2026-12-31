using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// The two <c>refuses-by-design</c> rows FS-01 §4.7's and §4.10's fixtures land with, checked
/// against the probe record that is their whole justification.
/// <para>
/// <c>refuses-by-design</c> is the one verdict a human may write without a probe run behind it
/// (<see cref="Verdict.NeedsExcelBuild"/> returns false for it), and it is the one verdict that
/// removes the gate's demand for a remediation owner. Both together make it the one resolution
/// that could launder an accidentally-broken fixture past <c>check</c> — the exact failure
/// <c>spec/fixtures/README.md</c> §1 says the ledger exists to prevent. The gate cannot catch it:
/// no file check can open Excel. What catches it is the evidence trail —
/// the unpublished oracle-probe record FS-01-merged-overlap-and-print-settings-refusals bisected
/// each package down to the constructs Excel actually refuses, and both fixture READMEs declare
/// them per <c>spec/fixtures/README.md</c> §4 steps 3–4.
/// </para>
/// <para>
/// That trail is three documents plus the ledger, and until this class nothing failed when one of
/// them moved alone. Same mechanism, and the same reason, as
/// <c>RealRepositoryTests.The_committed_ledger_agrees_with_the_recorded_probe_run_for_all_nine_of_its_inputs</c>,
/// which does this for the earlier probe record, and as
/// <c>tests/Rendlio.Ooxml.Tests/Fs01ProbeEvidenceTests</c>. Nothing here goes near Excel: every
/// assertion is over committed text, so it runs on any OS.
/// </para>
/// </summary>
public sealed class Fs01RefusalDeclarationTests
{
    /// <summary>
    /// How the ledger and both READMEs name the probe record. The record itself is kept outside
    /// this repository, so the facts that read its tables are skipped rather than deleted.
    /// </summary>
    private const string ProbeRecord =
        "unpublished oracle-probe record FS-01-merged-overlap-and-print-settings-refusals";

    /// <summary>The Excel build both rows name, and the one the record says it observed.</summary>
    private const string ObservedBuild = "16.0.20326";

    /// <summary>The two workbooks, and the README that has to declare each one's refusal.</summary>
    private static readonly (string Workbook, string Readme)[] Refusals =
    [
        ("spec/fixtures/PARSE/merged-overlap/input.xlsx", "spec/fixtures/PARSE/merged-overlap/README.md"),
        ("spec/fixtures/PARSE/print-settings/input.xlsx", "spec/fixtures/PARSE/print-settings/README.md"),
    ];

    /// <summary>One probe-record table row whose last cell is Excel's verdict.</summary>
    /// <param name="Label">The variant, as the row's first cell names it.</param>
    /// <param name="Opens">True when Excel opened it.</param>
    private sealed record Measurement(string Label, bool Opens);

    [Fact]
    public void Both_workbooks_are_declared_refused_by_design_and_say_where_it_was_measured()
    {
        var ledger = LoadLedger().ToDictionary(row => row.Path, StringComparer.Ordinal);

        foreach ((string workbook, string readme) in Refusals)
        {
            ledger.ShouldContainKey(workbook);
            VerdictRow row = ledger[workbook];

            row.Verdict.ShouldBe(Verdict.RefusesByDesign, workbook);

            // Neither is a resource-exhaustion payload, so neither may suppress its own
            // observation — the flag is spent on exactly one workbook and
            // RealRepositoryTests.The_only_workbook_kept_out_of_excel_… keeps it there.
            row.UnsafeToProbe.ShouldBeFalse(workbook);

            // The licence Verdict.NeedsExcelBuild grants refuses-by-design is that a README may
            // carry the verdict with no build named. These two do not use it: both were probed,
            // and the build is what ties the declaration to the run that measured it. Drop it and
            // the row still loads — which is why it needs a test rather than the loader.
            row.ExcelBuild.ShouldBe(ObservedBuild, workbook);

            // Evidence reaching neither the declaration nor the bisect is a claim about Excel with
            // nothing behind it — what spec/fixtures/README.md §"If you have no Windows machine
            // with Excel" calls the one thing the mechanism exists to make impossible.
            row.Evidence.ShouldContain(readme);
            row.Evidence.ShouldContain(ProbeRecord);
        }
    }

    private static void Opens(List<Measurement> measured, string label) =>
        Observed(measured, label).ShouldBeTrue($"{ProbeRecord} records '{label}' as opening");

    private static bool Observed(List<Measurement> measured, string label)
    {
        Measurement[] rows =
            [.. measured.Where(row => string.Equals(row.Label, label, StringComparison.Ordinal))];

        rows.Length.ShouldBe(1, $"{ProbeRecord} states '{label}' exactly once");
        return rows[0].Opens;
    }

    private static IReadOnlyList<VerdictRow> LoadLedger()
    {
        VerdictLedger.Result loaded = VerdictLedger.Load(RepoRoot.Path);
        loaded.Findings.ShouldBeEmpty();
        return loaded.Rows.ShouldNotBeNull();
    }
}
