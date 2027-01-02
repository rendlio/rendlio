using System.Globalization;
using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>FS-03 §8.6: text that is turned, and text that is stacked.</summary>
internal sealed partial class CellContentLayout
{
    /// <summary>What stands beside <c>F-LAY-rotation</c> for slanted letters that Excel prints level.</summary>
    internal const string LevelLettersDetail =
        "This text stands at a slant and has letters that are not in the code page of its font. Excel prints those letters "
        + "level; this release prints them at the angle of the cell.";

    /// <summary>What stands beside <c>F-LAY-rotation</c> for slanted letters in Cambria, neither bold nor italic.</summary>
    internal const string LowLettersDetail =
        "This text stands at a slant and is in Cambria. Excel prints that font some two lines lower, measured across the text, "
        + "and the edge of the row may cut it there; this release sets it as in any other font.";

    /// <summary>What stands beside <c>F-LAY-shrink</c> for a turned or stacked cell.</summary>
    internal const string TurnedShrinkDetail =
        "This cell is turned or stacked and shrinks its text to fit, and the text is longer than the cell has room for. Excel "
        + "prints it in smaller letters; this release prints it in its own size.";

    /// <summary>What stands beside <c>F-LAY-rotation</c> for turned lines whose fonts are not of one height.</summary>
    internal const string UnevenLinesDetail =
        "The lines of this turned text are in fonts of different heights. Excel gives each line a distance of its own; this "
        + "release sets them all as far apart as the highest one needs.";

    /// <summary>What stands beside <c>F-LAY-stacked</c> for text that is centred across columns.</summary>
    internal const string StackedAcrossDetail =
        "This text is stacked and centred across columns, and has several words or more letters than its row holds. Excel prints "
        + "such a text further to the left, or some of its letters over the others; this release centres it and cuts it at the "
        + "edge of its row.";

    /// <summary>What stands beside <c>F-LAY-rotation</c> for text at a right angle that is centred across columns.</summary>
    internal const string TurnedAcrossDetail =
        "This text is turned by 90 degrees and centred across columns. Excel prints it to the left of their middle, by the "
        + "width of a column; this release prints it in the middle of them.";

    // Between a stacked letter and the edge of the place Excel gives it, in pixels of the printer.
    private const int StackedPaddingPx = 6;

