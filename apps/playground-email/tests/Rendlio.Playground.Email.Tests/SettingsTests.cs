using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The job's startup settings: the <c>PLAY_*</c> family, and the one secret among them.
/// </summary>
/// <remarks>
/// A malformed value must fail the execution rather than the first message it touches: an ACA Job that
/// started, drained the queue and failed every send would spend each message's delivery ladder on a
/// configuration mistake.
/// </remarks>
public sealed class SettingsTests
{
    [Fact]
    public void The_defaults_are_the_FS16_names_and_numbers()
    {
        EmailJobSettings settings = Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "token",
        });

        settings.EmailsQueue.ShouldBe("emails");
        settings.From.ShouldBe("playground@mail.rendlio.com");
        settings.PoisonDequeues.ShouldBe(3);
        settings.PostmarkServerToken.ShouldBe("token");
    }

    [Fact]
    public void The_queue_name_is_the_same_key_and_default_the_producer_uses()
    {
        // The producer reads PLAY_EMAILS_QUEUE too (the converter worker's WorkerSettings). Two spellings
        // would be two things to keep in step for one queue.
        EmailJobSettings.EmailsQueueKey.ShouldBe("PLAY_EMAILS_QUEUE");
        EmailJobSettings.DefaultEmailsQueue.ShouldBe("emails");
    }

    [Fact]
    public void Every_operational_key_is_in_the_PLAY_namespace()
    {
        // RENDLIO_* is the engine's family (FS-00 §2); this lane's switches are PLAY_*. The provider token
        // is the one exception and is named after the provider.
        foreach (string key in new[]
        {
            EmailJobSettings.EmailsQueueKey,
            EmailJobSettings.FromKey,
            EmailJobSettings.PoisonDequeuesKey,
        })
        {
            key.ShouldStartWith("PLAY_");
        }

        EmailJobSettings.PostmarkServerTokenKey.ShouldBe("POSTMARK_SERVER_TOKEN");
        EmailJobSettings.PostmarkServerTokenKey.ShouldNotStartWith("RENDLIO_");
    }

    [Fact]
    public void A_missing_token_fails_the_boot_and_the_message_names_the_vault_secret()
    {
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read(new Dictionary<string, string?> { [EmailJobSettings.PostmarkServerTokenKey] = null }));

        failure.Message.ShouldContain(EmailJobSettings.PostmarkServerTokenKey);
        failure.Message.ShouldContain("postmark-server-token");
        failure.Message.ShouldContain("Key Vault");
    }

    [Theory]
    [InlineData("with\nnewline")]
    [InlineData("with\rcarriage-return")]
    [InlineData("with\0nul")]
    public void A_token_holding_a_control_character_is_refused_without_echoing_it(string token)
    {
        // Nothing in HttpRequestMessage.Headers.TryAddWithoutValidation or the socket handler beneath it
        // looks at a header's VALUE, so this is the only place a truncated credential is caught.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read(new Dictionary<string, string?> { [EmailJobSettings.PostmarkServerTokenKey] = token }));

        failure.Message.ShouldContain("control character");
        failure.Message.ShouldNotContain("with");
    }

    [Fact]
    public void A_token_is_not_trimmed()
    {
        // A secret is whatever the vault holds. Quietly authenticating with a different string would make
        // the rejection that followed unexplainable.
        Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = " padded ",
        }).PostmarkServerToken.ShouldBe(" padded ");
    }

    [Theory]
    [InlineData("licences@mail.rendlio.com")]
    [InlineData("playground@mail.rendlio.com")]
    [InlineData("no-reply@mail.rendlio.com")]
    public void Any_local_part_on_the_verified_sending_domain_is_accepted(string from)
    {
        Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "token",
            [EmailJobSettings.FromKey] = from,
        }).From.ShouldBe(from);
    }

    [Theory]
    [InlineData("playground@rendlio.com")]
    [InlineData("playground@mail.rendlio.com.evil.example")]
    [InlineData("playground@example.com")]
    [InlineData("mail.rendlio.com")]
    [InlineData("playground@@mail.rendlio.com")]
    [InlineData("@mail.rendlio.com")]
    [InlineData("Rendlio Playground <playground@mail.rendlio.com>")]
    [InlineData("a@mail.rendlio.com,b@mail.rendlio.com")]
    public void A_sender_off_the_verified_domain_or_in_display_name_form_fails_the_boot(string from)
    {
        // The domain's DKIM and Return-Path are what make the send deliverable (FAMILY-CONTRACTS). An
        // address off it is refused here rather than by the provider on every message, where the operator
        // would be left reading an error code.
        InvalidOperationException failure = Should.Throw<InvalidOperationException>(
            () => Read(new Dictionary<string, string?>
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "token",
                [EmailJobSettings.FromKey] = from,
            }));

        failure.Message.ShouldContain(EmailJobSettings.FromKey);
        failure.Message.ShouldContain("mail.rendlio.com");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("three")]
    [InlineData("3.5")]
    [InlineData(" 3 x")]
    public void A_malformed_delivery_threshold_fails_the_boot(string configured)
    {
        Should.Throw<InvalidOperationException>(
            () => Read(new Dictionary<string, string?>
            {
                [EmailJobSettings.PostmarkServerTokenKey] = "token",
                [EmailJobSettings.PoisonDequeuesKey] = configured,
            }));
    }

    [Fact]
    public void A_configured_delivery_threshold_is_read()
    {
        // FS-16 OPEN-5 has not settled between 3 and 5, so the day it answers 5 it is a revision setting
        // and not a release.
        Read(new Dictionary<string, string?>
        {
            [EmailJobSettings.PostmarkServerTokenKey] = "token",
            [EmailJobSettings.PoisonDequeuesKey] = "5",
        }).PoisonDequeues.ShouldBe(5);
    }

    [Fact]
    public void Read_refuses_a_null_configuration()
    {
        Should.Throw<ArgumentNullException>(() => EmailJobSettings.Read(null!));
    }

    /// <summary>
    /// Reads settings from an explicit map, so the developer's own environment cannot decide a row.
    /// </summary>
    /// <remarks>
    /// In-memory only, with no environment source behind it. A row that read the real environment would
    /// pass or fail depending on whether the developer running it happens to have
    /// <c>POSTMARK_SERVER_TOKEN</c> or a <c>PLAY_*</c> value exported — and the missing-token row would be
    /// the first to go green for the wrong reason.
    /// </remarks>
    private static EmailJobSettings Read(Dictionary<string, string?> values) =>
        EmailJobSettings.Read(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
}
