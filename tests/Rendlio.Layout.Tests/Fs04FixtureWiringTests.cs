using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The wiring FS-00 §7 and §11 require of every fixture this child landed: a directory with its
/// input and its README, a registry entry that lists it, and a row in FS-04's own Fixtures table.
/// </summary>
/// <remarks>
/// <c>gen-features validate</c> already enforces most of this (REG003–REG006) and
/// <c>fixture-verdicts check</c> enforces the ledger, both through <c>dotnet test rendlio.sln</c>.
/// What neither can see is <em>which</em> entry claims a fixture, or whether FS-04's own table
/// mentions it at all — REG006 is satisfied by any entry, and the Fixtures table is not machine-read
/// anywhere. Those two are what this class adds.
/// </remarks>
public sealed class Fs04FixtureWiringTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";
    private const string Registry = "spec/features.yaml";

    [Theory]
    [InlineData(CfFixtureNames.PriorityStop)]
    [InlineData(CfFixtureNames.BlanksErrors)]
    [InlineData(CfFixtureNames.ExpressionDetect)]
    [InlineData(CfFixtureNames.PivotDetect)]
    public void Each_fixture_is_a_directory_with_an_input_and_a_README(string fixture)
    {
        // FS-00 §11's layout. The README is where a fixture's intent and its Excel verdict are
        // declared, and `spec/fixtures/README.md` §4 makes the second of those a gate.
        File.Exists(LayoutRepoPaths.FixtureInput(fixture)).ShouldBeTrue(fixture);
        File.Exists(Path.Combine(LayoutRepoPaths.Fixture(fixture), "README.md")).ShouldBeTrue(fixture);
        new FileInfo(LayoutRepoPaths.FixtureInput(fixture)).Length.ShouldBeLessThan(200 * 1024, fixture);
    }

    [Theory]
    [InlineData(Features.F_CF_Blanks, CfFixtureNames.BlanksErrors)]
    [InlineData(Features.F_CF_Errors, CfFixtureNames.BlanksErrors)]
    [InlineData(Features.F_CF_Expression, CfFixtureNames.ExpressionDetect)]
    [InlineData(Features.F_CF_Pivot, CfFixtureNames.PivotDetect)]
    [InlineData(Features.F_CF_Dxf, CfFixtureNames.PriorityStop)]
    public void The_registry_entry_that_owns_a_fixture_lists_it(string featureId, string fixture)
    {
        // REG006 only asks that *some* entry list a fixture, so a fixture attached to the wrong
        // feature passes the tool and tells a reader the wrong thing. These five pairs are the
        // mapping this child intends.
        string entry = LayoutRepoPaths.Doc(Registry).Split('\n')
            .SingleOrDefault(line => line.Contains("id: " + featureId + ",", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{Registry} has no entry for {featureId}.");

        entry.ShouldContain("fixtures: [", Case.Sensitive);
        entry.ShouldContain(fixture, Case.Sensitive);
    }

    [Theory]
    [InlineData(CfFixtureNames.PriorityStop)]
    [InlineData(CfFixtureNames.BlanksErrors)]
    [InlineData(CfFixtureNames.ExpressionDetect)]
    [InlineData(CfFixtureNames.PivotDetect)]
    public void FS_04s_own_Fixtures_table_names_each_one(string fixture)
    {
        // The FS is the requirement, and its Fixtures table is where a reader looks for what a
        // fixture is meant to exercise. Nothing machine-reads that table, so this is the only thing
        // that keeps it in step with the tree.
        string document = LayoutRepoPaths.Doc(Fs04);
        int start = document.IndexOf("\n## Fixtures", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "FS-04 has no Fixtures section.");

        int end = document.IndexOf("\n## ", start + 3, StringComparison.Ordinal);
        string section = end < 0 ? document[start..] : document[start..end];

        section.ShouldContain("| " + fixture + " |", Case.Sensitive);
    }

    [Fact]
    public void The_ledger_carries_a_row_for_every_one_of_them()
    {
        // `fixture-verdicts check` enforces this over the whole tree; naming the four here is what
        // makes a *removed* row read as this child's regression rather than as somebody else's.
        string ledger = LayoutRepoPaths.Doc("spec/excel-verdicts.json");

        foreach (string fixture in CfFixtureNames.All)
        {
            ledger.ShouldContain("spec/fixtures/" + fixture + "/input.xlsx", Case.Sensitive);
        }
    }

    [Fact]
    public void The_two_workbooks_Excel_refuses_declare_the_refusal_in_their_own_README()
    {
        // `spec/fixtures/README.md` §4 step 4: a refusal is only "by design" if a README says so,
        // and the probe driver can never promote one on its own. Both of these were measured —
        // the record is cited from each README — so the declaration is a reading of evidence
        // rather than a claim.
        foreach (string fixture in new[] { CfFixtureNames.PriorityStop, CfFixtureNames.BlanksErrors })
        {
            string readme = File.ReadAllText(Path.Combine(LayoutRepoPaths.Fixture(fixture), "README.md"));

            readme.ShouldContain("Excel verdict: refuses-by-design", Case.Sensitive);
            readme.ShouldContain("FS-04-cf-evaluation-fixture-load.md", Case.Sensitive);
        }

        File.Exists(Path.Combine(
                LayoutRepoPaths.Root,
                "docs", "internal", "oracle-probes", "FS-04-cf-evaluation-fixture-load.md"))
            .ShouldBeTrue();
    }

    [Fact]
    public void FS_04s_open_decision_12_records_the_case_folding_divergence()
    {
        // The row CfTextFold's measurement earned. Pinned because the alternative to raising it was
        // shipping a bespoke folding table silently, and a row that quietly disappears would leave
        // the code diverging from §5.1's wording with nothing saying so.
        string row = Array.Find(
                LayoutRepoPaths.Doc(Fs04).Split('\n'),
                static line => line.StartsWith("| 12 |", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("FS-04 has no open-decision row 12.");

        row.ShouldContain("CfTextFold", Case.Sensitive);
        foreach (string code in new[] { "U+212A", "U+212B", "U+1E9E", "U+03F4", "U+2126" })
        {
            row.ShouldContain(code, Case.Sensitive);
        }
    }

    [Fact]
    public void FS_04s_open_decision_13_records_the_unstated_rule_for_a_twins_cfvos()
    {
        // §1's twin-merge bullet states the override for the x14 attributes and for the ten members
        // with no classic source, and says nothing about the twin's two x14:cfvo children — while
        // §1's read list and §5.9 both name autoMin/autoMax. `CfTwinMerge.Override` implements the
        // documented fallback (the classic pair stands) and this row is what says so out loud; a
        // row that quietly disappeared would leave the merge silently answering an open question.
        OpenRow(13).ShouldContain("autoMin", Case.Sensitive);
        OpenRow(13).ShouldContain("x14:cfvo", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_14_records_what_the_unread_content_flag_cannot_carry()
    {
        // §1 routes "any other x14-only rule content" to W2507/W2501 and §2 records the fact as one
        // boolean, which cannot separate §5.10's custom icons (approximated, still rendered) from
        // §4's formula cfvo (unsupported, not applied). The routing shipped keys on the matched
        // classic rule instead, and W2501's operand-shaped template takes a fixed subject — both
        // inferences, so both are written down here rather than left in a code comment.
        OpenRow(14).ShouldContain("CarriesUnreadContent", Case.Sensitive);
        OpenRow(14).ShouldContain("W2507", Case.Sensitive);
        OpenRow(14).ShouldContain("W2501", Case.Sensitive);
    }

    [Fact]
    public void Every_open_decision_row_of_FS_04_carries_a_number_no_other_row_carries()
    {
        // Two branches off one base both pick "the next number" and git merges both rows with no
        // conflict, after which two questions share an id and one of the pins above starts reading
        // the other's row. Cheap to assert, and it fails at the rebase rather than in review.
        string[] ids =
        [
            .. LayoutRepoPaths.Doc(Fs04).Split('\n')
                .Where(static line => line.StartsWith("| ", StringComparison.Ordinal))
                .Select(static line => line.Split('|')[1].Trim().Trim('~'))
                .Where(static cell => cell.Length > 0 && cell.All(char.IsAsciiDigit)),
        ];

        ids.ShouldBeUnique();
        ids.Length.ShouldBe(14);
    }

    /// <summary>The open-decisions row with a given number.</summary>
    private static string OpenRow(int number)
    {
        string prefix = string.Create(CultureInfo.InvariantCulture, $"| {number} |");

        return Array.Find(
                LayoutRepoPaths.Doc(Fs04).Split('\n'),
                line => line.StartsWith(prefix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"FS-04 has no open-decision row {number}.");
    }
}