    /// <summary>The lines of a turned text on the page (§8.6).</summary>
    /// <param name="site">The cell.</param>
    /// <param name="frame">Where Excel puts turned lines in it.</param>
    /// <param name="alignment">Its alignment.</param>
    /// <param name="horizontal">Its row of §8.2.</param>
    /// <param name="pieces">Its text, divided into lines.</param>
    /// <param name="shaped">The same, shaped.</param>
    /// <param name="font">The cell's font.</param>
    /// <param name="colorOverride">The colour its format gives it, if any.</param>
    /// <param name="wraps">Whether it was divided by the length of the lines.</param>
    /// <param name="shortened">Whether it is a number that does not fit and is shown shorter, or as hashes.</param>
    /// <param name="overRows">Whether its row does not cut it at a right angle, however long it is.</param>
    /// <param name="beforeFeedPt">How long what stands before the first line feed is, in a text at a right angle that does not
    /// wrap: Excel sets the text as though it ended there (measured). Infinite in any other.</param>
    /// <param name="sizePt">The size it is drawn at.</param>
    /// <param name="indentPt">The indent.</param>
    /// <param name="iconPt">What an icon takes at the left.</param>
    /// <param name="record">The cell's record.</param>
    /// <param name="location">The cell.</param>
    /// <returns>The content.</returns>
    private CellContent Turned(
        CellSite site,
        TurnedFrame frame,
        CellAlignment alignment,
        HorizontalRule horizontal,
        Pieces pieces,
        ShapedCell shaped,
        CellFont font,
        uint? colorOverride,
        bool wraps,
        bool shortened,
        bool overRows,
        double beforeFeedPt,
        double sizePt,
        double indentPt,
        double iconPt,
        CellRecord record,
        ReportLocation location)
    {
        bool quarter = Math.Abs(frame.Angle) == DegreeTrig.QuarterTurnDegrees;
        if (quarter && SpreadOf(alignment.Vertical) != Spread.None && ComplexScript.IsIn(site.Cell.Value))
        {
            // Nothing is spread of such a text and nothing centred: it stands where it begins (measured).
            alignment = alignment with { Vertical = VerticalAlignment.Justify };
        }

        // Words are spread along the text by the alignment that runs along it: at a right angle the vertical one.
        // At a slant nothing is spread (measured).
        Spread words = quarter && !ComplexScript.IsIn(site.Cell.Value) ? SpreadOf(alignment.Vertical) : Spread.None;
        ContentEdge along = quarter ? EdgeAlongTheRow(alignment.Vertical, frame.Angle) : horizontal.Edge;
        double[] lengths = new double[Math.Min(pieces.LineCount, frame.LinesWithRoom)];
        for (int line = 0; line < lengths.Length; line++)
        {
            lengths[line] = pieces.Width(shaped, line, sizePt) - pieces.HangingSpaces(shaped, line);
        }

        HashSet<int> stretched = [];
        if (wraps ? words != Spread.None : words == Spread.Distributed)
        {
            shaped = pieces.Stretch(shaped, words, frame.StretchedPt, _afterRightToLeft, lengths, stretched);
        }

        // One line that is longer than its row is high is set as though it ended where its room does (measured).
        double[] counted = wraps
            ? lengths
            : [.. lengths.Select((length, line) => Math.Min(beforeFeedPt, length <= frame.UndividedPt ? length : pieces.LengthWithin(shaped, line, sizePt, frame.UndividedPt)))];
        // Lines that are spread over the row keep an indent free on both sides, as upright ones do (measured).
        bool spread = quarter && horizontal.Spread != Spread.None;
        (double XPt, double YPt)[] places = frame.Place(
            counted,
            horizontal.Edge,
            alignment.Vertical,
            along,
            spread: spread && wraps,
            iconPt + (spread || horizontal.Edge == ContentEdge.Left ? indentPt : 0.0),
            spread || horizontal.Edge == ContentEdge.Right ? indentPt : 0.0);

        List<SegmentPlacement> placements = [];
        List<int> lineOf = [];
        for (int line = 0; line < lengths.Length; line++)
        {
            pieces.Place(shaped, line, startX: 0.0, baseline: 0.0, sizePt, placements);
            while (lineOf.Count < placements.Count)
            {
                lineOf.Add(line);
            }
        }

        Report(horizontal, alignment, indentPt > 0.0, record);
        ReportContent(wraps, pieces.LineCount, shrink: null, site.Cell.Ref.ToA1(), record);
        if (pieces.SoftBreakTaken)
        {
            ReportLineBreak(pieces.Text(), record);
        }

        if (ShrinksInExcel(alignment) && (shortened || frame.IsTooSmallFor(lengths.Length == 0 ? 0.0 : lengths.Max())))
        {
            record.Add(Features.F_LAY_Shrink, FeatureStatus.Approximated, TurnedShrinkDetail);
        }

        string? deviation = !quarter && LevelInExcel(site, pieces) ? LevelLettersDetail
            : !quarter && pieces.Segments.Any(static segment => segment.Any(static run => IsLowInExcel(run.Font))) ? LowLettersDetail
            : lengths.Length > 1 && Uneven(pieces, location) ? UnevenLinesDetail
            : quarter && horizontal.Kind == HorizontalKind.CenterContinuous ? TurnedAcrossDetail
            : null;
        record.Add(Features.F_LAY_Rotation, deviation is null ? FeatureStatus.Rendered : FeatureStatus.Approximated, deviation);

        ReportAccounting(pieces, record);

        // An accounting underline lies below each line and is as long as that (measured).
        Dictionary<int, CellRule> rules = [];
        for (int line = 0; line < lengths.Length && IsAccounting(font.Underline); line++)
        {
            if (lineOf.IndexOf(line) is >= 0 and int first && lengths[line] > 0.0)
            {
                uint rgba = CellFonts.TextRgba(font, colorOverride, runColor: null);
                rules.Add(first, RuleOf(site, font, sizePt, vertical: null, new ContentBox(0.0, lengths[line]), rgba, location));
            }
        }

        List<IReadOnlyList<IrOp>> painted = Paint(pieces, shaped, placements, stretched, rules, location, record.Occasion);

        double cos = DegreeTrig.Cos(frame.Angle);
        double sin = DegreeTrig.Sin(frame.Angle);
        List<IrOp> content = [];
        int runs = 0;

        // At a right angle Excel cuts only a line that is longer than its row: the last letter of one that just fits stands a
        // little over the edge, whole, and so does what follows a line feed; and one that is centred across columns goes on over
        // the rows beside its own, unless its row is very low (measured).
        bool whole = quarter && lengths.Length == 1 && (overRows || lengths[0] <= site.HeightPt + LayoutConstants.Eps);
        IrRect? shown = site.PaintLimit is IrRect page && !whole ? OnPage(site, new IrRect(page.X, 0.0, page.W, site.HeightPt)) : site.PaintLimit;
        for (int index = 0; index < painted.Count; index++)
        {
            (double xPt, double yPt) = places[lineOf[index]];
            RotatedContent turned = RotatedRuns.Flatten(painted[index], new RotatedPlacement(cos, sin, xPt, yPt), 0.0, 0.0, _fonts, shown);
            content.AddRange(turned.Ops);
            runs += turned.Runs;
        }

        // The count is the sheet's and the cadence is the sheet's; this pass runs per page,
        // so it hands the ledger a cell reference and the ledger decides (W3017, §16).
        _rotatedRuns.Record(site.Sheet.Name, site.Cell.Ref.ToA1(), runs);

        IrRect? ink = InkOf(content);
        bool repeated = horizontal.Kind == HorizontalKind.Fill;

        IrRect allowed = TurnedRect(
            site,
            quarter ? pieces.LineCount > 1 : repeated,
            whole,
            ink ?? default,
            repeated ? Math.Max(frame.CellWidthPt, RunWidth(site.Grid, site.Cell.Ref.Col1, LastSlantedCopy(site))) : frame.CellWidthPt);
        bool fits = ink is not IrRect drawn || ContentGeometry.Fits(drawn.X, drawn.X + drawn.W, drawn.Y, drawn.Y + drawn.H, allowed);
        CellReach? reach = quarter || repeated || site.Merge is not null || lengths.Length == 0
            ? null
            : frame.Covers(places, counted, horizontal.Edge == ContentEdge.Center);
        return new CellContent(content, fits ? null : allowed, pieces.LineCount, reach) { Ink = ink };
    }

