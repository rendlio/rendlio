using System.Security.Cryptography;

namespace Rendlio.Text;

/// <summary>
/// One face FS-06 §1 may resolve to: its bytes, their digest, and the two things §1 matches on.
/// </summary>
/// <remarks>
/// Built once per file per conversion — the scans that produce them are memoised on the resolver —
/// so the bytes are read once, hashed once and parsed once however many <see cref="FontKey"/>s the
/// workbook asks for.
/// </remarks>
internal sealed class FontCandidate
{
    private FontCandidate(string name, byte[] bytes, string sha256, SfntNames names, SfntFaceFlags flags)
    {
        Name = name;
        Bytes = bytes;
        Sha256 = sha256;
        Names = names;
        Flags = flags;
    }

    /// <summary>
    /// How the face is named to a user: a file name for a fonts directory, the manifest resource
    /// name for a bundled face. W5007's argument, and the key the fonts-directory scan sorts on.
    /// </summary>
    internal string Name { get; }

    /// <summary>The complete font file.</summary>
    internal byte[] Bytes { get; }

    /// <summary>Lowercase hex SHA-256 of <see cref="Bytes"/> — <c>ResolvedFont.SourceSha256</c>.</summary>
    internal string Sha256 { get; }

    /// <summary>The family names FS-06 §1 matches against.</summary>
    internal SfntNames Names { get; }

    /// <summary>The style and embedding bits FS-06 §1 reads.</summary>
    internal SfntFaceFlags Flags { get; }

    /// <summary>
    /// Reads one font file into a candidate.
    /// </summary>
    /// <remarks>
    /// The digest is computed from the bytes rather than taken from anywhere that records it —
    /// <c>Assets/manifest.json</c> carries one for each bundled face, and using it here would put a
    /// second answer to "what do these bytes hash to" on the path that reaches the IR. That value
    /// is provenance, and <c>BundledAssetsTests</c> pins it to the bytes from the other side.
    /// </remarks>
    /// <param name="name">The face's name within its source.</param>
    /// <param name="bytes">The complete font file.</param>
    /// <returns>The candidate.</returns>
    /// <exception cref="SfntFormatException">
    /// The bytes cannot be read as an sfnt, carry no <c>name</c> or <c>head</c> table, or are a
    /// <c>ttcf</c> collection (FS-06 OPEN-7). FS-06 §1 step 1 turns this into W5007 and skips the
    /// file.
    /// </exception>
    internal static FontCandidate Read(string name, byte[] bytes)
    {
        var font = SfntFont.Read(bytes);
        return new FontCandidate(
            name,
            bytes,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            SfntNames.Read(font),
            SfntFaceFlags.Read(font));
    }

    /// <summary>
    /// FS-06 §1's family match: the requested family against <c>name</c> IDs 16 then 1, Unicode
    /// case-fold, trimmed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The fold is ordinal-case-insensitive.</b> FS-06 §1 says "Unicode case-fold" and FS-00 §3
    /// R4 says the output is a function of the input bytes and the options alone; the framework's
    /// culture-aware comparisons are backed by the host's ICU build, which differs between a
    /// developer's machine and the CI runner (docs/DEVELOPMENT.md §6 row 3), so a fold that read
    /// ICU could give two answers for one workbook. <see cref="StringComparer.OrdinalIgnoreCase"/>
    /// is the framework's ICU-independent case-insensitive comparison and is the same comparer
    /// FS-06 §1 step 1's scan order already names.
    /// </para>
    /// <para>
    /// <b>Ids 16 and 1 are both consulted, ID 16 first.</b> The FS writes "IDs 16 then 1", which
    /// for one candidate's yes-or-no answer is an order without a difference. Where it could make
    /// one — two files in a directory, one matching on ID 16 and one on ID 1 — the winner is the
    /// earlier in FS-06 §1 step 1's scan order rather than the ID-16 match, because §1 states the
    /// scan order and states no ranking between the two ids (FS-06 OPEN-8).
    /// </para>
    /// </remarks>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <returns>Whether this face carries that family name.</returns>
    internal bool MatchesFamily(string requestedFamily)
    {
        string wanted = requestedFamily.Trim();
        return Contains(Names.TypographicFamilies, wanted) || Contains(Names.Families, wanted);
    }

    private static bool Contains(IReadOnlyList<string> names, string wanted)
    {
        foreach (string name in names)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(name.Trim(), wanted))
            {
                return true;
            }
        }

        return false;
    }
}
