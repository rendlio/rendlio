using System.Text;
using System.Text.Json;
using Rendlio.Playground.Worker.Cli;

namespace Rendlio.Playground.Worker.Outputs;

/// <summary>
/// Writes the FS-16 §7 message that FS-16 §5 step 8 puts on the <c>emails</c> queue.
/// </summary>
/// <remarks>
/// <para><b>The wire shape, quoted from FS-16 §7:</b> "the worker enqueues on queue <c>emails</c>:
/// <c>{ jobId, email, template: "playground-report", context: { pages, resultStatus, warningCount,
/// featureSummary } }</c>".</para>
/// <code>
/// {
///   "jobId": "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f",
///   "email": "a@b.example",
///   "template": "playground-report",
///   "context": {
///     "pages": 12,
///     "resultStatus": "warnings",
///     "warningCount": 3,
///     "featureSummary": { "rendered": 41, "approximated": 2, "unsupported": 1, "skipped": 0 }
///   }
/// }
/// </code>
/// <para><b>This type is the contract B2-13 consumes</b> — FS-16 §7 names the four outer fields and the
/// four context keys but not their types or their values, so the decisions below are this work item's
/// and are stated rather than left to be inferred from a sample message:</para>
/// <list type="bullet">
/// <item><description><c>pages</c> is the number the <c>done</c> document published, so a recipient's
/// e-mail and the status endpoint (B2-09) cannot disagree.</description></item>
/// <item><description><c>resultStatus</c> is the report's own <c>result.status</c> — one of the six
/// values the compat-report v1 schema enumerates, not the worker's <c>done</c>/<c>failed</c>. Step 8
/// only fires on <c>done</c>, so a status of <c>done</c> would carry no information; what a reader wants
/// is which of <c>success</c>/<c>warnings</c>/<c>unsupported-content</c> it was. <see langword="null"/>
/// when the run produced no readable report, rather than absent: a shape that varies per message is one
/// a template cannot be written against.</description></item>
/// <item><description><c>warningCount</c> is how many entries <c>warnings[]</c> had. A count, never a
/// code and never a message — an FS-09 warning message names sheets and cells.</description></item>
/// <item><description><c>featureSummary</c> is an object keyed by the four <c>features[].status</c>
/// values the schema enumerates, in that order, each carrying <b>how many entries</b> had that status.
/// Entries and not the sum of their <c>count</c> fields: an entry is one kind of thing the engine could
/// or could not do, which is what a summary sentence is about, and 500 instances of one unsupported
/// chart type is still one thing to tell someone about. All four keys are always present, so a template
/// never has to distinguish "zero" from "missing".</description></item>
/// </list>
/// <para><b>No <c>schemaVersion</c>, deliberately.</b> The <c>conversions</c> message has one and this
/// one does not, because FS-16 §7 quotes these four fields and adding a fifth to a quoted contract is
/// inventing it rather than implementing it (apps/README.md rule 1). It is worth having — see W-OPEN-5
/// in this service's README — and it is an FS-16 amendment, not a local edit.</para>
/// <para><b>Nothing content-derived.</b> The one piece of user data here is the address, which is
/// the entire point of the message; everything else is a count, an identifier or a schema enum value.
/// No filename (the worker never receives one), no sheet names, no warning text, no blob path.</para>
/// <para><b>Delivery is at-least-once, and <c>jobId</c> is the de-duplication key.</b> The worker
/// enqueues after the terminal <c>status.json</c> and before FS-16 §5 step 9 deletes the queue
/// message, so a crash in that window redelivers the job and produces a second, byte-identical
/// message. A queue and a mail queue are two systems with no shared transaction, so no ordering closes
/// that window — which is why <c>jobId</c> is on the message rather than only in its context, and why
/// a consumer must treat two messages with the same <c>jobId</c> as one notification.</para>
/// </remarks>
internal static class EmailMessage
{
    /// <summary>The FS-16 §7 template name. The only value this worker ever sends.</summary>
    internal const string Template = "playground-report";

    /// <summary>Composes the message for a job that reached <c>done</c> and asked for an e-mail.</summary>
    /// <param name="completion">The terminal outcome.</param>
    /// <param name="email">
    /// <c>options.email</c>, already known to be present — passed in rather than re-read so the caller's
    /// gate and this writer cannot disagree about whether there is an address to send to.
    /// </param>
    /// <returns>The JSON body, as text. UTF-8, no BOM; the queue adapter owns the base64.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    internal static string Compose(JobCompletion completion, string email)
    {
        ArgumentNullException.ThrowIfNull(completion);
        ArgumentNullException.ThrowIfNull(email);

        CompatReport? report = completion.Report;

        // Reduced here rather than carried: the report keeps each entry's registry id for the FS-16 §9
        // metric, and the §7 message is counts only — so the ids stop at this line.
        FeatureCounts features =
            report is null ? FeatureCounts.None : FeatureCounts.From(report.Features);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            writer.WriteString("jobId", completion.Message.JobId);
            writer.WriteString("email", email);
            writer.WriteString("template", Template);

            writer.WriteStartObject("context");
            writer.WriteNumber("pages", completion.Outcome.Pages);

            if (report?.Status is { } status)
            {
                writer.WriteString("resultStatus", status);
            }
            else
            {
                writer.WriteNull("resultStatus");
            }

            writer.WriteNumber("warningCount", report?.WarningCodes.Count ?? 0);

            // Spelled out in the schema's own enum order rather than looped over a map: the four keys
            // are always present, so a template never distinguishes "zero" from "missing", and the
            // order is fixed so two runs of one job produce the same bytes.
            writer.WriteStartObject("featureSummary");
            writer.WriteNumber("rendered", features.Rendered);
            writer.WriteNumber("approximated", features.Approximated);
            writer.WriteNumber("unsupported", features.Unsupported);
            writer.WriteNumber("skipped", features.Skipped);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
