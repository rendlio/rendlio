using Rendlio.Ooxml;

namespace Rendlio.Engine.Tests;

/// <summary>
/// URS-DET-01 / FS-12 §1.5 and §10.1: the resource machinery introduces no output variance.
/// The double-run shape of FS-07 §8 ("every fixture is emitted twice in CI and byte-compared")
/// applied to the §10 protocol — the same conversion run under different limits has to produce
/// the same file names, the same temp names and the same bytes, or a user's output would
/// depend on how their operator tuned <c>RENDLIO_MAX_*</c>.
/// </summary>
public sealed class OutputDeterminismTests
{
    /// <summary>A memory cap high enough that no test host can trip it — set, but never hit.</summary>
    private const long NonTrippingMemoryCap = 8L * 1024 * 1024 * 1024;

    [Fact]
    public void Two_runs_of_the_same_conversion_are_byte_identical()
    {
        Observed first = Execute(ResourceLimits.Defaults);
        Observed second = Execute(ResourceLimits.Defaults);

        second.ShouldMatch(first);
    }

    [Fact]
    public void A_memory_cap_changes_nothing_about_the_output()
    {
        Observed uncapped = Execute(ResourceLimits.Defaults);
        Observed capped = Execute(ResourceLimits.Defaults with { MaxMemoryBytes = NonTrippingMemoryCap });

        ResourceLimits.Defaults.MaxMemoryBytes.ShouldBeNull();
        capped.ShouldMatch(uncapped);
    }

    [Fact]
    public void A_cap_set_by_the_flag_changes_nothing_about_the_output()
    {
        // The same claim from the operator's side. `--max-memory 8192` is how a user sets
        // this, and FS-12 §5's precedence layer is code the uncapped run does not execute — so
        // the double-run diff is worth taking through the route as well as through the record.
        Observed uncapped = Execute(ResourceLimits.Defaults);
        Observed capped = Execute(ResourceLimits.Defaults.WithMaxMemoryFlag("8192"));

        capped.ShouldMatch(uncapped);
    }

    [Fact]
    public void The_collection_a_cap_forces_changes_nothing_about_the_output()
    {
        // URS-DET-01 with the machinery actually running. A cap of 8 GB is inert: the working set
        // never reaches 0.9 × it, so the two tests above compare a run against a run that did
        // nothing differently. FS-12 §7 item 2 — one blocking, compacting Gen2 collection, then a
        // re-sample — is the only thing a cap that is never *exceeded* does, and it is the step
        // that could plausibly perturb a run: it moves every object in the heap. Nothing the
        // protocol writes may depend on where an object lived.
        //
        // The state is reached through the injected probe rather than by tuning a cap to the
        // runner's own memory use, which would need the two to stay within about 11% of each
        // other for the whole run — a flaky test asserting determinism.
        Observed uncapped = Execute(ResourceLimits.Defaults);

        int collections = 0;
        Observed collecting = Execute(() => OutputFixtures.Governor(
            new FakeTimeProvider(),
            ResourceLimits.Defaults with { MaxMemoryBytes = 1000 },
            sampleMemory: static () => 950,
            collect: () => collections++));

        // 950 is over 0.9 × 1000 and under 1000: collect, re-sample, carry on. Exactly one,
        // because §7 item 2's cooldown is measured on the clock the governor was handed and this
        // one does not advance.
        collections.ShouldBe(1);
        collecting.ShouldMatch(uncapped);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(300)]
    [InlineData(900)]
    public void A_different_non_tripping_timeout_changes_nothing_about_the_output(int seconds)
    {
        Observed baseline = Execute(ResourceLimits.Defaults);
        Observed other = Execute(ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(seconds) });

        other.ShouldMatch(baseline);
    }

    [Fact]
    public void The_temp_names_carry_no_trace_of_the_run_that_produced_them()
    {
        // §10.1's fixed suffix is exactly this claim: no clock, no counter, no process id, no
        // random component (FS-00 §9, RENDLIO002) — so a leftover is always findable by name.
        Observed run = Execute(ResourceLimits.Defaults);

        run.PartialNames.ShouldBe(
        [
            "invoice-1.png.rendlio-partial",
            "invoice-2.png.rendlio-partial",
            "invoice-3.png.rendlio-partial",
        ]);
    }

    /// <summary>Everything one run of the protocol let the outside world see.</summary>
    private sealed record Observed(
        IReadOnlyList<string> PartialNames,
        IReadOnlyList<string> OutputNames,
        IReadOnlyList<byte[]> OutputBytes,
        byte[] BufferedBytes,
        int ExitCode)
    {
        internal void ShouldMatch(Observed other)
        {
            PartialNames.ShouldBe(other.PartialNames);
            OutputNames.ShouldBe(other.OutputNames);
            OutputBytes.Count.ShouldBe(other.OutputBytes.Count);
            for (int index = 0; index < OutputBytes.Count; index++)
            {
                OutputBytes[index].ShouldBe(other.OutputBytes[index]);
            }

            BufferedBytes.ShouldBe(other.BufferedBytes);
            ExitCode.ShouldBe(other.ExitCode);
        }
    }

    /// <summary>
    /// One conversion: three PNG pages to files, one document to a stdout-shaped stream, and the
    /// compat report beside them. Fixed content, because this asks whether the protocol adds
    /// variance — not whether an emitter does.
    /// </summary>
    private static Observed Execute(ResourceLimits limits) =>
        Execute(() => OutputFixtures.Governor(limits));

    /// <summary>
    /// The same conversion under a governor the caller composed, for the FS-12 §7 states that
    /// need the injected memory probe.
    /// </summary>
    /// <param name="build">Builds the run's governor. What it returns is disposed here.</param>
    /// <returns>What the run let the outside world see.</returns>
    private static Observed Execute(Func<ResourceGovernor> build)
    {
        using var directory = new OutputDirectory();
        using ResourceGovernor governor = build();
        using var buffered = new MemoryStream();
        List<string> partialNames = [];

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                for (int page = 1; page <= 3; page++)
                {
                    scope.Write(
                        directory.PathTo($"invoice-{page}.png"),
                        OutputFixtures.Document($"page {page}"));
                }

                scope.WriteBuffered(buffered, OutputFixtures.Document("%PDF-1.7 to stdout"));
                partialNames.AddRange(directory.FileNames());
                return OutputFixtures.Envelope(pageCount: 3);
            },
            report => OutputProtocol.WriteReportFile(directory.PathTo("report.json"), report),
            governor);

        outcome.Failure.ShouldBeNull();
        IReadOnlyList<string> outputNames = directory.FileNames();
        return new Observed(
            partialNames,
            outputNames,
            [.. outputNames.Select(name => File.ReadAllBytes(directory.PathTo(name)))],
            buffered.ToArray(),
            outcome.ExitCode);
    }
}
