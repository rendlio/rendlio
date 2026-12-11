using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Every <c>spec/fixtures/IMG/</c> fixture, held to FS-01's Fixtures preamble: a golden
/// <c>expected.ir.json</c> unless its row carries <c>*(assertions)*</c>, and every golden the
/// canonical IR a product conversion of the committed workbook writes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a product conversion, and why this assembly.</b> A picture is drawn from
/// <c>WorkbookModel.Media</c>, which FS-01 §2.1's images module fills at MODEL — inside
/// <c>WorkbookLoading</c>, which <c>Rendlio.Engine</c> composes and the layout suite's own runner does
/// not run. So the only run whose IR carries the picture arm's ops is the whole conversion, the route
/// the <c>CHT/</c> goldens take for the same kind of reason (their painter is composed here too). It
/// is deterministic, so every golden is deterministic.
/// </para>
/// <para>
/// <b>The scope is the directory listing, not a list of names</b> — <c>LayGoldenTests</c>' rule,
/// reaching a second area. The exemption is FS-01's own table: a directory with no golden is a
/// finding unless its row is marked <c>*(assertions)*</c>, and a marked row whose directory carries a
/// golden anyway is a stale row. A fixture added tomorrow is in scope the day its directory is.
/// </para>
/// </remarks>
public sealed partial class ImgGoldenTests
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    /// <summary>The FS module whose Fixtures table lists the <c>IMG/</c> directories.</summary>
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";

    /// <summary>Every IMG fixture directory, in ordinal name order.</summary>
    public static TheoryData<string> Fixtures => [.. Directories()];

    /// <summary>Every IMG fixture directory that carries a committed golden.</summary>
    public static TheoryData<string> WithGoldens =>
        [.. Directories().Where(static fixture => File.Exists(GoldenPath(fixture)))];

    [Fact]
    public void Every_IMG_fixture_without_a_golden_is_one_FS_01s_table_marks_assertions()
    {
        Dictionary<string, bool> table = FixtureTable();
        var findings = new List<string>();

        foreach (string fixture in Directories())
        {
            if (!table.TryGetValue(fixture, out bool assertions))
            {
                findings.Add($"{fixture}: no row in FS-01's Fixtures table");
                continue;
            }

            bool golden = File.Exists(GoldenPath(fixture));
            if (!golden && !assertions)
            {
                findings.Add($"{fixture}: no expected.ir.json, and FS-01's row does not mark it *(assertions)*");
            }

            if (golden && assertions)
            {
                findings.Add($"{fixture}: FS-01's row marks it *(assertions)* and the directory has a golden");
            }
        }

        findings.ShouldBeEmpty(
            "FS-01's Fixtures preamble says every IMG fixture carries a golden — a product conversion's "
            + "canonical IR — unless its row is marked *(assertions)*. Either write the golden "
            + "(RENDLIO_WRITE_FIXTURES=1 against Rewrites_the_IMG_goldens_only_when_asked) or mark the "
            + "row and say in the fixture's README why a display list cannot carry its expectation.");
    }

    /// <summary>The golden is the IR the product writes for the committed bytes, byte for byte.</summary>
    /// <param name="fixture">The <c>IMG/name</c> id.</param>
    [Theory]
    [MemberData(nameof(WithGoldens))]
    public void Every_committed_IMG_golden_is_the_canonical_IR_of_a_product_conversion(string fixture)
    {
        byte[] golden = File.ReadAllBytes(GoldenPath(fixture));

        Canonical(fixture).ShouldBe(golden, fixture);

        // The golden is its own canonical form and a valid IR 1.0 document (FS-08 §6, §7) — which is
        // what proves every image op's imageId addresses an entry the document declares, densely.
        IrJson.WriteUtf8(IrJson.ReadUtf8(golden)).ShouldBe(golden, fixture);
        IrValidator.Validate(IrJson.ReadUtf8(golden)).Errors
            .Select(static error => error.ToString())
            .ShouldBeEmpty(fixture);
    }

    /// <summary>Rewrites the goldens FS-01's table owes, and only when asked.</summary>
    /// <remarks>
    /// The opt-in every golden family in this tree uses. A golden is re-baselined <em>after</em> the
    /// change that moved it has been shown to be the one intended, never as the way of finding out
    /// what it did.
    /// </remarks>
    [Fact]
    public void Rewrites_the_IMG_goldens_only_when_asked()
    {
        Dictionary<string, bool> table = FixtureTable();
        List<string> owed = [.. Directories().Where(fixture => table.TryGetValue(fixture, out bool assertions) && !assertions)];
        owed.ShouldNotBeEmpty();

        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in owed)
            {
                File.Exists(InputPath(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in owed)
        {
            File.WriteAllBytes(GoldenPath(fixture), Canonical(fixture));
        }
    }

    /// <summary>The canonical IR one deterministic, unlicensed product conversion writes.</summary>
    /// <param name="fixture">The <c>IMG/name</c> id.</param>
    /// <returns>The bytes FS-10 §2's <c>--emit-ir</c> wrote.</returns>
    internal static byte[] Canonical(string fixture)
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: InputPath(fixture));
        return File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName));
    }

    /// <summary>A fixture's committed workbook.</summary>
    internal static string InputPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    /// <summary>A fixture's committed golden, if it has one.</summary>
    internal static string GoldenPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "expected.ir.json");

    private static IEnumerable<string> Directories() =>
        Directory.EnumerateDirectories(RepoPaths.Fixture("IMG"))
            .Select(Path.GetFileName)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .Select(static name => "IMG/" + name);

    /// <summary>
    /// FS-01's Fixtures-table rows for <c>IMG/</c>, by fixture id, with whether the row carries the
    /// <c>*(assertions)*</c> marker.
    /// </summary>
    private static Dictionary<string, bool> FixtureTable()
    {
        string document = File.ReadAllText(Path.Combine(RepoPaths.Root, Fs01.Replace('/', Path.DirectorySeparatorChar)));
        int start = document.IndexOf("\n## Fixtures", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"{Fs01} no longer has a Fixtures section");
        int end = document.IndexOf("\n## Traceability", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, $"{Fs01}'s Fixtures section no longer ends at Traceability");

        Dictionary<string, bool> rows = new(StringComparer.Ordinal);
        foreach (string line in document[start..end].Split('\n'))
        {
            Match row = ImgRow().Match(line.Trim());
            if (row.Success)
            {
                rows[row.Groups["id"].Value] = row.Groups["marker"].Success;
            }
        }

        rows.ShouldNotBeEmpty($"{Fs01}'s Fixtures table parsed to no IMG rows");
        return rows;
    }

    /// <summary>One IMG row of FS-01's Fixtures table: the id in the first cell, and the marker.</summary>
    [GeneratedRegex(
        @"^\|\s*(?<id>IMG/[a-z0-9]+(?:-[a-z0-9]+)*)\s*(?<marker>\*\(assertions\)\*)?\s*\|",
        RegexOptions.CultureInvariant)]
    private static partial Regex ImgRow();
}
