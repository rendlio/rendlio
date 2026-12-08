using System.Globalization;

namespace Rendlio.Playground.Worker.Cli;

/// <summary>
/// The argument vectors FS-16 §5 step 3 produces — and the only ones this worker ever produces.
/// </summary>
/// <remarks>
/// <para>These are rows C1, C2, C3 and C4 of the CLI conformance matrix
/// (<c>apps/cli-conformance/CONFORMANCE.md</c> §1), which is the executable definition of this seam:
/// the same vectors are spelled there in <c>Invocations.cs</c> and executed against both the stub and
/// the real CLI. <b>Byte-exact</b> is not a figure of speech — swap day is proven by replacing one
/// binary in the image and re-running that suite, so a flag added, reordered or reworded here without
/// a matching FS-16 amendment breaks the proof.</para>
/// <para>Every value is a separate element. Nothing is quoted, escaped or joined into a command line
/// — <see cref="System.Diagnostics.ProcessStartInfo.ArgumentList"/> hands the vector to the OS as-is,
/// so a path containing a space or a quote is passed through rather than re-parsed. The double quotes
/// CONFORMANCE.md row C3 shows around <c>"thumb-{page}.png"</c> are shell quoting in a document meant
/// to be readable, not part of the value.</para>
/// <para><b>Every vector opens with the FS-10 §1 product segment</b> (<see cref="ProductSegment"/>).
/// FS-16 §5's own text (ops repository) still quotes the pre-A2 bare verb, and CONFORMANCE.md's
/// header settles which one governs: "where this file and an FS disagree, the FS governs — FS-10 for
/// the CLI contract". The amendment that catches FS-16's text up is the ops repository's to make
/// (RE-642); until it lands this is the one place in the worker where the two texts differ, and it
/// differs on purpose.</para>
/// </remarks>
internal static class CliInvocation
{
    /// <summary>The <c>--png-pattern</c> token the CLI substitutes the page number for (FS-10 §2).</summary>
    private const string PageToken = "{page}";

    /// <summary>FS-10 §2's <c>--pages</c> default, and the one selection that can never overrun.</summary>
    internal const string AllPages = "all";

    /// <summary>
    /// The product segment FS-10 §1 requires in the documented grammar:
    /// <c>rendlio sheets &lt;command&gt;</c>.
    /// </summary>
    /// <remarks>
    /// argv[0] is the binary — <see cref="WorkerSettings.ConvertCliKey"/> /
    /// <see cref="WorkerSettings.DiagnoseCliKey"/> name it and
    /// <see cref="System.Diagnostics.ProcessStartInfo.FileName"/> carries it — so this is the first
    /// element of every vector below. It is typed the same way in the container, because the image's
    /// ENTRYPOINT is that same bare binary: one grammar everywhere.
    /// </remarks>
    internal const string ProductSegment = "sheets";

    /// <summary>The FS-16 §5 step 3 <c>--timeout</c>: the engine's own wall-clock budget.</summary>
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The FS-16 §5 step 3 <c>--max-memory</c>, in megabytes: 3072, inside the container's 4 GiB.
    /// </summary>
    internal const int MaxMemoryMegabytes = 3072;

    /// <summary>The <c>convert</c> verb (FS-10 §2).</summary>
    internal const string ConvertVerb = "convert";

    /// <summary>The <c>diagnose</c> verb (FS-10 §3).</summary>
    internal const string DiagnoseVerb = "diagnose";

    /// <summary>The document a convert job writes.</summary>
    /// <remarks>
    /// Named from the mode and never from the input blob — see
    /// <see cref="Jobs.JobMessage.InputFileName"/>. <c>--format pdfa</c> changes the container's
    /// conformance level, not its extension, so a PDF/A job writes the same <c>out.pdf</c>.
    /// </remarks>
    internal const string OutputFileName = "out.pdf";

    /// <summary>The compatibility report both verbs write.</summary>
    internal const string ReportFileName = "report.json";

    /// <summary>
    /// The directory inside the job's own working directory that FS-16 §5 step 5 writes thumbnails
    /// into: <c>/tmp/{jobId}/thumbs/</c>.
    /// </summary>
    internal const string ThumbnailDirectoryName = "thumbs";

