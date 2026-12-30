using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// Reads the <see cref="FontDescriptorFacts"/> FS-06 §11.6 hands to the PDF front.
/// </summary>
/// <remarks>
/// <para>
/// <b>The tables come from the subset, the letters from the source face.</b> <c>head</c>, <c>hhea</c>,
/// <c>OS/2</c> and <c>post</c> are in the subset, so the numbers in the PDF and the numbers inside the
/// program it embeds are one reading, for §11.6's reason. A stem has to be measured on a letter, and the
/// subset need not carry one.
/// </para>
/// <para>
/// <b>Nothing is estimated.</b> A TrueType face states no stem width anywhere, so it is measured the way
/// ISO 32000-1 table 122 words it, "horizontally, of the dominant vertical stems": across the middle of
/// an <c>l</c>, or of an <c>I</c> where there is no <c>l</c>. An <c>.otf</c> face states it
/// (<c>StdVW</c>), and then nothing is measured.
/// </para>
/// </remarks>
internal static class SfntDescriptor
{
    private const int HeadXMinOffset = 36;
    private const int HheaAscenderOffset = 4;
    private const int HheaDescenderOffset = 6;
    private const int Os2WindowsAscentOffset = 74;
    private const int Os2WindowsDescentOffset = 76;
    private const int Os2CapHeightOffset = 88;
    private const int Os2FirstVersionWithHeights = 2;
    private const int PostItalicAngleOffset = 4;

    /// <summary>The letters with one upright stem, in the order they are looked for.</summary>
    private static readonly int[] StemLetters = ['l', 'I'];

    /// <summary>Reads the facts of one face.</summary>
    /// <param name="subset">The subset font program, as it is embedded.</param>
    /// <param name="face">The complete source font file.</param>
    /// <returns>The facts, in the subset's design units.</returns>
    /// <exception cref="SfntFormatException">A table is too short for a field it has to hold.</exception>
    internal static FontDescriptorFacts Read(SfntFont subset, ReadOnlyMemory<byte> face)
    {
        ArgumentNullException.ThrowIfNull(subset);

        SfntTable head = subset.GetTable(SfntFont.HeadTag);
        SfntTable hhea = subset.GetTable(SfntFont.HheaTag);
        int ascent = hhea.ReadInt16(HheaAscenderOffset);
        int descent = hhea.ReadInt16(HheaDescenderOffset);
        int? capHeight = null;
        if (subset.TryGetTable(SfntFont.Os2Tag, out SfntTable os2))
        {
            if (ascent <= 0 || descent >= 0)
            {
                // FS-06 §5 rule 2, as FontMeasurement applies it to the line height.
                ascent = os2.ReadUInt16(Os2WindowsAscentOffset);
                descent = -os2.ReadUInt16(Os2WindowsDescentOffset);
            }

            if (os2.ReadUInt16(0) >= Os2FirstVersionWithHeights && os2.ReadInt16(Os2CapHeightOffset) is > 0 and var stated)
            {
                capHeight = stated;
            }
        }

        // 16.16 fixed point, which binary64 holds exactly.
        double italicAngle = subset.TryGetTable(SfntFont.PostTag, out SfntTable post)
            ? (int)post.ReadUInt32(PostItalicAngleOffset) / 65536.0
            : 0.0;

        SfntGlyphOutlines? outlines = GlyphOutlineSource.Read(face);
        var characters = SfntCharacterMap.Read(SfntFont.Read(face));
        capHeight ??= Letter(outlines, characters, 'H') is { } capital
            ? (int)Math.Round(-capital.Top, MidpointRounding.ToEven)
            : null;

        return new FontDescriptorFacts(
            subset.TryGetTable(SfntSubsetWriter.CffTag, out _),
            head.ReadInt16(HeadXMinOffset),
            head.ReadInt16(HeadXMinOffset + 2),
            head.ReadInt16(HeadXMinOffset + 4),
            head.ReadInt16(HeadXMinOffset + 6),
            italicAngle,
            ascent,
            descent,
            capHeight,
            (int)Math.Round(outlines?.StandardVerticalStem ?? MeasuredStem(outlines, characters), MidpointRounding.ToEven));
    }

