using Rendlio.NumberFormats;

namespace Rendlio.Layout;

/// <summary>
/// The options the layout stage reads (FS-03 §13's <c>RenderOptions</c>, named by
/// <see cref="ILayoutEngine.Layout"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Seven fields, because FS-03 consumes seven.</b> FS-03 §1 lists "render options (FS-10)" among
/// its inputs without enumerating them, and the module's text reaches for exactly these: §11.2's
/// <c>&amp;D</c>/<c>&amp;T</c> need a date and a time and a rule for deterministic runs, §11.2's
/// <c>&amp;D</c> formats "per FS-02 short-date for the render culture", §11.2's <c>&amp;F</c> is
/// FS-09's <c>input.fileName</c>, §4.3 takes "sheet selection and order … from FS-10 (<c>--sheets</c>)",
/// and §12's assembly is what produces the FS-08 §3 <c>meta</c> the document title rides on. Everything else FS-10 accepts — <c>--fonts-dir</c>,
/// <c>--use-system-fonts</c>, <c>--dpi</c>, <c>--format</c>, the resource limits — is read by FS-06,
/// FS-07 or FS-01 and would be a field here that no FS-03 sentence justifies.
/// </para>
/// <para>
/// <b>The three later fields are optional parameters rather than a second constructor.</b> §13's
/// sketch does not declare this type, so its shape is FS-03's prose and not a pinned signature, and
/// each of the three carries the FS's own default when the caller states nothing:
/// <see cref="Sheets"/> <see langword="null"/> for §4.3's "all visible worksheets in workbook
/// order", <see cref="Title"/> <see langword="null"/> for FS-08 §3's "use the filename stem",
/// <see cref="Watermark"/> <see langword="false"/> for a run whose licence outcome is not
/// <c>Evaluation</c>. That is FS-14 §7 rule 3's shape written with a validating constructor —
/// adding a row is a minor change and every existing caller keeps compiling.
/// </para>
/// <para>
/// <b><see cref="Sheets"/> takes part in equality by reference</b>, which is the trait
/// <c>ConvertOptions</c> and <c>DocumentIr</c> (FS-08 §3) both document rather than a lapse here:
/// record equality over an <see cref="IReadOnlyList{T}"/> is the list's own, so two option sets
/// naming the same sheets through two lists compare unequal. Nothing in this module compares
/// options — the stage reads them — and a consumer that has to compare two runs has FS-10 §7.1's
/// canonical form, which exists for exactly that.
/// </para>
/// <para>
/// <b>FS-10's front owns the flag → options mapping, and may extend or relocate this type.</b> There
/// is no CLI parsing here and none belongs here. FS-14's <c>PdfRenderOptions</c> /
/// <c>PngRenderOptions</c> / <c>ConvertOptions</c> are the public, M4, consumer-facing surface and are
/// a different set of types with a different shape (nullable fields, defaults, a <c>Format</c>
/// selector); this is the engine-internal argument the layout stage is called with.
/// </para>
/// <para>
/// <b>Nothing here is read from an ambient source.</b> RENDLIO002 bans the ambient clock read
/// anywhere under <c>src/Rendlio.*</c> — spelled out in the analyzer and deliberately not spelled
/// here, because <c>Fs03SeamContractTests</c> sweeps these files for the API as plain text — and
/// FS-00 §3 R4 makes the IR a pure function of (model, options), so
/// <see cref="ReferenceDateTime"/> is <em>always</em> injected — by the CLI from
/// <c>--reference-date</c>, or by the caller — and never sampled by this module. The same argument
/// applies to <see cref="Culture"/>: FS-02 §1's <see cref="CultureSpec"/> is a snapshot for exactly
/// this reason, so that a host's OS or ICU version cannot change a rendered page.
/// </para>
/// </remarks>
public sealed record RenderOptions
{
    /// <summary>Creates the options the layout stage reads.</summary>
    /// <param name="deterministic">
    /// FS-10's <c>--deterministic</c>. See <see cref="Deterministic"/>.
    /// </param>
    /// <param name="referenceDateTime">
    /// The injected date and time. See <see cref="ReferenceDateTime"/>.
    /// </param>
    /// <param name="culture">The render culture. See <see cref="Culture"/>.</param>
    /// <param name="inputFileName">The input's file name, or empty. See <see cref="InputFileName"/>.</param>
    /// <param name="sheets">The sheet selection, or <see langword="null"/> for §4.3's default. See <see cref="Sheets"/>.</param>
    /// <param name="title">The document title, or <see langword="null"/>. See <see cref="Title"/>.</param>
    /// <param name="watermark">Whether FS-15 §9's watermark is applied. See <see cref="Watermark"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="culture"/> or <paramref name="inputFileName"/> is <see langword="null"/>, or
    /// <paramref name="sheets"/> carries a <see langword="null"/> name.
    /// </exception>
    public RenderOptions(
        bool deterministic,
        DateTime referenceDateTime,
        CultureSpec culture,
        string inputFileName,
        IReadOnlyList<string>? sheets = null,
        string? title = null,
        bool watermark = false)
    {
        // Guarded rather than left to the nullable annotations alone, for the reason
        // Rendlio.Report's ReportLocation is: these two arrive from OUTSIDE this assembly — the
        // orchestrator maps FS-10's flags onto them — so the annotation is advice at that call site
        // and not a guarantee here. An unnoticed null would surface deep inside §11's tokenizer or
        // §11.2's date formatting as a NullReferenceException naming neither the option nor the flag.
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(inputFileName);

        if (sheets is not null)
        {
            foreach (string name in sheets)
            {
                // A null NAME is guarded for the opposite reason to the two above: it would surface
                // nowhere. §4.3's filter asks each visible sheet whether the selection holds its
                // name, no sheet name is null, so a null entry quietly selects nothing and the run
                // writes a document one sheet short with no entry explaining it — which is the
                // outcome FS-00 §3 R2 exists to prevent.
                ArgumentNullException.ThrowIfNull(name, nameof(sheets));
            }
        }

        Deterministic = deterministic;
        ReferenceDateTime = referenceDateTime;
        Culture = culture;
        InputFileName = inputFileName;
        Sheets = sheets;
        Title = title;
        Watermark = watermark;
    }

