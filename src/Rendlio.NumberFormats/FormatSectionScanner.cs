using System.Globalization;

namespace Rendlio.NumberFormats;

/// <summary>What the tokenizer matched at one position of a section.</summary>
/// <remarks>
/// Three of these are context-sensitive and become a public <see cref="FormatToken"/> only once the
/// whole section is known: a <see cref="Comma"/> is grouping, scaling or a literal (§4), a
/// <see cref="Slash"/> is a fraction separator or a literal (§4, §9), and a
/// <see cref="Digit"/>'s zone depends on where the decimal point, exponent marker and fraction
/// slash fell. That is why the tokenizer emits its own vocabulary and
/// <see cref="NumberFormatCompiler"/> resolves it, rather than emitting public tokens it would then
/// have to rewrite.
/// </remarks>
internal enum ScanKind
{
    /// <summary>A <c>0</c>, <c>#</c> or <c>?</c> placeholder.</summary>
    Digit,

    /// <summary>A <c>.</c>.</summary>
    DecimalPoint,

    /// <summary>A <c>,</c>.</summary>
    Comma,

    /// <summary>A <c>%</c>.</summary>
    Percent,

    /// <summary>
    /// An <c>E+</c>, <c>E-</c>, <c>e+</c> or <c>e-</c> marker. A small one is left in a section with a digit
    /// placeholder alone: in every other it is the year and a sign (§4).
    /// </summary>
    Exponent,

    /// <summary>A <c>/</c>.</summary>
    Slash,

    /// <summary>An <c>@</c>.</summary>
    TextAt,

    /// <summary>A <c>General</c> keyword, in any letter case.</summary>
    General,

    /// <summary>Characters to emit verbatim.</summary>
    Literal,

    /// <summary>A <c>*x</c> fill.</summary>
    Fill,

    /// <summary>A <c>_x</c> skip.</summary>
    Skip,

    /// <summary>A date or time field run.</summary>
    Date,

    /// <summary>Literal digits after a <c>/</c> — a fraction's fixed denominator (§9).</summary>
    FixedDenominator,

    /// <summary>A <c>g</c>, <c>gg</c> or <c>ggg</c>: the era's name (§4).</summary>
    EraName,

    /// <summary>An <c>e</c> or <c>ee</c>: the year of the era (§4).</summary>
    EraYear,
}

/// <summary>One token the tokenizer matched.</summary>
internal sealed record ScanItem
{
    /// <summary>What was matched.</summary>
    internal required ScanKind Kind { get; init; }

    /// <summary>
    /// The placeholder, fill or skip character; for a literal, the digit <c>1</c>–<c>9</c> the code
    /// writes unquoted, or zero.
    /// </summary>
    internal char Ch { get; init; }

    /// <summary>The literal text, or a fixed denominator's digits.</summary>
    internal string Text { get; init; } = string.Empty;

    /// <summary>A date run's effective width, or a fixed denominator's value.</summary>
    internal int Length { get; init; }

    /// <summary>Which date field, when <see cref="Kind"/> is <see cref="ScanKind.Date"/>.</summary>
    internal DateField Field { get; init; }

    /// <summary>Whether an exponent marker always emits its sign — <c>E+</c> rather than <c>E-</c>.</summary>
    internal bool AlwaysSign { get; init; }
}

/// <summary>Everything the tokenizer learned about one section.</summary>
internal sealed class SectionScan
{
    /// <summary>
    /// The code's first section, or null in that section itself. The locale of its <c>[$…]</c> is the locale of
    /// every section, and a later <c>[$…]</c> prints its currency and nothing else (§15).
    /// </summary>
    internal SectionScan? First { get; init; }

    /// <summary>The tokens, in source order.</summary>
    internal List<ScanItem> Items { get; } = [];

    /// <summary>Diagnostics for decisions the section survives — W2102, W2107, W2108.</summary>
    internal List<FormatDiagnostic> Diagnostics { get; } = [];

    /// <summary>
    /// Why the section is not a legal one, or null. The first violation wins: §5 step 6 substitutes
    /// the General program for the whole code, so a second reason would never be acted on.
    /// </summary>
    internal string? Failure { get; set; }

    /// <summary>The section's condition modifier, or null.</summary>
    internal SectionCondition? Condition { get; set; }

    /// <summary>The section's colour modifier resolved to <c>0xRRGGBBAA</c> (§14), or null.</summary>
    internal uint? Color { get; set; }

    /// <summary>The culture selected by the first section's <c>[$…-LCID]</c> modifier, or null (§15).</summary>
    internal CultureSpec? Culture { get; set; }

    /// <summary>The culture the section prints with: that one, with the names of its calendar (§10.7), or null.</summary>
    internal CultureSpec? Names { get; set; }

    /// <summary>Whether a <c>[$…]</c> modifier was read, with a locale in it or without: it settles the calendar (§10.7).</summary>
    internal bool HasTag { get; set; }

    /// <summary>The numeral shape in an LCID's high byte (§15 rule 1), or 0.</summary>
    internal int Shape { get; set; }

    /// <summary>The digit of the section's <c>[DBNumN]</c> (§4), or null.</summary>
    internal int? Modifier { get; set; }

    /// <summary>The calendar in an LCID's third byte (§15 rule 1), or 0.</summary>
    internal int CalendarId { get; set; }

    /// <summary>Whether <c>B2</c> asks for the Muslim calendar, in this section alone (§10.7).</summary>
    internal bool Muslim { get; set; }

