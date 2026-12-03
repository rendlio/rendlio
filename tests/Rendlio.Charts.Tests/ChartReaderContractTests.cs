using System.Text;
using System.Xml;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <see cref="ChartReader"/>'s boundary rather than its output: the argument guards both entry
/// points document, and the FS-12 §6 checkpoint cadence that is the only thing standing between a
/// hostile cache and the run's deadline.
/// </summary>
/// <remarks>
/// <para><b>Why the cadence has a test of its own.</b> FS-12 §5 caps no part of a chart's cached
/// data — FS-05 <b>Open 15</b> is the row that says so — so a <c>c:numCache</c> may state as many
/// points as the container can hold, and <see cref="ChartReader.Parse"/>'s own remarks name the
/// checkpoint as what keeps such a part cancellable. That makes the cadence a documented contract
/// with a security consequence, and <c>ChartReaderTests</c>' rows, which all read parts of a few
/// dozen points, cannot reach it: every one of them finishes long inside the first interval. A
/// counter that was never advanced — or advanced once per <em>part</em> rather than once per point —
/// would pass all of them.</para>
/// <para><b>Both arms, because either alone is vacuous.</b> A part long enough to reach a
/// checkpoint must observe the cancellation, and a part too short to reach one must not: without
/// the second arm an exception thrown by the reader's construction, or by an entry checkpoint the
/// parse does not actually take, would read as the cadence working. The pair is the shape
/// <c>Rendlio.Ooxml.Tests.CheckpointCadenceTests.A_counter_checkpoints_on_the_interval_and_not_before_it</c>
/// uses over the primitive itself.</para>
/// <para><b>Two cadences stand behind these rows, and they are deliberately not told apart.</b>
/// <see cref="ChartReader"/> advances a <c>CheckpointCounter.PerEntry</c> per <c>c:pt</c> and per
/// <c>c:ser</c>, and the hardened reader underneath it takes its own checkpoint every
/// <see cref="ResourceGovernor.XmlNodeCheckpointInterval"/> XML nodes
/// (<c>GuardedXmlReader.Read</c>). Both constants are 10 000 and a <c>c:pt</c> is about five nodes,
/// so on this markup the reader's cadence is always the one that arrives first — measured, not
/// assumed: a cache two points short of the entry interval still threw. The claim these rows make
/// is therefore the one FS-12 §9 actually owes a caller — <em>this part is cancellable</em> — and
/// not an attribution to one counter. Isolating the chart counter would mean handing
/// <see cref="ChartReader.Parse"/> an unhardened <see cref="XmlReader"/>, which is a configuration
/// the engine never uses and FS-12 §4 forbids it to build.</para>
/// </remarks>
public sealed class ChartReaderContractTests
{
    private const string Fixture = "CHT/detect-families";
    private const string Main = "input.xlsx";

    [Fact]
    public void The_arguments_of_the_part_set_read_are_checked_at_the_boundary()
    {
        // One arm per parameter with the other four real, and the ParamName asserted — the reading
        // ChartPartsTests gives: five nulls in one call only ever proves the FIRST guard fires.
        var builder = new ReportBuilder(ChartRun.Messages);

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureFile(Fixture, Main), governor);
        var graph = OpcPartGraph.Build(package, governor, builder);

        Should.Throw<ArgumentNullException>(() => ChartReader.Read(null!, graph, governor, builder, null))
            .ParamName.ShouldBe("package");
        Should.Throw<ArgumentNullException>(() => ChartReader.Read(package, null!, governor, builder, null))
            .ParamName.ShouldBe("graph");
        Should.Throw<ArgumentNullException>(() => ChartReader.Read(package, graph, null!, builder, null))
            .ParamName.ShouldBe("governor");
        Should.Throw<ArgumentNullException>(() => ChartReader.Read(package, graph, governor, null!, null))
            .ParamName.ShouldBe("report");

