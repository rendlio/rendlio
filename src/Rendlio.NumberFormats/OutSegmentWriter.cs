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

    /// <summary>Appends characters to the run being built.</summary>
    /// <param name="text">The characters. An empty string appends nothing, which is what a
    /// <c>#</c> placeholder with no digit emits (§7 steps 6 and 9).</param>
    internal void Append(string text) => _text.Append(text);

    /// <summary>Appends one character to the run being built.</summary>
    /// <param name="value">The character.</param>
    internal void Append(char value) => _text.Append(value);

    /// <summary>Ends the current run and emits a width-resolved segment after it.</summary>
    /// <param name="segment">The <see cref="OutFill"/> or <see cref="OutSkip"/>.</param>
    internal void Break(OutSegment segment)
    {
        Flush();
        _segments.Add(segment);
    }

    /// <summary>Ends the last run and returns the segments.</summary>
    /// <returns>The display, in order.</returns>
    internal List<OutSegment> Complete()
    {
        Flush();
        return _segments;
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
