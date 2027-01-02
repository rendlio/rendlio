namespace Rendlio.NumberFormats;

/// <summary>Which rendering algorithm a section runs (FS-02 §5 step 3).</summary>
public enum SectionKind
{
    /// <summary>Plain digits: §7.</summary>
    Number,

    /// <summary>Carries an exponent marker: §8.</summary>
    Scientific,

    /// <summary>Carries a fraction slash: §9.</summary>
    Fraction,

    /// <summary>Carries date/time tokens: §10.</summary>
    Date,

    /// <summary>Carries at least one elapsed token, so higher units roll over: §10.5.</summary>
    Elapsed,

    /// <summary>A text section — carries <c>@</c>, or is the fourth of four sections: §12.</summary>
    Text,

    /// <summary>Carries a <c>General</c> token: §11. Also the shape of §5 step 6's substitute program.</summary>
    General,

    /// <summary>No placeholders at all, so the value is not shown — only literals: §7 step 11.</summary>
    LiteralOnly,
}

/// <summary>
/// The comparison of a <c>[&lt;op&gt;&lt;number&gt;]</c> condition modifier (FS-02 §4, §6).
/// </summary>
/// <remarks>
/// §4 spells the operator set as <c>&lt; &lt;= &gt; &gt;= = &lt;&gt;</c>; this enum is that set and
/// nothing more. §6 rule 7 evaluates them on the raw, unscaled value with IEEE comparison.
/// </remarks>
public enum CondOp
{
    /// <summary><c>&lt;</c></summary>
    Less,

    /// <summary><c>&lt;=</c></summary>
    LessOrEqual,

    /// <summary><c>&gt;</c></summary>
    Greater,

    /// <summary><c>&gt;=</c></summary>
    GreaterOrEqual,

    /// <summary><c>=</c> — exact <see cref="double"/> equality (§6 rule 7).</summary>
    Equal,

    /// <summary><c>&lt;&gt;</c></summary>
    NotEqual,
}

/// <summary>A section's condition modifier (FS-02 §4, §6).</summary>
/// <param name="Op">The comparison.</param>
/// <param name="Operand">The literal operand, parsed in the invariant culture.</param>
public sealed record SectionCondition(CondOp Op, double Operand);

/// <summary>
/// What a numeric section's digits and separators add up to, precomputed at compile time
/// (FS-02 §5 step 5) so the per-cell renderers do no grammar work.
/// </summary>
/// <param name="IntPlaceholders">Digit placeholders in <see cref="DigitZone.Whole"/>.</param>
/// <param name="FracPlaceholders">Digit placeholders in <see cref="DigitZone.Frac"/>.</param>
/// <param name="Grouping">Whether a <c>,</c> sits between integer digit placeholders (§4, §7 step 7).</param>
/// <param name="ScaleCommas">
/// How many trailing commas scale the value: each divides by 1000 (§4, §7 step 2).
/// </param>
/// <param name="PercentCount">
/// How many <c>%</c> tokens the section carries: each multiplies the value by 100 (§4, §7 step 3).
/// </param>
/// <param name="ExpDigits">
/// Digit placeholders in <see cref="DigitZone.Exp"/> — the exponent's minimum width (§8 step 6).
/// </param>
/// <param name="Fraction">The fraction geometry, or null when the section has no fraction slash.</param>
public sealed record NumberSpec(
    int IntPlaceholders,
    int FracPlaceholders,
    bool Grouping,
    int ScaleCommas,
    int PercentCount,
    int ExpDigits,
    FractionSpec? Fraction);

