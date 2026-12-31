namespace Rendlio.NumberFormats;

/// <summary>
/// Which part of a section's numeric body a digit placeholder belongs to (FS-02 §5). The zone is
/// decided at compile time by the position of the decimal point, the exponent marker and the
/// fraction slash, so the renderers never re-derive it.
/// </summary>
public enum DigitZone
{
    /// <summary>
    /// Left of the decimal point (§7 step 6). FS-02 §5's comment spells this zone <c>Int</c>;
    /// the name is <c>Whole</c> here because CA1720 forbids a type name in an identifier and this
    /// repo builds with warnings as errors, and a silenced analyzer is worse than a synonym.
    /// </summary>
    Whole,

    /// <summary>Right of the decimal point (§7 step 9).</summary>
    Frac,

    /// <summary>Right of the exponent marker (§8 step 6).</summary>
    Exp,

    /// <summary>The fraction numerator, left of the <c>/</c> (§9).</summary>
    FracNum,

    /// <summary>The fraction denominator, right of the <c>/</c> (§9).</summary>
    FracDen,
}

/// <summary>Which date or time field a <see cref="DateToken"/> renders (FS-02 §4, §10).</summary>
public enum DateField
{
    /// <summary><c>y</c> runs: 1–2 <c>y</c> render 2 digits, 3 or more render 4.</summary>
    Year,

    /// <summary><c>m</c>/<c>mm</c> resolved to a month number by §10.3's disambiguation pass.</summary>
    MonthNum,

    /// <summary><c>mmm</c> — the abbreviated month name.</summary>
    MonthAbbr,

    /// <summary><c>mmmm</c>, and runs of 6 or more — the full month name.</summary>
    MonthFull,

    /// <summary><c>mmmmm</c> — the first grapheme of the full month name.</summary>
    MonthInitial,

    /// <summary><c>d</c>/<c>dd</c> — the day of the month, zero-padded at length 2.</summary>
    DayNum,

    /// <summary><c>ddd</c> — the abbreviated day name.</summary>
    DayAbbr,

    /// <summary><c>dddd</c>, and runs of 5 or more — the full day name.</summary>
    DayFull,

    /// <summary><c>h</c>/<c>hh</c> — the hour, 24-hour unless the section is 12-hour (§10.4).</summary>
    Hour,

    /// <summary><c>m</c>/<c>mm</c> resolved to minutes by §10.3's disambiguation pass.</summary>
    Minute,

    /// <summary><c>s</c>/<c>ss</c> — the second.</summary>
    Second,

    /// <summary>The <c>.0</c>–<c>.000</c> fractional-second run; <see cref="DateToken.Length"/> is its digit count.</summary>
    SubSecond,

    /// <summary><c>AM/PM</c> in any letter case — renders the culture designators (§10.4).</summary>
    AmPm,

    /// <summary>
    /// <c>A/P</c> or <c>a/p</c> — renders one letter, in the case the code writes (§10.4). Because
    /// the case is observable and <see cref="DateToken"/> carries no slot for it,
    /// <see cref="DateToken.Length"/> holds the AM letter's code unit for this field.
    /// </summary>
    ApShort,

    /// <summary><c>[h]</c>/<c>[hh]</c> — elapsed hours, absorbing all higher units (§10.5).</summary>
    ElapsedHour,

    /// <summary><c>[m]</c>/<c>[mm]</c> — elapsed minutes (§10.5).</summary>
    ElapsedMinute,

    /// <summary><c>[s]</c>/<c>[ss]</c> — elapsed seconds (§10.5).</summary>
    ElapsedSecond,

    /// <summary><c>g</c>/<c>gg</c>/<c>ggg</c> — the era of Japan, as a letter, a sign or a name (§10.7).</summary>
    EraName,

    /// <summary><c>e</c>/<c>ee</c> — the year of the era, zero-padded at length 2 (§10.7).</summary>
    EraYear,

    /// <summary>The same, with 元, or a single one, for a first year: the tag <c>x-gannen</c> asks for it (§10.7).</summary>
    EraYearOrFirst,

    /// <summary>The year of the Thai calendar, 543 more than <see cref="Year"/>, at the same lengths (§10.7).</summary>
    ThaiYear,

    /// <summary><c>b</c> runs in a section without a <c>[$…]</c>, and in the Thai calendar: the same year (§10.7).</summary>
    BuddhistYear,

    /// <summary><c>b</c> runs behind a <c>[$…]</c>: the year of the section's calendar (§10.7).</summary>
    CalendarYear,
}

