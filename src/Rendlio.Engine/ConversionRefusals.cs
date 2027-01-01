using System.Globalization;
using Rendlio.Render.Png;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// Base of the refusals a convert pipeline raises about the <b>run it was asked for</b>, rather
/// than about the file it was given: a <c>--sheets</c> name the workbook has not got, a page
/// selection that names nothing, a workbook that paginates to nothing, a format this build's
/// pipeline does not carry, a <c>--png-pattern</c> that cannot name this document's pages.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these are not <c>ContainerGuardException</c>s.</b> That hierarchy is FS-12 §5's two
/// defined refusals — a quantitative breach and structural hostility — and both carry a
/// <c>GuardFault</c>, which needs a W-code. None of the refusals below has one, and none may
/// invent one: FS-00 §15 rule 2 makes a new warning code an FS change. So they travel as their own
/// type, carry a finished sentence, and reach the user as <b>exit 3, invalid usage, no document
/// written</b>, with the message naming exactly what and the remedy (FS-10 §4's exit-3 row).
/// </para>
/// <para>
/// <b>Where the exit code is applied.</b> <see cref="OutputProtocol"/> classifies one of these as
/// FS-12 §10.3's <c>invalid-input</c> terminal condition — the one terminal condition it reaches
/// without a W-code, and it may, because the sentence and the remedy are on the exception rather
/// than in a report entry. So the report a refused run still gets (FS-12 §10.4) carries
/// <c>result.exitCode</c> 3, which is the code the CLI returns, and <c>ConvertCommand</c> prints
/// this exception's <c>Message</c> and its
/// <see cref="ConversionRefusedException.Remedy"/> beside it. A library caller
/// (<see cref="ConversionEngine.Convert"/>) reads the same instance off
/// <see cref="ConversionOutcome.Failure"/> and gets the same verdict out of the report.
/// </para>
/// <para>
/// <b>No output survives one.</b> Every refusal below but the last two, which are about the output
/// itself and rely on the scope's rollback, is raised before
/// <see cref="PartialOutputScope.Write(string, System.Action{System.IO.Stream})"/> is called, so the
/// scope has nothing to promote and FS-12 §10.3's disposal has nothing to delete. That is what makes
/// "no document written" a property of where the throw sits rather than of a cleanup step.
/// </para>
/// </remarks>
public abstract class ConversionRefusedException : Exception
{
    private protected ConversionRefusedException(string message, string remedy, Exception? cause = null)
        : base(message, cause)
    {
        Remedy = remedy;
    }

    /// <summary>
    /// The second line FS-10 §4's exit-3 row asks for: what the user can do instead, one sentence,
    /// without the program name.
    /// </summary>
    public string Remedy { get; }

    /// <summary>
    /// What the run had measured when it was refused, or <see langword="null"/> when it was refused
    /// before anything was.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A refused run reports <see cref="Timings.Zero"/> unless it says otherwise, and this is how
    /// it says otherwise.</b> <see cref="OutputProtocol"/> seals a failed run against the envelope
    /// fixed before the pipeline ran, whose timings nothing has measured yet — which is the honest
    /// value for a refusal taken from argv or at the first line of PARSE, and is not the honest
    /// value for one taken <em>after</em> LAYOUT. FS-10 §2's zero-selection refusal is the one that
    /// is, and it is the one refusal whose report is worth reading: a user who narrowed a selection
    /// to nothing needs to see which sheets it considered and what the narrowing cost.
    /// </para>
    /// <para>
    /// An <c>init</c> property, so the thrower sets it in an object initializer and the six
    /// refusals that have nothing to report are untouched — they leave it <see langword="null"/>,
    /// which is what they mean.
    /// </para>
    /// </remarks>
    public Timings? Measured { get; init; }

    /// <summary>
    /// How the run ended, <see cref="TerminalCondition.InvalidInput"/> for a run that could not be made as
    /// it was asked for.
    /// </summary>
    internal virtual TerminalCondition Terminal => TerminalCondition.InvalidInput;

    /// <summary>What was found out about the formulas, or <see langword="null"/> for nothing.</summary>
    internal FormulaReport? Formulas { get; init; }
}

