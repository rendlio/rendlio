using Rendlio.Model;
using Rendlio.NumberFormats;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §6 step 3's last clause, wired: "<c>numFmt</c> replaces the format code used by FS-02 to
/// produce the cell's display text".
/// </summary>
/// <remarks>
/// <para><b>One format code per cell, chosen once.</b> §6 step 2 decides which rule owns the
/// <c>numFmt</c> facet and <see cref="CfComposition.Compose"/> resolves it to a code — the base
/// cell's own where no rule claimed the facet, the winning dxf's where one did, with FS-01 §6.3's
/// ladder already applied to an id-only claim. This type takes that one code and does what the
/// cell pass would otherwise do with the base one: compile it and format the value. A paint site that
/// read <c>CellFormat.NumberFormatId</c> instead would render every CF-formatted cell in its
/// unconditional format and lose the facet silently — which is the C-TEXT-NUM band of the parent's
/// acceptance chain.</para>
/// <para><b>Through FS-02's published interface, and not around it.</b> Same reason
/// <see cref="CfCellText"/> gives for §5.2: a second implementation of a format code is a second
/// answer to what a number looks like. The two share
/// <see cref="CfCellText.Compose">the value mapping</see> for the same reason.</para>
/// <para><b>The compile memo is this instance's.</b> FS-02 §5 memoises on
/// <c>(formatCode, culture.Bcp47, date1904)</c> per engine instance, and a sheet's cells overwhelmingly
/// share a handful of codes — the base one and one per claiming dxf — so an instance per sheet
/// compiles each of them once however many cells carry it. §8 admits 65 536 rules and the memo's key
/// space is the codes they state, not the cells.</para>
/// <para><b>What this does not do is expand fills and skips.</b> <see cref="FormatResult.Segments"/>
/// carries <c>OutFill</c> and <c>OutSkip</c> unresolved, because FS-02 §17 expands them against the
/// measured cell width — which is FS-03 §8's measurement and not this module's.
/// <see cref="FixedText"/> is the display's fixed characters, which is the whole of it for every code
/// that states neither; a consumer that has a width resolves the rest through FS-02.</para>
/// <para><b>And it does not report.</b> Both of FS-02's diagnostic channels reach the caller —
/// <see cref="CompiledFor"/> hands back the program with <see cref="CompiledFormat.Diagnostics"/> on
/// it and <see cref="Format"/> hands back the occurrence's — because a diagnostic in a return value
/// cannot be dropped, which is the shape FS-02 §1 chose over handing the module a report
/// accumulator.</para>
/// <para>Pure and deterministic: no clock, no ambient culture, no randomness (FS-00 §3 R3/R4). The
/// culture is FS-02 §1's snapshot, taken from the run's options rather than read from the host.</para>
/// <para><b>Internal, on <see cref="CfCellText"/>'s precedent.</b> Both wrap
/// <see cref="INumberFormatEngine"/> for FS-04 and both are consumed only from this assembly —
/// FS-00 §4 puts CF evaluation and FS-03's cell pass both in LAYOUT. What this module publishes is
/// what a rule <em>decided</em> (<see cref="CfResolvedFacets"/>, <see cref="CfCellFormat"/>); a
/// service class holding a compile memo has no value semantics to publish and would be a package-wide
/// commitment to a seam whose only caller is one file away.</para>
/// </remarks>
internal sealed class CfDisplayFormat
{
    private readonly INumberFormatEngine _engine;
    private readonly CultureSpec _culture;
    private readonly bool _date1904;
    private readonly IReadOnlyList<uint> _palette;

    /// <summary>Binds the wiring to one workbook's styles, culture and date system.</summary>
    /// <param name="styles">
    /// The workbook's style table — for FS-01 §6.7.1's legacy indexed palette, which FS-02 §14 needs
    /// before a <c>[ColorN]</c> modifier can resolve. The workbook's own <c>indexedColors</c> override
    /// is already applied to it, so a file that redefines colour 3 formats through its own colour.
    /// </param>
    /// <param name="culture">The render culture — <see cref="RenderOptions.Culture"/>.</param>
    /// <param name="dateSystem">The workbook's date system (FS-01 §4.4).</param>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> or <paramref name="culture"/> is null.</exception>
    internal CfDisplayFormat(StyleTable styles, CultureSpec culture, DateSystem dateSystem)
        : this(styles, culture, dateSystem, new NumberFormatEngine())
    {
    }

    /// <summary>Binds the wiring over a given format engine.</summary>
    /// <param name="styles">The workbook's style table; see the other constructor.</param>
    /// <param name="culture">The render culture.</param>
    /// <param name="dateSystem">The workbook's date system.</param>
    /// <param name="engine">The format engine.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// The seam exists for the reason <see cref="CfCellText(INumberFormatEngine)"/>'s does: a test
    /// asserting that a CF-claimed <c>numFmt</c> reaches FS-02 has to see the code that was handed
    /// over, not merely that two renderings differ. Production takes the other constructor.
    /// </remarks>
    internal CfDisplayFormat(
        StyleTable styles,
        CultureSpec culture,
        DateSystem dateSystem,
        INumberFormatEngine engine)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(engine);

