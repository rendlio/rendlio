namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §5's compilation: grammar → <see cref="CompiledFormat"/>. Pure, so the §5 memo is a memo
/// and not a cache of side effects.
/// </summary>
/// <remarks>
/// The six steps §5 numbers are all here, in order: split the sections (§3), tokenize each (§4),
/// classify the section kinds, run §10.3's <c>m</c>/<c>mm</c> disambiguation, precompute the
/// <see cref="NumberSpec"/>, and validate — substituting the compiled General program and recording
/// a diagnostic on any violation.
/// </remarks>
internal static class NumberFormatCompiler
{
    /// <summary>Compiles a format code. Total over any UTF-16 input.</summary>
    /// <param name="formatCode">The format code.</param>
    /// <param name="culture">The engine culture.</param>
    /// <param name="date1904">The workbook's date system.</param>
    /// <param name="palette">The 56-entry legacy palette.</param>
    /// <param name="regional">The machine whose system formats §15 rule 2 prints, or null.</param>
    /// <returns>The program, with its compile-time diagnostics.</returns>
    internal static CompiledFormat Compile(
        string formatCode,
        CultureSpec culture,
        bool date1904,
        IReadOnlyList<uint> palette,
        RegionalComposition? regional = null)
    {
        if (formatCode.Length > NumberFormatLimits.FormatCodeLengthLimit)
        {
            // §4's hostile limit. Checked before tokenizing, so a megabyte of format code costs one
            // length read. The template takes no argument, and deliberately: echoing an
            // arbitrarily long rejected code into a warning message is its own denial of service.
            return Rejected(formatCode, culture, date1904, new FormatDiagnostic(
                DiagnosticKind.FormatCodeTooLong,
                NumberFormatWarnings.FormatCodeTooLong,
                Status: null,
                MessageArgs: []));
        }

        List<string> texts = FormatCodeSections.Split(formatCode);
        if (texts.Count > NumberFormatLimits.SectionLimit)
        {
            return Invalid(
                formatCode,
                culture,
                date1904,
                FormattableString.Invariant($"{texts.Count} sections, at most 4 are allowed"));
        }

        var scans = new SectionScan[texts.Count];
        for (int index = 0; index < texts.Count; index++)
        {
            scans[index] = FormatSectionScanner.Scan(texts[index], culture, palette, regional);
            if (scans[index].Failure is string failure)
            {
                return Invalid(formatCode, culture, date1904, failure);
            }
        }

        // §4's hostile limits paragraph: at most one condition on each of sections 1–2 (the
        // tokenizer enforces the "at most one"), and a condition on section 3 or later is invalid.
        for (int index = 2; index < scans.Length; index++)
        {
            if (scans[index].Condition is not null)
            {
                return Invalid(
                    formatCode,
                    culture,
                    date1904,
                    FormattableString.Invariant($"condition on section {index + 1}"));
            }
        }

        int textSectionIndex = TextSectionIndex(scans);
        var sections = new FormatSection[texts.Count];
        var diagnostics = new List<FormatDiagnostic>();
        for (int index = 0; index < texts.Count; index++)
        {
            SectionBuild build = Resolve(scans[index], positional: index == textSectionIndex);
            if (build.Failure is string failure)
            {
                return Invalid(formatCode, culture, date1904, failure);
            }

            diagnostics.AddRange(scans[index].Diagnostics);
            sections[index] = new FormatSection(
                scans[index].Condition,
                build.Kind,
                build.Tokens,
                build.Number,
                scans[index].Culture ?? culture,
                scans[index].Color,
                build.TwelveHour,
                build.Kind == SectionKind.Elapsed && date1904);
        }

        return new CompiledFormat(
            sections,
            Array.Exists(scans, static scan => scan.Condition is not null),
            textSectionIndex,
            diagnostics,
            date1904,
            formatCode);
    }

