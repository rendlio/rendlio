using System.Text.RegularExpressions;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// FS-12 §14.1's target table, read from the FS itself. It is the authoritative list — the
/// harness registry, the nightly matrix and the seed directories all answer to it, not to each
/// other — so every assertion about which targets exist starts here.
/// </summary>
/// <remarks>
/// Parsed rather than duplicated. A copy of the table in this file would be one more thing to
/// keep in sync, and the failure it was written to catch (a target that exists in two of the
/// three places) is exactly the failure a stale copy would hide.
/// </remarks>
internal static class Fs12TargetTable
{
    /// <summary>The harness exposes it, it has seeds, and the nightly job fuzzes it.</summary>
    internal const string Live = "live";

    /// <summary>Named and reserved in the matrix; no entry point yet.</summary>
    internal const string Pending = "pending";

    /// <summary>Stretch scope — deliberately outside the M1 fuzzing programme and its matrix.</summary>
    internal const string Stretch = "M1S";

    /// <summary>`| fuzz-zip | `OoxmlPackage` | live | … |`</summary>
    private static readonly Regex Row = new(
        @"^\|\s*(?<spec>fuzz-[a-z-]+)\s*\|\s*`(?<harness>[A-Za-z0-9]+)`\s*\|\s*(?<state>[A-Za-z0-9]+)\s*\|",
        RegexOptions.Multiline);

    /// <summary>One row of the table.</summary>
    /// <param name="SpecName">The FS row name (<c>fuzz-zip</c>, <c>fuzz-xml-workbook</c>, …).</param>
    /// <param name="HarnessName">The name the harness, the matrix and the seed directory share.</param>
    /// <param name="State">One of <see cref="Live"/>, <see cref="Pending"/>, <see cref="Stretch"/>.</param>
    internal sealed record Fs12TargetRow(string SpecName, string HarnessName, string State);

    /// <summary>Every row of FS-12 §14.1, in table order.</summary>
    internal static IReadOnlyList<Fs12TargetRow> Rows { get; } = Read();

    /// <summary>
    /// The rows the M1 fuzzing programme covers — everything except the M1S stretch row. This is
    /// the set the nightly matrix has to equal.
    /// </summary>
    internal static IReadOnlyList<Fs12TargetRow> M1Rows { get; } =
        [.. Rows.Where(row => !string.Equals(row.State, Stretch, StringComparison.Ordinal))];

    /// <summary>The harness names of the rows in a given state.</summary>
    /// <param name="state">One of the state constants.</param>
    /// <returns>The names, in table order.</returns>
    internal static string[] HarnessNamesInState(string state) =>
        [.. Rows.Where(row => string.Equals(row.State, state, StringComparison.Ordinal))
            .Select(row => row.HarnessName)];

    private static Fs12TargetRow[] Read()
    {
        string markdown = File.ReadAllText(RepoTree.Absolute(RepoTree.SecurityFs));

        return [.. Row
            .Matches(markdown)
            .Select(match => new Fs12TargetRow(
                match.Groups["spec"].Value,
                match.Groups["harness"].Value,
                match.Groups["state"].Value))];
    }
}
