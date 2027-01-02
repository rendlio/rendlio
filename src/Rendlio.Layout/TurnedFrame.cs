using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §8.6: where the lines of a text stand that is turned by 1 to 90 degrees, and how long they may be.
/// </summary>
/// <remarks>
/// <para>
/// All the numbers are Excel's own, read off its PDF exports in pixels of its printer, a 600th of an inch, for five fonts
/// at five sizes, three scales and eighteen angles. Within a cell x runs to the right from its left edge and y upwards from
/// its foot, as Excel counts; <see cref="Place"/> hands the places out in points from the top left corner.
/// </para>
/// <para>
/// <b>Lines of a slanted block stand at the same height</b>, side by side, and not behind each other across the text as the
/// lines of a turned page would. So a second line moves nothing up or down.
/// </para>
/// <para>
/// <b>The room of an accounting underline</b> sets the lines further apart, and the block further from the right edge of
/// its column, upwards as well as downwards; from the left one it stands as far as without it (measured at 45, 90, -45 and
/// -90 degrees under every alignment).
/// </para>
/// <para>
/// <b>A leaning cell</b> is one whose borders lean with its text (<see cref="LeaningCells"/>). Its text keeps its distance
/// from the leaning line and not from the edge of the column.
/// </para>
/// </remarks>
internal sealed class TurnedFrame
{
    /// <summary>What Excel counts above the baseline of a slanted line, in parts of the em.</summary>
    private const double AboveEm = 1.05;

    /// <summary>What a divided slanted line leaves free in the height of its row, in pixels of the printer.</summary>
    private const double DividedFreePx = 1.0;

    /// <summary>The lines of a slanted text that Excel prints, in 1,200 letters of which each had a line to itself.</summary>
    private const int SlantedLines = 255;

    /// <summary>
    /// By how many pixels a merged range counts as lower than it is, on a page at 60 % too: 7.5 fits 71 of 77 divided texts within a
    /// pixel, and every row in which Excel sets a number on one line (measured).
    /// </summary>
    private const double MergedPx = 7.5;

    private readonly double _pixelPt;
    private readonly bool _upwards;
    private readonly bool _quarter;
    private readonly double _sin;
    private readonly double _cos;
    private readonly double _width;
    private readonly double _heightPt;
    private readonly double _height;
    private readonly double _side;
    private readonly double _reduced;
    private readonly double _ascent;
    private readonly double _descent;
    private readonly double _leading;
    private readonly double _line;
    private readonly double _above;
    private readonly double _below;
    private readonly bool _leans;
    private readonly double _room;

    /// <summary>Takes the cell and the font its lines are counted in.</summary>
    /// <param name="font">The font, by Excel's own measures.</param>
    /// <param name="sizePt">Its size, not scaled.</param>
    /// <param name="scale">The scale the page is printed at.</param>
    /// <param name="angle">The angle in degrees, -90 to 90 and not 0; upwards where it is positive.</param>
    /// <param name="widthPt">The width of the cell, not scaled.</param>
    /// <param name="heightPt">Its height, not scaled.</param>
    /// <param name="leans">Whether the borders of the cell lean with its text.</param>
    /// <param name="italic">Whether the text of the cell is italic.</param>
    /// <param name="merged">Whether the cell is a merged range.</param>
    /// <param name="roomPt">The room an accounting underline has below each line.</param>
    internal TurnedFrame(
        ExcelFont font, double sizePt, double scale, int angle, double widthPt, double heightPt, bool leans, bool italic, bool merged, double roomPt = 0.0)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentOutOfRangeException.ThrowIfZero(angle);

