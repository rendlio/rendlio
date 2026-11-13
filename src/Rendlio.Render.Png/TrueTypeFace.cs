using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using SkiaSharp;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §11's outline source: one TrueType-flavoured face, read from the bytes the seam hands
/// over, and each glyph's outline as the <see cref="SKPath"/> its own <c>glyf</c> record spells —
/// design units scaled to the run's size, with no platform scaler between the font file and Skia's
/// scan converter.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the outline is read here and not asked of the scaler.</b> A text blob hands each glyph to
/// the platform's scaler — DirectWrite on Windows, FreeType on Linux — and the two compute
/// anti-aliasing coverage differently, so the same run hashed to different pixels on win-x64 and
/// linux-x64 while a text-free page hashed the same (RE-679; FS-07 OPEN-14). Taking the glyph's
/// <em>outline</em> from the scaler through <c>SKFont.GetGlyphPath</c> and drawing it through
/// <see cref="SKCanvas.DrawPath(SKPath, SKPaint)"/> closed that for the seven glyphs of
/// <c>PNG/text-placement</c>, once every coordinate was snapped back to the half-design-unit grid
/// the two scalers round away from. Walking every glyph of every vendored face showed where that
/// stops. DirectWrite spells every quadratic as a cubic and Skia folds it back through a
/// single-precision check that fails for larger coordinates: 150 of Carlito-Regular's 2754 outlines
/// arrive with a cubic FreeType returns as a quadratic — a different curve on the two platforms, and
/// one no snap of the coordinates repairs. And FreeType works in 26.6 fixed point at Skia's 64 px
/// canonical path size, which is exact for a 2048-unit em and not for Caladea's 1000: a coordinate
/// lands up to one 26.6 unit — 1/4096 em, 0.244 design units — from its design value, half a unit
/// once an implied midpoint's truncation is added, so a snap to the half-unit grid picks the wrong
/// neighbour. Measured 2026-11-08 through the snapped scaler route: 12 of Caladea-Regular's 460
/// glyphs, 24 of Caladea-Bold's, 32 of Caladea-Italic's and 59 of Caladea-BoldItalic's rasterised
/// differently on win-x64 and linux-x64. The information is gone before the outline leaves the
/// scaler, so the outline has to come from somewhere that is not one. It comes from the record the
/// face itself carries.
/// </para>
/// <para>
/// <b>What this buys, by construction rather than by measurement.</b> A <c>glyf</c> record is
/// integers: contour end points, flags, and coordinate deltas. Decoding it is integer arithmetic,
/// the scale to points is IEEE binary64 arithmetic over the same operands on every host, and the
/// narrowing to Skia's single precision happens once, here, on the same value — so the numbers that
/// reach Skia's scan converter are the same numbers on every platform, and the converter itself is
/// the same code everywhere (the RE-679 control: a text-free page hashing the same on both). Nothing
/// is snapped and nothing is tolerated. It is also the outline FS-06 §11.2 embeds in the PDF —
/// the same <c>glyf</c> bytes, with the hinting program dropped — so "raster geometry identical to
/// the PDF outlines" is literally the same record read twice, which is what
/// <c>PNG/pdf-raster-agreement</c> measures.
/// </para>
/// <para>
/// <b>What it reads, and what it deliberately does not.</b> Four tables: <c>head</c> for
/// <c>unitsPerEm</c> and <c>indexToLocFormat</c>, <c>maxp</c> for <c>numGlyphs</c>, <c>loca</c>
/// and <c>glyf</c>. Simple glyphs decode by the format's own rules — repeat flags, short and
/// same-as-previous vectors, on- and off-curve points with the implied on-curve midpoint between
/// two consecutive off-curve ones, and a contour whose first point is off-curve starting at its
/// last on-curve point or, when there is none, at the midpoint of its last and first points, the
/// rule every TrueType decomposer applies. Composite glyphs place each component by its offset or
/// by matching one of its points to one of the parent's, under its F2Dot14 transform, with the
/// offset itself transformed only when <c>SCALED_COMPONENT_OFFSET</c> asks for it. The hinting
/// program is skipped — the unhinted outline is the one both fronts are specified to draw (FS-06
/// §11.2, and the Scope table there puts hinting <b>Out</b>) — and <c>ROUND_XY_TO_GRID</c>, a
/// hinting-time instruction, is not applied. No table beyond the four is touched: this project must
/// not reference <c>Rendlio.Text</c> (FS-07 §11, FS-00 §3 R1), so this is a second sfnt reader by
/// design and a narrow one, four tables and nothing about spreadsheets. FS-15 OPEN-10 names the same
/// route as its third option for the watermark's outline; unifying the two readers is a change to
/// where the sfnt reader sits in FS-00 §4's stages, and is not made here.
/// </para>
/// <para>
/// <b>Where it stops.</b> A face without <c>glyf</c> and <c>loca</c> — an <c>OTTO</c> face whose
/// outlines are Type 2 charstrings — is not this reader's: <see cref="TryRead"/> answers
/// <see langword="false"/> and the row falls back to the scaler's outline as it reports it, which is
/// identical within a platform and not across them. No vendored face is CFF-flavoured and FS-06 §1
/// admits one only through <c>--fonts-dir</c> or the opt-in system scan, so the case is stated in
/// FS-07 OPEN-14 rather than measured, with the charstring reader as its named remedy.
/// </para>
/// <para>
/// <b>Malformed input is refused, not repaired.</b> A record that ends inside a field it declares,
/// a <c>loca</c> that runs backwards or past <c>glyf</c>, a composite that recurses past
/// <see cref="MaxCompositeDepth"/> or grows past the format's own point limit — each raises
/// <see cref="InvalidOperationException"/> naming the glyph and the field. The bytes come from
/// FS-07 §11's face lookup, which FS-06 §11 fills with a complete sfnt, so any of these is a corrupt
/// source face or a wiring fault, and a page drawn with the glyph silently missing would be the
/// deviation FS-00 §10 forbids.
/// </para>
/// </remarks>
internal sealed class TrueTypeFace
{
    /// <summary>
    /// How deep a composite may nest components before it is refused as a cycle or a hostile
    /// record. The format bounds it through <c>maxp.maxComponentDepth</c>, which real faces put at
    /// one to four; this is a ceiling for the walk, not a rule the FS states.
    /// </summary>
    internal const int MaxCompositeDepth = 16;

