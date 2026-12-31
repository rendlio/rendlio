using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Ir;

/// <summary>
/// One face's glyph outlines, read out of the face itself: a <c>glyf</c> record's contour end points,
/// flags and coordinate deltas decoded by the format's rules, composites placed under their F2Dot14
/// transforms, the hinting program skipped — or, for an <c>.otf</c> face, the charstring in its
/// <c>CFF&#160;</c> table (<see cref="CffFontProgram"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the outline is read here and not asked of a scaler.</b> FS-07 §11 is the measurement:
/// handing a glyph to the platform's scaler — DirectWrite on Windows, FreeType on Linux — spells
/// one outline two ways, and no snap of the coordinates recovers the record's numbers from both.
/// DirectWrite unfolds quadratics into cubics that Skia's single-precision check declines to fold
/// back (150 of Carlito-Regular's 2754 outlines); FreeType works in 26.6 fixed point, exact for a
/// 2048-unit em and up to half a design unit out for a 1000-unit one (12 to 59 glyphs of each
/// Caladea face); and the two do not even agree on whether a contour carries a line back to its
/// start, which Skia's scan converter is not neutral about. A <c>glyf</c> record, by contrast, is
/// integers, and the scale to points is binary64 arithmetic over the same operands on every host.
/// </para>
/// <para>
/// <b>Why it lives in <c>Rendlio.Ir</c>.</b> Both back-ends draw this record and FS-00 §4 makes them
/// siblings that must not reference each other, so a shared reader has to live below both — the
/// argument FS-07 §4 already made for <see cref="GlyphPlacement"/>, and for the same reason:
/// "shared" is not a property a type can have by being written twice, and
/// <c>PNG/pdf-raster-agreement</c> fails the moment the two paths compute their own.
/// <c>Rendlio.Text</c> is the other candidate and is ruled out by FS-00 §3 R1 — it references
/// <c>Rendlio.Ooxml</c> and <c>Rendlio.Model</c>, so siting it there puts stages 1 and 2 into both
/// emitters' closures. <c>Rendlio.Ir</c> is a family-shared contract (FS-00 §14), but a
/// non-serialized reader is outside the FS-08 §2 rule 4 freeze, which covers the §3 type set, the
/// §3.1 op table and the §6 canonical form — the same reading FS-07 §4 records for
/// <see cref="GlyphPlacement"/>.
/// </para>
/// <para>
/// <b>Three consumers, one record.</b> FS-07 §11 rasterises every PNG text run from it; FS-07 §7 row 5
/// draws gid 0 from it as PDF path ops, so that a placeholder box on the page and the same box in
/// the raster are one geometry rather than two derivations of it; and FS-06 §13 hands it to the
/// layout, which turns the text of an angled cell. FS-06 §11.2 embeds this same record in the PDF
/// subset with its hinting program dropped, which is what makes "raster geometry identical to the
/// PDF outlines" one record read twice rather than an agreement to be maintained.
/// </para>
/// <para>
/// <b>What it reads, and what it deliberately does not.</b> <c>head</c> for <c>unitsPerEm</c> and
/// <c>indexToLocFormat</c>, <c>maxp</c> for <c>numGlyphs</c>, and <c>loca</c> with <c>glyf</c> or
/// <c>CFF&#160;</c>. Nothing else — no <c>cmap</c>, no <c>name</c>, no <c>hmtx</c>: which code point maps
/// to which glyph is FS-06 §6's and reaches this side as an id, and an advance arrives on FS-06
/// §11.6's handoff. The hinting program is skipped, because the unhinted outline is the one both
/// fronts are specified to draw (FS-06 §11.2), and <c>ROUND_XY_TO_GRID</c>, a hinting-time
/// instruction, is not applied.
/// </para>
/// <para>
/// <b>Every diagnostic names the seam its bytes arrived on.</b> A malformed face is a wiring or
/// corruption fault rather than a document one, and the two consumers are handed their bytes by
/// different seams — FS-07 §11's face lookup and FS-07 §1's <c>EmbedFont</c> handoff — so the
/// sentence that says where to look is the caller's, taken at <see cref="TryRead"/> and appended to
/// every message this type raises.
/// </para>
/// </remarks>
public sealed class SfntGlyphOutlines
{
    /// <summary>
    /// How deep a composite may nest components before it is refused as a cycle or a hostile
    /// record. The format bounds it through <c>maxp.maxComponentDepth</c>, which real faces put at
    /// one to four; this is a ceiling for the walk, not a rule the FS states.
    /// </summary>
    public const int MaxCompositeDepth = 16;

    /// <summary>
    /// The most points one glyph may accumulate: the format's own limit, since a composite's point
    /// indices and <c>maxp.maxCompositePoints</c> are both <c>uint16</c>.
    /// </summary>
    public const int MaxPoints = ushort.MaxValue;

    /// <summary>
    /// The most components one glyph may be built from, counted over all levels. Depth alone does not
    /// bound the work: sixteen levels of a composite that names the next one a thousand times never
    /// reach <see cref="MaxPoints"/> if the last glyph is empty.
    /// </summary>
    public const int MaxComponents = ushort.MaxValue;