        // The one reference parameter that is legitimately absent: a package with no theme part,
        // which is what every CHT fixture is (FS-01 §6.7 rule 5).
        Should.NotThrow(() => ChartReader.Read(package, graph, governor, builder, null));
    }

    [Fact]
    public void The_arguments_of_the_single_part_read_are_checked_at_the_boundary()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(Part(0)));
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, ChartRun.ModelPart);

        Should.Throw<ArgumentNullException>(
            () => ChartReader.Parse(null!, ChartRun.ModelPart, null, governor))
            .ParamName.ShouldBe("reader");
        Should.Throw<ArgumentNullException>(
            () => ChartReader.Parse(reader, null!, null, governor))
            .ParamName.ShouldBe("partName");
        Should.Throw<ArgumentNullException>(
            () => ChartReader.Parse(reader, ChartRun.ModelPart, null, null!))
            .ParamName.ShouldBe("governor");
    }

    /// <summary>
    /// A cache long enough that both cadences are due inside it — see the class remarks on which
    /// one arrives first. A <c>c:pt</c> is five XML nodes, so this is comfortably past
    /// <see cref="ResourceGovernor.XmlNodeCheckpointInterval"/> as well as past
    /// <see cref="ResourceGovernor.EntryCheckpointInterval"/>.
    /// </summary>
    private const int LongCache = ResourceGovernor.EntryCheckpointInterval + 1;

    /// <summary>
    /// A cache no checkpoint is due inside: a hundred points is about five hundred XML nodes,
    /// two orders of magnitude short of the tighter of the two cadences.
    /// </summary>
    private const int ShortCache = 100;

    [Fact]
    public void A_long_cache_observes_a_cancelled_run()
    {
        // FS-12 §9, and the reason FS-05 Open 15 can stand: nothing caps a chart's cached data, so
        // the ONLY thing between a hostile cache and the run's deadline is that the walk keeps
        // taking checkpoints. A reader that slurped the part and parsed it afterwards would pass
        // every other row in this project and fail here.
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);

        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => Parse(Part(LongCache), governor));
    }

    [Fact]
    public void A_short_cache_under_the_same_cancelled_run_is_read_to_the_end()
    {
        // The control, and what makes the row above a statement about the WALK rather than about
        // anything else in the call: the same already-cancelled token, a part short enough that no
        // checkpoint falls inside it, and the read completes with its model. Without this, an
        // exception thrown by GuardedXml.CreateReader, by GuardedPackage, or by an entry checkpoint
        // that Parse does not in fact take would read exactly like a working cadence.
        //
        // It is also FS-12 §7's soft-cap trade stated for this reader: enforcement is at checkpoint
        // granularity, so a part that ends before the next one is allowed to finish.
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);

        cancellation.Cancel();

        ChartSpace? chart = Parse(Part(ShortCache), governor);

        // Asserted rather than merely not-thrown, so a read that silently produced nothing cannot
        // pass as a read that completed.
        chart.ShouldNotBeNull()
            .PlotArea.Plots[0].Series[0].Values.ShouldNotBeNull()
            .Points.Count.ShouldBe(ShortCache);
    }

    [Fact]
    public void A_long_cache_is_read_in_full_when_nothing_cancels()
    {
        // The cadence costs the read nothing when the run is healthy — and the point count is what
        // proves the long part above really was long, rather than having been truncated by a guard
        // this suite has mistaken for a checkpoint. It is also the only row in the project that
        // walks a cache of this size at all: FS-12 §5 caps neither the count nor the total
        // (FS-05 Open 15), and every other row reads a few dozen points.
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);

        ChartSpace? chart = Parse(Part(LongCache), governor);

        DataRef values = chart.ShouldNotBeNull()
            .PlotArea.Plots[0].Series[0].Values.ShouldNotBeNull();

        values.Points.Count.ShouldBe(LongCache);
        values.PtCount.ShouldBe(LongCache);
        values.Points[^1].Number.ShouldBe(LongCache - 1);
    }

    /// <summary>Reads one part's markup under a caller-supplied governor.</summary>
    /// <param name="body">The part's XML, prologue excluded.</param>
    /// <param name="governor">The governor whose cadence and cancellation are under test.</param>
    /// <returns>The model, or null when the part states no chart.</returns>
    /// <remarks>
    /// <c>ChartRun.Model</c> builds a governor of its own with <see cref="CancellationToken.None"/>,
    /// which is right for every row about markup and useless for these.
    /// </remarks>
    private static ChartSpace? Parse(string body, ResourceGovernor governor)
    {
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(body));
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, ChartRun.ModelPart);

        return ChartReader.Parse(reader, ChartRun.ModelPart, null, governor);
    }

    /// <summary>
    /// A well-formed part whose one series carries a numeric cache of <paramref name="points"/>
    /// points, each stating its own index and value.
    /// </summary>
    /// <param name="points">How many <c>c:pt</c> children the cache holds.</param>
    /// <returns>The part's XML.</returns>
    private static string Part(int points)
    {
        var markup = new StringBuilder(
            $"""<c:chartSpace xmlns:c="{ChartParts.ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}"><c:chart><c:plotArea><c:lineChart><c:ser><c:val><c:numRef><c:numCache>""");

        markup.Append(
            System.Globalization.CultureInfo.InvariantCulture,
            $"""<c:ptCount val="{points}"/>""");

        for (int index = 0; index < points; index++)
        {
            markup.Append(
                System.Globalization.CultureInfo.InvariantCulture,
                $"""<c:pt idx="{index}"><c:v>{index}</c:v></c:pt>""");
        }

        return markup
            .Append("</c:numCache></c:numRef></c:val></c:ser></c:lineChart></c:plotArea></c:chart></c:chartSpace>")
            .ToString();
    }
}
