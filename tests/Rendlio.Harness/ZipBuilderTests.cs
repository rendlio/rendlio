using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// Self-tests for the raw ZIP writer. What the archives it produces mean is asserted against the
/// engine in <c>tests/Rendlio.Ooxml.Tests</c>; what is left here is the arithmetic no fixture
/// assertion would catch on its own.
/// </summary>
public sealed class ZipBuilderTests
{
    /// <summary>
    /// The CRC-32 check value published with the algorithm: the sum of the nine ASCII bytes
    /// <c>123456789</c>.
    /// </summary>
    private const uint CheckValue = 0xCBF4_3926;

    [Fact]
    public void The_CRC_matches_the_published_check_value()
    {
        // The writer's CRC-32 is table-driven, because FS-12's scale fixtures put tens of
        // megabytes through it. Nothing else here would notice if the table were wrong:
        // System.IO.Compression does not verify CRCs on read, both headers of an entry carry the
        // same computed value, and the entry-shape comparison in SecFixtureTests checks that the
        // two headers agree rather than what they agree on. So the algorithm is pinned to the
        // constant the specification publishes for exactly this purpose.
        ZipBuilder.Crc32(Encoding.ASCII.GetBytes("123456789")).ShouldBe(CheckValue);
    }

    [Fact]
    public void The_CRC_of_nothing_is_zero()
    {
        // The reflected algorithm's initial and final complements have to cancel, which is the
        // half of it a check value over non-empty input cannot show.
        ZipBuilder.Crc32([]).ShouldBe(0u);
    }
}
