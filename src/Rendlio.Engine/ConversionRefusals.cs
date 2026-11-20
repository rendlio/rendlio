using System.Globalization;
using Rendlio.Render.Png;

namespace Rendlio.Engine;

/// <summary>
/// Base of the refusals a convert pipeline raises about the <b>run it was asked for</b>, rather
/// than about the file it was given: a page selection that names nothing, a workbook that
/// paginates to nothing, a format this build's pipeline does not carry, a <c>--png-pattern</c> that
/// cannot name this document's pages.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these are not <c>ContainerGuardException</c>s.</b> That hierarchy is FS-12 §5's two
/// defined refusals — a quantitative breach and structural hostility — and both carry a
/// <c>GuardFault</c>, which needs a W-code. None of the refusals below has one, and none may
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
/// then the exception — not the report — is the verdict for every case below.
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
/// <c>WorkbookConversion</c> carries all three of FS-10 §2's <c>--format</c> values end to end —
/// <c>pdf</c> and <c>pdfa</c> through FS-07 §7's two profiles, <c>png</c> through FS-07 §10's
/// rasteriser. The refusal is here rather than at the CLI because the pipeline is also FS-14's
/// library path: a caller that hands a <see cref="ConvertOptions"/> naming a format this build
/// cannot emit has to be told so, and the alternative — writing one format's bytes under another
/// format's name — is exactly the silent approximation FS-00 §3 R2 exists to prevent.
/// </para>
/// <para>
/// <b>It outlives all three children.</b> The type is the pipeline's answer for any
/// <see cref="OutputFormat"/> that reaches no front, which is what <c>WorkbookConversion.Profile</c>'s
/// discard arm raises it from: a value added to the enum and to no map would otherwise be emitted
/// as PDF 1.7 under its own name.
/// </para>
/// <para>
/// <b>Which is why it can name a format FS-10 §2 has no token for.</b> The one case that reaches
/// the discard arm is a value no <c>--format</c> row publishes, so a message built through
/// <c>OutputFormatNames.ToToken</c> threw <see cref="ArgumentOutOfRangeException"/> out of this
/// constructor and the guard could not describe the only thing it guards. It describes it through
/// <see cref="OutputFormatNames.TryToToken"/> instead, and falls back to the enum's own spelling —
/// a member name for a declared value that no front carries yet, the number for one that is not
/// declared at all. A caller sees which of the two it handed over, which is what makes the message
/// actionable; nothing invents a token, which would put a string FS-10 §2 never published where a
/// reader would take it for one.
/// </para>
/// <para>
/// <b>The remedy names <c>pdf</c> deliberately, and not "one of the three".</b> A build reaching
/// this refusal has a format table its caller and its enum disagree about, and listing that table
/// back would be listing the thing that is wrong. The default is the one value FS-10 §2 fixes.
/// </para>
/// </remarks>
public sealed class UnsupportedOutputFormatException : ConversionRefusedException
{
    /// <summary>Creates the refusal for a format this pipeline does not emit.</summary>
    /// <param name="format">
    /// The format that was asked for. Need not be one FS-10 §2 publishes a token for, and need not
    /// be a declared <see cref="OutputFormat"/> — see the type's remarks.
    /// </param>
    public UnsupportedOutputFormatException(OutputFormat format)
        : base(
            string.Format(
                CultureInfo.InvariantCulture,
                "--format '{0}' is not available in this build",
                Describe(format)),
            "Convert with '--format " + OutputFormat.Pdf.ToToken() + "', which is the default.")
    {
        Format = format;
    }

    /// <summary>The format that was asked for.</summary>
    public OutputFormat Format { get; }

    /// <summary>How the message names a format that may have no FS-10 §2 token.</summary>
    /// <param name="format">The format that was asked for.</param>
    /// <returns>Its <c>--format</c> token, or the enum's own spelling of it.</returns>
    /// <remarks>
    /// <see cref="Enum.ToString()"/> is the fallback rather than a cast to <see langword="int"/>,
    /// because the two cases it separates are the two a caller has to tell apart: a declared value
    /// renders as its member name and is a front this build has not grown, and an undeclared one
    /// renders as its number and is a value that was never an <see cref="OutputFormat"/> at all.
    /// It takes no culture and needs none — the overload that accepts one is obsolete precisely
    /// because an enum's rendering is a member name or a decimal integer whatever the ambient
    /// culture says, which is the FS-00 §3 R4 property every other sentence here formats for.
    /// </remarks>
    private static string Describe(OutputFormat format) =>
        format.TryToToken(out string? token) ? token : format.ToString();
}

