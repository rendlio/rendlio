namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §10.5's rendering of a <see cref="SectionKind.Elapsed"/> section: the first elapsed token
/// absorbs all higher units, the ones after it are modulo their parent, and a negative value is
/// either a hash fill or a leading minus depending on the date system.
/// </summary>
/// <remarks>
/// <para><b>One count, read at three scales.</b> <see cref="DateSerial.DecomposeElapsed"/> returns
/// rule 1's three absorbing totals — hours, minutes and seconds of <c>|t|</c> — and rule 2's
/// modulo-their-parent fields are those same totals reduced here: <c>mm</c> after <c>[h]</c> is
/// <c>Minutes mod 60</c>, which is exactly what §10.2 step 4 computes for a plain minute token,
/// because 1440 · floor(t) is a multiple of 60. So rule 2 and step 4 agree by construction rather
/// than by two implementations happening to match, and a section mixing bracketed and plain tokens
/// has one arithmetic behind both.</para>
/// <para><b>What the section may carry.</b> Elapsed tokens, the plain hour/minute/second tokens and
/// a §10.6 subsecond field, §10.4's designators, literals, fills, skips and a percent. A calendar
/// field is rejected at compile time (§10.5 rule 6): rule 1's first token has already counted those
/// days into its hours, minutes or seconds, so displaying them again is the same value twice with no
/// W21xx code able to say so. That rejection is what makes this renderer total.</para>
/// </remarks>
internal static class ElapsedRenderer
{
    /// <summary>Renders one cell through an elapsed section.</summary>
    /// <param name="value">The cached value, in days.</param>
    /// <param name="section">The selected section.</param>
    /// <param name="date1904">The workbook's date system (§10.1, §10.5 rule 4).</param>
    /// <returns>The display, its class, and any per-occurrence diagnostic.</returns>
    internal static FormatResult Render(double value, FormatSection section, bool date1904)
    {
        DisplayUnit unit = DateSerial.FinestUnit(section.Tokens);

        // Rule 4's sign is decided from §5's own precompute rather than from the date system: on an
        // elapsed section `Elapsed1904Negatable` IS `date1904` (Compile sets it from that input and
        // the program is immutable), and FS-02 §5 declares the flag for exactly this decision.
        // `date1904` is still needed below, where §10.1 rule 1's W2106 and rule 6's W2111 are told
        // apart — that choice is the date system's and not this flag's.
        ElapsedParts parts = DateSerial.DecomposeElapsed(value, unit, section.Elapsed1904Negatable);
        if (parts.Status != DateSerialStatus.Mapped)
        {
            return DateRenderer.HashFill(value, section, parts.Status, date1904);
        }

        int absorbing = FirstElapsed(section.Tokens);
        var writer = new OutSegmentWriter();
        if (parts.Negative)
        {
            // Rule 4: "emit `-` then rules 1–3 on |t|" — ahead of the whole rendering, so a section
            // opening with a literal renders the minus before it. Reachable only under the 1904
            // system; rule 4's other half hashed above.
            writer.Append('-');
        }

        for (int index = 0; index < section.Tokens.Length; index++)
        {
            switch (section.Tokens[index])
            {
                case DateToken field:
                    writer.Append(Field(field, parts, section, index == absorbing));
                    break;

                case LiteralToken literal:
                    writer.Append(literal.Text);
                    break;

                case FillToken fill:
                    writer.Break(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    break;

                case PercentToken:
                    // §4 emits the `%` at its position and it scales nothing here, for the reason it
                    // scales nothing in a date section: §10.2 step 2's formula reads `v`, not a
                    // percent-scaled `v`.
                    writer.Append('%');
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {SectionKind.Elapsed} section cannot carry a "
                        + $"{section.Tokens[index].GetType().Name}; FS-02 §5 step 3 and the "
                        + "compiler's own rejections leave it only date fields, literals, fills, "
                        + "skips and a percent.");
            }
        }

        return new FormatResult(
            writer.Complete(),
            section.Color,
            // §2's biconditional: a number is class Date exactly when the applied section is a date
            // or elapsed section. §1 makes every such rendering hash-eligible (§17 rule 1).
            ValueClass.Date,
            NumericHashEligible: true,
            Diagnostics: []);
    }