    /// <summary>
    /// The most points one glyph may accumulate: the format's own limit, since a composite's point
    /// indices and <c>maxp.maxCompositePoints</c> are both <c>uint16</c>.
    /// </summary>
    internal const int MaxPoints = ushort.MaxValue;

    private const uint VersionTrueType = 0x00010000;
    private const uint VersionAppleTrueType = 0x74727565; // 'true'
    private const uint VersionOpenTypeCff = 0x4F54544F;   // 'OTTO'

    private const int OffsetTableLength = 12;
    private const int DirectoryRecordLength = 16;

    private const uint HeadTag = ((uint)'h' << 24) | ((uint)'e' << 16) | ((uint)'a' << 8) | 'd';
    private const uint MaxpTag = ((uint)'m' << 24) | ((uint)'a' << 16) | ((uint)'x' << 8) | 'p';
    private const uint LocaTag = ((uint)'l' << 24) | ((uint)'o' << 16) | ((uint)'c' << 8) | 'a';
    private const uint GlyfTag = ((uint)'g' << 24) | ((uint)'l' << 16) | ((uint)'y' << 8) | 'f';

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
    private const int UnscaledComponentOffset = 0x1000;

    /// <summary>One F2Dot14 unit: the transform fields are 2.14 fixed point.</summary>
    private const double F2Dot14 = 1.0 / 16384.0;

    private readonly ReadOnlyMemory<byte> _glyf;
    private readonly uint[] _offsets;

    private TrueTypeFace(int unitsPerEm, ReadOnlyMemory<byte> glyf, uint[] offsets)
    {
        UnitsPerEm = unitsPerEm;
        _glyf = glyf;
        _offsets = offsets;
    }

    /// <summary><c>head.unitsPerEm</c> — the em square in design units, never zero.</summary>
    internal int UnitsPerEm { get; }

    /// <summary>How many glyphs <c>loca</c> indexes — <c>maxp.numGlyphs</c>.</summary>
    internal int GlyphCount => _offsets.Length - 1;

