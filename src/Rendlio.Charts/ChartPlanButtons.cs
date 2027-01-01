using Rendlio.Ir;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// FS-05 §4.10: the field buttons of a pivot chart. They stand along the edges of the chart and over its legend, and the
/// title, the legend and the plot share what they leave.
/// </summary>
internal sealed partial class ChartPlanBuilder
{
    private const string ButtonsMissingDetail =
        "This pivot chart shows field buttons, and the workbook does not have the fields they name, or they cannot be read, "
        + "so none is drawn (FS-05 §4.10).";

    /// <summary>The chart's area without the rows of its field buttons: where the title, the legend and the plot are.</summary>
    private IrRect _room;

    /// <summary>The buttons, each with its box.</summary>
    private readonly List<(IrRect Box, string Text)> _buttons = [];

    /// <summary>Those of the column fields, which the legend takes its place from.</summary>
    private IReadOnlyList<PivotFieldName> _seriesButtons = [];

    /// <summary>Places the buttons at the edges and says what they leave of the chart.</summary>
    /// <param name="transposed">Whether the categories stand on the left, as those of a bar chart.</param>
    /// <param name="listed">Whether the legend lists the categories, as that of a pie: their fields have their buttons there.</param>
    private void ReserveButtons(bool transposed = false, bool listed = false)
    {
        _room = _frame;
        if (_chart.Pivot is not { Visible: true } pivot)
        {
            return;
        }

        if (pivot.Fields is not { } fields)
        {
            Record(ChartConstruct.Other, FeatureStatus.Approximated, ButtonsMissingDetail);
            return;
        }

        // Along the lower edge the room stays free whether the buttons there are shown or not. A bar chart has none there,
        // and a pie keeps it free for column fields and beside more than one row field.
        double top = 0.0;
        double left = 0.0;
        double bottom = transposed || listed ? 0.0 : ChartDefaults.ButtonRowPt;
        if (pivot.Filters && fields.Pages.Count > 0)
        {
            Row(fields.Pages, ChartDefaults.FilterButtonLeftPt, _frame.Y + ChartDefaults.ButtonEdgePt);
            top += ChartDefaults.ButtonRowPt;
        }

        if (pivot.Values && fields.Values.Count > 0)
        {
            Row(fields.Values, ChartDefaults.ButtonLeftPt, _frame.Y + top + ChartDefaults.ButtonEdgePt);
            top += ChartDefaults.ButtonRowPt;
        }

        if (listed)
        {
            // What a pie has no axis for has its buttons where that axis would be.
            _seriesButtons = pivot.Categories ? fields.Rows : [];
            bottom = fields.Rows.Count > 1 ? ChartDefaults.ButtonRowPt : 0.0;
            if (pivot.Series && fields.Columns.Count > 0)
            {
                BottomRow(fields.Columns);
            }
        }
        else if (pivot.Categories && fields.Rows.Count > 0)
        {
            if (transposed)
            {
                // Under each other in the middle of what is left; more than one stand a little above it.
                double width = fields.Rows.Max(ButtonWidth);
                double all = fields.Rows.Count * ChartDefaults.ButtonHeightPt;
                double at = _frame.Y + top + ((_frame.H - top - all) / 2.0);
                at -= fields.Rows.Count > 1 ? ChartDefaults.ButtonEdgePt : 0.0;
                foreach (PivotFieldName one in fields.Rows)
                {
                    _buttons.Add((new IrRect(_frame.X + ChartDefaults.ButtonEdgePt, at, width, ChartDefaults.ButtonHeightPt), one.Name));
                    at += ChartDefaults.ButtonHeightPt;
                }

                left = width + ChartDefaults.FilterButtonLeftPt;
            }
            else
            {
                BottomRow(fields.Rows);
            }
        }

        if (pivot.Series && !listed)
        {
            _seriesButtons = fields.Columns;
        }

        _room = new IrRect(
            _frame.X + left,
            _frame.Y + top,
            Math.Max(0.0, _frame.W - left),
            Math.Max(0.0, _frame.H - top - bottom));

        void BottomRow(IReadOnlyList<PivotFieldName> names)
        {
            Row(names, ChartDefaults.ButtonLeftPt, _frame.Y + _frame.H - ChartDefaults.ButtonEdgePt - ChartDefaults.ButtonHeightPt);
            bottom = ChartDefaults.ButtonRowPt;
        }

        void Row(IReadOnlyList<PivotFieldName> names, double from, double y)
        {
            double x = _frame.X + from;
            foreach (PivotFieldName one in names)
            {
                double width = ButtonWidth(one);
                _buttons.Add((new IrRect(x, y, width, ChartDefaults.ButtonHeightPt), one.Name));
                x += width;
            }
        }
    }

