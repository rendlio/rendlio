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

    /// <summary>The colour of the section that prints a zero, or <see langword="null"/> where it states none.</summary>
    public uint? ZeroColor => Zero.ColorOverride;

    private FormatResult Zero => NumberFormatEngine.FormatNumber(CellValue.ForNumber(0), _format);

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
    /// A negative number that comes to 0 is printed as the code prints a zero, without a minus; under the code <c>General</c>
    /// itself it is <c>-0</c>.
    /// </remarks>
    public IReadOnlyList<OutSegment>? Within(int characters)
    {
        if (IsZeroWithin(characters))
        {
            return Zero.Segments;
        }

        return (_value < 0 && characters <= 0) || GeneralString.Within(Math.Abs(_value), _culture, characters) is not string digits
            ? null
            : Written(digits);
    }

    /// <summary>Whether a negative number is printed as its code prints a zero, in a column too narrow for the whole number.</summary>
    /// <param name="characters">See <see cref="Within"/>.</param>
    /// <returns><see langword="true"/> where the number comes to 0.</returns>
    /// <remarks>
    /// Where no digit has room, Excel rounds the number in front of its first digit, and a place further for each character that is
    /// missing: -3250 comes to 0 there, and -7250 to 10000, which has no room either and prints as <c>#</c>. A number of five digits
    /// and more before its point, and one below 10⁻⁴, needs an exponent and is always <c>#</c> (measured).
    /// </remarks>
    public bool IsZeroWithin(int characters)
    {
        if (_value >= 0 || IsWholeCode)
        {
            return false;
        }

        double magnitude = Math.Abs(_value);
        if (characters > 0)
        {
            return GeneralString.Within(magnitude, _culture, characters) == GeneralString.Zero;
        }

        int exponent = Decimal15.FromDouble(magnitude).MagnitudeExponent;
        return exponent is >= -4 and < 4 && magnitude < 0.5 * Math.Pow(10, Math.Max(0, exponent + 1) - characters);
    }

    private List<OutSegment> Written(string digits)
    {
        List<OutSegment> segments = _section is not null ? NumberFormatEngine.Segments(_section, text: string.Empty, shortened: digits)
            : digits.Length > 0 ? [new OutText(digits)]
            : [];
        return _hasMinus ? OutSegmentWriter.WithMinus(segments) : segments;
    }
}
