using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// The decoder every FS-15 §5 step that decodes goes through — RFC 4648 §5's alphabet, RFC 7515's
/// unpadded form, and the canonical-tail rule.
/// </summary>
/// <remarks>
/// Worth its own suite rather than being covered incidentally through whole licences, because it is
/// the one piece of this module that is a general-purpose codec: a hole in it shows up as a licence
/// that "just does not verify", with no way to tell a decoding fault from a signing one.
/// </remarks>
public sealed class Base64UrlTextTests
{
    /// <summary>RFC 4648 §10's test vectors, in the unpadded url alphabet.</summary>
    /// <param name="encoded">The base64url text.</param>
    /// <param name="expected">The ASCII string it decodes to.</param>
    [Theory]
    [InlineData("", "")]
    [InlineData("Zg", "f")]
    [InlineData("Zm8", "fo")]
    [InlineData("Zm9v", "foo")]
    [InlineData("Zm9vYg", "foob")]
    [InlineData("Zm9vYmE", "fooba")]
    [InlineData("Zm9vYmFy", "foobar")]
    public void The_rfc_4648_vectors_decode(string encoded, string expected)
    {
        Assert.True(Base64UrlText.TryDecode(encoded, out byte[] bytes));
        Assert.Equal(expected, Encoding.ASCII.GetString(bytes));
    }

    /// <summary>The two url-alphabet characters, which standard base64 spells differently.</summary>
    /// <remarks>
    /// <c>-</c> and <c>_</c> carry the values 62 and 63, which standard base64 spells <c>+</c> and
    /// <c>/</c> — so <c>FB EF FF</c> is <c>--__</c> here and <c>++//</c> there. Without a case that
    /// uses both, a decoder that had them the wrong way round, or that quietly accepted either
    /// alphabet, would pass everything else in this suite.
    /// </remarks>
    [Fact]
    public void The_url_alphabet_characters_decode_to_their_own_values()
    {
        Assert.True(Base64UrlText.TryDecode("--__", out byte[] bytes));
        Assert.Equal(new byte[] { 0xFB, 0xEF, 0xFF }, bytes);
    }

    /// <summary>Anything outside the alphabet is refused.</summary>
    /// <param name="encoded">The text to refuse.</param>
    /// <remarks>
    /// Each of these is four characters, so the length is never what refuses them. The padded row
    /// is the one that matters: <c>=</c> is the character RFC 7515 says to omit, and a decoder that
    /// let it through would make every byte string spellable two ways.
    /// </remarks>
    [Theory]
    [InlineData("Zg==")]
    [InlineData("Zm+v")]
    [InlineData("Zm/v")]
    [InlineData("Zm v")]
    [InlineData("Zm\nv")]
    [InlineData("Zm.v")]
    [InlineData("Zm£v")]
    public void Characters_outside_the_alphabet_are_refused(string encoded) =>
        Assert.False(Base64UrlText.TryDecode(encoded, out _));

    /// <summary>A quantum of one character encodes no byte and is refused.</summary>
    /// <param name="encoded">The text to refuse.</param>
    [Theory]
    [InlineData("Z")]
    [InlineData("Zm9vZ")]
    public void A_one_character_quantum_is_refused(string encoded) =>
        Assert.False(Base64UrlText.TryDecode(encoded, out _));

    /// <summary>A short quantum whose spare bits are not zero is refused.</summary>
    /// <param name="canonical">The spelling whose spare bits are zero.</param>
    /// <param name="alias">The spelling that decodes to the same bytes with spare bits set.</param>
    /// <remarks>
    /// The two spellings in each row decode to identical bytes under a lenient decoder, which is
    /// exactly the problem: a licence's signature segment is the one part a signature does not
    /// cover, so two spellings of one signature would be two texts of one licence.
    /// </remarks>
    [Theory]
    [InlineData("Zg", "Zh")]
    [InlineData("Zm8", "Zm9")]
    public void A_non_canonical_tail_is_refused(string canonical, string alias)
    {
        Assert.True(Base64UrlText.TryDecode(canonical, out byte[] bytes));
        Assert.NotEmpty(bytes);
        Assert.False(Base64UrlText.TryDecode(alias, out _));
    }

    /// <summary>A refused decode hands back an empty array rather than null.</summary>
    [Fact]
    public void A_refused_decode_yields_an_empty_array()
    {
        Assert.False(Base64UrlText.TryDecode("Zg==", out byte[] bytes));
        Assert.Empty(bytes);
    }

    /// <summary>Every byte value survives a round trip through the minter's encoder.</summary>
    /// <remarks>
    /// The encoder here is the test assembly's and the decoder is the engine's, so the round trip
    /// crosses the boundary that matters: a fixture minted by one and read by the other.
    /// </remarks>
    [Fact]
    public void Every_byte_value_round_trips()
    {
        byte[] original = new byte[256];
        for (int value = 0; value < original.Length; value++)
        {
            original[value] = (byte)value;
        }

        for (int length = 0; length <= original.Length; length++)
        {
            string encoded = LicenseMinter.Encode(original[..length]);

            Assert.True(Base64UrlText.TryDecode(encoded, out byte[] decoded), encoded);
            Assert.Equal(original[..length], decoded);
        }
    }

    /// <summary>Both coordinates of every embedded key are 32 bytes.</summary>
    /// <remarks>
    /// The decoder's own stake in FS-15 §3: the table is text until something decodes it, and a
    /// coordinate that lost a character would otherwise first be noticed by a customer whose
    /// licence stopped verifying.
    /// </remarks>
    [Fact]
    public void Every_embedded_coordinate_decodes_to_32_bytes()
    {
        foreach (EmbeddedKey key in TestKeys.Trusted)
        {
            Assert.True(Base64UrlText.TryDecode(key.X, out byte[] x), $"{key.Kid} x");
            Assert.True(Base64UrlText.TryDecode(key.Y, out byte[] y), $"{key.Kid} y");
            Assert.Equal(32, x.Length);
            Assert.Equal(32, y.Length);
        }
    }
}
