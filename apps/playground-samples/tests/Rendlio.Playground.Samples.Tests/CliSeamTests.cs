using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// What the seam puts into the child process, and what it deliberately keeps out of it.
/// </summary>
/// <remarks>
/// <para><see cref="CliRunner"/> makes two promises about the environment a conversion runs in, and
/// both are load-bearing rather than tidy. It <b>strips</b> every inherited <c>RENDLIO_*</c> and
/// <c>PLAY_*</c> variable, so a developer or a runner with one exported cannot produce a gallery
/// that differs from the one CI produces. It then <b>sets</b> <c>RENDLIO_SANDBOX=1</c>, because that is the
/// environment every worker-shaped invocation runs in (<c>CONFORMANCE.md</c> §1). Neither is
/// observable from the documents, so neither is covered by any other row here: the gallery of a run
/// that inherited the wrong environment looks exactly like the gallery of one that did not.</para>
/// <para><b>The stub leg only, and stated rather than assumed.</b> Both rows read the report's
/// <c>options</c> echo or a stub test hook, and FS-10 §7 leaves <c>options</c> free-form — so what
/// a real binary puts there is its business and not a contract this suite may hold it to. Against
/// <c>CLI_UNDER_TEST_KIND=real</c> the rows return, the same way
/// <c>PlaceholderMarkingTests.Claiming_the_real_engine_against_the_stub_is_refused</c> does.</para>
/// </remarks>
[Collection(SharedGalleryDefinition.Name)]
public sealed class CliSeamTests(GeneratedGallery gallery)
{
    /// <summary>
    /// The stub's slow-work hook (<c>apps/stub-cli/Program.cs</c>, documented in
    /// <c>CONFORMANCE.md</c>): it sleeps, and the sleep lands in the report's <c>timings.totalMs</c>.
    /// </summary>
    /// <remarks>
    /// Chosen over <c>PLAY_STUB_EXIT</c>, which is the hook that would prove the point most
    /// directly, because this row has to set a variable in a process whose other test classes are
    /// running conversions of their own concurrently. A leaked <c>PLAY_STUB_EXIT</c> would REDDEN
    /// somebody else's row — that is the whole reason the variable is worth stripping. A leaked
    /// sleep costs a concurrent conversion three seconds and changes no assertion in this assembly:
    /// <c>timings</c> is the one member the determinism rows already except, and nothing else reads
    /// it. So the row can be decisive without being able to make another one flaky.
    /// </remarks>
    private const string SleepVariable = "PLAY_STUB_SLEEP_MS";

    /// <summary>
    /// How long the hook is asked to sleep for — the row's whole budget for telling the two
    /// answers apart, and the wall clock it costs to run.
    /// </summary>
    private const int SleepMilliseconds = 3000;

    /// <summary>
    /// How far short of <see cref="SleepMilliseconds"/> a conversion that really was slept can
    /// measure — the whole gap between asking for a sleep and reading it back out of a report.
    /// </summary>
    /// <remarks>
    /// Two losses sit in that gap and neither of them is load. The stub truncates its own stopwatch
    /// (<c>(long)sw.Elapsed.TotalMilliseconds</c>, <c>apps/stub-cli/Program.cs</c>), which costs
    /// under a millisecond; and the sleep is released on a platform timer tick that the stopwatch's
    /// counter — a different clock — can read as marginally short of the interval asked for, which
    /// costs at most one tick: ~16 ms on Windows, 1–4 ms on the Linux <c>apps-ci</c> runs. Three
    /// Windows ticks of headroom, so <see cref="SleptFloorMilliseconds"/> below is a fact about
    /// <c>Thread.Sleep</c> rather than an estimate of the box.
    /// </remarks>
    private const int SleepGranularityMilliseconds = 50;

    /// <summary>
    /// The measurement a slept conversion cannot come in under, however fast the box is — the floor
    /// <see cref="SleepMilliseconds"/> puts beneath it.
    /// </summary>
    private const int SleptFloorMilliseconds = SleepMilliseconds - SleepGranularityMilliseconds;