    /// <summary>
    /// The FS-16 §5 step 5 <c>--png-pattern</c>: <c>thumb-{page}.png</c>.
    /// </summary>
    /// <remarks>
    /// <c>{page}</c> is the CLI's own token (FS-10 §2), left for the CLI to substitute — so this
    /// string is passed through verbatim and is not a format placeholder of ours.
    /// <see cref="ThumbnailName"/> and <see cref="ThumbnailPage"/> are the two directions of that
    /// substitution as the worker needs them, derived from this one constant so a retuned pattern
    /// cannot leave the reader behind.
    /// </remarks>
    internal const string ThumbnailPattern = "thumb-" + PageToken + ".png";

    /// <summary>
    /// Row C1/C2 — every convert job:
    /// <c>sheets convert {in} -o {out} --deterministic --timeout 60 --max-memory 3072 --report
    /// {report}</c>, plus <c>--format pdfa</c> when the job asked for it.
    /// </summary>
    /// <param name="input">The downloaded workbook.</param>
    /// <param name="output">Where the document goes.</param>
    /// <param name="report">Where the compatibility report goes.</param>
    /// <param name="pdfa">
    /// Whether <c>options.pdfa</c> was set. FS-16 §5 step 3 and CONFORMANCE.md row C2 are explicit
    /// that this is <c>--format pdfa</c> appended to C1 — <b>there is no <c>--pdfa</c> flag.</b>
    /// </param>
    /// <param name="timeout">
    /// The <c>--timeout</c> value. <see cref="DefaultTimeout"/> in every deployed path; CONFORMANCE.md
    /// row T9 is the same vector with a shorter one, which is how the FS-16 §5 step 4 <c>W8109</c>
    /// discriminator is exercised without a minute-long test (see <see cref="WorkerSettings.CliTimeout"/>).
    /// </param>
    /// <returns>The argument vector.</returns>
    /// <exception cref="ArgumentNullException">Any path is <see langword="null"/>.</exception>
    internal static string[] Convert(string input, string output, string report, bool pdfa, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(report);

        string[] c1 =
        [
            ProductSegment, ConvertVerb, input, "-o", output,
            "--deterministic",
            "--timeout", Seconds(timeout),
            "--max-memory", MaxMemoryMegabytes.ToString(CultureInfo.InvariantCulture),
            "--report", report,
        ];

        return pdfa ? [.. c1, "--format", "pdfa"] : c1;
    }

    /// <summary>
    /// Row C4 — diagnose jobs: <c>sheets diagnose {in} --report {report}</c>.
    /// </summary>
    /// <remarks>
    /// No <c>-o</c>, and that is a contract rather than an omission: FS-10 §3 says diagnose never
    /// writes a document, and the stub refuses the flag with exit 3 (CONFORMANCE.md row T13). No
    /// <c>--timeout</c> or <c>--max-memory</c> either — FS-16 §5 quotes this line in full, and the
    /// worker's own hard kill is still the backstop.
    /// </remarks>
    /// <param name="input">The downloaded workbook.</param>
    /// <param name="report">Where the compatibility report goes.</param>
    /// <returns>The argument vector.</returns>
    /// <exception cref="ArgumentNullException">Either path is <see langword="null"/>.</exception>
    internal static string[] Diagnose(string input, string report)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(report);