    /// <summary>
    /// §5 step 6's substitute: a program whose single token is a <see cref="GeneralToken"/>.
    /// </summary>
    /// <param name="formatCode">
    /// The rejected code, carried verbatim on <see cref="CompiledFormat.FormatCode"/>. The
    /// substitute renders <c>General</c>, but it is still the program that code compiled to, and a
    /// per-occurrence diagnostic quoting the code has to quote the one the workbook wrote.
    /// </param>
    /// <param name="culture">The engine culture.</param>
    /// <param name="date1904">The workbook's date system, carried on the program (§5 cache key).</param>
    /// <param name="diagnostics">The rejection diagnostics, or none for a code that spelled <c>General</c>.</param>
    /// <returns>The program.</returns>
    internal static CompiledFormat GeneralProgram(
        string formatCode,
        CultureSpec culture,
        bool date1904,
        IReadOnlyList<FormatDiagnostic> diagnostics) =>
        new(
            [
                new FormatSection(
                    Condition: null,
                    SectionKind.General,
                    [GeneralToken.Instance],
                    Number: null,
                    culture,
                    Color: null,
                    TwelveHour: false,
                    Elapsed1904Negatable: false),
            ],
            HasConditions: false,
            CompiledFormat.NoTextSection,
            diagnostics,
            date1904,
            formatCode);

    private static CompiledFormat Rejected(
        string formatCode,
        CultureSpec culture,
        bool date1904,
        FormatDiagnostic diagnostic) =>
        GeneralProgram(formatCode, culture, date1904, [diagnostic]);

    /// <summary>
    /// §5 step 6's rejection. The substituted program carries <em>only</em> this diagnostic: the
    /// W2102/W2107/W2108 decisions the tokenizer recorded describe sections that are not in the
    /// program, and reporting a dropped era token against a code that was rejected whole would
    /// name a fidelity loss that never happened.
    /// </summary>
    private static CompiledFormat Invalid(
        string formatCode,
        CultureSpec culture,
        bool date1904,
        string reason) =>
        Rejected(formatCode, culture, date1904, new FormatDiagnostic(
            DiagnosticKind.InvalidFormatCode,
            NumberFormatWarnings.InvalidFormatCode,
            // §5 step 6: an invalid format code is not an occurrence of any NUM feature, so there is
            // nothing to grade `approximated`, and grading the substituted General program — which
            // renders faithfully on its own terms — would be false.
            Status: null,
            [formatCode, reason]));

    /// <summary>
    /// §3's text section: the first section carrying <c>@</c>, and otherwise the fourth of four
    /// sections, which §3's count table and §12 rule 2's <c>;;;"hidden"</c> both make a text section
    /// without one. Multiple text sections and mixed orderings are <b>OPEN-6</b>; the index names
    /// the first, which is the only one §12 rule 1's "no text section" test needs.
    /// </summary>
    private static int TextSectionIndex(SectionScan[] scans)
    {
        for (int index = 0; index < scans.Length; index++)
        {
            if (scans[index].Items.Exists(static item => item.Kind == ScanKind.TextAt))
            {
                return index;
            }
        }

        return scans.Length == NumberFormatLimits.SectionLimit
            ? NumberFormatLimits.SectionLimit - 1
            : CompiledFormat.NoTextSection;
    }

