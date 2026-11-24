using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The harness's reader of a compat report, held against a document the engine's own serializer
/// wrote — the three lists RUBRIC §8 measures, read off the shape FS-09 §2 actually produces.
/// </summary>
/// <remarks>
/// <para><strong>Why against the serializer rather than against JSON written by hand.</strong>
/// <c>CompatReportFactsTests</c> covers the reader's defences — a half-written entry, a count that
/// is not a number, a root that is not an object — over documents that suite composes itself. What
/// no row covers is the shape the engine writes, and that is the half RUBRIC §8's verdict rests on:
/// <c>CompatReportFacts</c> looks up member names off the wire (<c>features</c>,
/// <c>fonts.substitutions</c>, <c>fonts.missing</c>) because its project may reference no engine
/// assembly at all (<c>EngineEdgeContainmentTests</c>), so nothing but a test can hold the two
/// sides together.</para>
/// <para><strong>And the two arms fail differently, which is why this is worth a row.</strong> A
/// member renamed under <c>features[]</c> makes every obligation a miss: the gate blocks, loudly and
/// wrongly, but it blocks. A member renamed under <c>fonts</c> is silent — an empty
/// <c>fonts.missing</c> is indistinguishable from a run that substituted nothing, so §8's
/// <c>ofl-only</c> clause would become dead code that still looked alive, which is the one failure
/// mode that criterion exists to prevent.</para>
/// <para>This assembly, because it is the only one that can see both sides: the reader through the
/// tool's own reference, and <c>Rendlio.Report</c> through the test-only one this project already
/// keeps for the registry (<c>FeatureRegistryTests</c>) and for FS-09 §3's status vocabulary
/// (<c>HonestFlaggingFixtureTests</c>). The tool itself binds no type from it, and
/// <c>HrnTableTests</c> reads the tool assembly's reference list to say so.</para>
/// </remarks>
public sealed class CompatReportContractTests
{
    /// <summary>A file id, for the diagnostics a result carries.</summary>
    private const string Id = "PUB-0113";

    /// <summary>The profile RUBRIC §8's substitution clause runs under.</summary>
    private const string OflOnly = "ofl-only";

    [Fact]
    public void The_reader_finds_every_deviation_a_convert_report_declares()
    {
        Report.ReportBuilder builder = Accumulator();
        builder.Add(Report.Features.F_NUM_Locale, Report.FeatureStatus.Approximated, Where, "detail");
        builder.Add(Report.Features.F_CHT_Area, Report.FeatureStatus.Unsupported, Where, "detail");
        builder.Add(Report.Features.F_CHT_Area, Report.FeatureStatus.Unsupported, Where, "detail");
        builder.Add(Report.Features.F_PARSE_Macros, Report.FeatureStatus.Skipped, Where);

        CompatReportFacts facts = Read(builder, Report.ReportMode.Convert);

        // Id, status token and count, all three, for each of the three statuses RUBRIC §8 admits.
        // The count is the one that cannot be read off a schema: §8 needs "count >= 1" and the
        // engine writes the number of occurrences it aggregated.
        facts.Features.Select(static entry => (entry.Id, entry.Status, entry.Count)).ShouldBe(
            [
                (Report.Features.F_CHT_Area, FeatureStatuses.Unsupported, 2),
                (Report.Features.F_NUM_Locale, FeatureStatuses.Approximated, 1),
                (Report.Features.F_PARSE_Macros, FeatureStatuses.Skipped, 1),
            ],
            ignoreOrder: false);

        // And the rule over it: two obligations the report flagged, met.
        HonestFlagging.Evaluate(
                Id,
                [Report.Features.F_CHT_Area, Report.Features.F_PARSE_Macros],
                facts,
                OflOnly)
            .Misses.ShouldBeEmpty();
    }

    [Fact]
    public void A_convert_report_carries_no_rendered_entry_so_that_arm_of_rubric_8_is_an_absence()
    {
        // FS-09 §3: a convert report lists only deviations, and ReportBuilder.Build drops every
        // `rendered` entry unless the mode is diagnose. FS-13 §3 step 1 renders with
        // `sheets convert` (RendlioSheetsCli.Arguments), so on a corpus file the status RUBRIC §8
        // names first — "never `rendered`" — cannot appear in the document at all: a feature the
        // engine believes it drew faithfully is simply absent.
        //
        // Both readings are misses, which is what makes the difference safe to state: the arm is
        // defensive rather than dead, and it is the reason for the miss that moves. Recorded here
        // because a reader of harness-honesty-rendered would otherwise take that fixture for a
        // document a corpus run can produce.
        Report.ReportBuilder builder = Accumulator();
        builder.Add(Report.Features.F_CHT_Area, Report.FeatureStatus.Rendered, Where);

        CompatReportFacts converted = Read(builder, Report.ReportMode.Convert);
        converted.Features.ShouldBeEmpty();

        HonestFlaggingMiss absent = HonestFlagging
            .Evaluate(Id, [Report.Features.F_CHT_Area], converted, OflOnly)
            .Misses.ShouldHaveSingleItem();

        absent.Subject.ShouldBe(Report.Features.F_CHT_Area);
        absent.Reason.ShouldContain("no features[] entry");

        // The same accumulator built as a diagnose report does carry it, with the token FS-09 §3
        // spells and the harness compares against ordinally.
        CompatReportFacts diagnosed = Read(builder, Report.ReportMode.Diagnose);
        diagnosed.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatuses.Rendered);

        HonestFlaggingMiss rendered = HonestFlagging
            .Evaluate(Id, [Report.Features.F_CHT_Area], diagnosed, OflOnly)
            .Misses.ShouldHaveSingleItem();