    private bool LevelInExcel(CellSite site, Pieces pieces)
    {
        int? charset = _styles.ResolveFont(site.Format.FontId).Charset;
        return pieces.Segments.Any(segment => segment.Any(run => FontCodePage.Lacks(run.Text, charset)));
    }

    // The face that shares its file with Cambria Math. Bold and italic, which have files of their own, are printed where they
    // belong, and so are the thirty other families that were tried (measured at six angles and stacked, in two sizes).
    private static bool IsLowInExcel(FontKey font) =>
        !font.Bold && !font.Italic && string.Equals(font.Family, "Cambria", StringComparison.OrdinalIgnoreCase);

    // At any angle Excel makes the letters smaller until they fit, as it does with level ones (measured). §8.7 does not.
    private static bool ShrinksInExcel(CellAlignment alignment) =>
        alignment.ShrinkToFit && !WrapApplies(alignment) && alignment.Horizontal != HorizontalAlignment.Fill;

    private bool Uneven(Pieces pieces, ReportLocation location) =>
        pieces.Lines()
            .Where(static line => line.Runs.Count > 0)
            .Select(line => line.Runs.Max(run => _fonts.ExcelOf(_fonts.Resolve(run.Font, location)).PrintedLinePx(run.SizePt)))
            .Distinct()
            .Skip(1)
            .Any();