    private static SectionBuild Resolve(SectionScan scan, bool positional)
    {
        var build = new SectionBuild();
        List<ScanItem> items = scan.Items;

        bool hasDate = items.Exists(static item => item.Kind == ScanKind.Date);
        bool hasDigit = items.Exists(static item => item.Kind == ScanKind.Digit);
        bool hasText = items.Exists(static item => item.Kind == ScanKind.TextAt);
        bool hasGeneral = items.Exists(static item => item.Kind == ScanKind.General);

        if (hasText && (hasDigit || hasDate))
        {
            build.Failure = "@ mixed with digit or date tokens";
            return build;
        }

        if (hasGeneral && (hasDigit || hasDate || items.Exists(static item =>
            item.Kind is ScanKind.Slash or ScanKind.Exponent or ScanKind.Percent)))
        {
            // §4 gives General a position inside a section, so literals may surround it; mixing it
            // with a token that renders or scales the value is a code §11's algorithm has no reading
            // of. Rejecting it reports the loss, which keeping one of the two readings silently
            // would not. `%` is on the list because §7 step 3 makes it a value-scaling token, and a
            // General section carries no NumberSpec for a PercentCount to live in — which is what
            // would leave §11 with a percent it cannot honour. OPEN-15 carries the probe.
            build.Failure = "General mixed with a digit, date or percent token";
            return build;
        }

        // Step 3 classifies a section carrying a date field Date or Elapsed — unless it is the
        // positional text section, which is Text whatever else it holds. That classification is what
        // these three rejections rest on, so they ask for it rather than for the field: §4's readings
        // of `/` and `.` below are about the character next to a date field and hold either way.
        bool dateSection = hasDate && !positional;

        if (hasDigit && dateSection)
        {
            // §10 renders date fields, literals, fills, skips and a percent; a `0`, `#` or `?` has no
            // rendering there, and §7, whose token it is, never runs on this section. §4 already rejects
            // a bare `5` beside a date field — "literal digits outside a fraction denominator", below,
            // because the slash it would need is a literal here — so rejecting the placeholder
            // spelling is the reading that agrees with the one §4 spells out rather than a new rule.
            // A placeholder in the *text* section is OPEN-6's, not this row's. OPEN-15 carries the
            // probe.
            build.Failure = "digit placeholder in a date section";
            return build;
        }

        if (dateSection && HasSecondSubSecond(items))
        {
            // §10.2 step 1 reads "subsecond token `.0..000` → 10⁻ⁿ s" and §10.6 "when a subsecond
            // token is present": one field per section, and the §5 model has one displayed unit for
            // the whole section to round at. Two fields ask it to round at two units at once —
            // `ss.0-ss.000` rounds the value at 10⁻¹ s and would then print three digits of it, and
            // `ss.000-ss.0` the reverse — so rendering either width loses the other with no W-code
            // to report it, which FS-00 §3 forbids. Rejecting reports the code instead, the same
            // shape as the second exponent marker above. OPEN-15 carries the probe.
            build.Failure = "more than one subsecond field in a section";
            return build;
        }

        int fractionSlash = FractionSlash(items, hasDate, out string? slashFailure);
        if (slashFailure is not null)
        {
            build.Failure = slashFailure;
            return build;
        }

        int exponent = -1;
        for (int index = 0; index < items.Count; index++)
        {
            if (items[index].Kind != ScanKind.Exponent)
            {
                continue;
            }

            if (exponent >= 0)
            {
                // §8 renders one mantissa and one exponent, and the §5 model has one slot for the
                // marker, so a second is a code that algorithm has no reading of. OPEN-15 carries
                // the probe for what Excel does with it.
                build.Failure = "more than one exponent marker in a section";
                return build;
            }

            exponent = index;
        }

        if (exponent >= 0 && dateSection)
        {
            // The same shape one rejection up, for §8's token: the section is Date or Elapsed, so §8
            // never runs on it — and §10 has no rendering rule for a marker whose whole meaning is
            // §8's. That leaves a token the compiled program can hold and nothing can render, the
            // same shape as the three rejections around this one. OPEN-15 carries the probe.
            build.Failure = "exponent marker in a date section";
            return build;
        }

        if (exponent >= 0 && fractionSlash >= 0)
        {
            // §5 step 3 classifies a section carrying both a fraction slash and an exponent marker
            // as a fraction, and §9 has no exponent anywhere in its six steps — so the marker is a
            // token that section's algorithm has no reading of, exactly like the second marker
            // above. Rejecting it reports the code; compiling it would leave §9 emitting a token it
            // cannot place. OPEN-15 carries the probe.
            build.Failure = "exponent marker in a fraction section";
            return build;
        }

        // §4 scopes the decimal point to "the numeric body", and a date section has none: its `.`
        // is a literal. §18 row 27 is what makes this observable rather than cosmetic —
        // `[$-407]dddd, d. mmmm yyyy` prints `Sonntag, 1. Januar 2023`, and de-DE's DecimalSep is a
        // comma, so a `.` read as the decimal point would print `1,` there. §10.6's `ss.00` is
        // untouched: the tokenizer folds that `.` into the subsecond field before this runs.
        int decimalPoint = hasDate
            ? -1
            : items.FindIndex(static item => item.Kind == ScanKind.DecimalPoint);
        DigitZone[] zones = Zones(items, fractionSlash, exponent, decimalPoint);

        if (fractionSlash >= 0 && decimalPoint >= 0 && IntegerDigitAfter(items, zones, decimalPoint))
        {
            // §9 has no decimal point anywhere in its six steps either — the same one-slot argument
            // as the exponent marker above, one step further out. `Zones` splits on the point only
            // on its no-slash arm, so a digit here is an *integer* placeholder standing to the right
            // of the separator, and §7 step 6's right-to-left assignment then spreads the integer
            // digits across it: `0.0 ?/?` on 2.5 would print `0.2 1/2` and `#,##0.00 ?/?` on 1234.5
            // `1,2.34 1/2` — a wrong value with no W21xx code to report it, which FS-00 §3 forbids.
            // Rejecting it reports the code. The trigger is the misplaced integer placeholder, not
            // the point itself: `#. ?/?`, `.?/?` and `?.?/?` put no integer digit right of it, keep
            // their value and keep compiling. OPEN-15 carries the probe.
            build.Failure = "digit placeholder after a decimal point in a fraction section";
            return build;
        }

        for (int index = 0; index < items.Count; index++)
        {
            if (items[index].Kind != ScanKind.FixedDenominator)
            {
                continue;
            }

            if (fractionSlash < 0 || index < fractionSlash)
            {
                // §4 has no row for the digits 1–9; §9's `?/16` is the only place they are legal.
                build.Failure = "literal digits outside a fraction denominator";
                return build;
            }
        }

        bool[] scaling = ScalingCommas(items);
        build.Tokens = Emit(items, zones, scaling, decimalPoint, fractionSlash, ExpDigits(items, zones));
        DisambiguateMonthMinute(build.Tokens);
        build.TwelveHour = Array.Exists(
            build.Tokens,
            static token => token is DateToken { Field: DateField.AmPm or DateField.ApShort });
        build.Kind = Classify(items, fractionSlash, exponent, hasDigit, hasGeneral, positional);
        build.Number = build.Kind is SectionKind.Number or SectionKind.Scientific or SectionKind.Fraction
            ? Spec(items, zones, scaling, fractionSlash)
            : null;

        if (build.Kind == SectionKind.Elapsed && Array.Exists(build.Tokens, IsCalendarField))
        {
            // §10.5 rule 6. Rule 1's first elapsed token absorbs every unit above its own, so a
            // year, month, day-of-month or weekday token asks to display days the section has
            // already counted into its hours, minutes or seconds — the same value twice, with no
            // W21xx code that says so, which FS-00 §3 forbids. It is checked after
            // DisambiguateMonthMinute so an `m` run is judged as the field §10.3 made it: the `mm`
            // of `[h]:mm` is minutes and stays, and the `mm` of `[s]:mm` is a month and does not.
            // OPEN-22 carries the probe for what Excel prints.
            build.Failure = "calendar date field in an elapsed section";
            return build;
        }

        if (build.Kind == SectionKind.Scientific && build.Number!.IntPlaceholders == 0)
        {
            // §8 step 3 is `exp = i × floor(e0 / i)` with `i = IntPlaceholders`, so a scientific
            // section with no mantissa integer placeholder — `E+0`, `.0E+0` — is a program that
            // algorithm cannot execute at all rather than one it renders oddly. Rejecting it here
            // reports the code; leaving it compiled would hand §8 a zero divisor. OPEN-15 covers it.
            build.Failure = "scientific section with no mantissa integer placeholder";
        }

        return build;
    }