/// <summary>
/// FS-10 §2's <c>--sheets</c> named a sheet the workbook has not got: "Sheet filter by name (exact,
/// case-sensitive); unknown name → exit 3".
/// </summary>
/// <remarks>
/// <para>
/// <b>Raised here rather than by the host, although the rule is FS-10's.</b> A name is unknown only
/// relative to a workbook, and the workbook is read inside the run — so a host that wanted to answer
/// this itself would have to open the container a second time, and a host that answered it
/// <em>afterwards</em> would answer too late: <c>--sheets Data,Nope</c> selects one real sheet, so it
/// paginates, so the document is already written by the time the list could be compared. The two
/// FS-10 §2 rows either side of it — <c>--pages</c>'s out-of-range selection and
/// <c>--png-pattern</c>'s missing <c>{page}</c> — are in this file for exactly that reason, and this
/// is the third.
/// </para>
/// <para>
/// <b>Every sheet counts, not only the ones with print content.</b> §2's default is "all with print
/// content" and its filter is by name, so a name the workbook really has is not an unknown name
/// whatever ends up on a page. Without this refusal the two cases would be indistinguishable: a
/// selection that names nothing real paginates to nothing, and
/// <see cref="NoPrintableContentException"/> would answer a mistyped name with a sentence about
/// print areas.
/// </para>
/// <para>
/// <b>Ordinal, and the message leans on that.</b> §2 makes the match exact and case-sensitive and
/// FS-10 OPEN-1 keeps globbing out until M3, so a name differing only in case is refused — which is
/// the one refusal here a user is likely to read as a bug. When exactly one sheet matches
/// case-insensitively the message names it, so the diagnosis is in the message rather than in a
/// contract the user has not read. It deliberately does <b>not</b> list the workbook's sheets:
/// FS-12 §5 caps a workbook at thousands of them, and a wall of names is not a remedy.
/// </para>
/// </remarks>
public sealed class UnknownSheetException : ConversionRefusedException
{
    /// <summary>Creates the refusal for a <c>--sheets</c> name the workbook has not got.</summary>
    /// <param name="name">The name that was asked for, as the user typed it.</param>
    /// <param name="sheetNames">
    /// Every sheet the workbook declares, in <c>workbook.xml</c> order — the names §2 matches
    /// against.
    /// </param>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    public UnknownSheetException(string name, IReadOnlyList<string> sheetNames)
        : base(
            Describe(
                name ?? throw new ArgumentNullException(nameof(name)),
                sheetNames ?? throw new ArgumentNullException(nameof(sheetNames))),
            "Check the name against the workbook, then run the command again.")
    {
        Name = name;
    }

    /// <summary>The name that was asked for.</summary>
    public string Name { get; }

    private static string Describe(string name, IReadOnlyList<string> sheetNames)
    {
        string[] byCase =
        [
            .. sheetNames.Where(sheet => string.Equals(sheet, name, StringComparison.OrdinalIgnoreCase)),
        ];

        // The offending NAME, attributed to the flag it came from — not quoted as a whole flag
        // invocation. `--sheets Summary,Nope` is one occurrence carrying two names, and
        // "'--sheets Nope' names no sheet" would show the user a command line they did not type.
        return string.Format(
            CultureInfo.InvariantCulture,
            "'{0}' (from --sheets) names no sheet in this workbook. {1}",
            name,
            byCase.Length == 1
                ? $"It has one called '{byCase[0]}', and sheet names are matched exactly and are "
                    + "case-sensitive"
                : "Sheet names are matched exactly and are case-sensitive");
    }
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
            "Check the workbook's print areas and its hidden sheets; the report lists W3021 for each "
            + "sheet that printed nothing. '--sheets' prints a hidden sheet by its name.")
    {
    }
}

/// <summary>
/// The run wants every formula calculated, and one of them cannot be as Excel does it (FS-11 §3.3). The
/// report names every reason.
/// </summary>
/// <remarks>
/// Exit 2, as for any content that cannot be rendered, and the one time that exit comes without a document:
/// a page shows all results or none. Without an engine it is exit 5, for nothing is wrong with the workbook.
/// </remarks>
public sealed class FormulasRefusedException : ConversionRefusedException
{
    private readonly bool _isWithoutEngine;

    /// <summary>Creates the refusal.</summary>
    /// <param name="isWithoutEngine">Whether the reason is that there is no engine to calculate with.</param>
    internal FormulasRefusedException(bool isWithoutEngine)
        : base(
            isWithoutEngine
                ? "the formulas of this workbook were to be calculated, and there is no engine to do it, so no "
                    + "document was written"
                : "not every formula of this workbook can be calculated as Excel does it, so no document was "
                    + "written",
            "The report names the reasons (W6100 to W6109). Without --recalculate=strict-v1 the workbook "
            + "prints with the results it was saved with.")
    {
        _isWithoutEngine = isWithoutEngine;
    }

