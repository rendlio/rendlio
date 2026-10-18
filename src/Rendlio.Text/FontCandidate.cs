using System.Security.Cryptography;

namespace Rendlio.Text;

/// <summary>
/// One face FS-06 §1 may resolve to: the two things §1 matches on, and — once a resolution has
/// chosen it — the bytes and the digest that reach the IR.
/// </summary>
/// <remarks>
/// <para>
/// Built once per file per conversion — the scans that produce them are memoised on the resolver —
/// so each file is parsed once however many <see cref="FontKey"/>s the workbook asks for.
/// </para>
/// <para>
/// <b>A scan keeps no bytes.</b> Matching a family reads the <c>name</c> table and matching a style
/// reads <c>OS/2</c> and <c>head</c>, so every file a source offers has to be opened once to learn
/// what it is — but a fonts directory, and far more so a platform font set, runs to hundreds of
/// megabytes, and holding all of it for the handful of faces a workbook asks for would count
/// against FS-12 §5's memory cap for nothing. So <see cref="Read"/> parses and lets the bytes go,
/// and <see cref="Materialise"/> reads them again at the moment a resolution has chosen the face.
/// What a conversion holds is therefore one file's bytes at a time while scanning, plus the faces
/// the IR will actually carry.
/// </para>
/// <para>
/// The scan's answer about <em>which</em> family and style a file carries stands for the
/// conversion: <see cref="Materialise"/> re-reads the file but does not re-match it. It does
/// re-parse it, because bytes that are no longer an sfnt must not reach the IR as one, and that
/// failure is the same W5007-and-skip FS-06 §1 step 1 states for a file it cannot read.
/// </para>
/// </remarks>
internal sealed class FontCandidate
{
    private readonly Func<byte[]> _read;

    private byte[]? _bytes;
    private string? _sha256;

    private FontCandidate(string name, Func<byte[]> read, SfntNames names, SfntFaceFlags flags)
    {
        Name = name;
        _read = read;
        Names = names;
        Flags = flags;
    }

    /// <summary>
    /// How the face is named to a user: a file name for a fonts directory, the manifest resource
    /// name for a bundled face. W5007's argument, and the key the fonts-directory scan sorts on.
    /// </summary>
    internal string Name { get; }

    /// <summary>The family names FS-06 §1 matches against.</summary>
    internal SfntNames Names { get; }

    /// <summary>The style and embedding bits FS-06 §1 reads.</summary>
    internal SfntFaceFlags Flags { get; }

    /// <summary>The complete font file, once <see cref="Materialise"/> has read it.</summary>
    /// <exception cref="InvalidOperationException">The face has not been materialised.</exception>
    internal byte[] Bytes => _bytes ?? throw NotMaterialised();

    /// <summary>Lowercase hex SHA-256 of <see cref="Bytes"/> — <c>ResolvedFont.SourceSha256</c>.</summary>
    /// <exception cref="InvalidOperationException">The face has not been materialised.</exception>
    internal string Sha256 => _sha256 ?? throw NotMaterialised();

    /// <summary>
    /// Reads one font file far enough to know what it is, and keeps the way back to it.
    /// </summary>
    /// <param name="name">The face's name within its source.</param>
    /// <param name="read">
    /// Reads the complete font file. Called once here and once more if a resolution chooses this
    /// face; may throw, and FS-06 §1 step 1 turns a failure into W5007 and skips the file.
    /// </param>
    /// <returns>The candidate, not yet materialised.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
    /// <exception cref="SfntFormatException">
    /// The bytes cannot be read as an sfnt, carry no <c>name</c> or <c>head</c> table, or are a
    /// <c>ttcf</c> collection (FS-06 OPEN-7). FS-06 §1 step 1 turns this into W5007 and skips the
    /// file.
    /// </exception>
    internal static FontCandidate Read(string name, Func<byte[]> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var font = SfntFont.Read(read());
        return new FontCandidate(name, read, SfntNames.Read(font), SfntFaceFlags.Read(font));
    }

    /// <summary>
    /// Reads the face's bytes and their digest, once per candidate per conversion.
    /// </summary>
    /// <remarks>
    /// The digest is computed from the bytes rather than taken from anywhere that records it —
    /// <c>Assets/manifest.json</c> carries one for each bundled face, and using it here would put a
    /// second answer to "what do these bytes hash to" on the path that reaches the IR. That value
    /// is provenance, and <c>BundledAssetsTests</c> pins it to the bytes from the other side.
    /// Idempotent, so two resolutions onto one face share the array rather than reading twice.
    /// </remarks>
    /// <exception cref="SfntFormatException">
    /// What the file holds now is not an sfnt — it changed between the scan and this read.
    /// </exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    internal void Materialise()
    {
        if (_bytes is not null)
        {
            return;
        }

        byte[] bytes = _read();

        // Re-parsed, and the result thrown away: what the scan learned about this file's family and
        // style stands for the conversion, but bytes that are no longer an sfnt must not reach the
        // IR as one. Fields are assigned after both, so a failure leaves the candidate exactly as
        // it was and the caller free to skip it.
        SfntFont.Read(bytes);

        _sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        _bytes = bytes;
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

    private static InvalidOperationException NotMaterialised() =>
        new("A font candidate's bytes are read only once a resolution has chosen it; call Materialise first.");
}
