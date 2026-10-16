using Rendlio.Playground.Email.Jobs;
using Rendlio.Playground.Email.Mail;
using Rendlio.Playground.Email.Templates;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The rendered <c>playground-report</c> template: what FS-16 §7 requires it to say, what OPEN-6's
/// fallback requires it not to say, and the rule that nothing content-derived can reach it.
/// </summary>
public sealed class TemplateTests
{
    private static readonly string From = EmailJobSettings.DefaultFrom;

    [Fact]
    public void Render_refuses_a_null_message_or_a_blank_sender()
    {
        Should.Throw<ArgumentNullException>(() => PlaygroundReportTemplate.Render(null!, From));
        Should.Throw<ArgumentException>(() => PlaygroundReportTemplate.Render(Message(), " "));
    }

    [Fact]
    public void Both_parts_carry_the_report_summary_FS16_asks_for()
    {
        // "report summary inline" — the four numbers the FS-16 §7 context carries, and no fifth thing.
        OutboundEmail email = PlaygroundReportTemplate.Render(Message(), From);

        foreach (string body in new[] { email.TextBody, email.HtmlBody })
        {
            body.ShouldContain("Pages: 12");
            body.ShouldContain("Compatibility warnings: 3");
            body.ShouldContain("41 rendered, 2 approximated, 1 unsupported, 0 skipped");
            body.ShouldContain("rendered, with compatibility warnings");
        }
    }

    [Fact]
    public void Both_parts_link_the_result_PAGE_and_state_the_one_hour_expiry()
    {
        // FS-16 OPEN-6's implemented fallback: the result page (FS-16 §7's route), never a SAS file URL,
        // and the expiry note with what to do after it. A direct file link would be dead on open for most
        // recipients, because FS-16 §6 wipes job blobs within the hour.
        OutboundEmail email = PlaygroundReportTemplate.Render(Message(), From);

        foreach (string body in new[] { email.TextBody, email.HtmlBody })
        {
            body.ShouldContain("https://rendlio.com/playground/r/" + Messages.JobId);
            body.ShouldContain("expire one hour after the conversion");
            body.ShouldContain("run the conversion again");
        }
    }

    [Fact]
    public void No_part_links_a_blob_or_a_SAS_token()
    {
        // The other half of OPEN-6, asserted as an absence: nothing in this email may look like a file
        // download, because the file is gone within the hour.
        OutboundEmail email = PlaygroundReportTemplate.Render(Message(), From);

        foreach (string body in new[] { email.TextBody, email.HtmlBody })
        {
            body.ShouldNotContain("blob.core.windows.net");
            body.ShouldNotContain("sig=");
            body.ShouldNotContain("out.pdf");
            body.ShouldNotContain("results/");
        }
    }

    [Fact]
    public void Both_parts_say_that_nothing_was_subscribed()
    {
        // FS-16 §7 permits no marketing-list subscription unless marketingOptIn == true, and that flag
        // does not cross this queue — so the honest thing to tell the recipient is that this is one
        // message about one conversion.
        OutboundEmail email = PlaygroundReportTemplate.Render(Message(), From);

        foreach (string body in new[] { email.TextBody, email.HtmlBody })
        {
            body.ShouldContain("not been added to any mailing list");
        }
    }

    [Fact]
    public void The_subject_is_fixed_and_does_not_vary_with_the_outcome()
    {
        // One template, one subject. A subject that said "with warnings" would put a judgement about
        // someone's workbook in a mailbox list view.
        string success = PlaygroundReportTemplate.Render(Message(status: "success"), From).Subject;
        string unsupported = PlaygroundReportTemplate.Render(Message(status: "unsupported-content"), From).Subject;

        success.ShouldBe(PlaygroundReportCopy.Subject);
        unsupported.ShouldBe(PlaygroundReportCopy.Subject);
    }

    [Theory]
    [InlineData("success", "rendered with no compatibility findings")]
    [InlineData("warnings", "rendered, with compatibility warnings")]
    [InlineData("unsupported-content", "rendered, with content we could not render faithfully")]
    [InlineData("invalid-input", "the workbook could not be read")]
    [InlineData("resource-limit", "the conversion ran out of its resource budget")]
    [InlineData("error", "the conversion failed")]
    public void Every_schema_status_has_its_own_phrase(string status, string phrase)
    {
        PlaygroundReportTemplate.Render(Message(status: status), From)
            .TextBody
            .ShouldContain("Result: " + phrase);
    }

