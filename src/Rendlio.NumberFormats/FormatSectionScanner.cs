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

    /// <summary>An <c>E+</c>, <c>E-</c>, <c>e+</c> or <c>e-</c> marker.</summary>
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
}

/// <summary>One token the tokenizer matched.</summary>
internal sealed record ScanItem
{
    /// <summary>What was matched.</summary>
    internal required ScanKind Kind { get; init; }

    /// <summary>The placeholder, fill or skip character.</summary>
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

    /// <summary>The section culture selected by a <c>[$…-LCID]</c> modifier, or null (§15).</summary>
    internal CultureSpec? Culture { get; set; }
}

/// <summary>
/// FS-02 §5 step 2: tokenizes one section per §4's table, longest match, left to right.
/// </summary>
/// <remarks>
/// <para><b>Bracketed and letter tokens match as §4 writes them.</b> §4 annotates case-insensitivity
/// where it applies — <c>General</c>, <c>AM/PM</c> "any letter case", and §14's "colour names are
/// case-insensitive" — and says nothing for the rest, so the rest match exactly. A spelling §4 does
/// not name takes one of §4's own documented fallbacks: letters-only bracket content is an
/// unrecognised modifier (dropped, W2102), and anything else is a malformed code (W2101 → General).
/// Whether Excel honours other spellings is <b>OPEN-13</b>; this follows FS-01 OPEN-18(b)'s
/// precedent, where "§4.2 writes column letters as A–Z" was implemented as uppercase-only rather
/// than widened by inference.</para>
/// <para>Total over arbitrary UTF-16, lone surrogates included: every position either matches a
/// token or sets <see cref="SectionScan.Failure"/>, and nothing here indexes past the end or
/// decodes a code point.</para>
/// </remarks>
internal static class FormatSectionScanner
{
    private const string GeneralKeyword = "General";
    private const string AmPmToken = "AM/PM";
    private const string UpperApToken = "A/P";
    private const string LowerApToken = "a/p";
    private const string DbNumPrefix = "DBNum";
    private const string ColorPrefix = "COLOR";

    /// <summary>
    /// §15 rule 1's low 16 bits. An LCID above this carries the calendar/numeral-system variant in
    /// its high bits; the variant is dropped and the strip reported (W2103).
    /// </summary>
    private const int LocaleIdMask = 0xFFFF;

    /// <summary>§15 rule 2's system long date.</summary>
    private const int SystemLongDateLocaleId = 0xF800;

    /// <summary>§15 rule 2's system time.</summary>
    private const int SystemTimeLocaleId = 0xF400;

    /// <summary>
    /// §4's unquoted literal set, verbatim, less <c>/</c> — that one is matched earlier as
    /// <see cref="ScanKind.Slash"/> because §9 may make it a fraction separator instead.
    /// </summary>
    /// <remarks>
    /// <c>internal</c> so that <see cref="RegionalComposer"/> can ask the one authority whether a
    /// machine's currency symbol needs quoting when it composes ids 5–8/42/44 (§16.4). A second
    /// copy of this string would be a second answer to "is this character a literal", and the two
    /// would disagree the day §4 gained a character — silently, by emitting a code that classifies
    /// as a time.
    /// </remarks>
    internal const string UnquotedLiterals = "$+-():! ^&'~{}<>=";

    /// <summary>
    /// §15 rule 2's expansion of <c>[$-F800]</c>, the system long date, verbatim from the FS.
    /// </summary>
    /// <remarks>
    /// A <b>fixed</b> pattern, not a per-culture one: what desktop Excel expands this modifier to
    /// on each culture is <b>OPEN-9</b>, whose probe battery owns replacing this constant and §15
    /// rule 2's sentence together. Shipping the FS's pattern is the documented fallback, not a
    /// claim about Excel — and it renders in the engine culture, which is the other half of the
    /// rule (see <see cref="ScanLocale"/>).
    /// </remarks>
    internal const string SystemLongDatePattern = "dddd, mmmm dd, yyyy";

