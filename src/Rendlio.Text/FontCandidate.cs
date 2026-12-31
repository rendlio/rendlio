using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// One face FS-06 §1 may resolve to: the two things §1 matches on, and — once a resolution has
/// chosen it — the bytes and the digest that reach the IR.
/// </summary>
/// <remarks>
/// <para>
/// Built once per file per conversion — the scans that produce them are memoised on the resolver —
/// so each file is parsed once however many <see cref="FontKey"/>s the workbook asks for. A font
/// collection is several fonts in one file and gives a candidate for each (<see cref="ReadFile"/>).
/// </para>
/// <para>
/// <b>A scan keeps no bytes.</b> Matching a family reads the <c>name</c> table and matching a style
/// reads <c>OS/2</c> and <c>head</c>, so every file a source offers has to be opened once to learn
/// what it is — but a fonts directory, and far more so a platform font set, runs to hundreds of
/// megabytes, and holding all of it for the handful of faces a workbook asks for would count
/// against FS-12 §5's memory cap for nothing. So <see cref="Read"/> parses and lets the bytes go,
/// and <see cref="Materialise"/> reads them again at the moment a resolution has chosen the face. What
/// stays is a few kilobytes: which characters the face has (<see cref="SfntCoverage"/>), because the
/// search for a missing letter asks that of every face of a folder.
/// What a conversion holds is therefore one file's bytes at a time while scanning, plus the faces
/// the IR will actually carry.
/// </para>
/// <para>
/// The scan's answer about <em>which</em> family and style a file carries stands for the
/// conversion: <see cref="Materialise"/> re-reads the file but does not re-match it. It does
/// re-parse it, because bytes that are no longer an sfnt must not reach the IR as one, and that
/// failure is the same W5007-and-skip FS-06 §1 step 1 states for a file it cannot read.
/// </para>
/// <para>
/// <b>A face that gets past here is one a conversion can finish with.</b> Everything a conversion
/// reads out of a font later — its widths, its line height, its outlines, its subset — is read once
/// before the face is used, so a damaged file costs a warning and the next face of the family rather
/// than the document. <see cref="Read"/> does the part that is cheap enough for a whole folder;
/// <see cref="Materialise"/> does the rest, for the one face that was chosen.
/// </para>
/// </remarks>
internal sealed class FontCandidate
{
    /// <summary>Stands between a collection's file name and the number of one of its fonts.</summary>
    private const char CollectionMark = '#';

    private readonly Func<byte[]> _read;

    private readonly SfntCoverage _coverage;

    private byte[]? _bytes;
    private string? _sha256;

    private FontCandidate(
        string name,
        string location,
        Func<byte[]> read,
        SfntNames names,
        SfntFaceFlags flags,
        SfntCoverage coverage)
    {
        Name = name;
        Location = location;
        _read = read;
        Names = names;
        Flags = flags;
        _coverage = coverage;
    }

    /// <summary>
    /// How the face is named to a user: a file name for a fonts directory, the manifest resource
    /// name for a bundled face, and for a face of a collection the file name with its number behind it
    /// (<c>msgothic.ttc#2</c>, from 0). W5007's argument, and the key the fonts-directory scan sorts on.
    /// </summary>
    internal string Name { get; }

    /// <summary>
    /// Where the face is, as <c>rendlio sheets fonts list</c> prints it — the full path for a file
    /// in a fonts directory, the manifest resource name for a bundled face. Display only: nothing
    /// in FS-06 §1 matches, sorts or reports on it.
    /// </summary>
    internal string Location { get; }

    /// <summary>The family names FS-06 §1 matches against.</summary>
    internal SfntNames Names { get; }

    /// <summary>The style and embedding bits FS-06 §1 reads.</summary>
    internal SfntFaceFlags Flags { get; }