    [Fact]
    public void A_null_status_says_no_report_was_produced_rather_than_guessing()
    {
        PlaygroundReportTemplate.Render(Message(status: null), From)
            .TextBody
            .ShouldContain("Result: " + PlaygroundReportCopy.ResultUnknown);
    }

    [Fact]
    public void Every_one_of_the_six_statuses_the_parser_accepts_has_a_phrase()
    {
        // The two closed sets have to stay the same size: a status the parser accepts and the copy has no
        // phrase for would render as "no compatibility report was produced", which would be false.
        foreach (string status in EmailJobMessage.ReportStatuses)
        {
            PlaygroundReportCopy.ResultPhrases.ContainsKey(status)
                .ShouldBeTrue($"no phrase for result status '{status}'");
        }

        PlaygroundReportCopy.ResultPhrases.Count.ShouldBe(EmailJobMessage.ReportStatuses.Count);
    }

    [Fact]
    public void The_sender_is_the_configured_one_and_the_recipient_is_the_messages()
    {
        OutboundEmail email = PlaygroundReportTemplate.Render(Message(), "playground@mail.rendlio.com");

        email.From.ShouldBe("playground@mail.rendlio.com");
        email.To.ShouldBe(Messages.Recipient);
    }

    [Fact]
    public void The_recipients_address_is_never_rendered_into_either_body()
    {
        // FS-16 §7 keeps the address to the queue message and the provider's send log. It is a header
        // value, not content — an address echoed into the body would be one more copy of it in one more
        // place, and the recipient already knows their own address.
        OutboundEmail email = PlaygroundReportTemplate.Render(Message(), From);

        email.TextBody.ShouldNotContain(Messages.Recipient);
        email.HtmlBody.ShouldNotContain(Messages.Recipient);
    }

    [Fact]
    public void The_text_part_uses_line_feeds_so_the_two_CI_legs_render_the_same_bytes()
    {
        // Environment.NewLine would make this suite's Windows leg and apps-ci's Ubuntu leg produce two
        // different messages, and only one of them would ever be noticed.
        string text = PlaygroundReportTemplate.Render(Message(), From).TextBody;

        text.ShouldNotContain("\r");
        text.ShouldContain("\n");
    }

    [Fact]
    public void Rendering_the_same_message_twice_produces_the_same_bytes()
    {
        // No clock and no randomness in the render path, so a redelivery that did get sent twice is two
        // copies of one message rather than two different ones.
        OutboundEmail first = PlaygroundReportTemplate.Render(Message(), From);
        OutboundEmail second = PlaygroundReportTemplate.Render(Message(), From);

        second.ShouldBe(first);
    }

    [Fact]
    public void The_html_part_is_a_fragment_with_no_stylesheet_and_no_document_wrapper()
    {
        string html = PlaygroundReportTemplate.Render(Message(), From).HtmlBody;

        html.ShouldNotContain("<html");
        html.ShouldNotContain("<style");
        html.ShouldContain("<a href=\"https://rendlio.com/playground/r/" + Messages.JobId + "\">");
    }

    [Fact]
    public void Every_summary_line_in_the_text_part_appears_in_the_html_part()
    {
        // One sequence feeds both renderings, and this is what says so: the two parts cannot come to
        // carry different facts.
        OutboundEmail email = PlaygroundReportTemplate.Render(Message(), From);

        foreach (string line in email.TextBody.Split('\n').Select(line => line.Trim()))
        {
            if (line.Length == 0 || line.StartsWith("http", StringComparison.Ordinal))
            {
                continue;
            }

            email.HtmlBody.Contains(line, StringComparison.Ordinal)
                .ShouldBeTrue($"the HTML part is missing '{line}'");
        }
    }

    [Fact]
    public void A_result_page_url_needs_a_job_id()
    {
        Should.Throw<ArgumentException>(() => PlaygroundReportCopy.ResultPageUrl(" "));
    }

    private static EmailJobMessage Message(string? status = "warnings") =>
        new(Messages.JobId, Messages.Recipient, new ReportContext(12, status, 3, new FeatureSummary(41, 2, 1, 0)));
}