    /// <summary>
    /// How far a measurement may drift above its own control before this row reads it as slept:
    /// half the sleep. The line the run draws is <c>awake + this</c>, or
    /// <see cref="SleptFloorMilliseconds"/> when that is higher.
    /// </summary>
    /// <remarks>
    /// <para><b>Not a deadline, though it used to be one.</b> The row asserted that every scrubbed
    /// conversion finished inside 1,500 ms of wall clock, reasoning that a stub conversion costs
    /// tens of milliseconds while a hooked one costs at least three seconds. The first half of that
    /// is a statement about an idle box and it stops being true on a loaded one: a conversion that
    /// was never slept measured 1,783 ms beside other solution-wide runs, and the row reported the
    /// load as a stripping failure (RE-562). A bigger constant is not the fix — this number is the
    /// row's discriminator and not its patience, so widening it weakens exactly what the row
    /// proves, and narrowing it reddens more often.</para>
    /// <para><b>A separation instead, above a line the run measures for itself.</b> The row runs
    /// the same conversion twice as an inherited child, once without the hook and once with it, and
    /// draws its line a separation above the first — what this box charges, right now, for the work
    /// a scrubbed conversion also does. The box's speed is then on both sides of the inequality and
    /// cancels: what has to hold is that children a few seconds apart do not drift half a sleep
    /// from one another, not that any of them is quick. Sustained starvation of the kind behind the
    /// 1,783 ms moves the line by as much as it moves the measurements.</para>
    /// <para><b>Floored at the sleep, because one sample is not the box.</b> Load that arrives
    /// after the control was taken moves the measurements and not the line, so the line is drawn at
    /// <c>Math.Max(awake + this, </c><see cref="SleptFloorMilliseconds"/><c>)</c>. That is looser
    /// on an idle box and discriminates exactly as well, because it still admits no slept
    /// conversion whatsoever: a slept one measures at least <see cref="SleptFloorMilliseconds"/>
    /// and the line is never drawn below it. The floor is what this row would assert with no
    /// control at all; the separation is what carries it once the box is slow enough that three
    /// seconds is no longer a long time.</para>
    /// <para><b>Why the separation is additive and not a ratio.</b> A ratio against the awake
    /// control is the obvious load-invariant reading and it is not one: <c>Thread.Sleep</c> adds a
    /// constant, it does not multiply, so slept-over-awake is around 60x on an idle box and under
    /// 3x at the 1,783 ms above. Any fixed multiple is therefore a wall-clock constant wearing a
    /// division sign, with a ceiling of exactly the kind that put this row here. An additive
    /// separation has no ceiling — it asks about drift between two children, which does not grow
    /// with how long either of them took.</para>
    /// </remarks>
    private const int SeparationMilliseconds = SleepMilliseconds / 2;

