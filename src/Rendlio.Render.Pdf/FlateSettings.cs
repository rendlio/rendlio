namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §8.4's "level 6, default strategy", stated once. No call site spells a tuning number.
/// </summary>
/// <remarks>
/// <para>
/// <b>What "level 6" means here.</b> It is not a byte-compatibility claim against zlib — nothing in
/// FS-07 asks for one, and a claim of that shape would be a promise about someone else's code. It
/// is the effort configuration: the four numbers below are zlib's own level-6 row (its
/// <c>configuration_table</c>), taken because level 6 is a named point on a scale that only means
/// something if the parameters that define it come along, and because it is the setting the clause
/// names. They are constants of this repository from here on; moving one moves every byte this
/// front emits, so it moves with an FS edit.
/// </para>
/// <para>
/// <b>What "default strategy" means here.</b> Both literals and matches are considered, and each
/// block is emitted in whichever of the three RFC 1951 forms — stored, fixed Huffman, dynamic
/// Huffman — costs the fewest bits. That is the "normal" of zlib's <c>Z_DEFAULT_STRATEGY</c>, as
/// opposed to <c>Z_FILTERED</c>, <c>Z_HUFFMAN_ONLY</c> (matches suppressed) or <c>Z_RLE</c>
/// (distances capped at 1). <see cref="DeflateEncoder"/> states the tie-break.
/// </para>
/// </remarks>
internal static class FlateSettings
{
    /// <summary>FS-07 §8.4's compression level. Documentation for the four numbers below, not a dial.</summary>
    internal const int Level = 6;

    /// <summary>
    /// A previous match at least this long shortens the hash-chain walk to a quarter of
    /// <see cref="MaxChain"/>. zlib level 6: <c>good_length = 32</c>.
    /// </summary>
    internal const int GoodLength = 32;

    /// <summary>
    /// Lazy matching stops looking once the match in hand is at least this long. zlib level 6:
    /// <c>max_lazy = 16</c>.
    /// </summary>
    internal const int MaxLazy = 16;

    /// <summary>
    /// A match at least this long ends the chain walk immediately. zlib level 6:
    /// <c>nice_length = 128</c>.
    /// </summary>
    internal const int NiceLength = 128;

    /// <summary>
    /// The most hash-chain positions one match search visits. zlib level 6: <c>max_chain = 128</c>.
    /// </summary>
    internal const int MaxChain = 128;
}
