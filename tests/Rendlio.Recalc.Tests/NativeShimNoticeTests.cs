using System.Globalization;
using System.Text.Json;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// The notice-retention bill for the crate tree compiled into <c>rendlio_recalc_shim</c>, held to
/// the register that attests it.
/// </summary>
/// <remarks>
/// <para>
/// ADR-019 §What ships where states the duty and the day it attaches: the shim ships in the CLI
/// archives, in <c>Rendlio.Sheets.Tool</c>, in <c>Rendlio.Sheets</c> and in the container image, as
/// <c>runtimes/&lt;rid&gt;/native/</c>, and MIT's one condition is that "the above copyright notice
/// and this permission notice shall be included in all copies". A release archive is a copy.
/// <c>src/Rendlio.Recalc/Rendlio.Recalc.csproj</c> puts the bill in <c>licenses/</c> beside every
/// other third-party text, and <c>Rendlio.Cli.Tests.DependencyNoticeShippingTests</c> holds it to
/// the archive from there.
/// </para>
/// <para>
/// What that leaves uncovered, and what this class is for: the file is GENERATED
/// (<c>tools/recalc-shim/build.ps1 -Notices</c>), so it is exactly as true as the last time
/// somebody ran the generator. A dependency bump moves <c>Cargo.lock</c>, the licence gate then
/// demands the register move with it (DEP003/DEP010/DEP018) — and nothing at all would demand the
/// notice move, because a stale bill is a file that still parses, still ships and still reads
/// plausibly. These rows are that demand: the roster and the register are compared crate for crate
/// and branch for branch, so a bump that leaves the bill behind is red here rather than a notice
/// naming a crate the product stopped shipping and omitting one it started.
/// </para>
/// </remarks>
public sealed class NativeShimNoticeTests
{
    /// <summary>The generated bill, beside the crate whose dependencies it describes.</summary>
    private static readonly string NoticePath =
        Path.Combine(RepoPaths.Root, "native", "rendlio-recalc-shim", "THIRD-PARTY-NOTICES.txt");

    /// <summary>The machine-readable half of FS-00 §5's licence policy.</summary>
    private static readonly string PolicyPath =
        Path.Combine(RepoPaths.Root, "spec", "dependency-policy.json");

    /// <summary>The register entry this bill belongs to.</summary>
    private const string ComponentId = "rendlio-recalc-shim";

    /// <summary>The marker a crate row carries when the published tarball holds no licence file.</summary>
    private const string NoTextPublished = "(no text published)";

    [Fact]
    public void The_roster_is_exactly_the_crate_tree_the_register_attests()
    {
        IReadOnlyList<(string Crate, string Licence)> attested = AttestedCrates();
        IReadOnlyDictionary<string, string> roster = RosterRows();

        // Read before anything is compared against it. A roster parser that matched nothing, or a
        // register entry that resolved to no crates, would make every assertion below vacuous and
        // all of them would pass.
        attested.Count.ShouldBeGreaterThan(100);
        roster.Count.ShouldBe(attested.Count);

        foreach ((string crate, string licence) in attested)
        {
            roster.ContainsKey(crate).ShouldBeTrue(
                $"'{crate}' is attested in {PolicyPath} and has no row in the notice bill. "
                    + "Re-run `pwsh -File tools/recalc-shim/build.ps1 -Notices`.");

            roster[crate].ShouldBe(
                licence,
                $"the notice bill records '{crate}' as '{roster[crate]}'; the register attests "
                    + $"'{licence}'. The bill is generated from the register, so the two disagreeing "
                    + "means the generator has not run since the register moved.");
        }
    }

    [Fact]
    public void Every_text_a_crate_row_cites_is_reproduced_in_the_document()
    {
        string notice = ReadNotice();
        string[] sections = notice.Split("\n2. The texts", StringSplitOptions.None);
        sections.Length.ShouldBe(2, $"{NoticePath} has no section 2 — the texts themselves.");

        string bodies = sections[1];
        string[] cited = [.. CitedTextIds(notice).Order(StringComparer.Ordinal)];

        // A bill that cited texts and shipped none of them would satisfy the roster row above and
        // discharge nothing at all.
        cited.Length.ShouldBeGreaterThan(10);

        foreach (string id in cited)
        {
            // `Contains(…).ShouldBeTrue(message)` rather than `ShouldContain` with a message: on a
            // string receiver that overload binds `IEnumerable<char>` and does not compile, and
            // this form makes the comparison ordinal explicitly, which the default is not.
            bodies.Contains($"--- {id} ---", StringComparison.Ordinal).ShouldBeTrue(
                $"the notice bill cites text '{id}' against at least one crate and does not "
                    + "reproduce it. A truncated regeneration arrives exactly this way.");
        }
    }

