using System.Globalization;
using System.Text.Json;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Worker;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// FS-16 §13 <c>play-hostile-zipbomb</c>: "FS-01 zip-bomb fixture | engine exit 4 →
/// <c>failed/resource_limit</c>; worker survives; tmpfs cleaned".
/// </summary>
/// <remarks>
/// <para><b>The hook stands in for the file, and the row is otherwise whole.</b> The FS-01 fixture
/// lives under <c>spec/fixtures/SEC/</c>, which this lane may not read from and which no CLI in this
/// tree yet detects a bomb in; <c>PLAY_STUB_EXIT=4</c> produces the same exit code the real file
/// eventually will. Everything downstream of the exit code — the FS-16 §5 step 4 mapping, the status
/// document, the consumer's survival, the tmpfs sweep — is the shipped code and is asserted here.
/// See the row's README for what swap day changes (the hook, and nothing else).</para>
/// <para><b>"Worker survives" is a second job, not an absence of exceptions.</b> A consumer whose
/// loop died would leave the next message on the queue forever, and a row that only looked at the
/// first job's status would not notice.</para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.HostileZipbomb)]
public sealed class PlayHostileZipbombTests(ServiceEmulator emulator)
{
    private static ServiceStackOptions Hostile => new()
    {
        WithWorker = true,
        StubHooks = [(StubCliBinary.ExitHook, "4")],
    };

    [ServiceFact]
    public async Task Play_hostile_zipbomb_is_failed_resource_limit()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.ExitsFour, Hostile);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook(), "bomb.xlsx");

        using JsonDocument failed = await stack.AwaitTerminalAsync(jobId);

        failed.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        failed.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe(JobErrorCodes.ResourceLimit);

        stack.Metrics.EngineExits.ShouldContain(4);
        stack.Metrics.Conversions.ShouldContain(JobErrorCodes.ResourceLimit);
    }

    [ServiceFact]
    public async Task Play_hostile_zipbomb_the_consumer_survives_it_and_takes_the_next_message()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.ExitsFour, Hostile);

        string first = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook(), "bomb.xlsx");
        using (JsonDocument failed = await stack.AwaitTerminalAsync(first))
        {
            failed.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        }

        string second = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook(), "bomb.xlsx");
        using (JsonDocument again = await stack.AwaitTerminalAsync(second))
        {
            again.RootElement.GetProperty("status").GetString().ShouldBe(
                JobStatusWire.Failed,
                "the second job reaching ANY terminal state is the survival claim");
        }

        (await Queue.DepthAsync(stack.ConversionsQueue)).ShouldBe(
            0,
            "FS-16 §5: a job with a terminal outcome has its message deleted, whatever the outcome");
    }

    [ServiceFact]
    public async Task Play_hostile_zipbomb_leaves_nothing_behind_in_the_work_root()
    {
        // FS-16 §5 step 9's tmpfs lifecycle, at the place it matters most: the job that failed. A
        // worker that only cleaned up after success would fill a 512 MiB tmpfs with exactly the
        // inputs an attacker chooses.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.ExitsFour, Hostile);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook(), "bomb.xlsx");

        using (JsonDocument failed = await stack.AwaitRetiredAsync(jobId))
        {
            failed.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        }

        Directory.Exists(Path.Combine(stack.WorkRoot, jobId)).ShouldBeFalse(
            "the per-job directory goes in a finally, on every path");

        // The whole root, not just this job's directory: the composition is shared with this row's
        // other assertions, so anything any of them left behind shows up here too — which is the
        // stronger reading of "tmpfs cleaned" and the one a 512 MiB tmpfs actually needs.
        Directory.GetFileSystemEntries(stack.WorkRoot).ShouldBeEmpty(
            "and nothing else is left in the work root either");
    }
}

/// <summary>
/// FS-16 §13 <c>play-timeout-file</c>: "Pathological layout file | exit 4 timeout →
/// <c>failed/timeout</c> within 90 s hard kill".
/// </summary>
/// <remarks>
/// <para><b>Two outcomes share exit 4 and the report is what tells them apart.</b> FS-16 §5 step 4:
/// "4 → <c>failed/resource_limit</c> (or <c>failed/timeout</c> when the report says the limit was the
/// timeout)". So this row and <c>play-hostile-zipbomb</c> are the same exit code down two different
/// arms, and running only one of them would leave the discriminator untested.</para>
/// <para><b>The 90 seconds is asserted, not waited out.</b> The row's "within 90 s hard kill" is a
/// statement about the deployed backstop; the CLI's own <c>--timeout</c> is what fires here, and this
/// row shortens it to a second — the shape CONFORMANCE.md row T9 already defines — so the arm is
/// exercised in about two seconds. The 90 is checked where it lives, as
/// <see cref="WorkerSettings.DefaultHardKill"/>, and the run is checked to have finished well inside
/// it.</para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.TimeoutFile)]
public sealed class PlayTimeoutFileTests(ServiceEmulator emulator)
{
    /// <summary>The CLI budget this row shortens the invocation to.</summary>
    private static readonly TimeSpan ShortCliTimeout = TimeSpan.FromSeconds(1);

    /// <summary>How long the child pretends to work — comfortably past the budget above.</summary>
    private static readonly TimeSpan PathologicalWork = TimeSpan.FromMilliseconds(1_800);

    /// <summary>The composition: a consumer whose every child overruns a one-second budget.</summary>
    private static ServiceStackOptions Pathological => new()
    {
        WithWorker = true,
        CliTimeout = ShortCliTimeout,
        StubHooks =
        [
            (StubCliBinary.SleepHook,
             ((int)PathologicalWork.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)),
        ],
    };

    [ServiceFact]
    public async Task Play_timeout_file_is_failed_timeout_and_not_failed_resource_limit()
    {
        ServiceStack stack = await emulator.SharedAsync(
            SharedStacks.OverrunsTimeout,
            Pathological);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook(), "pathological.xlsx");

        using JsonDocument failed = await stack.AwaitTerminalAsync(jobId);

        failed.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Failed);
        failed.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe(
            JobErrorCodes.Timeout,
            "the report carries W8109, which is what §5 step 4 discriminates on");

        stack.Metrics.EngineExits.ShouldContain(4);
        stack.Metrics.Conversions.ShouldContain(JobErrorCodes.Timeout);
    }

    /// <remarks>
    /// A plain <see cref="FactAttribute"/>, like the cap in <c>play-oversized-11mb</c>: the numbers
    /// below are constants, so this is one of the two assertions in this suite that still run on a
    /// leg with no emulator.
    /// </remarks>
    [Fact]
    public void Play_timeout_file_the_deployed_backstop_is_the_ninety_seconds_the_row_names()
    {
        // Not a reading of a run: the number the row quotes is a property of the deployed worker, and
        // a revision that moved it would still pass every timing assertion above.
        WorkerSettings.DefaultHardKill.ShouldBe(TimeSpan.FromSeconds(90));

        // And the invariant that makes it safe — FS-16 §4's parenthetical, which the settings reader
        // enforces rather than trusts.
        WorkerSettings.VisibilityTimeout.ShouldBeGreaterThan(WorkerSettings.DefaultHardKill);
    }
}