    /// <summary>§15 rule 2's expansion of <c>[$-F400]</c>, the system time, verbatim from the FS.</summary>
    /// <remarks>Same standing as <see cref="SystemLongDatePattern"/>: fixed, engine culture, OPEN-9.</remarks>
    internal const string SystemTimePattern = "h:mm:ss AM/PM";

    /// <summary>Tokenizes a section.</summary>
    /// <param name="section">The section text, escapes and quotes in place.</param>
    /// <param name="engineCulture">
    /// The engine culture, which a <c>[$…-LCID]</c> miss falls back to and names in its warning
    /// (§15 rule 3).
    /// </param>
    /// <param name="palette">The 56-entry legacy palette, for <c>[ColorN]</c> (§14).</param>
    /// <returns>The scan.</returns>
    internal static SectionScan Scan(string section, CultureSpec engineCulture, IReadOnlyList<uint> palette)
    {
        var scan = new SectionScan();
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
            // §4's rows are `*x` and `_x`, so a marker with nothing after it matches no token and
            // takes "everything not matching a token below is invalid". Note that §4 pins the other
            // dangling case — a trailing `\` is *dropped* — and says nothing about these two, so
            // this reading is a documented fallback rather than a measured one: OPEN-15's probe.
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
        if (fills == 1)
        {
            scan.Items.Add(new ScanItem { Kind = ScanKind.Fill, Ch = subject });
        }
        else
        {
            // Only the first fill per section is honoured; later ones emit nothing (§4, OPEN-8).
            scan.Diagnostics.Add(new FormatDiagnostic(
                DiagnosticKind.ExtraFillTokenIgnored,
                NumberFormatWarnings.ExtraFillIgnored,
                Status: null,
                MessageArgs: []));
        }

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
            ScanLocale(content, scan, engineCulture, palette);
            return next;
        }

        if (content.Length > 0 && content[0] is '<' or '>' or '=')
        {
            ScanCondition(content, scan);
            return next;
        }

        if (IsDbNum(content))
        {
            Drop(scan, DiagnosticKind.CjkEraModifier, "[" + content + "]");
            return next;
        }

        if (content.Length > 0 && IsLettersOnly(content))
        {
            // §4's by-exclusion row: letters-only bracket content the table does not name is an
            // unrecognised modifier — the [ENG] family and anything else spelled the same way.
            // Dropping the token and rendering the rest of the section is a smaller fidelity loss
            // than discarding the code, and it is reported. OPEN-11 measures what Excel prints.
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
            // the two silently would not. OPEN-15 carries the probe.
            scan.Failure = "more than one colour modifier in a section";
            return;
        }

