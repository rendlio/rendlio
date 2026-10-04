using System.IO.Compression;

namespace Rendlio.Harness;

/// <summary>
/// Self-tests for the hand-written deflate encoder. Everything the bomb fixtures claim rests
/// on two properties this file proves against the framework's own inflater: the stream decodes,
/// and it decodes to exactly the size asked for at exactly the advertised ratio. The FS-12 §5
/// side of it — that the ratio is under the 1000:1 cap and the size over a byte cap — is
/// asserted in <c>Rendlio.Ooxml.Tests.SecFixtureTests</c>, where the limits registry is.
/// </summary>
public sealed class DeflateBombTests
{
    public static TheoryData<long> Sizes => new(
    [
        // Zero, one, and the boundaries either side of the first back-reference: below
        // MatchDistance nothing can be a match, and the first match cannot appear until
        // MatchDistance + MatchLength bytes are asked for.
        0L,
        1L,
        DeflateBomb.MatchDistance - 1L,
        DeflateBomb.MatchDistance,
        DeflateBomb.MatchDistance + 1L,
        DeflateBomb.MatchDistance + DeflateBomb.MatchLength - 1L,
        DeflateBomb.MatchDistance + DeflateBomb.MatchLength,
        DeflateBomb.MatchDistance + DeflateBomb.MatchLength + 1L,
        (7L * DeflateBomb.MatchLength) + 13L,
        4L * 1024 * 1024,
    ]);

    [Theory]
    [MemberData(nameof(Sizes))]
    public void The_stream_inflates_to_exactly_the_size_asked_for(long uncompressedBytes)
    {
        Inflated(DeflateBomb.Create(uncompressedBytes)).ShouldBe(uncompressedBytes);
    }

    [Fact]
    public void Every_inflated_byte_is_the_filler()
    {
        // The size alone would be satisfied by a stream of zeros, and the fixtures' READMEs
        // describe their content, so the content is asserted rather than described.
        const long Size = (3 * DeflateBomb.MatchLength) + 7;

        byte[] inflated = new byte[Size + 1];
        using var source = new MemoryStream(DeflateBomb.Create(Size), writable: false);
        using var inflater = new DeflateStream(source, CompressionMode.Decompress);

        inflater.ReadExactly(inflated.AsSpan(0, (int)Size));
        inflated.AsSpan(0, (int)Size).IndexOfAnyExcept(DeflateBomb.Filler).ShouldBe(-1);
        inflater.Read(inflated.AsSpan((int)Size)).ShouldBe(0);
    }

    [Fact]
    public void The_ratio_is_the_one_the_encoding_fixes()
    {
        // BitsPerMatch bits per MatchLength bytes, and nothing about the runtime in it. A
        // change to the encoding that moved the ratio would land here rather than in a
        // fixture that quietly started tripping a different guard.
        const long Size = 64L * 1024 * 1024;

        long compressed = DeflateBomb.Create(Size).Length;

        (Size / compressed).ShouldBe(DeflateBomb.MatchLength * 8 / DeflateBomb.BitsPerMatch);
    }

    [Fact]
    public void Building_the_same_size_twice_gives_the_same_bytes()
    {
        const long Size = (5 * DeflateBomb.MatchLength) + 1;

        DeflateBomb.Create(Size).ShouldBe(DeflateBomb.Create(Size));
    }

    [Fact]
    public void A_negative_size_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => DeflateBomb.Create(-1));
    }

    // Inflates to a counting sink: a bomb's whole point is not fitting in memory, so its size
    // is measured rather than materialised.
    private static long Inflated(byte[] payload)
    {
        using var source = new MemoryStream(payload, writable: false);
        using var inflater = new DeflateStream(source, CompressionMode.Decompress);

        byte[] buffer = new byte[81_920];
        long total = 0;
        int read;
        while ((read = inflater.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
        }

        return total;
    }
}