    /// <summary>Whether the tag says Chinese and neither a country nor the traditional script.</summary>
    internal bool Neutral { get; set; }

    /// <summary>Whether the tag is Taiwan's own, and not only one that takes its names from there.</summary>
    internal bool Taiwan { get; set; }

    /// <summary>Whether the tag asks for 元 in place of an era's first year: <c>x-gannen</c>.</summary>
    internal bool Gannen { get; set; }

    /// <summary>The numerals the section prints instead of 0–9, or null.</summary>
    internal NumeralShape? Numerals { get; set; }

    /// <summary>The calendar the section's days are named in (§10.7).</summary>
    internal DateCalendar Calendar { get; set; }

    /// <summary>Whether <c>General</c> writes each digit of the number (§4).</summary>
    internal bool FullGeneral { get; set; }

    /// <summary>Whether the section writes a quoted literal, an empty one included.</summary>
    internal bool Quoted { get; set; }

    /// <summary>
    /// Whether the section writes a <c>[$…]</c>, whatever it names, or a calendar, <c>B1</c> or
    /// <c>B2</c>. Neither has to leave a token behind.
    /// </summary>
    internal bool WritesLocaleOrCalendar { get; set; }

    /// <summary>The system format the section asks for (§15 rule 2), or null.</summary>
    internal SystemFormat? System { get; set; }
}

/// <summary>§15 rule 2's two system formats.</summary>
internal enum SystemFormat
{
    /// <summary>The machine's long date: <c>[$-F800]</c> and <c>[$-x-sysdate]</c>.</summary>
    LongDate,

    /// <summary>The machine's time: <c>[$-F400]</c> and <c>[$-x-systime]</c>.</summary>
    Time,
}

/// <summary>
/// FS-02 §5 step 2: tokenizes one section per §4's table, longest match, left to right.
/// </summary>
/// <remarks>
/// <para>Date letters, <c>General</c> and the bracketed words match in any letter case, and a character
/// no token claims is a literal: both as Excel reads a file (§4). What Excel refuses to load — a bare
/// <c>E</c> or <c>N</c> among them — is a malformed code (W2101 → General).</para>
/// <para>Total over arbitrary UTF-16, lone surrogates included: every position either matches a
/// token or sets <see cref="SectionScan.Failure"/>, and nothing here indexes past the end or
/// decodes a code point.</para>
/// </remarks>
internal static class FormatSectionScanner
{
    private const string GeneralKeyword = "General";
    private const string AmPmToken = "AM/PM";
    private const string ApToken = "A/P";
    private const string DbNumPrefix = "DBNum";
    private const string ColorPrefix = "COLOR";

    /// <summary>
    /// §15 rule 1's low 16 bits. An LCID above this carries a numeral shape and a calendar in its high ones.
    /// </summary>
    private const int LocaleIdMask = 0xFFFF;

    /// <summary>§15 rule 2's system long date.</summary>
    private const int SystemLongDateLocaleId = 0xF800;

    /// <summary>§15 rule 2's system time.</summary>
    private const int SystemTimeLocaleId = 0xF400;

    /// <summary>The characters a composed code may write as literals without quotes (§16.4).</summary>
    /// <remarks>
    /// Every character no token claims is a literal (§4); this shorter set is what
    /// <see cref="RegionalComposer"/> leaves unquoted, because none of it can ever become a field.
    /// </remarks>
    internal const string UnquotedLiterals = "$+-():! ^&'~{}<>=";

    /// <summary>
    /// The letters that are no literals: Excel refuses to load <c>E</c> and <c>N</c>, and folds the
    /// accented ones onto them or onto a date letter.
    /// </summary>
    internal const string RefusedLetters = "EeNnÈÉÊËèéêëÑñÐðÝýÿȘșŠš";

    /// <summary>
    /// The long date an <c>en-US</c> machine prints for <c>[$-F800]</c> and <c>[$-x-sysdate]</c>
    /// (§15 rule 2).
    /// </summary>
    /// <remarks>
    /// Excel prints the machine's own long date here, whatever pattern stands beside the modifier:
    /// a file that says <c>[$-F800]dddd, mmmm dd, yyyy</c> prints <c>Sunday, January 1, 2023</c>.
    /// This is that date for a machine left at its <c>en-US</c> settings; a regional profile
    /// supplies another machine's.
    /// </remarks>
    internal const string SystemLongDatePattern = "dddd, mmmm d, yyyy";

    /// <summary>The time an <c>en-US</c> machine prints for <c>[$-F400]</c> and <c>[$-x-systime]</c>.</summary>
    internal const string SystemTimePattern = "h:mm:ss AM/PM";

    private const string SystemLongDateName = "x-sysdate";
    private const string SystemTimeName = "x-systime";
    private const string PrivateUse = "x-";
    private const string FirstYearTag = "-x-gannen";
    private const int DefaultCalendar = 0x80;

    // The machine's own locale, under three names.
    private const int UserDefaultLocaleId = 0x0400;
    private const int SystemDefaultLocaleId = 0x0800;
    private const int CustomDefaultLocaleId = 0x0C00;

    // `zh` alone takes its names from Taiwan and its numerals from China; in the traditional script both are Taiwan's.
    private const string TaiwanTag = "zh-TW";
    private const int TaiwanLocaleId = 0x0404;
    private const int NeutralChineseLocaleId = 0x0004;