    /// <summary>
    /// Reads one face's outline tables, when the bytes are a TrueType-flavoured sfnt.
    /// </summary>
    /// <param name="face">The complete font file, as <see cref="IFontFaceSource.FaceBytes"/> hands it over.</param>
    /// <param name="read">The face, or <see langword="null"/> when the bytes are not this reader's.</param>
    /// <returns>
    /// <see langword="true"/> when the bytes are an sfnt whose directory declares both <c>glyf</c>
    /// and <c>loca</c> inside the file. <see langword="false"/> for anything else — bytes that are
    /// not an sfnt, a <c>ttcf</c> collection, an <c>OTTO</c> face, a face with neither table, or a
    /// directory that does not fit the file — which the caller hands to SkiaSharp instead, so that
    /// bytes SkiaSharp cannot read either are refused with the message that names that.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The bytes declare <c>glyf</c> and <c>loca</c> but carry exactly one of them, no <c>head</c> or
    /// <c>maxp</c> long enough to read, an <c>indexToLocFormat</c> that is neither 0 nor 1, a
    /// <c>loca</c> too short for <c>numGlyphs</c>, or offsets that decrease or run past <c>glyf</c>.
    /// </exception>
    internal static bool TryRead(ReadOnlyMemory<byte> face, [NotNullWhen(true)] out TrueTypeFace? read)
    {
        read = null;
        ReadOnlySpan<byte> file = face.Span;
        if (file.Length < OffsetTableLength)
        {
            return false;
        }

        uint version = BinaryPrimitives.ReadUInt32BigEndian(file);
        if (version is not (VersionTrueType or VersionAppleTrueType or VersionOpenTypeCff))
        {
            // A 'ttcf' collection lands here too: FS-06 OPEN-7 has the resolver refuse one before it
            // reaches any seam, so defaulting to face 0 here would be a rule invented in a
            // rasteriser. 'OTTO' passes: it is an sfnt, and whether it carries glyf is the
            // directory's answer, not the version's.
            return false;
        }

        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(file[4..]);
        long directoryEnd = OffsetTableLength + ((long)tableCount * DirectoryRecordLength);
        if (directoryEnd > file.Length)
        {
            return false;
        }

        ReadOnlyMemory<byte> head = default, maxp = default, loca = default, glyf = default;
        bool hasHead = false, hasMaxp = false, hasLoca = false, hasGlyf = false;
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
                default:
                    break;
            }
        }

        if (!hasGlyf && !hasLoca)
        {
            return false;
        }

        if (hasGlyf != hasLoca)
        {
            throw new InvalidOperationException(
                "The face carries '" + (hasGlyf ? "glyf" : "loca") + "' without '"
                + (hasGlyf ? "loca" : "glyf") + "'; neither table means anything without the other, "
                + "so the face is malformed rather than CFF-flavoured. " + Provenance);
        }

        if (!hasHead || head.Length < HeadMinimumLength)
        {
            throw new InvalidOperationException(
                "The face carries glyf and loca but no 'head' table long enough to read unitsPerEm "
                + "and indexToLocFormat from. " + Provenance);
        }

        if (!hasMaxp || maxp.Length < MaxpMinimumLength)
        {
            throw new InvalidOperationException(
                "The face carries glyf and loca but no 'maxp' table long enough to read numGlyphs "
                + "from. " + Provenance);
        }

        int unitsPerEm = BinaryPrimitives.ReadUInt16BigEndian(head.Span[HeadUnitsPerEmOffset..]);
        if (unitsPerEm == 0)
        {
            throw new InvalidOperationException("The face declares head.unitsPerEm = 0. " + Provenance);
        }

        short indexToLocFormat = BinaryPrimitives.ReadInt16BigEndian(head.Span[HeadIndexToLocFormatOffset..]);
        if (indexToLocFormat is not (0 or 1))
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"The face declares head.indexToLocFormat = {indexToLocFormat}, which is neither the short (0) nor the long (1) loca format. {Provenance}"));
        }

        int glyphCount = BinaryPrimitives.ReadUInt16BigEndian(maxp.Span[MaxpNumGlyphsOffset..]);
        int entries = glyphCount + 1;
        int entrySize = indexToLocFormat == 0 ? sizeof(ushort) : sizeof(uint);
        if (loca.Length < entries * entrySize)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"The face's loca is {loca.Length} bytes; {glyphCount} glyphs in the {(indexToLocFormat == 0 ? "short" : "long")} format need {entries * entrySize}. {Provenance}"));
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
                    $"The face's loca offset for glyph {entry} is {offsets[entry]}, below the {offsets[entry - 1]} of the glyph before it. {Provenance}"));
            }
        }

        if (offsets[entries - 1] > (uint)glyf.Length)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"The face's loca ends at {offsets[entries - 1]}, past its {glyf.Length}-byte glyf table. {Provenance}"));
        }

        read = new TrueTypeFace(unitsPerEm, glyf, offsets);
        return true;
    }

    /// <summary>
    /// One glyph's outline at a size, with the glyph origin at (0, 0), in FS-00 §6's coordinates:
    /// points, y down.
    /// </summary>
    /// <param name="gid">The glyph id, as the IR carries it.</param>
    /// <param name="sizePt">The run's em size in points.</param>
    /// <returns>
    /// The outline, which the caller owns and disposes, or <see langword="null"/> for a glyph that
    /// draws nothing — no contours, a space most commonly, or contours of single points.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizePt"/> is not positive and finite.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="gid"/> is not one this face defines, or its record — or a component's — is
    /// malformed: it ends inside a field it declares, its contour end points do not ascend, a
    /// composite nests past <see cref="MaxCompositeDepth"/>, grows past <see cref="MaxPoints"/>, or
    /// matches a point neither glyph has.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The scale is <c>units × sizePt / unitsPerEm</c> in binary64, narrowed to Skia's single
    /// precision once per coordinate; the y axis is flipped, because a <c>glyf</c> record's y grows
    /// upward and the IR's and Skia's grow downward (FS-00 §6). An implied on-curve point is the
    /// exact midpoint of its two off-curve neighbours in design units, so it is a half-integer and
    /// scales like any other coordinate. A composite's transform is applied in design units, before
    /// the scale, which is where the format defines it.
    /// </para>
    /// <para>
    /// The fill is non-zero winding, TrueType's own rule, and the spelling is fixed: no line back to
    /// a contour's start before its close — <see cref="SKPath.Close"/> draws that edge, also when
    /// the record spells it as a last point repeating the first — and no move for a contour that
    /// draws nothing. Fixed because it reaches the pixels: Skia draws the
    /// same edges from either spelling but chooses between its analytic and its supersampling
    /// anti-aliaser by the path's point count against its bounds (<c>SkScan::AntiFillPath</c>,
    /// <c>countPoints() &lt; max(width, height) / 2 − 10</c>), so the extra point FreeType's
    /// decomposer emits per contour (FS-15 OPEN-10 (a)) flips a small polygon from one to the other
    /// — measured 2026-11-12: Carlito-Regular's 'F' rasterises 98 bytes differently, by up to 16
    /// levels, in the two spellings, while its '=' rasterises the same. One spelling, always, is
    /// what makes a glyph's pixels a function of the glyph and the size alone.
    /// </para>
    /// </remarks>
    internal SKPath? Outline(ushort gid, double sizePt)
    {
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
                $"Glyph {gid} was asked of a face whose loca covers {GlyphCount} glyphs. The IR carries glyph ids a shaper produced over the face its fontId names, so an id past the face is a wiring fault and the page is refused rather than drawn with the glyph missing (FS-00 §10). {Provenance}"));
        }

        Contours contours = new();
        Decode(gid, contours, depth: 0);
        if (contours.Count == 0)
        {
            return null;
        }

        SKPath path = new() { FillType = SKPathFillType.Winding };
        try
        {
            int start = 0;
            foreach (int end in contours.Ends)
            {
                AppendContour(path, contours, start, end, sizePt);
                start = end + 1;
            }

            if (path.IsEmpty)
            {
                // Points without an edge — Carlito's gid 2781 is one on-curve point, the anchor its
                // composites place other components against — draw nothing, and the scaler answers
                // the same for them. The point still counted above, so a composite's point
                // matching numbers it as the format does.
                path.Dispose();
                return null;
            }
        }
        catch
        {
            path.Dispose();
            throw;
        }

        return path;
    }

    private static string Provenance =>
        "The bytes come from FS-07 §11's face lookup, which FS-06 §11 fills with a complete sfnt, so "
        + "this is a corrupt source face or a wiring fault; the page is refused rather than drawn "
        + "with a glyph missing (FS-00 §10).";

    /// <summary>The record of one glyph, as a window onto the <c>glyf</c> table.</summary>
    private ReadOnlySpan<byte> Record(ushort gid) =>
        _glyf.Span[(int)_offsets[gid]..(int)_offsets[gid + 1]];

    /// <summary>Decodes one glyph's points into the accumulator, recursing through composites.</summary>
    private void Decode(ushort gid, Contours into, int depth)
    {
        ReadOnlySpan<byte> record = Record(gid);
        if (record.Length < GlyphHeaderLength)
        {
            // An empty record is how a face spells a glyph with no outline — a space — and a
            // record shorter than a header describes nothing either; both draw nothing.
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

    private static void DecodeSimple(ushort gid, ReadOnlySpan<byte> record, int contourCount, Contours into)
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
                    $"Glyph {gid}'s contour {contour} ends at point {end}, before the {previousEnd} the contour before it ends at. {Provenance}"));
            }

            ends[contour] = end;
            previousEnd = end;
        }

        pointCount = previousEnd + 1;
        if (into.Count + pointCount > MaxPoints)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"Glyph {gid} accumulates more than {MaxPoints} points, the format's own limit. {Provenance}"));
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
                    $"Glyph {gid}'s flags run past its {pointCount} points. {Provenance}"));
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

    private static int ReadDelta(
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
                $"Glyph {gid} is a composite nested more than {MaxCompositeDepth} deep, which is a cycle or a hostile record. {Provenance}"));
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
                    $"Glyph {gid} is composed of glyph {component}, which a face of {GlyphCount} glyphs does not define. {Provenance}"));
            }

            int first = into.Count;
            Decode(component, into, depth + 1);

            if (haveTransform)
            {
                into.Transform(first, a, b, c, d);
            }

            double dx, dy;
            if (xyValues)
            {
                dx = arg1;
                dy = arg2;
                if (haveTransform
                    && (flags & ScaledComponentOffset) != 0
                    && (flags & UnscaledComponentOffset) == 0)
                {
                    // The flag's own definition: the offset is designed to be scaled by the
                    // component's transform. Absent, or contradicted by UNSCALED_COMPONENT_OFFSET,
                    // the offset is applied as written, the format's default.
                    double sx = (a * dx) + (c * dy);
                    double sy = (b * dx) + (d * dy);
                    dx = sx;
                    dy = sy;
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
                        $"Glyph {gid} matches its point {arg1} to a component's, but only {first - start} of its points precede that component. {Provenance}"));
                }

                if (first + arg2 >= into.Count)
                {
                    throw new InvalidOperationException(FormattableString.Invariant(
                        $"Glyph {gid} matches a point to component glyph {component}'s point {arg2}, which has {into.Count - first} points. {Provenance}"));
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

    private static double ReadF2Dot14(ReadOnlySpan<byte> record, int offset) =>
        BinaryPrimitives.ReadInt16BigEndian(record[offset..]) * F2Dot14;

    /// <summary>Refuses a record that ends inside a field it declares.</summary>
    private static void Require(ushort gid, ReadOnlySpan<byte> record, int offset, int length, string field)
    {
        // One signed comparison chain rather than `offset + length > record.Length`, which
        // overflows for a length read out of the font and then reads a field it does not contain.
        if (length < 0 || length > record.Length - offset)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"Glyph {gid}'s record is {record.Length} bytes and ends inside its {field} at offset {offset}. {Provenance}"));
        }
    }

    /// <summary>
    /// Appends one contour to the path: TrueType's on- and off-curve rule, with the start point
    /// chosen as every decomposer chooses it.
    /// </summary>
    private void AppendContour(SKPath path, Contours contours, int start, int end, double sizePt)
    {
        int count = end - start + 1;
        if (count < 2)
        {
            // A contour of one point has no edge to draw; a decomposer emits a move and a close,
            // which reach the scan converter as nothing.
            return;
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
            return;
        }

        path.MoveTo(X(startX, sizePt), Y(startY, sizePt));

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
                    path.QuadTo(X(controlX, sizePt), Y(controlY, sizePt), X(x, sizePt), Y(y, sizePt));
                    pending = false;
                }
                else
                {
                    path.LineTo(X(x, sizePt), Y(y, sizePt));
                }
            }
            else
            {
                if (pending)
                {
                    // Two off-curve points in a row imply an on-curve point midway between them.
                    double midX = (controlX + x) * 0.5;
                    double midY = (controlY + y) * 0.5;
                    path.QuadTo(X(controlX, sizePt), Y(controlY, sizePt), X(midX, sizePt), Y(midY, sizePt));
                }

                controlX = x;
                controlY = y;
                pending = true;
            }
        }

        if (pending)
        {
            path.QuadTo(X(controlX, sizePt), Y(controlY, sizePt), X(startX, sizePt), Y(startY, sizePt));
        }

        path.Close();
    }

    /// <summary>A design-unit x as points: <c>units × sizePt / unitsPerEm</c>, narrowed once.</summary>
    private float X(double units, double sizePt) => (float)(units * sizePt / UnitsPerEm);

    /// <summary>A design-unit y as points, y down (FS-00 §6). <c>0.0 - y</c> rather than <c>-y</c> so a zero stays +0.</summary>
    private float Y(double units, double sizePt) => (float)((0.0 - units) * sizePt / UnitsPerEm);

    /// <summary>The points of one glyph in design units, as a composite accumulates them.</summary>
    private sealed class Contours
    {
        internal List<double> Xs { get; } = [];

        internal List<double> Ys { get; } = [];

        internal List<bool> OnCurve { get; } = [];

        /// <summary>The index of each contour's last point, ascending.</summary>
        internal List<int> Ends { get; } = [];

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
}
