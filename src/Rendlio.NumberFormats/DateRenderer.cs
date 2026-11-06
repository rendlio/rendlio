using System.Globalization;
using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §10's rendering of a <see cref="SectionKind.Date"/> section: pick the finest displayed
/// unit (§10.2 step 1), decompose the serial through <see cref="DateSerial"/>, and emit each token.
/// </summary>
/// <remarks>
/// <para>§10.3's <c>m</c>/<c>mm</c> decision is not here: the compiler runs it as §5 step 4 and the
/// token stream this reads already says <see cref="DateField.MonthNum"/> or
/// <see cref="DateField.Minute"/>. §10.4's twelve-hour switch is a section-level flag for the same
/// reason — the designator that causes it may sit after the hour it changes.</para>
/// <para>Elapsed sections (§10.5) are <see cref="SectionKind.Elapsed"/> and do not come here: their
/// first token absorbs all higher units, so they never map a serial to a calendar date at all.
/// <see cref="ElapsedRenderer"/> renders those, and shares this type's zero-padding, designator and
/// hash-fill decisions rather than restating them — §10.5 rule 3 is one sentence about the padding
/// §4 already gives every field, and rule 4's 1900 half is §10.1 rule 1.</para>
/// </remarks>
internal static class DateRenderer
{
    /// <summary>Renders one cell through a date section.</summary>
    /// <param name="value">The cached value, a serial in days.</param>
    /// <param name="section">The selected section.</param>
    /// <param name="date1904">The workbook's date system (§10.1).</param>
    /// <returns>The display, its class, and any per-occurrence diagnostic.</returns>
    internal static FormatResult Render(double value, FormatSection section, bool date1904)
    {
        DisplayUnit unit = DateSerial.FinestUnit(section.Tokens);
        DateSerialParts parts = DateSerial.Decompose(value, unit, date1904);
        if (parts.Status != DateSerialStatus.Mapped)
        {
            return HashFill(value, section, parts.Status);
        }

        var segments = new List<OutSegment>();
        var text = new StringBuilder();
        if (parts.Negative)
        {
            // §10.1 rule 7, worded the way §10.5 rule 4 words the elapsed case it is: the `-` is
            // emitted ahead of the WHOLE rendering, so a section opening with a literal renders the
            // minus before it. Reachable only under 1904 — rule 1's 1900 arm hashed above.
            text.Append('-');
        }

        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case DateToken field:
                    text.Append(Field(field, parts, section));
                    break;

                case LiteralToken literal:
                    text.Append(literal.Text);
                    break;

                case FillToken fill:
                    Flush(segments, text);
                    segments.Add(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    Flush(segments, text);
                    segments.Add(new OutSkip(skip.Ch));
                    break;

                case PercentToken:
                    // §4 emits the `%` at its position. It does not scale anything here: §10.2
                    // step 2's formula reads `v`, not a percent-scaled `v`, so composing the two
                    // normative rules leaves the literal and nothing else. (§5 step 3 lets a
                    // section carry both because it classifies on the date field first.)
                    text.Append('%');
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {SectionKind.Date} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 and the compiler's own rejections leave it only date "
                        + "fields, literals, fills, skips and a percent.");
            }
        }

        Flush(segments, text);
        return new FormatResult(
            segments,
            section.Color,
            // §2's biconditional: a number is class Date exactly when the applied section is a
            // date or elapsed section. §1 makes every Date rendering hash-eligible (§17 rule 1).
            ValueClass.Date,
            NumericHashEligible: true,
            Diagnostics: []);
    }

    /// <summary>One date field, rendered (§4's token table, §10.1, §10.4, §10.6).</summary>
    private static string Field(DateToken token, DateSerialParts parts, FormatSection section)
    {
        CultureSpec culture = section.Culture;
        return token.Field switch
        {
            // §4: 1–2 `y` render 2 digits, 3 or more render 4. The tokenizer already reduced the
            // run to 2 or 4, so Length is the pad width and the year is taken modulo it.
            DateField.Year => Pad(
                token.Length == 2 ? parts.Year % 100 : parts.Year,
                token.Length),

            DateField.MonthNum => Pad(parts.Month, token.Length),
            DateField.MonthAbbr => culture.MonthAbbr[parts.Month - 1],
            DateField.MonthFull => culture.MonthNames[parts.Month - 1],

            // §4's `mmmmm`: the first GRAPHEME of the full name, not the first char — a name whose
            // first letter carries a combining mark, or is outside the BMP, must not be cut in half.
            DateField.MonthInitial => FirstGrapheme(culture.MonthNames[parts.Month - 1]),

            // §10.1 rule 2's day zero renders as a zero here, which is the whole reason Day is an
            // int rather than a validated 1–31.
            DateField.DayNum => Pad(parts.Day, token.Length),
            DateField.DayAbbr => culture.DayAbbr[parts.Weekday],
            DateField.DayFull => culture.DayNames[parts.Weekday],

            DateField.Hour => Pad(DisplayedHour(parts.Hour24, section.TwelveHour), token.Length),
            DateField.Minute => Pad(parts.Minute, token.Length),
            DateField.Second => Pad(parts.Second, token.Length),

            // §10.6: the seconds, then the culture's decimal separator, then n already-rounded
            // digits — §10.2 step 2 did the rounding, so this only zero-pads what is left.
            DateField.SubSecond => culture.DecimalSep + Pad(parts.SubSecond, token.Length),

            // §10.4. Lowercase `am/pm` renders the culture designators too, exactly as the FS text
            // says and as the tokenizer's case-insensitive match implements; whether Excel
            // lowercases them is OPEN-7, and this is the documented behaviour shipping meanwhile.
            DateField.AmPm => parts.Hour24 < 12 ? culture.AmDesignator : culture.PmDesignator,

            // §10.4: `A/P` renders `A`/`P` and `a/p` renders `a`/`p` — the case as the code writes
            // it, which Length carries because DateToken has no other slot for it.
            DateField.ApShort => Designator((char)token.Length, parts.Hour24),

            _ => throw new InvalidOperationException(
                $"FS-02 §10 has no rendering for {token.Field} in a {SectionKind.Date} section; "
                + "the elapsed fields belong to §10.5 and reach the renderer as "
                + $"{SectionKind.Elapsed}."),
        };
    }

    /// <summary>§10.4: <c>h12 = ((h24 + 11) mod 12) + 1</c> when the section carries a designator.</summary>
    /// <param name="hour24">The hour of the day, 0–23.</param>
    /// <param name="twelveHour">Whether the section carries a designator.</param>
    /// <returns>The hour to display.</returns>
    internal static int DisplayedHour(int hour24, bool twelveHour) =>
        twelveHour ? ((hour24 + 11) % 12) + 1 : hour24;

    /// <summary>The <c>A/P</c> letter for the hour, in the case the code wrote the AM letter in.</summary>
    /// <param name="am">The AM letter as the code writes it.</param>
    /// <param name="hour24">The hour of the day, 0–23.</param>
    /// <returns>The letter.</returns>
    internal static string Designator(char am, int hour24) =>
        hour24 < 12 ? am.ToString() : (am == 'a' ? "p" : "P");

    /// <summary>
    /// The first text element of a string — <see cref="StringInfo"/>'s grapheme clustering, which
    /// is Unicode data built into the runtime rather than ICU locale data, so it does not move with
    /// the host (FS-00 §3 R4).
    /// </summary>
    private static string FirstGrapheme(string name) =>
        name.Length == 0 ? string.Empty : StringInfo.GetNextTextElement(name, 0);

    /// <summary>
    /// A field zero-padded to its token's run length; wider values emit in full. It is also §10.5
    /// rule 3's whole content, which is why the elapsed renderer shares it rather than restating
    /// the same sentence about a two-letter bracket form.
    /// </summary>
    /// <param name="value">The field.</param>
    /// <param name="width">The token's run length.</param>
    /// <returns>The digits.</returns>
    internal static string Pad(long value, int width) =>
        value.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');

    /// <summary>
    /// §10.1 rule 1 and rule 6: the whole cell is a hash fill, hash-eligible, and the class is
    /// still Date because §2's biconditional is about the applied section, not about the outcome.
    /// §10.5 rule 4's 1900 half is the same decision reached from the elapsed renderer, which is
    /// why the choice between W2106 and W2111 lives here once.
    /// </summary>
    /// <param name="value">The cached value, for W2111's <c>{value}</c> hole.</param>
    /// <param name="section">The selected section, whose colour covers the fill too.</param>
    /// <param name="status">Why there is no rendering.</param>
    /// <returns>The hash fill and its diagnostic.</returns>
    /// <remarks>
    /// The date system is not a parameter. Since §10.1 rule 7 the only negative a decomposition
    /// reports is a 1900 one — under 1904 the sign renders — so
    /// <see cref="DateSerialStatus.Negative"/> alone tells rule 1's W2106 from rule 6's W2111, and
    /// there is no second input that could disagree with it.
    /// </remarks>
    internal static FormatResult HashFill(
        double value,
        FormatSection section,
        DateSerialStatus status)
    {
        bool negativeUnder1900 = status == DateSerialStatus.Negative;
        IReadOnlyList<object?> arguments = negativeUnder1900 ? [] : [value];
        var diagnostic = new FormatDiagnostic(
            negativeUnder1900
                ? DiagnosticKind.NegativeDateUnder1900
                : DiagnosticKind.DateSerialOutOfRange,
            negativeUnder1900
                ? NumberFormatWarnings.NegativeDateUnder1900
                : NumberFormatWarnings.DateSerialOutOfRange,
            Status: null,
            arguments);

        return new FormatResult(
            [new OutFill('#')],
            section.Color,
            ValueClass.Date,
            NumericHashEligible: true,
            [diagnostic]);
    }

    private static void Flush(List<OutSegment> segments, StringBuilder text)
    {
        if (text.Length > 0)
        {
            segments.Add(new OutText(text.ToString()));
            text.Clear();
        }
    }
}
