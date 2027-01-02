namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §6: which section a number is printed through, and whether a minus stands before it.
/// </summary>
/// <remarks>
/// A section always prints the magnitude. The minus is the selection's: it is printed before the whole
/// section, literals included, unless the section is one that only negative numbers can reach — such a
/// section says itself how it shows a negative.
/// </remarks>
internal static class SectionSelector
{
    /// <summary>The character §6 fills a cell with when no section takes the value.</summary>
    internal const char NoMatchFill = '#';

    /// <summary>
    /// How many sections take numbers. §3 removes every text section from the list, wherever it stands.
    /// </summary>
    /// <param name="format">The program.</param>
    /// <returns>The count.</returns>
    internal static int NumericSectionCount(CompiledFormat format)
    {
        int count = 0;
        foreach (FormatSection section in format.Sections)
        {
            if (section.Kind != SectionKind.Text)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Selects the section for a number.</summary>
    /// <param name="value">The cell's value.</param>
    /// <param name="format">The program, with at least one numeric section.</param>
    /// <returns>The selection.</returns>
    internal static SectionSelection Select(double value, CompiledFormat format)
    {
        FormatSection? first = null;
        FormatSection? second = null;
        FormatSection? third = null;
        foreach (FormatSection section in format.Sections)
        {
            if (section.Kind == SectionKind.Text)
            {
                continue;
            }

            if (first is null)
            {
                first = section;
            }
            else if (second is null)
            {
                second = section;
            }
            else
            {
                third ??= section;
            }
        }

        if (first is null)
        {
            throw new InvalidOperationException(
                "FS-02 §6 selects among the numeric sections and a text-only code has none; the caller "
                + "routes that value through §12 instead (see NumericSectionCount).");
        }

        bool negative = value < 0;
        if (second is null)
        {
            // General and nothing else behaves as though a section for texts stood beside it (measured).
            return Only(first, value, format.TextSectionIndex != CompiledFormat.NoTextSection || first.IsPlainGeneral);
        }

        if (first.Condition is SectionCondition one)
        {
            if (Matches(one, value))
            {
                return Through(first, negative && !NegativeOnly(one));
            }
        }
        else if (value > 0 || (value == 0 && third is null && second.Condition is null))
        {
            return Through(first, minus: false);
        }

        if (second.Condition is SectionCondition two)
        {
            return Matches(two, value) ? Through(second, negative && !NegativeOnly(two))
                : third is null ? new SectionSelection(SelectionKind.None, Section: null, Minus: false)
                : Through(third, negative);
        }

        if (third is not null)
        {
            return Through(negative ? second : third, minus: false);
        }

        // The second of two sections is the negatives' own while the first has no condition, and takes
        // whatever is left over when it has one.
        return Through(
            second,
            negative && first.Condition is SectionCondition before && !RestIsUnsigned(before));
    }

    /// <summary>
    /// A code with one numeric section. A number its condition refuses is printed as <c>General</c> —
    /// or not at all when the code has a text section beside it, or is <c>General</c> itself.
    /// </summary>
    private static SectionSelection Only(FormatSection section, double value, bool isStrict)
    {
        bool negative = value < 0;
        if (section.Condition is not SectionCondition condition)
        {
            return Through(section, negative);
        }

        if (Matches(condition, value))
        {
            return Through(section, negative && (isStrict || !NegativeOnly(condition)));
        }

        return isStrict
            ? new SectionSelection(SelectionKind.None, Section: null, Minus: false)
            : new SectionSelection(SelectionKind.General, Section: null, negative && !RestIsUnsigned(condition));
    }

    private static SectionSelection Through(FormatSection section, bool minus) =>
        new(SelectionKind.Section, section, minus);

    /// <summary>Whether only a negative number can meet the condition.</summary>
    private static bool NegativeOnly(SectionCondition condition) => condition.Op switch
    {
        CondOp.Less => condition.Operand <= 0,
        CondOp.LessOrEqual or CondOp.Equal => condition.Operand < 0,
        _ => false,
    };

    /// <summary>
    /// Whether the numbers a first condition leaves over are printed without a minus. For
    /// <c>&gt;</c>, <c>&gt;=</c> and <c>&lt;&gt;</c> that is when only negatives (and zero) are left
    /// over; for <c>&lt;</c> and <c>&lt;=</c> below zero Excel does it too, though
    /// <c>[&lt;-5]0;0</c> then prints −3 as <c>3</c>.
    /// </summary>
    private static bool RestIsUnsigned(SectionCondition condition) => condition.Op switch
    {
        CondOp.Greater or CondOp.GreaterOrEqual or CondOp.Less => condition.Operand <= 0,
        CondOp.LessOrEqual or CondOp.NotEqual => condition.Operand < 0,
        _ => false,
    };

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
}

/// <summary>What §6 decided.</summary>
internal enum SelectionKind
{
    /// <summary>The number is printed through <see cref="SectionSelection.Section"/>.</summary>
    Section,

    /// <summary>The only section's condition failed: the number is printed as <c>General</c>.</summary>
    General,

    /// <summary>No section takes the number: the cell is filled with <c>#</c>.</summary>
    None,
}

/// <summary>§6's decision.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Section">The section, for <see cref="SelectionKind.Section"/>.</param>
/// <param name="Minus">Whether a negative number's minus is printed before the section.</param>
internal readonly record struct SectionSelection(SelectionKind Kind, FormatSection? Section, bool Minus);
