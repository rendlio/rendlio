using Microsoft.Extensions.Configuration;
using Rendlio.Playground.Worker.Cli;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The <c>PLAY_*</c> configuration surface: the defaults FS-16 names, and the values it refuses.
/// </summary>
public sealed class WorkerSettingsTests
{
    [Fact]
    public void Given_no_configuration_When_settings_are_read_Then_every_default_is_the_FS16_value()
    {
        WorkerSettings settings = Read();

        // "Binary paths come from PLAY_CLI_CONVERT / PLAY_CLI_DIAGNOSE (default `rendlio` on PATH)."
        settings.ConvertCli.ShouldBe("rendlio");
        settings.DiagnoseCli.ShouldBe("rendlio");

        settings.ConversionsQueue.ShouldBe("conversions");
        settings.WorkRoot.ShouldBe("/tmp");
        settings.PoisonDequeues.ShouldBe(3);
        settings.HardKill.ShouldBe(TimeSpan.FromSeconds(90));
        settings.CliTimeout.ShouldBe(TimeSpan.FromSeconds(60));

        // FS-16 §7's queue and §5 step 5's two tuning values (FS-16 OPEN-2 candidates).
        settings.EmailsQueue.ShouldBe("emails");
        settings.ThumbnailPages.ShouldBe("1-3");
        settings.ThumbnailDpi.ShouldBe(96);

        // B2-OPEN-1: off until the container exists, and successes only when it does.
        settings.CorpusInboxEnabled.ShouldBeFalse();
        settings.CorpusCopyFailed.ShouldBeFalse();
    }

    [Fact]
    public void Given_the_default_hard_kill_When_the_thumbnail_budget_is_derived_Then_the_pair_fits_one_lease()
    {
        // W-OPEN-4. FS-16 bounds the conversion child at 90 s and the lease at 120 s "(> 90 s worker
        // hard kill)", and then step 5 adds a SECOND child to the same lease without bounding it — the
        // C3 line carries no --timeout, so the CLI's own FS-10 §2 default of 300 s applies. Two children
        // at 90 s each is 180 s against a 120 s lease, which is the two-replicas-one-job race the
        // timeout exists to prevent. The documented fallback spends the lease rather than exceeding it.
        WorkerSettings settings = Read();

        settings.ThumbnailHardKill.ShouldBe(TimeSpan.FromSeconds(30));
        (settings.HardKill + settings.ThumbnailHardKill).ShouldBe(WorkerSettings.VisibilityTimeout);
    }

