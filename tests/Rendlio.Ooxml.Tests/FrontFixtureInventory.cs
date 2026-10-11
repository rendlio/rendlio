namespace Rendlio.Ooxml.Tests;

/// <summary>
/// Every workbook the FS-01 front committed, read off the fixture tree rather than listed.
/// </summary>
/// <remarks>
/// <para>Discovered rather than enumerated on purpose. <see cref="ParseFixtures.All"/> and
/// <see cref="StyleFixtures.All"/> list the fixtures whose <em>generators</em> live beside them,
/// which is a different set from "every workbook committed under the two areas FS-01's fixture
/// table owns": neither list carries a fixture's second and third workbooks — seven of them
/// today, across <c>sheetdata-unordered</c>, <c>dxf-records</c>, <c>indexed-palette</c>,
/// <c>theme-sysclr-no-lastclr</c> and <c>xf-apply-flags</c> — and a fixture directory added by a
/// later front would have to be remembered into both. The audits in
/// <see cref="Fs01DeterminismTests"/> are the front's closing gate, so their coverage has to be the
/// tree's own contents — a fixture nobody added here would otherwise pass by not being looked
/// at.</para>
/// <para>FS-01's fixture table also names hostile-input fixtures (<c>not-a-zip</c>,
/// <c>zip-bomb-ratio</c>, <c>dtd-doctype</c>) that FS-12's front owns and committed under
/// <c>SEC/</c>. They are excluded here because they are that module's fixtures — <c>SEC/</c> is
/// swept by <see cref="SecFixtureTests"/> and the FS-12 suites — and because most of them are
/// deliberately-malformed bytes rather than workbooks.</para>
/// </remarks>
internal static class FrontFixtureInventory
{
    /// <summary>The fixture areas FS-01's own fixture table commits workbooks under (FS-00 §7).</summary>
    internal static IReadOnlyList<string> Areas { get; } = ["PARSE", "STY"];

    /// <summary>
    /// Every committed input workbook under <see cref="Areas"/>, as
    /// <c>AREA/name/file.xlsx</c> repo-relative ids in ordinal order.
    /// </summary>
    internal static IReadOnlyList<string> Inputs { get; } = Discover();

    /// <summary>The absolute path of an id from <see cref="Inputs"/>.</summary>
    /// <param name="input">The id.</param>
    /// <returns>The absolute path.</returns>
    internal static string Absolute(string input) =>
        Path.Combine(RepoPaths.Root, "spec", "fixtures", input.Replace('/', Path.DirectorySeparatorChar));

    private static List<string> Discover()
    {
        string fixtures = Path.Combine(RepoPaths.Root, "spec", "fixtures");
        List<string> inputs = [];

        foreach (string area in Areas)
        {
            foreach (string directory in Directory.EnumerateDirectories(Path.Combine(fixtures, area)))
            {
                // `input*` and not `*`: a fixture directory also holds its README and may hold an
                // `expected.ir.json`, and a fixture whose subject is a second workbook names it
                // `input-<what-it-varies>.xlsx` — the convention every multi-workbook directory in
                // the tree already follows.
                foreach (string file in Directory
                    .EnumerateFiles(directory, "input*.xls*")
                    .Where(static path => !path.EndsWith(".xlsb", StringComparison.OrdinalIgnoreCase)))
                {
                    inputs.Add($"{area}/{Path.GetFileName(directory)}/{Path.GetFileName(file)}");
                }
            }
        }

        inputs.Sort(StringComparer.Ordinal);
        return inputs;
    }
}
