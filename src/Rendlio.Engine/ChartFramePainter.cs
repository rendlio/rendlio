using Rendlio.Charts;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// FS-03 §12 layer 7's chart arm: the one place <c>Rendlio.Layout</c>'s painter seam and
/// <c>Rendlio.Charts</c>'s renderer meet.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it lives here.</b> FS-00 §4 puts <c>Rendlio.Layout</c> and <c>Rendlio.Charts</c> at the
/// same stage, so neither may name the other: layout keeps no charts edge, charts keeps no layout
/// edge, and this project — "the only project that references everything" — composes them. The
/// conversion sets <see cref="LayoutInputs.ChartPainter"/> to an instance of this type and layer 7
/// then draws what it is given.
/// </para>
/// <para>
/// <b>Two spellings of one transform, converted in one line.</b> <see cref="FrameTransform"/> is
/// layout's and <see cref="ChartFrameTransform"/> is the renderer's; they carry the same three
/// numbers and the conversion between them is <see cref="FramePlan.Paint"/>'s first statement. That
/// duplication is the price of the layering above, and it is one type with three members rather than
/// a seam that has to agree about geometry.
/// </para>
/// <para>
/// <b>One chart, one sentence.</b> FS-05 §12 says a part two graphic frames embed is one chart and
/// is reported once. Both frames are drawn — they are at different rectangles — and only the first
/// writes occurrences; the second plans through a discard accumulator, which is what keeps
/// <c>ReportBuilder</c>'s per-id count at one chart. FS-05 <b>OPEN-32</b> records the consequence: a
/// geometry decision the second rectangle would have reported differently (a legend that fits at one
/// size and clips at the other) is not reported a second time.
/// </para>
/// </remarks>
internal sealed class ChartFramePainter : IChartFramePainter
{
    private readonly IReadOnlyDictionary<string, ChartSpace> _charts;
    private readonly ChartRenderContext _context;
    private readonly ChartDetectionLedger _detected;
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private ChartRenderContext? _discarding;

    /// <summary>Creates the painter for one conversion.</summary>
    /// <param name="charts">FS-05 §1–§2's model, keyed by OPC part name.</param>
    /// <param name="context">The conversion's text pipeline, theme, format engine and accumulator.</param>
    /// <param name="detected">
    /// §12's ledger. A part this painter plans is consumed from it, so §12's "nothing is drawn in its
    /// frame" sentence is not written for a chart that was.
    /// </param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    internal ChartFramePainter(
        IReadOnlyDictionary<string, ChartSpace> charts,
        ChartRenderContext context,
        ChartDetectionLedger detected)
    {
        ArgumentNullException.ThrowIfNull(charts);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(detected);

        _charts = charts;
        _context = context;
        _detected = detected;
    }

    /// <inheritdoc/>
    public IChartFramePlan? Plan(ChartFramePlanRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A graphic frame whose r:id resolved to no chart part, or a part §1–§2's read produced no
        // model for — a malformed one, or a dialect outside ChartML. Nothing is drawn and §12's
        // sentence stands, which is exactly what a null plan means at this seam.
        if (request.Frame.ChartPartName is not { Length: > 0 } partName
            || !_charts.TryGetValue(partName, out ChartSpace? chart))
        {
            return null;
        }

        bool alreadyReported = _reported.Contains(partName);
        ChartPlan? plan = ChartRenderer.Plan(
            chart,
            request.SheetRect,
            (alreadyReported ? Discarding() : _context) with
            {
                Pictures = Pictures(request),
                InBlackAndWhite = request.Frame.InBlackAndWhite,
            },
            request.Location);

        if (plan is null)
        {
            return null;
        }

        _reported.Add(partName);
        _detected.Consume(partName);
        return new FramePlan(plan);
    }

    /// <summary>The pictures the layout has to give, in the renderer's own spelling.</summary>
    private static Func<ChartPicture, ChartImage?>? Pictures(ChartFramePlanRequest request) =>
        request.Pictures is not { } pictures
            ? null
            : picture => picture.ImagePartName is { } part && pictures(part, picture.Crop, picture.Alpha) is { } image
                ? new ChartImage(image.Width, image.Height, image.Paint)
                {
                    DotsAcross = image.DotsAcross,
                    DotsDown = image.DotsDown,
                    Digest = image.Digest,
                }
                : null;

    /// <summary>
    /// A context whose accumulator is thrown away, for the second graphic frame that embeds a chart
    /// the first one already reported.
    /// </summary>
    /// <remarks>
    /// Built lazily and once: almost no workbook embeds one chart twice, and a
    /// <see cref="ReportBuilder"/> per conversion that never has one costs an allocation for
    /// nothing. Its message table is the live accumulator's, so the discarded builder formats the
    /// same codes and cannot throw where the real one would not.
    /// </remarks>
    private ChartRenderContext Discarding() =>
        _discarding ??= _context with { Report = new ReportBuilder(_context.Report.Messages) };

    /// <summary>One planned chart, as layer 7 asks for it.</summary>
    private sealed class FramePlan : IChartFramePlan
    {
        private readonly ChartPlan _chart;

        internal FramePlan(ChartPlan chart)
        {
            _chart = chart;
        }

        public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip) =>
            _chart.Paint(
                new ChartFrameTransform(transform.OriginXPt, transform.OriginYPt, transform.Scale),
                clip);
    }
}
