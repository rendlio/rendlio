using System.Globalization;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The formula a text, blank or error rule carries, which is what Excel applies: FS-04 §5.2's and
/// §5.3's types only name the formula Excel writes for them.
/// </summary>
/// <remarks>
/// <para><b>Measured</b> (build 16.0.20625, <c>tools/oracle-probe/fs04-cf-paint-author.py</c>), for each
/// of the eight types: a rule without its <c>formula</c> child paints nothing, and one whose formula
/// says the opposite of its type and its <c>@text</c> paints what the formula says. A <c>timePeriod</c>
/// rule is the other way round and is not one of them.</para>
/// <para><b>Excel's own formula is recognised and never evaluated here</b> (ADR-002): it is compared,
/// character by character, with the spellings Excel writes for the type. A rule that has one is
/// answered from the cached value as §5.2 and §5.3 state it; any other formula makes the rule what
/// Excel takes it for, an <c>expression</c> rule, and §5.11's engine answers.</para>
/// </remarks>
internal static class CfRuleFormula
{
    /// <summary>
    /// Whether a rule applies at all: one of the eight types that carries no formula paints no cell.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>Whether it does.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    internal static bool Applies(CfRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return rule.Operands.Count > 0 || Shapes(rule.Type).Length == 0;
    }

    /// <summary>Reads what a rule's formula makes of it.</summary>
    /// <param name="rule">The rule, as the parse and the twin merge left it.</param>
    /// <returns>
    /// The rule to evaluate: its <see cref="CfRule.Text"/> is the needle its formula looks for, or its
    /// type is <see cref="CfRuleType.Expression"/> when the formula is not Excel's own for the type.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    internal static CfRule Read(CfRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        string[] shapes = Shapes(rule.Type);

        // Without a range there is no cell for the formula to name, and none for the rule to apply to.
        if (shapes.Length == 0 || rule.Operands.Count == 0 || CfRanges.BoundingBox(rule.Ranges) is not CellRange box)
        {
            return rule;
        }

        if (rule.Operands.Count == 1 && CfOperandText.Of(rule.Operands[0]) is string formula)
        {
            string canonical = Canonical(formula);
            string cell = box.From.ToA1();
            foreach (string shape in shapes)
            {
                if (Fits(canonical, shape, cell, out string? needle))
                {
                    return rule with
                    {
                        Text = needle is not null && rule.Type is CfRuleType.ContainsText or CfRuleType.NotContainsText
                            ? CfWildcard.Searched(needle)
                            : needle,
                    };
                }
            }
        }

        return rule with { Type = CfRuleType.Expression };
    }

    /// <summary>
    /// What Excel writes for a type: <c>@</c> stands for the cell the rule's formula counts from
    /// (§5.1: the top-left cell of the rectangle around its ranges), <c>"</c> for a string literal and
    /// <c>#</c> for the length of that string.
    /// </summary>
    private static string[] Shapes(CfRuleType type) => type switch
    {
        CfRuleType.ContainsText => ["NOT(ISERROR(SEARCH(\",@)))"],
        CfRuleType.NotContainsText => ["ISERROR(SEARCH(\",@))"],
        CfRuleType.BeginsWith => ["LEFT(@,LEN(\"))=\"", "LEFT(@,#)=\""],
        CfRuleType.EndsWith => ["RIGHT(@,LEN(\"))=\"", "RIGHT(@,#)=\""],
        CfRuleType.ContainsBlanks => ["LEN(TRIM(@))=0"],
        CfRuleType.NotContainsBlanks => ["LEN(TRIM(@))>0"],
        CfRuleType.ContainsErrors => ["ISERROR(@)"],
        CfRuleType.NotContainsErrors => ["NOT(ISERROR(@))"],
        _ => [],
    };

    /// <summary>The formula without the spaces and the letter case that mean nothing outside a string.</summary>
    private static string Canonical(string formula)
    {
        var text = new StringBuilder(formula.Length);
        bool quoted = false;
        foreach (char character in formula)
        {
            quoted ^= character == '"';
            if (quoted || character == '"')
            {
                text.Append(character);
            }
            else if (!char.IsWhiteSpace(character))
            {
                text.Append(character is >= 'a' and <= 'z' ? (char)(character - 'a' + 'A') : character);
            }
        }

        return text.ToString();
    }

    private static bool Fits(string formula, string shape, string cell, out string? needle)
    {
        needle = null;
        int? length = null;
        int at = 0;

        foreach (char expected in shape)
        {
            if (at >= formula.Length)
            {
                return false;
            }

            switch (expected)
            {
                case '@':
                    if (string.CompareOrdinal(formula, at, cell, 0, cell.Length) != 0)
                    {
                        return false;
                    }

                    at += cell.Length;
                    break;

                case '#':
                    int digits = at;
                    while (at < formula.Length && char.IsAsciiDigit(formula[at]))
                    {
                        at++;
                    }

                    if (!int.TryParse(formula.AsSpan(digits, at - digits), NumberStyles.None, CultureInfo.InvariantCulture, out int count))
                    {
                        return false;
                    }

                    length = count;
                    break;

                case '"':
                    if (Literal(formula, ref at) is not string literal || (needle is not null && needle != literal))
                    {
                        return false;
                    }

                    needle = literal;
                    break;

                default:
                    if (formula[at++] != expected)
                    {
                        return false;
                    }

                    break;
            }
        }

        return at == formula.Length && (length is null || length == needle?.Length);
    }

    /// <summary>One string literal, its doubled quotes undone; <see langword="null"/> when none stands here.</summary>
    private static string? Literal(string formula, ref int at)
    {
        if (formula[at] != '"')
        {
            return null;
        }

        var text = new StringBuilder();
        for (at++; at < formula.Length; at++)
        {
            if (formula[at] != '"')
            {
                text.Append(formula[at]);
            }
            else if (at + 1 < formula.Length && formula[at + 1] == '"')
            {
                text.Append('"');
                at++;
            }
            else
            {
                at++;
                return text.ToString();
            }
        }

        return null;
    }
}
