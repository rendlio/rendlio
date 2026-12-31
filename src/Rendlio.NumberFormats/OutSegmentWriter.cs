using System.Globalization;
using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// Accumulates one section's output in FS-02 §18's canonical segment form: adjacent literal runs
/// coalesce into a single <see cref="OutText"/>, and a fill or a skip breaks the run because layout
/// resolves those two by width rather than by glyphs (§17).
/// </summary>
/// <remarks>
/// The canonical form is what §18's rows are written against, so the engine returns it rather than
/// leaving every fixture to normalise a segment list. It lives here, in one place, because every
/// renderer in §7–§12 emits the same three segment kinds against the same rule — a second copy of
/// the coalescing logic is a second place for the canonical form to drift.
/// </remarks>
internal sealed class OutSegmentWriter
{
    private readonly List<OutSegment> _segments = [];
    private readonly StringBuilder _text = new();
    private readonly NumeralShape? _numerals;

    /// <summary>Creates a writer that prints ASCII digits.</summary>
    internal OutSegmentWriter()
        : this(numerals: null)
    {
    }

    /// <summary>Creates a writer for one section.</summary>
    /// <param name="numerals">The section's numerals (§4, §15 rule 1), or null for ASCII digits.</param>
    internal OutSegmentWriter(NumeralShape? numerals)
    {
        _numerals = numerals;
    }

    /// <summary>Appends text the code writes, as it stands.</summary>
    /// <param name="text">The text.</param>
    internal void Append(string text) => _text.Append(text);

    /// <summary>Appends one character the code writes.</summary>
    /// <param name="value">The character.</param>
    internal void Append(char value) => _text.Append(value);

    /// <summary>Appends a part of the value, in the section's digits.</summary>
    /// <param name="text">The text, with ASCII digits, and <see cref="NumericFields.Pad"/> for an empty <c>?</c>.</param>
    internal void AppendValue(string text)
    {
        string shaped = _numerals is null ? text : _numerals.Shape(text);
        foreach (char character in shaped)
        {
            if (character == NumericFields.Pad)
            {
                Break(new OutSkip('0'));
            }
            else
            {
                _text.Append(character);
            }
        }
    }

    /// <summary>Appends a number under <c>General</c>, written out when the numerals count.</summary>
    /// <param name="magnitude">The number, not negative.</param>
    /// <param name="section">The section.</param>
    internal void AppendGeneral(double magnitude, FormatSection section)
    {
        string text = section.FullGeneral ? GeneralString.Full(magnitude, section.Culture) : GeneralString.Render(magnitude, section.Culture);
        bool scientific = text.Contains('E', StringComparison.Ordinal);
        if (_numerals is { Counting: NumeralCounting counting } && !scientific)
        {
            string[] halves = text.Split(section.Culture.DecimalSep, 2);
            _text.Append(_numerals.Count(halves[0], counting));
            if (halves.Length == 2)
            {
                _text.Append(section.Culture.DecimalSep).Append(_numerals.Shape(halves[1]));
            }
        }
        else if (scientific && section.FullGeneral)
        {
            // Too long to write with all its digits: Excel leaves such a number in ASCII ones.
            _text.Append(text);
        }
        else
        {
            AppendValue(text);
        }
    }

    /// <summary>Appends a date's field, written out from 10 to 99 when the numerals do that.</summary>
    /// <param name="value">The field's number.</param>
    /// <param name="width">The digits the code asks for.</param>
    internal void AppendField(int value, int width)
    {
        if (value is < 10 or > 99 || _numerals is not { Counting: { Field: not CountedField.Digits } counting })
        {
            AppendValue(Padded(value, width));
            return;
        }

        string text = _numerals.Count(Padded(value, width), counting);
        _text.Append(value < 20 && counting is { Field: CountedField.Short, WritesOne: true } ? text[1..] : text);
    }

    /// <summary>Appends the first year of an era where the code asks for 元: a one in numerals that write a field out.</summary>
    internal void AppendFirstYear()
    {
        if (_numerals is { Counting: { Field: not CountedField.Digits } })
        {
            AppendValue("1");
        }
        else
        {
            _text.Append(JapaneseEra.FirstYearSign);
        }
    }

    /// <summary>Appends the year <c>b</c> and <c>bb</c> print: its third and fourth digit, and with numerals that count both twice.</summary>
    /// <param name="year">The year.</param>
    internal void AppendShortBuddhistYear(int year)
    {
        string digits = Padded(year, width: 4)[2..4];
        AppendValue(_numerals is { Counting: not null } ? digits + digits : digits);
    }

    /// <summary>Appends elapsed hours, minutes or seconds, written out when the numerals count.</summary>
    /// <param name="value">The number of them.</param>
    /// <param name="width">The digits the code asks for.</param>
    internal void AppendElapsed(long value, int width)
    {
        if (_numerals is { Counting: NumeralCounting counting })
        {
            string digits = Padded(value, width: 1);
            _text.Append(_numerals.Digits[0], Math.Max(width - digits.Length, 0)).Append(_numerals.Count(digits, counting));
        }
        else
        {
            AppendValue(Padded(value, width));
        }
    }

    /// <summary>A whole number in ASCII digits, with zeros in front.</summary>
    /// <param name="value">The number.</param>
    /// <param name="width">The digits it has at least.</param>
    /// <returns>The text.</returns>
    internal static string Padded(long value, int width) =>
        value.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');

    /// <summary>Ends the current run with a segment that is not text.</summary>
    /// <param name="segment">The segment.</param>
    internal void Break(OutSegment segment)
    {
        Flush();
        _segments.Add(segment);
    }

    /// <summary>The segments written, adjacent text coalesced.</summary>
    /// <returns>The list.</returns>
    internal List<OutSegment> Complete()
    {
        Flush();
        return _segments;
    }

    /// <summary>A section's segments with the minus before them (§6).</summary>
    /// <param name="segments">The segments of the magnitude.</param>
    /// <returns>The same list, with the minus.</returns>
    internal static List<OutSegment> WithMinus(List<OutSegment> segments)
    {
        if (segments is [OutText first, ..])
        {
            segments[0] = new OutText("-" + first.Text);
        }
        else
        {
            segments.Insert(0, new OutText("-"));
        }

        return segments;
    }

    private void Flush()
    {
        if (_text.Length > 0)
        {
            _segments.Add(new OutText(_text.ToString()));
            _text.Clear();
        }
    }
}