    internal override TerminalCondition Terminal =>
        _isWithoutEngine ? TerminalCondition.InternalError : TerminalCondition.None;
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

/// <summary>
/// FS-10 §2's selection printed no sheet: every sheet the run selected paginated to nothing, so
/// there is no document to write. Absorbs RE-1006.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not <see cref="NoPrintableContentException"/>, and the difference is the report rather than
/// the exit code.</b> That one is FS-10 <b>OPEN-19</b>'s: the workbook genuinely has nothing to
/// print, anywhere, and the sentence a user needs is "this workbook is empty". This one is the case
/// OPEN-19 explicitly set aside — the workbook may have printable sheets and the run selected none
/// of them, by naming only hidden or empty ones, or by pointing <c>--active-sheet</c> at an empty
/// sheet or at a chartsheet whose drawing holds no chart frame (FS-03 §4.3, OPEN-64). Telling that
/// user their workbook is empty would send them to look
/// at the wrong thing. Which of the two is raised is decided by whether the run stated a selection
/// at all, because that is exactly the condition under which each sentence is true.
/// </para>
/// <para>
/// <b>The report shape is shared with it and is not this type's.</b> Both zero-page refusals are
/// raised after LAYOUT, which is what makes them the only refusals in FS-10 §4's exit-3 row with
/// anything to report — so both carry <c>sheets[]</c> for every sheet considered and the
/// <c>parseMs</c>/<c>layoutMs</c> the run measured, through
/// <see cref="ConversionRefusedException.Measured"/> and the accumulator the builder seals either
/// way. Only the sentence differs. No <c>W3xxx</c> is added by either: FS-03's table has no row for
/// a selection outcome and FS-00 §15 rule 2 forbids inventing one, and the <c>W3021</c> FS-03 §4.2
/// raised per empty sheet is already in the same report.
/// </para>
/// </remarks>
public sealed class EmptySelectionException : ConversionRefusedException
{
    /// <summary>Creates the refusal for a selection that produced no page.</summary>
    /// <param name="selected">How many sheets the selection admitted, before pagination.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="selected"/> is negative.</exception>
    public EmptySelectionException(int selected)
        : base(
            Describe(selected),
            "Check the selection against the report's sheets[], which lists every sheet this run "
            + "considered with its printed and hidden flags.")
    {
        ArgumentOutOfRangeException.ThrowIfNegative(selected);
        Selected = selected;
    }

    /// <summary>How many sheets the selection admitted.</summary>
    public int Selected { get; }

    private static string Describe(int selected) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "the selection printed no sheet: {0} {1} selected and none of them produced a page, so "
            + "there is no document to write",
            selected.ToString(CultureInfo.InvariantCulture),
            selected == 1 ? "sheet was" : "sheets were");
}

/// <summary>
/// FS-10 §2's <c>--active-sheet</c> was asked of a workbook whose
/// <c>bookViews/workbookView/@activeTab</c> names no sheet it has.
/// </summary>
/// <remarks>
/// <para>
/// The alternative is to take it as sheet <c>0</c>, which prints a sheet the user did not ask for
/// and says nothing — the silent substitution FS-00 §3 R2 exists to prevent. It is the same shape as
/// <see cref="UnknownSheetException"/> one flag over: a selection the workbook cannot satisfy,
/// refused as soon as there is a workbook for it to be unsatisfiable against and before a page is
/// laid out. A run that never passes the flag never reads <c>@activeTab</c>, so a stale index costs
/// an ordinary conversion nothing.
/// </para>
/// <para>
/// <b>"Names no sheet" has two shapes and the message is written for both.</b> An index past the
/// last sheet is the obvious one; the other is an index that falls in the gap FS-01 <b>OPEN-20</b>
/// leaves where a schema-invalid <c>sheet</c> element was dropped and its position kept. The count
/// FS-10 §2 asks the message to carry is the workbook's sheets, which in the second case is a number
/// the index does not exceed — so the sentence says which index was asked for and how many sheets
/// there are, and never that the one is past the other.
/// </para>
/// </remarks>
public sealed class ActiveSheetOutOfRangeException : ConversionRefusedException
{
    /// <summary>Creates the refusal for an <c>@activeTab</c> that names no sheet of the workbook.</summary>
    /// <param name="activeTab">The index the workbook states.</param>
    /// <param name="sheetCount">How many sheets the workbook has.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sheetCount"/> is negative.</exception>
    public ActiveSheetOutOfRangeException(int activeTab, int sheetCount)
        : base(
            Describe(activeTab, sheetCount),
            "Drop --active-sheet, or name the sheet you want with --sheets.")
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sheetCount);
        ActiveTab = activeTab;
        SheetCount = sheetCount;
    }

    /// <summary>The index the workbook states.</summary>
    public int ActiveTab { get; }

    /// <summary>How many sheets the workbook has.</summary>
    public int SheetCount { get; }

    private static string Describe(int activeTab, int sheetCount) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "--active-sheet prints the sheet this workbook's activeTab names, and it names sheet "
            + "{0} of a workbook with {1} {2}",
            activeTab.ToString(CultureInfo.InvariantCulture),
            sheetCount.ToString(CultureInfo.InvariantCulture),
            sheetCount == 1 ? "sheet" : "sheets");
}

