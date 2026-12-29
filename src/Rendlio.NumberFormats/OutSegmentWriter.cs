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
    private readonly string? _digits;

    /// <summary>Creates a writer that prints ASCII digits.</summary>
    internal OutSegmentWriter()
        : this(digits: null)
    {
    }

    /// <summary>Creates a writer for one section.</summary>
    /// <param name="digits">The ten digits of the section's numeral shape (§15 rule 1), or null.</param>
    internal OutSegmentWriter(string? digits)
    {
        _digits = digits;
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
        string shaped = _digits is null ? text : NumeralShapes.Shape(text, _digits);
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
