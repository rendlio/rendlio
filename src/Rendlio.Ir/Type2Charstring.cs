using System.Buffers.Binary;

namespace Rendlio.Ir;

/// <summary>
/// Runs one Type 2 charstring (Adobe Technical Note 5177) and gives its contours, in design units.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hints are counted and not applied.</b> FS-06 §11.2 has both back-ends draw the unhinted outline,
/// so a stem hint matters here only because the number of stems says how long a <c>hintmask</c> is.
/// </para>
/// <para>
/// <b>Bounded in every direction.</b> Subroutines nest to the format's own ten, and a glyph runs at most
/// <see cref="MaxOperators"/> operators: a file of a few kilobytes can hold ten levels of subroutines
/// that each call the next one a thousand times, and would otherwise run for ever.
/// </para>
/// <para>
/// <b><c>random</c> is refused.</b> A glyph that is another one on each run has no place in output that
/// must repeat (FS-00 §3 R4).
/// </para>
/// </remarks>
/// <param name="face">The program, for its messages and for the glyphs an accented letter is built from.</param>
/// <param name="globals">Its global subroutines.</param>
/// <param name="locals">The local subroutines of the glyph's font dictionary.</param>
/// <param name="contours">Where the contours go.</param>
/// <param name="used">Where subroutines and glyphs are noted, or <see langword="null"/>.</param>
/// <param name="font">The glyph's font dictionary, for those notes.</param>
internal sealed class Type2Charstring(
    CffFontProgram face,
    CffIndex globals,
    CffIndex locals,
    CubicContours contours,
    CffFontProgram.SubsetUse? used,
    int font)
{
    /// <summary>How deep subroutines may call one another: the format's own limit.</summary>
    internal const int MaxSubroutineDepth = 10;

    /// <summary>The most operators one glyph may run, over all of its subroutines.</summary>
    internal const int MaxOperators = 1 << 20;

    /// <summary>The most numbers that may wait on the stack. The format says 48; older programs hold more.</summary>
    private const int MaxOperands = 192;

    /// <summary>The length of the format's transient array.</summary>
    private const int TransientLength = 32;

    private readonly double[] _stack = new double[MaxOperands];
    private double[]? _transient;
    private int _count;
    private int _stems;
    private int _operators;
    private bool _ended;
    private bool _part;
    private double _x;
    private double _y;

    /// <summary>Runs one glyph's charstring from its first byte.</summary>
    /// <param name="charstring">The bytes.</param>
    /// <exception cref="InvalidOperationException">The charstring is malformed.</exception>
    internal void Run(ReadOnlyMemory<byte> charstring)
    {
        Execute(charstring, depth: 0);
        contours.Close();
    }

    private void Execute(ReadOnlyMemory<byte> code, int depth)
    {
        ReadOnlySpan<byte> bytes = code.Span;
        int at = 0;
        while (at < bytes.Length && !_ended)
        {
            int first = bytes[at++];
            if (first >= 32 || first == 28)
            {
                Push(ReadNumber(bytes, first, ref at));
                continue;
            }

            if (++_operators > MaxOperators)
            {
                throw face.Malformed(FormattableString.Invariant(
                    $"has a charstring that runs more than {MaxOperators} operators"));
            }

            switch (first)
            {
                case 1 or 3 or 18 or 23: // hstem, vstem, hstemhm, vstemhm
                    CountStems();
                    break;
                case 19 or 20: // hintmask, cntrmask: one bit for each stem, those that wait on the stack among them
                    CountStems();
                    at += (_stems + 7) / 8;
                    if (at > bytes.Length)
                    {
                        throw face.Malformed("has a charstring that ends inside a hint mask");
                    }

                    break;
                case 21: // rmoveto
                    Need(2);
                    MoveBy(_stack[_count - 2], _stack[_count - 1]);
                    break;
                case 22: // hmoveto
                    Need(1);
                    MoveBy(_stack[_count - 1], 0.0);
                    break;
                case 4: // vmoveto
                    Need(1);
                    MoveBy(0.0, _stack[_count - 1]);
                    break;
                case 5: // rlineto
                    Lines(0, _count);
                    _count = 0;
                    break;
                case 6: // hlineto
                    AlternatingLines(horizontal: true);
                    break;
                case 7: // vlineto
                    AlternatingLines(horizontal: false);
                    break;
                case 8: // rrcurveto
                    Curves(0, _count);
                    _count = 0;
                    break;
                case 24: // rcurveline
                    Need(8);
                    Curves(0, _count - 2);
                    Lines(_count - 2, _count);
                    _count = 0;
                    break;
                case 25: // rlinecurve
                    Need(8);
                    Lines(0, _count - 6);
                    Curves(_count - 6, _count);
                    _count = 0;
                    break;
                case 26: // vvcurveto
                    ParallelCurves(horizontal: false);
                    break;
                case 27: // hhcurveto
                    ParallelCurves(horizontal: true);
                    break;
                case 30: // vhcurveto
                    AlternatingCurves(horizontal: false);
                    break;
                case 31: // hvcurveto
                    AlternatingCurves(horizontal: true);
                    break;
                case 10: // callsubr
                    Call(locals, font, depth);
                    break;
                case 29: // callgsubr
                    Call(globals, CffFontProgram.SubsetUse.Global, depth);
                    break;
                case 11: // return
                    return;
                case 14: // endchar
                    End();
                    return;
                case 12:
                    Escaped(at < bytes.Length ? bytes[at++] : -1);
                    break;
                default:
                    throw face.Malformed(FormattableString.Invariant(
                        $"has a charstring with the reserved operator {first}"));
            }
        }
    }

    private double ReadNumber(ReadOnlySpan<byte> bytes, int first, ref int at)
    {
        int more = first switch { 28 => 2, 255 => 4, >= 247 => 1, _ => 0 };
        if (at + more > bytes.Length)
        {
            throw face.Malformed("has a charstring that ends inside a number");
        }

        ReadOnlySpan<byte> rest = bytes.Slice(at, more);
        at += more;
        return first switch
        {
            28 => BinaryPrimitives.ReadInt16BigEndian(rest),

            // 16.16 fixed point, which binary64 holds exactly.
            255 => BinaryPrimitives.ReadInt32BigEndian(rest) / 65536.0,
            <= 246 => first - 139,
            <= 250 => ((first - 247) * 256) + rest[0] + 108,
            _ => (-(first - 251) * 256) - rest[0] - 108,
        };
    }

    private void Push(double value)
    {
        if (_count == MaxOperands)
        {
            throw face.Malformed(FormattableString.Invariant(
                $"has a charstring with more than {MaxOperands} numbers waiting"));
        }

        _stack[_count++] = value;
    }

    private double Pop()
    {
        Need(1);
        return _stack[--_count];
    }

    private void Need(int count)
    {
        if (_count < count)
        {
            throw face.Malformed("has a charstring with an operator that finds too few numbers");
        }
    }

    /// <summary>Stems come in pairs; a number too many before the first of them is the glyph's width.</summary>
    private void CountStems()
    {
        _stems += _count / 2;
        _count = 0;
    }

    /// <summary>A move, which ends the contour before it. What waits below its numbers is the glyph's width.</summary>
    private void MoveBy(double dx, double dy)
    {
        _count = 0;
        contours.Close();
        _x += dx;
        _y += dy;
    }

    private void LineBy(double dx, double dy)
    {
        contours.Open(_x, _y);
        _x += dx;
        _y += dy;
        contours.Line(_x, _y);
    }

    private void CurveBy(double dx1, double dy1, double dx2, double dy2, double dx3, double dy3)
    {
        contours.Open(_x, _y);
        double x1 = _x + dx1;
        double y1 = _y + dy1;
        double x2 = x1 + dx2;
        double y2 = y1 + dy2;
        _x = x2 + dx3;
        _y = y2 + dy3;
        contours.Curve(x1, y1, x2, y2, _x, _y);
    }

    private void Lines(int from, int to)
    {
        for (int at = from; at + 2 <= to; at += 2)
        {
            LineBy(_stack[at], _stack[at + 1]);
        }
    }

    private void AlternatingLines(bool horizontal)
    {
        for (int at = 0; at < _count; at++)
        {
            LineBy(horizontal ? _stack[at] : 0.0, horizontal ? 0.0 : _stack[at]);
            horizontal = !horizontal;
        }

        _count = 0;
    }

    private void Curves(int from, int to)
    {
        for (int at = from; at + 6 <= to; at += 6)
        {
            CurveBy(_stack[at], _stack[at + 1], _stack[at + 2], _stack[at + 3], _stack[at + 4], _stack[at + 5]);
        }
    }

    /// <summary>
    /// <c>hhcurveto</c> and <c>vvcurveto</c>: curves that begin and end in one direction. One number more
    /// than groups of four is the first curve's step across it.
    /// </summary>
    private void ParallelCurves(bool horizontal)
    {
        int at = _count % 4 == 1 ? 1 : 0;
        double across = at == 1 ? _stack[0] : 0.0;
        for (; at + 4 <= _count; at += 4)
        {
            double begin = _stack[at];
            double end = _stack[at + 3];
            if (horizontal)
            {
                CurveBy(begin, across, _stack[at + 1], _stack[at + 2], end, 0.0);
            }
            else
            {
                CurveBy(across, begin, _stack[at + 1], _stack[at + 2], 0.0, end);
            }

            across = 0.0;
        }

        _count = 0;
    }

    /// <summary>
    /// <c>hvcurveto</c> and <c>vhcurveto</c>: curves that begin in one direction and end in the other,
    /// each beginning as the one before it ended. One number more is the last curve's step across.
    /// </summary>
    private void AlternatingCurves(bool horizontal)
    {
        for (int at = 0; at + 4 <= _count; at += 4)
        {
            double across = _count - at == 5 ? _stack[at + 4] : 0.0;
            double begin = _stack[at];
            double end = _stack[at + 3];
            if (horizontal)
            {
                CurveBy(begin, 0.0, _stack[at + 1], _stack[at + 2], across, end);
            }
            else
            {
                CurveBy(0.0, begin, _stack[at + 1], _stack[at + 2], end, across);
            }

            horizontal = !horizontal;
        }

        _count = 0;
    }

    private void Call(CffIndex subroutines, int owner, int depth)
    {
        // The format's bias: the numbers with the shortest spelling lie around zero, so the calls do too.
        int bias = subroutines.Count < 1240 ? 107 : subroutines.Count < 33900 ? 1131 : 32768;
        double index = Pop() + bias;
        if (index < 0 || index >= subroutines.Count || index != Math.Floor(index))
        {
            throw face.Malformed("has a charstring that calls a subroutine it does not hold");
        }

        if (depth == MaxSubroutineDepth)
        {
            throw face.Malformed(FormattableString.Invariant(
                $"has subroutines that call one another more than {MaxSubroutineDepth} deep"));
        }

        used?.Subroutines.Add((owner, (int)index));
        Execute(subroutines[(int)index], depth + 1);
    }

    /// <summary>
    /// <c>endchar</c>. With four numbers it is an accented letter in the old way: a letter and an accent
    /// named by the Standard Encoding, the accent moved by the first two.
    /// </summary>
    private void End()
    {
        _ended = true;
        contours.Close();
        if (_count < 4)
        {
            return;
        }

        if (_part)
        {
            throw face.Malformed("builds an accented letter from another accented letter");
        }

        Part(_stack[_count - 2], 0.0, 0.0);
        Part(_stack[_count - 1], _stack[_count - 4], _stack[_count - 3]);
    }

    private void Part(double code, double x, double y)
    {
        // Only a name-keyed program has these, and it has one font dictionary: the subroutines are the same.
        ushort gid = face.StandardGlyph((int)code);
        used?.Glyphs.Add(gid);
        new Type2Charstring(face, globals, locals, contours, used, font) { _part = true, _x = x, _y = y }
            .Run(face.Charstring(gid));
    }

    private void Escaped(int second)
    {
        switch (second)
        {
            case 34: // hflex
                Need(7);
                CurveBy(_stack[0], 0.0, _stack[1], _stack[2], _stack[3], 0.0);
                CurveBy(_stack[4], 0.0, _stack[5], -_stack[2], _stack[6], 0.0);
                _count = 0;
                break;
            case 35: // flex. The thirteenth number says below which size it may be drawn flat; it never is here.
                Need(12);
                Curves(0, 12);
                _count = 0;
                break;
            case 36: // hflex1
                Need(9);
                CurveBy(_stack[0], _stack[1], _stack[2], _stack[3], _stack[4], 0.0);
                CurveBy(_stack[5], 0.0, _stack[6], _stack[7], _stack[8], -(_stack[1] + _stack[3] + _stack[7]));
                _count = 0;
                break;
            case 37: // flex1. The last number goes on in the longer direction; in the other the curve comes back.
                Need(11);
                double dx = _stack[0] + _stack[2] + _stack[4] + _stack[6] + _stack[8];
                double dy = _stack[1] + _stack[3] + _stack[5] + _stack[7] + _stack[9];
                bool wide = Math.Abs(dx) > Math.Abs(dy);
                Curves(0, 6);
                CurveBy(
                    _stack[6],
                    _stack[7],
                    _stack[8],
                    _stack[9],
                    wide ? _stack[10] : -dx,
                    wide ? -dy : _stack[10]);
                _count = 0;
                break;
            default:
                Compute(second);
                break;
        }
    }

    /// <summary>The operators that only calculate. OpenType discourages them; older programs hold them.</summary>
    private void Compute(int second)
    {
        double top;
        switch (second)
        {
            case 0: // dotsection, a hint of Type 1
                _count = 0;
                break;
            case 3: // and
                top = Pop();
                Push(Pop() != 0.0 && top != 0.0 ? 1.0 : 0.0);
                break;
            case 4: // or
                top = Pop();
                Push(Pop() != 0.0 || top != 0.0 ? 1.0 : 0.0);
                break;
            case 5: // not
                Push(Pop() == 0.0 ? 1.0 : 0.0);
                break;
            case 9: // abs
                Push(Math.Abs(Pop()));
                break;
            case 10: // add
                top = Pop();
                Push(Pop() + top);
                break;
            case 11: // sub
                top = Pop();
                Push(Pop() - top);
                break;
            case 12: // div
                top = Pop();
                Push(top != 0.0 ? Pop() / top : throw face.Malformed("has a charstring that divides by zero"));
                break;
            case 14: // neg
                Push(-Pop());
                break;
            case 15: // eq
                top = Pop();
                Push(Pop() == top ? 1.0 : 0.0);
                break;
            case 18: // drop
                Pop();
                break;
            case 20: // put
                int place = Place(Pop());
                Transient[place] = Pop();
                break;
            case 21: // get
                Push(Transient[Place(Pop())]);
                break;
            case 22: // ifelse: the first number if the third is not above the fourth, else the second
                Need(4);
                _count -= 3;
                if (_stack[_count + 1] > _stack[_count + 2])
                {
                    _stack[_count - 1] = _stack[_count];
                }

                break;
            case 24: // mul
                top = Pop();
                Push(Pop() * top);
                break;
            case 26: // sqrt
                top = Pop();
                Push(top >= 0.0 ? Math.Sqrt(top) : throw face.Malformed("has a charstring that takes the root of a negative number"));
                break;
            case 27: // dup
                top = Pop();
                Push(top);
                Push(top);
                break;
            case 28: // exch
                Need(2);
                (_stack[_count - 1], _stack[_count - 2]) = (_stack[_count - 2], _stack[_count - 1]);
                break;
            case 29: // index
                top = Math.Max(0.0, Pop());
                Push(top < _count ? _stack[_count - 1 - (int)top] : throw face.Malformed("has a charstring that copies a number it does not hold"));
                break;
            case 30: // roll
                Roll();
                break;
            default:
                throw face.Malformed(FormattableString.Invariant(
                    $"has a charstring with the operator 12 {second}, which cannot be run"));
        }
    }

    private double[] Transient => _transient ??= new double[TransientLength];

    private int Place(double value) =>
        value >= 0 && value < TransientLength
            ? (int)value
            : throw face.Malformed("has a charstring that stores a number outside the format's own array");

    private void Roll()
    {
        double by = Pop();
        double length = Pop();
        if (!(length >= 0 && length <= _count && Math.Abs(by) <= int.MaxValue))
        {
            throw face.Malformed("has a charstring that rolls more numbers than it holds");
        }

        int size = (int)length;
        if (size == 0)
        {
            return;
        }

        int shift = (((int)by % size) + size) % size;
        double[] rolled = _stack[(_count - size).._count];
        for (int index = 0; index < size; index++)
        {
            _stack[_count - size + ((index + shift) % size)] = rolled[index];
        }
    }
}

