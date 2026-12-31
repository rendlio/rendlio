namespace Rendlio.NumberFormats;

/// <summary>
/// The FS-02 format engine. One instance per conversion: the §5 compile memo lives on the instance
/// because the palette it resolved <c>[ColorN]</c> against is workbook-constant.
/// </summary>
/// <remarks>
/// <para>Thread-safe and free of ambient state. <see cref="Compile"/> is a memoised pure function
/// and <see cref="Format"/> reads only its arguments, so layout may call one instance from every
/// render thread.</para>
/// </remarks>
public sealed class NumberFormatEngine : INumberFormatEngine
{
    /// <summary>
    /// §13's boolean literals. Constants rather than a culture lookup because §13 says "invariant,
    /// never localised": these are the two strings, in every culture the engine can be given.
    /// </summary>
    private const string TrueLiteral = "TRUE";

    /// <inheritdoc cref="TrueLiteral"/>
    private const string FalseLiteral = "FALSE";

    private readonly CompiledFormatCache _cache;
    private readonly RegionalComposition? _regional;

    /// <summary>Creates an engine with FS-02 §5's cache capacity.</summary>
    public NumberFormatEngine()
        : this(regional: null)
    {
    }

    /// <summary>
    /// Creates an engine for one machine's regional settings: <c>[$-F800]</c> and <c>[$-F400]</c>
    /// print that machine's long date and time (FS-02 §15 rule 2).
    /// </summary>
    /// <param name="regional">
    /// <see cref="BuiltInFormatCodes.Compose"/>'s output, or <see langword="null"/> for the pinned
    /// <c>en-US</c> patterns.
    /// </param>
    public NumberFormatEngine(RegionalComposition? regional)
        : this(NumberFormatLimits.CompiledFormatCacheCapacity)
    {
        _regional = regional;
    }

    /// <summary>Creates an engine with a given memo capacity, for the cache's own tests.</summary>
    /// <param name="cacheCapacity">The entry cap.</param>
    internal NumberFormatEngine(int cacheCapacity)
    {
        _cache = new CompiledFormatCache(cacheCapacity);
    }

    /// <summary>How many programs the memo holds — the §5 capacity's observable side.</summary>
    internal int CacheCount => _cache.Count;

    /// <inheritdoc/>
    public CompiledFormat Compile(
        string formatCode,
        CultureSpec culture,
        bool date1904,
        IReadOnlyList<uint> palette,
        bool strictDates = false)
    {
        ArgumentNullException.ThrowIfNull(formatCode);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(palette);
        if (palette.Count != NumberFormatLimits.LegacyPaletteSize)
        {
            throw new ArgumentException(
                FormattableString.Invariant(
                    $"FS-02 §1 takes the resolved 56-entry legacy palette; got {palette.Count} entries."),
                nameof(palette));
        }

        var key = new CompiledFormatKey(formatCode, culture.Bcp47, date1904, strictDates);
        return _cache.TryGet(key, out CompiledFormat cached)
            ? cached
            : _cache.Add(
                key,
                NumberFormatCompiler.Compile(formatCode, culture, date1904, palette, _regional) with { StrictDates = strictDates });
    }

    /// <summary>
    /// What <c>General</c> writes in a column too narrow for the string <see cref="Format"/> gives: fewer decimals,
    /// then a scientific form with fewer digits (FS-02 §11).
    /// </summary>
    /// <param name="value">A finite number.</param>
    /// <param name="culture">The culture of the section.</param>
    /// <param name="characters">How many characters the column holds beside a minus; 0 for a column that holds none.</param>
    /// <returns>The string, or <see langword="null"/> for a number that prints as <c>#</c> there.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public static string? ShortenGeneral(double value, CultureSpec culture, int characters) =>
        GeneralString.Within(value, culture, characters);

    /// <inheritdoc/>
    public FormatResult Format(in CellValue value, CompiledFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);