    /// <summary>Where a turned text may stand.</summary>
    /// <param name="site">The cell.</param>
    /// <param name="ownCell">Whether it ends with its cell, or its run of cells, whatever its angle.</param>
    /// <param name="whole">Whether its row does not cut it.</param>
    /// <param name="ink">What it covers.</param>
    /// <param name="widthPt">The width of its cell, or of the columns it is centred or repeated across.</param>
    /// <returns>The rect, cell-local.</returns>
    /// <remarks>
    /// At a slant the text goes on over the cells beside it, whatever they hold, and so does a single line at a right angle.
    /// Its row cuts it, the page and a merged range to the right of its cell; one to the left does not. What the row does not
    /// cut ends with the rows of the page. Several lines at a right angle, a slanted text that is repeated (<c>fill</c>) and one
    /// in a merged range end with their cell (all measured).
    /// </remarks>
    private static IrRect TurnedRect(CellSite site, bool ownCell, bool whole, IrRect ink, double widthPt)
    {
        var cell = new IrRect(0.0, 0.0, widthPt, site.HeightPt);
        if (ownCell || site.Merge is not null)
        {
            return OnPage(site, cell);
        }

        double left = Math.Max(0.0, -ink.X);
        double right = site.WidthPt;
        for (int next = NextShown(site.Grid, site.Cell.Ref.Col1 + 1, step: 1);
            right < ink.X + ink.W && next <= CellRef.MaxColumn && site.Merges.Covering(site.Row.Index1, next) is null;
            next = NextShown(site.Grid, next + 1, step: 1))
        {
            right += ColumnWidth(site.Grid, next);
        }

        double top = whole ? Math.Min(0.0, ink.Y) : 0.0;
        double foot = whole ? Math.Max(site.HeightPt, ink.Y + ink.H) : site.HeightPt;
        return OnPage(site, new IrRect(-left, top, left + right, foot - top));
    }

    /// <summary>What a cell's paths cover, or <see langword="null"/> where there are none.</summary>
    private static IrRect? InkOf(List<IrOp> paths)
    {
        IrRect? all = null;
        foreach (IrFillPathOp path in paths.OfType<IrFillPathOp>())
        {
            if (PathBounds.TryMeasure([.. path.Path], out IrRect own))
            {
                all = all is IrRect other ? Union(other, own) : own;
            }
        }

        return all;

        static IrRect Union(IrRect one, IrRect two)
        {
            double left = Math.Min(one.X, two.X);
            double top = Math.Min(one.Y, two.Y);
            return new IrRect(left, top, Math.Max(one.X + one.W, two.X + two.W) - left, Math.Max(one.Y + one.H, two.Y + two.H) - top);
        }
    }

    /// <summary>
    /// The edge a turned line stands at along the row (§8.6 at 90 and -90 degrees): its beginning is at the foot of the cell
    /// where the text rises and at the top where it falls.
    /// </summary>
    /// <param name="vertical">The cell's vertical alignment.</param>
    /// <param name="angle">90 or -90.</param>
    /// <returns>The edge, along the text.</returns>
    private static ContentEdge EdgeAlongTheRow(VerticalAlignment vertical, int angle) => vertical switch
    {
        VerticalAlignment.Center or VerticalAlignment.Distributed => ContentEdge.Center,
        VerticalAlignment.Bottom => angle > 0 ? ContentEdge.Left : ContentEdge.Right,
        VerticalAlignment.Top => angle > 0 ? ContentEdge.Right : ContentEdge.Left,
        _ => ContentEdge.Left,
    };

