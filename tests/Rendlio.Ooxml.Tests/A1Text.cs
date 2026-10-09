using System.Globalization;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Writing a model address back out as the A1 text the markup used, so an assertion reads as a diff
/// (<c>A1:B2</c>) rather than as a nest of row and column numbers.
/// </summary>
/// <remarks>
/// The inverse of <see cref="A1Reference"/>, and deliberately hand-rolled here rather than shared
/// with it: nothing in the engine formats an A1 reference — FS-01 §4.2 only ever parses one — so a
/// production helper would be a member no shipped code calls.
/// </remarks>
internal static class A1Text
{
    /// <summary>The column letters for a 1-based column index — 1 is <c>A</c>, 16 384 is <c>XFD</c>.</summary>
    /// <param name="column">The 1-based column.</param>
    /// <returns>The letters.</returns>
    internal static string Column(int column)
    {
        var letters = new StringBuilder();
        for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
        {
            letters.Insert(0, (char)('A' + ((remaining - 1) % 26)));
        }

        return letters.ToString();
    }

    /// <summary>One cell address, as <c>B7</c>.</summary>
    /// <param name="cell">The address.</param>
    /// <returns>The A1 text.</returns>
    internal static string Cell(CellRef cell) => string.Create(
        CultureInfo.InvariantCulture,
        $"{Column(cell.Col1)}{cell.Row1}");

    /// <summary>
    /// One range, as <c>A1:B2</c> — both corners always, so a degenerate range reads as
    /// <c>D5:D5</c> and cannot be mistaken for a cell.
    /// </summary>
    /// <param name="range">The range.</param>
    /// <returns>The A1 text.</returns>
    internal static string Range(CellRange range) => Cell(range.From) + ":" + Cell(range.To);

    /// <summary>Every range of a list, in order, each as <see cref="Range"/> writes it.</summary>
    /// <param name="ranges">The ranges.</param>
    /// <returns>One entry per range.</returns>
    internal static IReadOnlyList<string> Ranges(IEnumerable<CellRange> ranges) => [.. ranges.Select(Range)];
}
