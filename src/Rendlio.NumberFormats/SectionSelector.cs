namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §6's section-selection algorithm: which of a program's non-text sections renders a numeric
/// value, and which value that section is handed.
/// </summary>
/// <remarks>
/// <para>The two things §6 decides are inseparable, which is why one type returns both. Selection is
/// also what negates: §6 step 2 hands the negative branch <c>|v|</c> and requires the section to
/// supply its own sign, while §6 step 1's conditional mode never negates at all — so a caller that
/// took only the section and rendered the cell's value would print the two-section accounting
/// format's minus twice, and one that always took <c>|v|</c> would lose the conditional fallback's.
/// §7 step 8 then emits a minus for whatever it is given, which is why "sign-preserved" and
/// "applied to <c>|v|</c>" are expressed here as the value handed on.</para>
/// <para>Allocation-free: the positional list §6 indexes is §3's section array with the text
/// sections skipped, and at most four sections exist (§3), so <see cref="At"/> walks it rather than
/// materialising it once per rendered cell.</para>
/// </remarks>
internal static class SectionSelector
{
    /// <summary>
    /// §6 step 1.4's fill character: every section carried a condition and none matched, so the
    /// output is <c>[OutFill('#')]</c>.
    /// </summary>
    /// <remarks>
    /// The character is §6's own; the <em>count</em> is layout's (§17) and what Excel actually
    /// prints for this path — fill character and count both — is <b>OPEN-3</b>. Shipping §6's text
    /// verbatim is the documented fallback, not a claim about Excel.
    /// </remarks>
    internal const char NoMatchFill = '#';

