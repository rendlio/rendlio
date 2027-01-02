using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.4's keys: one number for every value of a sheet, the same for two values that Excel holds for
/// one.
/// </summary>
/// <remarks>
/// <para><b>The kinds stay apart</b>: <c>TRUE</c> is no duplicate of the text <c>TRUE</c>, nor <c>#N/A</c>
/// of its text. A text that writes a number has the number's key (<see cref="CfNumberText"/>), and two
/// numbers have one when their first fifteen digits are the same, so <c>0.1+0.2</c> is <c>0.3</c>.</para>
/// <para><b>Texts are folded where they are compared</b> (<see cref="CfTextFold.Comparer"/>) and not made
/// into folded strings: that would make the answer depend on whether the host runtime was built with ICU,
/// against FS-00 §3 R4 (FS-04 OPEN-12).</para>
/// <para><b>One for the sheet and not one for a rule.</b> A text is read, folded and hashed once, at the
/// first rule that asks, and what a rule keeps of its cells is numbers. A file can show one text of 32,000
/// characters in every cell and name the cells in 65,536 rules.</para>
/// <para>Not safe for several threads: <see cref="CfDuplicateKeys"/> holds the lock.</para>
/// </remarks>
/// <param name="reading">What the texts are read through, and charged to.</param>
internal sealed class CfValueKeys(CfReading reading)
{
    /// <summary>What a blank cell has instead of a key.</summary>
    internal const int None = -1;

    private readonly Dictionary<NumberKey, int> _numbers = [];
    private readonly Dictionary<RichText, int> _texts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _strings = new(CfTextFold.Comparer);
    private readonly Dictionary<string, int> _others = new(StringComparer.Ordinal);

    // By key: the text of one that is a text, and nothing for any other.
    private readonly List<string?> _byKey = [];

    /// <summary>The key of one cached value, or <see cref="None"/> for a blank one.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    internal int Of(CellValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value switch
        {
            CellValue.Number number => OfNumber(number.Value),
            CellValue.Text text => OfText(text.Value),
            CellValue.Boolean boolean => OfOther(boolean.Value ? "TRUE" : "FALSE"),
            CellValue.Error error => OfOther("E:" + (error.Literal ?? error.Value.ToString())),
            _ => None,
        };
    }

    /// <summary>The text a key stands for, or <see langword="null"/> for a number's, a boolean's or an error's.</summary>
    /// <param name="key">A key this sheet has given out.</param>
    /// <returns>The text, as the first cell that has it writes it.</returns>
    internal string? TextOf(int key) => _byKey[key];

    private int OfNumber(double value)
    {
        if (_numbers.TryGetValue(value, out int known))
        {
            return known;
        }

        // §5.4's fifteen digits. A number they leave as it is stands for itself.
        double shown = double.Parse(value.ToString("G15", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return _numbers[value] = shown.Equals(value) ? Next(text: null) : OfNumber(shown);
    }

    private int OfText(RichText text)
    {
        if (!_texts.TryGetValue(text, out int key))
        {
            string characters = reading.Of(text);
            _texts[text] = key = CfNumberText.Read(characters) is double number
                ? OfNumber(number)
                : _strings.TryGetValue(characters, out int known) ? known : _strings[characters] = Next(characters);
        }

        return key;
    }

    private int OfOther(string name) =>
        _others.TryGetValue(name, out int key) ? key : _others[name] = Next(text: null);

    private int Next(string? text)
    {
        _byKey.Add(text);
        return _byKey.Count - 1;
    }
}