        _engine = engine;
        _culture = culture;
        _date1904 = dateSystem == DateSystem.Date1904;
        _palette = styles.Palette.LegacyValues;
    }

    /// <summary>
    /// FS-02's compiled program for the code §6 step 3 composed for a cell — the claimed
    /// <c>numFmt</c> where a rule won the facet, the cell's own code where none did.
    /// </summary>
    /// <param name="composed">
    /// The cell's format after conditional formatting — from <see cref="CfComposition.Compose"/>. Only
    /// <see cref="CfCellFormat.NumberFormatCode"/> is read: the other ten facets are the paint site's,
    /// and reading the font or fill here would put two consumers on one record.
    /// </param>
    /// <returns>The program, and <see cref="CompiledFormat.Diagnostics"/> with it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="composed"/> is null.</exception>
    /// <remarks>
    /// <para><b>Two steps rather than one, because FS-02 has two diagnostic channels.</b>
    /// <see cref="CompiledFormat.Diagnostics"/> is what a code says about <em>itself</em> — a code the
    /// §4 grammar refuses compiles to the General substitute and says so there — while
    /// <see cref="FormatResult.Diagnostics"/> is what one occurrence says. A single call that compiled
    /// internally would have to discard the first, and a substituted format code changes a numeric
    /// token: exactly the silent approximation FS-00 §3 R2 forbids.</para>
    /// <para><b>It is also the cadence the memo is for.</b> FS-02 §5 memoises per
    /// <c>(formatCode, culture.Bcp47, date1904)</c> and a sheet's cells share a handful of codes, so a
    /// caller compiles once per composed code and formats per cell — the shape
    /// <see cref="INumberFormatEngine"/> itself has.</para>
    /// <para><b>Nothing is reported here.</b> A claimed code is a fact about a <em>rule's dxf</em> and
    /// <see cref="CfDxfReport"/> already grades it once per rule; reporting per cell would multiply
    /// one sentence about one dxf by the cells the rule covers. A base code's own diagnostics are
    /// FS-03's cell pass's to publish, at the cadence FS-02 §5 sets for them.</para>
    /// </remarks>
    internal CompiledFormat CompiledFor(CfCellFormat composed)
    {
        ArgumentNullException.ThrowIfNull(composed);

        return _engine.Compile(composed.NumberFormatCode, _culture, _date1904, _palette);
    }

    /// <summary>One cell's display, through a program from <see cref="CompiledFor"/>.</summary>
    /// <param name="value">The cell's cached value (ADR-002: cached only, nothing is recalculated).</param>
    /// <param name="format">The program.</param>
    /// <returns>
    /// The segments, the section's colour override, the alignment class and the occurrence's
    /// diagnostics.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="value"/> or <paramref name="format"/> is null.
    /// </exception>
    /// <remarks>
    /// <para>What this adds over <see cref="INumberFormatEngine.Format"/> is the value mapping:
    /// <c>Rendlio.NumberFormats</c> is a leaf and cannot name <see cref="ModelValue"/> (FS-00 §4), so
    /// FS-01 §4.3's five kinds are folded into FS-02 §1's flat value — by
    /// <see cref="CfCellText.Compose">the same mapping</see> §5.2's cell text goes through, because
    /// two copies of it is how a <c>#GETTING_DATA</c> cell would come to serialise one way for a text
    /// match and another way on the page.</para>
    /// <para><b>Three of FS-02 §2's five kinds bypass the code entirely</b> (§13) — a boolean, an
    /// error and a blank — so a CF-claimed <c>numFmt</c> over one of those changes nothing about its
    /// display, and does so through FS-02's rule rather than through a branch here.</para>
    /// </remarks>
    internal FormatResult Format(ModelValue value, CompiledFormat format)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(format);

        return _engine.Format(CfCellText.Compose(value), format);
    }

    /// <summary>
    /// A formatted display's fixed characters — every <see cref="OutText"/> segment, in order.
    /// </summary>
    /// <param name="result">A result from <see cref="Format"/>.</param>
    /// <returns>The characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> is null.</exception>
    /// <remarks>
    /// <b>Fixed, not final.</b> FS-02 §17 expands a code's <c>*</c> fills and <c>_</c> skips against
    /// the measured cell width, which FS-03 §8 measures; a code stating neither — which is every code
    /// FS-02 §16's built-in table holds — has nothing to expand and this is its whole display. It is
    /// the same projection <see cref="CfCellText.Of"/> takes for §5.2's <c>S</c>, and it is a
    /// projection rather than a second rendering: both read the segments FS-02 produced.
    /// </remarks>
    internal static string FixedText(FormatResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return string.Concat(
            result.Segments.OfType<OutText>().Select(static segment => segment.Text));
    }
}
