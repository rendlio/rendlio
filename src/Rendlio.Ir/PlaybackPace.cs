namespace Rendlio.Ir;

/// <summary>
/// Counts what of one page a back-end has drawn and asks the host now and then whether to go on (FS-12 §6 item 4).
/// </summary>
/// <remarks>
/// <b>What an op holds counts, and not the op alone.</b> One line of a turned text is one path of a million segments, and
/// a page of twenty such lines takes as long as one of a hundred thousand cells. Both back-ends count here, so that the
/// PDF and the picture of one page ask equally often.
/// </remarks>
/// <param name="checkpoint">What asks: it ends the page by throwing. <see langword="null"/> asks nobody.</param>
public sealed class PlaybackPace(Action? checkpoint)
{
    /// <summary>After how much the host is asked: a thousand ops, or a hundred thousand segments and glyphs in one.</summary>
    private const int Interval = 100_000;

    /// <summary>What an op counts besides what it holds: a fill and a clip take their time as well.</summary>
    private const int OpCost = 100;

    private long _drawn;

    /// <summary>Counts an op that has just been drawn, and asks when enough has come together.</summary>
    /// <param name="op">The op.</param>
    /// <exception cref="ArgumentNullException"><paramref name="op"/> is <see langword="null"/>.</exception>
    public void Drawn(IrOp op)
    {
        ArgumentNullException.ThrowIfNull(op);

        _drawn += OpCost + op switch
        {
            IrFillPathOp fillPath => fillPath.Path.Count,
            IrStrokePathOp strokePath => strokePath.Path.Count,
            IrTextOp text => text.Glyphs.Count,
            _ => 0,
        };

        if (_drawn >= Interval)
        {
            _drawn = 0;
            checkpoint?.Invoke();
        }
    }
}