    /// <summary>Tokenizes a section.</summary>
    /// <param name="section">The section text, escapes and quotes in place.</param>
    /// <param name="engineCulture">
    /// The engine culture, which a <c>[$…-LCID]</c> miss falls back to and names in its warning
    /// (§15 rule 3).
    /// </param>
    /// <param name="palette">The 56-entry legacy palette, for <c>[ColorN]</c> (§14).</param>
    /// <param name="regional">The machine whose system formats §15 rule 2 prints, or null for the pinned ones.</param>
    /// <param name="first">The code's first section, or null when this is the one.</param>
    /// <returns>The scan.</returns>
    internal static SectionScan Scan(
        string section,
        CultureSpec engineCulture,
        IReadOnlyList<uint> palette,
        RegionalComposition? regional = null,
        SectionScan? first = null)
    {
        SectionScan scan = Tokenize(section, engineCulture, palette, first);
        ResolveSignedYears(scan.Items);
        Resolve(scan, engineCulture);
        if (scan.Items.Count == 0 && !scan.Quoted && (scan.Condition is not null || scan.Color is not null))
        {
            // `[Red]` alone is General in red. `[Red]""` prints nothing, and so does an empty section.
            scan.Items.Add(new ScanItem { Kind = ScanKind.General });
        }

        // §15 rule 2: the machine's own format stands in place of the whole section, so nothing the
        // section wrote beside the modifier is printed. A section with an `@` is the text section
        // and prints its text.
        return scan.System is SystemFormat system
            && scan.Failure is null
            && !scan.Items.Exists(static item => item.Kind == ScanKind.TextAt)
                ? Expand(system, scan, engineCulture, palette, regional)
                : scan;
    }

    /// <summary>
    /// An <c>e</c> with a sign behind it is an exponent beside a digit placeholder, and the year with a literal
    /// behind it in a section without one (§4): <c>[$-411]ge-m-d</c> is a date.
    /// </summary>
    private static void ResolveSignedYears(List<ScanItem> items)
    {
        if (items.Exists(static item => item.Kind == ScanKind.Digit))
        {
            return;
        }

        for (int index = items.Count - 1; index >= 0; index--)
        {
            if (items[index] is { Kind: ScanKind.Exponent, Ch: 'e' } marker)
            {
                items[index] = new ScanItem { Kind = ScanKind.EraYear, Text = "e", Length = 1 };
                items.Insert(index + 1, new ScanItem { Kind = ScanKind.Literal, Text = marker.AlwaysSign ? "+" : "-" });
            }
        }
    }

    /// <summary>What a section can only say once it is read whole: its numerals (§4), its calendar and its years (§10.7).</summary>
    private static void Resolve(SectionScan scan, CultureSpec engineCulture)
    {
        if (scan.First is SectionScan first)
        {
            // A tag of its own says nothing new, but it brings back what only a tag asks for.
            scan.Culture = first.Culture;
            scan.Shape = first.Shape;
            scan.CalendarId = first.CalendarId;
            scan.Neutral = first.Neutral;
            scan.Taiwan = first.Taiwan;
            scan.Gannen = first.Gannen && scan.HasTag;
            scan.System = scan.HasTag ? first.System : null;
        }

        // What a machine set to Japanese, Chinese or Korean prints for a code that names no locale is not
        // measured: there the modifiers print nothing, and that is reported.
        string machine = scan.Culture is null ? engineCulture.Bcp47.Split('-')[0] : string.Empty;
        string tag = scan.Culture?.Bcp47 ?? string.Empty;
        int calendar = scan.Muslim ? CalendarNames.Hijri : scan.CalendarId;
        scan.Numerals = NumeralShapes.Of(scan.Shape);
        if (scan.Modifier is int modifier)
        {
            // [DBNum4] has ASCII digits, and writes them all only where no locale is named.
            scan.FullGeneral = modifier < 4 || scan.Culture is null;
            if (machine is "ja" or "zh" or "ko")
            {
                Drop(scan, DiagnosticKind.CjkEraModifier, "[" + DbNumPrefix + modifier.ToString(CultureInfo.InvariantCulture) + "]");
            }
            else if (scan.Shape == 0)
            {
                scan.Numerals = NumeralShapes.OfModifier(modifier, scan.Neutral ? "zh-CN" : tag);
            }
        }

        scan.Calendar = calendar switch
        {
            CalendarNames.Hijri => scan.Muslim ? DateCalendar.HijriOfB2 : DateCalendar.Hijri,
            CalendarNames.UmmAlQura => DateCalendar.UmmAlQura,
            _ => DateCalendar.Gregorian,
        };
        bool eras = calendar == CalendarNames.Japanese
            || (calendar is 0 or DefaultCalendar && tag.StartsWith("ja", StringComparison.Ordinal));
        bool wholeYears = scan.Taiwan || tag.StartsWith("ja", StringComparison.Ordinal);
        ResolveYears(scan, calendar, eras, wholeYears, unmeasured: machine == "ja");
        scan.Names = CalendarNames.TryGet(calendar, scan.Culture, engineCulture, out CultureSpec? named) ? named : scan.Culture;
    }

