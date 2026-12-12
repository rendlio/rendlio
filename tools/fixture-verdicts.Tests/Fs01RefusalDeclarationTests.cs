using System.Text.RegularExpressions;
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

    private const string UnpublishedRecord =
        "reads the probe record, which is kept outside this repository";

    /// <summary>The Excel build both rows name, and the one the record says it observed.</summary>
    private const string ObservedBuild = "16.0.20326";

    /// <summary>The two workbooks, and the README that has to declare each one's refusal.</summary>
    private static readonly (string Workbook, string Readme)[] Refusals =
    [
        ("spec/fixtures/PARSE/merged-overlap/input.xlsx", "spec/fixtures/PARSE/merged-overlap/README.md"),
        ("spec/fixtures/PARSE/print-settings/input.xlsx", "spec/fixtures/PARSE/print-settings/README.md"),
    ];

    /// <summary>
    /// Every construct the bisect isolated as a cause, against the README that has to name it.
    /// Three independent causes for one package and exactly one for the other — the counts are as
    /// much of the finding as the strings are, which is why the negative controls are pinned too.
    /// </summary>
    private static readonly (string Readme, string[] Constructs)[] DeclaredCauses =
    [
        ("spec/fixtures/PARSE/merged-overlap/README.md",
            ["A1:B2", "B2:C3", "A10:XFE12", "A1048575:B1048580"]),
        ("spec/fixtures/PARSE/print-settings/README.md",
            ["<pageMargins left=\"0.7\"/>", "Sparse"]),
    ];

    /// <summary>
    /// The heading both READMEs put their declaration under. Scoping to it is the point: every one
    /// of these constructs is also named in the fixture's Intent table, so a search over the whole
    /// document would pass on a README that describes the markup and declares nothing.
    /// </summary>
    private const string DeclarationHeading = "### Desktop Excel refuses this workbook, and that is declared";

    /// <summary>The six attributes the record's last table measures one at a time.</summary>
    private static readonly string[] MarginAttributes =
        ["left", "right", "top", "bottom", "header", "footer"];

    /// <summary>
    /// A repo-relative path named in prose. Same shape as <c>Fs01ProbeEvidenceTests.Citation</c>,
    /// widened to <c>src/</c> because the probe record cites tool sources as well as fixtures.
    /// </summary>
    private static readonly Regex Citation = new(
        @"(?:spec|docs|tools|tests|src)/[A-Za-z0-9._/-]+",
        RegexOptions.None);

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

    [Fact(Skip = UnpublishedRecord)]
    public void The_probe_record_still_measures_both_refusals_and_its_own_negative_controls()
    {
        List<Measurement> measured = Measurements();

        // Anti-vacuity first: this class reads a markdown document, so an empty or half parse is
        // the failure mode that would make every assertion below pass by saying nothing.
        measured.Count.ShouldBeGreaterThanOrEqualTo(28);
        Doc(ProbeRecord).ShouldContain(ObservedBuild);

        // Both committed packages refuse. That single observation is what the two ledger rows
        // record, and it is the only part of the record the ledger itself restates.
        Measurement[] committed =
            [.. measured.Where(static row => string.Equals(row.Label, "committed", StringComparison.Ordinal))];
        committed.Length.ShouldBe(2);
        committed.ShouldAllBe(static row => !row.Opens);

        // The rest of the record is the part a declaration cannot be trusted without: for each
        // cause, the same package carrying that cause alone (refuses) and carrying it pulled back
        // into contract (opens). A bisect with only the first half of each pair could not tell
        // three causes from one cause and two coincidences.
        Refuses(measured, "A1:B2 + B2:C3");
        Refuses(measured, "A10:XFE12");
        Opens(measured, "A10:XFD12");
        Refuses(measured, "A1048575:B1048580");
        Opens(measured, "A1048575:B1048576");

        // And the control on the whole hypothesis — every cause replaced at once, package opens —
        // which is what rules out a fourth cause hiding behind the three.
        Opens(measured, "A1:B2 + XFD12:XFD13 + D5");

        // print-settings' half: the sheet the fixture README would make you suspect is innocent,
        // and the one that pins §4.10 rule 2 is the guilty one.
        Opens(measured, "Full only (Sparse + Bare blanked)");
        Refuses(measured, "Sparse only (Full + Bare blanked)");
        Opens(measured, "Bare only");
    }

    [Fact(Skip = UnpublishedRecord)]
    public void Every_pageMargins_attribute_is_measured_to_be_individually_required()
    {
        // The whole print-settings declaration rests on one claim: no in-contract markup states a
        // pageMargins element with an attribute absent, so FS-01 §4.10 rule 2 (absent ⇒ null,
        // never a fabricated 0) can only be pinned by bytes Excel refuses. The repo carries no
        // schema and guessing Excel is banned, so the claim is measured — six omissions, each
        // refused, against two controls that open. Lose a row of that table and the declaration
        // goes back to being an assertion.
        List<Measurement> measured = Measurements();

        Opens(measured, "all six stated");
        Opens(measured, "element absent entirely");
        Refuses(measured, "left only");

        foreach (string attribute in MarginAttributes)
        {
            Refuses(measured, $"six minus {attribute}");
        }
    }

    [Fact]
    public void The_causes_each_readme_declares_are_the_ones_the_probe_record_isolated()
    {
        // spec/fixtures/README.md §4 step 4: an intended refusal is declared in the fixture's own
        // README, and only then does the row become refuses-by-design. A README declaring a
        // different cause from the one measured is the same defect as declaring none — so each
        // construct is required on both sides, and the declaration is required to name the verdict
        // it is claiming and the record it is claiming it from. The record half of each pair is
        // not checked here: the record is kept outside this repository.

        foreach ((string readme, string[] constructs) in DeclaredCauses)
        {
            string declaration = Declaration(readme);

            Names(declaration, Verdict.RefusesByDesign, readme);
            Names(declaration, ProbeRecord, readme);
            Names(declaration, ObservedBuild, readme);

            foreach (string construct in constructs)
            {
                Names(declaration, construct, readme);
            }
        }
    }

    [Fact]
    public void Every_repository_path_the_refusal_documents_cite_exists()
    {
        // A dangling pointer in evidence is worse than no pointer — the argument
        // RealRepositoryTests.The_taxonomy_the_findings_point_at_exists makes for the gate's own
        // messages. Both rows point at a document that landed with them and that nothing else in
        // the tree references, so a rename would silently empty the trail.
        var ledger = LoadLedger().ToDictionary(row => row.Path, StringComparer.Ordinal);
        List<string> sources =
        [
            .. Refusals.Select(refusal => Doc(refusal.Readme)),
            .. Refusals.Select(refusal => ledger[refusal.Workbook].Evidence),
        ];

        var cited = new List<string>();
        var missing = new List<string>();
        foreach (string source in sources)
        {
            foreach (Match match in Citation.Matches(source))
            {
                string path = match.Value.TrimEnd('.', ',', ';', ':', ')', '/');
                cited.Add(path);
                string absolute = RepoLocator.Absolute(RepoRoot.Path, path);
                if (!File.Exists(absolute) && !Directory.Exists(absolute))
                {
                    missing.Add(path);
                }
            }
        }

        missing.ShouldBeEmpty();

        // Anti-vacuity again: a regex that stopped matching would report nothing missing. The
        // probe record is not among the sources: it is kept outside this repository.
        cited.ShouldContain("spec/excel-verdicts.json");
        cited.Count.ShouldBeGreaterThanOrEqualTo(15);
    }

    // ---- helpers ----

    /// <summary>Asserts a document still states something, naming the document when it does not.</summary>
    /// <param name="document">The document's text.</param>
    /// <param name="expected">What it has to state.</param>
    /// <param name="source">The document's repo-relative path, for the failure message.</param>
    private static void Names(string document, string expected, string source) =>
        document.Contains(expected, StringComparison.Ordinal)
            .ShouldBeTrue($"{source} states '{expected}'");

    private static void Opens(List<Measurement> measured, string label) =>
        Observed(measured, label).ShouldBeTrue($"{ProbeRecord} records '{label}' as opening");

    private static void Refuses(List<Measurement> measured, string label) =>
        Observed(measured, label).ShouldBeFalse($"{ProbeRecord} records '{label}' as refused");

    private static bool Observed(List<Measurement> measured, string label)
    {
        Measurement[] rows =
            [.. measured.Where(row => string.Equals(row.Label, label, StringComparison.Ordinal))];

        rows.Length.ShouldBe(1, $"{ProbeRecord} states '{label}' exactly once");
        return rows[0].Opens;
    }

    /// <summary>
    /// Every table row in the probe record whose last cell is a verdict. The document's tables run
    /// to two and three columns and bold some verdicts and not others, so the parse keys on the
    /// last cell's plain text rather than on a column index.
    /// </summary>
    /// <returns>One entry per measured variant, in document order.</returns>
    private static List<Measurement> Measurements()
    {
        var measured = new List<Measurement>();
        foreach (string line in Doc(ProbeRecord).Split('\n'))
        {
            string row = line.Trim();
            if (!row.StartsWith('|') || !row.EndsWith('|'))
            {
                continue;
            }

            string[] cells = [.. row.Trim('|').Split('|').Select(Plain)];
            if (cells.Length < 2)
            {
                continue;
            }

            if (string.Equals(cells[^1], "opens", StringComparison.Ordinal))
            {
                measured.Add(new Measurement(cells[0], true));
            }
            else if (string.Equals(cells[^1], "refuses", StringComparison.Ordinal))
            {
                measured.Add(new Measurement(cells[0], false));
            }
        }

        return measured;
    }

    private static string Plain(string cell) => cell
        .Replace("**", string.Empty, StringComparison.Ordinal)
        .Replace("`", string.Empty, StringComparison.Ordinal)
        .Trim();

    private static string Doc(string relative) =>
        File.ReadAllText(RepoLocator.Absolute(RepoRoot.Path, relative));

    /// <summary>
    /// A fixture README's declaration section — <see cref="DeclarationHeading"/> up to the next
    /// heading. Fails rather than returning the whole document when the heading is gone, because
    /// "the section is missing" and "the section says nothing" are the same defect here.
    /// </summary>
    /// <param name="readme">The README's repo-relative path.</param>
    /// <returns>The section's text.</returns>
    private static string Declaration(string readme)
    {
        string text = Doc(readme);
        int start = text.IndexOf(DeclarationHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"{readme} carries a '{DeclarationHeading}' section");

        int next = text.IndexOf("\n#", start + DeclarationHeading.Length, StringComparison.Ordinal);
        string section = next < 0 ? text[start..] : text[start..next];

        // Anti-vacuity: a heading with nothing under it would satisfy every Names() call that
        // happened to match the heading's own words.
        section.Length.ShouldBeGreaterThan(400, readme);
        return section;
    }

    private static IReadOnlyList<VerdictRow> LoadLedger()
    {
        VerdictLedger.Result loaded = VerdictLedger.Load(RepoRoot.Path);
        loaded.Findings.ShouldBeEmpty();
        return loaded.Rows.ShouldNotBeNull();
    }
}
