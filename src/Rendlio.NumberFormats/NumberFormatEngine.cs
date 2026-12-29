namespace Rendlio.NumberFormats;

/// <summary>
/// The FS-02 format engine. One instance per conversion: the §5 compile memo lives on the instance
/// because the palette it resolved <c>[ColorN]</c> against is workbook-constant.
/// </summary>
/// <remarks>
/// <para>Thread-safe and free of ambient state. <see cref="Compile"/> is a memoised pure function
/// and <see cref="Format"/> reads only its arguments, so layout may call one instance from every
/// render thread.</para>
/// <para><b>Value rendering now lands across the whole FS-02 front.</b> This engine implements
/// compilation in full — every section kind, every compile-time
/// diagnostic — plus §6's section selection (<see cref="SectionSelector"/>) and every one of §2's
/// five value kinds: §13's booleans, error literals and blanks, §12's text sections, §11's
/// <c>General</c> (which is also the program §5 step 6 substitutes for a rejected code), §7 step
/// 11's literal-only sections, §7 steps 1–10's plain numeric ones
/// (<see cref="NumberSectionRenderer"/>), §8's scientific ones
/// (<see cref="ScientificSectionRenderer"/>), §9's fractions
/// (<see cref="FractionSectionRenderer"/>) and §10 in full — its date sections (§10.1–§10.4) and
/// its elapsed ones (§10.5–§10.6, <see cref="ElapsedRenderer"/>). No numeric
/// <see cref="SectionKind"/> is staged any longer, and as of the front's closing work item the
/// staging scaffolding is gone with them: no throw in this module says a renderer has not landed,
/// and <c>Fs02BatteryAuditTests.No_staging_stub_remains_in_the_number_formats_module</c> is what
/// keeps it that way — it greps the module's source, so a reintroduced stub fails on the PR rather
/// than waiting for a call site that does not exist yet. What the dispatch below still carries is
/// an <see cref="InvalidOperationException"/> default arm, which says the opposite thing — not
/// "this kind is not written yet" but "§6 cannot select this kind at all". That distinction is the
/// whole of RE-309: the defect was a reachable arm describing staged work that had already
/// landed.</para>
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
        IReadOnlyList<uint> palette)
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

        var key = new CompiledFormatKey(formatCode, culture.Bcp47, date1904);
        return _cache.TryGet(key, out CompiledFormat cached)
            ? cached
            : _cache.Add(key, NumberFormatCompiler.Compile(formatCode, culture, date1904, palette, _regional));
    }

    /// <inheritdoc/>
    public FormatResult Format(in CellValue value, CompiledFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);

        return value.Kind switch
        {
            // §13, and §2's table says the same: an empty segment list, class Blank. Neither
            // consults the format code, so a literal-only section shows nothing on an empty cell —
            // what is absent is the value, and the section's literals are not a substitute for it.
            CellValueKind.Blank => Bypass([], ValueClass.Blank),

            // §13: the invariant literal, format code ignored entirely. "Entirely" reaches the
            // colour modifier too, which is why this path never looks at a section — §14 puts the
            // *selected* section's colour in the result, and here no section is selected.
            CellValueKind.Boolean =>
                Bypass(Run(value.Boolean ? TrueLiteral : FalseLiteral), ValueClass.Boolean),

            CellValueKind.Error => Bypass(Run(ErrorText(value)), ValueClass.Error),

            CellValueKind.Text => FormatText(value, format),

            CellValueKind.Number => FormatNumber(value, format),

            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                value.Kind,
                "FS-02 §2 admits five value kinds and this is not one of them."),
        };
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
            // nothing else. No section is selected, so §14 has no colour to put in the result.
            return new FormatResult(
                Run(text),
                ColorOverride: null,
                ValueClass.Text,
                NumericHashEligible: false,
                Diagnostics: []);
        }

        FormatSection section = format.Sections[format.TextSectionIndex];
        return new FormatResult(
            Segments(section, value, value.Number),
            section.Color,
            ValueClass.Text,
            // §17 rule 1: text is never hashed — it clips or spills per FS-03.
            NumericHashEligible: false,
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

        if (EverySectionIsText(format))
        {
            // §3 and §12 rule 4: only text sections exist, so the number is converted to its
            // General string (§11) and that string substitutes each `@`. §6 is not consulted — it
            // would be selecting among sections this program does not have. Class Text, which §17
            // rule 1 then never hashes and FS-03 left-aligns under general alignment.
            if (format.TextSectionIndex == CompiledFormat.NoTextSection)
            {
                // Unreachable through Compile: §3 makes a section carrying `@` a text section, so a
                // program with no numeric section has one, and §3's positional fourth section is
                // never a program's only section. Stated because the alternative is an index of −1.
                throw new InvalidOperationException(
                    "A program with no numeric section carries a text section (FS-02 §3).");
            }

            FormatSection text = format.Sections[format.TextSectionIndex];
            return new FormatResult(
                Segments(text, value, value.Number),
                text.Color,
                ValueClass.Text,
                NumericHashEligible: false,
                Diagnostics: []);
        }

        SectionSelection selection = SectionSelector.Select(value.Number, format);
        if (selection.Section is not FormatSection section)
        {
            // §6 step 1.4: every section carried a condition and none matched.
            return NoConditionalSectionMatched(value.Number, format);
        }

        // Both of these take `selection.Value`, not `value.Number`, for the reason every kind below
        // does: §6 step 2.2 hands the negative branch of a two-or-more-section code `|v|` and
        // requires the section to supply its own sign, so `[h]:mm;[Red]-[h]:mm` — the ordinary way
        // to spell a negative duration — must reach §10.2 step 2 as a positive value. Rendering the
        // cell's own value here instead would fire §10.5 rule 4 on a section §6 already negated for:
        // a hash fill and a W2106 under 1900, and a minus printed twice under 1904.
        if (section.Kind == SectionKind.Date)
        {
            // §10 renders the whole section itself — serial decomposition and the token walk — so it
            // returns a FormatResult rather than segments for the switch below.
            return DateRenderer.Render(selection.Value, section, format.Date1904);
        }

        if (section.Kind == SectionKind.Elapsed)
        {
            return ElapsedRenderer.Render(selection.Value, section);
        }

        IReadOnlyList<OutSegment> segments = section.Kind switch
        {
            SectionKind.LiteralOnly or SectionKind.General => Segments(section, value, selection.Value),
            SectionKind.Number => NumberSectionRenderer.Render(selection.Value, section),
            SectionKind.Scientific => ScientificSectionRenderer.Render(selection.Value, section),
            SectionKind.Fraction => FractionSectionRenderer.Render(selection.Value, section),
            // No section kind reaches here at all. Every kind with a renderer returns above — §11's
            // General, §7 step 11's literal-only section, §7 steps 1–10's plain numeric one, §8's
            // scientific one, §9's fraction, and §10's date and elapsed ones through their early
            // returns — and Text is not a kind §6 can select: §3 removes text sections from the
            // positional list, every one of them (SectionSelector.IsPositional), so no walk of that
            // list yields one. The last path in was the reading under which only the FIRST left the
            // list, which sent `0;@;@` on a negative here — RE-309, fixed. The arm therefore says
            // "§6 cannot select this kind", not "this kind is staged": the staged throw it used to
            // raise went with the front's closing work item, and the exception type that throw used
            // is what the closing audit now greps this module's source for.
            _ => throw new InvalidOperationException(
                $"FS-02 §6 selects no {section.Kind} section; this engine renders every kind it can select."),
        };

        return new FormatResult(
            segments,
            section.Color,
            // §2's biconditional: a number is class Date exactly when the applied section is a date
            // or elapsed section, so no kind rendered here leaves it anything but a Number — and §1
            // makes every Number rendering hash-eligible, literals included (§17 rule 1). For
            // General that is also what §11's closing note relies on: the full-width string here,
            // then §17's hash rule downstream if the column cannot hold it.
            ValueClass.Number,
            NumericHashEligible: true,
            Diagnostics: []);
    }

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
    /// rule 4 renders it through the first — OPEN-6, shipped as §3's words.</para>
    /// </remarks>
    private static bool EverySectionIsText(CompiledFormat format) =>
        SectionSelector.NumericSectionCount(format) == 0;

    /// <summary>
    /// §6 step 1.4's outcome: the hash fill, its W2105, and the two flags the step names.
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
                    // §6 step 1.4 grades no NUM feature: the code rendered no occurrence of one, and
                    // the W2105 warning is this path's whole report entry (§1 consequence 1).
                    Status: null,
                    // §1 consequence 3: the hole values, unformatted and in the order the published
                    // template prints them — the double, then the code the workbook wrote.
                    [value, format.FormatCode]),
            ]);

    /// <summary>
    /// A rendering that bypasses the format code — §2's three kinds that do (§13). No section is
    /// selected, so there is no colour to override with, and §17 rule 1 hashes none of them.
    /// </summary>
    private static FormatResult Bypass(List<OutSegment> segments, ValueClass valueClass) =>
        new(segments, ColorOverride: null, valueClass, NumericHashEligible: false, Diagnostics: []);

    /// <summary>
    /// One glyph run, or none at all for the empty string — §18's canonical form has no empty
    /// <see cref="OutText"/> in it.
    /// </summary>
    private static List<OutSegment> Run(string text) =>
        text.Length == 0 ? [] : [new OutText(text)];

    /// <summary>
    /// The three section kinds whose output is a walk of the token stream, with no digit
    /// placeholders to assign to: §7 step 11's literal-only section, which shows no value at all;
    /// §11's <c>General</c>, whose one token renders the whole value at its position (§4's
    /// <c>General</c> row); and §12's text section, where each <c>@</c> emits the value in full.
    /// </summary>
    /// <remarks>
    /// <para>Adjacent glyph runs are coalesced so the segment list is already in §18's canonical
    /// form — the General string and an <c>@</c> substitution coalesce with the literals around them
    /// like any other run, so <c>"["General"]"</c> and <c>"--"@"--"</c> are each one segment. Fills
    /// and skips break a run because layout resolves them by width (§17).</para>
    /// <para>The value is §6's, not the cell's: a <c>General;General</c> code hands its second
    /// section <c>|v|</c> like any other two-section code (§6 step 2.2), so §11 renders what
    /// selection chose.</para>
    /// </remarks>
    /// <param name="section">The selected section.</param>
    /// <param name="value">The cell, which is what an <c>@</c> emits (§12 rule 2).</param>
    /// <param name="numeric">
    /// The number <c>General</c> renders — §6's, not the cell's, and they differ: §6 step 2.2 hands
    /// the second section <c>|v|</c>. On §12 rule 4's route §6 is not consulted and this is the
    /// cell's own number, which is the value rule 4 says each <c>@</c> substitutes.
    /// </param>
    private static List<OutSegment> Segments(FormatSection section, in CellValue value, double numeric)
    {
        var writer = new OutSegmentWriter();
        string? general = null;

        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case LiteralToken literal:
                    writer.Append(literal.Text);
                    break;

                case GeneralToken when value.Kind == CellValueKind.Number:
                    // §4 gives `General` a position, and §12 rule 2's reading of a repeated `@` is
                    // the same one here: a second occurrence emits the value again. Rendered once
                    // per section because §11 is a pure function of the value and the culture.
                    writer.Append(general ??= GeneralString.Render(numeric, section.Culture));
                    break;

                case TextAtToken:
                    // §12 rule 2 for a text value, §12 rule 4 for a number under a text-only code:
                    // each `@` emits the value in full, and for a number the value IS its General
                    // string. Rule 4 and §4's `General` row therefore agree here by construction —
                    // one render, shared with the token above.
                    writer.Append(value.Kind == CellValueKind.Text
                        ? value.Text!
                        : general ??= GeneralString.Render(numeric, section.Culture));
                    break;

                case DecimalPointToken:
                    writer.Append(section.Culture.DecimalSep);
                    break;

                case PercentToken:
                    // §4: a `%` emits the literal at its position. Its ×100 has nothing to scale
                    // here, because a literal-only section shows no value at all — and a General
                    // section carrying one is rejected at compile time (§5 step 6).
                    writer.Append('%');
                    break;

                case FillToken fill:
                    writer.Break(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    break;

                // §12 rule 2 closes the list: a text section shows its literals and its `@`
                // substitutions, so a token that would have rendered a value has no value of its
                // own to render and emits nothing. Reachable only through §3's positional fourth
                // section, which is a text section whatever else it carries — the shape the
                // compiler already assigns to OPEN-6, and which this ships rather than guesses at.
                // A `General` token on a text value lands here for the same reason: §11 is a
                // numeric algorithm and has no reading of one.
                case DigitToken or DateToken or ExponentToken or FractionSlashToken or GeneralToken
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