    private const uint VersionTrueType = 0x00010000;
    private const uint VersionAppleTrueType = 0x74727565; // 'true'
    private const uint VersionOpenTypeCff = 0x4F54544F;   // 'OTTO'

    private const int OffsetTableLength = 12;
    private const int DirectoryRecordLength = 16;

    private const uint HeadTag = ((uint)'h' << 24) | ((uint)'e' << 16) | ((uint)'a' << 8) | 'd';
    private const uint MaxpTag = ((uint)'m' << 24) | ((uint)'a' << 16) | ((uint)'x' << 8) | 'p';
    private const uint LocaTag = ((uint)'l' << 24) | ((uint)'o' << 16) | ((uint)'c' << 8) | 'a';
    private const uint GlyfTag = ((uint)'g' << 24) | ((uint)'l' << 16) | ((uint)'y' << 8) | 'f';
    private const uint CffTag = ((uint)'C' << 24) | ((uint)'F' << 16) | ((uint)'F' << 8) | ' ';

    private const int HeadUnitsPerEmOffset = 18;
    private const int HeadIndexToLocFormatOffset = 50;
    private const int HeadMinimumLength = HeadIndexToLocFormatOffset + sizeof(short);
    private const int MaxpNumGlyphsOffset = 4;
    private const int MaxpMinimumLength = MaxpNumGlyphsOffset + sizeof(ushort);

    /// <summary>Bytes of a glyph record before its first contour end point or component.</summary>
    private const int GlyphHeaderLength = 10;

    // Simple-glyph flags (OpenType glyf, "Simple Glyph Flags").
    private const byte OnCurve = 0x01;
    private const byte XShort = 0x02;
    private const byte YShort = 0x04;
    private const byte Repeat = 0x08;
    private const byte XSameOrPositive = 0x10;
    private const byte YSameOrPositive = 0x20;

    // Composite-glyph flags (OpenType glyf, "Composite Glyph Flags").
    private const int ArgsAreWords = 0x0001;
    private const int ArgsAreXyValues = 0x0002;
    private const int HaveScale = 0x0008;
    private const int MoreComponents = 0x0020;
    private const int HaveXAndYScale = 0x0040;
    private const int HaveTwoByTwo = 0x0080;
    private const int ScaledComponentOffset = 0x0800;

    /// <summary>One F2Dot14 unit: the transform fields are 2.14 fixed point.</summary>
    private const double F2Dot14 = 1.0 / 16384.0;

    private readonly ReadOnlyMemory<byte> _glyf;
    private readonly uint[] _offsets;
    private readonly CffFontProgram? _cff;
    private readonly string _provenance;

    private SfntGlyphOutlines(
        int unitsPerEm,
        int glyphCount,
        ReadOnlyMemory<byte> glyf,
        uint[] offsets,
        CffFontProgram? cff,
        string provenance)
    {
        UnitsPerEm = unitsPerEm;
        GlyphCount = glyphCount;
        _glyf = glyf;
        _offsets = offsets;
        _cff = cff;
        _provenance = provenance;
    }

    /// <summary><c>head.unitsPerEm</c> — the em square in design units, never zero.</summary>
    public int UnitsPerEm { get; }

    /// <summary>How many glyphs the face defines — <c>maxp.numGlyphs</c>.</summary>
    public int GlyphCount { get; }

    /// <summary>
    /// The width of the upright stems in design units, where the face states it itself: an <c>.otf</c>
    /// face may, a TrueType one has no place for it.
    /// </summary>
    public double? StandardVerticalStem => _cff?.StandardVerticalStem;