    /// <summary>
    /// The family this face is listed under by <c>rendlio sheets fonts list</c>: FS-06 §1's own
    /// preference — <c>name</c> ID 16 before ID 1, the English spelling before another — and
    /// <see cref="Name"/> for a face declaring neither. The report names a face by it too, when it draws
    /// letters the requested font does not have (FS-06 §6.4).
    /// </summary>
    /// <remarks>
    /// A display string built from the same two ids <see cref="MatchesFamily"/> compares, so the
    /// table names a family a user can then type into a workbook. It is not a fourth answer to
    /// "which family is this": a face carrying several spellings matches on all of them.
    /// </remarks>
    internal string DisplayFamily => Names.DisplayFamily ?? Name;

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
    /// <param name="location">
    /// Where the face is, for <see cref="Location"/>. <see langword="null"/> means
    /// <paramref name="name"/> already says it, which is true of a bundled face's resource name.
    /// </param>
    /// <returns>The candidate, not yet materialised.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
    /// <exception cref="SfntFormatException">
    /// The bytes cannot be read as an sfnt, are a <c>ttcf</c> collection (which <see cref="ReadFile"/>
    /// takes apart), lack a table a conversion needs, or declare in one of them something it cannot measure
    /// by (FS-06 §4). FS-06 §1 step 1 turns this into W5007 and skips the file.
    /// </exception>
    internal static FontCandidate Read(string name, Func<byte[]> read, string? location = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        return From(name, location ?? name, read, read());
    }

