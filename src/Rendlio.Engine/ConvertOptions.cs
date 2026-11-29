using System.Diagnostics.CodeAnalysis;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// What a conversion produces — the values of FS-10 §2's <c>--format</c>, which is the only thing
/// that selects the format. An output path's extension never infers it (FS-10 §2, FS-14 §4.5).
/// </summary>
public enum OutputFormat
{
    /// <summary>PDF 1.7 (FS-07). The default.</summary>
    Pdf,

    /// <summary>PDF/A-2b (FS-07 §PDF/A).</summary>
    PdfA,

    /// <summary>PNG, one file per printed page (FS-07 §PNG).</summary>
    Png,
}

/// <summary>
/// The <c>--format</c> tokens, spelled once. The parser matches these and
/// <see cref="CanonicalOptions"/> echoes them, so a rename cannot leave one of the two behind.
/// </summary>
public static class OutputFormatNames
{
    /// <summary>The token FS-10 §2 accepts for a format.</summary>
    /// <param name="format">The format.</param>
    /// <returns><c>pdf</c>, <c>pdfa</c> or <c>png</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> has no §2 token.</exception>
    /// <remarks>
    /// Throwing is the right answer for this front's callers and is deliberately kept: the FS-10
    /// §7.1 echo puts the token into <c>canonicalizedOptionsJson</c>, which is half of FS-07 §8.2's
    /// document id, so a value the table has no row for must stop the run rather than reach a
    /// report under a name §2 never published. A caller that has to <em>describe</em> such a value
    /// instead of echoing it takes <see cref="TryToToken"/>.
    /// </remarks>
    public static string ToToken(this OutputFormat format) =>
        format.TryToToken(out string? token)
            ? token
            : throw new ArgumentOutOfRangeException(nameof(format), format, null);

    /// <summary>The token FS-10 §2 accepts for a format, for a caller that has to survive one without.</summary>
    /// <param name="format">The format.</param>
    /// <param name="token">
    /// <c>pdf</c>, <c>pdfa</c> or <c>png</c> when §2 publishes one for <paramref name="format"/>;
    /// otherwise <see langword="null"/>.
    /// </param>
    /// <returns>Whether §2 publishes a token for it.</returns>
    /// <remarks>
    /// <para>
    /// <b>The map is spelled once and read twice.</b> This is where the three rows are, and
    /// <see cref="ToToken"/> is this method plus a throw — a second <c>switch</c> would be the
    /// second spelling this type exists to prevent.
    /// </para>
    /// <para>
    /// <b>Why a non-throwing reading exists at all.</b> <see cref="UnsupportedOutputFormatException"/>
    /// is the pipeline's answer for an <see cref="OutputFormat"/> that reaches no output front, and
    /// a value in that state is exactly a value this map has no row for — so a message built
    /// through <see cref="ToToken"/> threw <see cref="ArgumentOutOfRangeException"/> out of the
    /// refusal's own constructor, and the guard could not name the one case it exists for.
    /// </para>
    /// </remarks>
    public static bool TryToToken(this OutputFormat format, [NotNullWhen(true)] out string? token)
    {
        token = format switch
        {
            OutputFormat.Pdf => "pdf",
            OutputFormat.PdfA => "pdfa",
            OutputFormat.Png => "png",
            _ => null,
        };

        return token is not null;
    }
}