/// <summary>
/// FS-10 §2's <c>--range</c> carried a value this run cannot apply: one that is not FS-01 §4.6's
/// reference-union grammar, or one whose sheet qualifier names no sheet of the workbook or a chart
/// sheet, which has no cells.
/// </summary>
/// <remarks>
/// <para>
/// <b>Three causes, one type</b>, because they are one thing to the user: a <c>--range</c> that cannot
/// be applied. Which of them it was is in the message, and the remedy differs with it.
/// </para>
/// <para>
/// <b>Raised here although the grammar half is answerable from argv alone</b>, for
/// <see cref="UnknownSheetException"/>'s reason: this pipeline is also FS-14's library path, whose
/// callers hand over <c>ConvertOptions.Ranges</c> without going through a command line. The CLI
/// refuses the grammar half earlier and more cheaply, with its own usage error; both go through one
/// parser, so they cannot disagree about what the grammar admits.
/// </para>
/// </remarks>
public sealed class PrintRangeRefusedException : ConversionRefusedException
{
    private PrintRangeRefusedException(string message, string remedy, string range)
        : base(message, remedy)
    {
        Range = range;
    }

    /// <summary>The <c>--range</c> value as it was given.</summary>
    public string Range { get; }

    /// <summary>The refusal for a value that is not a reference union.</summary>
    /// <param name="range">The value as it was given.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="range"/> is <see langword="null"/>.</exception>
    public static PrintRangeRefusedException Unparseable(string range)
    {
        ArgumentNullException.ThrowIfNull(range);

        return new PrintRangeRefusedException(
            string.Format(
                CultureInfo.InvariantCulture,
                "--range '{0}' is not a sheet-qualified reference",
                range),
            "Write it as <sheet>!<range>, for example 'Summary!A1:H40'. The sheet qualifier is "
            + "required, single-quote it when the name has a space, and a $ is optional.",
            range);
    }

    /// <summary>The refusal for a qualifier naming no sheet of the workbook.</summary>
    /// <param name="range">The value as it was given.</param>
    /// <param name="sheet">The qualifier that matched nothing.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    public static PrintRangeRefusedException UnknownSheet(string range, string sheet)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(sheet);

        return new PrintRangeRefusedException(
            string.Format(
                CultureInfo.InvariantCulture,
                "'{0}' (from --range '{1}') names no sheet in this workbook. Sheet names are "
                + "matched exactly and are case-sensitive",
                sheet,
                range),
            "Check the name against the workbook, then run the command again.",
            range);
    }

    /// <summary>The refusal for a qualifier naming a chart sheet, which has no cells to print a range of.</summary>
    /// <param name="range">The value as it was given.</param>
    /// <param name="sheet">The chart sheet it names.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    public static PrintRangeRefusedException Chartsheet(string range, string sheet)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(sheet);

        return new PrintRangeRefusedException(
            string.Format(
                CultureInfo.InvariantCulture,
                "'{0}' (from --range '{1}') is a chart sheet: it has no cells, and it prints as one "
                + "whole page",
                sheet,
                range),
            "Leave that range out; the sheet's page prints without it.",
            range);
    }
}

