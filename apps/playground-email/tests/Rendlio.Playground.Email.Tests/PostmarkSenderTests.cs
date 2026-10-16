using System.Net;
using System.Text.Json;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Tests.Fakes;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The Postmark adapter: the one request it builds and the one response it reads.
/// </summary>
/// <remarks>
/// Mocked at the transport rather than at the port, because the request's own shape — endpoint, token
/// header, content type, field names — is what these rows are about, and a substituted port would assert
/// nothing about it. Nothing here reaches <c>api.postmarkapp.com</c> and nothing here holds a real token.
/// </remarks>
public sealed class PostmarkSenderTests
{
    private const string Token = "not-a-real-token";

    private static readonly OutboundEmail Email = new(
        "playground@mail.rendlio.com",
        Messages.Recipient,
        "Your Rendlio playground conversion is ready",
        "text part",
        "<p>html part</p>");

    [Fact]
    public async Task The_request_is_a_POST_to_the_documented_endpoint_with_the_token_header()
    {
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, Accepted());
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        await sender.SendAsync(Email);

        CapturedRequest request = handler.Single();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Uri!.ToString().ShouldBe(PostmarkEmailSender.Endpoint);
        request.ServerToken.ShouldBe(Token);
        request.MediaType.ShouldBe("application/json");
    }

    [Fact]
    public async Task The_body_carries_both_parts_the_sender_and_the_transactional_stream()
    {
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, Accepted());
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        await sender.SendAsync(Email);

        using var body = JsonDocument.Parse(handler.Single().Body);
        JsonElement root = body.RootElement;

        root.GetProperty("From").GetString().ShouldBe(Email.From);
        root.GetProperty("To").GetString().ShouldBe(Email.To);
        root.GetProperty("Subject").GetString().ShouldBe(Email.Subject);
        root.GetProperty("TextBody").GetString().ShouldBe(Email.TextBody);
        root.GetProperty("HtmlBody").GetString().ShouldBe(Email.HtmlBody);
        root.GetProperty("MessageStream").GetString().ShouldBe(PostmarkEmailSender.TransactionalStream);
    }

    [Fact]
    public async Task Open_and_link_tracking_are_both_off()
    {
        // A playground notification is not a campaign. FS-16 §7 puts the address in the queue message and
        // the provider's send log; an open record would be a third place it existed, and link tracking
        // would put a redirect between the recipient and a page that expires in an hour.
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, Accepted());
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        await sender.SendAsync(Email);

        using var body = JsonDocument.Parse(handler.Single().Body);
        body.RootElement.GetProperty("TrackOpens").GetBoolean().ShouldBeFalse();
        body.RootElement.GetProperty("TrackLinks").GetString().ShouldBe("None");
    }

    [Fact]
    public async Task No_attachment_and_no_reply_to_are_sent_at_all()
    {
        // Absences that are decisions: FS-16 §7 gives this email a summary and a link, and names no
        // reply address for the playground (E-OPEN-3).
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, Accepted());
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        await sender.SendAsync(Email);

        using var body = JsonDocument.Parse(handler.Single().Body);
        body.RootElement.TryGetProperty("Attachments", out _).ShouldBeFalse();
        body.RootElement.TryGetProperty("ReplyTo", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task An_accepted_send_returns_the_provider_id_and_the_provider_timestamp()
    {
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, Accepted());
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        EmailSendResult result = await sender.SendAsync(Email);

        result.ProviderMessageId.ShouldBe("11111111-2222-3333-4444-555555555555");
        result.AcceptedUtc.ShouldBe(new DateTimeOffset(2026, 8, 25, 9, 15, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task An_accepted_send_with_no_timestamp_is_still_accepted()
    {
        // Nothing in FS-16 §9 measures this send's latency, and failing an accepted send would leave the message on the queue and send the
        // recipient a second copy — the one outcome FS-16 §7's "ONE transactional email" rules out.
        using StubHttpMessageHandler handler = new(
            HttpStatusCode.OK,
            """{ "MessageID": "abc", "ErrorCode": 0 }""");
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        EmailSendResult result = await sender.SendAsync(Email);

        result.ProviderMessageId.ShouldBe("abc");
        result.AcceptedUtc.ShouldBeNull();
    }

    [Fact]
    public async Task A_two_hundred_the_adapter_cannot_read_is_a_permanent_failure()
    {
        // Postmark answers this endpoint with JSON, so a 200 that is not JSON was written by something
        // else on the path. Not transient: the message may already have gone out, and a retry would send
        // a second copy rather than settle the question.
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, "<html>proxy</html>");
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        EmailSendException failure = await Should.ThrowAsync<EmailSendException>(() => sender.SendAsync(Email));

        failure.IsTransient.ShouldBeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.UnprocessableEntity, false)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    public async Task Throttling_and_outages_are_transient_and_refusals_are_not(HttpStatusCode status, bool transient)
    {
        using StubHttpMessageHandler handler = new(status, """{ "ErrorCode": 406, "Message": "x" }""");
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        EmailSendException failure = await Should.ThrowAsync<EmailSendException>(() => sender.SendAsync(Email));

        failure.IsTransient.ShouldBe(transient);
        failure.ProviderErrorCode.ShouldBe(406);
    }

    [Fact]
    public async Task A_refusal_names_the_status_and_the_provider_code_but_never_the_recipient()
    {
        // Postmark's own `Message` field quotes the address for an inactive or rejected recipient, which
        // is why it is deliberately not read into the exception: an exception message reaches the log.
        using StubHttpMessageHandler handler = new(
            HttpStatusCode.UnprocessableEntity,
            $$"""{ "ErrorCode": 406, "Message": "You tried to send to a recipient that has been marked as inactive: {{Messages.Recipient}}" }""");
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        EmailSendException failure = await Should.ThrowAsync<EmailSendException>(() => sender.SendAsync(Email));

        failure.Message.ShouldContain("422");
        failure.Message.ShouldContain("406");
        failure.Message.ShouldNotContain(Messages.Recipient);
        failure.Message.ShouldNotContain("inactive");
    }

    [Fact]
    public async Task An_unreachable_endpoint_is_transient()
    {
        using StubHttpMessageHandler handler = new(_ => throw new HttpRequestException("no route to host"));
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        EmailSendException failure = await Should.ThrowAsync<EmailSendException>(() => sender.SendAsync(Email));

        failure.IsTransient.ShouldBeTrue();
    }

    [Fact]
    public async Task An_already_cancelled_token_stops_the_send_before_a_request_is_built()
    {
        // A send started after the host stopped waiting for it is exactly the duplicate FS-16 §7's "ONE
        // transactional email" rules out: nothing would be left to record that it went.
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, Accepted());
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        await Should.ThrowAsync<OperationCanceledException>(
            () => sender.SendAsync(Email, new CancellationToken(canceled: true)));

        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_sender_refuses_a_null_message_and_a_null_settings_object()
    {
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, Accepted());
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        await Should.ThrowAsync<ArgumentNullException>(() => sender.SendAsync(null!));
        Should.Throw<ArgumentNullException>(() => new PostmarkEmailSender(null!, http));
        Should.Throw<ArgumentNullException>(() => new PostmarkEmailSender(EmailJobSettings.ForTests(Token), null!));
    }

    [Fact]
    public async Task A_supplied_client_is_left_to_its_owner()
    {
        // The constructor that takes a client does not own it: disposing the sender must not close a
        // client the host is still using.
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, Accepted());
        using HttpClient http = new(handler);

        using (PostmarkEmailSender first = new(EmailJobSettings.ForTests(Token), http))
        {
            await first.SendAsync(Email);
        }

        using PostmarkEmailSender second = new(EmailJobSettings.ForTests(Token), http);
        await second.SendAsync(Email);

        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_two_hundred_carrying_a_provider_error_code_is_a_failure_and_not_an_acceptance()
    {
        // The status alone does not decide it. Postmark answers this endpoint with an ErrorCode in the
        // body, and reading a non-zero one as success would return a provider id for a message nobody
        // accepted — which makes the drain DELETE a queue message whose email never went out, and the
        // notification is then lost with no counter to show for it.
        using StubHttpMessageHandler handler = new(
            HttpStatusCode.OK,
            """{ "MessageID": "", "ErrorCode": 300, "Message": "Invalid email request" }""");
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        EmailSendException failure = await Should.ThrowAsync<EmailSendException>(() => sender.SendAsync(Email));

        failure.ProviderErrorCode.ShouldBe(300);
        failure.IsTransient.ShouldBeFalse("a 200 the provider itself flagged will read the same way next time");
        failure.Message.ShouldContain("300");
    }

    [Fact]
    public async Task An_accepted_send_with_no_message_id_still_returns_a_handle_rather_than_null()
    {
        // EmailSendResult.ProviderMessageId is logged, and a null there would be a NullReferenceException
        // on the success path — the one path that must not fail after the email has gone out.
        using StubHttpMessageHandler handler = new(HttpStatusCode.OK, """{ "ErrorCode": 0 }""");
        using HttpClient http = new(handler);
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token), http);

        EmailSendResult result = await sender.SendAsync(Email);

        result.ProviderMessageId.ShouldNotBeNull();
        result.ProviderMessageId.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_adapter_that_owns_its_client_disposes_cleanly_and_twice()
    {
        // The registration in EmailJobHost takes this constructor, so the client and handler this
        // instance created are released by the container at the end of the execution — and a container
        // that disposed twice, or a Dispose after the host had already stopped, must not throw on the
        // way out of a job execution that is otherwise finished.
        using PostmarkEmailSender sender = new(EmailJobSettings.ForTests(Token));

        // No network: the guard runs before the request is built, which is what lets the owned-client
        // constructor be exercised at all without reaching api.postmarkapp.com.
        await Should.ThrowAsync<OperationCanceledException>(
            () => sender.SendAsync(Email, new CancellationToken(canceled: true)));

        // Twice by hand, and a third time when the `using` leaves scope — which is the shape that
        // matters, because the container disposes what it created and a host that stopped on a failure
        // path can reach Dispose more than once.
        Should.NotThrow(sender.Dispose);
        Should.NotThrow(sender.Dispose);
    }

    private static string Accepted() =>
        """
        {
          "To": "a@b.example",
          "SubmittedAt": "2026-08-25T09:15:00Z",
          "MessageID": "11111111-2222-3333-4444-555555555555",
          "ErrorCode": 0,
          "Message": "OK"
        }
        """;
}