    /// <summary>
    /// How many sections §6's positional list holds: the program's sections with the text sections
    /// removed (§3). Zero means the code is text-only, which routes a numeric value through §12
    /// rather than through §6.
    /// </summary>
    /// <param name="format">The program.</param>
    /// <returns>§6's <c>k</c>.</returns>
    internal static int NumericSectionCount(CompiledFormat format)
    {
        int count = 0;
        for (int index = 0; index < format.Sections.Length; index++)
        {
            if (IsPositional(format.Sections[index]))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Runs §6 over a value.</summary>
    /// <param name="value">§6's <c>v</c> — the cell's raw, unscaled value.</param>
    /// <param name="format">The program. Its positional list is non-empty (see
    /// <see cref="NumericSectionCount"/>).</param>
    /// <returns>The selection.</returns>
    internal static SectionSelection Select(double value, CompiledFormat format)
    {
        FormatSection first = At(format, 0)
            ?? throw new InvalidOperationException(
                "FS-02 §6 selects among the non-text sections and a text-only code has none; the "
                + "caller routes that value through §12 instead (see NumericSectionCount).");
        FormatSection? second = At(format, 1);

        // §6 step 1: conditional mode when S[0] or S[1] carries an explicit condition. §4's hostile
        // limits allow a condition on those two positions only, so there is nothing further to test.
        //
        // Read off the positional list rather than off CompiledFormat.HasConditions, which is the
        // whole program's answer and includes a text section's condition: §3 removes text sections
        // before §6 runs, so `[>1]@;0` is an implicit one-section code even though the program does
        // carry a condition. HasConditions stays what §5 declares it to be — a property of the
        // program for its callers — and §6 asks its own question.
        if (first.Condition is not null || second?.Condition is not null)
        {
            return Conditional(value, format, first, second);
        }

        // §6 step 2: implicit mode, by section count.
        int count = NumericSectionCount(format);
        return count switch
        {
            // 2.1 — one section takes every value, and §7 step 8 emits the minus for a negative.
            1 => new SectionSelection(first, value),

            // 2.2 — `v ≥ 0` is S[0]'s, and a negative goes to S[1] as |v| with NO automatic minus:
            // the section supplies `-` or `()` itself. −0.0 is `≥ 0` under IEEE and takes S[0].
            2 => value >= 0
                ? new SectionSelection(first, value)
                : new SectionSelection(Required(second, 1), Math.Abs(value)),

            // 2.3 — three or more sections split strictly: `v > 0`, `v < 0` on |v|, and `v = 0`
            // against the literal zero §6 names rather than against ±0.0's bits.
            _ => value > 0 ? new SectionSelection(first, value)
                : value < 0 ? new SectionSelection(Required(second, 1), Math.Abs(value))
                : new SectionSelection(Required(At(format, 2), 2), 0d),
        };
    }

    /// <summary>
    /// §6 step 1's conditional mode, sub-steps 1.1 to 1.4 in order. Nothing here negates: the value
    /// is passed through as it stands, so an unmatched negative renders with the automatic leading
    /// minus §7 step 8 emits — <c>[&gt;=100]"big";0</c> on −3 is <c>-3</c> (§18 row 37).
    /// </summary>
    private static SectionSelection Conditional(
        double value,
        CompiledFormat format,
        FormatSection first,
        FormatSection? second)
    {
        // 1.1 — S[0]'s own condition, when it has one.
        if (first.Condition is SectionCondition condition0 && Matches(condition0, value))
        {
            return new SectionSelection(first, value);
        }

        // 1.2 — else S[1]'s.
        if (second?.Condition is SectionCondition condition1 && Matches(condition1, value))
        {
            return new SectionSelection(second, value);
        }

        // 1.3 — else the first LATER section without a condition. §6 spells the search as "first of
        // S[1]/S[2]", which is the whole tail: §3 makes the fourth of four sections a text section,
        // so the positional list is at most three long and position 2 is its last. S[0] is
        // deliberately not searched — the step says "later", and that is what OPEN-21 is about.
        for (int position = 1; At(format, position) is FormatSection later; position++)
        {
            if (later.Condition is null)
            {
                return new SectionSelection(later, value);
            }
        }

        // 1.4 — the step's Else, and the caller emits W2105. Its parenthetical reads "every section
        // conditional, none matched", which `0.0;[>100]"big"` on −5 is not: S[0] is unconditional
        // and 1.3 declined to look at it. The literal control flow ships and <b>OPEN-21</b> carries
        // the probe, because the other reading renders a section the algorithm never selected with
        // no W-code to say so — which FS-00 §3's no-silent-approximation rule forbids.
        return new SectionSelection(Section: null, value);
    }

    /// <summary>
    /// §6 step 3: the condition is evaluated on the raw, unscaled value with IEEE comparison —
    /// <c>=</c> is exact <see cref="double"/> equality and <c>&lt;&gt;</c> is <c>!=</c>.
    /// </summary>
    /// <remarks>
    /// "Raw, unscaled" is why this takes the value the cell holds rather than anything §7 produced:
    /// <c>[&gt;=1000]0.0,</c> on 1500 matches on 1500 and then renders 1.5. The two equality
    /// operators are written as §6 step 3 spells them — exact <see cref="double"/> equality, no
    /// tolerance — because a tolerance would be a rule FS-02 does not state.
    /// </remarks>
    private static bool Matches(SectionCondition condition, double value) => condition.Op switch
    {
        CondOp.Less => value < condition.Operand,
        CondOp.LessOrEqual => value <= condition.Operand,
        CondOp.Greater => value > condition.Operand,
        CondOp.GreaterOrEqual => value >= condition.Operand,
        CondOp.Equal => value == condition.Operand,
        CondOp.NotEqual => value != condition.Operand,
        _ => throw new InvalidOperationException(
            FormattableString.Invariant($"Unhandled condition operator {condition.Op}.")),
    };

    /// <summary>
    /// An implicit-mode position §6 step 2 names at a given section count. Non-null by construction:
    /// <see cref="NumericSectionCount"/> counts exactly the positions <see cref="At"/> answers, so
    /// <c>count ≥ 2</c> guarantees <c>S[1]</c> and <c>count ≥ 3</c> guarantees <c>S[2]</c>.
    /// </summary>
    /// <remarks>
    /// The throw guards that invariant rather than handling a case, and it is worth spelling because
    /// of what the alternative looks like: a null section is how step 1.4's hash fill is expressed,
    /// so a count that drifted from <see cref="At"/> would turn an ordinary three-section code into a
    /// hashed cell with a W2105 — a wrong answer that reads like a right one.
    /// </remarks>
    private static FormatSection Required(FormatSection? section, int position) =>
        section ?? throw new InvalidOperationException(
            FormattableString.Invariant(
                $"FS-02 §6 step 2 names S[{position}] at this section count, but the program has no such section."));

    /// <summary>
    /// §6's <c>S[position]</c>: the position'th section of the program with the text sections
    /// removed (§3), or null when the list is shorter than that.
    /// </summary>
    private static FormatSection? At(CompiledFormat format, int position)
    {
        int seen = 0;
        for (int index = 0; index < format.Sections.Length; index++)
        {
            if (!IsPositional(format.Sections[index]))
            {
                continue;
            }

            if (seen == position)
            {
                return format.Sections[index];
            }

            seen++;
        }

        return null;
    }

    /// <summary>
    /// §3's removal rule, stated once: whether a section is in §6's positional list at all.
    /// </summary>
    /// <remarks>
    /// <para><b>Every</b> text section leaves the list, not only the first. §3 says it in the plural
    /// — "Text sections are removed from the numeric positional list above" — and then spells the
    /// plural out: "every one of them, not only the one a text value takes", with <c>0;@;@</c> at
    /// <c>k = 1</c> and <c>0;0;@;@</c> at <c>k = 2</c>. §6's input line shuts the same door from the
    /// other side: "so no <c>S[i]</c> is ever a text section and no sub-step below can select one".
    /// Testing <see cref="CompiledFormat.TextSectionIndex"/> instead would remove only the first,
    /// because that index is §12 rule 1's question — <em>which</em> text section a text value takes
    /// — and a program may hold more than one (<b>OPEN-6</b> names <c>0;@;@</c>). Under that reading
    /// <c>0;@;@</c> on −5 is §6 step 2.2 and selects an <c>@</c> section for a number — a rendering
    /// §12 rule 4 reaches only when the program has no positional section at all, and which §6
    /// therefore has no step for.</para>
    /// <para>The predicate is a method rather than the same comparison written twice because the two
    /// callers must agree exactly: <see cref="Required"/> rests on
    /// <see cref="NumericSectionCount"/> counting precisely the positions <see cref="At"/> answers,
    /// and a count that drifted from the walk is how an ordinary code becomes a hashed cell.</para>
    /// <para><see cref="SectionKind.Text"/> is §3's own predicate and not a proxy for it: §5 step 3
    /// gives that kind to every section carrying <c>@</c> and to §3's positional fourth section,
    /// which §3's count table makes text without one.</para>
    /// </remarks>
    /// <param name="section">A section of the program, in source order.</param>
    /// <returns>Whether §6's list holds it.</returns>
    private static bool IsPositional(FormatSection section) => section.Kind != SectionKind.Text;
}

/// <summary>What FS-02 §6 chose for one value.</summary>
/// <param name="Section">
/// The section that renders, or <see langword="null"/> for §6 step 1.4 — every section conditional
/// and none matched, whose output is <see cref="SectionSelector.NoMatchFill"/> and a W2105.
/// </param>
/// <param name="Value">
/// The value that section is handed: the cell's value where §6 preserves the sign, and <c>|v|</c>
/// where §6 step 2 sends a negative to the second section. §7 step 8 emits a minus for whatever
/// this is, so the distinction lives here and nowhere else.
/// </param>
internal readonly record struct SectionSelection(FormatSection? Section, double Value);
