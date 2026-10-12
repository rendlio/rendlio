namespace Rendlio.CliConformance.Tests;

/// <summary>
/// CONFORMANCE.md read as data: one section at a time, and the row ids of its §2 contract table.
/// </summary>
/// <remarks>
/// <para>The document is the contract and this suite is its execution, so two places hold the suite
/// to it and both need the same slicing — <see cref="ConformanceDocumentTests"/> for the
/// cross-references §4 makes about the suite, and <see cref="RealLegRosterTests"/> for the row set
/// §2 declares. Neither should own the other's reading of the file.</para>
/// <para>Structure only, never wording. A heading and a row id are stable tokens the suite can be
/// held to; the cells around them are prose the document is free to rewrite, and a test that read
/// them would make rewording a row a code change.</para>
/// </remarks>
internal static class ConformanceDocument
{
    /// <summary>The heading of the §2 contract table, verbatim.</summary>
    internal const string ContractTableHeading = "## 2. Contract table by input class";

    /// <summary>The heading of §4's open rows, verbatim.</summary>
    internal const string OpenRowsHeading = "## 4. Open rows";

    private static readonly Lazy<string> LazyText =
        new(static () => File.ReadAllText(RepoPaths.ConformanceDocument));

    /// <summary>One <c>##</c>-level section, from its heading to the next one.</summary>
    /// <param name="heading">The heading line, verbatim.</param>
    /// <returns>The section text, heading included.</returns>
    /// <exception cref="InvalidOperationException">The document has no such heading.</exception>
    internal static string Section(string heading)
    {
        string document = LazyText.Value;

        int start = document.IndexOf(heading, StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidOperationException(
                $"'{RepoPaths.ConformanceDocument}' has no '{heading}' heading, so the tests that "
                + "read that section can no longer hold the suite to it. Renaming a section is "
                + "fine; leaving the readers pointing at nothing is not.");
        }

        int end = document.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>
    /// The row ids of the §2 contract table — the first cell of every table row that names one, in
    /// document order.
    /// </summary>
    /// <returns>The ids, e.g. <c>T1</c>.</returns>
    internal static string[] ContractTableRowIds() =>
        [.. Section(ContractTableHeading)
            .Split('\n')
            .Select(FirstCell)
            .Where(IsRowId)];

    /// <summary>
    /// The first cell of a markdown table row, or the empty string when the line is not one. The
    /// header row and the <c>|---|</c> separator come back as cells too; <see cref="IsRowId"/> is
    /// what rejects them.
    /// </summary>
    /// <param name="line">A line of the section.</param>
    /// <returns>The cell text, trimmed.</returns>
    private static string FirstCell(string line)
    {
        string trimmed = line.Trim();
        if (!trimmed.StartsWith('|'))
        {
            return string.Empty;
        }

        int end = trimmed.IndexOf('|', 1);
        return end < 0 ? string.Empty : trimmed[1..end].Trim();
    }

    /// <summary>A row id is <c>T</c> and then digits, and nothing else.</summary>
    /// <remarks>
    /// One definition, shared: <see cref="RealLegRosterTests"/> uses it to tell the row-id half of
    /// its <c>Row</c> trait vocabulary from the rest, and comparing the two halves is only sound if
    /// both sides agree on what a row id is.
    /// </remarks>
    /// <param name="cell">A first cell.</param>
    /// <returns>Whether it names a row.</returns>
    internal static bool IsRowId(string cell) =>
        cell.Length > 1 && cell[0] == 'T' && cell[1..].All(char.IsAsciiDigit);
}