/// <summary>The geometry of a fraction section (FS-02 §9).</summary>
/// <param name="NumDigits">Digit placeholders in <see cref="DigitZone.FracNum"/>.</param>
/// <param name="DenDigits">
/// Digit placeholders in <see cref="DigitZone.FracDen"/> — the denominator's digit budget, so
/// <c>Dmax = 10^DenDigits − 1</c> (§9 step 3). Zero when <paramref name="FixedDenominator"/> is set.
/// </param>
/// <param name="FixedDenominator">
/// The literal denominator when the code writes digits after the <c>/</c> (<c>?/16</c>), else null.
/// </param>
/// <param name="HasIntegerPart">
/// Whether integer digit placeholders precede the fraction group; false is an improper fraction.
/// </param>
/// <param name="ZeroForced">
/// Whether the numerator uses a <c>0</c> placeholder, which shows the fraction even when the
/// numerator is zero (§9 step 5).
/// </param>
public sealed record FractionSpec(
    int NumDigits,
    int DenDigits,
    int? FixedDenominator,
    bool HasIntegerPart,
    bool ZeroForced);

/// <summary>One compiled section of a format code (FS-02 §5).</summary>
/// <param name="Condition">The <c>[&lt;op&gt;&lt;number&gt;]</c> modifier, or null.</param>
/// <param name="Kind">Which rendering algorithm runs.</param>
/// <param name="Tokens">The section's tokens, in source order.</param>
/// <param name="Number">
/// The numeric precompute, or null for a section that renders no number
/// (<see cref="SectionKind.Text"/>, <see cref="SectionKind.General"/>,
/// <see cref="SectionKind.LiteralOnly"/> and date sections).
/// </param>
/// <param name="Culture">
/// The section culture: the <c>[$…-LCID]</c> modifier's culture when one resolved, else the engine
/// culture (§15).
/// </param>
/// <param name="Color">
/// The colour modifier resolved to sRGB <c>0xRRGGBBAA</c> (§14), or null when the section carries
/// none. §6 puts the selected section's colour into <see cref="FormatResult.ColorOverride"/>.
/// </param>
/// <param name="TwelveHour">
/// Whether the section carries <c>AM/PM</c>, <c>A/P</c> or <c>a/p</c>, which switches every hour
/// token to 12-hour (§10.4).
/// </param>
/// <param name="Elapsed1904Negatable">
/// Whether a negative value may render with a leading minus rather than a hash fill: true only for
/// an elapsed section under the 1904 date system (§10.5 rule 4). Under 1900 a negative elapsed
/// value is <see cref="NumberFormatWarnings.NegativeDateUnder1900"/> and a hash fill. It is
/// <see cref="SectionKind.Elapsed"/> and <see cref="CompiledFormat.Date1904"/> precomputed, kept
/// because FS-02 §5 declares it.
/// </param>
public sealed record FormatSection(
    SectionCondition? Condition,
    SectionKind Kind,
    FormatToken[] Tokens,
    NumberSpec? Number,
    CultureSpec Culture,
    uint? Color,
    bool TwelveHour,
    bool Elapsed1904Negatable)
{
    /// <summary>The section's numerals (§4, §15 rule 1), or null for ASCII digits.</summary>
    internal NumeralShape? Numerals { get; init; }

    /// <summary>The calendar the section's years, months and days are counted in (§10.7).</summary>
    internal DateCalendar Calendar { get; init; }

    /// <summary>
    /// Whether <c>General</c> writes the number with each of its digits, and not in the eleven characters of §11:
    /// <c>[DBNum1]</c> to <c>[DBNum3]</c> ask for that (§4).
    /// </summary>
    internal bool FullGeneral { get; init; }

    /// <summary>
    /// Whether a <c>[$-…]</c> modifier names the section's locale. <c>A/P</c> then prints the locale's
    /// designators and not the letters (§10.4).
    /// </summary>
    internal bool NamesLocale { get; init; }

    /// <summary>
    /// Whether the section writes <c>General</c>, or nothing at all, beside its colour and its condition.
    /// A <c>[$…]</c>, a quote, a <c>B1</c> and a <c>B2</c> count as more, also where they print nothing (§14).
    /// </summary>
    internal bool IsPlainGeneral { get; init; }

    /// <summary>
    /// Whether the section is written <c>@</c> or <c>General</c> and nothing beside it: no colour, no
    /// <c>[$…]</c>, no empty quotes. A text it prints is the text itself and no formatted value (§17 rule 1).
    /// </summary>
    internal bool IsBareText { get; init; }
}