        scan.Color = color;
    }

    private static void Drop(SectionScan scan, DiagnosticKind kind, string token) =>
        scan.Diagnostics.Add(new FormatDiagnostic(
            kind,
            NumberFormatWarnings.UnsupportedModifier,
            DiagnosticStatus.Unsupported,
            [token]));

    /// <summary>
    /// §15's <c>[$</c> currency-literal <c>-</c> LCID-hex <c>]</c> modifier: the currency literal
    /// at the modifier's position, then rules 1–4 in the order §15 numbers them.
    /// </summary>
    /// <remarks>
    /// <para><b>The rules compose in their printed order</b>, which is what makes rule 1 a
    /// pre-processing step rather than a fourth branch: it decides <em>which</em> LCID rules 2–4
    /// read. <c>[$-04010409]</c> is therefore a high-bit strip onto <c>0409</c> — W2103, and en-US
    /// resolved by rule 4 — and not a rule-3 miss on a value no snapshot could ever carry.</para>
    /// <para><b>Every branch below is reported.</b> Rules 1 and 2 grade
    /// <c>F-NUM-locale</c> <c>approximated</c> because the section renders something the workbook
    /// did not ask for; rule 3 grades no feature and its warning is the whole report entry (§1
    /// consequence 1). Only rule 4 — a snapshotted LCID resolved as written — is silent, because
    /// resolving a covered locale deviates from nothing.</para>
    /// </remarks>
    /// <param name="content">The bracket content, <c>$</c> included and the brackets stripped.</param>
    /// <param name="scan">The section being scanned.</param>
    /// <param name="engineCulture">The engine culture rules 2 and 3 fall back to.</param>
    /// <param name="palette">The palette, for tokenizing rule 2's expansion through this same scanner.</param>
    private static void ScanLocale(
        string content,
        SectionScan scan,
        CultureSpec engineCulture,
        IReadOnlyList<uint> palette)
    {
        // §15's syntax is [$ currency-literal - LCID-hex ]. The literal may be empty and may itself
        // contain '-', so the separator is the LAST '-': that is the only reading under which both
        // [$-409] and a multi-character literal parse at all.
        int separator = content.LastIndexOf('-');
        if (separator < 1)
        {
            scan.Failure = $"malformed locale modifier '[{content}]'";
            return;
        }

        string hex = content[(separator + 1)..];
        if (hex.Length is 0 or > 8 || !IsHex(hex))
        {
            scan.Failure = $"malformed locale modifier '[{content}]'";
            return;
        }

        uint parsed = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (parsed > int.MaxValue)
        {
            // §1 consequence 3 publishes W2104's argument as an int, and no locale id is that
            // large; a value this size is a malformed modifier rather than an unknown locale.
            scan.Failure = $"malformed locale modifier '[{content}]'";
            return;
        }

        int localeId = (int)parsed;
        string currency = content[1..separator];
        if (currency.Length > 0)
        {
            scan.Items.Add(new ScanItem { Kind = ScanKind.Literal, Text = currency });
        }

        localeId = StripHighBits(localeId, scan);
        if (localeId is SystemLongDateLocaleId or SystemTimeLocaleId)
        {
            ExpandSystemFormat(localeId, scan, engineCulture, palette);
            return;
        }

        if (CultureData.TryGet(localeId, out CultureSpec culture))
        {
            // §15 rule 4: the snapshot's own instance, not a copy — §5's cache key is the tag, so
            // two compilations of the same locale must not disagree about the culture behind it.
            scan.Culture = culture;
            return;
        }

        // §15 rule 3: outside the snapshot, the engine culture applies and the miss is reported.
        // The LCID named is the one the lookup actually used — rule 1 has already stripped it, so a
        // `[$-10405]` reports the 0405 that missed rather than a value no snapshot could hold.
        scan.Diagnostics.Add(new FormatDiagnostic(
            DiagnosticKind.UnknownLocaleId,
            NumberFormatWarnings.UnknownLocaleId,
            Status: null,
            [localeId, engineCulture.Bcp47]));
    }

    /// <summary>
    /// §15 rule 1: an LCID above 16 bits carries a calendar/numeral-system variant the engine does
    /// not implement. The variant is dropped, the low 16 bits are kept, and the loss is reported.
    /// </summary>
    /// <remarks>
    /// <b>W2103's two template holes are §16's, and this path fills them with the facts it has at
    /// the decision point.</b> FS-02's Warning-codes table gives the code one wording —
    /// <c>Built-in numFmtId {id} approximated with '{code}'</c> — and assigns it to two unrelated
    /// paths, §16's built-in id resolution and this one; §1 consequence 3 requires both holes to
    /// carry values rather than a string this module rendered. So <c>{id}</c> is the LCID the
    /// modifier wrote and <c>{code}</c> is the modifier spelling of the LCID actually used: what
    /// was asked for, and what it was approximated with. The resolved culture is deliberately not
    /// used — rule 1 fires before the lookup, and a diagnostic recorded at the decision point
    /// cannot name an outcome two rules later (FS-00 §3).
    /// </remarks>
    /// <param name="localeId">The LCID as the modifier wrote it.</param>
    /// <param name="scan">The section being scanned.</param>
    /// <returns>The LCID rules 2–4 read: the low 16 bits.</returns>
    private static int StripHighBits(int localeId, SectionScan scan)
    {
        if (localeId <= LocaleIdMask)
        {
            return localeId;
        }

        int stripped = localeId & LocaleIdMask;
        scan.Diagnostics.Add(new FormatDiagnostic(
            DiagnosticKind.LocaleHighBitsStripped,
            NumberFormatWarnings.BuiltInApproximated,
            DiagnosticStatus.Approximated,
            [localeId, "[$-" + stripped.ToString("X4", CultureInfo.InvariantCulture) + "]"]));
        return stripped;
    }

    /// <summary>
    /// §15 rule 2: <c>[$-F800]</c> and <c>[$-F400]</c> expand to the fixed patterns §15 pins for
    /// them, rendered in the engine culture, reported W2110 and <c>approximated</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>The pattern is spliced in at the modifier's position, and nothing else in the
    /// section is touched.</b> §15 says "expand to", and a splice is the reading that loses
    /// nothing: replacing the section's other tokens would discard characters the workbook wrote
    /// with no W-code that says so, which FS-00 §3's no-silent-approximation rule forbids. The
    /// visible consequence is that <c>[$-F800]dddd, mmmm dd, yyyy</c> — the spelling desktop Excel
    /// writes — renders the long date twice. That is reported rather than silent, and
    /// <b>OPEN-9</b> owns measuring it: its row asks both what Excel expands these to per culture
    /// and whether the expansion replaces the rest of the section.</para>
    /// <para>The expansion goes back through this same tokenizer rather than through a second
    /// grammar, so its tokens are §4's — which is also why a section that mixes it with digit
    /// placeholders (<c>[$-F800]0.00</c>) reaches §5 step 6's "digit placeholder in a date section"
    /// like any other such code.</para>
    /// <para><b>The engine culture is set rather than left implicit.</b> Rule 2 states the two
    /// patterns render in it, so a <c>[$-407]</c> earlier in the same section must not carry into
    /// them. A locale modifier <em>after</em> this one still wins, which is the section culture's
    /// existing last-modifier-wins behaviour and is left as it is: §15 words one modifier per
    /// section and pins no rule for a second.</para>
    /// </remarks>
    /// <param name="localeId">The system LCID, already stripped by rule 1.</param>
    /// <param name="scan">The section being scanned.</param>
    /// <param name="engineCulture">The engine culture the expansion renders in.</param>
    /// <param name="palette">The palette, threaded into the nested scan.</param>
    private static void ExpandSystemFormat(
        int localeId,
        SectionScan scan,
        CultureSpec engineCulture,
        IReadOnlyList<uint> palette)
    {
        scan.Culture = engineCulture;

        // The template FS-02 publishes for W2110 states its either/or in prose — `[$-{F800|F400}]`
        // — so it declares no hole to fill and takes no argument. FS-02 spells it with the braces
        // doubled so string.Format renders that text instead of reading it as a hole; the
        // single-brace spelling it published first threw here, on this call (a maintainer decision).
        scan.Diagnostics.Add(new FormatDiagnostic(
            DiagnosticKind.SystemFormatExpanded,
            NumberFormatWarnings.SystemFormatExpanded,
            DiagnosticStatus.Approximated,
            MessageArgs: []));

        string pattern = localeId == SystemLongDateLocaleId ? SystemLongDatePattern : SystemTimePattern;
        SectionScan expansion = Scan(pattern, engineCulture, palette);
        if (expansion.Failure is not null)
        {
            // Unreachable while the two patterns are the constants above — LocaleModifierTests
            // tokenizes both — and a throw rather than a silent partial splice because half an
            // expansion is a rendering nothing in FS-02 describes.
            throw new InvalidOperationException(
                $"FS-02 §15 rule 2's expansion '{pattern}' did not tokenize: {expansion.Failure}.");
        }

        scan.Items.AddRange(expansion.Items);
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

        string operand = content[operandStart..];
        if (!IsConditionOperand(operand)
            || !double.TryParse(
                operand,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture,
                out double value))
        {
            scan.Failure = $"malformed condition '[{content}]'";
            return;
        }

        scan.Condition = new SectionCondition(op, value);
    }

    /// <summary>
    /// §4's condition operand: optional sign, digits, optional <c>.digits</c>, optional
    /// <c>E±digits</c>. Checked before parsing because <see cref="double.TryParse(string, NumberStyles, IFormatProvider, out double)"/>
    /// is looser than the FS grammar — it would accept <c>.5</c>, which §4's "digits, optional
    /// <c>.digits</c>" does not.
    /// </summary>
    private static bool IsConditionOperand(string operand)
    {
        int index = 0;
        if (index < operand.Length && operand[index] is '-' or '+')
        {
            index++;
        }

        int digits = 0;
        while (index < operand.Length && IsAsciiDigit(operand[index]))
        {
            index++;
            digits++;
        }

        if (digits == 0)
        {
            return false;
        }

        if (index < operand.Length && operand[index] == '.')
        {
            index++;
            int fraction = 0;
            while (index < operand.Length && IsAsciiDigit(operand[index]))
            {
                index++;
                fraction++;
            }

            if (fraction == 0)
            {
                return false;
            }
        }

        if (index < operand.Length && operand[index] is 'E' or 'e')
        {
            index++;
            if (index < operand.Length && operand[index] is '-' or '+')
            {
                index++;
            }

            int exponent = 0;
            while (index < operand.Length && IsAsciiDigit(operand[index]))
            {
                index++;
                exponent++;
            }

            if (exponent == 0)
            {
                return false;
            }
        }

        return index == operand.Length;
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

        if (Matches(section, index, UpperApToken, ignoreCase: false)
            || Matches(section, index, LowerApToken, ignoreCase: false))
        {
            // §10.4 renders A/P and a/p in the case the code writes, and DateToken has no slot for
            // it, so Length carries the AM letter (see DateField.ApShort).
            scan.Items.Add(new ScanItem
            {
                Kind = ScanKind.Date,
                Field = DateField.ApShort,
                Length = section[index],
            });
            return index + UpperApToken.Length;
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

        if (current is 'B' && index + 1 < section.Length && section[index + 1] is '1' or '2')
        {
            Drop(scan, DiagnosticKind.ThaiCalendarModifier, section[index..(index + 2)]);
            return index + 2;
        }

        if (IsAsciiDigit(current))
        {
            return ScanDigitRun(section, index, scan);
        }

        int run = RunLength(section, index, current);
        switch (current)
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

            case 'g':
                Drop(scan, DiagnosticKind.CjkEraModifier, section[index..(index + Math.Min(run, 3))]);
                return index + Math.Min(run, 3);

            case 'e':
                Drop(scan, DiagnosticKind.CjkEraModifier, section[index..(index + Math.Min(run, 2))]);
                return index + Math.Min(run, 2);

            default:
                break;
        }

        if (UnquotedLiterals.Contains(current, StringComparison.Ordinal))
        {
            scan.Items.Add(new ScanItem { Kind = ScanKind.Literal, Text = current.ToString() });
            return index + 1;
        }

        scan.Failure = $"unexpected character '{current}'";
        return section.Length;
    }

    /// <summary>
    /// A run of ASCII digits. §4's table has no row for <c>1</c>–<c>9</c>, so the only legal place
    /// for one is a fraction's fixed denominator (§9's <c>?/16</c>), which is why the run is
    /// accepted only immediately after a <c>/</c>. Whether that slash really was a fraction
    /// separator is settled by <see cref="NumberFormatCompiler"/>, which has the whole section.
    /// </summary>
    private static int ScanDigitRun(string section, int index, SectionScan scan)
    {
        if (scan.Items.Count == 0 || scan.Items[^1].Kind != ScanKind.Slash)
        {
            scan.Failure = $"unexpected character '{section[index]}'";
            return section.Length;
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
        DateField? elapsed = content switch
        {
            "h" or "hh" => DateField.ElapsedHour,
            "m" or "mm" => DateField.ElapsedMinute,
            "s" or "ss" => DateField.ElapsedSecond,
            _ => null,
        };

        field = elapsed ?? default;
        return elapsed.HasValue;
    }

    private static bool TryColorIndex(string content, out int index)
    {
        index = 0;
        if (content.Length <= ColorPrefix.Length
            || !content.StartsWith(ColorPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string digits = content[ColorPrefix.Length..];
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
            || !content.StartsWith(DbNumPrefix, StringComparison.Ordinal))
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
        while (end < section.Length && section[end] == character)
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
