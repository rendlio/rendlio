using System.Globalization;
using Rendlio.Playground.Email.Jobs;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The FS-16 §7 message contract, read from the consumer's side: what this job accepts, and every
/// refusal.
/// </summary>
/// <remarks>
/// The message is untrusted input whose <c>jobId</c> becomes a URL a user clicks and whose
/// <c>email</c> becomes an outbound recipient, so these rows are as much a security surface as a schema
/// one.
/// </remarks>
public sealed class MessageContractTests
{
    /// <summary>
    /// The <c>result.status</c> enum of <c>schemas/compat-report.v1.schema.json</c>, transcribed from the
    /// schema rather than read from the code under test.
    /// </summary>
    private static readonly string[] SchemaStatuses =
        ["success", "warnings", "unsupported-content", "invalid-input", "resource-limit", "error"];

    [Fact]
    public void The_producers_own_published_example_parses_to_the_values_it_states()
    {
        // The contract-consumption row: the fixture is copied out of
        // apps/converter-worker/README.md, so this asserts against the producer's written-down output
        // rather than against a shape this suite invented.
        EmailJobMessage message = EmailJobMessageParser.Parse(Messages.ProducerExample);

        message.JobId.ShouldBe(Messages.JobId);
        message.Email.ShouldBe(Messages.Recipient);
        message.Context.Pages.ShouldBe(12);
        message.Context.ResultStatus.ShouldBe("unsupported-content");
        message.Context.WarningCount.ShouldBe(3);
        message.Context.Features.ShouldBe(new FeatureSummary(41, 2, 1, 0));
    }

    [Fact]
    public void Parse_refuses_null()
    {
        Should.Throw<ArgumentNullException>(() => EmailJobMessageParser.Parse(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ not json")]
    public void A_body_that_is_not_an_FS16_document_is_refused(string body)
    {
        Should.Throw<EmailJobMessageException>(() => EmailJobMessageParser.Parse(body));
    }

    [Fact]
    public void An_unknown_top_level_property_is_refused()
    {
        // The producer is one code path in one repo and its output is pinned byte for byte by its own
        // suite, so an extra property means a producer speaking a schema this job does not know. E-OPEN-1
        // records what that costs on a rolling deploy.
        EmailJobMessageException refusal = Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(extra: "\"schemaVersion\":2")));

        refusal.Message.ShouldContain("well-formed");
    }

    [Fact]
    public void An_unknown_context_property_is_refused()
    {
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(
                Messages.Body(featureSummary: Messages.Features(1, 0, 0, 0) + ",\"extra\":1")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("../../etc/passwd")]
    [InlineData("9f3c2d845f474d7e9a1e1f2b3c4d5e6f")]
    public void A_jobId_that_is_not_a_hyphenated_GUID_is_refused(string? jobId)
    {
        // The defence for the result-page URL. A jobId that never becomes a Guid never becomes a path
        // segment — and the last case shows the check is TryParseExact("D") and not TryParse, which
        // would accept the unhyphenated form and change the link the site is asked for.
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(jobId: jobId)));
    }

    [Fact]
    public void A_jobId_is_re_serialised_from_the_parsed_value_rather_than_passed_through()
    {
        // Upper case in, canonical lower case out: what reaches the URL is 36 characters drawn from
        // [0-9a-f-] whatever the producer sent.
        EmailJobMessage message = EmailJobMessageParser.Parse(
            Messages.Body(jobId: Messages.JobId.ToUpperInvariant()));

        message.JobId.ShouldBe(Messages.JobId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("playground-summary")]
    [InlineData("account-delivery")]
    public void A_template_other_than_playground_report_is_refused(string? template)
    {
        // One template, not a family (FAMILY-CONTRACTS). A message naming another one is a producer this
        // job does not implement, and is refused rather than rendered with the one template it has.
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(template: template)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-at-sign")]
    [InlineData("@no-local-part.example")]
    [InlineData("no-domain@")]
    [InlineData("two@at@signs.example")]
    [InlineData("no-dot@localhost")]
    public void An_address_that_is_not_one_deliverable_recipient_is_refused(string? email)
    {
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(email: email)));
    }