    /// <summary>
    /// FS-10's <c>--deterministic</c> (URS ENG-33). Within FS-03 it decides one thing: §11.2's
    /// <c>&amp;D</c> and <c>&amp;T</c> expand to the pinned <c>2000-01-01</c> and <c>00:00:00</c>
    /// instead of to <see cref="ReferenceDateTime"/>.
    /// </summary>
    /// <remarks>
    /// The pinned values are §11.2's, and expanding them is §11's job — this flag only selects. The
    /// same flag also governs the fixed PDF dates and document id in FS-07 §8, which is a different
    /// stage reading the same option, not a second rule.
    /// </remarks>
    public bool Deterministic { get; }

    /// <summary>
    /// The date and time §11.2's <c>&amp;D</c> and <c>&amp;T</c> expand to when
    /// <see cref="Deterministic"/> is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-10's <c>--reference-date</c> is where it usually comes from ("ISO date, default = today
    /// UTC"); FS-14 §4.2's <c>ReferenceDate</c> is the same option on the public surface, and FS-11
    /// reads it for <c>TODAY()</c>/<c>NOW()</c> under <c>strict-v1</c> recalculation. It carries a
    /// time as well as a date because §11.2 has two field codes and <c>&amp;T</c> needs one.
    /// </para>
    /// <para>
    /// Taken as given, with no zone conversion and no <see cref="DateTime.Kind"/> requirement: FS-03
    /// states neither, and inventing one would be a rule about a header's wall-clock reading that no
    /// FS gives. §11.2's <c>&amp;D</c> renders it through FS-02's short-date pattern for
    /// <see cref="Culture"/>; the time component is what <c>&amp;T</c> shows.
    /// </para>
    /// <para>
    /// <b>FS-04 §5.7's <c>timePeriod</c> reference date is deliberately NOT this property</b>, even
    /// though FS-10's row for <c>--reference-date</c> names that feature as its consumer. It resolves
    /// its own <see cref="DateOnly"/> through <see cref="CfReferenceDate.Resolve"/> into
    /// <see cref="CfEvaluationContext"/>, because §5.7's three-branch precedence needs to tell "the
    /// user stated a date" from "the host defaulted to today UTC" and FS-10 §7.1 folds both into this
    /// one value before the engine is called — and because §5.7 and <see cref="Deterministic"/>'s
    /// §11.2 meaning disagree about which wins. Both divergences are recorded as <b>FS-04 Open 22</b>;
    /// whoever reconciles them decides whether this property becomes §5.7's source too.
    /// </para>
    /// </remarks>
    public DateTime ReferenceDateTime { get; }