/// <summary>
/// The effective options of one conversion — FS-10 §2's table after precedence (flag &gt; env
/// &gt; default) has been applied, which is what FS-09 §2 means by "canonicalized effective
/// options" and what <see cref="CanonicalOptions"/> turns into the FS-10 §7.1 form.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every row carries its FS-10 §2 default</b>, so an instance is always a complete answer to
/// "what were this run's options" whether or not the host has wired the flag that sets a given
/// row. That is what makes the §7.1 form's key set fixed: a row nobody passed is not absent, it is
/// at its default, and a report that omitted it would be describing a different run.
/// </para>
/// <para>
/// Two FS-10 §2 rows are deliberately absent — <c>--timeout</c> and <c>--max-memory</c>. They are
/// also rows of the FS-12 §5 limits registry, which calls itself the single source of truth for
/// every quantitative limit, so they live on <see cref="Rendlio.Ooxml.ResourceLimits"/> and reach
/// the echo from there. A second copy here could disagree with the registry the governor actually
/// enforces.
/// </para>
/// <para>
/// Nor are the input, the output destination, <c>--report</c> or <c>--emit-ir</c> here: they are
/// where bytes come from and go to rather than options, they are excluded from the §7.1 form by
/// classes 1 and 2, and <see cref="ConversionRequest"/> carries what the orchestrator needs of
/// them.
/// </para>
/// <para>
/// An <c>init</c>-property record and never a positional one, per FS-14 §7 rule 3: adding a row is
/// then a minor change and existing callers keep compiling. Record equality is <b>not</b> a
/// comparison of these options — <see cref="Sheets"/>, <see cref="Ranges"/> and <see cref="FontsDirs"/> compare by
/// reference, the same trait <c>DocumentIr</c> documents (FS-08 §3) — so two option sets are
/// compared through <see cref="CanonicalOptions.ToJson(ConvertOptions, Rendlio.Ooxml.ResourceLimits)"/>,
/// which is the form defined for exactly that.
/// </para>
/// </remarks>
public sealed record ConvertOptions
{
    /// <summary>The FS-10 §2 default for <c>--pages</c>: every page the selection produced.</summary>
    public const string AllPages = "all";

    /// <summary>The FS-10 §2 default for <c>--culture</c>.</summary>
    public const string DefaultCulture = "en-US";

    /// <summary>The FS-10 §2 default for <c>--dpi</c>.</summary>
    public const int DefaultDpi = 150;

    /// <summary>The FS-10 §2 default for <c>--png-pattern</c>.</summary>
    public const string DefaultPngPattern = "{stem}-{page}.png";

    /// <summary>Output format — <c>--format</c>, default <see cref="OutputFormat.Pdf"/>.</summary>
    public OutputFormat Format { get; init; } = OutputFormat.Pdf;

    /// <summary>
    /// Page selection after pagination — <c>--pages</c>, default <see cref="AllPages"/>.
    /// </summary>
    /// <remarks>
    /// Held as the §2 selection string rather than an expanded page list, because the selection is
    /// resolved against a page count the orchestrator does not have until LAYOUT has run. FS-10
    /// §7.1 requires the echoed form to be ascending and de-duplicated; normalising an arbitrary
    /// selection into it belongs with the flag's own validation, and until that lands the only
    /// value this row can hold is <see cref="AllPages"/>, which is already canonical.
    /// </remarks>
    public string Pages { get; init; } = AllPages;

    /// <summary>
    /// Sheet filter by name, exact and case-sensitive — <c>--sheets</c>. <see langword="null"/> is
    /// the default: every sheet with print content.
    /// </summary>
    /// <remarks>
    /// A name here selects its sheet whatever the workbook's <c>@state</c> says — FS-10 §2's ruling
    /// on ~~OPEN-18(a)~~, written up where it is applied on <c>RenderOptions.Sheets</c>. The default
    /// (<see langword="null"/>) still skips hidden sheets, which is FS-03 §4.3's "all visible
    /// worksheets" and is also what Excel's own whole-workbook export does. The list never orders
    /// (OPEN-18(b)), and it may not be combined with <see cref="ActiveSheet"/> (OPEN-24).
    /// </remarks>
    public IReadOnlyList<string>? Sheets { get; init; }

    /// <summary>
    /// Whether the run prints only the workbook's active sheet — <c>--active-sheet</c>, default off.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The flag, not the index: which sheet it selects is
    /// <c>WorkbookModel.ActiveTab</c>'s and is not knowable until PARSE has read the workbook, so
    /// this record carries what the command line asked for and the pipeline resolves it. That is
    /// the same division <see cref="Title"/> makes for a different reason, and the reason FS-10
    /// §7.1 can echo this row as a boolean.
    /// </para>
    /// <para>
    /// <b>Which Excel default this mirrors.</b> Excel's Save-as-PDF dialog opens on "Active
    /// sheet(s)"; <c>Workbook.ExportAsFixedFormat</c>, which FS-13 §2.2's oracle rig drives, exports
    /// the whole workbook's visible sheets. Both are Excel defaults. This flag is the first;
    /// <see cref="Sheets"/> being <see langword="null"/> is the second, and the two are never
    /// conflated.
    /// </para>
    /// <para>
    /// Refused together with <see cref="Sheets"/> (FS-10 §2, <b>OPEN-24</b>): two selections, and no
    /// section says which wins.
    /// </para>
    /// </remarks>
    public bool ActiveSheet { get; init; }

