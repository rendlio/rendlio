using System.Net;
using System.Text;
using Rendlio.Playground.Email.Jobs;
using Rendlio.Playground.Email.Mail;

namespace Rendlio.Playground.Email.Templates;

/// <summary>
/// Renders the FS-16 §7 <c>playground-report</c> template: the summary, the result-page link with its
/// expiry note.
/// </summary>
/// <remarks>
/// <para><b>One template, and it takes no template name.</b> FAMILY-CONTRACTS rejects per-product
/// email-template parameterisation as gold-plating, and FS-16 §7 names exactly one template for this
/// queue. <see cref="EmailJobMessageParser"/> refuses a message that names any other, so nothing here
/// selects between renderings.</para>
/// <para><b>Every word comes from <see cref="PlaygroundReportCopy"/>; this file owns only the
/// layout.</b> That split is what makes FS-16 OPEN-6 ("dead-link wording: decide with marketing before
/// copy freeze") a one-file change — and it is what keeps the plain-text and HTML parts saying the same
/// thing, because they interpolate the same constants rather than two transcriptions of them.</para>
/// <para><b>Line endings are <c>\n</c>, never <see cref="Environment.NewLine"/>.</b> The rendered body
/// is asserted byte for byte by this lane's suite, which runs on Windows in the local loop and on
/// Ubuntu in <c>apps-ci</c>; a platform-dependent separator would make the same code produce two
/// different messages and one of the two legs would be the only one that ever noticed. The provider
/// owns the MIME encoding.</para>
/// <para><b>Everything interpolated is escaped for HTML anyway.</b> Every value that reaches this type
/// has already been narrowed by the parser — counts are integers, the status is one of six literals,
/// the job id is 36 characters of <c>[0-9a-f-]</c>, and the recipient is not rendered into the body at
/// all — so nothing here <em>can</em> carry markup today. It is escaped regardless, because the day a
/// context field widens, an unescaped renderer is an injection into an email a user reads and this
/// is the file that would have to be remembered.</para>
/// </remarks>
internal static class PlaygroundReportTemplate
{
    private const char Newline = '\n';

    /// <summary>Renders the message for one notification.</summary>
    /// <param name="message">The validated FS-16 §7 message.</param>
    /// <param name="from">The envelope sender, from <see cref="EmailJobSettings.From"/>.</param>
    /// <returns>The rendered message, both parts.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="from"/> is blank.</exception>
    internal static OutboundEmail Render(EmailJobMessage message, string from)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(from);

        ReportContext context = message.Context;
        string resultPage = PlaygroundReportCopy.ResultPageUrl(message.JobId);

        return new OutboundEmail(
            from,
            message.Email,
            PlaygroundReportCopy.Subject,
            RenderText(context, resultPage),
            RenderHtml(context, resultPage));
    }

    private static string RenderText(ReportContext context, string resultPage)
    {
        StringBuilder text = new();

        text.Append(PlaygroundReportCopy.Opening).Append(Newline).Append(Newline);

        text.Append(PlaygroundReportCopy.SummaryHeading).Append(Newline);
        foreach (string line in SummaryLines(context))
        {
            text.Append("  ").Append(line).Append(Newline);
        }

        text.Append(Newline);
        text.Append(PlaygroundReportCopy.ResultHeading).Append(Newline);
        text.Append("  ").Append(resultPage).Append(Newline);
        text.Append("  ").Append(PlaygroundReportCopy.ExpiryNote).Append(Newline);


        text.Append(Newline);
        text.Append(PlaygroundReportCopy.Footer).Append(Newline);

        return text.ToString();
    }

    private static string RenderHtml(ReportContext context, string resultPage)
    {
        StringBuilder html = new();

        // No <html>, <head> or CSS. A fragment is what every mail client will accept and what none of
        // them will rewrite; a stylesheet in an email is a rendering lottery, and there is nothing here
        // that needs one — two headings, a list and one link.
        html.Append("<p>").Append(Escape(PlaygroundReportCopy.Opening)).Append("</p>").Append(Newline);

        html.Append("<h2>").Append(Escape(PlaygroundReportCopy.SummaryHeading)).Append("</h2>").Append(Newline);
        html.Append("<ul>").Append(Newline);
        foreach (string line in SummaryLines(context))
        {
            html.Append("<li>").Append(Escape(line)).Append("</li>").Append(Newline);
        }

        html.Append("</ul>").Append(Newline);

        html.Append("<h2>").Append(Escape(PlaygroundReportCopy.ResultHeading)).Append("</h2>").Append(Newline);
        html.Append("<p><a href=\"").Append(Escape(resultPage)).Append("\">")
            .Append(Escape(resultPage)).Append("</a></p>").Append(Newline);
        html.Append("<p>").Append(Escape(PlaygroundReportCopy.ExpiryNote)).Append("</p>").Append(Newline);

        html.Append("<p>").Append(Escape(PlaygroundReportCopy.Footer)).Append("</p>").Append(Newline);

        return html.ToString();
    }

    /// <summary>The four summary lines, in the order both parts render them.</summary>
    /// <remarks>
    /// One sequence feeding both renderings, so the text part and the HTML part cannot come to carry
    /// different facts or a different order. The order is the reading order of a report: how much came
    /// out, how it went, how many findings, and what the engine did with each feature it met.
    /// </remarks>
    private static IEnumerable<string> SummaryLines(ReportContext context)
    {
        yield return PlaygroundReportCopy.Pages(context.Pages);
        yield return PlaygroundReportCopy.Result(context.ResultStatus);
        yield return PlaygroundReportCopy.Warnings(context.WarningCount);
        yield return PlaygroundReportCopy.Features(context.Features);
    }

    private static string Escape(string value) => WebUtility.HtmlEncode(value);
}
