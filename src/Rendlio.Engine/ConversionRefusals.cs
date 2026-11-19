using System.Globalization;

namespace Rendlio.Engine;

/// <summary>
/// Base of the refusals a convert pipeline raises about the <b>run it was asked for</b>, rather
/// than about the file it was given: a page selection that names nothing, a workbook that
/// paginates to nothing, a format this build's pipeline does not carry.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these are not <c>ContainerGuardException</c>s.</b> That hierarchy is FS-12 §5's two
/// defined refusals — a quantitative breach and structural hostility — and both carry a
/// <c>GuardFault</c>, which needs a W-code. None of the three refusals below has one, and none may
/// invent one: FS-00 §15 rule 2 makes a new warning code an FS change. So they travel as their own
/// type, carry a finished sentence, and reach the user the way FS-10 §2's <c>--sheets</c> unknown
/// name already does — <b>exit 3, invalid usage, no document written</b>, with the message naming
/// exactly what and the remedy (FS-10 §4's exit-3 row).
/// </para>
/// <para>
/// <b>Where the exit code is applied, and what happens until then.</b> The CLI maps these, in the
/// change that cuts <c>convert</c> over to this pipeline; nothing in <c>src/Rendlio.Cli</c> builds a
/// convert pipeline yet, so no invocation can reach one today. A library caller
/// (<see cref="ConversionEngine.Convert"/>) sees the instance on
/// <see cref="ConversionOutcome.Failure"/> and its report carries FS-12 §10.3's
/// <c>internal-error</c> verdict, because <see cref="OutputProtocol"/> classifies every exception it
/// does not know that way and has no third terminal condition to reach for without a code. That gap
/// is stated rather than papered over: it closes when the CLI's own refusal branch lands, and until
/// then the exception — not the report — is the verdict for these three cases.
/// </para>
/// <para>
/// <b>No output survives one.</b> Every refusal below is raised before
/// <see cref="PartialOutputScope.Write(string, System.Action{System.IO.Stream})"/> is called, so the
/// scope has nothing to promote and FS-12 §10.3's disposal has nothing to delete. That is what makes
/// "no document written" a property of where the throw sits rather than of a cleanup step.
/// </para>
/// </remarks>
public abstract class ConversionRefusedException : Exception
{
    private protected ConversionRefusedException(string message, string remedy)
        : base(message)
    {
        Remedy = remedy;
    }

    /// <summary>
    /// The second line FS-10 §4's exit-3 row asks for: what the user can do instead, one sentence,
    /// without the program name.
    /// </summary>
    public string Remedy { get; }
}

/// <summary>
/// FS-10 §2's <c>--pages</c> named a page the document has not got — <b>FS-10 OPEN-10</b>'s
/// documented fallback in force.
/// </summary>
/// <remarks>
/// <para>
/// <b>The row lists three defensible readings and this is the one that ships:</b> refuse, exit 3,
/// naming the page and the document's page count, and write no document. It is the only one of the
/// three that invents no warning code — "render the intersection with a warning" needs an FS-09
/// entry to exist first, because a page the user asked for and did not get is a deviation and
/// FS-00 §3 R2 records those at the moment of decision, and FS-00 §15 rule 2 forbids adding the code
/// here. Rendering the intersection <em>silently</em> is the third, and it is the one this
/// deliberately does not take: a script that asked for page 9 of a three-page workbook and got three
/// pages with no diagnostic has been told nothing.
/// </para>
/// <para>
/// It also matches the precedent one row up in the same table: <c>--sheets</c>' unknown name is
/// "exit 3", with the same shape of message and no code of its own. The cost — that
/// <c>--pages 1-1000</c> is how some scripts say "everything" — is the cost OPEN-10 already names,
/// and <c>all</c> is what says everything here.
/// </para>
/// </remarks>
public sealed class PageSelectionOutOfRangeException : ConversionRefusedException
{
    /// <summary>Creates the refusal for a selection that reaches past the document.</summary>
    /// <param name="selection">The FS-10 §7.1 canonical form of the selection, as the report echoes it.</param>
    /// <param name="missingPage">The smallest page the selection names that the document has not got.</param>
    /// <param name="pageCount">How many pages the document has.</param>
    /// <exception cref="ArgumentNullException"><paramref name="selection"/> is <see langword="null"/>.</exception>
    public PageSelectionOutOfRangeException(string selection, int missingPage, int pageCount)
        : base(
            Describe(
                selection ?? throw new ArgumentNullException(nameof(selection)),
                missingPage,
                pageCount),
            "Select pages this document has, or write 'all'.")
    {
        Selection = selection;
        MissingPage = missingPage;
        PageCount = pageCount;
    }