    /// <summary>
    /// Whether a token names a day on a calendar rather than a length of time (§10.5 rule 6). The
    /// hour, minute, second and subsecond fields are deliberately absent: those are the units
    /// §10.5 rules 2 and 5 render modulo their parent.
    /// </summary>
    private static bool IsCalendarField(FormatToken token) =>
        token is DateToken
        {
            Field: DateField.Year
                or DateField.MonthNum
                or DateField.MonthAbbr
                or DateField.MonthFull
                or DateField.MonthInitial
                or DateField.DayNum
                or DateField.DayAbbr
                or DateField.DayFull,
        };

    /// <summary>
    /// Whether the section carries a second §10.6 subsecond field. Any second one counts, equal
    /// width included: §10.2 step 1 names one, and which of two Excel would honour is unmeasured
    /// either way (OPEN-15).
    /// </summary>
    private static bool HasSecondSubSecond(List<ScanItem> items)
    {
        bool seen = false;
        foreach (ScanItem item in items)
        {
            if (item.Kind != ScanKind.Date || item.Field != DateField.SubSecond)
            {
                continue;
            }

            if (seen)
            {
                return true;
            }

            seen = true;
        }

        return false;
    }

    /// <summary>
    /// §4: a <c>/</c> is a fraction separator in a numeric section with digit placeholders on both
    /// sides, and a literal in a date section or anywhere else. A fixed denominator (§9's
    /// <c>?/16</c>) counts as the right-hand side, which is why literal digits are admitted there.
    /// </summary>
    private static int FractionSlash(List<ScanItem> items, bool hasDate, out string? failure)
    {
        failure = null;
        if (hasDate)
        {
            return -1;
        }

        int found = -1;
        for (int index = 0; index < items.Count; index++)
        {
            if (items[index].Kind != ScanKind.Slash)
            {
                continue;
            }

            bool digitsBefore = false;
            for (int before = 0; before < index; before++)
            {
                digitsBefore |= items[before].Kind == ScanKind.Digit;
            }

            bool digitsAfter = false;
            for (int after = index + 1; after < items.Count; after++)
            {
                digitsAfter |= items[after].Kind is ScanKind.Digit or ScanKind.FixedDenominator;
            }

            if (!digitsBefore || !digitsAfter)
            {
                continue;
            }

            if (found >= 0)
            {
                // §9 approximates one fraction per section; a second separator is a code its
                // algorithm has no reading of. OPEN-15 carries the probe.
                failure = "more than one fraction separator in a section";
                return -1;
            }

            found = index;
        }

        return found;
    }