    /// <summary>
    /// The years of a section and the names of their eras: <c>g</c> and <c>e</c> are Japan's, and in every other
    /// calendar <c>g</c> prints nothing and <c>e</c> the year (§4). A <c>y</c> behind a <c>g</c> is another
    /// <c>e</c> where the locale is Japan's or Taiwan's, with the two digits of <c>ee</c> in an era (§10.7).
    /// </summary>
    private static void ResolveYears(SectionScan scan, int calendar, bool eras, bool wholeYears, bool unmeasured)
    {
        bool behindEra = false;
        bool behindName = false;
        for (int index = 0; index < scan.Items.Count; index++)
        {
            ScanItem item = scan.Items[index];
            switch (item.Kind)
            {
                case ScanKind.EraName or ScanKind.EraYear when unmeasured:
                    Drop(scan, DiagnosticKind.CjkEraModifier, item.Text);
                    scan.Items[index] = Date(DateField.Year, 0);
                    break;

                case ScanKind.EraName:
                    behindEra = true;
                    behindName |= item.Length > 1;
                    scan.Items[index] = eras ? Date(DateField.EraName, item.Length) : Date(DateField.Year, 0);
                    break;

                case ScanKind.EraYear:
                    scan.Items[index] = YearOfEra(item.Length);
                    break;

                case ScanKind.Date when item.Field == DateField.Year && behindEra && (eras || wholeYears):
                    scan.Items[index] = YearOfEra(2);
                    break;

                case ScanKind.Date when item.Field == DateField.Year && calendar == CalendarNames.Japanese:
                    scan.Items[index] = Date(DateField.EraYear, 2);
                    break;

                case ScanKind.Date when item.Field == DateField.Year && calendar == CalendarNames.Thai && scan.HasTag:
                    scan.Items[index] = Date(DateField.ThaiYear, item.Length);
                    break;

                case ScanKind.Date when item.Field == DateField.CalendarYear && calendar == CalendarNames.Thai:
                    scan.Items[index] = Date(DateField.BuddhistYear, item.Length);
                    break;

                default:
                    break;
            }
        }

        ScanItem YearOfEra(int digits) => eras
            ? Date(scan.Gannen && behindName ? DateField.EraYearOrFirst : DateField.EraYear, digits)
            : Date(DateField.Year, 4);
    }

    private static SectionScan Tokenize(
        string section,
        CultureSpec engineCulture,
        IReadOnlyList<uint> palette,
        SectionScan? first = null)
    {
        var scan = new SectionScan { First = first };
        int fills = 0;
        int index = 0;
        while (index < section.Length && scan.Failure is null)
        {
            char current = section[index];
            switch (current)
            {
                case '"':
                    index = ScanQuoted(section, index, scan);
                    continue;

                case '\\':
                    // A dangling backslash at section end is dropped (§4).
                    if (index + 1 < section.Length)
                    {
                        scan.Items.Add(new ScanItem
                        {
                            Kind = ScanKind.Literal,
                            Text = section[index + 1].ToString(),
                        });
                    }

                    index += 2;
                    continue;

                case '*':
                case '_':
                    index = ScanFillOrSkip(section, index, scan, ref fills);
                    continue;

                case '[':
                    index = ScanBracket(section, index, scan, engineCulture, palette);
                    continue;

                case '0':
                case '#':
                case '?':
                    scan.Items.Add(new ScanItem { Kind = ScanKind.Digit, Ch = current });
                    index++;
                    continue;

                case '.':
                    scan.Items.Add(new ScanItem { Kind = ScanKind.DecimalPoint });
                    index++;
                    continue;

                case ',':
                    scan.Items.Add(new ScanItem { Kind = ScanKind.Comma });
                    index++;
                    continue;

                case '%':
                    scan.Items.Add(new ScanItem { Kind = ScanKind.Percent });
                    index++;
                    continue;

                case '@':
                    scan.Items.Add(new ScanItem { Kind = ScanKind.TextAt });
                    index++;
                    continue;

                case '/':
                    scan.Items.Add(new ScanItem { Kind = ScanKind.Slash });
                    index++;
                    continue;

                default:
                    index = ScanKeywordOrLiteral(section, index, scan);
                    continue;
            }
        }

        return scan;
    }

    private static int ScanQuoted(string section, int index, SectionScan scan)
    {
        int close = section.IndexOf('"', index + 1);
        if (close < 0)
        {
            scan.Failure = "unterminated quote";
            return section.Length;
        }

        scan.Quoted = true;
        if (close > index + 1)
        {
            scan.Items.Add(new ScanItem { Kind = ScanKind.Literal, Text = section[(index + 1)..close] });
        }

        return close + 1;
    }

    private static int ScanFillOrSkip(string section, int index, SectionScan scan, ref int fills)
    {
        char marker = section[index];
        if (index + 1 >= section.Length)
        {
            // Excel refuses a code that ends in one.
            scan.Failure = $"'{marker}' at section end has no character to apply to";
            return section.Length;
        }

        char subject = section[index + 1];
        if (marker == '_')
        {
            scan.Items.Add(new ScanItem { Kind = ScanKind.Skip, Ch = subject });
            return index + 2;
        }

        fills++;
        if (fills > 1)
        {
            // One fill per section, the last one, as in Excel (§4).
            scan.Items.RemoveAll(static item => item.Kind == ScanKind.Fill);
            scan.Diagnostics.Add(new FormatDiagnostic(
                DiagnosticKind.ExtraFillTokenIgnored,
                NumberFormatWarnings.ExtraFillIgnored,
                Status: null,
                MessageArgs: []));
        }

        scan.Items.Add(new ScanItem { Kind = ScanKind.Fill, Ch = subject });
        return index + 2;
    }