    [Theory]
    [InlineData("1", 119)]
    [InlineData("45", 75)]
    [InlineData("119", 1)]
    public void Given_any_accepted_hard_kill_When_the_thumbnail_budget_is_derived_Then_it_stays_positive(
        string configured,
        int expectedSeconds)
    {
        // Read already refuses a hard kill at or above the visibility timeout, so the remainder cannot
        // be zero or negative — which is what makes deriving it safe rather than another value to
        // validate. A run that gets one second and produces nothing is a logged non-event, not a
        // failed job.
        WorkerSettings settings = Read((WorkerSettings.HardKillSecondsKey, configured));

        settings.ThumbnailHardKill.ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
        settings.ThumbnailHardKill.ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void Given_the_B2_05_settings_When_they_are_configured_Then_each_one_governs()
    {
        WorkerSettings settings = Read(
            (WorkerSettings.EmailsQueueKey, "emails-2"),
            (WorkerSettings.ThumbnailPagesKey, "1-5"),
            (WorkerSettings.ThumbnailDpiKey, "150"),
            (WorkerSettings.CorpusInboxEnabledKey, "true"),
            (WorkerSettings.CorpusCopyFailedKey, "TRUE"));

        settings.EmailsQueue.ShouldBe("emails-2");
        settings.ThumbnailPages.ShouldBe("1-5");
        settings.ThumbnailDpi.ShouldBe(150);

        // Case-insensitive, because an ACA revision is typed by a human.
        settings.CorpusInboxEnabled.ShouldBeTrue();
        settings.CorpusCopyFailed.ShouldBeTrue();
    }

    [Theory]
    [InlineData(WorkerSettings.ThumbnailDpiKey, "95")]
    [InlineData(WorkerSettings.ThumbnailDpiKey, "601")]
    [InlineData(WorkerSettings.ThumbnailDpiKey, "0")]
    [InlineData(WorkerSettings.ThumbnailDpiKey, "96.5")]
    [InlineData(WorkerSettings.ThumbnailDpiKey, "high")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "1-")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "3-1")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "0-3")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "first three")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "1-3,")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "1-2-3")]

    // Legal FS-10 §2 selections, refused here anyway: each leaves a gap below its highest page, and
    // the FS-16 §3.2 `done` response mints one URL per page from 1 to the COUNT. `1,4-5` would
    // advertise three thumbnails of which two were never produced.
    [InlineData(WorkerSettings.ThumbnailPagesKey, "2-3")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "1,4-5")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "1,3")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "9-9")]
    [InlineData(WorkerSettings.ThumbnailPagesKey, "1-3,3")]
    [InlineData(WorkerSettings.CorpusInboxEnabledKey, "1")]
    [InlineData(WorkerSettings.CorpusInboxEnabledKey, "yes")]
    [InlineData(WorkerSettings.CorpusCopyFailedKey, "on")]
    public void Given_a_malformed_B2_05_value_When_settings_are_read_Then_the_boot_fails_naming_the_key(
        string key,
        string value)
    {
        // Same doctrine as every other value here: a malformed --dpi or --pages is an FS-10 exit 3 on
        // EVERY thumbnail run, reported as a silent "thumbnails": 0, and a corpus flag that read `1` as
        // false would drop a submitter's opt-in without saying so. Failing the revision is the visible
        // version of both.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((key, value)));

        failure.Message.ShouldContain(key);
        failure.Message.ShouldContain(value);
    }

    [Theory]
    [InlineData("all")]
    [InlineData("1")]
    [InlineData("1-1")]
    [InlineData("1-3")]
    [InlineData("1,2,3")]
    [InlineData("1-2,3")]
    [InlineData("1,2-4")]
    public void Given_a_leading_contiguous_page_selection_When_it_is_read_Then_it_is_passed_through(
        string configured)
    {
        // Validated, never interpreted — how many pages `1-3` selects from a two-page document is the
        // CLI's business, and the worker counts what appeared. What IS interpreted is contiguity from 1,
        // and only because the count is consumed as a range downstream; the spelling is passed through
        // untouched, so `1,2,3` reaches the CLI as `1,2,3`.
        Read((WorkerSettings.ThumbnailPagesKey, configured)).ThumbnailPages.ShouldBe(configured);
    }

    [Fact]
    public void Given_the_two_CLI_settings_When_they_differ_Then_each_mode_gets_its_own_binary()
    {
        // CONFORMANCE.md §5's progressive integration: diagnose points at the real CLI months before
        // convert does, and the image carries both. "No code change in the worker, two config values
        // and an image rebuild" — this row is what makes that sentence true.
        WorkerSettings settings = Read(
            (WorkerSettings.ConvertCliKey, "/opt/stub/rendlio"),
            (WorkerSettings.DiagnoseCliKey, "/opt/engine/rendlio"));

        settings.ConvertCli.ShouldBe("/opt/stub/rendlio");
        settings.DiagnoseCli.ShouldBe("/opt/engine/rendlio");
    }

    [Fact]
    public void Given_the_visibility_timeout_When_it_is_read_Then_it_is_120_seconds_and_above_the_hard_kill()
    {
        // FS-16 §4: "Visibility timeout 120 s (> 90 s worker hard kill)". The parenthetical is the
        // reason for the number, so both halves are asserted together.
        WorkerSettings.VisibilityTimeout.ShouldBe(TimeSpan.FromSeconds(120));
        WorkerSettings.VisibilityTimeout.ShouldBeGreaterThan(WorkerSettings.DefaultHardKill);
    }

    [Theory]
    [InlineData("120")]
    [InlineData("200")]
    public void Given_a_hard_kill_at_or_above_the_visibility_timeout_When_settings_are_read_Then_the_boot_fails(
        string configured)
    {
        // A hard kill that reached the visibility timeout would let a message reappear while its own
        // child was still running, so two replicas would convert one job and race on its status.json.
        // Failing the revision is the right time to find that out.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((WorkerSettings.HardKillSecondsKey, configured)));

        failure.Message.ShouldContain(WorkerSettings.HardKillSecondsKey);
    }

    [Theory]
    [InlineData(WorkerSettings.HardKillSecondsKey, "0")]
    [InlineData(WorkerSettings.HardKillSecondsKey, "-1")]
    [InlineData(WorkerSettings.HardKillSecondsKey, "ninety")]
    [InlineData(WorkerSettings.HardKillSecondsKey, "90.5")]
    [InlineData(WorkerSettings.PoisonDequeuesKey, "0")]
    [InlineData(WorkerSettings.PoisonDequeuesKey, "-3")]
    [InlineData(WorkerSettings.PoisonDequeuesKey, "three")]
    public void Given_a_malformed_value_When_settings_are_read_Then_the_boot_fails_naming_the_key(
        string key,
        string value)
    {
        // Read at boot, not per message: a malformed value should fail the revision rather than the
        // first job it touches, and the message has to name the key or the operator is guessing.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((key, value)));

        failure.Message.ShouldContain(key);
        failure.Message.ShouldContain(value);
    }

    [Fact]
    public void Given_a_configured_hard_kill_When_it_is_read_Then_it_governs()
    {
        Read((WorkerSettings.HardKillSecondsKey, "5")).HardKill.ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Given_a_blank_value_When_it_is_read_Then_the_default_stands()
    {
        // An ACA revision that sets a variable to the empty string is saying nothing, not saying "".
        Read((WorkerSettings.ConvertCliKey, "   ")).ConvertCli.ShouldBe(WorkerSettings.DefaultCli);
    }

    [Fact]
    public void Given_the_failure_reasons_When_they_are_listed_Then_they_are_the_four_FS16_step_4_outcomes()
    {
        // A closed set behind a private constructor: a fifth reason will not compile. This row holds
        // the four spellings, which are what an API consumer (B2-09's status endpoint) reads.
        Jobs.JobFailureReason.All.Select(reason => reason.Wire).ShouldBe(
            ["invalid_input", "resource_limit", "timeout", "internal_error"]);
    }

    [Fact]
    public void Given_the_timeout_discriminator_When_it_is_read_Then_it_is_W8109()
    {
        // FS-12 §5's wall-clock timeout row, and the whole of FS-16 §5 step 4's "when the report says
        // the limit was the timeout".
        ExitCodes.TimeoutWarningCode.ShouldBe("W8109");
    }

    private static WorkerSettings Read(params (string Key, string Value)[] values) =>
        WorkerSettings.Read(new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(
                pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build());
}