    /// <summary>
    /// Per-sheet print-area overrides — <c>--range</c>, repeatable. Each entry is one FS-01 §4.6
    /// reference union as the command line wrote it, e.g. <c>Summary!A1:H40</c>. Empty by default.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The text and not the parsed rectangles.</b> FS-10 §7.1 echoes this row as the strings the
    /// command line carried, so holding the text is what makes the echo an echo rather than a
    /// re-rendering — and it is what lets FS-14's library callers state an override without a
    /// reference to the parse module. The pipeline parses each entry through the one implementation
    /// of §4.6's grammar (<c>DefinedNameGrammar.TryParse</c>) and refuses what does not match, so
    /// there is one grammar and not two.
    /// </para>
    /// <para>
    /// <b>Order is read, so this row is not a set.</b> FS-03 §4.1 paginates a union's members "in
    /// the order listed", so two entries for one sheet are that sheet's areas in the order they
    /// were typed. That is why FS-10 §7.1 echoes it as given where <c>--pages</c> beside it is
    /// re-rendered from its set: re-rendering a value whose order is read would have to preserve
    /// exactly what it was re-rendering away.
    /// </para>
    /// </remarks>
    public IReadOnlyList<string> Ranges { get; init; } = [];

    /// <summary>
    /// Whether the run writes one document per selected sheet instead of one for the workbook —
    /// <c>--split-sheets</c>, default off (FS-10 §2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A shape rather than a selection: it changes how many documents the selection is emitted as,
    /// and never which sheets are in it. <c>-o</c> then names the directory they are written into,
    /// which is FS-10 <b>OPEN-21</b>'s fallback for <c>--format png</c> reaching the PDF family for
    /// the length of this flag, and the whole set is promoted by one commit or by none
    /// (FS-12 §10 item 2).
    /// </para>
    /// <para>
    /// Refused with <c>-o -</c> (one stream cannot carry several documents), with
    /// <see cref="Pages"/> (<b>OPEN-25</b>: a selection within "the" document, and there is no
    /// "the" document) and with a piped input (~~OPEN-22~~: no file name for the <c>{stem}</c> each
    /// document is named from).
    /// </para>
    /// </remarks>
    public bool SplitSheets { get; init; }

    /// <summary>Raster resolution for PNG — <c>--dpi</c>, default <see cref="DefaultDpi"/>.</summary>
    /// <remarks>
    /// Inert unless <see cref="Format"/> is <see cref="OutputFormat.Png"/>, and echoed anyway:
    /// FS-10 §7.1 decides membership per row, not per run, so the form's key set does not vary
    /// with the format.
    /// </remarks>
    public int Dpi { get; init; } = DefaultDpi;

    /// <summary>
    /// PNG file-name pattern — <c>--png-pattern</c>, default <see cref="DefaultPngPattern"/>.
    /// </summary>
    public string PngPattern { get; init; } = DefaultPngPattern;

    /// <summary>
    /// The document Title asked for on the command line — <c>--title</c>.
    /// <see langword="null"/> when the flag was not passed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The <em>request</em> and not the resolved metadata field. FS-07 §9 gives the Title a
    /// fallback — the input file name's stem, and nothing at all for stdin — which this row
    /// deliberately does not carry: the stem is derived from the input path, and FS-10 §7.1 class 1
    /// keeps the input out of the echo so that a piped run and a file-based run of the same bytes
    /// and options canonicalize identically. A stem here would put a path fragment into an FS-07
    /// §8.2 document ID by the back door.
    /// </para>
    /// <para>
    /// So the emitter resolves FS-07 §9's field from this value <em>and</em> the input's name, and
    /// this record answers only the first of that row's three ordered rules. The collision that
    /// pairing raised on this contract — §7.1 admitting every row's effective value against
    /// class 1 excluding the input — was FS-10 OPEN-8, and it is resolved (RE-762): the echo
    /// carries the request, and the fixture that wanted a piped run and a file run byte-identical
    /// gives both an explicit Title. Still unsettled is FS-07 OPEN-4, what a stdin run that asked
    /// for no Title at all should get; FS-07 §9's third rule omits the field meanwhile.
    /// </para>
    /// </remarks>
    public string? Title { get; init; }

    /// <summary>
    /// Locale for format tokens that carry no explicit <c>[$-LCID]</c> (FS-02) — <c>--culture</c>
    /// or <c>RENDLIO_CULTURE</c>, default <see cref="DefaultCulture"/>.
    /// </summary>
    public string Culture { get; init; } = DefaultCulture;

