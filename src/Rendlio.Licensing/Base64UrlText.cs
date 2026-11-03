namespace Rendlio.Licensing;

/// <summary>
/// The base64url decoder every FS-15 §5 step that decodes goes through: RFC 4648 §5's alphabet,
/// RFC 7515's "with all trailing '=' omitted", and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Why this exists rather than a BCL call.</strong> <c>System.Buffers.Text.Base64Url</c>
/// arrived in .NET 9 and this library also targets <c>net8.0</c> (FS-00 §5), so a shared decoder
/// had to be written once regardless. Having written it, the rules below are the ones a licence
/// verifier wants and a general-purpose decoder does not enforce.
/// </para>
/// <para>
/// <strong>Strict about the alphabet.</strong> <c>+</c>, <c>/</c> and <c>=</c> are standard-base64
/// characters, not base64url ones, and a decoder that quietly accepted them would accept a token
/// no conformant JWS library would emit. Whitespace inside a segment is rejected for the same
/// reason — FS-15 §5 step 2 trims the candidate's *ends*, and §1 fixes the format as a single ASCII
/// line, so an interior space is a malformed token rather than something to tidy up.
/// </para>
/// <para>
/// <strong>Strict about canonical form.</strong> A quantum shorter than four characters carries
/// 2 or 4 bits beyond the bytes it encodes, and RFC 4648 §3.5 leaves it to the decoder whether a
/// non-zero remainder is an error. Here it is, because for the signature segment those bits are
/// not covered by anything: a signature is decoded from segment 3, and segment 3 is the one part
/// of a licence the signature does not sign. Accepting a non-canonical tail would mean the same
/// 64 signature bytes could be spelled several ways, so one licence would have several equally
/// valid texts. Rejecting costs one comparison and makes the encoding of any byte string unique.
/// Nothing in the field is narrowed by it: no licence has ever been minted (FS-15 §4), and the
/// service that will mint them emits canonical base64url. FS-15 §1 names no decoder, so this is
/// a decision rather than a restatement of the spec, and it is recorded as §17 OPEN-8.
/// </para>
/// </remarks>
internal static class Base64UrlText
{
    /// <summary>An empty result, so a failed decode never hands back <see langword="null"/>.</summary>
    private static readonly byte[] Nothing = [];

    /// <summary>
    /// Decodes unpadded base64url.
    /// </summary>
    /// <param name="text">The encoded text.</param>
    /// <param name="bytes">The decoded bytes, or an empty array when the text is not base64url.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is canonical, unpadded base64url.</returns>
    /// <remarks>
    /// Empty input decodes to zero bytes, which is what base64url says it means. No FS-15 caller
    /// can reach that: §5 step 3 requires three non-empty segments before anything is decoded, and
    /// an embedded coordinate is checked for its 32-byte length by
    /// <see cref="LicenseSignatureVerifier"/>.
    /// </remarks>
    internal static bool TryDecode(ReadOnlySpan<char> text, out byte[] bytes)
    {
        // A quantum of one character is 6 bits: too few to be any byte, too many to be nothing.
        // It is the one length that cannot be diagnosed by the trailing-bit check below, because
        // it produces no byte at all, so it is refused up front.
        if (text.Length % 4 == 1)
        {
            bytes = Nothing;
            return false;
        }

        byte[] decoded = new byte[(text.Length / 4 * 3) + ((text.Length % 4) is 0 ? 0 : (text.Length % 4) - 1)];

        int written = 0;
        int accumulator = 0;
        int pending = 0;
        foreach (char character in text)
        {
            int sextet = SextetOf(character);
            if (sextet < 0)
            {
                bytes = Nothing;
                return false;
            }

            accumulator = (accumulator << 6) | sextet;
            pending += 6;
            if (pending >= 8)
            {
                pending -= 8;
                decoded[written++] = (byte)(accumulator >> pending);
                accumulator &= (1 << pending) - 1;
            }
        }

        // The canonical-form rule: whatever is left over encodes no byte, so it must encode zero.
        if (accumulator != 0)
        {
            bytes = Nothing;
            return false;
        }

        bytes = decoded;
        return true;
    }

    /// <summary>
    /// The six bits a base64url character stands for, or a negative value when it is not one.
    /// </summary>
    /// <param name="character">The character to map.</param>
    /// <returns>0–63, or -1.</returns>
    /// <remarks>
    /// Ordinal arithmetic over the ASCII ranges rather than a lookup table or
    /// <c>char.IsAsciiLetterOrDigit</c> plus an index: the mapping is the definition of the
    /// alphabet, and writing it as arithmetic keeps it culture-free by construction — there is no
    /// comparison here for CA1307 to have an opinion about.
    /// </remarks>
    private static int SextetOf(char character) => character switch
    {
        >= 'A' and <= 'Z' => character - 'A',
        >= 'a' and <= 'z' => character - 'a' + 26,
        >= '0' and <= '9' => character - '0' + 52,
        '-' => 62,
        '_' => 63,
        _ => -1,
    };
}