/// <summary>
/// FS-10 §2's <c>--split-sheets</c> was asked for in a run whose other options it cannot compose
/// with.
/// </summary>
/// <remarks>
/// <para>
/// The three causes §2 names, each refused before a page is laid out: a destination that is not a
/// directory (<c>-o -</c> names one stream, and a file name names one document, where a split run
/// writes several), a <c>--pages</c> selection (<b>OPEN-25</b>: it selects within "the" document and
/// a split run has no "the" document), and an input with no file name (~~OPEN-22~~: there is no
/// <c>{stem}</c> for the per-sheet names to be built from, and the branch that invents no name is to
/// refuse).
/// </para>
/// <para>
/// The CLI refuses all three from argv, where the first two are knowable outright and the third is
/// knowable as soon as the input is identified — so this type is what the FS-14 library path and a
/// host that skipped those checks reach. One sentence each, and the exit code is the same 3.
/// </para>
/// </remarks>
public sealed class SplitSheetsRefusedException : ConversionRefusedException
{
    private SplitSheetsRefusedException(string message, string remedy)
        : base(message, remedy)
    {
    }

    /// <summary>The refusal for a destination that is not a directory.</summary>
    /// <returns>The refusal.</returns>
    public static SplitSheetsRefusedException DestinationIsNotADirectory() =>
        new(
            "--split-sheets writes one document per selected sheet and this run's output names a "
            + "single destination",
            "Point -o at a directory that already exists; the documents are written into it.");

    /// <summary>The refusal for a run that also selected pages.</summary>
    /// <param name="pages">The <c>--pages</c> selection as it was given.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is <see langword="null"/>.</exception>
    public static SplitSheetsRefusedException WithPageSelection(string pages)
    {
        ArgumentNullException.ThrowIfNull(pages);

        return new SplitSheetsRefusedException(
            string.Format(
                CultureInfo.InvariantCulture,
                "--split-sheets writes several documents and --pages '{0}' selects within one, and "
                + "FS-10 §2 does not say which document its numbers would be of",
                pages),
            "Drop one of the two: --split-sheets for one document per sheet, or --pages for a page "
            + "selection over the whole workbook.");
    }

    /// <summary>The refusal for an input with no file name.</summary>
    /// <returns>The refusal.</returns>
    public static SplitSheetsRefusedException StemUnavailable() =>
        new(
            "--split-sheets names each document after the input file's stem, and this run's input "
            + "was read from a stream, which has no file name",
            "Convert from a path instead, or drop --split-sheets.");

    /// <summary>The refusal for a split run that also asked for the canonical IR.</summary>
    /// <returns>The refusal.</returns>
    /// <remarks>
    /// FS-10 §2 gives <c>--emit-ir</c> one path and a split run has N display lists, so there is no
    /// one document for it to describe. Writing one of them, or the undivided list none of the
    /// documents was played from, would put a file on disk that describes something the run did not
    /// write; writing nothing at all would drop a flag the user passed, which is the silence
    /// FS-00 §3 R2 exists to prevent. Refusing is the third branch and the only one that states
    /// what happened.
    /// </remarks>
    public static SplitSheetsRefusedException WithIrDestination() =>
        new(
            "--split-sheets writes one document per selected sheet and --emit-ir names one file, so "
            + "there is no single display list for it to describe",
            "Drop --emit-ir, or run the conversion again without --split-sheets to get the IR of "
            + "the undivided document.");

    /// <summary>The refusal for a raster split whose pattern names no document.</summary>
    /// <param name="pattern">The <c>--png-pattern</c> value as it was given.</param>
    /// <returns>The refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pattern"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The composition rule the other two arms do not need. FS-07 §10.4's <c>{page}</c> numbers the
    /// pages of <em>a</em> document, and under <c>--split-sheets</c> there are several — so a pattern
    /// carrying no <c>{stem}</c> expands to the same names for every one of them and each document
    /// writes over the last. <c>{stem}</c> is what FS-10 §2 rebinds per document in this mode, which
    /// makes it the token that keeps them apart; the default pattern already has it.
    /// </remarks>
    public static SplitSheetsRefusedException PngPatternNeedsStem(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);

        return new SplitSheetsRefusedException(
            string.Format(
                CultureInfo.InvariantCulture,
                "--split-sheets writes one document per sheet and --png-pattern '{0}' names the "
                + "same files for every one of them, so each would be written over the last",
                pattern),
            $"Put '{PngNamePattern.StemToken}' in the pattern — it stands for each document's own "
            + "name in this mode — or drop --split-sheets.");
    }
}

/// <summary>
/// A run that writes several files would have written one of them over the input workbook, over a
/// file the host keeps for itself, or over another of its own (FS-10 §2, "A run never writes over
/// its input").
/// </summary>
/// <remarks>
/// Raised by <see cref="PartialOutputScope.Write"/>, before the output's temp file is created. A
/// single-document run is refused by the host from the command line and never gets here.
/// </remarks>
public sealed class ReservedOutputPathException : ConversionRefusedException
{
    /// <summary>What a file is that this run already writes: <c>--emit-ir</c> with a page's name.</summary>
    internal const string AnotherOutput = "another file of this same run";