    [Fact]
    public void An_inherited_lane_variable_never_reaches_the_binary_under_test()
    {
        if (!string.Equals(LaneFiles.CliKind, CliKinds.StubName, StringComparison.Ordinal))
        {
            return;
        }

        using var scratch = ScratchDirectory.For("seam-environment");
        string? previous = Environment.GetEnvironmentVariable(SleepVariable);

        long awake;
        long sleeping;
        long[] scrubbed;
        try
        {
            // The two controls FIRST, and between them they are what make the row both non-vacuous
            // and indifferent to how loaded this box is. Ordinary child processes of this one —
            // same binary, same C1 vector, the first sample the gallery converts, environment
            // inherited by both — with the variable as their only difference. `awake` is what the
            // work a scrubbed conversion also does costs HERE, and it is the only measurement the
            // line is drawn from. `sleeping` is that same work plus the hook, and it buys the other
            // half: without it, "the generated reports are fast" would be satisfied by a variable
            // that never did anything, and "fast" would be a claim about this machine rather than
            // about the seam.
            Environment.SetEnvironmentVariable(SleepVariable, null);
            awake = InheritedRunTotalMs(scratch.Child("awake"));

            Environment.SetEnvironmentVariable(
                SleepVariable,
                SleepMilliseconds.ToString(CultureInfo.InvariantCulture));

            sleeping = InheritedRunTotalMs(scratch.Child("sleeping"));
            scrubbed = GeneratedTotalsMs(scratch.Child("out"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SleepVariable, previous);
        }

        // Non-vacuity first, and against the floor rather than against the awake control: a sleep
        // can only ever push a measurement up, so "the hook fired" is a floor the slept child has
        // to reach and no amount of load can pull it back under. Held against `awake` instead, this
        // would be the one assertion here that a slow enough `awake` child could red on its own.
        sleeping.ShouldBeGreaterThanOrEqualTo(
            SleptFloorMilliseconds,
            $"an inherited child with {SleepVariable} set measured {sleeping} ms, under the "
            + $"{SleptFloorMilliseconds} ms that a {SleepMilliseconds} ms sleep cannot finish "
            + "inside. A slow box does not cause that — a sleep adds — so the stub's hook did not "
            + "fire, and until it does this row cannot tell a stripped variable apart from a "
            + "variable that does nothing.");

        // One line: where this run's own control puts the work, half a sleep up, and never below
        // the floor a slept conversion would have to clear anyway.
        long dividingLine = DividingLine(awake);

        foreach (long total in scrubbed)
        {
            total.ShouldBeLessThan(
                dividingLine,
                $"a generated conversion measured {total} ms, at or past the {dividingLine} ms line "
                + $"this run drew from its own controls — {awake} ms for an inherited child without "
                + $"{SleepVariable}, {sleeping} ms for one with it. Elapsed time is all that was "
                + "measured, and it has two readings: this box drifted more than half a sleep "
                + "between children seconds apart, or CliRunner stopped stripping the RENDLIO_* and "
                + "PLAY_* families. It strips them so an inherited variable cannot change what a "
                + "released gallery was converted with — and the one that matters is a licence, "
                + "which would take W9001 off every sample.");
        }

        scrubbed.Length.ShouldBe(SampleSet.All.Count);
    }

    /// <summary>
    /// The line refuses the fastest conversion a leaked sleep could possibly produce, at every
    /// control the floor governs.
    /// </summary>
    /// <remarks>
    /// The row above costs two three-second sleeps and a whole gallery, and it only ever asks this
    /// question at the one <c>awake</c> the box happened to hand it — on an idle runner, always the
    /// easy end. These are the same arithmetic with the measurement taken out, so the awkward
    /// controls get asked too and a later edit to either constant is answered in microseconds
    /// instead of waiting for a loaded runner to disagree.
    /// </remarks>
    /// <param name="awake">A control the un-hooked child could plausibly measure.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(43)]
    [InlineData(78)]
    [InlineData(1450)]
    public void A_leaked_sleep_is_refused_at_every_control_the_floor_governs(long awake)
    {
        // The least a slept conversion can measure is the floor, whatever the box is doing, so
        // while the line is still drawn there the row catches a broken strip with no assumption
        // about load at all. 1450 is the widest control that holds for: SleptFloor - Separation.
        // Measured, not argued — with the strip disabled in CliRunner the row reds at 3,080 ms
        // against this 2,950 ms line, and 78 ms is the control it drew that line from (RE-562).
        DividingLine(awake).ShouldBeLessThanOrEqualTo(
            SleptFloorMilliseconds,
            $"a control of {awake} ms lifts the line to {DividingLine(awake)} ms, past the "
            + $"{SleptFloorMilliseconds} ms a slept conversion can come in at — so a leaked "
            + $"{SleepVariable} would be admitted by this row rather than caught by it");
    }

    /// <summary>
    /// A conversion that was never slept is admitted at the loads that used to redden this row.
    /// </summary>
    /// <param name="awake">What the run's own control measured.</param>
    /// <param name="total">What a scrubbed conversion measured in the same run.</param>
    [Theory]
    [InlineData(43, 111)]
    [InlineData(1783, 1783)]
    [InlineData(1200, 1783)]
    [InlineData(50, 1783)]
    [InlineData(2500, 2900)]
    public void A_conversion_that_was_never_slept_is_admitted(long awake, long total)
    {
        // 1,783 ms is the measurement that put RE-562 here: a conversion that was never slept, on a
        // box carrying other solution-wide runs, refused by a flat 1,500 ms line and reported as a
        // stripping failure. Three of these rows carry it, because how much of that load the
        // control also saw is the whole question. Sustained (1783) the line moves with it; partial
        // (1200) and a burst that arrived after the control was taken (50) it does not, and there
        // the floor is what admits the run — which is the case a separation alone would still red.
        total.ShouldBeLessThan(
            DividingLine(awake),
            $"a conversion measuring {total} ms beside a {awake} ms control is this box being slow, "
            + $"not {SleepVariable} reaching the child: a sleep would have added "
            + $"{SleepMilliseconds} ms to it");
    }

    /// <summary>
    /// The sleep, the floor and the separation still stand in the order that makes the line sound.
    /// </summary>
    [Fact]
    public void The_floor_sits_under_the_sleep_and_over_the_separation()
    {
        // Two orderings, and the row above goes unsound the moment either is edited away — in
        // opposite directions, which is why they are pinned together rather than left to the one
        // arrangement of constants that happens to be checked in.
        SleptFloorMilliseconds.ShouldBeLessThan(
            SleepMilliseconds,
            "the floor is at or above the sleep it is derived from, so a slept conversion that lost "
            + "a platform timer tick measures under it and gets read as a hook that never fired");

        SleepGranularityMilliseconds.ShouldBeGreaterThan(
            16,
            "the margin is under one Windows platform timer tick, which is the largest non-load "
            + "loss sitting between Thread.Sleep returning and the stub reading its stopwatch");

        SeparationMilliseconds.ShouldBeLessThan(
            SleptFloorMilliseconds,
            "no control is small enough for the line to be drawn at the floor, so every run is back "
            + "to bounding its conversions by a single control sample taken seconds earlier");
    }

    [Fact]
    public void Every_conversion_ran_sandboxed_and_deterministic()
    {
        if (!string.Equals(LaneFiles.CliKind, CliKinds.StubName, StringComparison.Ordinal))
        {
            return;
        }

        // SourceParityTests holds the C1 vector to the conformance matrix as TEXT; this is the
        // other half — the flags reached the binary and it acted on them. `--deterministic` is
        // FS-00 §3 R4 and the reason two runs agree at all; RENDLIO_SANDBOX=1 is the environment
        // CONFORMANCE.md §1 says every worker-shaped invocation runs in, and it is set by the
        // runner rather than passed on the command line, so nothing else here would notice it
        // going missing.
        using JsonDocument document = gallery.Document();

        int reports = 0;
        foreach (JsonElement sample in document.RootElement.GetProperty("samples").EnumerateArray())
        {
            string path = gallery.Asset(sample.GetProperty("reportPath").GetString()!);
            using var report = JsonDocument.Parse(File.ReadAllBytes(path));
            JsonElement options = report.RootElement.GetProperty("options");

            options.GetProperty("deterministic").GetBoolean().ShouldBeTrue(
                $"'{path}' says the conversion was not deterministic, so C1 lost --deterministic");
            options.GetProperty("sandbox").GetBoolean().ShouldBeTrue(
                $"'{path}' says the conversion was not sandboxed, so RENDLIO_SANDBOX=1 did not "
                + "reach the child");
            reports++;
        }

        reports.ShouldBe(SampleSet.All.Count);
    }

    /// <summary>
    /// The line one run draws under its own load: a separation above what this box charged for the
    /// work a scrubbed conversion also does, and never below the floor a slept one has to clear.
    /// </summary>
    /// <param name="awake">What this run's un-hooked control measured.</param>
    /// <returns>The measurement a scrubbed conversion has to come in under.</returns>
    private static long DividingLine(long awake) =>
        Math.Max(awake + SeparationMilliseconds, SleptFloorMilliseconds);

    /// <summary>
    /// Converts one sample in a child process that inherits this one's environment, and reports
    /// what the CLI measured. Deliberately NOT through <see cref="CliRunner"/>: inheriting is the
    /// behaviour the runner exists to prevent, so a control that went through it would measure the
    /// runner instead of the box.
    /// </summary>
    /// <param name="directory">Where the child writes.</param>
    /// <returns><c>timings.totalMs</c> from the report it wrote.</returns>
    private static long InheritedRunTotalMs(string directory)
    {
        Directory.CreateDirectory(directory);

        SampleSet.Sample sample = SampleSet.All[0];
        string report = Path.Combine(directory, SampleGeneration.ReportFileName);
        var startInfo = new ProcessStartInfo(LaneFiles.CliUnderTest)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (string argument in Invocations.C1(
            Path.Combine(LaneFiles.Fixtures, sample.FixtureFileName),
            Path.Combine(directory, SampleGeneration.ResultFileName),
            report))
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo).ShouldNotBeNull();
        string errors = process.StandardError.ReadToEnd();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        File.Exists(report).ShouldBeTrue($"the control run wrote no report.{Environment.NewLine}{errors}");
        return TotalMs(report);
    }

    /// <summary>Generates a gallery and reports what each conversion measured.</summary>
    /// <param name="output">Where the gallery is written.</param>
    /// <returns>One <c>timings.totalMs</c> per sample, in gallery order.</returns>
    private static long[] GeneratedTotalsMs(string output)
    {
        SampleGeneration.Run(
            new SampleGeneration.Request(
                LaneFiles.CliUnderTest,
                CliKind.Stub,
                LaneFiles.Fixtures,
                LaneFiles.ReportSchema,
                output,
                AssetBase: null),
            TextWriter.Null);

        return
        [
            .. SampleSet.All.Select(sample =>
                TotalMs(Path.Combine(output, sample.Id, SampleGeneration.ReportFileName))),
        ];
    }

    private static long TotalMs(string report)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(report));
        return document.RootElement.GetProperty("timings").GetProperty("totalMs").GetInt64();
    }
}
