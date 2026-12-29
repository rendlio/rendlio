using System.Text;

namespace Rendlio.NumberFormats.Tests;

/// <summary>A result as one string, the way Excel's <c>Range.Text</c> gives it.</summary>
internal static class Displayed
{
    /// <summary>The text of a segment list: a skip is a space, a fill its character once.</summary>
    /// <param name="segments">The segments.</param>
    /// <returns>The text.</returns>
    internal static string Text(IEnumerable<OutSegment> segments)
    {
        var text = new StringBuilder();
        foreach (OutSegment segment in segments)
        {
            text.Append(segment switch
            {
                OutText run => run.Text,
                OutSkip => " ",
                OutFill fill => fill.Ch.ToString(),
                _ => throw new InvalidOperationException(segment.GetType().Name),
            });
        }

        return text.ToString();
    }
}
