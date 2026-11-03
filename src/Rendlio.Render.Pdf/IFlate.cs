namespace Rendlio.Render.Pdf;

/// <summary>
/// The one place a PDF stream is compressed (FS-07 §8.4).
/// </summary>
/// <remarks>
/// <para>
/// FS-07 §8.4 is normative and its wording is the whole design: "All streams compressed with a
/// managed Flate implementation <b>pinned in-tree</b> (level 6, default strategy) — identical bytes
/// across OS/architecture." Two of those three phrases are requirements no compressor supplied by
/// the platform can meet, and the third is what makes it matter: a PDF whose streams compress
/// differently on two machines is a PDF that does not reproduce, which is FS-00 §3 R4 and ADR-001's
/// swap criterion 2.
/// </para>
/// <para>
/// <b>The platform compressor was measured, not assumed, and it fails the clause.</b>
/// <c>System.IO.Compression.DeflateStream</c> is a native zlib-ng carried by the runtime, so its
/// output is a property of the runtime rather than of this repository. On net10.0 it happens to
/// agree across win-x64 and linux-x64; on <b>net8.0 — the lower of the two frameworks this assembly
/// ships (<c>src/Directory.Build.props</c>) — it does not</b>. The numbers, the corpus and the
/// probe are in <c>docs/adr/015-in-tree-flate.md</c> §A.
/// </para>
/// <para>
/// <b>The seam exists so a swap is one file.</b> <see cref="PinnedFlate"/> is the implementation
/// FS-07 §8.4 asks for; nothing else in this assembly may reach a compressor directly. That is also
/// what gives the determinism child (FS-07 §8.1–§8.3) one thing to pin rather than a call site per
/// stream.
/// </para>
/// <para>
/// <b>PdfSharp compresses nothing on our behalf.</b> ADR-001 Addendum A §A.6 instruction 7 measured
/// the route: streams are handed over already deflated, with <c>/Filter /FlateDecode</c> set by us
/// and <c>Options.NoCompression = true</c>. An emitter that lets PdfSharp compress instead does not
/// satisfy §8.4 merely by having this interface available — it has to route through it.
/// </para>
/// </remarks>
public interface IFlate
{
    /// <summary>
    /// Compresses <paramref name="data"/> into the byte sequence a PDF stream marked
    /// <c>/Filter /FlateDecode</c> carries.
    /// </summary>
    /// <param name="data">The bytes to compress. An empty span is valid and produces a valid stream.</param>
    /// <returns>
    /// A zlib stream (RFC 1950: a two-byte header, RFC 1951 deflate data, and a big-endian Adler-32
    /// of <paramref name="data"/>). ISO 32000-1 §7.4.4 defines <c>FlateDecode</c> as the
    /// zlib/deflate method, so the wrapper is part of what a PDF reader expects — not an extra.
    /// </returns>
    public byte[] Compress(ReadOnlySpan<byte> data);
}
