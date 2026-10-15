using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// <c>PLAY_JOBS_QUEUE</c> — the FS-16 §4 queue name, and the boot it fails.
/// </summary>
/// <remarks>
/// The same discipline as <c>PLAY_RATELIMITS_TABLE</c>, and with more at stake: an illegal queue
/// name would surface on the first ACCEPTED upload rather than on the first request — a 500 after
/// the blob has already been written, at whatever hour the first real caller arrives. A name that is
/// legal but wrong is worse still, and nothing in this repository can catch that one: the app would
/// create its own queue beside the provisioned one and write into it forever, with the worker
/// reading an empty one and every job answered 202.
/// </remarks>
public sealed class JobsQueueSettingsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_unset_value_is_the_documented_default(string? configured)
    {
        Read((PlaygroundSettings.JobsQueueKey, configured)).JobsQueue.ShouldBe("convert-jobs");
        PlaygroundSettings.DefaultJobsQueue.ShouldBe("convert-jobs");
    }

    [Theory]
    [InlineData("convert-jobs")]
    [InlineData("abc")]
    [InlineData("a1b")]
    [InlineData("convert-jobs-staging")]
    public void A_legal_queue_name_is_taken_as_configured(string configured)
    {
        Read((PlaygroundSettings.JobsQueueKey, configured)).JobsQueue.ShouldBe(configured);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("Convert-Jobs")]
    [InlineData("convert_jobs")]
    [InlineData("-convert")]
    [InlineData("convert-")]
    [InlineData("convert--jobs")]
    [InlineData("convert jobs")]
    [InlineData("convert.jobs")]
    public void A_name_Azure_would_refuse_fails_the_boot(string configured)
    {
        // Azure Queue Storage's own rule: 3-63 characters of lower-case letters, digits and hyphens,
        // starting and ending alphanumeric, no two hyphens in a row.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read((PlaygroundSettings.JobsQueueKey, configured)));

        failure.Message.ShouldContain(PlaygroundSettings.JobsQueueKey, Case.Sensitive);
    }

    [Fact]
    public void A_name_of_64_characters_fails_the_boot_and_63_does_not()
    {
        string atBound = new('a', 63);
        string overBound = new('a', 64);

        Read((PlaygroundSettings.JobsQueueKey, atBound)).JobsQueue.ShouldBe(atBound);
        Should.Throw<InvalidOperationException>(() => Read((PlaygroundSettings.JobsQueueKey, overBound)));
    }

    [Fact]
    public void The_value_is_trimmed_the_way_every_other_name_setting_is()
    {
        // A trailing newline is what a Bicep parameter or a copied secret most often arrives with,
        // and a queue named "convert-jobs\n" is a queue the worker is not reading.
        Read((PlaygroundSettings.JobsQueueKey, "  convert-jobs  ")).JobsQueue.ShouldBe("convert-jobs");
    }

    private static PlaygroundSettings Read(params (string Key, string? Value)[] settings) =>
        PlaygroundSettings.Read(
            new ConfigurationBuilder()
                .AddInMemoryCollection(settings.ToDictionary(
                    setting => setting.Key,
                    setting => setting.Value,
                    StringComparer.Ordinal))
                .Build());
}
