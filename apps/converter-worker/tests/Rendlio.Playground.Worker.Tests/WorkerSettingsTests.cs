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