        return value.Kind switch
        {
            // §13, and §2's table says the same: an empty segment list, class Blank. Neither
            // consults the format code, so a literal-only section shows nothing on an empty cell —
            // what is absent is the value, and the section's literals are not a substitute for it.
            CellValueKind.Blank => new FormatResult([], ColorOverride: null, ValueClass.Blank, NumericHashEligible: false, Diagnostics: []),

            CellValueKind.Boolean => FormatBoolean(value, format),

            CellValueKind.Error => Bypass(ErrorText(value), ValueClass.Error, color: null),

            CellValueKind.Text => FormatText(value, format),

            CellValueKind.Number => FormatNumber(value, format),

            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value.Kind,
                "FS-02 §2 admits five value kinds and this is not one of them."),
        };
    }

    /// <summary>
    /// §13: a boolean is its word, through the code's text section when there is one —
    /// <c>;;;</c> hides it and <c>0;-0;0;"= "@</c> prints <c>= TRUE</c>.
    /// </summary>
    private static FormatResult FormatBoolean(in CellValue value, CompiledFormat format)
    {
        string word = value.Boolean ? TrueLiteral : FalseLiteral;
        if (format.TextSectionIndex == CompiledFormat.NoTextSection)
        {
            return Bypass(word, ValueClass.Boolean, PlainGeneralColor(format));
        }

        FormatSection section = format.Sections[format.TextSectionIndex];
        return new FormatResult(
            Segments(section, word),
            section.Color,
            ValueClass.Boolean,
            NumericHashEligible: true,
            Diagnostics: []);
    }

    /// <summary>
    /// §13's canonical literal for an error value: the fourteen spelled kinds render their literal,
    /// and <see cref="ExcelError.Unknown"/> renders the source text FS-01 §4.3 preserved (W1018).
    /// </summary>
    /// <remarks>
    /// Both of the argument's failure shapes are resolved here rather than inside
    /// <see cref="ErrorLiterals"/>, because both are the caller's and this is the boundary. An
    /// out-of-enum <see cref="ExcelError"/> takes the same treatment
    /// <see cref="Format"/> gives an out-of-enum <see cref="CellValueKind"/> on this same argument:
    /// <see cref="ArgumentOutOfRangeException"/> naming it. The sibling enum getting a different
    /// exception type would be the inconsistency.
    /// </remarks>
    private static string ErrorText(in CellValue value)
    {
        if (!Enum.IsDefined(value.Error))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value.Error,
                "FS-01 §4.3 admits fifteen error kinds and this is not one of them.");
        }

        return value.Error == ExcelError.Unknown
            ? value.Text ?? throw new ArgumentException(
                "An Unknown error renders the source literal FS-01 §4.3 preserved, which arrives on "
                + "CellValue.Text (FS-02 §13). A null there is a caller that dropped it; "
                + "CellValue.ForError requires it for this kind.",
                nameof(value))
            : ErrorLiterals.Of(value.Error);
    }

    /// <summary>§12 rules 1–3: a text value takes the first text section, or renders verbatim.</summary>
    private static FormatResult FormatText(in CellValue value, CompiledFormat format)
    {
        string text = value.Text ?? throw new ArgumentException(
            "A Text value carries its characters on CellValue.Text (FS-02 §1); a null there is a "
            + "caller that dropped them. CellValue.ForText rejects it.",
            nameof(value));

        if (format.TextSectionIndex == CompiledFormat.NoTextSection)
        {
            // §12 rule 1: no text section, so the text is emitted verbatim — its own characters and
            // nothing else.
            return new FormatResult(
                Run(text),
                PlainGeneralColor(format),
                ValueClass.Text,
                NumericHashEligible: false,
                Diagnostics: []);
        }

        FormatSection section = format.Sections[format.TextSectionIndex];
        List<OutSegment> segments = Segments(section, text);
        return new FormatResult(
            segments,
            section.Color,
            ValueClass.Text,
            // §17 rule 1: text clips or spills per FS-03. Only one whose section says more than `@` or `General` is a
            // formatted value, and of those Excel prints none that is longer than 255 characters.
            NumericHashEligible: !section.IsBareText && FormatResult.IsTooLong(segments),
            Diagnostics: []);
    }

    /// <summary>§6 selection and §7–§11 rendering for a numeric value, plus §12 rule 4's route.</summary>
    private static FormatResult FormatNumber(in CellValue value, CompiledFormat format)
    {
        if (!double.IsFinite(value.Number))
        {
            // Not defensive scaffolding: §11's decimal15 has no expansion of NaN or ±∞, and neither
            // will §7–§10's. FS-01 §4.3 already guarantees a finite Number — a `<v>` that parses to
            // ±∞ takes that section's Text(raw) + W1019 path instead — so the guard belongs once, at
            // this module's boundary, rather than five times inside the renderers.
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value.Number,
                "A Number value must be finite: FS-01 §4.3 rejects a non-finite cached value before "
                + "it reaches this module, and FS-02 §7's decimal15 is defined for finite values only.");
        }

        double magnitude = Math.Abs(value.Number);
        if (EverySectionIsText(format))
        {
            // §12 rule 4: a code of text sections alone prints a number as General, without the
            // literals the text section writes: 5 under `"Qty: "@` is `5`. Nor does it take that
            // section's colour (§14).
            FormatSection text = format.Sections[format.TextSectionIndex];
            return new FormatResult(
                Run((value.Number < 0 ? "-" : string.Empty) + GeneralString.Render(magnitude, text.Culture)),
                ColorOverride: null,
                ValueClass.Text,
                NumericHashEligible: true,
                Diagnostics: []);
        }

        SectionSelection selection = SectionSelector.Select(value.Number, format);
        if (selection.Kind == SelectionKind.None)
        {
            return NoConditionalSectionMatched(value.Number, format);
        }

        if (selection.Section is not FormatSection section)
        {
            return Numeric(
                [new OutText(GeneralString.Render(magnitude, format.Sections[0].Culture))],
                selection.Minus,
                color: null);
        }

        bool isZero = false;
        List<OutSegment> segments;
        switch (section.Kind)
        {
            case SectionKind.Date or SectionKind.Elapsed:
                return DateRenderer.Render(value.Number, selection.Minus, section, format.Date1904, format.StrictDates);

            case SectionKind.LiteralOnly or SectionKind.General:
                segments = Segments(section, text: string.Empty, magnitude);
                break;

            case SectionKind.Number:
                segments = NumberSectionRenderer.Render(magnitude, section, out isZero);
                break;

            case SectionKind.Scientific:
                segments = ScientificSectionRenderer.Render(magnitude, section);
                break;

            case SectionKind.Fraction:
                segments = FractionSectionRenderer.Render(magnitude, section, out isZero);
                break;

            default:
                throw new InvalidOperationException(
                    $"FS-02 §6 selects no {section.Kind} section; §3 removes the text sections from its list.");
        }

        return Numeric(segments, selection.Minus && !isZero, section.Color);
    }

    /// <summary>A number's result: the minus before the whole section, class Number, and hash-eligible (§17).</summary>
    private static FormatResult Numeric(List<OutSegment> segments, bool minus, uint? color) => new(
        minus ? OutSegmentWriter.WithMinus(segments) : segments,
        color,
        ValueClass.Number,
        NumericHashEligible: true,
        Diagnostics: []);

    /// <summary>
    /// §3's "if only text sections exist": whether the program's positional numeric list is empty,
    /// which is what routes a number to §12 rule 4 rather than to §6.
    /// </summary>
    /// <remarks>
    /// <para>Every text section is removed, not just the one §12 selects — and that is exactly what
    /// §6's <c>k</c> counts, so this asks <see cref="SectionSelector.NumericSectionCount"/> rather
    /// than restating §3's removal rule a second time. The two questions stay distinct at their call
    /// sites: this one is §3's "if only text sections exist", which decides whether §6 runs at all,
    /// and the count is §6's own <c>k</c>. Stating the rule once is deliberate — the reading under
    /// which only the section at <see cref="CompiledFormat.TextSectionIndex"/> left the list is the
    /// defect this delegation closes, and it survived because the rule was written twice.</para>
    /// <para><c>"first"@;"second"@</c> is a text-only program holding two text sections, and §12
    /// rule 4 renders it through the first; Excel loads no such code.</para>
    /// </remarks>
    private static bool EverySectionIsText(CompiledFormat format) =>
        SectionSelector.NumericSectionCount(format) == 0;

    /// <summary>
    /// §6 rule 4's outcome: the hash fill, its W2105, and the two flags the step names.
    /// </summary>
    /// <remarks>
    /// <para>The colour override is <see langword="null"/> and that follows from §14 rather than
    /// being a choice: §14 puts "the selected section's colour" into
    /// <see cref="FormatResult.ColorOverride"/>, and this step selects no section — so a program
    /// whose every section carries a colour still has none to take. (§14's "fills and the <c>#</c>
    /// hash fill included" is about §17 rule 4's too-narrow hash, which replaces a rendering that
    /// did select a section.) What Excel prints for this path, colour included, is <b>OPEN-3</b>.</para>
    /// <para>The class is <see cref="ValueClass.Number"/> by §2's biconditional — no section was
    /// applied, so none was a date section — and the diagnostic is per-occurrence rather than
    /// compile-time because the value is what decides it (§5's carrier table).</para>
    /// </remarks>
    private static FormatResult NoConditionalSectionMatched(double value, CompiledFormat format) =>
        new(
            [new OutFill(SectionSelector.NoMatchFill)],
            ColorOverride: null,
            ValueClass.Number,
            NumericHashEligible: true,
            [
                new FormatDiagnostic(
                    DiagnosticKind.NoConditionalSectionMatched,
                    NumberFormatWarnings.NoConditionalSectionMatched,
                    // §6 rule 4 grades no NUM feature: the code rendered no occurrence of one, and
                    // the W2105 warning is this path's whole report entry (§1 consequence 1).
                    Status: null,
                    // §1 consequence 3: the hole values, unformatted and in the order the published
                    // template prints them — the double, then the code the workbook wrote.
                    [value, format.FormatCode]),
            ]);

    /// <summary>
    /// A boolean or an error that bypasses the format code (§13). Excel fills a column too narrow for
    /// one with <c>#</c>, as for a number (§17 rule 1).
    /// </summary>
    private static FormatResult Bypass(string word, ValueClass valueClass, uint? color) =>
        new(Run(word), color, valueClass, NumericHashEligible: true, Diagnostics: []);

    /// <summary>
    /// §14: the colour of a text or a boolean under a code without a text section. It is the first
    /// section's when that section is <c>General</c> and nothing else, and otherwise none.
    /// </summary>
    private static uint? PlainGeneralColor(CompiledFormat format) =>
        format.Sections[0] is { IsPlainGeneral: true } first ? first.Color : null;

    /// <summary>
    /// One glyph run, or none at all for the empty string — §18's canonical form has no empty
    /// <see cref="OutText"/> in it.
    /// </summary>
    private static List<OutSegment> Run(string text) =>
        text.Length == 0 ? [] : [new OutText(text)];

    /// <summary>
    /// A literal-only, <c>General</c> or text section: the literals as the code writes them, and the
    /// value at each <c>General</c> or <c>@</c>.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <param name="text">The characters of a text or a boolean.</param>
    /// <param name="magnitude">The number without its sign, when the value is one.</param>
    /// <returns>The segments, adjacent text coalesced.</returns>
    private static List<OutSegment> Segments(FormatSection section, string text, double magnitude = 0)
    {
        var writer = new OutSegmentWriter(section.Numerals);
        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case LiteralToken literal:
                    writer.Append(literal.Text);
                    break;

                case GeneralToken when section.Kind != SectionKind.Text:
                    writer.AppendGeneral(magnitude, section);
                    break;

                case GeneralToken or TextAtToken:
                    writer.Append(text);
                    break;

                case DecimalPointToken:
                    writer.Append(section.Culture.DecimalSep);
                    break;

                case PercentToken:
                    writer.Append('%');
                    break;

                case FillToken fill:
                    writer.Break(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    break;

                // The fourth of four sections is the text section whatever it carries (§3), and a
                // field that would show a number shows nothing of a text.
                case DigitToken or DateToken or ExponentToken or FractionSlashToken
                    when section.Kind == SectionKind.Text:
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {section.Kind} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies any value-rendering token into another kind, "
                        + "and step 6 rejects a General section mixed with one.");
            }
        }

        return writer.Complete();
    }
}