    /// <summary>
    /// How wide the ink is halfway up the first letter with an upright stem; 0 when the face has none.
    /// </summary>
    private static double MeasuredStem(SfntGlyphOutlines? outlines, SfntCharacterMap characters)
    {
        foreach (int letter in StemLetters)
        {
            if (Letter(outlines, characters, letter) is { } shape && shape.WidthHalfwayUp() is > 0.0 and var width)
            {
                return width;
            }
        }

        return 0.0;
    }

    /// <summary>One letter's edges in design units, or <see langword="null"/> when the face has no ink for it.</summary>
    private static Edges? Letter(SfntGlyphOutlines? outlines, SfntCharacterMap characters, int letter)
    {
        ushort gid = characters.GlyphId(letter);
        if (outlines is null || gid == 0 || gid >= outlines.GlyphCount)
        {
            return null;
        }

        try
        {
            var edges = new Edges();

            // At a size of one em per unitsPerEm points a point is a design unit.
            return outlines.Walk(gid, outlines.UnitsPerEm, edges) ? edges : null;
        }
        catch (InvalidOperationException malformed)
        {
            throw new SfntFormatException(malformed.Message);
        }
    }

    /// <summary>An outline as straight edges: enough to say how high it is and how wide at one height.</summary>
    private sealed class Edges : IGlyphOutlineSink
    {
        /// <summary>Pieces a curve is cut into. A stem's sides are straight, so this decides nothing there.</summary>
        private const int Pieces = 16;

        private readonly List<(double X1, double Y1, double X2, double Y2)> _edges = [];
        private double _startX;
        private double _startY;
        private double _x;
        private double _y;

        /// <summary>The highest point, y down.</summary>
        internal double Top { get; private set; } = double.PositiveInfinity;

        private double Bottom { get; set; } = double.NegativeInfinity;

        /// <summary>The width of the first piece of ink on the line halfway between top and bottom.</summary>
        internal double WidthHalfwayUp()
        {
            double middle = (Top + Bottom) / 2.0;
            var crossings = new List<(double X, int Winding)>();
            foreach ((double x1, double y1, double x2, double y2) in _edges)
            {
                // Half open, so that a corner exactly on the line belongs to one of its two edges.
                if (y1 <= middle == y2 <= middle)
                {
                    continue;
                }

                crossings.Add((x1 + ((middle - y1) / (y2 - y1) * (x2 - x1)), y1 < y2 ? 1 : -1));
            }

            crossings.Sort(static (left, right) => left.X.CompareTo(right.X));
            int winding = 0;
            for (int index = 0; index < crossings.Count; index++)
            {
                winding += crossings[index].Winding;
                if (winding == 0)
                {
                    return crossings[index].X - crossings[0].X;
                }
            }

            return 0.0;
        }

        /// <inheritdoc/>
        public void MoveTo(double x, double y)
        {
            _startX = _x = x;
            _startY = _y = y;
            Top = Math.Min(Top, y);
            Bottom = Math.Max(Bottom, y);
        }

        /// <inheritdoc/>
        public void LineTo(double x, double y)
        {
            _edges.Add((_x, _y, x, y));
            _x = x;
            _y = y;
            Top = Math.Min(Top, y);
            Bottom = Math.Max(Bottom, y);
        }

        /// <inheritdoc/>
        public void QuadTo(double controlX, double controlY, double x, double y)
        {
            const double twoThirds = 2.0 / 3.0;
            CubicTo(
                _x + (twoThirds * (controlX - _x)),
                _y + (twoThirds * (controlY - _y)),
                x + (twoThirds * (controlX - x)),
                y + (twoThirds * (controlY - y)),
                x,
                y);
        }

        /// <inheritdoc/>
        public void CubicTo(double control1X, double control1Y, double control2X, double control2Y, double x, double y)
        {
            double fromX = _x;
            double fromY = _y;
            for (int piece = 1; piece < Pieces; piece++)
            {
                double t = piece / (double)Pieces;
                double u = 1.0 - t;
                LineTo(
                    (u * u * u * fromX) + (3.0 * u * u * t * control1X) + (3.0 * u * t * t * control2X) + (t * t * t * x),
                    (u * u * u * fromY) + (3.0 * u * u * t * control1Y) + (3.0 * u * t * t * control2Y) + (t * t * t * y));
            }

            LineTo(x, y);
        }

        /// <inheritdoc/>
        public void Close() => LineTo(_startX, _startY);
    }
}