    [Theory]
    [InlineData("them@x.example, attacker@y.example")]
    [InlineData("them@x.example;attacker@y.example")]
    [InlineData("Someone <them@x.example>")]
    [InlineData("them@x.example attacker@y.example")]
    public void An_address_that_could_split_into_a_recipient_list_is_refused(string email)
    {
        // The reason the check is narrow rather than permissive: Postmark's `To` takes a comma-separated
        // list of recipients, so a value that splits would deliver one submitter's report to a stranger.
        // MailAddress would have accepted the display-name form.
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(email: email)));
    }

    [Theory]
    [InlineData(@"a\nb@c.example")]
    [InlineData(@"a\rb@c.example")]
    [InlineData(@"a\tb@c.example")]
    [InlineData(@"them@x.example\r\nBcc:attacker")]
    public void An_address_carrying_an_escaped_control_character_is_refused(string escaped)
    {
        // The parser's refusal is by CATEGORY, not by a list, and this is the row that says so. A
        // control character cannot arrive as a raw byte — JSON forbids one inside a string — so the
        // only way a producer can send one is the escape sequence, and each argument above is the
        // escape spelled in the JSON body rather than in this file. The last one is the classic
        // header-injection shape: it does not reach a header here (the recipient goes into a JSON
        // body, which System.Text.Json escapes) but an address that carries CRLF is not one
        // deliverable recipient by any reading, and refusing it is what keeps that true if the
        // provider is ever reached some other way.
        EmailJobMessageException refusal = Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(email: escaped)));

        // It has to be the ADDRESS check that refused it, not the JSON reader choking on a malformed
        // body — a row that passed for the second reason would prove nothing about the first. Both
        // facts below are only true once the document parsed and the jobId was read.
        refusal.JobId.ShouldBe(Messages.JobId);
        refusal.Message.ShouldContain("deliverable address");
    }

    [Fact]
    public void A_count_too_large_for_its_type_is_refused_rather_than_wrapped()
    {
        // A page count past int.MaxValue is a producer this job does not know; the alternative to a
        // refusal is an overflow rendered into someone's inbox as a negative number of pages.
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(pages: "2147483648")));
    }

    [Fact]
    public void A_refusal_never_quotes_the_address()
    {
        // FS-16 §7 confines the address to the queue message and the provider's send log, and an
        // exception message reaches ours.
        const string Address = "someone-real@customer.example, second@elsewhere.example";

        EmailJobMessageException refusal = Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(email: Address)));

        refusal.Message.ShouldNotContain("customer.example");
        refusal.Message.ShouldNotContain("someone-real");
    }

    [Fact]
    public void A_refusal_after_the_jobId_was_read_carries_it_so_an_operator_can_correlate()
    {
        EmailJobMessageException refusal = Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(email: "bad")));

        refusal.JobId.ShouldBe(Messages.JobId);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("warnings")]
    [InlineData("unsupported-content")]
    [InlineData("invalid-input")]
    [InlineData("resource-limit")]
    [InlineData("error")]
    public void Every_result_status_the_compat_report_schema_allows_is_accepted(string status)
    {
        EmailJobMessage message = EmailJobMessageParser.Parse(
            Messages.Body(resultStatus: $"\"{status}\""));

        message.Context.ResultStatus.ShouldBe(status);
    }

    [Fact]
    public void The_six_statuses_this_job_knows_are_the_six_the_schema_enumerates()
    {
        // Pinned as a set rather than only exercised one by one, so an added or renamed member is a
        // failing row here and not a message refused in production.
        EmailJobMessage.ReportStatuses.ShouldBe(SchemaStatuses);
    }

    [Fact]
    public void A_result_status_outside_the_schemas_enum_is_refused()
    {
        // It would otherwise be an arbitrary string from a queue message rendered into a user's
        // inbox.
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(resultStatus: "\"<script>alert(1)</script>\"")));
    }

    [Fact]
    public void A_result_status_of_JSON_null_means_no_readable_report_and_is_accepted()
    {
        EmailJobMessage message = EmailJobMessageParser.Parse(Messages.Body(resultStatus: "null"));

        message.Context.ResultStatus.ShouldBeNull();
    }

    [Fact]
    public void An_absent_result_status_reads_the_same_as_JSON_null()
    {
        // The one field where absent and null are read alike, because both mean the same sentence in the
        // template — see the parser's own note.
        EmailJobMessage message = EmailJobMessageParser.Parse(Messages.Body(resultStatus: null));

        message.Context.ResultStatus.ShouldBeNull();
    }

    [Fact]
    public void A_missing_context_is_refused()
    {
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(
                "{\"jobId\":\"" + Messages.JobId + "\",\"email\":\"" + Messages.Recipient
                + "\",\"template\":\"playground-report\"}"));
    }

    [Fact]
    public void A_missing_featureSummary_is_refused()
    {
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(featureSummary: null)));
    }

    [Theory]
    [InlineData("pages")]
    [InlineData("warningCount")]
    [InlineData("rendered")]
    [InlineData("approximated")]
    [InlineData("unsupported")]
    [InlineData("skipped")]
    public void A_dropped_count_is_refused_rather_than_read_as_zero(string field)
    {
        // The row this whole strictness exists for. A rendered "no warnings" and a producer that renamed
        // warningCount are indistinguishable to the person reading the email, and only one of them is
        // true — so a missing count is a refusal, not a default.
        string body = field switch
        {
            "pages" => Messages.Body(pages: null),
            "warningCount" => Messages.Body(warningCount: null),
            _ => Messages.Body(featureSummary: FeaturesWithout(field)),
        };

        EmailJobMessageException refusal = Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(body));

        refusal.Message.ShouldContain(field);
    }

    [Theory]
    [InlineData("pages")]
    [InlineData("warningCount")]
    public void A_negative_count_is_refused(string field)
    {
        string body = field == "pages"
            ? Messages.Body(pages: "-1")
            : Messages.Body(warningCount: "-1");

        Should.Throw<EmailJobMessageException>(() => EmailJobMessageParser.Parse(body));
    }

    [Fact]
    public void A_count_written_as_a_string_is_refused()
    {
        // Deliberately not AllowReadingFromString: accepting "12" would let two producers disagree about
        // the wire format while both appeared to work.
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(Messages.Body(pages: "\"12\"")));
    }

    [Fact]
    public void A_differently_cased_property_name_is_an_unknown_property()
    {
        // FS-16 §7 spells the names once. Case-insensitive reading would let `JobId` and `jobId` both
        // work and neither be the contract.
        Should.Throw<EmailJobMessageException>(
            () => EmailJobMessageParser.Parse(
                Messages.Body(jobId: null, extra: "\"JobId\":\"" + Messages.JobId + "\"")));
    }

    private static string FeaturesWithout(string field)
    {
        Dictionary<string, int> counts = new(StringComparer.Ordinal)
        {
            ["rendered"] = 41,
            ["approximated"] = 2,
            ["unsupported"] = 1,
            ["skipped"] = 0,
        };
        counts.Remove(field);

        return "{" + string.Join(
            ',',
            counts.Select(pair => string.Create(
                CultureInfo.InvariantCulture,
                $"\"{pair.Key}\":{pair.Value}"))) + "}";
    }
}
