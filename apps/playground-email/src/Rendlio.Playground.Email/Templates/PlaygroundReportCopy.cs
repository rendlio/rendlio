using System.Globalization;
using System.Text;

namespace Rendlio.Playground.Email.Templates;

/// <summary>
/// Every word the <c>playground-report</c> email says, and the link it carries. One file, so the
/// wording is a text change.
/// </summary>
/// <remarks>
/// <para><b>Why the copy is a resource and not inline in the renderer.</b> <b>FS-16 OPEN-6</b> —
/// "Email links vs 1 h SAS expiry (links in email are likely dead on open): with marketing, decide
/// wording + whether the email offers a 're-run conversion' CTA instead of direct file links" — is
/// open, and the plan's own instruction is "dead-link wording: decide with marketing before copy
/// freeze". So the decision that is still to be made is a wording decision, and this file is where it
/// lands: nothing below is referenced by anything except <see cref="PlaygroundReportTemplate"/>, and
/// changing a sentence here changes both the text and the HTML rendering at once.</para>
/// <para><b>The OPEN-6 fallback implemented here.</b> The email links the result PAGE
/// (<c>rendlio.com/playground/r/{jobId}</c>, FS-16 §7) and never a SAS file URL, and it states the
/// one-hour expiry with what to do after it: run the conversion again. A direct file link would be
/// dead on open for most recipients — FS-16 §6 wipes job blobs within the hour — and a dead link that
/// looks like a download is worse than a live page that explains itself.</para>
/// <para><b>No marketing content, and no slot for any.</b> FS-16 §7: "No marketing-list subscription
/// unless <c>marketingOptIn == true</c>". That flag is not on the <c>emails</c> message at all, so
/// this job never learns whether anyone consented — and the copy below carries nothing a marketing
/// line could be substituted into.</para>
/// <para><b>Nothing content-derived.</b> Every hole below takes a count or a value from the closed
/// <c>result.status</c> enum. There is no hole for a filename, a sheet name, a warning message or a
/// cell — so the template cannot leak one even if a future context carried it.</para>
/// <para>Deliberately plain ASCII punctuation. A plain-text part is read by whatever the recipient
/// uses, and a hyphen renders identically everywhere an em dash does not.</para>
/// </remarks>
internal static class PlaygroundReportCopy
{
    /// <summary>The site origin every user-facing link is rooted at.</summary>
    /// <remarks>
    /// A constant, not a setting: the public URL space is frozen family-wide (FAMILY-CONTRACTS,
    /// FS-17 §9.1) and FS-16 §7 writes the result-page route out literally.
    /// </remarks>
    internal const string Origin = "https://rendlio.com";

    /// <summary>The fixed subject line. One template, one subject.</summary>
    /// <remarks>
    /// It does not vary with the outcome. A subject that said "with warnings" would put a judgement
    /// about someone's workbook in a mailbox list view, and would make the one template three in
    /// everything but name.
    /// </remarks>
    internal const string Subject = "Your Rendlio playground conversion is ready";

    /// <summary>The opening line.</summary>
    internal const string Opening = "Your playground conversion has finished. Here is what came out of it.";

    /// <summary>The summary section heading.</summary>
    internal const string SummaryHeading = "What we rendered";

    /// <summary>The result-page section heading.</summary>
    internal const string ResultHeading = "Your result page";

    /// <summary>The expiry note FS-16 §7 requires the links to carry, and what to do after it.</summary>
    /// <remarks>
    /// The OPEN-6 fallback in one sentence. It says "one hour after the conversion" rather than "one
    /// hour from now": the message may have waited on a queue, so the recipient's clock is not the one
    /// that matters, and FS-16 §6 wipes the blobs on the conversion's own timestamp.
    /// </remarks>
    internal const string ExpiryNote =
        "The files expire one hour after the conversion, so open the page soon. After that the page "
        + "is still there but the downloads are gone - run the conversion again from the playground "
        + "and you will get a fresh set.";

    /// <summary>
    /// The footer: why this arrived, and the statement that nothing was subscribed.
    /// </summary>
    /// <remarks>
    /// The second sentence is a fact about this job rather than a promise about the product: FS-16 §7
    /// confines this service to one transactional message, and <c>marketingOptIn</c> does not cross
    /// the queue, so there is no code path here that could have added anyone to anything.
    /// </remarks>
    internal const string Footer =
        "You are getting this because you asked us to email you when this conversion finished. It is "
        + "a one-off message about that conversion, and you have not been added to any mailing list.";