    /// <summary>
    /// The render culture — FS-10's <c>--culture</c>, default <c>en-US</c>
    /// (<see cref="CultureSpec.EnUs"/>).
    /// </summary>
    /// <remarks>
    /// FS-02's own snapshot type rather than a second representation of a culture, because §11.2's
    /// <c>&amp;D</c> is defined as "formatted per FS-02 short-date for the render culture": the same
    /// object that compiled the workbook's number formats has to format the header's date, or the two
    /// can disagree about what <c>en-GB</c> means. FS-02 §1 is also why it is a snapshot and not a
    /// <c>CultureInfo</c> — the engine never reads OS or ICU culture data at run time.
    /// </remarks>
    public CultureSpec Culture { get; }

    /// <summary>
    /// The input workbook's file name for §11.2's <c>&amp;F</c> — FS-09's <c>input.fileName</c>, and
    /// <b>empty</b> when it is withheld.
    /// </summary>
    /// <remarks>
    /// FS-09 §2 omits the field for a stdin run, and §11.2's row says <c>&amp;F</c> is "empty if
    /// withheld", so an empty string is a legitimate value and not a missing one — which is why this
    /// is a non-nullable <see cref="string"/> rather than a <c>string?</c> with two spellings for the
    /// same page. A name, not a path: <c>&amp;Z</c> is the path field and §11.2 renders it empty with
    /// <c>W3020</c> until M4.
    /// </remarks>
    public string InputFileName { get; }

    /// <summary>
    /// FS-10's <c>--sheets</c>: the sheet names to lay out, matched <b>exactly and
    /// case-sensitively</b> (FS-10 §2). <see langword="null"/> — the default — is FS-03 §4.3's own
    /// "all visible worksheets in workbook order".
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A filter, not an order</b> — <b>FS-10 OPEN-18</b>'s half (b), and that row's documented
    /// fallback rather than a ruling taken here: §4.3 gives FS-10 "sheet selection <em>and
    /// order</em>", FS-10 §2 spends the word <em>filter</em>, which says nothing about order, and
    /// §7.1 echoes the names <em>as given</em> — and no section says which of the three is about
    /// this list's order. The order it is written in is not it: the stage walks the workbook and
    /// keeps the sheets this list names, so <c>--sheets "Data,Summary"</c> on a workbook whose
    /// Summary comes first lays Summary out first. Workbook order is the one order §4.3 states — its
    /// default clause says so in as many words — and reordering the output from the command line is
    /// a rule no FS gives. A name repeated in the list is therefore also harmless: the sheet is
    /// considered once, because the walk is over the workbook. The cost the row records, so that it
    /// is stated somewhere: two runs naming these sheets in two orders reach one document under two
    /// FS-10 §7.1 canonical forms, and so under two FS-07 §8.2 document ids.
    /// </para>
    /// <para>
    /// <b>An unknown name never reaches here.</b> FS-10 §2 makes it exit 3 and
    /// <c>Rendlio.Engine</c>'s <c>UnknownSheetException</c> refuses it against the workbook's own
    /// sheet list as soon as PARSE has read one — before this stage is called — so a name in this
    /// list that matches nothing is a host that skipped that check, and this stage still lays out
    /// what it can rather than inventing a refusal FS-03 does not state.
    /// </para>
    /// <para>
    /// <b>The filter selects among the <em>visible</em> sheets, and a hidden sheet named here is not
    /// printed</b> — <b>FS-10 OPEN-18</b>'s documented fallback. §4.3's default is "all
    /// <em>visible</em> worksheets" and FS-10 §2 says only "sheet filter by name", so no document
    /// states what an explicitly named hidden or very-hidden sheet should do, and the two readings
    /// (a filter over the visible set, or a filter that also un-hides) print different documents.
    /// The narrower one ships: such a sheet contributes no page and no page map, and no <c>W3xxx</c>
    /// is raised for it, because FS-03's table has no row for it and inventing one would be an FS
    /// change rather than an implementation choice (FS-00 §15 rule 2).
    /// </para>
    /// <para>
    /// An empty list is a selection of nothing and lays nothing out. FS-10 §2's grammar cannot
    /// produce one — <c>--sheets</c> takes a non-empty comma list — so it is the same class of
    /// caller error as an unknown name, and answered the same way: what was asked for, rather than
    /// a refusal no section states.
    /// </para>
    /// </remarks>
    public IReadOnlyList<string>? Sheets { get; }

