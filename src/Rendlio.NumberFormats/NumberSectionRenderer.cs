namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §7's render steps for a plain <see cref="SectionKind.Number"/> section: trailing-comma
/// scaling, percent scaling, half-away rounding, right-to-left integer assignment, culture
/// grouping, sign placement, fraction emission, and the literals, fills, skips and percents that
/// sit between them.
/// </summary>
/// <remarks>
/// <para><b>Every arithmetic step is exact decimal-string arithmetic.</b> §7's preamble is binding:
/// "All decimal work is done on a 15-significant-digit decimal string, never on doubles, to
/// reproduce Excel's display arithmetic". So the double is turned into a <see cref="Decimal15"/>
/// once, at the top, and steps 2 and 3 are power-of-ten exponent shifts on that triple rather than
/// a division and a multiplication on the double. §7 prints its steps in the order 2, 3, then
/// 4 ("<c>D = decimal15(v')</c>"), which read literally would scale in binary first; taking the
/// triple first is the reading the preamble demands and the one
/// <see cref="Decimal15.MultiplyByPowerOfTen(int)"/> was built for. The two orders agree wherever
/// the binary division is exact, so every §18 row holds under either; where they differ this one is
/// the exact answer.</para>
/// <para>Steps 2 and 3 compose into a single shift. Both are scalings by a power of ten on the same
/// value, so <c>×100^PercentCount ÷ 1000^ScaleCommas</c> is <c>×10^(2·percent − 3·commas)</c>
/// exactly, whichever order it is applied in.</para>
/// <para>Steps 6–9 themselves live in <see cref="NumericFields"/>, because §8's mantissa and §9's
/// integer part are emitted by the same rules — §8 step 6 says so in as many words.</para>
/// </remarks>
internal static class NumberSectionRenderer
{
    /// <summary>Renders a number through a plain numeric section (§7 steps 1–10).</summary>
    /// <param name="value">The cell's value, already negated by §6 where that applies.</param>
    /// <param name="section">The selected section. Its <see cref="FormatSection.Kind"/> is
    /// <see cref="SectionKind.Number"/>, so §5 step 5 gave it a <see cref="NumberSpec"/>.</param>
    /// <returns>The display segments, in FS-02 §18's canonical form.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="value"/> is not finite. FS-01 §4.3 admits only a round-trip finite parse into
    /// a numeric cell, so reaching this is a broken caller contract rather than a hostile file.
    /// </exception>
    internal static List<OutSegment> Render(double value, FormatSection section)
    {
        NumberSpec spec = section.Number
            ?? throw new InvalidOperationException(
                $"A {SectionKind.Number} section always carries a NumberSpec (FS-02 §5 step 5).");

        // §7 steps 1–3: the value as it stands, scaled by the trailing commas and the percents.
        Decimal15 scaled = Decimal15.FromDouble(value)
            .MultiplyByPowerOfTen((2 * spec.PercentCount) - (3 * spec.ScaleCommas));

        // §7 steps 4–5: round half-away-from-zero at the fraction placeholders, carries propagating
        // into the integer digits naturally — 9.96 under `0.0` is 10.0.
        Decimal15 rounded = scaled.RoundToFractionDigits(spec.FracPlaceholders);

        // §7 step 8 reads "if the value being rendered is negative", and steps 6, 7 and 9 all render
        // `rounded` — so the sign is the rounded value's. The alternative reading, the cell value's
        // sign, prints `-0.0` for −0.04 under `0.0`; which one Excel prints is OPEN-17, and this is
        // the reading under which step 8 speaks about the same value the steps around it emit.
        bool negative = rounded.IsNegative;

        string[] slots = NumericFields.Slots(
            section.Tokens,
            DigitZone.Whole,
            spec.IntPlaceholders,
            rounded.IntegerDigits());
        int integerDigitCount = NumericFields.DigitCount(slots);
        slots = NumericFields.GroupAndSign(
            slots,
            spec.Grouping,
            section.Culture,
            negative,
            integerDigitCount);

        // §7 step 8: with no integer digit on show the minus goes before the decimal point instead.
        bool signPending = negative && integerDigitCount == 0;

        string fraction = rounded.FractionDigits(spec.FracPlaceholders);
        int significant = NumericFields.SignificantFractionDigits(rounded);

        var writer = new OutSegmentWriter();
        int wholeIndex = 0;
        int fractionIndex = 0;

        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case DigitToken { Zone: DigitZone.Whole }:
                    writer.Append(slots[wholeIndex]);
                    wholeIndex++;
                    break;

                case DigitToken { Zone: DigitZone.Frac } digit:
                    NumericFields.AppendFractionDigit(
                        writer,
                        digit.Placeholder,
                        fraction,
                        fractionIndex,
                        significant);
                    fractionIndex++;
                    break;

                case DecimalPointToken:
                    if (spec.IntPlaceholders == 0)
                    {
                        // OPEN-18: step 6 emits the integer digits "at the leftmost integer
                        // placeholder", and a section such as `.00` has none. Dropping them would
                        // render 1234.5 as `.50` — a fidelity loss with no W21xx code to report it,
                        // which FS-00 §3's no-silent-approximation rule forbids — so they are
                        // emitted where the numeric core begins, immediately before the point.
                        writer.Append(slots[0]);
                    }

                    if (signPending)
                    {
                        writer.Append(NumericFields.Minus);
                        signPending = false;
                    }

                    writer.Append(section.Culture.DecimalSep);
                    break;

                case PercentToken:
                    // §4 and §7 step 10: each `%` scales the value once and emits its literal here.
                    writer.Append('%');
                    break;

                case LiteralToken literal:
                    writer.Append(literal.Text);
                    break;

                case FillToken fill:
                    // §4 keeps only the first `*` per section, and the scanner is where that is
                    // decided (W2108), so every fill token reaching a renderer is honoured.
                    writer.Break(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {SectionKind.Number} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies an exponent marker, a fraction slash, a date "
                        + "field, `@` and `General` into another kind.");
            }
        }

        return writer.Complete();
    }
}
