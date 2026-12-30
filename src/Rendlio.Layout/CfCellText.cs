using Rendlio.Model;
using Rendlio.NumberFormats;
using EngineValue = Rendlio.NumberFormats.CellValue;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.2's cell text <c>S</c>: the characters a text rule compares its needle against.
/// </summary>
/// <remarks>
/// <para><b>The number route is FS-02's engine, through its published interface.</b> §5.2 says a
/// numeric cell's text is "the cached value formatted with the General format, invariant locale,
/// via the FS-02 engine" — so this type calls
/// <see cref="INumberFormatEngine.Compile(string, CultureSpec, bool, IReadOnlyList{uint})"/> once
/// and <see cref="INumberFormatEngine.Format"/> per value, and holds no digit-formatting code of
/// its own. A second General would be a second answer to "what does this number look like", which
/// is the defect FS-02 §11 exists to prevent; and reaching FS-02's <c>internal</c>
/// <c>GeneralString</c> — by widening it, or by granting this assembly a new
/// <c>InternalsVisibleTo</c> — would buy nothing the public entry point does not already give.
/// This is Open 3's documented fallback: whether desktop Excel serialises a numeric cell through
/// General or through its <em>displayed</em> format is the row's open question, and General is what
/// §5.2 states until the probe answers it.</para>
/// <para><b>One call serves all five value classes.</b> FS-02 §13 resolves Boolean, Error and Blank
/// without consulting the format code at all — the invariant <c>TRUE</c>/<c>FALSE</c>, the
/// canonical error literal (or, for <see cref="CellError.Unknown"/>, the source literal FS-01 §4.3
/// preserved), and nothing for a blank — which is §5.2's table for those three rows exactly. So
/// there is no error-literal table here either, and no branch that could disagree with FS-02's.</para>
/// <para><b>Determinism.</b> The engine is pure and reads no ambient culture (FS-02 §1), the
/// culture below is a constant, and the compile memo is a pure function of its key — so the same
/// cached value gives the same <c>S</c> on every run and every host (FS-00 §3 R4).</para>
/// </remarks>
internal sealed class CfCellText
{
    /// <summary>
    /// §5.2's "invariant locale", as the snapshot FS-02 §1 takes a culture in.
    /// </summary>
    /// <remarks>
    /// <para><b>Not <see cref="CultureSpec.EnUs"/>, and not the render culture.</b> There is no
    /// <c>CultureSpec.Invariant</c>: <see cref="CultureSpec.EnUs"/> is the CLI <c>--culture</c>
    /// default (FS-02 §1), which is a different thing from the invariant locale §5.2 demands and
    /// would silently follow that default if it ever moved. The render culture is wronger still —
    /// under a comma-decimal culture General emits <c>1234,5</c>, and a CF text match must not
    /// depend on the flag the document was rendered with.</para>
    /// <para><b>Only <see cref="CultureSpec.DecimalSep"/> can reach a General rendering</b> (FS-02
    /// §11 with §4's <c>.</c> row and §16): General neither groups nor names a month or a day, so
    /// the separators and the calendar names below are unreachable from this compile. They are
    /// <see cref="CultureSpec.EnUs"/>'s rather than empty arrays so that a future caller compiling
    /// some other code with this culture gets a well-formed one instead of an index out of range —
    /// the arrays are shared with that instance and, as its own remarks require, never written
    /// through.</para>
    /// <para><b>The empty tag is the invariant culture's own name in .NET</b>, and it keeps this
    /// culture out of the compile memo's <c>(formatCode, culture.Bcp47, date1904)</c> key for every
    /// real BCP-47 tag (FS-02 §5) — which cannot collide here anyway, since the engine below is
    /// this instance's alone.</para>
    /// </remarks>
    internal static CultureSpec Culture { get; } = new(
        Bcp47: string.Empty,
        DecimalSep: ".",
        GroupSep: CultureSpec.EnUs.GroupSep,
        GroupSizes: CultureSpec.EnUs.GroupSizes,
        MonthNames: CultureSpec.EnUs.MonthNames,
        MonthAbbr: CultureSpec.EnUs.MonthAbbr,
        DayNames: CultureSpec.EnUs.DayNames,
        DayAbbr: CultureSpec.EnUs.DayAbbr,
        AmDesignator: CultureSpec.EnUs.AmDesignator,
        PmDesignator: CultureSpec.EnUs.PmDesignator);

    private readonly INumberFormatEngine _engine;
    private readonly CompiledFormat _general;

    /// <summary>Creates the derivation over a private <see cref="NumberFormatEngine"/>.</summary>
    internal CfCellText()
        : this(new NumberFormatEngine())
    {
    }

    /// <summary>Creates the derivation over a given engine.</summary>
    /// <param name="engine">The format engine.</param>
    /// <exception cref="ArgumentNullException"><paramref name="engine"/> is null.</exception>
    /// <remarks>
    /// The seam exists so a test can assert <em>that</em> §5.2 goes through FS-02 rather than only
    /// that the two agree on today's numbers: a decorator over the real engine sees the format
    /// code, the culture and the palette this type passes. Production always takes the
    /// parameterless constructor, so the memo lives for one sheet's evaluation, which is the
    /// lifetime FS-02 §5 describes.
    /// </remarks>
    internal CfCellText(INumberFormatEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;

        // The palette is a `Compile` argument FS-02 §1 requires to hold exactly
        // NumberFormatLimits.LegacyPaletteSize entries and General can never read: it carries no
        // [ColorN] modifier, so the count is the whole of the contract here and the values are
        // immaterial. FS-01 §6.7.1's default palette is the one already published as that shape.
        //
        // date1904 is false and is not the workbook's. It is in FS-02 §5's memo key because it
        // changes what an ELAPSED section may render (§10.5 rule 4), and General is §11's numeric
        // algorithm with no date or elapsed section at all — so no General rendering can differ on
        // it. Threading the workbook's date system in would say §5.2's S depends on a fact it
        // cannot depend on; FS-04 §5.7 is where the date system does reach this module.
        _general = engine.Compile(
            BuiltInFormatCodes.General,
            Culture,
            date1904: false,
            IndexedPalette.Default.LegacyValues);
    }