    /// <summary>
    /// FS-10's <c>--title</c>, carried verbatim into FS-08 §3's <c>meta.title</c>.
    /// <see langword="null"/> — the default — is that field's own "use the filename stem" and is
    /// what FS-07 §9's later rules then resolve.
    /// </summary>
    /// <remarks>
    /// The <em>request</em> and not a resolved value, which is the same reading
    /// <c>ConvertOptions.Title</c> takes and the reason FS-10 §7.1's canonical form echoes the
    /// request too: FS-07 §9 rule 1 uses <c>IrMeta.Title</c> verbatim when it is non-null and falls
    /// to the input file name's stem when it is not, and resolving the stem <em>here</em> would put
    /// a path fragment into the IR — the one value FS-10 §7.1's exclusion class 1 exists to keep out
    /// of a run's identity. Empty is a title of no characters and not an absent one, for the reason
    /// <see cref="InputFileName"/> gives about its own empty: two spellings of one state is what
    /// makes a field ambiguous.
    /// </remarks>
    public string? Title { get; }

    /// <summary>
    /// Whether every page ends with FS-15 §9's evaluation watermark — FS-03 §12's layer 9,
    /// "Watermark (FS-15), if unlicensed".
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A decision already taken, not a licence.</b> Whether a run is watermarked is FS-15 §5
    /// step 9's, reached through <c>LicenseOutcome.IsWatermarked</c>, and the host resolves it once
    /// per conversion and hands the answer down as this flag. Layout never sees a licence type: the
    /// module would otherwise need a reference to the licensing module to decide a layer, and a
    /// stage whose whole contract is "a pure function of (model, options)" (FS-03 §1) would then
    /// have an input that is neither.
    /// </para>
    /// <para>
    /// <b>Not FS-10's row, unlike its six neighbours.</b> §2 has no <c>--watermark</c> flag and this
    /// is deliberately not one — a watermark that could be turned off from the command line is the
    /// evaluation mode turned off from the command line. What FS-10 does own is the run's licence
    /// resolution (§5), and that is the path this value arrives by.
    /// </para>
    /// <para>
    /// FS-15 §9 step 7's <c>W9001</c> is not this module's: it is "once per conversion" and is
    /// written by the licence verdict that set this flag, so nothing here reports. The op itself is
    /// composed by <c>EvaluationWatermark.Compose</c> (FS-06's module owns the shaping) and appended
    /// last by this module's page assembly, which is the split FS-15 §9 step 6 and FS-08 §5 step 9
    /// describe.
    /// </para>
    /// </remarks>
    public bool Watermark { get; }
}
