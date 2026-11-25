using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// CONFORMANCE.md read as data: one section at a time, and the row ids of its §2 contract table.
/// </summary>
/// <remarks>
/// <para>The document is the contract and this suite is its execution, so three places hold the
/// suite to it and all need the same slicing — <see cref="ConformanceDocumentTests"/> for the
/// cross-references §4 makes about the suite, <see cref="RealLegRosterTests"/> for the row set §2
/// declares, and <see cref="InvocationShapeTests"/> for the command matrix §1 spells. None should
/// own the other's reading of the file.</para>
/// <para>Structure and code spans, never prose. A heading, a row id and a backticked command line
/// are stable tokens the suite can be held to; the prose cells around them are the document's to
/// rewrite, and a test that read those would make rewording a row a code change. §1's Invocation
/// cell is deliberately on the near side of that line: it is a command line in a code span, and §1
/// says of it "The suite executes each shape verbatim (paths substituted)" — a claim about this
/// suite that only <see cref="CommandMatrix"/> can hold it to.</para>
/// </remarks>
internal static class ConformanceDocument
{
    /// <summary>The heading of the §1 command matrix, verbatim.</summary>
    internal const string CommandMatrixHeading =
        "## 1. The exact command matrix (FS-16 §5; syntax per FS-10 §1–§2)";

    /// <summary>The heading of the §2 contract table, verbatim.</summary>
    internal const string ContractTableHeading = "## 2. Contract table by input class";

    /// <summary>The heading of §4's open rows, verbatim.</summary>
    internal const string OpenRowsHeading = "## 4. Open rows";

    /// <summary>The heading of §5's progressive integration, verbatim.</summary>
    internal const string ProgressiveIntegrationHeading =
        "## 5. Progressive integration (dispatch requirement 2)";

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
    /// One row of §1's command matrix.
    /// </summary>
    /// <param name="Id">The shape's id — <c>C1</c>..<c>C4</c>.</param>
    /// <param name="Invocation">The Invocation cell, verbatim.</param>
    /// <param name="Environment">The Env cell, verbatim.</param>
    internal sealed record CommandShape(string Id, string Invocation, string Environment);

    /// <summary>
    /// The rows of §1's command matrix — "the only invocation shapes the worker ever produces" — in
    /// document order.
    /// </summary>
    /// <remarks>
    /// The two cells returned are the ones <see cref="Invocations"/> and
    /// <see cref="CliUnderTest.Run"/> implement between them: the argument vector and the
    /// environment it runs in. The "Used for" cell is prose and is deliberately not returned.
    /// </remarks>
    /// <returns>The shapes.</returns>
    internal static CommandShape[] CommandMatrix() =>
        [.. Section(CommandMatrixHeading)
            .Split('\n')
            .Select(Cells)
            .Where(static cells => cells.Length >= 3 && IsShapeId(cells[0]))
            .Select(static cells => new CommandShape(cells[0], cells[1], cells[2]))];

    /// <summary>
    /// §5's real-leg cardinal — what a green run of the progressive leg actually covers.
    /// </summary>
    /// <param name="Selected">
    /// Test cases the leg's row filter selects. This is the number the leg's own run reports, and
    /// the one a reader is most likely to mistake for the number of contracts held.
    /// </param>
    /// <param name="Kept">Selected cases that hold their contract against the binary under test.</param>
    /// <param name="Declined">Selected cases that skip, each on an open row §4 rosters.</param>
    internal sealed record LegCardinal(int Selected, int Kept, int Declined);

    /// <summary>
    /// The cardinal §5 states, read out of the code span that carries it.
    /// </summary>
    /// <remarks>
    /// A code span rather than the sentence around it, for this type's standing reason: the numbers
    /// are the claim, and a reader of the prose would price a reword of §5 as a code change. §5 is
    /// free to say the three numbers however it likes as long as it also spells them here.
    /// </remarks>
    /// <returns>The three numbers §5 states.</returns>
    /// <exception cref="InvalidOperationException">§5 carries no such span, or several.</exception>
    internal static LegCardinal RealLegCardinal()
    {
        MatchCollection spans =
            Regex.Matches(Section(ProgressiveIntegrationHeading), LegCardinalPattern);

        if (spans.Count != 1)
        {
            throw new InvalidOperationException(
                $"'{RepoPaths.ConformanceDocument}' §5 carries {spans.Count} "
                + $"`{LegCardinalSpelling}` spans and exactly one is expected. That span is the "
                + "machine-readable half of what §5 claims a green real leg covers; writing the "
                + "numbers in prose alone leaves them unasserted, which is how they last rotted.");
        }

        Match cardinal = spans[0];
        return new LegCardinal(
            Number(cardinal, "selected"),
            Number(cardinal, "kept"),
            Number(cardinal, "declined"));

        static int Number(Match span, string group) =>
            int.Parse(span.Groups[group].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>The shape of the cardinal span, for the failure message that asks for one.</summary>
    private const string LegCardinalSpelling = "selected=N kept=N declined=N";

    /// <summary>The cardinal span itself, e.g. <c>`selected=34 kept=31 declined=3`</c>.</summary>
    private const string LegCardinalPattern =
        @"`selected=(?<selected>\d+) kept=(?<kept>\d+) declined=(?<declined>\d+)`";

    /// <summary>A shape id is <c>C</c> and then digits, and nothing else.</summary>
    /// <remarks>
    /// The §1 counterpart of <see cref="IsRowId"/>, and shared for the same reason: it is what tells
    /// the matrix's rows from its header and <c>|---|</c> separator, and
    /// <see cref="InvocationShapeTests"/> compares both sides of a set equality that is only sound
    /// if one definition decides what a shape id is.
    /// </remarks>
    /// <param name="cell">A first cell.</param>
    /// <returns>Whether it names a shape.</returns>
    internal static bool IsShapeId(string cell) =>
        cell.Length > 1 && cell[0] == 'C' && cell[1..].All(char.IsAsciiDigit);

    /// <summary>
    /// The first cell of a markdown table row, or the empty string when the line is not one. The
    /// header row and the <c>|---|</c> separator come back as cells too; <see cref="IsRowId"/> is
    /// what rejects them.
    /// </summary>
    /// <param name="line">A line of the section.</param>
    /// <returns>The cell text, trimmed.</returns>
    private static string FirstCell(string line) =>
        Cells(line) is [string first, ..] ? first : string.Empty;

    /// <summary>
    /// The cells of a markdown table row, trimmed, or an empty array when the line is not one.
    /// </summary>
    /// <remarks>
    /// Both a leading and a trailing pipe are required, which is the shape every table in this
    /// document uses. A cell may not itself contain a pipe: the document escapes none today
    /// (checked), and a table that started to would split into more cells here — visible as a
    /// changed cell count rather than as a silently mis-read row.
    /// </remarks>
    /// <param name="line">A line of the section.</param>
    /// <returns>The cells.</returns>
    private static string[] Cells(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.Length < 2 || !trimmed.StartsWith('|') || !trimmed.EndsWith('|'))
        {
            return [];
        }

        return [.. trimmed[1..^1].Split('|').Select(static cell => cell.Trim())];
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
