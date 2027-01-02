namespace Rendlio.NumberFormats;

/// <summary>
/// A number that is printed as <c>General</c>, by a code that may say more beside it. In a column too narrow for it Excel
/// writes it with fewer digits (FS-02 §11).
/// </summary>
public sealed class GeneralNumber
{
    private readonly double _value;
    private readonly bool _hasMinus;
    private readonly CompiledFormat _format;
    private readonly FormatSection? _section;
    private readonly CultureSpec _culture;

    /// <summary>A number under <c>General</c>.</summary>
    /// <param name="value">The number.</param>
    /// <param name="hasMinus">Whether a minus stands before the section, which does not write one itself.</param>
    /// <param name="format">The code.</param>
    /// <param name="culture">The culture the number is written in.</param>
    /// <param name="section">The section that prints it, or <see langword="null"/> for a number that stands alone.</param>
    internal GeneralNumber(double value, bool hasMinus, CompiledFormat format, CultureSpec culture, FormatSection? section = null)
    {
        _value = value;
        _hasMinus = hasMinus;
        _format = format;
        _section = section;
        _culture = culture;
    }

    /// <summary>Whether the code is <c>General</c> and nothing else, or empty, which is the same.</summary>
    public bool IsWholeCode => _format.IsGeneral;

    /// <summary>What is printed beside the digits: the minus, and what the section writes before and behind them.</summary>
    public IReadOnlyList<OutSegment> Beside => Written(string.Empty);

    /// <summary>The display in a column too narrow for the whole number.</summary>
    /// <param name="characters">
    /// How many digits have room in the column beside <see cref="Beside"/>; 0 where none has, and less where that alone is
    /// too wide.
    /// </param>
    /// <returns>
    /// The display, or <see langword="null"/> for a number that prints as <c>#</c> there. It may still be too wide: the
    /// characters are counted and not measured.
    /// </returns>
    /// <remarks>
    /// A negative number that is shortened to 0 is printed as the code prints a zero, without a minus; under the code
    /// <c>General</c> itself it is <c>-0</c>. A zero is also what a negative number comes to that has no room for a digit,
    /// under a code for texts alone and where its own section writes more beside it than the column holds (measured).
    /// </remarks>
    public IReadOnlyList<OutSegment>? Within(int characters)
    {
        string? digits = GeneralString.Within(Math.Abs(_value), _culture, _hasMinus ? Math.Max(1, characters) : characters);
        bool asZero = _value < 0 && !IsWholeCode
            && (digits == GeneralString.Zero
                || (characters <= 0 && SectionSelector.NumericSectionCount(_format) == 0)
                || (characters < 0 && !_hasMinus && _section is not null));
        if (asZero)
        {
            return NumberFormatEngine.FormatNumber(CellValue.ForNumber(0), _format).Segments;
        }

        return digits is null || (_hasMinus && characters <= 0) ? null : Written(digits);
    }

    private List<OutSegment> Written(string digits)
    {
        List<OutSegment> segments = _section is not null ? NumberFormatEngine.Segments(_section, text: string.Empty, shortened: digits)
            : digits.Length > 0 ? [new OutText(digits)]
            : [];
        return _hasMinus ? OutSegmentWriter.WithMinus(segments) : segments;
    }
}