    /// <summary>
    /// Whether a <see cref="DigitZone.Whole"/> — <em>integer</em> — digit placeholder sits to the
    /// right of the section's decimal point. Only a fraction section can produce one:
    /// <see cref="Zones"/> reads <paramref name="decimalPoint"/> on its no-slash arm only.
    /// </summary>
    private static bool IntegerDigitAfter(List<ScanItem> items, DigitZone[] zones, int decimalPoint)
    {
        for (int index = decimalPoint + 1; index < items.Count; index++)
        {
            if (items[index].Kind == ScanKind.Digit && zones[index] == DigitZone.Whole)
            {
                return true;
            }
        }

        return false;
    }

    private static DigitZone[] Zones(List<ScanItem> items, int fractionSlash, int exponent, int decimalPoint)
    {
        var zones = new DigitZone[items.Count];
        int numeratorStart = items.Count;
        if (fractionSlash >= 0)
        {
            // The numerator is the run of placeholders touching the slash; anything further left,
            // separated by at least one other token, is §9's integer part.
            numeratorStart = fractionSlash;
            while (numeratorStart > 0 && items[numeratorStart - 1].Kind == ScanKind.Digit)
            {
                numeratorStart--;
            }
        }

        for (int index = 0; index < items.Count; index++)
        {
            if (items[index].Kind != ScanKind.Digit)
            {
                continue;
            }

            zones[index] = fractionSlash >= 0
                ? index > fractionSlash
                    ? DigitZone.FracDen
                    : index >= numeratorStart ? DigitZone.FracNum : DigitZone.Whole
                : exponent >= 0 && index > exponent
                    ? DigitZone.Exp
                    : decimalPoint >= 0 && index > decimalPoint ? DigitZone.Frac : DigitZone.Whole;
        }

        return zones;
    }

    /// <summary>
    /// §4's trailing-comma scaling: the run of commas immediately after the section's last digit
    /// placeholder, when the run is followed by <c>.</c>, an exponent marker, <c>%</c>, <c>/</c> or
    /// the section end. Every other comma is grouping or a literal.
    /// </summary>
    /// <remarks>
    /// §4 writes "immediately after the <b>last integer</b> digit placeholder", but §18 row 16 is
    /// normative and Excel-verified — <c>12345678</c> under <c>0.0,,</c> is <c>12.3</c>, so the
    /// commas after a <em>fraction</em> placeholder scale too. Measuring the run from the last digit
    /// placeholder of either zone is the only reading under which both statements hold. Which
    /// trailing commas Excel really scales — <c>#,##0, "K"</c> and <c>0,.0</c> are the two the two
    /// readings disagree about — is <b>OPEN-14</b>; §4's terminator list ships meanwhile.
    /// </remarks>
    private static bool[] ScalingCommas(List<ScanItem> items)
    {
        bool[] scaling = new bool[items.Count];
        int lastDigit = items.FindLastIndex(static item => item.Kind == ScanKind.Digit);
        if (lastDigit < 0)
        {
            return scaling;
        }

        int end = lastDigit + 1;
        while (end < items.Count && items[end].Kind == ScanKind.Comma)
        {
            end++;
        }

        if (end == lastDigit + 1)
        {
            return scaling;
        }

        bool terminated = end == items.Count
            || items[end].Kind is ScanKind.DecimalPoint or ScanKind.Exponent or ScanKind.Percent or ScanKind.Slash;
        if (!terminated)
        {
            return scaling;
        }

        for (int index = lastDigit + 1; index < end; index++)
        {
            scaling[index] = true;
        }

        return scaling;
    }

