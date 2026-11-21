using System.Globalization;

namespace Rendlio.Harness;

/// <summary>How badly an <see cref="HrnRow"/> reads on a run: FS-13's Warning-codes "Severity" column.</summary>
internal enum HrnSeverity
{
    /// <summary>Recorded, does not by itself fail the run.</summary>
    Warn,

    /// <summary>Fails the run — harness exit code 1 (FS-13 §4.2).</summary>
    Error,
}

/// <summary>
/// One row of FS-13's Warning-codes table: the code, its severity, and its message template
/// verbatim from the FS.
/// </summary>
/// <param name="Id">The <c>HRN</c> code.</param>
/// <param name="Severity">Whether an occurrence fails the run.</param>
/// <param name="Template">
/// The message template exactly as FS-13 writes it, placeholders included. Data rather than an
/// interpolation at the call site, so <c>PipelineHrnTests</c> can read the FS's own table and
/// compare the two — the table is the contract, so drift has to be a test failure rather than a
/// discrepancy nobody looks for.
/// </param>
internal sealed record HrnRow(string Id, HrnSeverity Severity, string Template)
{
    /// <summary>The placeholder names the template carries, in the order they appear.</summary>
    internal IReadOnlyList<string> Placeholders =>
        [.. Template.Split('{').Skip(1).Select(part => part.Split('}')[0])];

    /// <summary>
    /// Renders the template by replacing each placeholder with the matching argument, positionally.
    /// </summary>
    /// <param name="arguments">One value per placeholder, in template order.</param>
    /// <returns>The message body, without the code prefix.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is null.</exception>
    /// <exception cref="ArgumentException">The count does not match the template's placeholders.</exception>
    /// <remarks>
    /// One pass over the template, splitting on the same <c>{</c> that <see cref="Placeholders"/>
    /// splits on, so the two cannot disagree about what a placeholder is. Substituting by repeated
    /// <c>Replace</c> would let an earlier argument's own text be rewritten by a later pass — a
    /// document named <c>{n}.pdf</c> is all it takes.
    /// </remarks>
    internal string Format(params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        string[] parts = Template.Split('{');
        if (arguments.Length != parts.Length - 1)
        {
            throw new ArgumentException(
                $"{Id} takes {parts.Length - 1} argument(s) ({string.Join(", ", Placeholders)}) "
                    + $"but {arguments.Length} were given.",
                nameof(arguments));
        }

        var message = new System.Text.StringBuilder(parts[0]);
        for (int index = 1; index < parts.Length; index++)
        {
            message.Append(arguments[index - 1]);

            int close = parts[index].IndexOf('}', StringComparison.Ordinal);
            message.Append(close < 0 ? string.Empty : parts[index][(close + 1)..]);
        }

        return message.ToString();
    }
}

/// <summary>One occurrence of an <see cref="HrnRow"/> on a run.</summary>
/// <param name="Row">The row of FS-13's table this occurrence is.</param>
/// <param name="Message">The rendered message body.</param>
internal sealed record HrnEntry(HrnRow Row, string Message)
{
    /// <summary>The line a run writes, code first — the form every other gate in this repo uses.</summary>
    internal string Line => Row.Id + ": " + Message;

    /// <summary>Whether this occurrence fails the run (FS-13 §4.2 exit code 1).</summary>
    internal bool IsError => Row.Severity == HrnSeverity.Error;
}

/// <summary>
/// The rows of FS-13's Warning-codes table that the FS-13 §3 steps 1–3 pipeline can emit.
/// </summary>
/// <remarks>
/// <para><strong>Exactly one row, and that is the point.</strong> Steps 1–3 have one degraded path
/// FS-13 gives a code to: a rasterisation that fails (<c>HRN004</c>). Step 1's own failure is a
/// <em>finding</em> and not a diagnostic — <c>C-RENDER-FAIL</c>, RUBRIC §3.1 rule C6 — because a
/// candidate engine that cannot render is a fidelity result about the engine, not a fault in the
/// measuring apparatus. Step 3's mismatch is likewise a finding. So this type is not a copy of
/// FS-13's table; it is the pipeline's row of it.</para>
/// <para><strong>Why there are two readers of one table in this tree.</strong>
/// <c>tests/Rendlio.Harness.Cli/Hrn.cs</c> is the other, and it carries all twelve rows because the
/// <c>harness</c> binary can reach all twelve. This project cannot reference it: it deliberately
/// references no other project in the repo, which is what lets its byte factories be independent of
/// the code that reads them (see the csproj), and it is also the one project
/// <c>spec/dependency-policy.json</c> admits pdfium into. The two cannot drift, because both are
/// asserted against FS-13's own table — the arrangement <see cref="HarnessRepoPaths"/> already
/// lives by, one directory walk over there. When the pipeline is lifted into a library the
/// <c>harness score</c> verb can call, the two readers become one; that lift is the change that
/// moves this file, and until then a shared type would need a reference this project may not
/// have.</para>
/// <para><strong>A genuinely new code is an edit to FS-13's table first</strong>, never a string
/// appearing here.</para>
/// </remarks>
internal static class PipelineHrn
{
    /// <summary>pdfium returns an error (FS-13 §3 step 2).</summary>
    internal static readonly HrnRow RasterisationFailed =
        new("HRN004", HrnSeverity.Error, "Rasterisation failed for {pdf} page {n}");

    /// <summary>The rows this pipeline can emit, in code order.</summary>
    internal static readonly IReadOnlyList<HrnRow> All = [RasterisationFailed];

    /// <summary>
    /// HRN004 — pdfium could not produce one page of one document.
    /// </summary>
    /// <param name="pdf">
    /// The document, named the way the run names it: repo-relative for a committed fixture, the
    /// corpus id's file for a corpus entry. A bare <c>candidate.pdf</c> would not say whose.
    /// </param>
    /// <param name="page">
    /// The 1-based page that failed. A document pdfium cannot open at all fails on page 1 — the
    /// first unit of work the rasteriser asks for and does not get — rather than on a page number
    /// invented for the occasion; FS-13's template is page-scoped, so the honest reading is the one
    /// that fills the slot with a page that really did not come out.
    /// </param>
    /// <returns>The diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is null.</exception>
    internal static HrnEntry Rasterisation(string pdf, int page)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        return new HrnEntry(
            RasterisationFailed,
            RasterisationFailed.Format(pdf, page.ToString(CultureInfo.InvariantCulture)));
    }
}
