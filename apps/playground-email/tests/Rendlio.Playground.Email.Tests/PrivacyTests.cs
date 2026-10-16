using Rendlio.Playground.Email.Jobs;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Tests.Fakes;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// FS-16 §7's privacy rule, asserted against what this job would actually write: "The address lives only
/// in the queue message and provider send log."
/// </summary>
/// <remarks>
/// <para>The recipient's e-mail is the one piece of user data this service handles, and it has exactly
/// two legitimate destinations: the Postmark request, and nothing else. Every row here drives a real path
/// and then reads every rendered log line and every metric dimension the path produced — so a value that
/// reached a log through a message template, and not only through a literal, is caught.</para>
/// <para>The job id is deliberately NOT held to the same rule: it is the identifier the submitter is shown
/// on the result page, and without it in the log a "no email arrived" question has no answer.</para>
/// </remarks>
public sealed class PrivacyTests
{
    private const string Address = "privacy-probe@customer.example";

    [Fact]
    public async Task No_log_line_from_a_successful_send_carries_the_address()
    {
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(email: Address));

        await scenario.RunAsync();

        scenario.Sender.Single().To.ShouldBe(Address, "the address must reach the provider");
        AssertNoAddress(scenario);
    }

    [Fact]
    public async Task No_log_line_from_a_failed_send_carries_the_address()
    {
        // The failure path is where an address is most likely to leak: an exception raised while handling
        // a message is the natural place to interpolate "what were we sending, and to whom".
        using var scenario = DrainScenario.Create(
            new RecordingEmailSender(_ => throw new EmailSendException("refused", isTransient: false)));
        scenario.Queue.Enqueue(Messages.Body(email: Address));

        await scenario.RunAsync();

        AssertNoAddress(scenario);
    }

    [Fact]
    public async Task No_log_line_from_a_refused_message_carries_the_address()
    {
        // A parse refusal has the whole body in hand, so this is the row that keeps the parser's messages
        // honest as well as the drain's.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(email: Address + ", second@elsewhere.example"));

        await scenario.RunAsync();

        AssertNoAddress(scenario);
    }

    [Fact]
    public async Task No_log_line_from_a_duplicate_carries_the_address()
    {
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(email: Address));
        scenario.Queue.Enqueue(Messages.Body(email: Address));

        await scenario.RunAsync();

        AssertNoAddress(scenario);
    }

    [Fact]
    public async Task No_log_line_carries_the_provider_token()
    {
        // The token is a Key Vault secret. It is never logged, never in an exception message and never
        // returned — so nothing on any path may echo it.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(email: Address));

        await scenario.RunAsync();

        foreach (string line in scenario.Logs.Lines)
        {
            line.ShouldNotContain(scenario.Settings.PostmarkServerToken);
        }
    }

    [Fact]
    public async Task No_log_line_quotes_the_message_body()
    {
        // A body carries the address, so a log line that quoted one for diagnosis would carry it too. The
        // probe is a value that appears in the body and nowhere else this job would legitimately print.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(email: Address, resultStatus: "\"success\""));

        await scenario.RunAsync();

        foreach (string line in scenario.Logs.Lines)
        {
            line.ShouldNotContain("\"email\"");
            line.ShouldNotContain("featureSummary");
        }
    }

    [Fact]
    public async Task The_job_id_IS_logged_because_a_delivery_question_has_no_other_handle()
    {
        // The counterpart to every row above: the privacy rule is about user data, and a job id is not
        // user data. A suite that only asserted absences could be satisfied by a service that logged
        // nothing useful at all.
        using var scenario = DrainScenario.Create();
        scenario.Queue.Enqueue(Messages.Body(email: Address));

        await scenario.RunAsync();

        scenario.Logs.Lines.ShouldContain(line => line.Contains(Messages.JobId, StringComparison.Ordinal));
    }

    [Fact]
    public void A_parse_refusal_never_names_the_address_even_when_the_address_is_what_was_wrong()
    {
        EmailJobMessageException refusal = Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(email: Address + " extra@elsewhere.example")));

        refusal.Message.ShouldNotContain("privacy-probe");
        refusal.Message.ShouldNotContain("customer.example");
        refusal.ToString().ShouldNotContain("privacy-probe");
    }

    private static void AssertNoAddress(DrainScenario scenario)
    {
        foreach (string line in scenario.Logs.Lines)
        {
            line.ShouldNotContain("privacy-probe");
            line.ShouldNotContain("customer.example");
        }

        foreach (RecordedMetric metric in scenario.Metrics.Counts)
        {
            metric.Name.ShouldNotContain("privacy-probe");
            foreach (KeyValuePair<string, string> dimension in metric.Dimensions)
            {
                dimension.Key.ShouldNotContain("privacy-probe");
                dimension.Value.ShouldNotContain("privacy-probe");
                dimension.Value.ShouldNotContain("customer.example");
            }
        }
    }
}