    /// <summary>The buttons of the column fields: directly over the legend, under each other or, over one of rows, side by side.</summary>
    private void PlaceSeriesButtons(IrRect legend, bool rows)
    {
        double x = legend.X;
        double y = legend.Y - ((rows ? 1 : _seriesButtons.Count) * ChartDefaults.ButtonHeightPt);
        foreach (PivotFieldName one in _seriesButtons)
        {
            // Those over a legend of rows have their own widths, and the legend is at least as wide as they are together.
            double width = rows ? ButtonWidth(one) : legend.W;
            _buttons.Add((new IrRect(x, y, width, ChartDefaults.ButtonHeightPt), one.Name));
            x += rows ? width : 0.0;
            y += rows ? 0.0 : ChartDefaults.ButtonHeightPt;
        }
    }

    /// <summary>What the buttons over a legend that stands in a stated place take of that place.</summary>
    private double OwnLegendHead(bool rows) => _seriesButtons.Count == 0
        ? 0.0
        : ((rows ? 1 : _seriesButtons.Count) * ChartDefaults.ButtonHeightPt) + ChartDefaults.ButtonPixelPt;

    /// <summary>How wide a button is: its name at the one size Excel measures all of them at, and room for its signs.</summary>
    private double ButtonWidth(PivotFieldName name) =>
        ChartDefaults.ButtonPixelPt * Math.Floor(
            (_text.Measure(name.Name.TrimEnd(), _text.Key(props: null), ChartDefaults.ButtonMeasuredSizePt) / ChartDefaults.ButtonPixelPt)
            + (name.IsValues ? ChartDefaults.ValueButtonPadPixels : ChartDefaults.FieldButtonPadPixels)
            + (name.Filtered ? ChartDefaults.FilteredButtonPixels : 0.0));

    /// <summary>
    /// Draws the buttons over everything else: a white box with a grey edge, and the name at its left, in the chart's own
    /// text but never wider than the box.
    /// </summary>
    private void PaintButtons()
    {
        if (_buttons.Count == 0)
        {
            return;
        }

        TextProps? props = _chart.TxPr;
        FontKey font = _text.Key(props);
        double stated = ChartText.Size(props, ChartDefaults.TextSizePt);
        foreach ((IrRect box, string text) in _buttons)
        {
            _ops.Add(new IrFillRectOp(box, ChartDefaults.ButtonFill.Value));
            _ops.Add(new IrStrokePathOp(Rectangle(box), ChartDefaults.ButtonEdge.Value, ChartDefaults.ButtonPixelPt, null));
            if (text.Length > 0)
            {
                double size = Math.Min(stated, stated * box.W / Math.Max(1.0, _text.Measure(text.TrimEnd(), font, stated)));

                // At the bottom of the box; a line taller than the box hangs out of it there.
                double baseline = Math.Max(
                    box.Y + box.H - (_text.Metrics(font).Descent * size),
                    _text.BaselineFromTop(font, size, box.Y));
                _ops.AddRange(_text.Draw(text, font, size, props?.Color ?? ChartDefaults.ButtonText, box.X, baseline));
            }
        }
    }
}