    private static int ScanBracket(
        string section,
        int index,
        SectionScan scan,
        CultureSpec engineCulture,
        IReadOnlyList<uint> palette)
    {
        int close = section.IndexOf(']', index + 1);
        if (close < 0)
        {
            scan.Failure = "unterminated bracket modifier";
            return section.Length;
        }

        string content = section[(index + 1)..close];
        int next = close + 1;

        if (TryElapsed(content, out DateField elapsed))
        {
            scan.Items.Add(new ScanItem { Kind = ScanKind.Date, Field = elapsed, Length = content.Length });
            return elapsed == DateField.ElapsedSecond ? ScanSubSecond(section, next, scan) : next;
        }

        if (NamedColors.TryResolve(content, out uint named))
        {
            SetColor(scan, named);
            return next;
        }

        if (TryColorIndex(content, out int colorIndex))
        {
            if (colorIndex is < 1 or > NumberFormatLimits.LegacyPaletteSize)
            {
                scan.Failure = $"[Color{colorIndex.ToString(CultureInfo.InvariantCulture)}] is outside 1–56";
                return next;
            }

            SetColor(scan, palette[colorIndex - 1]);
            return next;
        }

        if (content.Length > 0 && content[0] == '$')
        {
            ScanLocale(content, scan, engineCulture);
            return next;
        }

        if (content.Length > 0 && content[0] is '<' or '>' or '=')
        {
            ScanCondition(content, scan);
            return next;
        }

        if (IsDbNum(content))
        {
            if (scan.Modifier.HasValue)
            {
                // Excel refuses to load two of them.
                scan.Failure = "more than one numeral modifier in a section";
            }

            scan.Modifier = content[^1] - '0';
            return next;
        }

        if (content.Length > 0 && IsLettersOnly(content))
        {
            // §4's by-exclusion row: letters-only bracket content the table does not name is an
            // unrecognised modifier — the [ENG] family and anything else spelled the same way.
            // Dropping the token and rendering the rest of the section is a smaller fidelity loss
            // than discarding the code, and it is reported. Excel refuses to load one.
            Drop(scan, DiagnosticKind.UnrecognisedBracketedModifier, "[" + content + "]");
            return next;
        }

        // Not letters-only and matching no recognised form: a malformed code, not an unsupported
        // modifier (§4's second boundary).
        scan.Failure = $"unrecognised bracket modifier '[{content}]'";
        return next;
    }

    private static void SetColor(SectionScan scan, uint color)
    {
        if (scan.Color.HasValue)
        {
            // §14 gives the selected section one colour, so a second modifier is a code the
            // compiled model cannot represent. Rejecting the code reports the loss; keeping one of
            // the two silently would not.
            scan.Failure = "more than one colour modifier in a section";
            return;
        }

        scan.Color = color;
    }

    private static void Drop(SectionScan scan, DiagnosticKind kind, string token) =>
        scan.Diagnostics.Add(Dropped(kind, token));

    private static FormatDiagnostic Dropped(DiagnosticKind kind, string token) =>
        new(kind, NumberFormatWarnings.UnsupportedModifier, DiagnosticStatus.Unsupported, [token]);