    /// <summary>
    /// Reads one face's outline tables, when the bytes are an sfnt that has some.
    /// </summary>
    /// <param name="face">The complete font file, or the FS-06 §11 subset of one.</param>
    /// <param name="provenance">
    /// One sentence naming the seam <paramref name="face"/> arrived on, appended to every diagnostic
    /// this face raises. The bytes reach the two back-ends by different routes and a message that
    /// does not say which one is a message nobody can act on.
    /// </param>
    /// <param name="read">The face, or <see langword="null"/> when the bytes are not this reader's.</param>
    /// <returns>
    /// <see langword="true"/> when the bytes are an sfnt whose directory declares <c>glyf</c> and
    /// <c>loca</c>, or <c>CFF&#160;</c>, inside the file. <see langword="false"/> for anything else —
    /// bytes that are not an sfnt, a <c>ttcf</c> collection, a face with no such table, or a
    /// directory that does not fit the file — which leaves the caller to decide what a face this
    /// reader cannot serve means on its own front.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="provenance"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The bytes carry exactly one of <c>glyf</c> and <c>loca</c>, no <c>head</c> or <c>maxp</c> long
    /// enough to read, an <c>indexToLocFormat</c> that is neither 0 nor 1, a <c>loca</c> too short for
    /// <c>numGlyphs</c>, offsets that decrease or run past <c>glyf</c>, or a <c>CFF&#160;</c> table that
    /// does not hold what its own offsets say.
    /// </exception>
    public static bool TryRead(
        ReadOnlyMemory<byte> face,
        string provenance,
        [NotNullWhen(true)] out SfntGlyphOutlines? read)
    {
        ArgumentNullException.ThrowIfNull(provenance);

        read = null;
        ReadOnlySpan<byte> file = face.Span;
        if (file.Length < OffsetTableLength)
        {
            return false;
        }

        uint version = BinaryPrimitives.ReadUInt32BigEndian(file);
        if (version is not (VersionTrueType or VersionAppleTrueType or VersionOpenTypeCff))
        {
            // A 'ttcf' collection lands here too: the resolver takes the one font that is meant out of it
            // before anything reaches this seam (FS-06 §1), so choosing one here would be a guess.
            // 'OTTO' passes: it is an sfnt, and whether it carries glyf is the directory's answer,
            // not the version's.
            return false;
        }

        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(file[4..]);
        long directoryEnd = OffsetTableLength + ((long)tableCount * DirectoryRecordLength);
        if (directoryEnd > file.Length)
        {
            return false;
        }

        ReadOnlyMemory<byte> head = default, maxp = default, loca = default, glyf = default, cff = default;
        bool hasHead = false, hasMaxp = false, hasLoca = false, hasGlyf = false, hasCff = false;
        for (int index = 0; index < tableCount; index++)
        {
            int record = OffsetTableLength + (index * DirectoryRecordLength);
            uint tag = BinaryPrimitives.ReadUInt32BigEndian(file[record..]);
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(file[(record + 8)..]);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(file[(record + 12)..]);

            // 64-bit arithmetic on two 32-bit fields read out of the font: their sum overflows
            // uint32, and the overflowed value can compare as "inside the file".
            if ((long)offset + length > file.Length)
            {
                return false;
            }

            ReadOnlyMemory<byte> table = face.Slice((int)offset, (int)length);
            switch (tag)
            {
                case HeadTag when !hasHead:
                    // The first record carrying a tag wins, as in Rendlio.Text's reader: the
                    // format requires each tag once, and a stated rule for a file that breaks
                    // that is what FS-00 §3 R4 asks for over the array's walk order.
                    head = table;
                    hasHead = true;
                    break;
                case MaxpTag when !hasMaxp:
                    maxp = table;
                    hasMaxp = true;
                    break;
                case LocaTag when !hasLoca:
                    loca = table;
                    hasLoca = true;
                    break;
                case GlyfTag when !hasGlyf:
                    glyf = table;
                    hasGlyf = true;
                    break;
                case CffTag when !hasCff:
                    cff = table;
                    hasCff = true;
                    break;
                default:
                    break;
            }
        }

        if (!hasGlyf && !hasLoca && !hasCff)
        {
            return false;
        }

        if (hasGlyf != hasLoca)
        {
            throw new InvalidOperationException(
                "The face carries '" + (hasGlyf ? "glyf" : "loca") + "' without '"
                + (hasGlyf ? "loca" : "glyf") + "'; neither table means anything without the other. "
                + provenance);
        }

        if (!hasHead || head.Length < HeadMinimumLength)
        {
            throw new InvalidOperationException(
                "The face carries outlines but no 'head' table long enough to read unitsPerEm "
                + "and indexToLocFormat from. " + provenance);
        }

        if (!hasMaxp || maxp.Length < MaxpMinimumLength)
        {
            throw new InvalidOperationException(
                "The face carries outlines but no 'maxp' table long enough to read numGlyphs "
                + "from. " + provenance);
        }

        int unitsPerEm = BinaryPrimitives.ReadUInt16BigEndian(head.Span[HeadUnitsPerEmOffset..]);
        if (unitsPerEm == 0)
        {
            throw new InvalidOperationException("The face declares head.unitsPerEm = 0. " + provenance);
        }

        int glyphCount = BinaryPrimitives.ReadUInt16BigEndian(maxp.Span[MaxpNumGlyphsOffset..]);
        if (!hasGlyf)
        {
            var program = CffFontProgram.Read(cff, provenance);
            if (program.GlyphCount < glyphCount)
            {
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"The face declares {glyphCount} glyphs and its CFF table holds {program.GlyphCount}. {provenance}"));
            }

