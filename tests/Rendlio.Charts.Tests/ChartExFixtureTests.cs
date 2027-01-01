using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <c>spec/fixtures/CHT/chartex</c> through the engine — the three assertions that fixture's
/// README states, which FS-01 §2.1's <c>chartEx</c> row is what makes reachable.
/// </summary>
/// <remarks>
/// <para><b>The counterpart of <see cref="Fs05Open13ChartExFixtureTests"/>, on the other side of
/// the reader.</b> That class reads the package straight out of the container and asserts what
/// Excel wrote; this one hands the same bytes to the stages and asserts what this engine makes of
/// them. The split is the one <see cref="ChartFixtureTests"/> and
/// <see cref="Fs05M4ProbeFixtureTests"/> already draw for <c>CHT/detect-families</c> and RE-1163's
/// probes: a claim about bytes and a claim about behaviour fail for different reasons and should
/// not fail together.</para>
/// <para><b>What the relationship row buys, measured rather than argued.</b> Both parts are reached
/// by the OPC part graph, which FS-01 §2 builds from <c>.rels</c> parts alone. The drawing's
/// <c>mc:AlternateContent</c> — the <c>mc:Choice Requires="cx1"</c> that
/// <see cref="Fs05Open13ChartExFixtureTests"/> pins — cannot reach that graph, so it does not gate
/// any assertion here: <c>xl/drawings/_rels/drawing1.xml.rels</c> declares both chartEx arrows in
/// the open, and FS-01 §2.1's row is the whole of what turns them from
/// <see cref="PartRole.Unknown"/> into parts §12 reports on. Linking a <em>frame</em> to its part
/// is a different question, and the one the <c>cx1</c> gate really governs (RE-1321).</para>
/// </remarks>
public sealed class ChartExFixtureTests
{
    private const string Fixture = "CHT/chartex";
    private const string Main = "input.xlsx";

    /// <summary>The treemap, and the first of the two relationships the drawing declares.</summary>
    private const string ChartEx1 = "xl/charts/chartEx1.xml";

    /// <summary>The sunburst.</summary>
    private const string ChartEx2 = "xl/charts/chartEx2.xml";