    /// <summary>
    /// The machine whose regional settings FS-02 §16.3's thirteen built-in <c>numFmtId</c>s are
    /// composed from — <c>--regional-profile</c>, resolved by the host to a value. Null by default,
    /// which leaves FS-02 §16's pinned codes standing.
    /// </summary>
    /// <remarks>
    /// <para><b>A value, and only ever a value.</b> FS-00 §3 R4 forbids engine code to read the
    /// machine it runs on, so a profile cannot be discovered here: the host resolves a preset, a
    /// file or <c>windows-default:&lt;culture&gt;</c> and hands the result over, exactly as it
    /// hands over <see cref="ReferenceDate"/> rather than letting the engine read a clock.</para>
    /// <para><b>Not a second <see cref="Culture"/>.</b> The two answer different questions and both
    /// are honoured: the culture decides what a <c>mmmm</c> token prints, the profile decides what
    /// the format code for id 14 <em>is</em>. A profile carries a culture of its own and the host
    /// applies it when the command line gave no <c>--culture</c> (FS-10 §2).</para>
    /// </remarks>
    public RegionalProfile? RegionalProfile { get; init; }

    /// <summary>
    /// User font directories, in FS-06 §1 resolution order — <c>--fonts-dir</c> (repeatable) or
    /// <c>RENDLIO_FONTS_DIR</c>. Empty by default.
    /// </summary>
    /// <remarks>
    /// A path that <em>is</em> an input to resolution rather than a stream endpoint, so FS-10
    /// §7.1's exclusion of paths does not reach it: which fonts resolve changes what is rendered.
    /// </remarks>
    public IReadOnlyList<string> FontsDirs { get; init; } = [];

    /// <summary>
    /// Whether OS fonts join resolution — <c>--use-system-fonts</c>, default off for determinism
    /// (FS-06, FS-10 §2).
    /// </summary>
    public bool UseSystemFonts { get; init; }

    /// <summary>
    /// Recalculation mode — <c>--recalculate</c> or <c>RENDLIO_RECALCULATE</c>, default
    /// <see cref="RecalcMode.Off"/> (FS-11 §3.8).
    /// </summary>
    public RecalcMode Recalculate { get; init; } = RecalcMode.Off;

    /// <summary>
    /// The date <c>timePeriod</c> conditional formats are evaluated against (FS-04) —
    /// <c>--reference-date</c>.
    /// </summary>
    /// <remarks>
    /// <see langword="null"/> means the host has not resolved one. FS-10 §2's default is today
    /// UTC, which is a clock read and therefore the host's to make and not this record's: FS-00 §9
    /// keeps the clock out of <c>src/Rendlio.*</c>, and a default computed here would make two
    /// runs of the same workbook differ (FS-00 §3 R4).
    /// </remarks>
    public DateOnly? ReferenceDate { get; init; }

    /// <summary>
    /// Deterministic output — <c>--deterministic</c>, default off (ENG-33, FS-07 §8.2).
    /// </summary>
    public bool Deterministic { get; init; }

    /// <summary>
    /// The licence outcome in force, as FS-15 §12 spells it: <c>licensed:&lt;tier&gt;</c> or
    /// <c>evaluation</c>. <see langword="null"/> until the host has resolved one.
    /// </summary>
    /// <remarks>
    /// The <em>outcome</em> and never the licence: FS-15 §11 makes the licensee's identity
    /// something the report never carries, and FS-10 §7.1 class 1 keeps the <c>--license</c> path
    /// itself out of the echo. This is the whole of what licensing contributes to the options.
    /// </remarks>
    public string? LicenseMode { get; init; }

    /// <summary>
    /// Whether <c>RENDLIO_SANDBOX=1</c> is in force for this run (FS-12 §16).
    /// </summary>
    /// <remarks>
    /// A mode rather than a ceiling, which is why FS-10 §7.1 gives it a key of its own: it decides
    /// which options are honoured at all. Carried on the options rather than read from
    /// <see cref="Rendlio.Ooxml.SandboxPolicy.Current"/> at echo time so the echo stays a pure
    /// function of its input, the same reason <c>SandboxPolicy.FromEnvironment</c> takes a lookup.
    /// </remarks>
    public bool Sandbox { get; init; }
}