/// <summary>
/// One compiled token of a section (FS-02 §5). Tokens are emitted in source order and carry
/// everything the renderers need, so nothing re-reads the format code.
/// </summary>
/// <remarks>
/// The hierarchy is closed — the constructor is inaccessible outside this file — so the records
/// below are the whole vocabulary a renderer has to switch over. Section-level facts (condition,
/// colour, culture, 12-hour) live on <see cref="FormatSection"/> rather than in the token stream.
/// </remarks>
public abstract record FormatToken
{
    private protected FormatToken()
    {
    }
}

/// <summary>A <c>0</c>, <c>#</c> or <c>?</c> digit placeholder (§4, §7 step 6).</summary>
/// <param name="Placeholder">The character as written: <c>0</c> pads with zeros, <c>#</c> with nothing, <c>?</c> with a space segment.</param>
/// <param name="Zone">Which part of the numeric body it belongs to.</param>
public sealed record DigitToken(char Placeholder, DigitZone Zone) : FormatToken;

/// <summary>Characters emitted verbatim: a quoted run, an escaped character, or an unquoted literal (§4).</summary>
/// <param name="Text">The characters. Never empty — an empty run is not tokenized.</param>
public sealed record LiteralToken(string Text) : FormatToken;

/// <summary>A <c>*x</c> fill (§4, §17). Only the first per section is honoured.</summary>
/// <param name="Ch">The character to repeat.</param>
public sealed record FillToken(char Ch) : FormatToken;

/// <summary>A <c>_x</c> skip (§4, §17).</summary>
/// <param name="Ch">The character whose advance is consumed.</param>
public sealed record SkipToken(char Ch) : FormatToken;

/// <summary>
/// The decimal point — the first <c>.</c> in a section's numeric body. It emits the section
/// culture's <c>DecimalSep</c>, not the literal dot (§4).
/// </summary>
public sealed record DecimalPointToken : FormatToken
{
    /// <summary>The shared instance; the token carries no state.</summary>
    public static DecimalPointToken Instance { get; } = new();
}

/// <summary>A <c>%</c>: scales the value by 100 and emits a literal <c>%</c> at its position (§4).</summary>
public sealed record PercentToken : FormatToken
{
    /// <summary>The shared instance; the token carries no state.</summary>
    public static PercentToken Instance { get; } = new();
}

/// <summary>A scientific-notation marker <c>E+</c>, <c>E-</c>, <c>e+</c> or <c>e-</c> (§4, §8).</summary>
/// <param name="AlwaysSign">
/// <see langword="true"/> for <c>E+</c>/<c>e+</c>, which always emit the exponent sign;
/// <see langword="false"/> for <c>E-</c>/<c>e-</c>, which emit it only when negative.
/// </param>
/// <param name="Marker">The marker character as written — <c>E</c> or <c>e</c>.</param>
/// <param name="MinDigits">
/// How many exponent digits to zero-pad to: the count of digit placeholders after the marker. More
/// digits are emitted when the exponent needs them (§8 step 6).
/// </param>
public sealed record ExponentToken(bool AlwaysSign, char Marker, int MinDigits) : FormatToken;

/// <summary>The <c>/</c> of a fraction — digit placeholders on both sides (§4, §9).</summary>
public sealed record FractionSlashToken : FormatToken
{
    /// <summary>The shared instance; the token carries no state.</summary>
    public static FractionSlashToken Instance { get; } = new();
}

/// <summary>The <c>@</c> text placeholder (§4, §12). Each occurrence emits the cell text in full.</summary>
public sealed record TextAtToken : FormatToken
{
    /// <summary>The shared instance; the token carries no state.</summary>
    public static TextAtToken Instance { get; } = new();
}

/// <summary>
/// A <c>General</c> token, in any letter case (§4): render the value per §11 at this position.
/// A program consisting of one of these is also the substitute for a rejected format code
/// (§5 step 6).
/// </summary>
public sealed record GeneralToken : FormatToken
{
    /// <summary>The shared instance; the token carries no state.</summary>
    public static GeneralToken Instance { get; } = new();
}

/// <summary>A date or time field (§4, §10).</summary>
/// <param name="Field">Which field.</param>
/// <param name="Length">
/// The source run's length in characters — <c>yyyy</c> is 4, <c>[hh]</c> is 2 — which is what the
/// zero-padding and name-length rules of §4 and §10 read. Two fields use it differently:
/// <see cref="DateField.SubSecond"/> carries its digit count (1–3 after §4's clamp), and
/// <see cref="DateField.ApShort"/> carries its two letters, the AM one in the low byte and the PM
/// one in the high byte, because §10.4 prints them in the case the code writes.
/// </param>
public sealed record DateToken(DateField Field, int Length) : FormatToken;