    /// <summary>The selection, in its FS-10 §7.1 canonical form.</summary>
    public string Selection { get; }

    /// <summary>The smallest page the selection names that the document has not got.</summary>
    public int MissingPage { get; }

    /// <summary>How many pages the document has.</summary>
    public int PageCount { get; }

    private static string Describe(string selection, int missingPage, int pageCount) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "--pages '{0}' selects page {1}, and this workbook paginates to {2} page{3}",
            selection,
            missingPage,
            pageCount,
            pageCount == 1 ? string.Empty : "s");
}

/// <summary>
/// Every selected sheet ended FS-03 §4.2's way, so LAYOUT produced a document with no page at all
/// — <b>FS-10 OPEN-19</b>'s documented fallback in force.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it is a refusal and not an empty document.</b> A PDF has no zero-page form: ISO 32000-1's
/// page tree requires <c>/Count</c> ≥ 1 for a readable document, so there is nothing to write.
/// FS-10 §4's scripting contract is "exit ≤ 2 ⇒ the document exists and is complete per the report",
/// which a run that wrote no file cannot satisfy at exit 0 or 1 — so exit 3, the row whose whole
/// meaning is "no output, and the message says exactly what and the remedy".
/// </para>
/// <para>
/// <b>The report is still emitted, with everything the run did decide.</b> FS-12 §10.4 makes that
/// unconditional, so the <c>W3021</c> FS-03 §4.2 raised for each empty sheet is in it and a reader
/// can see which sheets contributed nothing. No <c>W3xxx</c> is added for the workbook-level case:
/// FS-03's table has no row for it, and inventing one is an FS change rather than an implementation
/// choice (FS-00 §15 rule 2).
/// </para>
/// </remarks>
public sealed class NoPrintableContentException : ConversionRefusedException
{
    /// <summary>Creates the refusal for a workbook whose selection paginates to nothing.</summary>
    public NoPrintableContentException()
        : base(
            "no sheet has printable content, so this workbook paginates to no pages and there is "
            + "no document to write",
            "Check --sheets and the workbook's print areas; the report lists W3021 for each sheet "
            + "that printed nothing.")
    {
    }
}

/// <summary>
/// The run asked for an output format this pipeline does not carry — FS-10 §2's own wording for a
/// surface a build does not have.
/// </summary>
/// <remarks>
/// <para>
/// <c>WorkbookConversion</c> carries FS-07 §7's two profiles end to end — <c>pdf</c> (PDF 1.7) and
/// <c>pdfa</c> (PDF/A-2b) — so <c>png</c> is the one <see cref="OutputFormat"/> left that raises
/// this: FS-07 §10's rasteriser is its own child and reaches no <c>PdfProfile</c> at all. The
/// refusal is here rather than at the CLI because the pipeline is also FS-14's library path: a
/// caller that hands a <see cref="ConvertOptions"/> naming a format this build cannot emit has to be
/// told so, and the alternative — emitting a PDF and calling it a PNG — is exactly the silent
/// approximation FS-00 §3 R2 exists to prevent.
/// </para>
/// <para>
/// <b>It outlives <c>png</c>'s own child.</b> The type is the pipeline's answer for any
/// <see cref="OutputFormat"/> that reaches no front, which is what <c>WorkbookConversion.Profile</c>'s
/// discard arm raises it from: a value added to the enum and to no map would otherwise be emitted
/// as PDF 1.7 under its own name.
/// </para>
/// </remarks>
public sealed class UnsupportedOutputFormatException : ConversionRefusedException
{
    /// <summary>Creates the refusal for a format this pipeline does not emit.</summary>
    /// <param name="format">The format that was asked for.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a declared value.</exception>
    public UnsupportedOutputFormatException(OutputFormat format)
        : base(
            string.Format(
                CultureInfo.InvariantCulture,
                "--format '{0}' is not available in this build",
                format.ToToken()),
            "Convert with '--format " + OutputFormat.Pdf.ToToken() + "', which is the default.")
    {
        Format = format;
    }

    /// <summary>The format that was asked for.</summary>
    public OutputFormat Format { get; }
}