    /// <summary>
    /// §15's <c>[$</c> currency <c>-</c> locale <c>,</c> numerals <c>]</c> modifier. The currency is
    /// what stands before the first <c>-</c> and is printed where the modifier stands; the locale
    /// names the months, the days and the AM/PM designators of the section. Separators stay the
    /// engine culture's.
    /// </summary>
    /// <remarks>
    /// The locale is an LCID in hexadecimal, with a numeral shape and a calendar in its high bits, or a
    /// language tag. Nothing Excel accepts here fails: a locale nobody knows leaves the engine culture
    /// standing, and that is reported (W2104).
    /// </remarks>
    /// <param name="content">The bracket content, <c>$</c> included and the brackets stripped.</param>
    /// <param name="scan">The section being scanned.</param>
    /// <param name="engineCulture">The engine culture.</param>
    private static void ScanLocale(string content, SectionScan scan, CultureSpec engineCulture)
    {
        scan.WritesLocaleOrCalendar = true;
        scan.HasTag = true;
        int separator = content.IndexOf('-', 1);
        string currency = separator < 0 ? content[1..] : content[1..separator];
        if (currency.Length > 0)
        {
            scan.Items.Add(new ScanItem { Kind = ScanKind.Literal, Text = currency });
        }

        if (scan.First is not null)
        {
            return;
        }

        string locale = separator < 0 ? string.Empty : content[(separator + 1)..];
        int comma = locale.IndexOf(',', StringComparison.Ordinal);
        string shape = comma < 0 ? string.Empty : locale[(comma + 1)..].Trim();
        locale = (comma < 0 ? locale : locale[..comma]).Trim();
        scan.Gannen = locale.EndsWith(FirstYearTag, StringComparison.OrdinalIgnoreCase);

        if (locale.Equals(SystemLongDateName, StringComparison.OrdinalIgnoreCase)
            || locale.Equals(SystemTimeName, StringComparison.OrdinalIgnoreCase))
        {
            // The names newer Excels write for rule 2's two system formats.
            scan.System = locale.Equals(SystemTimeName, StringComparison.OrdinalIgnoreCase)
                ? SystemFormat.Time
                : SystemFormat.LongDate;
            return;
        }

        if (shape.Length is > 0 and <= 4 && IsHex(shape))
        {
            // `[$-en-US,200]`: the high half of an LCID, written beside a language tag.
            ScanVariant(uint.Parse(shape, NumberStyles.HexNumber, CultureInfo.InvariantCulture), content, scan);
        }

        if (locale.Length == 0)
        {
            return;
        }

        // A tag may be hexadecimal by accident: `de` and `da` are languages, not numbers.
        bool number = IsHex(locale);
        string known = WithoutScript(locale);
        if ((!number || IsLettersOnly(locale)) && LocaleNames.TryGet(known, engineCulture, out CultureSpec? named))
        {
            scan.Culture = named;
            scan.Taiwan = (known + "-x-").StartsWith(TaiwanTag + "-x-", StringComparison.OrdinalIgnoreCase);
            scan.Neutral = named.Bcp47 == TaiwanTag
                && !known.StartsWith(TaiwanTag, StringComparison.OrdinalIgnoreCase)
                && !known.Equals("zh-Hant", StringComparison.OrdinalIgnoreCase)
                && !known.Equals("zh-CHT", StringComparison.OrdinalIgnoreCase);
            return;
        }

        if (!number)
        {
            if (!locale.StartsWith(PrivateUse, StringComparison.OrdinalIgnoreCase))
            {
                Unknown(locale, scan, engineCulture);
            }

            return;
        }

        if (locale.Length > 8)
        {
            Unknown(locale, scan, engineCulture);
            return;
        }

        if (comma >= 0)
        {
            // `[$-411,80]`: Excel reads no LCID before a comma, only what stands behind it.
            return;
        }

        uint parsed = uint.Parse(locale, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int localeId = (int)(parsed & LocaleIdMask);
        if (localeId is SystemLongDateLocaleId or SystemTimeLocaleId)
        {
            // The high bits say nothing about a system format.
            scan.System = localeId == SystemLongDateLocaleId ? SystemFormat.LongDate : SystemFormat.Time;
            return;
        }

        ScanVariant(parsed >> 16, content, scan);
        if (localeId is UserDefaultLocaleId or SystemDefaultLocaleId or CustomDefaultLocaleId)
        {
            scan.Culture = engineCulture;
            scan.Taiwan = engineCulture.Bcp47 == TaiwanTag;
        }
        else if (LocaleNames.TryGet(localeId, engineCulture, out CultureSpec? culture))
        {
            scan.Culture = culture;
            scan.Neutral = localeId == NeutralChineseLocaleId;
            scan.Taiwan = localeId == TaiwanLocaleId;
        }
        else if (localeId is not (0 or 1 or 2))
        {
            // 0 names no locale, and 1 and 2 are what Excel writes in its two euro formats, `[$€-1]` and
            // `[$€-2]`: the engine culture is the answer to all three.
            Unknown("0x" + localeId.ToString("X4", CultureInfo.InvariantCulture), scan, engineCulture);
        }
    }

    /// <summary><c>zh-Hans-CN</c> is <c>zh-CN</c>: Chinese with a country and a script reads as with the country alone.</summary>
    private static string WithoutScript(string tag) =>
        tag.StartsWith("zh-Hans-", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("zh-Hant-", StringComparison.OrdinalIgnoreCase)
            ? "zh" + tag["zh-Hans".Length..]
            : tag;

    /// <summary>§15 rule 3: the locale is unknown, the engine culture stands, and that is reported.</summary>
    private static void Unknown(string locale, SectionScan scan, CultureSpec engineCulture) =>
        scan.Diagnostics.Add(new FormatDiagnostic(
            DiagnosticKind.UnknownLocaleId,
            NumberFormatWarnings.UnknownLocaleId,
            Status: null,
            [locale, engineCulture.Bcp47]));

    /// <summary>
    /// §15 rule 1: the numeral shape and the calendar in the high half of an LCID. A calendar without a
    /// rule in §10.7 prints as ours, and that is reported (W2103).
    /// </summary>
    private static void ScanVariant(uint variant, string content, SectionScan scan)
    {
        int shape = (int)(variant >> 8);
        int calendar = (int)(variant & 0xFF);
        scan.Shape = shape == 0 ? scan.Shape : shape;
        scan.CalendarId = calendar == 0 ? scan.CalendarId : calendar;
        if (calendar is not (0 or 1 or 2 or DefaultCalendar or CalendarNames.Japanese or CalendarNames.Hijri
            or CalendarNames.Thai or CalendarNames.English or CalendarNames.UmmAlQura))
        {
            scan.Diagnostics.Add(new FormatDiagnostic(
                DiagnosticKind.LocaleHighBitsStripped,
                NumberFormatWarnings.BuiltInApproximated,
                DiagnosticStatus.Approximated,
                ["[" + content + "]", "the Gregorian calendar"]));
        }
    }

    /// <summary>
    /// §15 rule 2: the machine's own long date or time in place of the whole section, in the engine
    /// culture. The section keeps its condition and its colour.
    /// </summary>
    /// <remarks>
    /// Reported (W2110) only for the pinned pattern: that is one machine's answer. With a regional
    /// profile the pattern is the stated machine's own and nothing is approximated.
    /// </remarks>
    private static SectionScan Expand(
        SystemFormat system,
        SectionScan section,
        CultureSpec engineCulture,
        IReadOnlyList<uint> palette,
        RegionalComposition? regional)
    {
        (string? machine, string pinned) = system == SystemFormat.LongDate
            ? (regional?.SystemLongDate, SystemLongDatePattern)
            : (regional?.SystemTime, SystemTimePattern);
        SectionScan expansion = Tokenize(machine ?? pinned, engineCulture, palette);
        expansion.System = system;
        expansion.Condition = section.Condition;
        expansion.Color = section.Color;
        expansion.Shape = section.Shape;
        Resolve(expansion, engineCulture);
        if (machine is null)
        {
            expansion.Diagnostics.Add(new FormatDiagnostic(
                DiagnosticKind.SystemFormatExpanded,
                NumberFormatWarnings.SystemFormatExpanded,
                DiagnosticStatus.Approximated,
                MessageArgs: []));
        }

        return expansion;
    }

    private static void ScanCondition(string content, SectionScan scan)
    {
        (CondOp op, int operandStart) = content switch
        {
            _ when content.StartsWith("<=", StringComparison.Ordinal) => (CondOp.LessOrEqual, 2),
            _ when content.StartsWith(">=", StringComparison.Ordinal) => (CondOp.GreaterOrEqual, 2),
            _ when content.StartsWith("<>", StringComparison.Ordinal) => (CondOp.NotEqual, 2),
            _ when content[0] == '<' => (CondOp.Less, 1),
            _ when content[0] == '>' => (CondOp.Greater, 1),
            _ => (CondOp.Equal, 1),
        };

        if (scan.Condition is not null)
        {
            scan.Failure = "more than one condition in a section";
            return;
        }

        if (!double.TryParse(
            content.AsSpan(operandStart),
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent
                | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
            CultureInfo.InvariantCulture,
            out double value)
            || !double.IsFinite(value))
        {
            scan.Failure = $"malformed condition '[{content}]'";
            return;
        }

        scan.Condition = new SectionCondition(op, value);
    }

    private static int ScanKeywordOrLiteral(string section, int index, SectionScan scan)
    {
        if (Matches(section, index, GeneralKeyword, ignoreCase: true))
        {
            scan.Items.Add(new ScanItem { Kind = ScanKind.General });
            return index + GeneralKeyword.Length;
        }

        if (Matches(section, index, AmPmToken, ignoreCase: true))
        {
            scan.Items.Add(new ScanItem
            {
                Kind = ScanKind.Date,
                Field = DateField.AmPm,
                Length = AmPmToken.Length,
            });
            return index + AmPmToken.Length;
        }

        if (Matches(section, index, ApToken, ignoreCase: true))
        {
            // §10.4 prints the letters as the code writes them. DateToken has no slot for them, so
            // Length carries both: the AM letter low, the PM letter high (see DateField.ApShort).
            scan.Items.Add(new ScanItem
            {
                Kind = ScanKind.Date,
                Field = DateField.ApShort,
                Length = section[index] | (section[index + 2] << 8),
            });
            return index + ApToken.Length;
        }

        char current = section[index];
        if (current is 'E' or 'e' && index + 1 < section.Length && section[index + 1] is '+' or '-')
        {
            scan.Items.Add(new ScanItem
            {
                Kind = ScanKind.Exponent,
                Ch = current,
                AlwaysSign = section[index + 1] == '+',
            });
            return index + 2;
        }

        if (current is 'B' or 'b' && index + 1 < section.Length && section[index + 1] is '1' or '2')
        {
            // B1 is our calendar and B2 the Muslim one (§10.7). Neither says anything behind a `[$…]`.
            scan.WritesLocaleOrCalendar = true;
            if (section[index + 1] == '2' && !scan.HasTag)
            {
                scan.Muslim = true;
            }

            return index + 2;
        }

        if (IsAsciiDigit(current))
        {
            return ScanDigitRun(section, index, scan);
        }

        int run = RunLength(section, index, current);
        switch (char.ToLowerInvariant(current))
        {
            case 'y':
                scan.Items.Add(Date(DateField.Year, run <= 2 ? 2 : 4));
                return index + run;

            case 'm':
                scan.Items.Add(MonthRun(run));
                return index + run;

            case 'd':
                scan.Items.Add(DayRun(run));
                return index + run;

            case 'h':
                scan.Items.Add(Date(DateField.Hour, Math.Min(run, 2)));
                return index + run;

            case 's':
                scan.Items.Add(Date(DateField.Second, Math.Min(run, 2)));
                return ScanSubSecond(section, index + run, scan);

            case 'a' when run >= 3 && section.AsSpan(index, run).IndexOfAnyExcept(current) < 0:
                // The weekday as Japanese and Chinese codes spell it: `aaa` is `ddd`, `aaaa` `dddd`.
                scan.Items.Add(DayRun(run));
                return index + run;

            case 'b':
                // The Buddhist year; behind a `[$…]` the year of the section's calendar (§10.7).
                scan.Items.Add(Date(scan.HasTag ? DateField.CalendarYear : DateField.BuddhistYear, run <= 2 ? 2 : 4));
                return index + run;

            case 'g':
                scan.Items.Add(new ScanItem { Kind = ScanKind.EraName, Text = section[index..(index + run)], Length = Math.Min(run, 3) });
                return index + run;

            case 'e' when current == 'e':
                scan.Items.Add(new ScanItem { Kind = ScanKind.EraYear, Text = section[index..(index + run)], Length = Math.Min(run, 2) });
                return index + run;

            default:
                break;
        }

        if (char.IsSurrogate(current))
        {
            if (index + 1 < section.Length && char.IsSurrogatePair(current, section[index + 1]))
            {
                scan.Items.Add(new ScanItem { Kind = ScanKind.Literal, Text = section[index..(index + 2)] });
                return index + 2;
            }

            scan.Failure = "half a surrogate pair";
            return section.Length;
        }

        if (RefusedLetters.Contains(current, StringComparison.Ordinal))
        {
            scan.Failure = $"unexpected character '{current}'";
            return section.Length;
        }

        scan.Items.Add(new ScanItem { Kind = ScanKind.Literal, Text = current.ToString() });
        return index + 1;
    }

    /// <summary>
    /// A digit <c>1</c>–<c>9</c>: a fraction's fixed denominator right after a <c>/</c> (§9's
    /// <c>?/16</c>), and a literal anywhere else. Whether that slash really was a fraction separator
    /// is settled by <see cref="NumberFormatCompiler"/>, which has the whole section.
    /// </summary>
    private static int ScanDigitRun(string section, int index, SectionScan scan)
    {
        if (scan.Items.Count == 0 || scan.Items[^1].Kind != ScanKind.Slash)
        {
            scan.Items.Add(new ScanItem
            {
                Kind = ScanKind.Literal,
                Text = section[index].ToString(),
                Ch = section[index],
            });
            return index + 1;
        }

        int end = index;
        while (end < section.Length && IsAsciiDigit(section[end]))
        {
            end++;
        }

        string digits = section[index..end];
        scan.Items.Add(new ScanItem
        {
            Kind = ScanKind.FixedDenominator,
            Text = digits,
            Length = digits.Length <= 9 ? int.Parse(digits, CultureInfo.InvariantCulture) : int.MaxValue,
        });
        return end;
    }

    /// <summary>
    /// §4's <c>s.0</c>–<c>ss.000</c> row: a <c>.</c> plus a run of <c>0</c>s immediately after a
    /// seconds token is a fractional-second field, not a decimal point. A run longer than three
    /// clamps to three (W2107). Elapsed <c>[s]</c>/<c>[ss]</c> take a subsecond too — §10.2 step 1
    /// and §10.6 define the finest displayed unit for any seconds-bearing section.
    /// </summary>
    private static int ScanSubSecond(string section, int index, SectionScan scan)
    {
        if (index >= section.Length || section[index] != '.')
        {
            return index;
        }

        int end = index + 1;
        while (end < section.Length && section[end] == '0')
        {
            end++;
        }

        int digits = end - index - 1;
        if (digits == 0)
        {
            return index;
        }

        if (digits > NumberFormatLimits.SubSecondDigitLimit)
        {
            digits = NumberFormatLimits.SubSecondDigitLimit;
            scan.Diagnostics.Add(new FormatDiagnostic(
                DiagnosticKind.SubSecondPrecisionClamped,
                NumberFormatWarnings.SubSecondClamped,
                Status: null,
                MessageArgs: []));
        }

        scan.Items.Add(Date(DateField.SubSecond, digits));
        return end;
    }

    private static ScanItem Date(DateField field, int length) =>
        new() { Kind = ScanKind.Date, Field = field, Length = length };

    private static ScanItem MonthRun(int run) => run switch
    {
        1 or 2 => Date(DateField.MonthNum, run),
        3 => Date(DateField.MonthAbbr, 3),
        5 => Date(DateField.MonthInitial, 5),
        _ => Date(DateField.MonthFull, 4),
    };

    private static ScanItem DayRun(int run) => run switch
    {
        1 or 2 => Date(DateField.DayNum, run),
        3 => Date(DateField.DayAbbr, 3),
        _ => Date(DateField.DayFull, 4),
    };

    private static bool TryElapsed(string content, out DateField field)
    {
        field = content.Length == 0 ? default : char.ToLowerInvariant(content[0]) switch
        {
            'h' => DateField.ElapsedHour,
            'm' => DateField.ElapsedMinute,
            's' => DateField.ElapsedSecond,
            _ => default,
        };

        return field != default && RunLength(content, 0, content[0]) == content.Length;
    }

    private static bool TryColorIndex(string content, out int index)
    {
        index = 0;
        if (content.Length <= ColorPrefix.Length
            || !content.StartsWith(ColorPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string digits = content[ColorPrefix.Length..].Trim();
        if (digits.Length == 0)
        {
            // `[Color ]`: a blank and no number. Excel refuses it.
            return false;
        }

        foreach (char digit in digits)
        {
            if (!IsAsciiDigit(digit))
            {
                return false;
            }
        }

        // Clamped rather than overflowed: any value past the palette is out of range anyway, and
        // the clamp keeps a hostile 40-digit index from wrapping into 1–56.
        index = digits.Length <= 9 ? int.Parse(digits, CultureInfo.InvariantCulture) : int.MaxValue;
        return true;
    }

    private static bool IsDbNum(string content)
    {
        if (content.Length != DbNumPrefix.Length + 1
            || !content.StartsWith(DbNumPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return content[^1] is >= '1' and <= '4';
    }

    private static bool IsLettersOnly(string content)
    {
        foreach (char character in content)
        {
            if (!char.IsLetter(character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsHex(string text)
    {
        foreach (char character in text)
        {
            if (!Uri.IsHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiDigit(char value) => value is >= '0' and <= '9';

    private static int RunLength(string section, int index, char character)
    {
        int end = index;
        while (end < section.Length && char.ToLowerInvariant(section[end]) == char.ToLowerInvariant(character))
        {
            end++;
        }

        return end - index;
    }

    private static bool Matches(string section, int index, string token, bool ignoreCase) =>
        index + token.Length <= section.Length
        && string.Compare(
            section,
            index,
            token,
            0,
            token.Length,
            ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) == 0;
}