    [Fact]
    public void A_crate_that_published_no_text_is_counted_in_the_preamble_rather_than_passed_over()
    {
        string notice = ReadNotice();
        int rows = RosterLines(notice).Count(line => line.Contains(NoTextPublished, StringComparison.Ordinal));

        // Three crates in the pinned tree publish no LICENSE file at all (two of them `r-efi`,
        // which the register's own `why` records as resolved but linked on no RID). That is a fact
        // about upstream rather than a gap in the bill, so the generator states the count in the
        // preamble — and this row is what stops the sentence and the table from drifting apart.
        const string Sentence = "crates publish no licence text of their own";

        if (rows == 0)
        {
            notice.Contains(Sentence, StringComparison.Ordinal).ShouldBeFalse(
                "no crate row carries the marker, and the preamble still claims some do.");
            return;
        }

        notice.Contains(
            $"{rows.ToString(CultureInfo.InvariantCulture)} {Sentence}",
            StringComparison.Ordinal).ShouldBeTrue(
            $"{rows} crate rows carry '{NoTextPublished}' and the preamble states a different count.");
    }

    /// <summary>The register's crate rows, as <c>name-version</c> keys with the branch relied on.</summary>
    /// <returns>One entry per attested crate, in the register's order.</returns>
    private static IReadOnlyList<(string Crate, string Licence)> AttestedCrates()
    {
        using JsonDocument policy = JsonDocument.Parse(File.ReadAllBytes(PolicyPath));

        JsonElement entry = policy.RootElement
            .GetProperty("nativeComponents")
            .EnumerateArray()
            .Single(component => string.Equals(
                component.GetProperty("id").GetString(),
                ComponentId,
                StringComparison.Ordinal));

        return
        [
            .. entry.GetProperty("crates").EnumerateArray().Select(crate =>
                ($"{crate.GetProperty("name").GetString()}-{crate.GetProperty("version").GetString()}",
                 crate.GetProperty("licence").GetString()!)),
        ];
    }

    /// <summary>The bill's section-1 table, keyed by <c>name-version</c>.</summary>
    /// <returns>Each crate's row, mapped to the branch the row records.</returns>
    private static IReadOnlyDictionary<string, string> RosterRows()
    {
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string line in RosterLines(ReadNotice()))
        {
            // `    <crate>  <branch>  <ids>` — two or more spaces separate the columns, and the
            // branch may itself contain single spaces (`Apache-2.0 AND MIT`), so the split is on
            // the run rather than on the character.
            string[] cells = line.Trim().Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (cells.Length >= 2)
            {
                rows[cells[0]] = cells[1];
            }
        }

        return rows;
    }

    /// <summary>The crate rows of section 1, without its heading or prose.</summary>
    /// <param name="notice">The whole document.</param>
    /// <returns>Each indented table line.</returns>
    private static IEnumerable<string> RosterLines(string notice)
    {
        string[] sections = notice.Split("\n2. The texts", StringSplitOptions.None);
        string table = sections[0];

        return table
            .Split('\n')
            .Where(line => line.StartsWith("    ", StringComparison.Ordinal) && line.Trim().Length > 0);
    }

    /// <summary>Every text id cited by a crate row.</summary>
    /// <param name="notice">The whole document.</param>
    /// <returns>The distinct ids.</returns>
    private static IEnumerable<string> CitedTextIds(string notice) =>
        RosterLines(notice)
            .SelectMany(line => line.Trim().Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(2))
            .SelectMany(cell => cell.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(id => id.Length == 12 && id.All(char.IsAsciiHexDigitLower))
            .Distinct(StringComparer.Ordinal);

    /// <summary>Reads the bill with its line endings normalised, so the parse is platform-free.</summary>
    /// <returns>The document.</returns>
    private static string ReadNotice()
    {
        File.Exists(NoticePath).ShouldBeTrue(
            $"the notice bill is not at '{NoticePath}'. It is committed, and "
                + "src/Rendlio.Recalc/Rendlio.Recalc.csproj ships it into licenses/.");

        return File.ReadAllText(NoticePath).Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