    /// <summary>§8.6's stacked text: its letters one below the other, in as many columns as it has lines.</summary>
    /// <param name="site">The cell.</param>
    /// <param name="segments">What it shows, its fill already resolved.</param>
    /// <param name="display">The display they came from, for the colour.</param>
    /// <param name="alignment">The cell's alignment.</param>
    /// <param name="horizontal">The row of §8.2 that alignment took for this display's class.</param>
    /// <param name="font">The cell's font.</param>
    /// <param name="indentPt">The indent, along the letters.</param>
    /// <param name="acrossPt">The width of the columns it is centred across, or <see langword="null"/>.</param>
    /// <param name="acrossTo">The last of those, or <see langword="null"/> where it is the cell's own.</param>
    /// <param name="location">The cell.</param>
    /// <param name="record">The cell's record.</param>
    /// <returns>
    /// The content, or <see langword="null"/> when nothing was drawn: text of nothing but line feeds. It draws no op and
    /// asks its row for no height.
    /// </returns>
    private CellContent? Stacked(
        CellSite site,
        IReadOnlyList<OutSegment> segments,
        CellDisplay display,
        CellAlignment alignment,
        HorizontalRule horizontal,
        CellFont font,
        double indentPt,
        double? acrossPt,
        int? acrossTo,
        ReportLocation location,
        CellRecord record)
    {
        bool wraps = WrapApplies(alignment);

        // §8.4: an indent moves a stack along its letters, away from the edge §8.3 puts it at, and not to the side. What is
        // divided has its room without it, and without two of them where it stands at neither edge or is spread (measured).
        double pixelPt = PrintedGrid.PrinterPixelPt / site.Scale;
        double heightPx = site.HeightPt / pixelPt;
        double indentPx = indentPt / pixelPt;
        bool atAnEdge = alignment.Vertical is VerticalAlignment.Bottom or VerticalAlignment.Top;
        (List<StackedPart> parts, List<RunDecoration> decorations, List<bool> fed, double emptyPx, bool broken) =
            StackedColumns(site, segments, display, font, wraps, heightPx - ((atAnEdge ? 1 : 2) * indentPx), location);

        // §8.2–§8.4's entries and §8.6's own, before anything is placed: they are decisions this section made about this
        // cell, whether or not a glyph survived.
        Report(horizontal, alignment, indentPt > 0.0, record);
        if (wraps)
        {
            record.Add(Features.F_LAY_Wrap, FeatureStatus.Rendered);
        }

        if (broken)
        {
            ReportLineBreak(StackedText(segments), record);
        }

        ShapedVerticalText stack = _shaper.ShapeVerticalRuns(
            [.. parts.Select(static part => part.Run)],
            new VerticalStackOrigin(0.0, 0.0),
            location,
            record.Occasion);

        var columns = new StackedColumn[Math.Max(1, fed.Count)];
        Array.Fill(columns, new StackedColumn(emptyPx));

        // Of a text that does not wrap Excel counts the letters before its first line feed. The rest goes on below them, an
        // empty place for each line feed, and is cut where the cell ends (measured).
        string text = StackedText(segments).TrimEnd(' ');
        int counted = wraps ? int.MaxValue : LettersOf(string.Concat(text.TakeWhile(static unit => unit != CellLines.HardBreak)).TrimEnd(' '));
        foreach (StackedCluster cluster in stack.Clusters.Take(counted))
        {
            columns[parts[cluster.Run].Column].Add(parts[cluster.Run]);
        }

        bool otherwise = horizontal.Kind == HorizontalKind.CenterContinuous
            && !wraps
            && (columns[0].HeightPx > heightPx
                || text.Contains(CellLines.HardBreak, StringComparison.Ordinal)
                || (acrossTo is not null && text.Contains(' ', StringComparison.Ordinal)));
        record.Add(
            Features.F_LAY_Stacked,
            otherwise ? FeatureStatus.Approximated : FeatureStatus.Rendered,
            otherwise ? StackedAcrossDetail : null);
        if (ShrinksInExcel(alignment) && columns[0].HeightPx > heightPx)
        {
            record.Add(Features.F_LAY_Shrink, FeatureStatus.Approximated, TurnedShrinkDetail);
        }

        if (stack.Clusters.Count == 0)
        {
            return null;
        }

        ExcelFont excel = _fonts.ExcelOf(_fonts.Resolve(font.Key, location));
        double widthPt = acrossPt ?? site.WidthPt;
        bool fromTheRight = EastAsian.IsIn(text);
        double[] axes = Axes(
            columns, horizontal, wraps, fromTheRight, widthPt / pixelPt, CellMargins.SidePx(excel, font.SizePt * site.Scale));

        // §8.3 and §8.2 along the letters: what is justified or distributed is spread between the head of the cell and its foot,
        // each gap by the same. A column without one stands at the head under the one and in the middle under the other, and one
        // in letters that nothing is spread of at the head (all measured).
        VerticalAlignment vertical = SpreadOf(alignment.Vertical) != Spread.None && ComplexScript.IsIn(text)
            ? VerticalAlignment.Top
            : alignment.Vertical;
        HashSet<int> ends = [];
        double[] wider = new double[columns.Length];
        if (wraps && SpreadOf(vertical) is not Spread.None and var spread)
        {
            int[] gaps = GapsOf(stack, parts, columns.Length, ends);
            for (int column = 0; column < columns.Length; column++)
            {
                bool last = column == columns.Length - 1 || fed[column];
                wider[column] = gaps[column] == 0 || (spread == Spread.Justify && last)
                    ? 0.0
                    : Math.Max(0.0, heightPx - columns[column].HeightPx - (2.0 * indentPx)) / gaps[column];
            }
        }

        double[] next =
        [
            .. columns.Select((column, index) => vertical switch
            {
                VerticalAlignment.Bottom => heightPx - column.HeightPx - indentPx,
                VerticalAlignment.Center => (heightPx - column.HeightPx) / 2.0,
                VerticalAlignment.Distributed when wider[index] == 0.0 => (heightPx - column.HeightPx) / 2.0,
                _ => indentPx,
            }),
        ];

        stack = stack.MovedTo(index =>
        {
            StackedPart part = parts[stack.Clusters[index].Run];
            double topPx = next[part.Column];
            next[part.Column] += part.PitchPx + (ends.Contains(index) ? wider[part.Column] : 0.0);
            return new VerticalClusterPlace(axes[part.Column] * pixelPt, (topPx + part.AscentPx + StackedPaddingPx) * pixelPt);
        });

        // Excel strikes stacked letters through and draws no line under them, whatever kind their font asks for (measured).
        List<RunDecoration> struck = [.. decorations.Select(static asked => asked with { Underline = UnderlineKind.None })];
        IReadOnlyList<IrOp> ops = struck.Exists(static decoration => decoration.Draws)
            ? _decorator.DecorateStackRuns(stack, struck, location, record.Occasion)
            : stack.Ops;

        IrRect allowed = OnPage(site, new IrRect(0.0, 0.0, widthPt, site.HeightPt));
        bool fits = ContentGeometry.Fits(
            stack.Clusters.Min(static cluster => cluster.XPt),
            stack.Clusters.Max(static cluster => cluster.XPt + cluster.AdvancePt),
            stack.Clusters.Min(cluster => cluster.YBaselinePt - (parts[cluster.Run].AscentPx * pixelPt)),
            stack.Clusters.Max(cluster => cluster.YBaselinePt + (parts[cluster.Run].DescentPx * pixelPt)),
            allowed);
        return new CellContent(ops, fits ? null : allowed, Math.Max(1, columns.Max(static column => column.Letters)), Reach: null, acrossTo);
    }