    /// <summary>
    /// Reads every font of one file: the one of a <c>.ttf</c> or <c>.otf</c>, each one of a collection.
    /// </summary>
    /// <remarks>
    /// A font of a collection is a candidate like any other from here on: what it is asked for later is a
    /// font file of its own (<see cref="SfntCollection.Font"/>), so nothing after this has to be told a
    /// number. One that cannot be read costs itself and not the others of its file.
    /// </remarks>
    /// <param name="file">The file.</param>
    /// <param name="unreadable">Told the name of each font of a collection that cannot be read.</param>
    /// <returns>The candidates, in the file's own order, none of them materialised.</returns>
    /// <exception cref="SfntFormatException">
    /// The file is no font (<see cref="Read"/>), or a collection whose header
    /// cannot be read.
    /// </exception>
    internal static IReadOnlyList<FontCandidate> ReadFile(FontFileHandle file, Action<string> unreadable)
    {
        byte[] bytes = file.Read();
        if (!SfntCollection.IsCollection(bytes))
        {
            return [From(file.Name, file.Location, file.Read, bytes)];
        }

        int count = SfntCollection.Count(bytes);
        List<FontCandidate> fonts = new(count);
        for (int index = 0; index < count; index++)
        {
            // Copied out of the loop variable: every closure below would otherwise read the last number.
            int member = index;
            string mark = CollectionMark + index.ToString(CultureInfo.InvariantCulture);
            try
            {
                fonts.Add(From(
                    file.Name + mark,
                    file.Location + mark,
                    () => SfntCollection.Font(file.Read(), member),
                    SfntCollection.Font(bytes, member)));
            }
            catch (SfntFormatException)
            {
                unreadable(file.Name + mark);
            }
        }

        return fonts;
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
    /// <param name="examine">
    /// Whether to read everything a conversion could later read (<see cref="Examine"/>). Not for a
    /// bundled face, whose bytes are pinned by their digest and were read this way by the tests.
    /// </param>
    /// <exception cref="SfntFormatException">
    /// What the file holds now is not an sfnt — it changed between the scan and this read — or a part
    /// of it that the scan did not look at is malformed.
    /// </exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    internal void Materialise(bool examine = false)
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
        var font = SfntFont.Read(bytes);
        if (examine)
        {
            Examine(font, bytes);
        }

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
    /// <b>Ids 16 and 1 are both consulted.</b> For one face that is a yes or a no. Between two faces of
    /// one source it is an order, and <see cref="IsNamed"/> is it: a face that has the name as its ID 1
    /// goes first.
    /// </para>
    /// </remarks>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <returns>Whether this face carries that family name.</returns>
    internal bool MatchesFamily(string requestedFamily) =>
        Contains(Names.Families, requestedFamily.Trim())
        || Contains(Names.TypographicFamilies, requestedFamily.Trim());

    /// <summary>
    /// Whether the requested family is this face's <c>name</c> ID 1, the name Windows knows it by.
    /// </summary>
    /// <remarks>
    /// A family of many weights has one ID 16 for all of them and an ID 1 for each: all of Yu Gothic, Yu
    /// Gothic Light and Yu Gothic Medium is "Yu Gothic" by ID 16, and the first file of the folder is the
    /// light one. Excel prints "Yu Gothic" with the face whose ID 1 that is (measured, FS-06 §1). Only the
    /// Windows records count: in its Macintosh record Candara Light has the ID 1 of Candara, and Windows
    /// lists it before Candara.
    /// </remarks>
    /// <param name="requestedFamily">The family the workbook asked for, verbatim.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsNamed(string requestedFamily) => Contains(Names.WindowsFamilies, requestedFamily.Trim());

    /// <summary>Whether the face has a glyph for every one of these characters.</summary>
    /// <param name="codePoints">The characters.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    internal bool Covers(IReadOnlyList<int> codePoints)
    {
        foreach (int codePoint in codePoints)
        {
            if (!_coverage.Contains(codePoint))
            {
                return false;
            }
        }

        return true;
    }

    private static FontCandidate From(string name, string location, Func<byte[]> read, byte[] bytes)
    {
        var font = SfntFont.Read(bytes);
        RefuseUnmeasurable(font);
        _ = OutlinesOf(bytes);
        return new FontCandidate(
            name,
            location,
            read,
            SfntNames.Read(font),
            SfntFaceFlags.Read(font),
            SfntCoverage.Read(font));
    }

    /// <summary>
    /// FS-06 §4's refusals: the tables a column width and a line height are measured from.
    /// </summary>
    private static void RefuseUnmeasurable(SfntFont font)
    {
        _ = SfntHorizontalMetrics.Read(font);
        _ = SfntDesignMetrics.Read(font);
        _ = SfntCharacterMap.Read(font);
    }

    private static SfntGlyphOutlines OutlinesOf(byte[] bytes) =>
        GlyphOutlineSource.Read(bytes)
        ?? throw new SfntFormatException(
            "The font carries neither 'glyf'/'loca' nor 'CFF ', so it has no outlines to draw.");

    /// <summary>
    /// Reads a face the way a whole conversion could: every glyph is drawn, into nothing, and the face
    /// is subset with every glyph kept, which walks its <c>cmap</c> and copies each table §11.2 names.
    /// </summary>
    private static void Examine(SfntFont font, byte[] bytes)
    {
        RefuseUnmeasurable(font);
        SfntGlyphOutlines outlines = OutlinesOf(bytes);
        ushort[] gids = new ushort[outlines.GlyphCount];
        var nowhere = new Nowhere();
        for (int gid = 0; gid < gids.Length; gid++)
        {
            gids[gid] = (ushort)gid;
            try
            {
                outlines.Walk((ushort)gid, 1.0, nowhere);
            }
            catch (InvalidOperationException malformed)
            {
                throw new SfntFormatException(malformed.Message);
            }
        }

        if (gids.Length == 0)
        {
            throw new SfntFormatException("The font defines no glyphs.");
        }

        _ = SfntSubsetWriter.Write(bytes, gids);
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

    /// <summary>Where an outline goes that is walked only to see that it can be.</summary>
    private sealed class Nowhere : IGlyphOutlineSink
    {
        /// <inheritdoc/>
        public void MoveTo(double x, double y)
        {
        }

        /// <inheritdoc/>
        public void LineTo(double x, double y)
        {
        }

        /// <inheritdoc/>
        public void QuadTo(double controlX, double controlY, double x, double y)
        {
        }

        /// <inheritdoc/>
        public void CubicTo(double control1X, double control1Y, double control2X, double control2Y, double x, double y)
        {
        }

        /// <inheritdoc/>
        public void Close()
        {
        }
    }
}