    /// <summary>
    /// Rule 1's "the <b>first</b> elapsed token in the section" — in source order, which is what
    /// §10.5 says and not the largest unit the section spells. <c>[mm]:[h]</c> therefore absorbs
    /// into its minutes and reads the hours modulo the day.
    /// </summary>
    /// <param name="tokens">The section's tokens.</param>
    /// <returns>
    /// The index of the absorbing token; −1 for a section carrying none, which §5 step 3 does not
    /// classify <see cref="SectionKind.Elapsed"/>.
    /// </returns>
    private static int FirstElapsed(FormatToken[] tokens)
    {
        for (int index = 0; index < tokens.Length; index++)
        {
            if (tokens[index] is DateToken
                {
                    Field: DateField.ElapsedHour or DateField.ElapsedMinute or DateField.ElapsedSecond,
                })
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>One field of an elapsed section, rendered (§10.5 rules 1–3 and 5, §10.6, §10.4).</summary>
    /// <param name="token">The token.</param>
    /// <param name="parts">The decomposition.</param>
    /// <param name="section">The selected section, for its culture and its 12-hour flag.</param>
    /// <param name="absorbing">
    /// Whether this is rule 1's first elapsed token, the one that takes every higher unit.
    /// </param>
    /// <returns>The characters.</returns>
    private static string Field(
        DateToken token,
        ElapsedParts parts,
        FormatSection section,
        bool absorbing)
    {
        // Rule 5: the hour of day is the elapsed hours modulo the day, which is §10.2 step 4's
        // `h24` — 24 · floor(t) is a multiple of 24 — so the designators and the plain hour token
        // read one count with the rest of the section.
        long hourOfDay = parts.Hours % 24;
        return token.Field switch
        {
            // Rules 1 and 2, at the three scales rule 1 names. `absorbing` is the only thing that
            // separates them, so a bracketed token after the first behaves as its plain spelling.
            DateField.ElapsedHour => DateRenderer.Pad(
                absorbing ? parts.Hours : hourOfDay,
                token.Length),
            DateField.ElapsedMinute => DateRenderer.Pad(
                absorbing ? parts.Minutes : parts.Minutes % 60,
                token.Length),
            DateField.ElapsedSecond => DateRenderer.Pad(
                absorbing ? parts.Seconds : parts.Seconds % 60,
                token.Length),

            // Rule 5's plain tokens: rule 2's modulo-their-parent for the spellings rule 2 does not
            // name. An elapsed token is never 12-hour switched — §10.4's `h12` is defined on `h24`
            // and rule 1's absorbing count is not it — so the switch reaches this token only.
            DateField.Hour => DateRenderer.Pad(
                DateRenderer.DisplayedHour((int)hourOfDay, section.TwelveHour),
                token.Length),
            DateField.Minute => DateRenderer.Pad(parts.Minutes % 60, token.Length),
            DateField.Second => DateRenderer.Pad(parts.Seconds % 60, token.Length),

            // §10.6: the culture's decimal separator, then n already-rounded digits — §10.2 step 2
            // did the rounding, so this only zero-pads what is left and the seconds beside it do not
            // round to an integer.
            DateField.SubSecond => section.Culture.DecimalSep
                + DateRenderer.Pad(parts.SubSecond, token.Length),

            DateField.AmPm => hourOfDay < 12
                ? section.Culture.AmDesignator
                : section.Culture.PmDesignator,
            DateField.ApShort => DateRenderer.Designator((char)token.Length, (int)hourOfDay),

            _ => throw new InvalidOperationException(
                $"FS-02 §10.5 has no rendering for {token.Field} in a {SectionKind.Elapsed} "
                + "section; rule 6 rejects a calendar field there at compile time, because rule 1's "
                + "first elapsed token has already absorbed the units it would display."),
        };
    }
}
