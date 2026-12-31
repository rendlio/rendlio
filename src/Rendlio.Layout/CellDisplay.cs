using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// What one cell displays, as FS-02 decided it and after FS-03 §5.5's <c>@errors</c> rule has been
/// applied: the segments to lay out, the section colour, the class §8.2's <c>general</c> aligns by,
/// and whether §8.1's hash rule may replace it.
/// </summary>
/// <remarks>
/// <see cref="FormatResult"/> minus its diagnostics, which <see cref="CellDisplayFormatter"/> has
/// already published by the time one of these exists — a diagnostic in a return value cannot be
/// dropped (FS-02 §1), and it is not dropped here either: it is written to the report at the point
/// this record is made, which is the moment of decision FS-00 §3 R2 asks for.
/// </remarks>
/// <param name="Segments">
/// The display, in order. <see cref="OutFill"/> and <see cref="OutSkip"/> are still unresolved
/// (FS-02 §17 resolves them against the cell's inner width, which is §8.1's business).
/// </param>
/// <param name="ColorOverride">
/// FS-02 §14's section colour as <c>0xRRGGBBAA</c>, or <see langword="null"/> to keep the font's.
/// Covers the whole cell text, fills and the hash fill included.
/// </param>
/// <param name="Class">What the cell counts as for §8.2's <c>general</c> row (FS-02 §17).</param>
/// <param name="NumericHashEligible">Whether FS-02 §17 rule 1 admits the display to the hash rule.</param>
/// <param name="General">
/// The culture of a number Excel shortens to its column (§8.1): one under the code <c>General</c>, and one under a code
/// for texts alone, such as <c>@</c>; otherwise <see langword="null"/>.
/// </param>
/// <param name="ShowsAtLeastOne">
/// Whether something of the cell is printed in a column too narrow for a whole character: of a number under the code
/// <c>General</c>. A TRUE there leaves the column empty, and so does anything under another code (measured).
/// </param>
internal sealed record CellDisplay(
    IReadOnlyList<OutSegment> Segments,
    uint? ColorOverride,
    ValueClass Class,
    bool NumericHashEligible,
    CultureSpec? General = null,
    bool ShowsAtLeastOne = false)
{
    /// <summary>A single character under <c>General</c>: Excel prints it however narrow the column is (measured).</summary>
    internal bool IsGeneralCharacter => ShowsAtLeastOne && Segments is [OutText { Text.Length: 1 }];

    /// <summary>A cell that displays nothing: FS-02 §13's blank, and §5.5's <c>blank</c> error display.</summary>
    internal static CellDisplay Nothing { get; } = new([], null, ValueClass.Blank, NumericHashEligible: false);

    /// <summary>
    /// Whether the display puts any glyph on the page — at least one <see cref="OutText"/> with a
    /// character in it, or an <see cref="OutFill"/> that §17 may expand into some.
    /// </summary>
    /// <remarks>
    /// A display of skips alone advances a pen and draws nothing, so it is not visible; a display
    /// whose fill §17 later resolves to zero copies is visible here and empty there, which the
    /// layout handles when it has the width.
    /// </remarks>
    internal bool IsVisible
    {
        get
        {
            foreach (OutSegment segment in Segments)
            {
                if (segment is OutFill || (segment is OutText text && text.Text.Length > 0))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>
/// FS-03 §8's seam onto FS-02: the format code a cell's <c>xf</c> names (FS-01 §6.3's ladder), the
/// display FS-02 renders for the cell's value, §5.5's <c>@errors</c> applied to an error cell's
/// text, and every FS-02 diagnostic mapped onto the report at the cadence FS-02 §5 states.
/// </summary>
/// <remarks>
/// <para>
/// <b>Through FS-02's published interface, once per rendered cell occurrence</b> — the cadence FS-02
/// §1 states for this very caller. The compile memo is the engine instance's, keyed on
/// <c>(formatCode, culture, date1904)</c> (§5), and this type holds one engine per conversion, so a
/// sheet's cells share a handful of compiled programs however many cells carry each code.
/// The value mapping is <see cref="CfCellText.Compose"/>, which FS-04 §5.2's text rules read a cell
/// through too, because two mappings from FS-01's five value kinds onto FS-02's flat value is how a
/// cell would come to be matched as one text and displayed as another.
/// </para>
/// <para>
/// <b>The format code is FS-01 §6.3's ladder, already reported.</b> A cell's <c>@numFmtId</c>
/// resolves through <see cref="BuiltInFormatCodes.Resolve"/> — the workbook's own table first, then
/// FS-02 §16's, else <c>General</c> — and the three reportable outcomes of that resolution (W2001,
/// W2103, W2112) are published by FS-01's style read once per distinct id per conversion, at the end
/// of the read. Nothing is re-reported here: the cell pass takes the effective code and formats.
/// </para>
/// <para>
/// <b>Diagnostics are FS-02's, published here — this is the adapter FS-02 §1 describes.</b> The
/// module is a leaf and returns its diagnostics; the caller maps each onto
/// <see cref="ReportBuilder.Warn"/> with the severity FS-02's own table assigns
/// (<see cref="NumberFormatMessages.Severity"/>) and, for a member that carries a status, onto
/// <see cref="ReportBuilder.Add"/> with the <c>Features.*</c> constant FS-02's <c>DiagnosticKind</c>
/// index pins for it. The mapping is a switch in <see cref="CellDisplayFormatter.Occurrence"/>, one arm per member that
/// carries a status, and a member that carries one without an arm is a hard failure rather than a
/// dropped entry — the enum grows with FS-02's front, and RENDLIO003 requires the id to be spelled
/// at the call site rather than forwarded as a string.
/// </para>
/// <para>
/// <b>Cadence is FS-02 §5's "Caching vs diagnostics" rule, verbatim.</b> A compiled program's
/// diagnostics are a function of the cache key and are reported <em>exactly once per distinct key
/// per conversion</em>, on first sight, from a set this type holds and never evicts — a cache hit
/// re-reports nothing, a cache eviction followed by a recompile re-reports nothing, and FS-09 §6's
/// <c>count</c> stays a count of codes rather than of cells. An occurrence's diagnostics
/// (<see cref="FormatResult.Diagnostics"/>) are reported every time, each at its own cell. The key
/// is the code alone: culture and date system are fixed for a conversion, so the other two
/// components cannot vary within one instance.
/// </para>
/// <para>
/// <b>§5.5's <c>@errors</c> is applied here</b> because it is a rule about the display string and
/// nothing else: <c>displayed</c> keeps FS-02's literal, <c>blank</c> empties the display,
/// <c>dash</c> shows <c>--</c> and <c>NA</c> shows <c>#N/A</c>. The class stays
/// <see cref="ValueClass.Error"/> so §8.2's <c>general</c> row still centres what remains. The
/// feature occurrence (<c>F-LAY-print-errors</c>) is the cell pass's to record, beside the other
/// per-cell entries, and it records one for an error cell laid out under a stated non-default value.
/// </para>
/// <para>
/// Pure and deterministic: no clock, no ambient culture, no randomness (FS-00 §3 R3/R4). The
/// culture is FS-02 §1's snapshot, taken from the run's options.
/// </para>
/// </remarks>
internal sealed class CellDisplayFormatter
{
    /// <summary>§5.5's display for <c>pageSetup/@errors="dash"</c>.</summary>
    internal const string DashDisplay = "--";

    /// <summary>§5.5's display for <c>pageSetup/@errors="NA"</c>.</summary>
    internal const string NotAvailableDisplay = "#N/A";

    /// <summary>
    /// The detail every <c>F-NUM-cjk-era</c> and <c>F-NUM-lang-modifier</c> <c>unsupported</c>
    /// occurrence carries. One wording for the
    /// conversion, for the reason <c>TextShaper</c>'s details are one: FS-09 §6 keeps the first
    /// non-null detail per aggregate, so a stage varies the location and never the sentence.
    /// </summary>
    private const string UnsupportedModifierDetail =
        "A part this release does not print was dropped from the format code and the rest of the code was "
        + "applied; the W2102 beside this entry names it (FS-02 §4).";

    /// <summary>The detail every <c>F-NUM-locale</c> <c>approximated</c> occurrence carries.</summary>
    private const string LocaleApproximatedDetail =
        "A locale modifier was applied in part: where it names a calendar this release does not have, the "
        + "Gregorian date is printed, and a system date or time is an en-US machine's unless a regional profile brings its own "
        + "(FS-02 §15).";

    private readonly INumberFormatEngine _engine;
    private readonly StyleTable _styles;
    private readonly CultureSpec _culture;
    private readonly DateSystem _dateSystem;
    private readonly IReadOnlyList<uint> _palette;
    private readonly ReportBuilder _report;
    private readonly RegionalComposition? _regional;
    private readonly HashSet<string> _reportedCodes = new(StringComparer.Ordinal);

    /// <summary>Binds the seam to one conversion's styles, culture, date system and report.</summary>
    /// <param name="styles">The workbook's style table — the custom <c>numFmts</c> and FS-01 §6.7.1's palette.</param>
    /// <param name="culture">The render culture — <see cref="RenderOptions.Culture"/>.</param>
    /// <param name="dateSystem">The workbook's date system (FS-01 §4.4).</param>
    /// <param name="report">The run's accumulator, whose table must carry <see cref="NumberFormatMessages.Messages"/>.</param>
    /// <param name="regional">
    /// The run's <c>--regional-profile</c> composition (FS-02 §16.4), or <see langword="null"/> for
    /// FS-02 §16's pinned codes. The style read resolved every referenced id through the same value
    /// and published what it found, so a cell prints the code the report named.
    /// </param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    internal CellDisplayFormatter(
        StyleTable styles,
        CultureSpec culture,
        DateSystem dateSystem,
        ReportBuilder report,
        RegionalComposition? regional = null)
        : this(styles, culture, dateSystem, report, new NumberFormatEngine(regional), regional)
    {
    }

    /// <summary>Binds the seam over a given format engine.</summary>
    /// <param name="styles">The workbook's style table; see the other constructor.</param>
    /// <param name="culture">The render culture.</param>
    /// <param name="dateSystem">The workbook's date system.</param>
    /// <param name="report">The run's accumulator.</param>
    /// <param name="engine">The format engine.</param>
    /// <param name="regional">The run's regional composition; see the other constructor.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// The seam exists for the reason <see cref="CfCellText"/>'s does: a test asserting which
    /// code reached FS-02 has to see the code that was handed over. Production takes the other
    /// constructor.
    /// </remarks>
    internal CellDisplayFormatter(
        StyleTable styles,
        CultureSpec culture,
        DateSystem dateSystem,
        ReportBuilder report,
        INumberFormatEngine engine,
        RegionalComposition? regional = null)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(engine);

        _engine = engine;
        _styles = styles;
        _culture = culture;
        _dateSystem = dateSystem;
        _palette = styles.Palette.LegacyValues;
        _report = report;
        _regional = regional;
    }

    /// <summary>
    /// One cell's display: FS-02's rendering of its value under the code its <c>xf</c> names, with
    /// §5.5's <c>@errors</c> applied.
    /// </summary>
    /// <param name="value">The cell's cached value (ADR-002: cached only, nothing is recalculated).</param>
    /// <param name="format">The cell's effective format (FS-01 §6.2), for its <c>@numFmtId</c>.</param>
    /// <param name="errors">The sheet's resolved <c>pageSetup/@errors</c> (§5.5).</param>
    /// <param name="location">The cell — where every diagnostic this call publishes is attributed.</param>
    /// <param name="showZeros">The sheet's <see cref="Sheet.ShowZeros"/> (§10).</param>
    /// <param name="code">
    /// The format code a conditional-formatting rule gives the cell (FS-04 §6 step 3), or
    /// <see langword="null"/> for the code its own <c>@numFmtId</c> names.
    /// </param>
    /// <returns>
    /// The display; <see cref="CellDisplay.Nothing"/> for a blank, a blanked error and a hidden zero.
    /// </returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// A blank value never reaches the engine: FS-02 §13 renders it as nothing whatever the code,
    /// and FS-02 §1 calls the engine "once per rendered cell occurrence", which a blank is not — so
    /// a code carried only by blank cells is never compiled and never reported, the same as a code
    /// no cell carries.
    /// </remarks>
    internal CellDisplay Display(
        ModelValue value,
        CellFormat format,
        ErrorDisplay errors,
        ReportLocation location,
        bool showZeros = true,
        string? code = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(location);

        if (value is ModelValue.Blank)
        {
            return CellDisplay.Nothing;
        }

        // FS-01 §6.3's ladder, whose reportable outcomes the style read has already published once
        // per id. Only the code is read here.
        code ??= BuiltInFormatCodes.Resolve(_styles.NumberFormats, format.NumberFormatId, _regional).Code;

        CompiledFormat compiled = _engine.Compile(code, _culture, _dateSystem.Is1904(), _palette, _dateSystem.IsStrict());
        if (_reportedCodes.Add(code))
        {
            // First sight of this cache key in the conversion: FS-02 §5's once-per-key cadence,
            // attributed to the first cell that carried the code.
            Publish(compiled.Diagnostics, location);
        }

        FormatResult result = _engine.Format(CfCellText.Compose(value), compiled);
        if (!showZeros && HidesZero(value, compiled, result))
        {
            return CellDisplay.Nothing;
        }

        Publish(result.Diagnostics, location);

        IReadOnlyList<OutSegment> segments = value is ModelValue.Error
            ? ApplyErrorDisplay(result.Segments, errors)
            : result.Segments;

        // A number that counts as a text was printed by a section for texts.
        bool general = value is ModelValue.Number && string.Equals(code, "General", StringComparison.OrdinalIgnoreCase);
        CultureSpec? shortened = general ? compiled.Sections[0].Culture
            : value is ModelValue.Number && result.Class == ValueClass.Text ? compiled.Sections[compiled.TextSectionIndex].Culture
            : null;
        return new CellDisplay(segments, result.ColorOverride, result.Class, result.NumericHashEligible, shortened, general);
    }

    /// <summary>
    /// Whether a sheet that shows no zeros leaves this cell empty (§10): it holds exactly 0, its code
    /// says nothing of its own about a zero, having fewer than three sections for numbers, and one of
    /// them takes it.
    /// </summary>
    private static bool HidesZero(ModelValue value, CompiledFormat compiled, FormatResult result) =>
        value is ModelValue.Number { Value: 0 }
        && compiled.Sections.Count(static section => section.Kind != SectionKind.Text) < 3
        && result.Segments is not [OutFill];

    /// <summary>
    /// FS-09 §5's diagnose reading of this seam: the compile half of <see cref="Display"/> for one
    /// cell that carries a value, with the value itself never formatted.
    /// </summary>
    /// <param name="format">The cell's effective format (FS-01 §6.2), for its <c>@numFmtId</c>.</param>
    /// <param name="location">
    /// The cell — where the code's compile diagnostics are attributed if this is the first cell of
    /// the run to carry it, which is <see cref="Display"/>'s attribution too.
    /// </param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>The compile diagnostics and only those.</b> <see cref="FormatResult.Diagnostics"/> is a
    /// function of a <em>value</em> under a code — FS-02 §1 attributes it to the cell that carried it
    /// — and this call formats nothing; <see cref="CompiledFormat.Diagnostics"/> is a function of the
    /// cache key alone, which is the code, and is exactly what FS-02 §5's once-per-key cadence
    /// reports. The same <see cref="_reportedCodes"/> set bounds both members, so a code reached
    /// through two cells, or through two <c>xf</c>s, is published once.
    /// </para>
    /// <para>
    /// <b>Only for a cell that carries a value, and that is the caller's to keep.</b>
    /// <see cref="Display"/> compiles no blank's code — FS-02 §13 renders a blank as nothing whatever
    /// its code — so a code carried only by blank cells, or by an <c>xf</c> no cell names, is a code
    /// no conversion compiles, and handing one here would make a diagnose refuse a workbook a
    /// conversion renders faithfully: the disagreement FS-09 §5's pass exists to close, pointing the
    /// other way. The caller walks the cells and has the value in hand; this member takes the format.
    /// </para>
    /// </remarks>
    internal void ClassifyCode(CellFormat format, ReportLocation location)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(location);

        // FS-01 §6.3's ladder, exactly as Display reads it, so the code a diagnose compiles is the
        // code a conversion would.
        string code = BuiltInFormatCodes.Resolve(_styles.NumberFormats, format.NumberFormatId, _regional).Code;
        if (_reportedCodes.Add(code))
        {
            Publish(_engine.Compile(code, _culture, _dateSystem.Is1904(), _palette, _dateSystem.IsStrict()).Diagnostics, location);
        }
    }

    /// <summary>FS-03 §5.5's <c>@errors</c> table over an error cell's FS-02 display.</summary>
    /// <param name="displayed">FS-02 §13's literal for the error, as segments.</param>
    /// <param name="errors">The resolved attribute.</param>
    /// <returns>The segments §5.5 shows.</returns>
    internal static IReadOnlyList<OutSegment> ApplyErrorDisplay(IReadOnlyList<OutSegment> displayed, ErrorDisplay errors)
    {
        ArgumentNullException.ThrowIfNull(displayed);

        return errors switch
        {
            ErrorDisplay.Displayed => displayed,
            ErrorDisplay.Blank => [],
            ErrorDisplay.Dash => [new OutText(DashDisplay)],
            ErrorDisplay.NA => [new OutText(NotAvailableDisplay)],
            _ => throw new ArgumentOutOfRangeException(
                nameof(errors),
                errors,
                "FS-03 §5.5 names four values for pageSetup/@errors and this is not one of them."),
        };
    }

    /// <summary>
    /// FS-02 §1's reporting contract for a list of diagnostics: the warning, always; the feature
    /// occurrence, when the member carries a status.
    /// </summary>
    /// <param name="diagnostics">The diagnostics, in FS-02's order.</param>
    /// <param name="location">The cell they are attributed to.</param>
    private void Publish(IReadOnlyList<FormatDiagnostic> diagnostics, ReportLocation location)
    {
        foreach (FormatDiagnostic diagnostic in diagnostics)
        {
            // FS-02 §1 consequence 3: the arguments travel unformatted and the table formats them,
            // under the invariant culture, so a warning reads the same on every host.
            _report.Warn(
                diagnostic.Code,
                NumberFormatMessages.Severity(diagnostic.Code),
                diagnostic.MessageArgs,
                location);

            if (diagnostic.Status is DiagnosticStatus status)
            {
                Occurrence(diagnostic.Kind, StatusOf(status), location, DetailOf(status));
            }
        }
    }

    /// <summary>
    /// FS-02 §1 consequence 1's table: the one <c>Features.*</c> constant each status-carrying
    /// <see cref="DiagnosticKind"/> member reports against, written as the entry itself.
    /// </summary>
    /// <param name="kind">A member that carries a status.</param>
    /// <param name="status">The status, already mapped onto FS-09's vocabulary.</param>
    /// <param name="location">The cell the occurrence is attributed to.</param>
    /// <param name="detail">FS-09 §3's detail text.</param>
    /// <exception cref="InvalidOperationException">
    /// The member carries a status FS-02 pinned no id for here — a <c>DiagnosticKind</c> member
    /// landed with a status and this table did not follow. Loud rather than a dropped entry, because
    /// a status without an occurrence is the silent approximation FS-00 §3 R2 forbids.
    /// </exception>
    /// <remarks>
    /// A switch over the arms rather than a <c>string FeatureOf(kind)</c> the caller forwards: FS-00
    /// §7 wants a renamed or deleted registry entry to break its use sites at the next build, and
    /// RENDLIO003 enforces that by admitting only a <c>Features.*</c> constant reference or a
    /// <c>[FeatureId]</c> parameter carrying one on. A method returning <see cref="string"/> is
    /// neither. The shape is <c>CfFeatures.Report</c>'s, for the same reason.
    /// </remarks>
    private void Occurrence(DiagnosticKind kind, FeatureStatus status, ReportLocation location, string detail)
    {
        switch (kind)
        {
            case DiagnosticKind.CjkEraModifier:
                Add(Features.F_NUM_CjkEra);
                break;

            case DiagnosticKind.UnrecognisedBracketedModifier:
                Add(Features.F_NUM_LangModifier);
                break;

            case DiagnosticKind.LocaleHighBitsStripped:
            case DiagnosticKind.SystemFormatExpanded:
                Add(Features.F_NUM_Locale);
                break;

            default:
                throw new InvalidOperationException(
                    $"FS-02's DiagnosticKind.{kind} carries a feature status, and FS-03's adapter has no "
                    + "Features.* constant for it. FS-02 §1 pins one per status-carrying member in the "
                    + "DiagnosticKind index; add the arm beside the member.");
        }

        void Add([FeatureId] string featureId) => _report.Add(featureId, status, location, detail);
    }

    /// <summary>FS-02's local status vocabulary onto FS-09's — the 1:1 map FS-02 §1 describes.</summary>
    private static FeatureStatus StatusOf(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Approximated => FeatureStatus.Approximated,
        DiagnosticStatus.Unsupported => FeatureStatus.Unsupported,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "FS-02 §1 defines two statuses."),
    };

    /// <summary>The fixed detail sentence for each status (FS-09 §3 makes it the carrier of the deviation).</summary>
    private static string DetailOf(DiagnosticStatus status) => status == DiagnosticStatus.Unsupported
        ? UnsupportedModifierDetail
        : LocaleApproximatedDetail;
}
