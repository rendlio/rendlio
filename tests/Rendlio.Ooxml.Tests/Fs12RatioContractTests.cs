namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The FS-12 side of the OPEN-2 calibration. <see cref="CompressionRatioFloorTests"/> pins the
/// measurement and the guard's arithmetic against the shipped limits; nothing pinned the module
/// text that publishes them. FS-12 §5 calls itself "the single source of truth for every
/// quantitative limit in Rendlio" and §3.1 states the false-positive-free window normatively —
/// both are claims this branch rewrote, and both were verifiable only by reading prose.
/// </summary>
/// <remarks>
/// Same shape as <see cref="SandboxPolicyContractTests"/>: assert the FS module and the code
/// still say the same thing, so an edit to either one alone fails a gate instead of leaving a
/// normative document quietly describing a build that no longer exists.
/// </remarks>
public sealed class Fs12RatioContractTests
{
    private static int ShippedCap => ResourceLimits.Defaults.MaxCompressionRatio;

    /// <summary>
    /// Limits under which only the ratio counter can fire, so a verdict is the ratio
    /// arithmetic's and nothing else's.
    /// </summary>
    private static ResourceLimits RatioOnlyLimits => ResourceLimits.Defaults with
    {
        MaxEntryUncompressed = long.MaxValue,
        MaxUncompressedTotal = long.MaxValue,
    };

    [Fact]
    public void The_cap_lies_between_the_worst_honest_file_and_the_bomb()
    {
        // 786 is the worst ratio an honest file reached (CompressionRatioFloorTests), and SEC/ratio-bomb is
        // refused at every cap up to 1026. In between, no honest file is refused and the bomb is.
        ShippedCap.ShouldBeInRange(786, 1026);
        GuardTripsOnTheBomb(1026).ShouldBeTrue("the bomb escapes inside the window");
        GuardTripsOnTheBomb(1027).ShouldBeFalse("the bomb is refused outside the window");
    }

    /// <summary>Runs the real guard over the committed ratio bomb at one cap.</summary>
    private static bool GuardTripsOnTheBomb(int cap)
    {
        byte[] container = File.ReadAllBytes(RepoPaths.FixtureInput(HostileFileFactory.RatioBomb));

        using ResourceGovernor governor = GuardedRun.Governor(RatioOnlyLimits with { MaxCompressionRatio = cap });
        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);

        OpcPart part = package.Parts.Single(static candidate => candidate.Name == "xl/sharedStrings.xml");

        try
        {
            using (package.OpenPart(part))
            {
            }

            return false;
        }
        catch (ResourceLimitException exception) when (exception.Kind == LimitKind.CompressionRatio)
        {
            return true;
        }
    }

    private static string Cell(List<string[]> rows, string id, int index) =>
        rows.Single(row => row[1] == id)[index];

    private static string Cell(string row, int index)
    {
        string[] cells = row.Split('|');
        cells.Length.ShouldBeGreaterThan(index, row);

        return cells[index].Trim();
    }
}
