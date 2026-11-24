namespace Rendlio.Harness;

/// <summary>
/// The harness's reading of an FS-09 §2 compat report: the three lists a measurement consumes, and
/// what it does with a document that is not one.
/// </summary>
/// <remarks>
/// Every row here is about a foreign document. The compat report is the engine's public contract and
/// <c>schemas/compat-report.v1.schema.json</c> is its source of truth, so the reader's job is to
/// take what is well formed and to invent nothing from what is not: a feature id read out of a
/// half-written entry becomes an <c>HRN012</c> against a file, and a substitution read the same way
/// becomes a MAJOR (FS-13 §3 step 5e).
/// </remarks>
public sealed class CompatReportFactsTests
{
    private const string Minimal = """
        {
          "schemaVersion": "1.0",
          "features": [
            { "id": "F-CHT-stacked", "status": "unsupported", "count": 2 },
            { "id": "F-NUM-locale", "status": "approximated", "count": 1 }
          ],
          "fonts": {
            "substitutions": [ { "requested": "Calibri", "used": "Carlito", "reason": "metric-substitute" } ],
            "missing": [ "Aptos Narrow" ]
          }
        }
        """;

    [Fact]
    public void The_three_lists_are_read_in_the_reports_own_order()
    {
        CompatReportFacts facts = CompatReportFacts.Read(Minimal).ShouldNotBeNull();

        facts.Features.Select(entry => entry.Id).ShouldBe(
            ["F-CHT-stacked", "F-NUM-locale"],
            ignoreOrder: false);
        facts.Features[0].Status.ShouldBe("unsupported");
        facts.Features[0].Count.ShouldBe(2);

        facts.Substitutions.ShouldHaveSingleItem().ShouldBe(
            new FontSubstitution("Calibri", "Carlito", "metric-substitute"));
        facts.MissingFonts.ShouldBe(["Aptos Narrow"]);
    }

    [Fact]
    public void A_report_that_will_not_parse_reads_as_no_report_rather_than_an_empty_one()
    {
        // The distinction RUBRIC §8 turns on: an absent features[] entry is a failure, and a report
        // nobody could read is the test having no subject.
        CompatReportFacts.Read("{ \"features\": [").ShouldBeNull();
        CompatReportFacts.Read("[]").ShouldBeNull();
        CompatReportFacts.Read("\"a string\"").ShouldBeNull();
    }

    [Fact]
    public void A_report_with_none_of_the_three_sections_reads_as_empty()
    {
        CompatReportFacts facts = CompatReportFacts.Read("{ \"schemaVersion\": \"1.0\" }").ShouldNotBeNull();

        facts.Features.ShouldBeEmpty();
        facts.Substitutions.ShouldBeEmpty();
        facts.MissingFonts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{ \"features\": [ { \"status\": \"unsupported\", \"count\": 1 } ] }")]
    [InlineData("{ \"features\": [ { \"id\": \"F-CHT-stacked\", \"count\": 1 } ] }")]
    [InlineData("{ \"features\": [ \"F-CHT-stacked\" ] }")]
    [InlineData("{ \"features\": { \"id\": \"F-CHT-stacked\" } }")]
    public void A_feature_entry_missing_an_id_or_a_status_is_skipped_rather_than_defaulted(string json)
    {
        CompatReportFacts.Read(json).ShouldNotBeNull().Features.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{ \"features\": [ { \"id\": \"F-A\", \"status\": \"unsupported\" } ] }")]
    [InlineData("{ \"features\": [ { \"id\": \"F-A\", \"status\": \"unsupported\", \"count\": \"1\" } ] }")]
    [InlineData("{ \"features\": [ { \"id\": \"F-A\", \"status\": \"unsupported\", \"count\": 1.5 } ] }")]
    public void A_count_that_is_absent_or_not_an_integer_reads_as_zero(string json)
    {
        // RUBRIC §8 requires "count >= 1", so the reading that cannot invent a pass is the honest
        // one: an entry whose count nobody could read has not been shown to describe an occurrence.
        CompatReportFacts.Read(json).ShouldNotBeNull().Features.ShouldHaveSingleItem().Count.ShouldBe(0);
    }

    [Theory]
    [InlineData("{ \"fonts\": { \"substitutions\": [ { \"used\": \"Carlito\" } ] } }")]
    [InlineData("{ \"fonts\": { \"substitutions\": [ { \"requested\": \"Calibri\" } ] } }")]
    [InlineData("{ \"fonts\": { \"substitutions\": \"Calibri\" } }")]
    [InlineData("{ \"fonts\": [ ] }")]
    public void A_substitution_missing_a_side_is_skipped(string json)
    {
        CompatReportFacts.Read(json).ShouldNotBeNull().Substitutions.ShouldBeEmpty();
    }

    [Fact]
    public void A_substitution_with_no_reason_keeps_both_sides()
    {
        // The two sides are what FS-13 §3 step 5e and RUBRIC §8's clause read; the reason is prose
        // beside them, so an entry without one is still a substitution that happened.
        CompatReportFacts.Read("{ \"fonts\": { \"substitutions\": [ { \"requested\": \"Calibri\", \"used\": \"Carlito\" } ] } }")
            .ShouldNotBeNull()
            .Substitutions.ShouldHaveSingleItem()
            .ShouldBe(new FontSubstitution("Calibri", "Carlito", string.Empty));
    }

    [Fact]
    public void A_missing_font_entry_that_is_not_a_non_empty_string_is_skipped()
    {
        CompatReportFacts.Read("{ \"fonts\": { \"missing\": [ \"Aptos\", 7, null, \"\" ] } }")
            .ShouldNotBeNull()
            .MissingFonts.ShouldBe(["Aptos"]);
    }

    [Fact]
    public void The_empty_facts_declare_nothing_in_any_of_the_three_lists()
    {
        CompatReportFacts.Empty.Features.ShouldBeEmpty();
        CompatReportFacts.Empty.Substitutions.ShouldBeEmpty();
        CompatReportFacts.Empty.MissingFonts.ShouldBeEmpty();
    }

    [Fact]
    public void Rubric_8s_admitted_statuses_are_fs09s_four_less_rendered()
    {
        // The set is stated as data, so this is the row that keeps it a subtraction rather than a
        // list somebody typed. FS-09 §3's own table is held against these four in
        // tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests, which can also reach the
        // engine's own enum.
        FeatureStatuses.All.ShouldBe(["rendered", "approximated", "unsupported", "skipped"], ignoreOrder: false);
        FeatureStatuses.HonestlyFlagged.ShouldBe(
            [.. FeatureStatuses.All.Where(status => !string.Equals(status, FeatureStatuses.Rendered, StringComparison.Ordinal))],
            ignoreOrder: false);
    }
}