    // How many gaps each column has, and behind which letters' places they end. Blanks side by side are one.
    private static int[] GapsOf(ShapedVerticalText stack, List<StackedPart> parts, int columns, HashSet<int> ends)
    {
        int[] gaps = new int[columns];
        for (int index = 0; index + 1 < stack.Clusters.Count; index++)
        {
            int column = parts[stack.Clusters[index].Run].Column;
            if (Blank(index) && !Blank(index + 1) && parts[stack.Clusters[index + 1].Run].Column == column)
            {
                gaps[column]++;
                ends.Add(index);
            }
        }

        return gaps;

        bool Blank(int index)
        {
            StackedCluster cluster = stack.Clusters[index];
            return parts[cluster.Run].Run.Text[cluster.TextStart] == ' ';
        }
    }

    // The first characters of a text, in as many runs as it takes.
    private static IEnumerable<StyledRun> FirstOf(IReadOnlyList<StyledRun> runs, int characters)
    {
        foreach (StyledRun run in runs)
        {
            if (characters <= 0)
            {
                yield break;
            }

            yield return characters >= run.Text.Length ? run : run with { Text = run.Text[..characters] };
            characters -= run.Text.Length;
        }
    }

    /// <summary>What a stacked number shows (§8.1).</summary>
    /// <param name="site">The cell.</param>
    /// <param name="display">What the number shows in full.</param>
    /// <param name="font">The cell's font.</param>
    /// <param name="excel">The same, as Excel measures it.</param>
    /// <param name="acrossPt">The width of the columns it is centred across, or <see langword="null"/>.</param>
    /// <param name="advancePt">The advance of a character Excel's own table does not hold.</param>
    /// <returns>What it shows in a row of this height.</returns>
    /// <remarks>
    /// Excel counts the digits as though they stood one behind the other along the row, as at 90 degrees, and across the
    /// columns that the number is centred in where it is. Under
    /// <c>General</c> a number is shortened to that count, but to nothing shorter than its shortest form: that one is cut, or
    /// divided where the cell wraps. In a format of its own it stays whole, and so it does where the cell shrinks its text.
    /// Only a row without room for one digit has a hash (measured: sixteen numbers in twenty heights, in two fonts).
    /// </remarks>
    private static IReadOnlyList<OutSegment> StackedNumber(
        CellSite site,
        CellDisplay display,
        CellFont font,
        ExcelFont excel,
        double? acrossPt,
        Func<Rune, double> advancePt)
    {
        var room = NumberRoom.Of(excel, font.Key.Italic, font.SizePt, acrossPt ?? site.HeightPt, site.Scale);
        if (site.Format.Alignment.ShrinkToFit || display.IsGeneralCharacter || room.Holds(display.Segments, 0.0, advancePt))
        {
            return display.Segments;
        }

        if (room.Characters(negative: false, advancePt) == 0)
        {
            return room.Hashes([], site.Cell.Formula is null && display.ShowsAtLeastOne, advancePt);
        }

        if (display.General is not CultureSpec culture || site.Cell.Value is not ModelValue.Number { Value: double number })
        {
            return display.Segments;
        }

        string? shown = null;
        for (int characters = room.Characters(number < 0, advancePt);
            shown is null && characters < NumberFormatLimits.GeneralCharacterBudget;
            characters++)
        {
            shown = NumberFormatEngine.ShortenGeneral(number, culture, characters);
        }

        return shown is null ? display.Segments : [new OutText(shown)];
    }