    private static int ExpDigits(List<ScanItem> items, DigitZone[] zones)
    {
        int count = 0;
        for (int index = 0; index < items.Count; index++)
        {
            if (items[index].Kind == ScanKind.Digit && zones[index] == DigitZone.Exp)
            {
                count++;
            }
        }

        return count;
    }

    private static FormatToken[] Emit(
        List<ScanItem> items,
        DigitZone[] zones,
        bool[] scaling,
        int decimalPoint,
        int fractionSlash,
        int expDigits)
    {
        var tokens = new List<FormatToken>(items.Count);
        for (int index = 0; index < items.Count; index++)
        {
            ScanItem item = items[index];
            switch (item.Kind)
            {
                case ScanKind.Digit:
                    tokens.Add(new DigitToken(item.Ch, zones[index]));
                    break;

                case ScanKind.DecimalPoint:
                    // Only the first `.` is the decimal point; later ones are literals (§4).
                    tokens.Add(index == decimalPoint ? DecimalPointToken.Instance : new LiteralToken("."));
                    break;

                case ScanKind.Comma:
                    if (!scaling[index] && !IsGrouping(items, zones, index))
                    {
                        tokens.Add(new LiteralToken(","));
                    }

                    break;

                case ScanKind.Percent:
                    tokens.Add(PercentToken.Instance);
                    break;

                case ScanKind.Exponent:
                    tokens.Add(new ExponentToken(item.AlwaysSign, item.Ch, expDigits));
                    break;

                case ScanKind.Slash:
                    tokens.Add(index == fractionSlash ? FractionSlashToken.Instance : new LiteralToken("/"));
                    break;

                case ScanKind.TextAt:
                    tokens.Add(TextAtToken.Instance);
                    break;

                case ScanKind.General:
                    tokens.Add(GeneralToken.Instance);
                    break;

                case ScanKind.Fill:
                    tokens.Add(new FillToken(item.Ch));
                    break;

                case ScanKind.Skip:
                    tokens.Add(new SkipToken(item.Ch));
                    break;

                case ScanKind.Date:
                    tokens.Add(new DateToken(item.Field, item.Length));
                    break;

                case ScanKind.FixedDenominator:
                    // §9 rule 2 prints a fixed denominator as written — 0.26 under `# ?/16` is 4/16.
                    tokens.Add(new LiteralToken(item.Text));
                    break;

                case ScanKind.Literal:
                    tokens.Add(new LiteralToken(item.Text));
                    break;

                default:
                    throw new InvalidOperationException(
                        FormattableString.Invariant($"Unhandled scan kind {item.Kind}."));
            }
        }

        return [.. tokens];
    }

    /// <summary>
    /// §4: a comma between integer digit placeholders enables grouping and emits nothing. "Between"
    /// is read as "some integer placeholder before it and some after", not as immediate adjacency,
    /// so <c>#, ##0</c> groups — the literal reading of the row.
    /// </summary>
    private static bool IsGrouping(List<ScanItem> items, DigitZone[] zones, int comma)
    {
        bool before = false;
        for (int index = 0; index < comma; index++)
        {
            before |= items[index].Kind == ScanKind.Digit && zones[index] == DigitZone.Whole;
        }

        bool after = false;
        for (int index = comma + 1; index < items.Count; index++)
        {
            after |= items[index].Kind == ScanKind.Digit && zones[index] == DigitZone.Whole;
        }

        return before && after;
    }

