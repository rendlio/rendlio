using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The texts a sheet's rules read, each charged to FS-04 §8's budget where it is read.
/// </summary>
/// <remarks>
/// <para><b>Charged here and not by who asks.</b> A rule may read the text of its cell, of the cell it
/// compares with, or one of its own, and a file may make each of them as long as a part. A price asked
/// beside the reading is a price for one of them.</para>
/// <para><b>A text of several runs is joined once for the sheet</b>, however many cells show it and however
/// many rules read it. So a sheet holds one copy of it at most.</para>
/// </remarks>
/// <param name="caps">The sheet's caps, or <see langword="null"/> outside an evaluator, where nothing is counted.</param>
internal sealed class CfReading(CfCaps? caps)
{
    /// <summary>How many characters a plain search compares in the time of one step of a pattern, at its slowest.</summary>
    private const int CharactersPerStep = 4;

    private readonly Dictionary<RichText, string> _joined = new(ReferenceEqualityComparer.Instance);
    private Shown? _last;

    /// <summary>Reading that no budget counts, for a caller outside a sheet.</summary>
    internal static CfReading Unmetered { get; } = new(caps: null);

    /// <summary>The characters of a text (FS-01 §5), its runs in document order.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The characters.</returns>
    internal string Of(RichText text)
    {
        string joined = text.Runs.Count == 1 ? text.Runs[0].Text : Joined(text);
        Characters(joined.Length);
        return joined;
    }

    /// <summary>FS-04 §5.2's <c>S</c>: what a text rule reads of a cell.</summary>
    /// <param name="value">The cell's cached value.</param>
    /// <param name="format">How a value that is no text is written.</param>
    /// <returns>The text.</returns>
    /// <remarks>
    /// The rules of a cell are asked one after the other, so the number written last is most often the one
    /// that is asked for next.
    /// </remarks>
    internal string Of(CellValue value, CfCellText format)
    {
        if (value is CellValue.Text text)
        {
            return Of(text.Value);
        }

        if (Volatile.Read(ref _last) is Shown last && ReferenceEquals(last.Value, value))
        {
            return last.Text;
        }

        string shown = format.Of(value);
        if (caps is not null)
        {
            Volatile.Write(ref _last, new Shown(value, shown));
        }

        return shown;
    }

    /// <summary>Charges characters that were read, or are about to be.</summary>
    /// <param name="count">How many.</param>
    internal void Characters(long count)
    {
        if (count >= CfCaps.CharactersPerLookUp)
        {
            caps?.MayLookUp(count / CfCaps.CharactersPerLookUp);
        }
    }

    /// <summary>Whether a <c>SEARCH</c> for a needle finds something in a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="needle">The needle, as <see cref="CfWildcard.Searched"/> left it.</param>
    /// <returns>Whether it does; not, when the budget ended first.</returns>
    internal bool Finds(string text, string needle)
    {
        Characters(needle.Length);
        if (CfWildcard.IsPattern(needle))
        {
            long steps = 0;
            bool found = CfWildcard.Matches(text, needle, anywhere: true, ref steps, caps?.StepsLeft ?? long.MaxValue);
            return caps?.MayStep(steps) != false && found;
        }

        // The most a plain search can cost is the product of the two lengths, a few characters to a step. One
        // for more than the text holds is over before it begins.
        long most = needle.Length > text.Length ? 0L : (long)text.Length * needle.Length / CharactersPerStep;
        return caps?.MayStep(most) != false && CfTextFold.Contains(text, needle);
    }

    private string Joined(RichText text)
    {
        if (caps is null || text.Runs.Count == 0)
        {
            return CfCellText.Flatten(text);
        }

        lock (_joined)
        {
            if (!_joined.TryGetValue(text, out string? joined))
            {
                _joined[text] = joined = CfCellText.Flatten(text);
            }

            return joined;
        }
    }

    /// <summary>One value and how it is written, so that a caller on another thread reads both or neither.</summary>
    private sealed record Shown(CellValue Value, string Text);
}
