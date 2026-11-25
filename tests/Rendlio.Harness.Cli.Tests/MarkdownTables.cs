namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The two readers a suite needs to hold a markdown document to the code it describes.
/// </summary>
/// <remarks>
/// This repository's specs, rubrics and published notes carry their contracts in tables, and the
/// rows that read them back — <see cref="Rubric10WorkedExampleTests"/> against RUBRIC §10's
/// measurements, <see cref="ExportBenchmarksVerbTests"/> against <c>data/benchmarks/schema.md</c>'s
/// field list — would otherwise each carry a copy of the same two parsers. One copy, because two
/// would drift and the drift would look like a documentation failure.
/// </remarks>
internal static class MarkdownTables
{
    /// <summary>The cells of one table row, trimmed.</summary>
    /// <param name="row">A line of the form <c>| a | b | c |</c>.</param>
    /// <returns>Its cells, without the pipes or the padding.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="row"/> is null.</exception>
    internal static string[] Cells(string row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return [.. row.Trim().Trim('|').Split('|').Select(cell => cell.Trim())];
    }

    /// <summary>Every backtick-quoted token of a cell, in the order it writes them.</summary>
    /// <param name="cell">One cell.</param>
    /// <returns>The tokens, without their backticks.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cell"/> is null.</exception>
    internal static string[] Quoted(string cell)
    {
        ArgumentNullException.ThrowIfNull(cell);

        List<string> tokens = [];

        for (int at = cell.IndexOf('`', 0); at >= 0; at = cell.IndexOf('`', at))
        {
            int end = cell.IndexOf('`', at + 1);
            if (end < 0)
            {
                break;
            }

            tokens.Add(cell[(at + 1)..end]);
            at = end + 1;
        }

        return [.. tokens];
    }

    /// <summary>Whether a row is a table's header separator rather than a row of content.</summary>
    /// <param name="cells">One row's cells.</param>
    /// <returns><see langword="true"/> for the <c>|---|---|</c> line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cells"/> is null.</exception>
    internal static bool IsRule(string[] cells)
    {
        ArgumentNullException.ThrowIfNull(cells);

        return cells.Length > 0 && cells.All(cell => cell.Length > 0 && cell.All(rule => rule == '-'));
    }
}