/// <summary>
/// The contours of one glyph in design units, y up, as a charstring draws them, in the one spelling both
/// back-ends use: no line back to a contour's start before it closes, and no contour that draws nothing.
/// </summary>
internal sealed class CubicContours
{
    private int _firstSegment;
    private int _firstPoint;
    private bool _open;

    /// <summary>Where each contour ends: how many segments and how many coordinates there are up to it.</summary>
    internal List<(int Segments, int Points)> Ends { get; } = [];

    /// <summary>Each segment: a curve, which takes six coordinates, or a line, which takes two.</summary>
    internal List<bool> Curves { get; } = [];

    /// <summary>The coordinates: the start of a contour, then what each of its segments takes.</summary>
    internal List<double> Points { get; } = [];

    /// <summary>Begins a contour at the pen, unless one is open.</summary>
    /// <param name="x">The pen's x.</param>
    /// <param name="y">The pen's y.</param>
    internal void Open(double x, double y)
    {
        if (!_open)
        {
            _open = true;
            Add(x, y);
        }
    }

    /// <summary>Draws a line.</summary>
    /// <param name="x">Its end's x.</param>
    /// <param name="y">Its end's y.</param>
    internal void Line(double x, double y)
    {
        Curves.Add(false);
        Add(x, y);
    }