    /// <summary>Creates the refusal.</summary>
    /// <param name="fileName">The output's file name, without its directory.</param>
    /// <param name="what">What the file already is: "the input workbook itself".</param>
    /// <param name="replaced">How many older files the run had already replaced when it was stopped.</param>
    public ReservedOutputPathException(string fileName, string what, int replaced = 0)
        : base(
            $"this run would write '{fileName}', and that is {what}",
            (what == AnotherOutput
                ? "Give each file its own name: another --emit-ir path, --png-pattern or output directory. "
                : "Name another output directory, or another --png-pattern for PNG pages. ")
                + OlderFiles.NothingWritten(replaced))
    {
        FileName = fileName;
    }

    /// <summary>The output's file name.</summary>
    public string FileName { get; }
}

/// <summary>
/// The place an output was to be written to refused it (FS-12 §10, "An output that cannot be
/// written"): no permission, a full disk, a read-only file, a file another program holds open, a
/// second run writing the same output.
/// </summary>
/// <remarks>
/// Raised by <see cref="OutputProtocol"/> from what <see cref="PartialOutputScope"/> saw, after the
/// scope's bounded retry. Exit 3 and no W-code: the workbook and the engine are both fine, and the
/// path is the part of the command line to change.
/// </remarks>
public sealed class OutputNotWritableException : ConversionRefusedException
{
    /// <summary>Creates the refusal.</summary>
    /// <param name="path">The output's final path, or null for a stream.</param>
    /// <param name="cause">What the operating system said.</param>
    /// <param name="replaced">How many older files the run had already replaced when it was stopped.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cause"/> is null.</exception>
    public OutputNotWritableException(string? path, Exception cause, int replaced = 0)
        : base(
            $"cannot write {(path is null ? "to the output stream" : $"'{path}'")}: {Reason(cause)}",
            path is null
                ? "Whatever reads the output closed it early or could not store it. What it received "
                    + "is not a complete document." + OlderFiles.Gone(replaced)
                : cause is FileNotFoundException
                    ? "Give each run its own output, or let one end before the next starts. This run put "
                        + "no document in place." + OlderFiles.Gone(replaced)
                    : "Name a place this account can write, or free the one named. "
                        + OlderFiles.NothingWritten(replaced),
            cause)
    {
        Path = path;
        IsAccessDenied = cause is UnauthorizedAccessException;
    }

    /// <summary>The output's final path, or null for a stream.</summary>
    public string? Path { get; }

    /// <summary>Whether the refusal was about permission rather than, say, space.</summary>
    public bool IsAccessDenied { get; }

    /// <summary>
    /// The operating system's sentence, except for two that name the FS-12 §10.1 temp file, which is
    /// not a name the user has seen: a denied access, which covers three causes without saying so, and
    /// a temp file that was gone when it was to be renamed.
    /// </summary>
    private static string Reason(Exception cause)
    {
        ArgumentNullException.ThrowIfNull(cause);

        return cause switch
        {
            UnauthorizedAccessException =>
                "access is denied. The folder or the file does not allow this account to write, or "
                + "another program has the file open",
            FileNotFoundException =>
                "the unfinished file this run kept beside it is gone. Another run is writing the same "
                + "output, or another program removed it",
            _ => cause.Message.TrimEnd('.'),
        };
    }
}

/// <summary>
/// The last sentence of a refusal that can come while a set is put in place: no document was written,
/// and what became of the files that were there before (FS-12 §10).
/// </summary>
internal static class OlderFiles
{
    /// <summary>"No document was written." and, where it is so, that older files are gone.</summary>
    /// <param name="replaced">How many older files the run had already replaced.</param>
    /// <returns>The sentence or sentences.</returns>
    internal static string NothingWritten(int replaced) => "No document was written." + Gone(replaced);

    /// <summary>What the run had already replaced, with a space in front, or nothing.</summary>
    /// <param name="replaced">How many older files the run had already replaced.</param>
    /// <returns>The sentence, or an empty string.</returns>
    internal static string Gone(int replaced) => replaced switch
    {
        0 => string.Empty,
        1 => " An older file this run had already replaced is gone.",
        _ => $" {replaced.ToString(CultureInfo.InvariantCulture)} older files this run had already replaced are gone.",
    };
}
