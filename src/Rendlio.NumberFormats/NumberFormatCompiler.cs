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

        if (formatCode.Length == 0)
        {
            return GeneralProgram(formatCode, culture, date1904, []);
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
            scans[index] = FormatSectionScanner.Scan(texts[index], culture, palette, regional, index == 0 ? null : scans[0]);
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
                scans[index].Names ?? culture,
                scans[index].Color,
                build.TwelveHour,
                build.Kind == SectionKind.Elapsed && date1904)
            {
                Numerals = scans[index].Numerals,
                Calendar = scans[index].Calendar,
                FullGeneral = scans[index].FullGeneral,
                NamesLocale = scans[index].Culture is not null,
                IsPlainGeneral = build.Tokens is [GeneralToken]
                    && !scans[index].Quoted
                    && !scans[index].WritesLocaleOrCalendar,
                IsBareText = texts[index] is "@" || texts[index].Equals("General", StringComparison.OrdinalIgnoreCase),
            };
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
    /// without one. Excel loads no code with two of them; the index names the first.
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

        if (hasGeneral && (hasDigit || hasDate
            || items.Exists(static item => item.Kind is ScanKind.Slash or ScanKind.Exponent or ScanKind.DecimalPoint)
            || items.FindAll(static item => item.Kind == ScanKind.General).Count > 1))
        {
            // Excel refuses to load any of these. A `%` it loads, and prints as it stands.
            build.Failure = "General mixed with a digit, a date, a point or a second General";
            return build;
        }

        // Step 3 classifies a section carrying a date field Date or Elapsed — unless it is the
        // positional text section, which is Text whatever else it holds. That classification is what
        // these three rejections rest on, so they ask for it rather than for the field: §4's readings
        // of `/` and `.` below are about the character next to a date field and hold either way.
        bool dateSection = hasDate && !positional;

        if (dateSection && (hasDigit || items.Exists(static item => item.Kind == ScanKind.Literal && item.Ch != 0)))
        {
            // Excel refuses to load a digit beside a date field, a placeholder or a literal one.
            build.Failure = "digit placeholder in a date section";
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
                build.Failure = "more than one exponent marker in a section";
                return build;
            }

            exponent = index;
        }

        if (exponent >= 0 && dateSection)
        {
            build.Failure = "exponent marker in a date section";
            return build;
        }

        if (exponent >= 0 && fractionSlash >= 0)
        {
            build.Failure = "exponent marker in a fraction section";
            return build;
        }

        if ((exponent >= 0 && MoreThanOneRun(items, exponent))
            || (fractionSlash >= 0 && MoreThanOneRun(items, fractionSlash)))
        {
            build.Failure = "digits after the exponent or the denominator";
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
        if (fractionSlash >= 0 && decimalPoint >= 0)
        {
            // Excel refuses `0.0 ?/?`, and prints `#. ?/?` with the digits in the wrong places.
            build.Failure = "decimal point in a fraction section";
            return build;
        }

        DigitZone[] zones = Zones(items, fractionSlash, exponent, decimalPoint);

        for (int index = 0; index < items.Count; index++)
        {
            if (items[index].Kind != ScanKind.FixedDenominator)
            {
                continue;
            }

            if (fractionSlash < 0
                && !dateSection
                && decimalPoint < 0
                && items.FindAll(static item => item.Kind == ScanKind.Slash).Count == 1
                && items.FindIndex(static item => item.Kind == ScanKind.Literal && item.Ch != 0) is >= 0 and int first
                && first < index)
            {
                // `24/7` has no placeholder, so it is a literal. Excel refuses `/5` and `1/2/3`.
                items[index] = new ScanItem { Kind = ScanKind.Literal, Text = items[index].Text };
                continue;
            }

            if (fractionSlash < 0 || index < fractionSlash)
            {
                build.Failure = "literal digits outside a fraction denominator";
                return build;
            }

            if (items[index].Length > NumberFormatLimits.LargestFixedDenominator)
            {
                build.Failure = "a fixed denominator above 32768";
                return build;
            }
        }

        bool[] scaling = ScalingCommas(items, decimalPoint, exponent);
        if (fractionSlash >= 0 && Array.Exists(scaling, static comma => comma))
        {
            // Excel prints no number for `# ?/?,`, only a cell full of `#`.
            build.Failure = "a comma behind a fraction";
            return build;
        }

        build.Tokens = Emit(items, zones, scaling, decimalPoint, fractionSlash, ExpDigits(items, zones));
        DisambiguateMonthMinute(build.Tokens);
        build.TwelveHour = Array.Exists(
            build.Tokens,
            static token => token is DateToken { Field: DateField.AmPm or DateField.ApShort });
        build.Kind = Classify(items, fractionSlash, exponent, hasDigit || decimalPoint >= 0, hasGeneral, positional);
        build.Number = build.Kind is SectionKind.Number or SectionKind.Scientific or SectionKind.Fraction
            ? Spec(items, zones, scaling, fractionSlash)
            : null;

        if (build.Kind == SectionKind.Elapsed && !CountsDown(build.Tokens))
        {
            // Excel loads `d [h]` and `[m]:h` and prints numbers that are no time at all (`1 660`).
            build.Failure = "elapsed field after or beside a larger one";
            return build;
        }

        if (build.Kind == SectionKind.Scientific
            && build.Number is { IntPlaceholders: 0, FracPlaceholders: 0 })
        {
            build.Failure = "scientific section with no mantissa digit";
        }

        return build;
    }

    /// <summary>
    /// Whether an elapsed section reads downwards: its bracketed field first among the time fields, one
    /// of them, and no larger time field after it (§10.5). A year, a month or a day may stand after it.
    /// </summary>
    private static bool CountsDown(FormatToken[] tokens)
    {
        int elapsed = 0;
        bool before = false;
        foreach (FormatToken token in tokens)
        {
            if (token is not DateToken date)
            {
                continue;
            }

            switch (date.Field)
            {
                case DateField.ElapsedHour or DateField.ElapsedMinute or DateField.ElapsedSecond:
                    if (elapsed != 0 || before)
                    {
                        return false;
                    }

                    elapsed = date.Field == DateField.ElapsedHour ? 3 : date.Field == DateField.ElapsedMinute ? 2 : 1;
                    break;

                case DateField.Hour or DateField.AmPm or DateField.ApShort:
                    return false;

                case DateField.Minute when elapsed is 1 or 2:
                    return false;

                case DateField.Second when elapsed == 1:
                    return false;

                default:
                    before |= elapsed == 0;
                    break;
            }
        }

        return true;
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
                // algorithm has no reading of.
                failure = "more than one fraction separator in a section";
                return -1;
            }

            found = index;
        }

        return found;
    }

    private static DigitZone[] Zones(List<ScanItem> items, int fractionSlash, int exponent, int decimalPoint)
    {
        var zones = new DigitZone[items.Count];
        int numeratorStart = items.Count;
        if (fractionSlash >= 0)
        {
            // The numerator is the run of placeholders before the slash, with or without a literal
            // between them; anything further left is §9's integer part.
            numeratorStart = fractionSlash;
            while (items[numeratorStart - 1].Kind != ScanKind.Digit)
            {
                numeratorStart--;
            }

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
    /// §4's scaling commas: the ones right behind the last digit placeholder, and the ones right
    /// before the decimal point behind an integer placeholder. Each divides by 1000, whatever follows
    /// it — <c>#,##0,"K"</c> and <c>0.0,,"M"</c> are the usual spellings.
    /// </summary>
    /// <remarks>
    /// In a scientific section no comma scales. A comma before a digit the code writes itself
    /// (<c>0,5</c>) groups.
    /// </remarks>
    private static bool[] ScalingCommas(List<ScanItem> items, int decimalPoint, int exponent)
    {
        bool[] scaling = new bool[items.Count];
        if (exponent >= 0)
        {
            return scaling;
        }

        Mark(items.FindLastIndex(static item => item.Kind == ScanKind.Digit));
        if (decimalPoint > 0)
        {
            int comma = decimalPoint;
            while (comma > 0 && items[comma - 1].Kind == ScanKind.Comma)
            {
                comma--;
            }

            if (comma > 0 && items[comma - 1].Kind == ScanKind.Digit)
            {
                Mark(comma - 1);
            }
        }

        return scaling;

        void Mark(int digit)
        {
            if (digit < 0)
            {
                return;
            }

            int end = digit + 1;
            while (end < items.Count && items[end].Kind == ScanKind.Comma)
            {
                end++;
            }

            if (end < items.Count && items[end].Kind == ScanKind.Literal && items[end].Ch != 0)
            {
                return;
            }

            for (int index = digit + 1; index < end; index++)
            {
                scaling[index] = true;
            }
        }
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
        int firstDigit = items.FindIndex(static item => item.Kind == ScanKind.Digit);
        int lastDigit = items.FindLastIndex(static item => item.Kind == ScanKind.Digit);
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
                    // Between the first and the last placeholder a comma is never printed: it groups
                    // the integer digits, and means nothing among the others.
                    if (!scaling[index]
                        && !(index > firstDigit && firstDigit >= 0 && (index < lastDigit || Groups(items, index))))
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
                    // §9 rule 2 prints a fixed denominator unreduced, 0.26 under `# ?/16` is 4/16, and the renderer in
                    // the section's numerals.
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
    /// Whether the digits behind a slash or an exponent marker are more than one run. Excel prints the
    /// rest of them in its own way (<c># ?/? 0</c>, <c>0.0E+0.0</c>, <c># ?/03</c>), and none of the
    /// spellings means anything.
    /// </summary>
    private static bool MoreThanOneRun(List<ScanItem> items, int after)
    {
        bool ended = false;
        bool seen = false;
        for (int index = after + 1; index < items.Count; index++)
        {
            bool digit = items[index].Kind is ScanKind.Digit or ScanKind.FixedDenominator;
            if ((digit && ended) || (seen && items[index].Kind == ScanKind.Literal && items[index].Ch != 0))
            {
                return true;
            }

            ended |= seen && !digit;
            seen |= digit;
        }

        return false;
    }

    /// <summary>Whether a comma stands before a digit the code writes itself, as in <c>0,5</c>.</summary>
    private static bool Groups(List<ScanItem> items, int comma) =>
        comma + 1 < items.Count && items[comma + 1].Kind == ScanKind.Literal && items[comma + 1].Ch != 0;

    /// <summary>
    /// §4: a comma groups when an integer placeholder stands right behind it and another one somewhere
    /// before it. <c>#, ##0</c> does not group, and prints its blank without the comma.
    /// </summary>
    private static bool IsGrouping(List<ScanItem> items, DigitZone[] zones, int comma)
    {
        bool before = false;
        for (int index = 0; index < comma; index++)
        {
            before |= items[index].Kind == ScanKind.Digit && zones[index] == DigitZone.Whole;
        }

        return before && comma + 1 < items.Count
            && ((items[comma + 1].Kind == ScanKind.Digit && zones[comma + 1] == DigitZone.Whole) || Groups(items, comma));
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
        // TextSectionIndex points at is always SectionKind.Text, whatever else it carries.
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
    /// §10.3: whether an <c>m</c> or <c>mm</c> is the month or the minute. It is the minute when an
    /// hour or a second stands before it with no minute shown since, whatever else stands between, and
    /// when a second is the next field. Runs of 3 or more are always month names.
    /// </summary>
    private static void DisambiguateMonthMinute(FormatToken[] tokens)
    {
        bool open = false;
        int previous = -1;
        for (int index = 0; index < tokens.Length; index++)
        {
            if (tokens[index] is not DateToken date)
            {
                continue;
            }

            switch (date.Field)
            {
                case DateField.Hour or DateField.ElapsedHour:
                    open = true;
                    break;

                case DateField.MonthNum when open:
                    tokens[index] = new DateToken(DateField.Minute, date.Length);
                    open = false;
                    break;

                case DateField.Second or DateField.ElapsedSecond:
                    if (previous >= 0 && tokens[previous] is DateToken { Field: DateField.MonthNum } month
                        && date.Field == DateField.Second)
                    {
                        tokens[previous] = new DateToken(DateField.Minute, month.Length);
                        open = false;
                    }
                    else if (previous < 0
                        || tokens[previous] is not DateToken { Field: DateField.Minute or DateField.ElapsedMinute })
                    {
                        open = true;
                    }

                    break;

                default:
                    break;
            }

            previous = index;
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