/// <summary>
/// FS-10 §2's <c>--png-pattern</c> cannot be expanded into one name per printed page — FS-07 §10.4's
/// stated refusal for a pattern lacking <c>{page}</c>, and <b>FS-07 OPEN-9</b>'s documented fallback
/// for a <c>{</c> that opens none of the three tokens.
/// </summary>
/// <remarks>
/// <para>
/// The verdict is <see cref="PngNamePattern"/>'s and the sentence is its message; what this type
/// adds is the flag and the value it was given, which that front deliberately leaves out — its
/// errors are written as clauses so a caller can prefix them, and until <c>convert</c> is cut over
/// there is no <c>ConvertOptionsReader</c> in the path to do it. So the prefixing happens here, once,
/// and the CLI maps the whole sentence to FS-10 §4's exit 3.
/// </para>
/// <para>
/// <b>No file is written.</b> The pattern is expanded before the first page is rasterised, so the
/// refusal is raised before anything reaches
/// <see cref="PartialOutputScope.Write(string, System.Action{System.IO.Stream})"/> and FS-12 §10.3's
/// disposal has nothing to delete. That is the same property the two refusals above have and for
/// the same reason: it follows from where the throw sits.
/// </para>
/// </remarks>
public sealed class PngNamePatternRefusedException : ConversionRefusedException
{
    /// <summary>Creates the refusal for a pattern that names this document's pages wrongly.</summary>
    /// <param name="pattern">The <c>--png-pattern</c> value as it was given.</param>
    /// <param name="error">What FS-07 §10.4 refused it for.</param>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    public PngNamePatternRefusedException(string pattern, PngNamePatternError error)
        : base(
            Describe(
                pattern ?? throw new ArgumentNullException(nameof(pattern)),
                error ?? throw new ArgumentNullException(nameof(error))),
            RemedyFor(error))
    {
        Pattern = pattern;
        Code = error.Code;
    }

    /// <summary>The <c>--png-pattern</c> value as it was given.</summary>
    public string Pattern { get; }

    /// <summary>Which of FS-07 §10.4's two rules refused it.</summary>
    public PngNamePatternErrorCode Code { get; }

    private static string Describe(string pattern, PngNamePatternError error) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "--png-pattern '{0}': {1}",
            pattern,
            error.Message);

    private static string RemedyFor(PngNamePatternError error) => error.Code switch
    {
        PngNamePatternErrorCode.MissingPageToken =>
            $"Write {PngNamePattern.PageToken} into --png-pattern, as the default "
            + $"{PngNamePattern.DefaultPattern} does.",
        PngNamePatternErrorCode.UnknownToken =>
            $"Use only {PngNamePattern.StemToken}, {PngNamePattern.PageToken} and "
            + $"{PngNamePattern.PagesToken} in --png-pattern.",

        // Not a `default` arm that guesses. A code this switch has not met is a rule FS-07 §10.4
        // grew after this was written, and the honest remedy for one is the section itself rather
        // than whichever sentence happened to be nearest.
        _ => "Write a --png-pattern FS-07 §10.4 admits.",
    };
}

/// <summary>
/// The <c>--png-pattern</c> uses <c>{stem}</c> and this run's input has no file name to take one
/// from — <b>FS-10 OPEN-22</b>'s documented fallback in force.
/// </summary>
/// <remarks>
/// <para>
/// FS-07 §10.4 defines <c>{stem}</c> as "input filename stem" and FS-10 §2's <c>-</c> input has no
/// file name at all: FS-09 §2 reports none for a piped run, which is the same absence FS-07 §9 rule
/// 3 answers for the PDF Title. Neither section says what the token expands to when there is
/// nothing to expand it from, so nothing here invents one — the two readings that could ship
/// silently are an empty segment, which turns <c>{stem}-{page}.png</c> into <c>-1.png</c>, and a
/// coined word like <c>stdin</c>, which puts a name into the file system that the user never typed.
/// </para>
/// <para>
/// <b>Refused instead, exit 3, no file written</b>, and OPEN-22 records why that is the branch that
/// ships: it is the one that invents no name, and admitting a rule later widens the surface rather
/// than breaking a promise (FS-10 §9). <c>{page}</c> and <c>{pages}</c> are untouched — a piped run
/// naming its pages <c>page-{page}.png</c> converts like any other.
/// </para>
/// </remarks>
public sealed class PngStemUnavailableException : ConversionRefusedException
{
    /// <summary>Creates the refusal for a <c>{stem}</c> pattern over an input with no file name.</summary>
    /// <param name="pattern">The <c>--png-pattern</c> value as it was given.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is <see langword="null"/>.</exception>
    public PngStemUnavailableException(string pattern)
        : base(
            Describe(pattern ?? throw new ArgumentNullException(nameof(pattern))),
            $"Name the pages with a pattern that has no {PngNamePattern.StemToken}, such as "
            + $"'page-{PngNamePattern.PageToken}.png'.")
    {
        Pattern = pattern;
    }

    /// <summary>The <c>--png-pattern</c> value as it was given.</summary>
    public string Pattern { get; }

    private static string Describe(string pattern) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "--png-pattern '{0}' expands {1} to the input file name's stem, and this run's input "
            + "was read from a stream, which has no file name",
            pattern,
            PngNamePattern.StemToken);
}