        double printedPt = sizePt * scale;
        double em = ExcelFont.EmPx(printedPt, PrintedGrid.PrinterDpi);
        Angle = angle;
        _pixelPt = PrintedGrid.PrinterPixelPt / scale;
        _upwards = angle > 0;
        _quarter = Math.Abs(angle) == DegreeTrig.QuarterTurnDegrees;
        _sin = Math.Abs(DegreeTrig.Sin(angle));
        _cos = DegreeTrig.Cos(angle);
        CellWidthPt = widthPt;
        _width = widthPt / _pixelPt;
        _heightPt = heightPt;
        _height = heightPt / _pixelPt;
        _side = CellMargins.SidePx(font, printedPt);
        _reduced = Math.Max(0.0, 1.0 - scale);
        _ascent = font.Ascent * em;
        _descent = font.Descent * em;
        _leading = font.Leading * em;
        _above = AboveEm * em;
        _below = _ascent + _descent - _above;
        _leans = leans && !_quarter;
        _room = roomPt / _pixelPt;
        _line = scale * font.PrintedLinePx(sizePt);
        PitchPx = _quarter ? _line + _room - (_upwards ? 0.0 : 6.0 * _reduced) : (_line + _room) / _sin;

        double free = _height - DividedFreePx - (merged ? MergedPx : 0.0) - (font.PrintedLinePx(printedPt) * _cos);
        double dividedPx = (free / _sin) - (2.0 * (_side - 2.0)) - (italic ? NumberRoom.ItalicOverhangPx(em) : 0);
        DividedPt = Math.Max(0.0, dividedPx) * _pixelPt;
    }

    /// <summary>The angle in degrees.</summary>
    internal int Angle { get; }

    /// <summary>The width of the cell, in points.</summary>
    internal double CellWidthPt { get; }

    /// <summary>How far two neighbouring lines are apart along the row, in pixels of the printer.</summary>
    internal double PitchPx { get; }

    /// <summary>How long a line may be that is divided, in points: what the height of the row leaves it.</summary>
    /// <remarks>
    /// <para>
    /// What the slant takes away is the height of an empty row of the font, <see cref="ExcelFont.PrintedLinePx"/> at the size on
    /// paper, as of a number (<see cref="NumberRoom.OfTurned"/>); then the margins, as of a line that is not divided
    /// (<see cref="UndividedPt"/>). Read off where Excel divided 785 texts at 17 angles, in nine fonts of 8 to 36 points on
    /// pages of 60 to 140 %: 751 of them lie within one pixel of it. The width of the column has no part in it, nor has the
    /// alignment or a border.
    /// </para>
    /// <para>A merged range counts as a little lower than it is, and an italic line leaves room for its last letter, as a number
    /// does (both measured at a right angle too).</para>
    /// </remarks>
    internal double DividedPt { get; }

    /// <summary>
    /// The length an undivided line is set by, in points: of a longer one Excel counts only the letters that have room.
    /// </summary>
    internal double UndividedPt => Math.Max(0.0, (_height / _sin) - (2.0 * (_side - 2))) * _pixelPt;

    /// <summary>
    /// Whether the box round a line is higher than the row or, at a slant, wider than the column, less some four pixels more
    /// at each side than a text keeps there. Then Excel shrinks a text that is to fit (measured).
    /// </summary>
    /// <param name="linePt">The length of the line, in points.</param>
    /// <returns><see langword="true"/> where the text is too long for its cell.</returns>
    internal bool IsTooSmallFor(double linePt)
    {
        double line = linePt / _pixelPt;
        double across = _ascent + _descent;
        double free = 2.0 * (_side + 4.0);
        return (line * _sin) + (across * _cos) > _height - free
            || (!_quarter && (line * _cos) + (across * _sin) > _width - free);
    }

    /// <summary>How many lines Excel divides a text into at a slant: 255, and what comes after them it does not print (measured).</summary>
    internal int MostLines => _quarter ? int.MaxValue : SlantedLines;

    /// <summary>How many lines Excel prints: the first ones, and at a right angle as many as the column has room for.</summary>
    internal int LinesWithRoom =>
        _quarter ? 1 + (int)Math.Max(0.0, Math.Floor((_width - (2.0 * _side) - 3.0) / (_line + _room))) : MostLines;

    /// <summary>What is left free for text that is stretched along its lines at a right angle, in points.</summary>
    internal double StretchedPt => Math.Max(0.0, _height - ((2.0 * _side) - 3.0)) * _pixelPt;

    /// <summary>Where the lines begin.</summary>
    /// <param name="linesPt">How long each is, in points.</param>
    /// <param name="edge">The edge of the column the block is set against.</param>
    /// <param name="vertical">Its vertical alignment.</param>
    /// <param name="along">How the lines are set against each other along the text.</param>
    /// <param name="spread">Whether the lines are spread over the width of the column, at a right angle.</param>
    /// <param name="leftPt">What the left edge is moved in by, in points.</param>
    /// <param name="rightPt">What the right edge is.</param>
    /// <returns>For each line where its baseline begins, in points from the top left corner of the cell.</returns>
    internal (double XPt, double YPt)[] Place(
        IReadOnlyList<double> linesPt,
        ContentEdge edge,
        VerticalAlignment vertical,
        ContentEdge along,
        bool spread,
        double leftPt,
        double rightPt)
    {
        ArgumentNullException.ThrowIfNull(linesPt);
        double[] lines = [.. linesPt.Select(line => line / _pixelPt)];
        double longest = lines.Length == 0 ? 0.0 : lines.Max();
        (double foot, double top) = _quarter
            ? (_side - 5.0, _side + 2.0)
            : ((_side * _sin) + (_below * _cos) - 4.4 - (3.6 * _reduced), _side + 3.8 + (_above * _cos) + (2.0 * _reduced));
        double highest = _height - top - (longest * _sin);

        // The lower end of the longest line, above the foot of the cell. Lines that are justified stand where they begin: at the
        // foot where they rise and at the top where they fall. Distributed ones do so at a slant; at a right angle they stand
        // in the middle (measured).
        double low = vertical switch
        {
            VerticalAlignment.Top => highest,
            VerticalAlignment.Center => (foot + highest) / 2.0,
            VerticalAlignment.Distributed when _quarter => (foot + highest) / 2.0,
            VerticalAlignment.Justify or VerticalAlignment.Distributed when !_upwards => highest,
            _ => foot,
        };

        double pitch = PitchPx;
        double left = leftPt / _pixelPt;
        double right = rightPt / _pixelPt;
        double first = _quarter
            ? Quarter(lines.Length, edge, spread, left, right, ref pitch)
            : Slanted(lines, edge, low, left, right);

        var places = new (double, double)[lines.Length];
        for (int line = 0; line < places.Length; line++)
        {
            double offset = along switch
            {
                ContentEdge.Left => 0.0,
                ContentEdge.Center => (longest - lines[line]) / 2.0,
                _ => longest - lines[line],
            };

            // Downwards the first line stands furthest to the right.
            int slot = _upwards ? line : lines.Length - 1 - line;
            double x = first + (slot * pitch) + (offset * _cos);
            double y = _upwards ? low + (offset * _sin) : low + ((longest - offset) * _sin);
            places[line] = (x * _pixelPt, _heightPt - (y * _pixelPt));
        }

        return places;
    }

    /// <summary>
    /// From where to where slanted lines cover their row: no upright line is drawn there (§7, §9.3). A text that is centred
    /// takes the lines away as far as it would reach from either edge of its cell (measured).
    /// </summary>
    /// <param name="places">Where the lines begin, as <see cref="Place"/> has them.</param>
    /// <param name="linesPt">How long each is of what the height of the row leaves, in points.</param>
    /// <param name="centred">Whether they are centred in the column.</param>
    /// <returns>The stretch, in points from the left edge of the cell.</returns>
    internal CellReach Covers(IReadOnlyList<(double XPt, double YPt)> places, IReadOnlyList<double> linesPt, bool centred)
    {
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(linesPt);
        (double before, double behind) = _upwards ? (_ascent, _descent) : (_descent, _ascent);
        double from = double.PositiveInfinity;
        double to = double.NegativeInfinity;
        for (int line = 0; line < places.Count; line++)
        {
            from = Math.Min(from, places[line].XPt - (before * _sin * _pixelPt));
            to = Math.Max(to, places[line].XPt + (linesPt[line] * _cos) + (behind * _sin * _pixelPt));
        }

        double beyond = centred ? Math.Max(0.0, to - from - CellWidthPt) / 2.0 : 0.0;
        return new CellReach(from - beyond, to + beyond);
    }

    /// <summary>How far a line of the length may reach to the side of the cell, in points: enough to tell which cells to ask.</summary>
    /// <param name="heightPt">The height of the row.</param>
    /// <param name="angle">The angle of the text.</param>
    /// <returns>The distance.</returns>
    internal static double LeanPt(double heightPt, int angle) => heightPt * DegreeTrig.Cos(angle) / DegreeTrig.Sin(angle);

    // At a right angle: where the leftmost baseline stands.
    private double Quarter(int count, ContentEdge edge, bool spread, double leftPx, double rightPx, ref double pitch)
    {
        double rising = _side + 2.0 + (1.02 * _ascent);
        double falling = _side + 2.0 + (0.8 * _descent);
        double nearest = leftPx + (_upwards ? rising : falling + (8.0 * _reduced) + (0.9 * _leading));
        double furthest = _width - rightPx - _room - (_upwards
            ? falling + 5.0 - (9.0 * _reduced) + (1.7 * _leading)
            : rising + 5.0 - (17.0 * _reduced) + (0.8 * _leading));
        double block = (count - 1) * pitch;
        if (spread && count > 1)
        {
            // Without room for all of them the first line stands where it would, and the last ones leave the column.
            pitch = Math.Max(pitch, (furthest - nearest) / (count - 1));
            return _upwards ? nearest : furthest - ((count - 1) * pitch);
        }

        return edge switch
        {
            ContentEdge.Left => nearest,
            ContentEdge.Center => (nearest + furthest - block) / 2.0,
            _ => furthest - block,
        };
    }

    // At a slant: where the leftmost line begins that is as long as the longest.
    private double Slanted(double[] lines, ContentEdge edge, double low, double leftPx, double rightPx)
    {
        int count = lines.Length;
        double block = (count - 1) * PitchPx;
        double longest = count == 0 ? 0.0 : lines.Max();

        // What the block reaches to the right of its first line's beginning, each line from its own place.
        double reach = 0.0;
        for (int line = 0; line < count; line++)
        {
            int slot = _upwards ? line : count - 1 - line;
            reach = Math.Max(reach, (slot * PitchPx) + (lines[line] * _cos));
        }

        if (_leans && !_upwards && edge == ContentEdge.Center && count > 0)
        {
            // Of a leaning block that falls the first line stands next to the leaning side, and a longer one below it counts
            // for no more than a little beyond it (measured).
            reach = Math.Min(reach, block + (lines[0] * _cos) + (7.0 * (1.0 - _reduced)));
        }

        double across = edge == ContentEdge.Center ? (reach - block) / _cos : longest;
        double nearest = leftPx + _side + 2.0 + (_upwards
            ? (_above - (2.0 * _reduced)) * _sin
            : (_below - 1.0 + (10.8 * _reduced)) * _sin);
        double furthest = _width - rightPx - (_room * _sin) - _side - 2.0 - (_upwards
            ? (_below + 4.6 - (7.1 * _reduced)) * _sin
            : (_above + 5.7 - (20.6 * _reduced)) * _sin);
        if (_leans)
        {
            // The side of the text that faces the leaning line keeps its distance from it, or stands over the place it has
            // in an upright cell at the height of its own end.
            double free = _side + 3.5 - (4.0 * _sin);
            double slope = _cos / _sin;
            double beside = _below - (11.0 * _reduced);
            if (_upwards)
            {
                nearest = leftPx + ((_above + (low * _cos) + free - 3.5 + (8.0 * _reduced)) / _sin);
                furthest += (low + (across * _sin) - beside) * slope;
            }
            else
            {
                double beginning = edge == ContentEdge.Center ? across : lines[0];
                nearest -= (low + (beginning * _sin) - beside) * slope;
                furthest = _width - rightPx - (_room * _sin) - ((_above + (low * _cos) + free) / _sin);
            }
        }

        return edge switch
        {
            ContentEdge.Left => nearest,
            ContentEdge.Center => (nearest + furthest - reach) / 2.0,
            _ => furthest - block - (longest * _cos),
        };
    }
}