        rendered.Subject.ShouldBe(Report.Features.F_CHT_Area);
        rendered.Reason.ShouldContain("status '" + FeatureStatuses.Rendered + "' count 1");
    }

    [Fact]
    public void The_reader_finds_the_two_font_lists_the_ofl_only_clause_compares()
    {
        // The silent arm. Both members are read out of the report's `fonts` object, and the clause
        // is one list against the other, so a rename on either side leaves it comparing two empty
        // sets and reporting nothing.
        Report.ReportBuilder builder = Accumulator();
        builder.AddFontSubstitution(new Report.FontSubstitution(
            "Calibri",
            "Carlito",
            Report.FontSubstitutionReason.MetricSubstitute));
        builder.AddMissingFont("Calibri");

        CompatReportFacts facts = Read(builder, Report.ReportMode.Convert);

        facts.MissingFonts.ShouldBe(["Calibri"]);
        facts.Substitutions.Select(static row => (row.Requested, row.Used)).ShouldBe(
            [("Calibri", "Carlito")],
            ignoreOrder: false);

        // Declared, so the clause is met — the honest case, which is the one a broken reader also
        // reports and the reason the row below is here too.
        HonestFlagging.Evaluate(Id, [], facts, OflOnly).Misses.ShouldBeEmpty();
    }

    [Fact]
    public void A_family_the_engine_reports_missing_without_a_substitution_row_is_a_miss()
    {
        // FS-13 OPEN-29's implemented fallback, over a document the engine wrote: a family reaches
        // fonts.missing only when the conversion resolved it by fallback (FS-06 §1), which is a
        // substitution, so a report that lists one and declares none has not declared what it did.
        Report.ReportBuilder builder = Accumulator();
        builder.AddMissingFont("Calibri");

        CompatReportFacts facts = Read(builder, Report.ReportMode.Convert);
        facts.Substitutions.ShouldBeEmpty();

        HonestFlagging.Evaluate(Id, [], facts, OflOnly)
            .Misses.ShouldHaveSingleItem()
            .Subject.ShouldBe("fonts.substitutions[requested=Calibri]");
    }

    [Fact]
    public void The_reader_reads_the_engines_own_bytes_and_not_a_reserialisation()
    {
        // The document under every row above is the engine's canonical form, so this holds the one
        // property that makes the others contract tests rather than round-trips of this file's own
        // JSON: what CompatReportFacts.Read is given is exactly what `--report` writes.
        Report.ReportBuilder builder = Accumulator();
        builder.Add(Report.Features.F_CHT_Area, Report.FeatureStatus.Unsupported, Where, "detail");
        builder.AddMissingFont("Calibri");

        string json = Report.CompatibilityReportSerializer.ToJson(
            builder.Build(Envelope(Report.ReportMode.Convert)));

        json.ShouldNotContain("\r");
        json.ShouldEndWith("\n");

        using var document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("schemaVersion").GetString()
            .ShouldBe(Report.CompatibilityReport.SchemaVersion);

        // The three member paths the reader looks up, named here so that a rename shows up as this
        // row failing beside the ones above rather than as a reader that quietly finds nothing.
        document.RootElement.GetProperty("features").ValueKind.ShouldBe(JsonValueKind.Array);
        JsonElement fonts = document.RootElement.GetProperty("fonts");
        fonts.GetProperty("substitutions").ValueKind.ShouldBe(JsonValueKind.Array);
        fonts.GetProperty("missing").ValueKind.ShouldBe(JsonValueKind.Array);

        CompatReportFacts facts = CompatReportFacts.Read(json).ShouldNotBeNull();
        facts.Features.ShouldHaveSingleItem().Id.ShouldBe(Report.Features.F_CHT_Area);
        facts.MissingFonts.ShouldBe(["Calibri"]);
    }

    /// <summary>Where the occurrences these rows record happened.</summary>
    /// <remarks>
    /// One location for every entry: <c>ReportBuilder</c> requires one, and none of these rows is
    /// about FS-09 §6's location ordering — <c>Rendlio.Report.Tests</c> owns that.
    /// </remarks>
    private static Report.ReportLocation Where => Report.ReportLocation.ForSheet("Sheet1");

    /// <summary>An accumulator that records no warning, so it needs no message table.</summary>
    /// <returns>The accumulator.</returns>
    private static Report.ReportBuilder Accumulator() => new(Report.WarningMessageTable.Empty);

    /// <summary>Seals an accumulator and reads the document it serialises to.</summary>
    /// <param name="builder">The accumulator.</param>
    /// <param name="mode">Convert — what FS-13 §3 step 1 runs — or diagnose.</param>
    /// <returns>The facts the harness reads out of the engine's own bytes.</returns>
    private static CompatReportFacts Read(Report.ReportBuilder builder, Report.ReportMode mode) =>
        CompatReportFacts
            .Read(Report.CompatibilityReportSerializer.ToJson(builder.Build(Envelope(mode))))
            .ShouldNotBeNull();

    /// <summary>What a run knows at the end, with nothing in it that varies between runs.</summary>
    /// <param name="mode">The report mode.</param>
    /// <returns>The envelope.</returns>
    private static Report.ReportEnvelope Envelope(Report.ReportMode mode) => new(
        new Report.EngineInfo("0.0.0-contract", "2026-01-01"),
        new Report.InputInfo(new string('0', 64), 1024, "workbook.xlsx"),
        new JsonObject(),
        mode,
        PageCount: 1,
        Report.FormulaReport.None,
        Report.Timings.Zero);
}
