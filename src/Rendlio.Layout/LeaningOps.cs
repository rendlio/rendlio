using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// What leans over the rows of one page, in the order it is painted, cut where a merged range stands in the row and where
/// the page ends (FS-03 §9.3, §12).
/// </summary>
/// <remarks>
/// <para>
/// <b>A leaning side or fill runs over its neighbours,</b> and Excel paints a merged range over it: it comes out again on
/// the other side of the range (measured). So nothing of it is drawn between the edges of the range.
/// </para>
/// <para>
/// <b>What a cell of the page has goes over the whole page,</b> the repeated columns among it. What a cell beside a band of
/// columns has goes over this band alone.
/// </para>
/// </remarks>
internal sealed class LeaningOps
{
    private readonly List<IrOp> _ops = [];
    private readonly PagePlacement _page;
    private readonly PageFrame _frame;
    private readonly MergeIndex _merges;
    private readonly double _overhangPt;
    private List<(double From, double To)>? _free;
    private (double From, double To)? _clip;
    private int _row;
    private double _top;
    private double _foot;

    /// <summary>Begins with nothing drawn.</summary>
    /// <param name="page">The page.</param>
    /// <param name="frame">Its geometry.</param>
    /// <param name="merges">The merged ranges of the sheet.</param>
    /// <param name="overhangPt">What is drawn above and below the row at the most: half of the widest line.</param>
    internal LeaningOps(PagePlacement page, PageFrame frame, MergeIndex merges, double overhangPt)
    {
        _page = page;
        _frame = frame;
        _merges = merges;
        _overhangPt = overhangPt;
    }

    /// <summary>Goes on with another row.</summary>
    /// <param name="row">Its number in the sheet, whose merged ranges count.</param>
    /// <param name="top">Where it begins on the page.</param>
    /// <param name="foot">Where it ends.</param>
    internal void Row(int row, double top, double foot)
    {
        Close();
        _row = row;
        _top = top;
        _foot = foot;
        _free = null;
    }

    /// <summary>Draws something that lies in the row.</summary>
    /// <param name="from">Where it begins on the page.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="ops">What draws it.</param>
    /// <param name="band">The band of columns it is cut to; <see langword="null"/> for the whole page.</param>
    internal void Add(double from, double to, IReadOnlyList<IrOp> ops, int? band = null)
    {
        double left = double.NegativeInfinity;
        double right = double.PositiveInfinity;
        if (band is int only)
        {
            PageBand columns = _frame.Columns.Bands[only];
            _frame.Columns.TryLocate(columns.First, out double first, out _, out _);
            _frame.Columns.TryLocate(columns.Last, out double last, out double width, out _);
            left = At(first);
            right = At(last + width);
        }

        foreach ((double start, double end) in _free ??= Free())
        {
            double begin = Math.Max(start, left);
            double stop = Math.Min(end, right);
            if (stop - begin <= LayoutConstants.Eps || to <= begin || from >= stop)
            {
                continue;
            }

            Open(from >= begin - LayoutConstants.Eps && to <= stop + LayoutConstants.Eps ? null : (begin, stop));
            _ops.AddRange(ops);
        }
    }

    /// <summary>All that was drawn.</summary>
    /// <returns>The ops, in paint order.</returns>
    internal List<IrOp> All()
    {
        Close();
        return _ops;
    }

    private double At(double x) => _page.OriginXPt + (x * _page.ScaleFactor);

    private void Open((double From, double To)? clip)
    {
        if (clip == _clip)
        {
            return;
        }

        Close();
        if (clip is (double from, double to))
        {
            _ops.Add(new IrSaveOp());
            _ops.Add(new IrClipRectOp(new IrRect(from, _top - _overhangPt, to - from, _foot - _top + (2.0 * _overhangPt))));
            _clip = clip;
        }
    }

    private void Close()
    {
        if (_clip is not null)
        {
            _ops.Add(new IrRestoreOp());
            _clip = null;
        }
    }

    // The stretches of the row that no merged range covers, from left to right.
    private List<(double From, double To)> Free()
    {
        List<(double From, double To)> free = [];
        bool goesOn = false;
        foreach (PageEntry column in _frame.Columns.Shown)
        {
            if (_merges.Covering(_row, column.Index) is not null)
            {
                goesOn = false;
                continue;
            }

            double end = At(column.EndPt);
            if (goesOn)
            {
                free[^1] = (free[^1].From, end);
            }
            else
            {
                free.Add((At(column.OffsetPt), end));
            }

            goesOn = true;
        }

        return free;
    }
}
