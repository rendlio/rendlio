using System.Globalization;

namespace Rendlio.Recalc;

/// <summary>
/// One entry of a certified function's <c>argForms</c> (FS-11 §6), and whether a call has it.
/// </summary>
/// <remarks>
/// <para>A function is certified in the forms its fixture rows cover and in no other: over a range
/// the engine may answer for its first cell alone, and a <c>TEXT</c> format it does not know comes
/// back as the number. The shim reports what every call is given
/// (<see cref="PreparedExpression.Calls"/>); this is the other half.</para>
/// <para>The notation, one word for each argument, separated by commas:</para>
/// <list type="bullet">
/// <item><c>range</c> — a reference, to one cell or to several;</item>
/// <item><c>array</c> — a value, a reference, or several values an operator made;</item>
/// <item>any other word (<c>number</c>, <c>text</c>, <c>serial</c> …) — one value; with
/// <c>[]</c> behind it also several, which Excel reads one by one;</item>
/// <item><c>2</c> or <c>'ddd'</c> — exactly this constant; <c>|</c> stands between choices;</item>
/// <item><c>?</c> behind it — may be left out; <c>...</c> behind the last one, or behind a group
/// in parentheses — once or more; <c>()</c> — no argument.</item>
/// </list>
/// </remarks>
internal sealed class ArgumentForm
{
    private const string Repeats = "...";

    private readonly List<Word> _words = [];
    private readonly int _repeatFrom;

    private ArgumentForm(string form)
    {
        _repeatFrom = -1;
        foreach (string part in Split(form, ','))
        {
            if (_repeatFrom >= 0)
            {
                throw new FormatException($"'{form}': nothing follows what is repeated.");
            }

            string word = part;
            if (part.EndsWith(Repeats, StringComparison.Ordinal))
            {
                _repeatFrom = _words.Count;
                word = part[..^Repeats.Length];
            }

            bool isGroup = word.StartsWith('(') && word.EndsWith(')');
            if (isGroup && _repeatFrom < 0 && word.Length > 2)
            {
                throw new FormatException($"'{form}': a group in parentheses is repeated.");
            }

            _words.AddRange(isGroup ? Split(word[1..^1], ',').Select(Word.Parse) : [Word.Parse(word)]);
        }
    }

    /// <summary>Reads one entry of <c>argForms</c>.</summary>
    /// <param name="form">The entry.</param>
    /// <returns>The form.</returns>
    /// <exception cref="FormatException">The entry is not in the notation.</exception>
    internal static ArgumentForm Parse(string form) => new(form);

    /// <summary>What keeps a call out of this form, or <see langword="null"/> when it has it.</summary>
    /// <param name="given">What each argument is, in <see cref="FunctionCall.Arguments"/>' words.</param>
    /// <returns>The end of "function X with …".</returns>
    internal string? Refuse(IReadOnlyList<string> given)
    {
        int repeated = _repeatFrom < 0 ? 0 : _words.Count - _repeatFrom;
        bool fits = repeated == 0
            ? given.Count <= _words.Count
            : given.Count >= _words.Count && (given.Count - _repeatFrom) % repeated == 0;
        if (!fits || _words.Skip(given.Count).Any(static word => !word.IsOptional))
        {
            return given.Count == 1
                ? "1 argument"
                : string.Create(CultureInfo.InvariantCulture, $"{given.Count} arguments");
        }

        for (int at = 0; at < given.Count; at++)
        {
            Word word = _words[at < _words.Count ? at : _repeatFrom + ((at - _repeatFrom) % repeated)];
            if (!word.Takes(given[at]))
            {
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Describe(given[at])} as argument {at + 1}");
            }
        }

        return null;
    }

    /// <summary>An argument in words. What the formula states there is a part of the formula and is not quoted (FS-09 §5).</summary>
    private static string Describe(string given) => given switch
    {
        "-" => "nothing",
        "1" => "a computed value",
        "cell" => "a cell",
        "cells" => "several cells",
        "line" => "a whole row or column, or a range that grows,",
        "values" or "loose" => "several values",
        ['=', '"', ..] => "an unlisted text",
        ['=', '-' or '.' or (>= '0' and <= '9'), ..] => "an unlisted number",
        _ => "an unlisted constant",
    };

    /// <summary>The parts of <paramref name="text"/>, blind inside quotes and parentheses.</summary>
    private static IEnumerable<string> Split(string text, char separator)
    {
        int from = 0;
        int depth = 0;
        bool quoted = false;
        for (int at = 0; at <= text.Length; at++)
        {
            char c = at < text.Length ? text[at] : separator;
            quoted ^= c == '\'';
            depth += quoted ? 0 : c switch { '(' => 1, ')' => -1, _ => 0 };
            if (at == text.Length || (c == separator && !quoted && depth == 0))
            {
                string part = text[from..at].Trim();
                if (part.Length == 0)
                {
                    throw new FormatException($"'{text}' has an empty part.");
                }

                if (part != "()")
                {
                    yield return part;
                }

                from = at + 1;
            }
        }
    }

    /// <summary>What one argument may be.</summary>
    private sealed record Word(IReadOnlyList<string> Choices, bool IsOptional)
    {
        internal static Word Parse(string text)
        {
            bool optional = text.EndsWith('?');
            return new Word([.. Split(optional ? text[..^1] : text, '|')], optional);
        }

        internal bool Takes(string given) =>
            given == "-" ? IsOptional : Choices.Any(choice => Takes(choice, given));

        private static bool Takes(string choice, string given)
        {
            if (choice[0] == '\'' || char.IsAsciiDigit(choice[0]))
            {
                // The shim writes a text constant in double quotes and a number as it is.
                return string.Equals(
                    given,
                    "=" + choice.Replace('\'', '"'),
                    StringComparison.OrdinalIgnoreCase);
            }

            bool each = choice.EndsWith("[]", StringComparison.Ordinal);
            return given switch
            {
                "cell" => true,
                "cells" => each || choice is "range" or "array",
                "line" => choice is "range" or "array",
                "values" => each || choice == "array",
                "loose" => choice == "array",
                _ => choice != "range",
            };
        }
    }
}
