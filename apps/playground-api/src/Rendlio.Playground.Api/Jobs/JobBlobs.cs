using System.Globalization;

namespace Rendlio.Playground.Api.Jobs;

/// <summary>
/// Where a job's blobs live: the two FS-16 §6 containers and the names inside them.
/// </summary>
/// <remarks>
/// <para>Both containers are private — "no anonymous access; access only via per-job read-only 1h
/// SAS minted by <c>playground-api</c>" (§6). Nothing in this class opens anything; it is the
/// naming, in one place, so the endpoint that mints a grant and the adapter that reads a blob
/// cannot drift apart on a path.</para>
/// <para>Every name is composed from a <see cref="JobId"/> the caller has already been checked
/// against <see cref="JobId.IsWellFormed"/>, which is what makes concatenation safe here: the
/// grammar admits no <c>/</c>, no <c>..</c> and no percent-encoding, so a job identifier cannot
/// address a blob outside its own prefix.</para>
/// </remarks>
internal static class JobBlobs
{
    /// <summary>The private container the POST ladder writes an upload into (FS-16 §6).</summary>
    internal const string UploadsContainer = "uploads";

    /// <summary>The private container the worker writes its output into (FS-16 §6).</summary>
    internal const string ResultsContainer = "results";

    /// <summary>The uploaded workbook, <c>uploads/{jobId}/in.xlsx</c>.</summary>
    internal const string UploadBlobName = "in.xlsx";

    /// <summary>The worker's job record, <c>results/{jobId}/status.json</c>.</summary>
    internal const string StatusBlobName = "status.json";

    /// <summary>The converted PDF, <c>results/{jobId}/out.pdf</c>.</summary>
    internal const string ResultBlobName = "out.pdf";

    /// <summary>The compat report (schema v1), <c>results/{jobId}/report.json</c>.</summary>
    internal const string ReportBlobName = "report.json";

    /// <summary>The uploaded workbook's path within <see cref="UploadsContainer"/>.</summary>
    /// <param name="jobId">A well-formed job identifier.</param>
    /// <returns>The blob path.</returns>
    internal static string Upload(string jobId) => jobId + "/" + UploadBlobName;

    /// <summary>The job record's path within <see cref="ResultsContainer"/>.</summary>
    /// <param name="jobId">A well-formed job identifier.</param>
    /// <returns>The blob path.</returns>
    internal static string Status(string jobId) => jobId + "/" + StatusBlobName;

    /// <summary>The converted PDF's path within <see cref="ResultsContainer"/>.</summary>
    /// <param name="jobId">A well-formed job identifier.</param>
    /// <returns>The blob path.</returns>
    internal static string Result(string jobId) => jobId + "/" + ResultBlobName;

    /// <summary>The compat report's path within <see cref="ResultsContainer"/>.</summary>
    /// <param name="jobId">A well-formed job identifier.</param>
    /// <returns>The blob path.</returns>
    internal static string Report(string jobId) => jobId + "/" + ReportBlobName;

    /// <summary>
    /// A page thumbnail's path within <see cref="ResultsContainer"/>, <c>thumb-{page}.png</c>.
    /// </summary>
    /// <param name="jobId">A well-formed job identifier.</param>
    /// <param name="page">The 1-based page number, as FS-16 §3.2's <c>thumb-1.png</c> spells it.</param>
    /// <returns>The blob path.</returns>
    internal static string Thumbnail(string jobId, int page) =>
        jobId + "/thumb-" + page.ToString(CultureInfo.InvariantCulture) + ".png";
}