    private static NumberSpec Spec(List<ScanItem> items, DigitZone[] zones, bool[] scaling, int fractionSlash)
    {
        int whole = 0;
        int frac = 0;
        int exp = 0;
        int numerator = 0;
        int denominator = 0;
        int percent = 0;
        int scale = 0;
        bool grouping = false;
        bool zeroForced = false;
        int? fixedDenominator = null;

        for (int index = 0; index < items.Count; index++)
        {
            ScanItem item = items[index];
            switch (item.Kind)
            {
                case ScanKind.Digit:
                    switch (zones[index])
                    {
                        case DigitZone.Whole:
                            whole++;
                            break;
                        case DigitZone.Frac:
                            frac++;
                            break;
                        case DigitZone.Exp:
                            exp++;
                            break;
                        case DigitZone.FracNum:
                            numerator++;
                            zeroForced |= item.Ch == '0';
                            break;
                        default:
                            denominator++;
                            zeroForced |= item.Ch == '0';
                            break;
                    }

                    break;

                case ScanKind.Percent:
                    percent++;
                    break;

                case ScanKind.Comma:
                    if (scaling[index])
                    {
                        scale++;
                    }
                    else
                    {
                        grouping |= IsGrouping(items, zones, index);
                    }

                    break;

                case ScanKind.FixedDenominator:
                    fixedDenominator = item.Length;
                    break;

                default:
                    break;
            }
        }

        FractionSpec? fraction = fractionSlash < 0
            ? null
            : new FractionSpec(numerator, denominator, fixedDenominator, whole > 0, zeroForced);

        return new NumberSpec(whole, frac, grouping, scale, percent, exp, fraction);
    }

    private static SectionKind Classify(
        List<ScanItem> items,
        int fractionSlash,
        int exponent,
        bool hasDigit,
        bool hasGeneral,
        bool positional)
    {
        // §3's count table makes the fourth of four sections the text section even without an `@`,
        // which is what §12 rule 2's `;;;"hidden"` relies on — so the section CompiledFormat's
        // TextSectionIndex points at is always SectionKind.Text, whatever else it carries. A fourth
        // section holding placeholders is OPEN-6's territory; it is still the text section.
        if (positional || items.Exists(static item => item.Kind == ScanKind.TextAt))
        {
            return SectionKind.Text;
        }

        bool elapsed = false;
        bool date = false;
        foreach (ScanItem item in items)
        {
            if (item.Kind != ScanKind.Date)
            {
                continue;
            }

            date = true;
            elapsed |= item.Field
                is DateField.ElapsedHour or DateField.ElapsedMinute or DateField.ElapsedSecond;
        }

        if (elapsed)
        {
            return SectionKind.Elapsed;
        }

        if (date)
        {
            return SectionKind.Date;
        }

        if (fractionSlash >= 0)
        {
            return SectionKind.Fraction;
        }

        if (exponent >= 0)
        {
            return SectionKind.Scientific;
        }

        if (hasGeneral)
        {
            return SectionKind.General;
        }

        return hasDigit ? SectionKind.Number : SectionKind.LiteralOnly;
    }

    /// <summary>
    /// §10.3's disambiguation pass, exactly as numbered. An <c>m</c> run of length 1–2 is minutes
    /// iff the nearest date-field token before it is an hour token, or the nearest date-field token
    /// after it is a seconds token. Runs of 3 or more are always month names, and <c>[m]</c>/
    /// <c>[mm]</c> are always elapsed minutes, so neither reaches this pass.
    /// </summary>
    /// <remarks>
    /// Every decision is taken against the fields as tokenized and applied afterwards, so a rewrite
    /// cannot change what a later run sees — §10.3 lists the tokens first and then decides. The
    /// before-rule counts elapsed hours (<c>[h]</c>, <c>[hh]</c>) and the after-rule does not count
    /// elapsed seconds: that asymmetry is §10.3's, printed in rule 2, not a transcription slip.
    /// </remarks>
    private static void DisambiguateMonthMinute(FormatToken[] tokens)
    {
        var positions = new List<int>();
        var fields = new List<DateField>();
        for (int index = 0; index < tokens.Length; index++)
        {
            if (tokens[index] is DateToken date)
            {
                positions.Add(index);
                fields.Add(date.Field);
            }
        }

        for (int order = 0; order < positions.Count; order++)
        {
            if (fields[order] != DateField.MonthNum)
            {
                continue;
            }

            bool afterHour = order > 0
                && fields[order - 1] is DateField.Hour or DateField.ElapsedHour;
            bool beforeSecond = order + 1 < positions.Count
                && fields[order + 1] is DateField.Second or DateField.SubSecond;
            if (!afterHour && !beforeSecond)
            {
                continue;
            }

            var month = (DateToken)tokens[positions[order]];
            tokens[positions[order]] = new DateToken(DateField.Minute, month.Length);
        }
    }

    private sealed class SectionBuild
    {
        internal FormatToken[] Tokens { get; set; } = [];

        internal NumberSpec? Number { get; set; }

        internal SectionKind Kind { get; set; }

        internal bool TwelveHour { get; set; }

        internal string? Failure { get; set; }
    }
}