            read = new SfntGlyphOutlines(unitsPerEm, glyphCount, default, [], program, provenance);
            return true;
        }

        short indexToLocFormat = BinaryPrimitives.ReadInt16BigEndian(head.Span[HeadIndexToLocFormatOffset..]);
        if (indexToLocFormat is not (0 or 1))
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"The face declares head.indexToLocFormat = {indexToLocFormat}, which is neither the short (0) nor the long (1) loca format. {provenance}"));
        }

        int entries = glyphCount + 1;
        int entrySize = indexToLocFormat == 0 ? sizeof(ushort) : sizeof(uint);
        if (loca.Length < entries * entrySize)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"The face's loca is {loca.Length} bytes; {glyphCount} glyphs in the {(indexToLocFormat == 0 ? "short" : "long")} format need {entries * entrySize}. {provenance}"));
        }

        uint[] offsets = new uint[entries];
        ReadOnlySpan<byte> locaBytes = loca.Span;
        for (int entry = 0; entry < entries; entry++)
        {
            // The short format stores half the offset, so it can only describe an even offset and
            // a glyf table below 128 KiB — which is what makes the vendored Caladea short-loca and
            // Carlito long-loca, and why both widths are read.
            offsets[entry] = indexToLocFormat == 0
                ? (uint)BinaryPrimitives.ReadUInt16BigEndian(locaBytes[(entry * sizeof(ushort))..]) * 2u
                : BinaryPrimitives.ReadUInt32BigEndian(locaBytes[(entry * sizeof(uint))..]);

            if (entry > 0 && offsets[entry] < offsets[entry - 1])
            {
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"The face's loca offset for glyph {entry} is {offsets[entry]}, below the {offsets[entry - 1]} of the glyph before it. {provenance}"));
            }
        }

        if (offsets[entries - 1] > (uint)glyf.Length)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"The face's loca ends at {offsets[entries - 1]}, past its {glyf.Length}-byte glyf table. {provenance}"));
        }

        read = new SfntGlyphOutlines(unitsPerEm, glyphCount, glyf, offsets, cff: null, provenance);
        return true;
    }

    /// <summary>
    /// Walks one glyph's contours into a sink at a size, with the glyph origin at (0, 0), in
    /// FS-00 §6's coordinates: points, y down.
    /// </summary>
    /// <param name="gid">The glyph id, as the IR carries it.</param>
    /// <param name="sizePt">The run's em size in points.</param>
    /// <param name="sink">Where the segments go.</param>
    /// <returns>
    /// <see langword="true"/> when at least one contour was started; <see langword="false"/> for a
    /// glyph that draws nothing — no contours, a space most commonly, or contours of single points —
    /// in which case <paramref name="sink"/> was never called.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizePt"/> is not positive and finite.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="gid"/> is not one this face defines, or its record — or a component's — is
    /// malformed: it ends inside a field it declares, its contour end points do not ascend, a
    /// composite nests past <see cref="MaxCompositeDepth"/>, grows past <see cref="MaxPoints"/> or
    /// <see cref="MaxComponents"/>, or matches a point neither glyph has; or its charstring cannot be
    /// run.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The scale is <c>units × sizePt / unitsPerEm</c> in binary64; the y axis is flipped, because a
    /// <c>glyf</c> record's y grows upward and FS-00 §6's grows downward. An implied on-curve point
    /// is the exact midpoint of its two off-curve neighbours in design units, so it is a
    /// half-integer and scales like any other coordinate. A composite's transform is applied in
    /// design units, before the scale, which is where the format defines it.
    /// </para>
    /// <para>
    /// The fill is non-zero winding, TrueType's own rule, and the spelling is fixed: no line back to
    /// a contour's start before its close — <see cref="IGlyphOutlineSink.Close"/> draws that edge,
    /// also when the record spells it as a last point repeating the first — and no move for a
    /// contour that draws nothing. Fixed because it reaches the pixels: Skia draws the same edges
    /// from either spelling but chooses between its analytic and its supersampling anti-aliaser by
    /// the path's point count against its bounds (<c>SkScan::AntiFillPath</c>,
    /// <c>countPoints() &lt; max(width, height) / 2 − 10</c>), so the extra point FreeType's
    /// decomposer emits per contour flips a small polygon from one to the other
    /// — measured 2026-11-12: Carlito-Regular's 'F' rasterises 98 bytes differently, by up to 16
    /// levels, in the two spellings, while its '=' rasterises the same. One spelling, always, is
    /// what makes a glyph's pixels a function of the glyph and the size alone.
    /// </para>
    /// </remarks>
    public bool Walk(ushort gid, double sizePt, IGlyphOutlineSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        if (!double.IsFinite(sizePt) || sizePt <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sizePt),
                sizePt,
                "An em size is a positive, finite number of points (FS-08 §3.1).");
        }

        if (gid >= GlyphCount)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"Glyph {gid} was asked of a face of {GlyphCount} glyphs. The IR carries glyph ids a shaper produced over the face its fontId names, so an id past the face is a wiring fault and the page is refused rather than drawn with the glyph missing (FS-00 §10). {_provenance}"));
        }

        if (_cff is not null)
        {
            return WalkCharstring(_cff, gid, sizePt, sink);
        }

        Contours contours = new();
        Decode(gid, contours, depth: 0);
        if (contours.Count == 0)
        {
            return false;
        }

        bool drew = false;
        int start = 0;
        foreach (int end in contours.Ends)
        {
            drew |= WalkContour(sink, contours, start, end, sizePt);
            start = end + 1;
        }

        return drew;
    }

    /// <summary>
    /// One glyph's outline as FS-08 §3.1's path language — <c>M</c>, <c>L</c>, <c>C</c>, <c>Z</c> —
    /// with the glyph origin at (0, 0), in points, y down.
    /// </summary>
    /// <param name="gid">The glyph id, as the IR carries it.</param>
    /// <param name="sizePt">The run's em size in points.</param>
    /// <returns>
    /// The segments, or <see langword="null"/> for a glyph that draws nothing. The path is
    /// non-zero-winding — TrueType's own rule — which the caller states as
    /// <see cref="IrFillRule.Nonzero"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizePt"/> is not positive and finite.</exception>
    /// <exception cref="InvalidOperationException">The glyph is not one this face defines, or its record is malformed.</exception>
    /// <remarks>
    /// The quadratic is raised to the cubic FS-08 §3.1 admits, which is an <b>identity</b> and not
    /// an approximation: <c>C1 = P0 + ⅔(P1 − P0)</c> and <c>C2 = P2 + ⅔(P1 − P2)</c> describe the
    /// very same curve, point for point, so FS-00 §3 R2 has nothing to report for it. The other
    /// direction is the one that would lose information, which is why the sink speaks TrueType's
    /// vocabulary and this method converts rather than the reverse — and why FS-07 §11's raster
    /// path, which wants the quadratics, takes the sink instead of this.
    /// </remarks>
    public IReadOnlyList<IrPathSeg>? Outline(ushort gid, double sizePt)
    {
        PathSegSink sink = new();
        return Walk(gid, sizePt, sink) ? sink.Segments : null;
    }

    /// <summary>
    /// One glyph of an <c>.otf</c> face: its charstring's contours, scaled as a <c>glyf</c> record's are.
    /// </summary>
    private bool WalkCharstring(CffFontProgram cff, ushort gid, double sizePt, IGlyphOutlineSink sink)
    {
        CubicContours contours = new();
        cff.Run(gid, contours);
        double[]? matrix = cff.MatrixOf(gid, UnitsPerEm);
        List<double> points = contours.Points;

        (double X, double Y) At(int index)
        {
            double x = points[index];
            double y = points[index + 1];
            return matrix is null
                ? (X(x, sizePt), Y(y, sizePt))
                : (((matrix[0] * x) + (matrix[2] * y) + matrix[4]) * sizePt,
                    (0.0 - ((matrix[1] * x) + (matrix[3] * y) + matrix[5])) * sizePt);
        }

        int point = 0;
        int segment = 0;
        foreach ((int segments, _) in contours.Ends)
        {
            (double startX, double startY) = At(point);
            sink.MoveTo(startX, startY);
            point += 2;
            for (; segment < segments; segment++)
            {
                (double x, double y) = At(point);
                if (contours.Curves[segment])
                {
                    (double x2, double y2) = At(point + 2);
                    (double endX, double endY) = At(point + 4);
                    sink.CubicTo(x, y, x2, y2, endX, endY);
                    point += 6;
                }
                else
                {
                    sink.LineTo(x, y);
                    point += 2;
                }
            }

            sink.Close();
        }

        return contours.Ends.Count > 0;
    }

    private static double ReadF2Dot14(ReadOnlySpan<byte> record, int offset) =>
        BinaryPrimitives.ReadInt16BigEndian(record[offset..]) * F2Dot14;

    /// <summary>The record of one glyph, as a window onto the <c>glyf</c> table.</summary>
    private ReadOnlySpan<byte> Record(ushort gid) =>
        _glyf.Span[(int)_offsets[gid]..(int)_offsets[gid + 1]];

    /// <summary>Decodes one glyph's points into the accumulator, recursing through composites.</summary>
    private void Decode(ushort gid, Contours into, int depth)
    {
        ReadOnlySpan<byte> record = Record(gid);
        if (record.Length < GlyphHeaderLength)
        {
            // An empty record is how a face spells a glyph with no outline — a space. One too short
            // for its own header is malformed, and it is drawn as nothing on purpose: FreeType
            // refuses the glyph and goes on with the face, so every viewer of the PDF that embeds
            // this record draws nothing for it too.
            return;
        }

        int contourCount = BinaryPrimitives.ReadInt16BigEndian(record);
        if (contourCount >= 0)
        {
            DecodeSimple(gid, record, contourCount, into);
        }
        else
        {
            DecodeComposite(gid, record, into, depth);
        }
    }

    private void DecodeSimple(ushort gid, ReadOnlySpan<byte> record, int contourCount, Contours into)
    {
        if (contourCount == 0)
        {
            return;
        }

        int cursor = GlyphHeaderLength;
        Require(gid, record, cursor, contourCount * sizeof(ushort), "endPtsOfContours");

        int pointCount = 0;
        int previousEnd = -1;
        Span<int> ends = contourCount <= 64 ? stackalloc int[64] : new int[contourCount];
        for (int contour = 0; contour < contourCount; contour++)
        {
            int end = BinaryPrimitives.ReadUInt16BigEndian(record[cursor..]);
            cursor += sizeof(ushort);
            if (end < previousEnd)
            {
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"Glyph {gid}'s contour {contour} ends at point {end}, before the {previousEnd} the contour before it ends at. {_provenance}"));
            }

            ends[contour] = end;
            previousEnd = end;
        }

        pointCount = previousEnd + 1;
        if (into.Count + pointCount > MaxPoints)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"Glyph {gid} accumulates more than {MaxPoints} points, the format's own limit. {_provenance}"));
        }

        Require(gid, record, cursor, sizeof(ushort), "instructionLength");
        int instructions = BinaryPrimitives.ReadUInt16BigEndian(record[cursor..]);
        cursor += sizeof(ushort);
        Require(gid, record, cursor, instructions, "instructions");
        cursor += instructions;

        // Flags, with the repeat byte expanded.
        byte[] flags = new byte[pointCount];
        for (int point = 0; point < pointCount;)
        {
            Require(gid, record, cursor, 1, "flags");
            byte flag = record[cursor++];
            int repeats = 0;
            if ((flag & Repeat) != 0)
            {
                Require(gid, record, cursor, 1, "flag repeat count");
                repeats = record[cursor++];
            }

            if (point + repeats >= pointCount)
            {
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"Glyph {gid}'s flags run past its {pointCount} points. {_provenance}"));
            }

            for (int copy = 0; copy <= repeats; copy++)
            {
                flags[point++] = flag;
            }
        }

        int first = into.Count;
        for (int point = 0; point < pointCount; point++)
        {
            into.Add((flags[point] & OnCurve) != 0);
        }

        // x coordinates, then y: each is a delta from the point before it, spelled as a byte
        // whose sign is a flag bit, as "same as the previous" when the short bit is clear and the
        // same-or-positive bit is set, or as a signed word otherwise.
        int x = 0;
        for (int point = 0; point < pointCount; point++)
        {
            x += ReadDelta(gid, record, ref cursor, flags[point], XShort, XSameOrPositive, "x");
            into.Xs[first + point] = x;
        }

        int y = 0;
        for (int point = 0; point < pointCount; point++)
        {
            y += ReadDelta(gid, record, ref cursor, flags[point], YShort, YSameOrPositive, "y");
            into.Ys[first + point] = y;
        }

        for (int contour = 0; contour < contourCount; contour++)
        {
            into.Ends.Add(first + ends[contour]);
        }
    }

    private int ReadDelta(
        ushort gid,
        ReadOnlySpan<byte> record,
        ref int cursor,
        byte flag,
        byte shortBit,
        byte sameOrPositiveBit,
        string axis)
    {
        if ((flag & shortBit) != 0)
        {
            Require(gid, record, cursor, 1, axis + " coordinate");
            int magnitude = record[cursor++];
            return (flag & sameOrPositiveBit) != 0 ? magnitude : -magnitude;
        }

        if ((flag & sameOrPositiveBit) != 0)
        {
            return 0;
        }

        Require(gid, record, cursor, sizeof(short), axis + " coordinate");
        short delta = BinaryPrimitives.ReadInt16BigEndian(record[cursor..]);
        cursor += sizeof(short);
        return delta;
    }

    private void DecodeComposite(ushort gid, ReadOnlySpan<byte> record, Contours into, int depth)
    {
        if (depth >= MaxCompositeDepth)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"Glyph {gid} is a composite nested more than {MaxCompositeDepth} deep, which is a cycle or a hostile record. {_provenance}"));
        }

        // The composite's own first point in the accumulator: the format numbers a glyph's points
        // from zero, so a point-matching component names the parent's point relative to here — and
        // a composite nested inside another has points before it that are not its own.
        int start = into.Count;
        int cursor = GlyphHeaderLength;
        while (true)
        {
            Require(gid, record, cursor, 2 * sizeof(ushort), "component header");
            int flags = BinaryPrimitives.ReadUInt16BigEndian(record[cursor..]);
            ushort component = BinaryPrimitives.ReadUInt16BigEndian(record[(cursor + 2)..]);
            cursor += 2 * sizeof(ushort);

            bool words = (flags & ArgsAreWords) != 0;
            bool xyValues = (flags & ArgsAreXyValues) != 0;
            int arg1, arg2;
            if (words)
            {
                Require(gid, record, cursor, 2 * sizeof(short), "placement arguments");
                arg1 = xyValues
                    ? BinaryPrimitives.ReadInt16BigEndian(record[cursor..])
                    : BinaryPrimitives.ReadUInt16BigEndian(record[cursor..]);
                arg2 = xyValues
                    ? BinaryPrimitives.ReadInt16BigEndian(record[(cursor + 2)..])
                    : BinaryPrimitives.ReadUInt16BigEndian(record[(cursor + 2)..]);
                cursor += 2 * sizeof(short);
            }
            else
            {
                Require(gid, record, cursor, 2, "placement arguments");
                arg1 = xyValues ? (sbyte)record[cursor] : record[cursor];
                arg2 = xyValues ? (sbyte)record[cursor + 1] : record[cursor + 1];
                cursor += 2;
            }

            // The transform, read in the order the record stores it: xscale, scale01, scale10,
            // yscale — so that x' = a·x + c·y and y' = b·x + d·y, which is how every TrueType
            // loader applies the 2×2.
            double a = 1.0, b = 0.0, c = 0.0, d = 1.0;
            bool haveTransform = false;
            if ((flags & HaveTwoByTwo) != 0)
            {
                Require(gid, record, cursor, 4 * sizeof(short), "transform");
                a = ReadF2Dot14(record, cursor);
                b = ReadF2Dot14(record, cursor + 2);
                c = ReadF2Dot14(record, cursor + 4);
                d = ReadF2Dot14(record, cursor + 6);
                cursor += 4 * sizeof(short);
                haveTransform = true;
            }
            else if ((flags & HaveXAndYScale) != 0)
            {
                Require(gid, record, cursor, 2 * sizeof(short), "transform");
                a = ReadF2Dot14(record, cursor);
                d = ReadF2Dot14(record, cursor + 2);
                cursor += 2 * sizeof(short);
                haveTransform = true;
            }
            else if ((flags & HaveScale) != 0)
            {
                Require(gid, record, cursor, sizeof(short), "transform");
                a = d = ReadF2Dot14(record, cursor);
                cursor += sizeof(short);
                haveTransform = true;
            }

            if (component >= GlyphCount)
            {
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"Glyph {gid} is composed of glyph {component}, which a face of {GlyphCount} glyphs does not define. {_provenance}"));
            }

            if (++into.Components > MaxComponents)
            {
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"Glyph {gid} is built from more than {MaxComponents} components. {_provenance}"));
            }

            int first = into.Count;
            Decode(component, into, depth + 1);
            if (into.Count == first)
            {
                // A component without a point has nothing to be placed and no point to be matched.
                // FreeType goes on to the next one before it looks at either.
                if ((flags & MoreComponents) == 0)
                {
                    return;
                }

                continue;
            }

            if (haveTransform)
            {
                into.Transform(first, a, b, c, d);
            }

            double dx, dy;
            if (xyValues)
            {
                dx = arg1;
                dy = arg2;
                if (haveTransform && (flags & ScaledComponentOffset) != 0)
                {
                    // The format says that the offset is scaled and not how. This is FreeType's
                    // answer — each axis by the length of its row of the transform, whatever
                    // UNSCALED_COMPONENT_OFFSET says beside it — because FreeType draws the PDF in
                    // Chrome, in MuPDF and in the viewers of Linux, and the raster has to agree with
                    // them. It parts from pushing the offset through the transform as soon as the
                    // component is mirrored or sheared.
                    dx *= Math.Sqrt((a * a) + (c * c));
                    dy *= Math.Sqrt((b * b) + (d * d));
                }
            }
            else
            {
                // Point matching: the composite's point arg1 — numbered from its own first point,
                // over the components placed so far, as FreeType's TT_Process_Composite_Component
                // numbers it (k += start_point) — is made to coincide with the component's point
                // arg2, after the component's transform.
                int parent = start + arg1;
                if (parent >= first)
                {
                    throw new InvalidOperationException(FormattableString.Invariant(
                        $"Glyph {gid} matches its point {arg1} to a component's, but only {first - start} of its points precede that component. {_provenance}"));
                }

                if (first + arg2 >= into.Count)
                {
                    throw new InvalidOperationException(FormattableString.Invariant(
                        $"Glyph {gid} matches a point to component glyph {component}'s point {arg2}, which has {into.Count - first} points. {_provenance}"));
                }

                dx = into.Xs[parent] - into.Xs[first + arg2];
                dy = into.Ys[parent] - into.Ys[first + arg2];
            }

            if (dx != 0.0 || dy != 0.0)
            {
                into.Translate(first, dx, dy);
            }

            if ((flags & MoreComponents) == 0)
            {
                return;
            }
        }
    }

    /// <summary>Refuses a record that ends inside a field it declares.</summary>
    private void Require(ushort gid, ReadOnlySpan<byte> record, int offset, int length, string field)
    {
        // One signed comparison chain rather than `offset + length > record.Length`, which
        // overflows for a length read out of the font and then reads a field it does not contain.
        if (length < 0 || length > record.Length - offset)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"Glyph {gid}'s record is {record.Length} bytes and ends inside its {field} at offset {offset}. {_provenance}"));
        }
    }

    /// <summary>
    /// Walks one contour into the sink: TrueType's on- and off-curve rule, with the start point
    /// chosen as every decomposer chooses it.
    /// </summary>
    /// <returns><see langword="true"/> when the contour was started; <see langword="false"/> when it draws nothing.</returns>
    private bool WalkContour(IGlyphOutlineSink sink, Contours contours, int start, int end, double sizePt)
    {
        int count = end - start + 1;
        if (count < 2)
        {
            // A contour of one point has no edge to draw; a decomposer emits a move and a close,
            // which reach the scan converter as nothing.
            return false;
        }

        bool firstOn = contours.OnCurve[start];
        bool lastOn = contours.OnCurve[end];

        double startX, startY;
        int from, to;
        if (firstOn)
        {
            startX = contours.Xs[start];
            startY = contours.Ys[start];
            from = start + 1;
            to = end;
        }
        else if (lastOn)
        {
            startX = contours.Xs[end];
            startY = contours.Ys[end];
            from = start;
            to = end - 1;
        }
        else
        {
            // Every point off-curve: the contour starts at the implied on-curve point between its
            // last and first points.
            startX = (contours.Xs[end] + contours.Xs[start]) * 0.5;
            startY = (contours.Ys[end] + contours.Ys[start]) * 0.5;
            from = start;
            to = end;
        }

        // A record may spell its closing edge as a point — an on-curve last point that repeats the
        // start; 48 to 71 glyphs of each Carlito face do, one contour each, and no Caladea glyph.
        // Close draws that edge, so the point is dropped and the spelling stays the one this type
        // promises: no line back to a contour's start before its close. Skia's own FreeType sink
        // drops the zero-length line FreeType's decomposer then adds after such a point, and
        // DirectWrite adds none, so both scalers hand Skia the same segment list.
        while (to >= from && contours.OnCurve[to] && contours.Xs[to] == startX && contours.Ys[to] == startY)
        {
            to--;
        }

        if (to < from)
        {
            // Every point is the start: nothing to draw, and no move for it.
            return false;
        }

        sink.MoveTo(X(startX, sizePt), Y(startY, sizePt));

        bool pending = false;
        double controlX = 0.0, controlY = 0.0;
        for (int point = from; point <= to; point++)
        {
            double x = contours.Xs[point];
            double y = contours.Ys[point];
            if (contours.OnCurve[point])
            {
                if (pending)
                {
                    sink.QuadTo(X(controlX, sizePt), Y(controlY, sizePt), X(x, sizePt), Y(y, sizePt));
                    pending = false;
                }
                else
                {
                    sink.LineTo(X(x, sizePt), Y(y, sizePt));
                }
            }
            else
            {
                if (pending)
                {
                    // Two off-curve points in a row imply an on-curve point midway between them.
                    double midX = (controlX + x) * 0.5;
                    double midY = (controlY + y) * 0.5;
                    sink.QuadTo(X(controlX, sizePt), Y(controlY, sizePt), X(midX, sizePt), Y(midY, sizePt));
                }

                controlX = x;
                controlY = y;
                pending = true;
            }
        }

        if (pending)
        {
            sink.QuadTo(X(controlX, sizePt), Y(controlY, sizePt), X(startX, sizePt), Y(startY, sizePt));
        }

        sink.Close();
        return true;
    }

    /// <summary>
    /// A design-unit x as points: <c>units × sizePt / unitsPerEm</c>. Adding zero turns the <c>-0</c> a
    /// mirrored component can leave into <c>+0</c>, so that two runs of one glyph never differ in it.
    /// </summary>
    private double X(double units, double sizePt) => (units * sizePt / UnitsPerEm) + 0.0;

    /// <summary>A design-unit y as points, y down (FS-00 §6). <c>0.0 - y</c> rather than <c>-y</c> so a zero stays +0.</summary>
    private double Y(double units, double sizePt) => (0.0 - units) * sizePt / UnitsPerEm;

    /// <summary>The points of one glyph in design units, as a composite accumulates them.</summary>
    private sealed class Contours
    {
        internal List<double> Xs { get; } = [];

        internal List<double> Ys { get; } = [];

        internal List<bool> OnCurve { get; } = [];

        /// <summary>The index of each contour's last point, ascending.</summary>
        internal List<int> Ends { get; } = [];

        /// <summary>How many components have been placed, on every level.</summary>
        internal int Components { get; set; }

        internal int Count => Xs.Count;

        internal void Add(bool onCurve)
        {
            Xs.Add(0.0);
            Ys.Add(0.0);
            OnCurve.Add(onCurve);
        }

        /// <summary>Applies a 2×2 to every point from <paramref name="first"/> on: x' = a·x + c·y, y' = b·x + d·y.</summary>
        internal void Transform(int first, double a, double b, double c, double d)
        {
            for (int point = first; point < Count; point++)
            {
                double x = Xs[point];
                double y = Ys[point];
                Xs[point] = (a * x) + (c * y);
                Ys[point] = (b * x) + (d * y);
            }
        }

        internal void Translate(int first, double dx, double dy)
        {
            for (int point = first; point < Count; point++)
            {
                Xs[point] += dx;
                Ys[point] += dy;
            }
        }
    }

    /// <summary>
    /// The sink behind <see cref="Outline"/>: TrueType's quadratics raised to FS-08 §3.1's cubics.
    /// </summary>
    private sealed class PathSegSink : IGlyphOutlineSink
    {
        private const double TwoThirds = 2.0 / 3.0;

        private readonly List<IrPathSeg> _segments = [];

        private double _x;
        private double _y;

        /// <summary>The segments walked so far.</summary>
        internal IReadOnlyList<IrPathSeg> Segments => _segments;

        /// <inheritdoc/>
        public void MoveTo(double x, double y)
        {
            _segments.Add(new IrPathSeg('M', [x, y]));
            _x = x;
            _y = y;
        }

        /// <inheritdoc/>
        public void LineTo(double x, double y)
        {
            _segments.Add(new IrPathSeg('L', [x, y]));
            _x = x;
            _y = y;
        }

        /// <inheritdoc/>
        public void QuadTo(double controlX, double controlY, double x, double y)
        {
            // The exact degree elevation: C1 = P0 + ⅔(P1 − P0), C2 = P2 + ⅔(P1 − P2). Written in
            // this form rather than as (P0 + 2·P1)/3 so that a control point coincident with an end
            // point contributes no rounding at all — the term is multiplied by zero.
            _segments.Add(new IrPathSeg(
                'C',
                [
                    _x + (TwoThirds * (controlX - _x)),
                    _y + (TwoThirds * (controlY - _y)),
                    x + (TwoThirds * (controlX - x)),
                    y + (TwoThirds * (controlY - y)),
                    x,
                    y,
                ]));
            _x = x;
            _y = y;
        }

        /// <inheritdoc/>
        public void CubicTo(double control1X, double control1Y, double control2X, double control2Y, double x, double y)
        {
            _segments.Add(new IrPathSeg('C', [control1X, control1Y, control2X, control2Y, x, y]));
            _x = x;
            _y = y;
        }

        /// <inheritdoc/>
        public void Close() => _segments.Add(new IrPathSeg('Z', []));
    }
}