        return [ProductSegment, DiagnoseVerb, input, "--report", report];
    }

    /// <summary>
    /// Row C3 — thumbnails after a successful convert (FS-16 §5 step 5):
    /// <c>sheets convert {in} -o {thumbs}/ --format png --dpi 96 --pages 1-N --png-pattern
    /// thumb-{page}.png</c>, N = min(3, the C1 report's <c>pages.count</c>). FS-16 quotes the
    /// selection as a literal <c>1-3</c>; FS-10 OPEN-10 refuses that past the end of the document,
    /// so it is <see cref="ThumbnailSelection"/>'s to compute (CONFORMANCE.md row C3, RE-1037).
    /// </summary>
    /// <remarks>
    /// <para>A second <c>convert</c> invocation and not a flag on the first: <c>--format</c> takes one
    /// value, so one run produces either the document or the images. That is why step 5 is a separate
    /// child process, and why it runs only after step 4 has already decided the job is <c>done</c>.</para>
    /// <para>No <c>--report</c>, no <c>--deterministic</c>, no <c>--timeout</c> and no
    /// <c>--max-memory</c>: FS-16 §5 step 5 quotes this line in full and none of them is in it. The
    /// report was written by the C1/C2 run and a second one would overwrite it with a document-less
    /// version of itself.</para>
    /// <para><b>The directory is passed exactly as given — no trailing separator is added.</b> Row C3
    /// writes it <c>{thumbs}/</c> and it is tempting to read the slash as part of the value, but it is
    /// part of the <em>placeholder</em>: the conformance suite's own substitution table pairs the token
    /// <c>{thumbs}/</c> with a path that has no trailing separator, and that suite is the executable
    /// definition of this row. Appending one would make the worker's command line differ from the one
    /// swap day is proven against, by a character no test on either side would see.</para>
    /// </remarks>
    /// <param name="input">The downloaded workbook — the same file the C1/C2 run converted.</param>
    /// <param name="thumbnailDirectory">Where the images go: <c>{workRoot}/{jobId}/thumbs</c>.</param>
    /// <param name="dpi">
    /// The <c>--dpi</c> value, from <see cref="WorkerSettings.ThumbnailDpi"/>. 96 in the FS-16 line;
    /// configurable because FS-16 OPEN-2 may retune it.
    /// </param>
    /// <param name="pages">
    /// The <c>--pages</c> selection, from <see cref="ThumbnailSelection"/> — which is
    /// <see cref="WorkerSettings.ThumbnailPages"/> clamped to the document. <c>1-3</c> is the FS-16
    /// line and the setting's default; same OPEN-2 reason.
    /// </param>
    /// <returns>The argument vector.</returns>
    /// <exception cref="ArgumentNullException">Any path or <paramref name="pages"/> is <see langword="null"/>.</exception>
    internal static string[] Thumbnails(string input, string thumbnailDirectory, int dpi, string pages)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(thumbnailDirectory);
        ArgumentNullException.ThrowIfNull(pages);

        return
        [
            ProductSegment, ConvertVerb, input, "-o", thumbnailDirectory,
            "--format", "png",
            "--dpi", dpi.ToString(CultureInfo.InvariantCulture),
            "--pages", pages,
            "--png-pattern", ThumbnailPattern,
        ];
    }

    /// <summary>
    /// The <c>--pages</c> value row C3 is invoked with for a document of
    /// <paramref name="pageCount"/> pages: <paramref name="configured"/>, narrowed to the pages the
    /// document actually has.
    /// </summary>
    /// <remarks>
    /// <para><b>FS-10 OPEN-10 is why this exists.</b> FS-16 §5 step 5's own "(N ≤ 3)" reads a
    /// <c>--pages</c> selection as an intersection — three pages if there are three, fewer if there
    /// are not — and OPEN-10 shipped the other reading: a selection naming a page the document has
    /// not got is <b>refused, exit 3, no document written</b>. So the FS-16 line sent verbatim
    /// produces no thumbnail whatsoever for any document under three pages, which is most of them,
    /// and the job's <c>done</c> document would carry <c>"thumbnails": 0</c> for the commonest case
    /// there is. Measured on the real binary, on a two-page workbook: <c>--pages '1-3' selects page
    /// 3, and this workbook paginates to 2 pages</c>, exit 3, zero images.</para>
    /// <para>The count is the C1/C2 run's own <c>pages.count</c>
    /// (<see cref="Outputs.JobArtefacts.Pages"/>), which step 5 already has because FS-16 §5 runs it
    /// after step 3. CONFORMANCE.md §1 states the same rule for row C3, and the conformance suite
    /// and the sample-gallery generator spell the same arithmetic.</para>
    /// <para><b>Two values are returned unchanged.</b> <see cref="AllPages"/>, because "every page"
    /// names no page the document has not got whatever the count; and any selection at all when
    /// <paramref name="pageCount"/> is below 1, because there is then no count to clamp to — a
    /// convert job that reached step 5 has a document and therefore a page, so that is a report the
    /// worker could not read rather than a document with no pages (FS-10 OPEN-19 refuses those), and
    /// guessing a narrower selection from a number that is missing would be inventing one.</para>
    /// </remarks>
    /// <param name="configured">
    /// <see cref="WorkerSettings.ThumbnailPages"/> — <c>all</c>, or a leading contiguous range from
    /// page 1, which is what that setting's reader admits.
    /// </param>
    /// <param name="pageCount">The document's page count, from the report the convert run wrote.</param>
    /// <returns>The <c>--pages</c> value to invoke row C3 with.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configured"/> is <see langword="null"/>.</exception>
    internal static string ThumbnailSelection(string configured, int pageCount)
    {
        ArgumentNullException.ThrowIfNull(configured);

        if (pageCount < 1 || string.Equals(configured, AllPages, StringComparison.Ordinal))
        {
            return configured;
        }

        return HighestPage(configured) <= pageCount
            ? configured
            : string.Create(CultureInfo.InvariantCulture, $"1-{pageCount}");
    }

    /// <summary>The largest page number a configured selection names.</summary>
    /// <remarks>
    /// <see cref="WorkerSettings.ThumbnailPages"/> has already been refused unless it is a leading
    /// contiguous range from 1, so the largest page is the last token's upper bound and no set has
    /// to be built. A value this cannot read comes back as 0, which leaves
    /// <see cref="ThumbnailSelection"/> passing the setting through untouched — the pre-clamp
    /// behaviour, and the safe direction for a value that reached here without being validated.
    /// </remarks>
    /// <param name="selection">The configured selection.</param>
    /// <returns>Its largest page, or 0.</returns>
    private static int HighestPage(string selection)
    {
        ReadOnlySpan<char> last = selection.AsSpan(selection.LastIndexOf(',') + 1);
        ReadOnlySpan<char> bound = last[(last.LastIndexOf('-') + 1)..];

        return int.TryParse(bound, NumberStyles.None, CultureInfo.InvariantCulture, out int page)
            ? page
            : 0;
    }

    /// <summary>The file name <see cref="ThumbnailPattern"/> produces for one page.</summary>
    /// <param name="page">The 1-based page number.</param>
    /// <returns>E.g. <c>thumb-1.png</c>.</returns>
    internal static string ThumbnailName(int page) =>
        ThumbnailPattern.Replace(
            PageToken,
            page.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);

    /// <summary>
    /// The inverse of <see cref="ThumbnailName"/>: the page a produced file is a thumbnail of.
    /// </summary>
    /// <remarks>
    /// How the worker learns how many thumbnails the CLI actually wrote (the FS-16 §5 step 6
    /// <c>thumbnails</c> field) without assuming an upper bound on <c>--pages</c>. Anything that is
    /// not <see cref="ThumbnailPattern"/> with a positive whole number in the token's place is not a
    /// thumbnail — the directory is the worker's own and holds nothing else, but a reader that
    /// accepted <c>thumb-.png</c> or <c>thumb--1.png</c> would report a count no page has.
    /// </remarks>
    /// <param name="fileName">A file name, without its directory.</param>
    /// <returns>The page number, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fileName"/> is <see langword="null"/>.</exception>
    internal static int? ThumbnailPage(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        int token = ThumbnailPattern.IndexOf(PageToken, StringComparison.Ordinal);
        string prefix = ThumbnailPattern[..token];
        string suffix = ThumbnailPattern[(token + PageToken.Length)..];

        if (fileName.Length <= prefix.Length + suffix.Length
            || !fileName.StartsWith(prefix, StringComparison.Ordinal)
            || !fileName.EndsWith(suffix, StringComparison.Ordinal))
        {
            return null;
        }

        ReadOnlySpan<char> digits = fileName.AsSpan(
            prefix.Length,
            fileName.Length - prefix.Length - suffix.Length);

        // NumberStyles.None: no sign, no separator, no whitespace — so `thumb-+1.png` is not page 1.
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int page)
            && page >= 1
            ? page
            : null;
    }

    private static string Seconds(TimeSpan value) =>
        ((int)value.TotalSeconds).ToString(CultureInfo.InvariantCulture);
}