    /// <summary>Draws a cubic curve.</summary>
    /// <param name="x1">The first control point's x.</param>
    /// <param name="y1">The first control point's y.</param>
    /// <param name="x2">The second control point's x.</param>
    /// <param name="y2">The second control point's y.</param>
    /// <param name="x">Its end's x.</param>
    /// <param name="y">Its end's y.</param>
    internal void Curve(double x1, double y1, double x2, double y2, double x, double y)
    {
        Curves.Add(true);
        Add(x1, y1);
        Add(x2, y2);
        Add(x, y);
    }

    /// <summary>Ends the open contour, if there is one, and forgets it if it draws nothing.</summary>
    internal void Close()
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        while (Curves.Count > _firstSegment && !Curves[^1]
            && Points[^2] == Points[_firstPoint] && Points[^1] == Points[_firstPoint + 1])
        {
            Curves.RemoveAt(Curves.Count - 1);
            Points.RemoveRange(Points.Count - 2, 2);
        }

        if (Curves.Count == _firstSegment)
        {
            Points.RemoveRange(_firstPoint, Points.Count - _firstPoint);
            return;
        }

        _firstSegment = Curves.Count;
        _firstPoint = Points.Count;
        Ends.Add((_firstSegment, _firstPoint));
    }

    private void Add(double x, double y)
    {
        Points.Add(x);
        Points.Add(y);
    }
}