    /// <summary>
    /// README assertion 1 — both parts are reached, and neither raises W1009.
    /// </summary>
    /// <remarks>
    /// The negative is the load-bearing half. Before FS-01 §2.1's row, the only arrows pointing at
    /// these parts carried a type the registry did not list, so each resolved to
    /// <see cref="PartRole.Unknown"/> and raised W1009 — a report saying "FS-01 has never seen
    /// this" about a chart. <see cref="PartReadMode.Streamed"/> and not
    /// <see cref="PartReadMode.FullyParsed"/>, which is the one place this row differs from the
    /// <c>chart</c> row beside it: §12 opens the part once, and §1–§2's model read — the second
    /// open that makes a ChartML part fully parsed — produces nothing from a root it cannot read.
    /// </remarks>
    [Fact]
    public void Both_chartEx_parts_are_reached_by_relationship_and_neither_raises_W1009()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Main);

        IReadOnlyList<GraphPart> charts = [.. run.Graph.OfRole(PartRole.Chart)];

        // Both, by name and sorted: the graph's own order here is chartEx2 then chartEx1, because
        // the walk follows `.rels` document order and Excel wrote rId2 first — an incidental of
        // this package that Fs05Open13ChartExFixtureTests already notes over the same bytes, and
        // not something FS-01 §2 promises. What the report publishes IS ordered, and the feature
        // entry's locations below are where that is asserted.
        charts.Select(static part => part.Part?.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe([ChartEx1, ChartEx2]);

        foreach (GraphPart part in charts)
        {
            part.ReadMode.ShouldBe(PartReadMode.Streamed, part.Target);

            // Reached from the drawing, never by name: FS-01 §2 says the conventional part names
            // are illustrative, and this package is an Excel save rather than a package written
            // to suit the reader.
            part.Source.ShouldBe("xl/drawings/drawing1.xml", part.Target);
        }

        run.All(ParseWarnings.UnknownPart).ShouldBeEmpty(
            "FS-01 §2.1's chartEx row is what stops a chartEx part resolving to PartRole.Unknown. "
            + "A W1009 here means the row is gone from RelationshipRegistry, or its URI no longer "
            + "matches the one Excel wrote into spec/fixtures/CHT/chartex/input.xlsx");
    }

    /// <summary>
    /// README assertion 2 — two <c>F-CHT-chartex</c> occurrences, both <c>unsupported</c>, and one
    /// W4021 per part.
    /// </summary>
    /// <remarks>
    /// <para><b><c>{types}</c> is <c>chartSpace</c> and not <c>unknown</c>, which is measured and
    /// is not what the README said.</b> §12's pass stops at a root outside ChartML and names that
    /// root, so the sentence carries the element the <c>F-CHT-chartex</c> reading was taken from.
    /// The README's "<c>{types}</c> is <c>unknown</c>" was written from FS-05 §12's definition of
    /// <c>{types}</c> as "the chart-type children the pass recognised … or <c>unknown</c> when it
    /// recognises none", which a root element is not one of — but §12's own evidence table gives
    /// the dialect row "a root element outside the ChartML namespace" as the evidence for
    /// <c>F-CHT-chartex</c>, and every other row's evidence element is what <c>{types}</c> names.
    /// The two readings disagree, the behaviour predates this fixture — <c>dialect.xlsx</c> has
    /// reported <c>(chartSpace)</c> since §12's stage landed and <see cref="ChartPartsTests"/> pins
    /// it at unit level — and nothing in the FS argues for either. It is FS-05 <b>Open 26</b>, and
    /// this row asserts what the engine does rather than either reading of what it should do.</para>
    /// <para>Per-part attribution is spelled out rather than counted: a stage that reported the
    /// union of both parts against each would pass a count assertion and fail here.</para>
    /// </remarks>
    [Fact]
    public void One_W4021_per_part_and_two_F_CHT_chartex_occurrences_at_unsupported()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Main);

        run.All(ChartWarnings.ChartNotRendered).Count.ShouldBe(2);
        Message(run, ChartEx1).ShouldBe($"Chart '{ChartEx1}' (chartSpace) not rendered.");
        Message(run, ChartEx2).ShouldBe($"Chart '{ChartEx2}' (chartSpace) not rendered.");

        // Well-formed parts Excel itself wrote: W4020 would mean the package no longer parses.
        run.All(ChartWarnings.ChartXmlMalformed).ShouldBeEmpty();

        // One id, and only one: a pass that kept walking a dialect it does not read would report
        // whatever ChartML-named element it found inside. Neither part holds one, but the claim is
        // about the pass rather than about these bytes.
        run.ChartFeatureIds.ShouldBe([Features.F_CHT_Chartex]);

        FeatureEntry newer = run.Feature(Features.F_CHT_Chartex);
        newer.Status.ShouldBe(FeatureStatus.Unsupported);
        newer.Count.ShouldBe(2, "one occurrence per chart part");
        newer.Locations.Select(static location => location.ObjectId).ShouldBe([ChartEx1, ChartEx2]);
    }

    /// <summary>README assertion 3 — exit 2.</summary>
    /// <remarks>
    /// FS-01 §7's status policy: a chart that would change the printed page and is not rendered is
    /// <c>unsupported</c>. Asserted alongside the status because an exit code is composed from
    /// every stage's entries and this one is the only stage with anything to say about this
    /// package.
    /// </remarks>
    [Fact]
    public void The_run_is_unsupported_content_at_exit_2()
    {
        ChartRunResult run = ChartRun.Fixture(Fixture, Main);

        run.Status.ShouldBe(ReportStatus.UnsupportedContent);
        run.ExitCode.ShouldBe(2);
    }

    /// <summary>
    /// Neither part yields a model, and the model read publishes no second sentence about them.
    /// </summary>
    /// <remarks>
    /// The row that keeps the shared <see cref="PartRole.Chart"/> honest. A chartEx part is given
    /// the same role as a ChartML one, so §1–§2's model read walks it too — and it must come back
    /// with nothing rather than with a half-built <c>ChartSpace</c>, and must stay silent rather
    /// than adding a sentence beside §12's. That is the outcome <c>dialect.xlsx</c> already pins
    /// for a hand-authored dialect; this is the same claim over bytes Excel wrote.
    /// </remarks>
    [Fact]
    public void Neither_part_yields_a_model_and_the_model_read_says_nothing_of_its_own()
    {
        ChartModelRun run = ChartRun.Models(Fixture, Main);

        run.Charts.ShouldBeEmpty("a cx:chartSpace root is not a ChartSpace this module can read");

        foreach (ChartWarning row in ChartWarnings.Rows)
        {
            if (!string.Equals(row.Code, ChartWarnings.ChartNotRendered, StringComparison.Ordinal))
            {
                run.All(row.Code).ShouldBeEmpty(row.Code);
            }
        }

        run.All(ChartWarnings.ChartNotRendered).Count.ShouldBe(2, "§12's sentence, and no other");
    }

    private static string Message(ChartRunResult run, string part) =>
        run.All(ChartWarnings.ChartNotRendered)
            .Where(warning => string.Equals(warning.Location?.ObjectId, part, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem($"no single W4021 for {part}")
            .Message;
}