    // The text of a stack as runs that each stand in one column: divided by the height of the cell where it wraps, else in
    // one column, in which a line feed takes the place of a letter (measured). Fed is a column that a line feed ends.
    private (List<StackedPart> Parts, List<RunDecoration> Decorations, List<bool> Fed, double EmptyPx, bool Broken) StackedColumns(
        CellSite site,
        IReadOnlyList<OutSegment> segments,
        CellDisplay display,
        CellFont font,
        bool wraps,
        double roomPx,
        ReportLocation location)
    {
        RichText? rich = RichRuns(segments, site.Cell.Value, display);
        List<StyledRun> runs = rich is null
            ? [CellFonts.Run(StackedText(segments), font, display.ColorOverride, props: null)]
            : [.. rich.Runs.Select(run => CellFonts.Run(run.Text, font, display.ColorOverride, run.Props))];
        RunDecoration[] asked = rich is null
            ? [CellFonts.Decoration(font, props: null)]
            : [.. rich.Runs.Select(run => CellFonts.Decoration(font, run.Props))];
        if (!wraps)
        {
            runs = [.. runs.Select(static run => run with { Text = run.Text.Replace(CellLines.HardBreak, ' ') })];
        }

        var fonts = new Dictionary<(FontKey Font, NumberKey SizePt, UnderlineKind Underline), StackedPart>();
        LineFill? fill = wraps
            ? new LineFill(
                roomPx,
                part => part.Sum(run => LettersOf(run.Text) * (double)Measured(run).PitchPx),
                Cell: true)
            : null;
        List<List<StyledRun>> lines =
            CellLines.Lines(runs, fill, LineShare.None, out bool broken, out List<List<int>> sources, out List<StyledRun?> feeds);

        List<StackedPart> parts = [];
        List<RunDecoration> decorations = [];
        for (int line = 0; line < lines.Count; line++)
        {
            // The spaces a column ends in take no place (measured).
            List<StyledRun> own = WithoutLastSpaces(lines[line]);
            for (int run = 0; run < own.Count; run++)
            {
                if (own[run].Text.Length > 0)
                {
                    parts.Add(Measured(own[run]) with { Run = own[run], Column = line });
                    decorations.Add(asked[sources[line][run]]);
                }
            }
        }

        // A column without a letter, between two line feeds, is as wide as one in the font of the cell (measured).
        double emptyPx = Measured(CellFonts.Run(string.Empty, font, display.ColorOverride, props: null)).WidthPx;
        return (parts, decorations, [.. feeds.Select(static feed => feed is not null)], emptyPx, broken);

        StackedPart Measured(StyledRun run)
        {
            if (!fonts.TryGetValue((run.Font, run.SizePt, run.Underline), out StackedPart? part))
            {
                ExcelFont excel = _fonts.ExcelOf(_fonts.Resolve(run.Font, location));
                double printedPt = run.SizePt * site.Scale;
                double em = ExcelFont.EmPx(printedPt, PrintedGrid.PrinterDpi);

                // An accounting underline is not drawn below stacked letters, but its room is kept below each of them, and beside
                // their column (measured).
                int room = excel.PrintedUnderlinePx(printedPt, run.Underline);
                part = new StackedPart(
                    run, 0, excel.PrintedLinePx(printedPt) + room, (site.Scale * excel.PrintedLinePx(run.SizePt)) + room, excel.Ascent * em, excel.Descent * em, room);
                fonts.Add((run.Font, run.SizePt, run.Underline), part);
            }

            return part;
        }
    }