/// <summary>
/// A compiled format program (FS-02 §5): immutable, shared across threads, and memoised by
/// <see cref="INumberFormatEngine.Compile"/>.
/// </summary>
/// <param name="Sections">
/// The sections in source order, text sections included. Never empty: a rejected code compiles to
/// the one-section General substitute (§5 step 6).
/// </param>
/// <param name="HasConditions">
/// Whether any section carries a condition, which selects §6's conditional mode.
/// </param>
/// <param name="TextSectionIndex">
/// The index into <paramref name="Sections"/> of the text section, or <c>-1</c> when there is none.
/// §3 makes a section carrying <c>@</c> a text section, and gives a four-section code a text fourth
/// section even without one.
/// </param>
/// <param name="Diagnostics">
/// The compile-time decisions FS-09 must publish, in the order they were made. Never null; empty
/// when the code compiled cleanly.
/// </param>
/// <param name="Date1904">
/// The workbook's date system (§10.1): <see langword="true"/> for the 1904 system,
/// <see langword="false"/> for 1900 with its leap bug.
/// </param>
/// <param name="FormatCode">
/// The code this program was compiled from, verbatim — the first component of the §5 cache key, so
/// it is a property of the key like <paramref name="Diagnostics"/> and safe to cache beside it.
/// </param>
/// <remarks>
/// <para><paramref name="Diagnostics"/> is a deterministic function of the compile cache key, so it
/// is complete, immutable and safe to cache: a cache hit returns the same list and loses nothing.
/// The caller reports it exactly once per distinct key per conversion — see
/// <see cref="FormatDiagnostic"/>.</para>
/// <para><b>Why the date system rides on the program.</b> §10.1's serial mapping is a different
/// function under each system, and <see cref="INumberFormatEngine.Format"/> takes only the value
/// and the program — so the program has to carry it. It is already the third component of §5's
/// cache key, so this stores nothing new and cannot disagree with the key that produced it.</para>
/// <para><b><paramref name="FormatCode"/> is carried because a per-occurrence diagnostic needs
/// it.</b> §5's declaration of this record does not list it, and every compile-time diagnostic can
/// fill its own <c>'{code}'</c> hole from <c>Compile</c>'s argument — but W2105 rides on
/// <see cref="FormatResult"/> (§5's carrier table), its published template quotes the code, and
/// <see cref="INumberFormatEngine.Format"/> receives only a value and this program. Without the
/// code here the module could not supply the hole's value, and §1 consequence 3 requires the hole
/// values to travel from this module unformatted. So the field is the smallest addition that lets
/// §6 rule 4 emit its own published wording; FS-02 §5's code block carries it too.</para>
/// </remarks>
public sealed record CompiledFormat(
    FormatSection[] Sections,
    bool HasConditions,
    int TextSectionIndex,
    IReadOnlyList<FormatDiagnostic> Diagnostics,
    bool Date1904,
    string FormatCode)
{
    /// <summary><see cref="TextSectionIndex"/> when the code has no text section.</summary>
    public const int NoTextSection = -1;

    /// <summary>
    /// Whether the workbook is a strict one, whose calendar is §10.1 rule 8's. Carried for the reason
    /// <see cref="Date1904"/> is.
    /// </summary>
    public bool StrictDates { get; init; }

    /// <summary>Whether the code is <c>General</c> and nothing else, or empty, which is the same (§3).</summary>
    internal bool IsGeneral => FormatCode.Length == 0 || FormatCode.Equals(BuiltInFormatCodes.General, StringComparison.OrdinalIgnoreCase);
}
