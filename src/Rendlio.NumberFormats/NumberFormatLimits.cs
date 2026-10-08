namespace Rendlio.NumberFormats;

/// <summary>
/// The quantitative limits FS-02 owns. Both are registered as FS-02-owned rows in FS-12 §5's
/// canonical limit registry — that is where an operator looks a limit up; this module defines and
/// enforces it.
/// </summary>
/// <remarks>
/// <para><b>Neither takes a <c>RENDLIO_MAX_*</c> override, and that is a ruling rather than an
/// omission.</b> Raising the 255-unit cap on one machine would make the same workbook render
/// differently there than elsewhere (FS-00 §3 R4), and the cache capacity is output-neutral, so an
/// override would change nothing observable. FS-12 §5 carries the full reasoning. Consequently
/// nothing in this module reads the environment; <c>Fs02SeamContractTests</c> pins that.</para>
/// <para>These are <see langword="const"/> rather than fields of an options record on purpose:
/// FS-12 §5 states the two FS-02 limits are not <c>ResourceLimits</c> fields, so wiring one is an
/// FS-12 edit and a Feature work item, never a silent addition.</para>
/// </remarks>
public static class NumberFormatLimits
{
    /// <summary>
    /// The longest format code the engine compiles, in UTF-16 code units (§4 "Hostile limits").
    /// A longer code is rejected with <see cref="NumberFormatWarnings.FormatCodeTooLong"/> and the
    /// compiled General program is substituted.
    /// </summary>
    public const int FormatCodeLengthLimit = 255;

    /// <summary>
    /// How many compiled programs one engine instance memoises before evicting (§5 "Caching").
    /// Hostile files can carry thousands of distinct custom formats; eviction is silent and
    /// output-neutral.
    /// </summary>
    public const int CompiledFormatCacheCapacity = 10_000;

    /// <summary>
    /// The most sections a format code may carry (§3). A fifth section is a grammar violation:
    /// <see cref="NumberFormatWarnings.InvalidFormatCode"/> and the General fallback.
    /// </summary>
    public const int SectionLimit = 4;

    /// <summary>
    /// The most fractional-second digits a subsecond token can display (§4's <c>s.0</c> row).
    /// A longer run clamps to this with <see cref="NumberFormatWarnings.SubSecondClamped"/>.
    /// </summary>
    public const int SubSecondDigitLimit = 3;

    /// <summary>
    /// How many characters §11's <c>General</c> algorithm may spend on the value: digits plus the
    /// decimal point, with the exponent part counted in on the scientific branch.
    /// </summary>
    /// <remarks>
    /// <para><b>The minus sign of a negative value sits outside this budget, and that exclusion is
    /// an assumption rather than a measurement.</b> §11's opening sentence states it and FS-02
    /// <b>OPEN-4</b> is the open decision that owns it — together with the behaviour at boundary
    /// values such as <c>99999999999.5</c>. The oracle probe belongs to <b>RE-34</b>
    /// (<c>NUM/general-edge</c>); until it lands, this module ships §11's text verbatim, which is
    /// the documented fallback and not a claim about Excel. <c>NUM/general-11char</c>'s README
    /// carries the same citation against the fixture case that observes the exclusion.</para>
    /// <para>Unlike the two hostile limits above this is an algorithm parameter, not an operator
    /// limit: it has no FS-12 §5 row, because changing it would change what a faithful conversion
    /// prints rather than what a hostile file may cost.</para>
    /// </remarks>
    public const int GeneralCharacterBudget = 11;

    /// <summary>
    /// How many entries the legacy indexed palette handed to
    /// <see cref="INumberFormatEngine.Compile"/> holds — indices 0–55, the range a
    /// <c>[ColorN]</c> modifier can name (§14). FS-01 §6.7.1 publishes exactly this many.
    /// </summary>
    public const int LegacyPaletteSize = 56;

    /// <summary>
    /// How much of a format code a caller puts in a compile-time diagnostic's
    /// <c>ReportLocation</c> (see <see cref="FormatDiagnostic"/>). Pinned here so every caller
    /// renders the same string for the same code.
    /// </summary>
    public const int DiagnosticCodeExcerptLength = 64;
}