    /// <summary>Said when the run produced no readable compatibility report.</summary>
    internal const string ResultUnknown = "no compatibility report was produced";

    private const string PagesLineFormat = "Pages: {0}";

    private const string ResultLineFormat = "Result: {0}";

    private const string WarningsLineFormat = "Compatibility warnings: {0}";

    private const string FeaturesLineFormat =
        "Features: {0} rendered, {1} approximated, {2} unsupported, {3} skipped";

    private const string ResultPageFormat = Origin + "/playground/r/{0}";

    private static readonly CompositeFormat PagesLine = CompositeFormat.Parse(PagesLineFormat);

    private static readonly CompositeFormat ResultLine = CompositeFormat.Parse(ResultLineFormat);

    private static readonly CompositeFormat WarningsLine = CompositeFormat.Parse(WarningsLineFormat);

    private static readonly CompositeFormat FeaturesLine = CompositeFormat.Parse(FeaturesLineFormat);

    private static readonly CompositeFormat ResultPage = CompositeFormat.Parse(ResultPageFormat);

    /// <summary>
    /// The phrase for each of the compat-report schema's six <c>result.status</c> values.
    /// </summary>
    /// <remarks>
    /// <para>All six, though the producer only ever sends the first three: it enqueues on <c>done</c>
    /// alone (exit 0, 1 or 2), so <c>invalid-input</c>, <c>resource-limit</c> and <c>error</c> should
    /// never arrive. They are phrased anyway because the alternative to a phrase is a refusal, and
    /// refusing a message the producer could send after an FS-10 change would lose a notification for
    /// a reason nobody would look for.</para>
    /// <para>Each phrase completes "Result: ..." and says what happened without judging the workbook.
    /// FS-09's own vocabulary is <em>approximated</em> and <em>unsupported</em>, and these keep it.</para>
    /// </remarks>
    internal static readonly IReadOnlyDictionary<string, string> ResultPhrases =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["success"] = "rendered with no compatibility findings",
            ["warnings"] = "rendered, with compatibility warnings",
            ["unsupported-content"] = "rendered, with content we could not render faithfully",
            ["invalid-input"] = "the workbook could not be read",
            ["resource-limit"] = "the conversion ran out of its resource budget",
            ["error"] = "the conversion failed",
        };

    /// <summary>The FS-16 §7 result-page URL for a job.</summary>
    /// <param name="jobId">
    /// The job id, already validated as a GUID by <see cref="Jobs.EmailJobMessageParser"/>. That
    /// validation is what makes this concatenation safe: 36 characters from <c>[0-9a-f-]</c> need no
    /// escaping in a path segment, in an HTML attribute or in a plain-text line.
    /// </param>
    /// <returns><c>https://rendlio.com/playground/r/{jobId}</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="jobId"/> is blank.</exception>
    internal static string ResultPageUrl(string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        return string.Format(CultureInfo.InvariantCulture, ResultPage, jobId);
    }

    /// <summary>The "Pages: N" line.</summary>
    /// <param name="pages">The page count.</param>
    /// <returns>The line.</returns>
    internal static string Pages(int pages) =>
        string.Format(CultureInfo.InvariantCulture, PagesLine, pages);

    /// <summary>The "Result: ..." line.</summary>
    /// <param name="resultStatus">The report's <c>result.status</c>, or <see langword="null"/>.</param>
    /// <returns>The line.</returns>
    internal static string Result(string? resultStatus) =>
        string.Format(
            CultureInfo.InvariantCulture,
            ResultLine,
            resultStatus is not null && ResultPhrases.TryGetValue(resultStatus, out string? phrase)
                ? phrase
                : ResultUnknown);

    /// <summary>The "Compatibility warnings: N" line.</summary>
    /// <param name="warningCount">How many warnings the report carried.</param>
    /// <returns>The line.</returns>
    internal static string Warnings(int warningCount) =>
        string.Format(CultureInfo.InvariantCulture, WarningsLine, warningCount);

    /// <summary>The four-count features line.</summary>
    /// <param name="features">The feature-status counts.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is <see langword="null"/>.</exception>
    internal static string Features(Jobs.FeatureSummary features)
    {
        ArgumentNullException.ThrowIfNull(features);

        return string.Format(
            CultureInfo.InvariantCulture,
            FeaturesLine,
            features.Rendered,
            features.Approximated,
            features.Unsupported,
            features.Skipped);
    }
}
