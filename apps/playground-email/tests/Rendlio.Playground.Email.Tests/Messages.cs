using System.Globalization;
using System.Text;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The FS-16 §7 <c>emails</c> message bodies this suite reads.
/// </summary>
/// <remarks>
/// <para><see cref="ProducerExample"/> is copied character for character out of
/// <c>apps/converter-worker/README.md</c> §"The <c>emails</c> message — the contract B2-13 consumes",
/// which is the producer's own written-down output. It is here rather than hand-written because the
/// work item's instruction is to consume that shape and not to redefine it: a suite whose fixture was
/// invented would pass against a consumer that had drifted from the producer, and this file is the one
/// place the drift would show.</para>
/// <para><see cref="Body"/> composes variations in the same key order the producer writes them
/// (<c>Outputs.EmailMessage.Compose</c>), so a row that varies one field is varying it inside the real
/// document shape rather than inside a differently-shaped one.</para>
/// </remarks>
internal static class Messages
{
    /// <summary>A job id in the canonical hyphenated form the producer emits.</summary>
    internal const string JobId = "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f";

    /// <summary>A second job id, for the rows about two different jobs.</summary>
    internal const string OtherJobId = "1b2c3d4e-5f60-4a7b-8c9d-0e1f2a3b4c5d";

    /// <summary>
    /// A recipient on <c>.example</c>, which RFC 2606 reserves — so nothing in this suite could
    /// deliver anywhere even if it reached a real transport.
    /// </summary>
    internal const string Recipient = "a@b.example";

    /// <summary>
    /// The example message <c>apps/converter-worker/README.md</c> publishes, verbatim.
    /// </summary>
    internal const string ProducerExample = """
        {
          "jobId": "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f",
          "email": "a@b.example",
          "template": "playground-report",
          "context": {
            "pages": 12,
            "resultStatus": "unsupported-content",
            "warningCount": 3,
            "featureSummary": { "rendered": 41, "approximated": 2, "unsupported": 1, "skipped": 0 }
          }
        }
        """;

    /// <summary>Composes a message body, in the producer's own key order.</summary>
    /// <param name="jobId">The job id, or <see langword="null"/> to omit the property.</param>
    /// <param name="email">The recipient, or <see langword="null"/> to omit the property.</param>
    /// <param name="template">The template id, or <see langword="null"/> to omit the property.</param>
    /// <param name="pages">The page count, as raw JSON, or <see langword="null"/> to omit.</param>
    /// <param name="resultStatus">
    /// The result status, as raw JSON including its quotes (so a row can pass <c>null</c> as the JSON
    /// literal), or <see langword="null"/> to omit the property.
    /// </param>
    /// <param name="warningCount">The warning count, as raw JSON, or <see langword="null"/> to omit.</param>
    /// <param name="featureSummary">
    /// The whole <c>featureSummary</c> object, as raw JSON, or <see langword="null"/> to omit it.
    /// </param>
    /// <param name="extra">Raw JSON appended as a further top-level property, for the strictness rows.</param>
    /// <returns>The JSON body.</returns>
    internal static string Body(
        string? jobId = JobId,
        string? email = Recipient,
        string? template = "playground-report",
        string? pages = "12",
        string? resultStatus = "\"warnings\"",
        string? warningCount = "3",
        string? featureSummary = """{ "rendered": 41, "approximated": 2, "unsupported": 1, "skipped": 0 }""",
        string? extra = null)
    {
        List<string> outer = [];
        if (jobId is not null)
        {
            outer.Add(Quoted("jobId", jobId));
        }

        if (email is not null)
        {
            outer.Add(Quoted("email", email));
        }

        if (template is not null)
        {
            outer.Add(Quoted("template", template));
        }

        List<string> context = [];
        if (pages is not null)
        {
            context.Add(Raw("pages", pages));
        }

        if (resultStatus is not null)
        {
            context.Add(Raw("resultStatus", resultStatus));
        }

        if (warningCount is not null)
        {
            context.Add(Raw("warningCount", warningCount));
        }

        if (featureSummary is not null)
        {
            context.Add(Raw("featureSummary", featureSummary));
        }

        outer.Add(Raw("context", "{" + string.Join(',', context) + "}"));

        if (extra is not null)
        {
            outer.Add(extra);
        }

        return "{" + string.Join(',', outer) + "}";
    }

    /// <summary>The <c>featureSummary</c> object for four counts.</summary>
    /// <param name="rendered">Rendered entries.</param>
    /// <param name="approximated">Approximated entries.</param>
    /// <param name="unsupported">Unsupported entries.</param>
    /// <param name="skipped">Skipped entries.</param>
    /// <returns>The raw JSON object.</returns>
    internal static string Features(int rendered, int approximated, int unsupported, int skipped) =>
        new StringBuilder("{")
            .Append(Raw("rendered", rendered.ToString(CultureInfo.InvariantCulture))).Append(',')
            .Append(Raw("approximated", approximated.ToString(CultureInfo.InvariantCulture))).Append(',')
            .Append(Raw("unsupported", unsupported.ToString(CultureInfo.InvariantCulture))).Append(',')
            .Append(Raw("skipped", skipped.ToString(CultureInfo.InvariantCulture))).Append('}')
            .ToString();

    private static string Quoted(string name, string value) => $"\"{name}\":\"{value}\"";

    private static string Raw(string name, string json) => $"\"{name}\":{json}";
}