    /// <summary>§5.2's <c>S</c> for one cached value.</summary>
    /// <param name="value">The cell's cached value.</param>
    /// <returns>
    /// The text: a Text cell's own characters, a Number's General rendering, <c>TRUE</c>/<c>FALSE</c>,
    /// an Error's literal, and the empty string for Blank.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    internal string Of(ModelValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        // General emits no fill and no skip, so the fixed characters are the whole of it.
        return FixedText(_engine.Format(Compose(value), _general));
    }

    /// <summary>A formatted display's fixed characters — every <see cref="OutText"/> segment, in order.</summary>
    /// <param name="result">What FS-02 rendered.</param>
    /// <returns>The characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> is null.</exception>
    /// <remarks>
    /// Fixed, not final: a code's <c>*</c> fills and <c>_</c> skips are resolved against a cell's width
    /// (FS-02 §17), and a caller that has one asks FS-02 for that.
    /// </remarks>
    internal static string FixedText(FormatResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return string.Concat(result.Segments.OfType<OutText>().Select(static segment => segment.Text));
    }

    /// <summary>FS-01 §4.3's five kinds as FS-02 §1's flat value.</summary>
    /// <remarks>
    /// <para><b>Shared with <see cref="CellDisplayFormatter"/>, which is the page's route into the
    /// same engine.</b> §5.2's <c>S</c> and the cell's rendered display are two format codes over one
    /// mapping, and a second copy of it is how a <c>#GETTING_DATA</c> cell would come to serialise one
    /// way for a text match and another way on the page.</para>
    /// <para>The two modules share no type — <c>Rendlio.NumberFormats</c> is a leaf and cannot name
    /// <see cref="ModelValue"/> (FS-00 §4) — so the mapping is a caller's obligation and this is
    /// where FS-04 discharges it. Same shape as
    /// <c>Rendlio.Ooxml.Tests.Fs01Fs02ErrorLiteralCompositionTests.Compose</c>, which is the FS-01 ↔
    /// FS-02 seam's own integrator.</para>
    /// <para>The enum cast is licensed by
    /// <c>BooleanErrorBlankTests.The_error_kinds_are_value_for_value_FS01s_own_CellError</c>, which
    /// pins <see cref="ExcelError"/> and <see cref="CellError"/> member for member and number for
    /// number. Without it a cast would render <c>#N/A</c> for a <c>#GETTING_DATA</c> cell — no
    /// warning, no crash, the wrong literal in the match.</para>
    /// <para><see cref="ModelValue.Error.Literal"/> is carried across for
    /// <see cref="CellError.Unknown"/> alone, and it has to be: FS-02 §13 renders that kind as the
    /// source text FS-01 preserved and <see cref="EngineValue.ForError"/> refuses the kind without
    /// it. §4.3's invariant holds the member null for the other fourteen, where §13's own table
    /// supplies the literal.</para>
    /// </remarks>
    internal static EngineValue Compose(ModelValue value) => value switch
    {
        ModelValue.Number number => EngineValue.ForNumber(number.Value),
        ModelValue.Text text => EngineValue.ForText(Flatten(text.Value)),
        ModelValue.Boolean boolean => EngineValue.ForBoolean(boolean.Value),
        ModelValue.Error error => EngineValue.ForError((ExcelError)(int)error.Value, error.Literal),
        ModelValue.Blank => EngineValue.Blank,
        _ => throw new ArgumentOutOfRangeException(
            nameof(value),
            value,
            "FS-01 §4.3 admits five value kinds and this is not one of them."),
    };

    /// <summary>
    /// A rich-text cell as the one string §5's text rules compare — its runs concatenated, which is
    /// the same characters FS-02 §12 rule 3 substitutes for an <c>@</c>.
    /// </summary>
    /// <param name="text">The runs (FS-01 §5).</param>
    /// <returns>The characters.</returns>
    /// <remarks>
    /// Shared with <see cref="CfDuplicateKeys"/>: §5.2's <c>S</c> and §5.4's <c>s</c> are the same
    /// characters read out of the same model shape, and two copies of the read is how they would
    /// come to disagree about a two-run cell.
    /// </remarks>
    internal static string Flatten(RichText text) => text.Runs.Count == 1
        ? text.Runs[0].Text
        : string.Concat(text.Runs.Select(static run => run.Text));

    /// <summary>How much reading a text costs, in characters: its own, and sixteen for each of its runs.</summary>
    /// <param name="text">The runs.</param>
    /// <returns>The number, for FS-04 §8's budget (<see cref="CfCaps.CharactersPerLookUp"/>).</returns>
    internal static long LengthOf(RichText text) => text.Runs.Sum(static run => 16L + run.Text.Length);
}
