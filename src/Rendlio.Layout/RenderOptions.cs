using Rendlio.NumberFormats;

namespace Rendlio.Layout;

/// <summary>
/// The options the layout stage reads (FS-03 §13's <c>RenderOptions</c>, named by
/// <see cref="ILayoutEngine.Layout"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Four fields, because FS-03 consumes four.</b> FS-03 §1 lists "render options (FS-10)" among its
/// inputs without enumerating them, and the module's text reaches for exactly these: §11.2's
/// <c>&amp;D</c>/<c>&amp;T</c> need a date and a time and a rule for deterministic runs, §11.2's
/// <c>&amp;D</c> formats "per FS-02 short-date for the render culture", and §11.2's <c>&amp;F</c> is
/// FS-09's <c>input.fileName</c>. Everything else FS-10 accepts — <c>--fonts-dir</c>,
/// <c>--use-system-fonts</c>, <c>--dpi</c>, <c>--format</c>, the resource limits — is read by FS-06,
/// FS-07 or FS-01 and would be a field here that no FS-03 sentence justifies.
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
    /// <exception cref="ArgumentNullException">
    /// <paramref name="culture"/> or <paramref name="inputFileName"/> is <see langword="null"/>.
    /// </exception>
    public RenderOptions(
        bool deterministic,
        DateTime referenceDateTime,
        CultureSpec culture,
        string inputFileName)
    {
        // Guarded rather than left to the nullable annotations alone, for the reason
        // Rendlio.Report's ReportLocation is: these two arrive from OUTSIDE this assembly — the
        // orchestrator maps FS-10's flags onto them — so the annotation is advice at that call site
        // and not a guarantee here. An unnoticed null would surface deep inside §11's tokenizer or
        // §11.2's date formatting as a NullReferenceException naming neither the option nor the flag.
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(inputFileName);

        Deterministic = deterministic;
        ReferenceDateTime = referenceDateTime;
        Culture = culture;
        InputFileName = inputFileName;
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
}