    /// <summary>How many letters a text has that is stacked: a line feed is one of them (measured).</summary>
    internal static int LettersOf(string text) => new StringInfo(text).LengthInTextElements;

    private static List<StyledRun> WithoutLastSpaces(List<StyledRun> line)
    {
        List<StyledRun> kept = [.. line];
        for (int run = kept.Count - 1; run >= 0; run--)
        {
            kept[run] = kept[run] with { Text = kept[run].Text.TrimEnd(' ') };
            if (kept[run].Text.Length > 0)
            {
                break;
            }
        }

        return kept;
    }

    // The line in the middle of each column. They stand beside each other from the left, the first line first, and where the
    // alignment is justified or distributed from one edge to the other. East Asian text is read from the right: its first
    // column stands where the last one would. Distributed, that is beside the left edge, and the others go from there to the
    // left, as far apart as they would be in the cell, which cuts them (all measured).
    private static double[] Axes(
        StackedColumn[] columns, HorizontalRule horizontal, bool wraps, bool fromTheRight, double widthPx, int sidePx)
    {
        double[] widths = [.. columns.Select(static column => column.WidthPx)];
        double block = widths.Sum();
        double nearest = sidePx + 2.0;
        double furthest = widthPx - (sidePx - 2.0) - block;
        double gap = 0.0;
        double left = horizontal.Edge switch
        {
            ContentEdge.Left => nearest,
            ContentEdge.Center => (nearest + furthest) / 2.0,
            _ => furthest,
        };
        if (wraps && horizontal.Spread != Spread.None && columns.Length > 1)
        {
            left = nearest;
            gap = Math.Max(0.0, (furthest - nearest) / (columns.Length - 1));
        }

        double right = (horizontal.Spread == Spread.Justify ? furthest : left) + block;
        double[] axes = new double[columns.Length];
        for (int column = 0; column < columns.Length; column++)
        {
            axes[column] = fromTheRight ? right - (widths[column] / 2.0) : left + (widths[column] / 2.0);
            left += widths[column] + gap;
            right -= widths[column] + gap;
        }

        return axes;
    }

    /// <summary>A stretch of stacked letters of one format, all in one column.</summary>
    /// <param name="Run">The letters.</param>
    /// <param name="Column">The column.</param>
    /// <param name="PitchPx">How far two of them are apart, in pixels of the printer: a line of their font at the size it is printed in.</param>
    /// <param name="WidthPx">How wide their column is: a line of their font at 100 %, scaled, as turned lines stand apart (measured).</param>
    /// <param name="AscentPx">Their font's ascent.</param>
    /// <param name="DescentPx">Its descent.</param>
    /// <param name="RoomPx">The room of an accounting underline, which the pitch and the width hold.</param>
    private sealed record StackedPart(StyledRun Run, int Column, int PitchPx, double WidthPx, double AscentPx, double DescentPx, int RoomPx);

    /// <summary>What the letters of one column take.</summary>
    /// <param name="emptyPx">How wide a column without a letter is.</param>
    private struct StackedColumn(double emptyPx)
    {
        private double _headPx;
        private double _lastPx;
        private int _pitchPx;
        private double _widthPx;

        internal int Letters { get; private set; }

        internal readonly double WidthPx => Letters == 0 ? emptyPx : _widthPx;

        // From the top of the first letter's place to the foot of the last one's.
        internal readonly double HeightPx => _headPx + _lastPx;

        internal void Add(StackedPart part)
        {
            Letters++;
            _widthPx = Math.Max(_widthPx, part.WidthPx);
            _headPx += _lastPx == 0.0 ? 0.0 : _pitchPx;
            _pitchPx = part.PitchPx;
            _lastPx = part.AscentPx + part.DescentPx + part.RoomPx + (2 * StackedPaddingPx);
        }
    }
}
