using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §5 — one sheet's <c>Rendlio.Model.PrintSettings</c> resolved into the
/// <see cref="ResolvedPageSetup"/> the rest of the front reads: §5.1's paper table, §5.2's
/// orientation, §5.3 step 1's fixed scale, §5.4's margins, and §5.5's dispositions.
/// </summary>
/// <remarks>
/// <para>
/// <b>The carrier is read here and nowhere else.</b> <c>PrintSettings</c> is raw by design ("no unit
/// conversion, no clamping, no enum mapping"), so every default, clamp, table lookup and unit
/// conversion happens in this one place and every warning they justify is raised here, at the moment
/// of the decision (FS-00 §3 R2). <see cref="ResolvedPageSetup"/>'s own remarks are the other half
/// of that contract: nothing downstream re-reads the carrier, so nothing downstream can reach a
/// different answer than §5 did.
/// </para>
/// <para>
/// <b>§5.3's fit branch is a seam, and the seam is <see cref="ResolvedPageSetup.FitToWidth"/>.</b>
/// This resolver implements step 1 only — the fixed-scale branch, which §5.3 ends with "Done." —
/// because steps 5 and 6 search against §6.3's strip and band counters, which need the grid and the
/// print area that pagination owns. In fit mode the resolver settles the two targets (step 2's
/// defaults applied, <c>0</c> keeping its stated meaning) and leaves
/// <see cref="ResolvedPageSetup.ScalePercent"/> at <b>100</b>, which is not a placeholder: it is what
/// §5.3's own search yields before any axis constrains it — step 5 gives <c>sX = 100</c> for
/// <c>fw = 0</c>, step 6 the same for <c>fh = 0</c>, and step 2 makes <c>s = 100</c> when both are
/// zero. So the invariant a fit-mode sibling slots into is:
/// <b><see cref="ResolvedPageSetup.ScalePercent"/> is final if and only if
/// <see cref="ResolvedPageSetup.FitToWidth"/> is <see langword="null"/></b>, and the sibling narrows
/// it with a <c>with</c> expression rather than reshaping anything here.
/// </para>
/// <para>
/// <b>§10's silence is implemented by omission, and deliberately so.</b> Frozen and split panes,
/// selection, <c>zoomScale*</c>, <c>topLeftCell</c>, the view type, <c>sheetView/@showGridLines</c>,
/// <c>sheetPr/@tabColor</c> and <c>printerSettings*.bin</c> have zero print semantics, so §10 asks
/// for "no feature occurrence and no warning". Nothing in this file reads any of them — most never
/// reach the model at all — and the way to keep it that way is a test over a workbook that states
/// them, which is what <c>LAY/paper-orientation</c> carries.
/// </para>
/// <para>
/// <b>§10's one exception is <see cref="ReportBackground"/>.</b> The sheet background
/// (<c>picture</c>) is not printed by Excel either, so §10 asks for <c>W3015</c> (info) and one
/// <c>F-LAY-background</c> occurrence rather than silence. Its input is
/// <c>Rendlio.Model.SheetDetections.Background</c>, which FS-01 §3's <c>picture</c> row sets — the
/// fact this resolver keys on, and the reason the branch is reachable at all. It is called from
/// <see cref="Resolve"/> rather than from <see cref="ReportDispositions"/>, because a sheet may
/// state a background and no <c>pageSetup</c> whatever and still owe the entry.
/// </para>
/// </remarks>
internal static class PageSetupResolver
{
    /// <summary>
    /// §5.4's Normal preset for <c>@left</c>/<c>@right</c>: 0.7″, <b>50.4 pt</b>.
    /// </summary>
    /// <remarks>
    /// In points rather than inches-times-72, because §5.4 states the preset in both units and the
    /// two spellings are not interchangeable in binary floating point — <c>0.3 * 72</c> is not the
    /// <see cref="double"/> nearest 21.6. Writing FS-03's own point figures keeps the preset digit
    /// for digit what the document publishes, and leaves the <c>× 72</c> where §5.4 puts it: on the
    /// inches a file actually states. <c>LayoutPresetTests</c> pins both spellings against each other.
    /// </remarks>
    internal const double NormalLeftRightPt = 50.4;

    /// <summary>§5.4's Normal preset for <c>@top</c>/<c>@bottom</c>: 0.75″, <b>54 pt</b>.</summary>
    internal const double NormalTopBottomPt = 54.0;

    /// <summary>§5.4's Normal preset for <c>@header</c>/<c>@footer</c>: 0.3″, <b>21.6 pt</b>.</summary>
    internal const double NormalHeaderFooterPt = 21.6;

    /// <summary>§5.3 step 1's lower clamp bound.</summary>
    internal const int MinScalePercent = 10;

    /// <summary>§5.3 step 1's upper clamp bound.</summary>
    internal const int MaxScalePercent = 400;

    /// <summary>§5.3 step 1's default for an absent <c>@scale</c>, and the fit search's own ceiling.</summary>
    internal const int DefaultScalePercent = 100;

    /// <summary>§5.3 step 2's default for an absent <c>@fitToWidth</c>/<c>@fitToHeight</c>.</summary>
    internal const int DefaultFitTarget = 1;

    /// <summary>
    /// The schema's default for an absent <c>@firstPageNumber</c>. §11.3 states what the attribute
    /// does and no default for it; <c>1</c> is <c>CT_PageSetup</c>'s own, and it is inert either way
    /// while <c>@useFirstPageNumber</c> is clear.
    /// </summary>
    internal const int DefaultFirstPageNumber = 1;

    /// <summary>The detail an <c>F-LAY-paper</c> occurrence carries when §5.1 substituted Letter.</summary>
    internal const string UnknownPaperSizeDetail =
        "pageSetup/@paperSize names no size FS-03 §5.1 tabulates and the sheet states no explicit "
        + "paperWidth/paperHeight; Letter substituted";

    /// <summary>The detail an <c>F-LAY-scale</c> occurrence carries when §5.3 step 1 clamped.</summary>
    internal const string ScaleClampedDetail =
        "pageSetup/@scale is outside FS-03 §5.3's 10-400 range and was clamped; the sheet renders at "
        + "the clamped percentage";

    /// <summary>The detail an <c>F-LAY-bw-draft</c> occurrence carries (§5.5, OPEN-19).</summary>
    internal const string BlackAndWhiteOrDraftDetail =
        "pageSetup/@blackAndWhite and @draft are honoured from M5; the page is drawn in full colour "
        + "with its drawings until then";

    /// <summary>The detail of an <c>F-LAY-comments-print</c> occurrence for a value the schema does not have (§5.5).</summary>
    internal const string CellCommentsDetail =
        "pageSetup/@cellComments states a value that is none of none, atEnd and asDisplayed; no note is printed";

    /// <summary>The detail for a threaded comment at the end of the sheet (§16.1).</summary>
    internal const string ThreadedCommentDetail =
        "A threaded comment is not printed. At the end of the sheet Excel prints those of the cells it prints, with the names "
        + "of their writers and the local time of every answer (FS-03 §16.1)";

    /// <summary>The detail for a note whose box does not say where it stands (§16.2).</summary>
    internal const string NoteWithoutPlaceDetail =
        "A note is shown on the sheet and its box states no place (x:Anchor); it is not printed";

    /// <summary>The opening of the detail for a note whose box states something that is not drawn (§16.2).</summary>
    internal const string NoteBoxDetail = "The box of a note is printed without what it states here (FS-03 §16.2): ";

    /// <summary>The detail an <c>F-LAY-background</c> occurrence carries (§10).</summary>
    internal const string BackgroundImageDetail =
        "The sheet declares a background image (the picture element, FS-01 §3). Excel never prints "
        + "a sheet background, so nothing that would have printed is missing; the entry is here "
        + "because FS-03 §10 asks for the detection to be visible rather than silent.";

    /// <summary><c>@orientation</c>'s one value §5.2 swaps for.</summary>
    private const string LandscapeOrientation = "landscape";

    /// <summary><c>@errors</c>' three non-default values (§5.5).</summary>
    private const string ErrorsBlank = "blank";

    private const string ErrorsDash = "dash";

    private const string ErrorsNotAvailable = "NA";

    /// <summary><c>@pageOrder</c>'s one non-default value (§6.4).</summary>
    private const string OverThenDownOrder = "overThenDown";

    /// <summary><c>@cellComments</c>' value that asks for nothing (§5.5).</summary>
    private const string CellCommentsNone = "none";

    /// <summary>The two options W3018's <c>{option}</c> hole names, spelled as the schema spells them.</summary>
    private const string BlackAndWhiteOption = "blackAndWhite";

    private const string DraftOption = "draft";

    /// <summary>Resolves one sheet's page setup (FS-03 §5).</summary>
    /// <param name="sheet">The sheet, whose <c>Print</c> carrier is the whole input.</param>
    /// <param name="report">
    /// The run accumulator. Every §5 decision that deviates from the file is written to it here, at
    /// the moment it is made.
    /// </param>
    /// <param name="defaultPaper">
    /// FS-10 §2's <c>--default-paper</c>: what the sheet prints on when it names no paper (§5.1). A
    /// diagnose has no pages and leaves it alone.
    /// </param>
    /// <returns>The resolved page setup.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> or <paramref name="report"/> is null.</exception>
    internal static ResolvedPageSetup Resolve(
        Sheet sheet,
        ReportBuilder report,
        DefaultPaper defaultPaper = DefaultPaper.Letter)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(report);

        PrintSettings? print = sheet.Print;
        PageSetup? setup = print?.PageSetup;
        bool chartsheet = sheet.Kind == SheetKind.Chartsheet;
        var location = ReportLocation.ForSheet(sheet.Name);

        // CT_Chartsheet has no printOptions: no centering, no gridlines, no headings band (§4.3).
        PrintOptions? options = chartsheet ? null : print?.PrintOptions;

        // §5.1 then §5.2, in that order: the swap is stated against "the resolved paper size", so it
        // applies to an explicit paperWidth/paperHeight pair exactly as it does to a table row.
        // A chartsheet with no pageSetup at all is landscape (§5.2).
        PaperSize paper = ResolvePaper(setup, defaultPaper, report, location);
        bool landscape = (chartsheet && setup is null)
            || string.Equals(setup?.Orientation, LandscapeOrientation, StringComparison.Ordinal);
        if (landscape)
        {
            paper = paper.Swapped();
        }

        // §5.3 has no input on a chartsheet: CT_CsPageSetup states no scale and no fit, and Excel prints
        // the chart at the size its anchor states even where a file adds a scale (§4.3).
        (int scalePercent, int? fitToWidth, int? fitToHeight) = chartsheet
            ? (DefaultScalePercent, null, null)
            : ResolveScale(print, setup, report, location);

        // §5.4 always applies — a sheet with no pageMargins takes the Normal preset — so the
        // occurrence is unconditional, the same reading §5.1's is: every printed page has margins,
        // and a `rendered` entry is what says which rule produced them. FS-09 §3 keeps these out of a
        // convert-mode report, so they cost nothing there and answer the question in diagnose mode.
        report.Add(Features.F_LAY_Margins, FeatureStatus.Rendered, location);

        ReportDispositions(sheet, report, location);
        ReportBackground(sheet.Detections, report, location);

        return new ResolvedPageSetup(
            paper.WidthPt,
            paper.HeightPt,
            landscape,
            scalePercent,
            fitToWidth,
            fitToHeight,
            ResolveMargins(print?.PageMargins),
            options?.HorizontalCentered ?? false,
            options?.VerticalCentered ?? false,
            ResolvePageOrder(setup),
            options?.Gridlines ?? false,
            options?.Headings ?? false,
            ResolveErrorDisplay(setup),
            setup?.FirstPageNumber ?? DefaultFirstPageNumber,
            setup?.UseFirstPageNumber ?? false,
            ResolveHeaderFooter(print?.HeaderFooter));
    }

    /// <summary>§5.1's paper size, portrait, before §5.2's swap.</summary>
    /// <param name="setup">The <c>pageSetup</c> carrier, or null.</param>
    /// <param name="defaultPaper">What a sheet that names no paper prints on.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">The sheet, for the entries this may raise.</param>
    /// <returns>The size in points.</returns>
    private static PaperSize ResolvePaper(
        PageSetup? setup,
        DefaultPaper defaultPaper,
        ReportBuilder report,
        ReportLocation location)
    {
        // "If @paperWidth/@paperHeight are BOTH present … they override the code." A pair that is
        // half-stated or not a readable ST_PositiveUniversalMeasure reads as not stated at all and
        // the code governs — OPEN-16's implemented fallback, which needs no code of its own because
        // it leaves the sheet in exactly the state §5.1's "unknown code without explicit dimensions"
        // branch already describes. So does a sheet of paper no PDF can have (FS-08 §7: 1 pt to 14400 pt).
        if (UniversalMeasure.TryReadPoints(setup?.PaperWidth, out double width)
            && UniversalMeasure.TryReadPoints(setup?.PaperHeight, out double height)
            && Math.Min(width, height) >= IrValidator.MinPageSidePt
            && Math.Max(width, height) <= IrValidator.MaxPageSidePt)
        {
            report.Add(Features.F_LAY_Paper, FeatureStatus.Rendered, location);
            return new PaperSize(width, height);
        }

        // "A sheet names no paper" (§5.1): no element, no attribute, or code 0. Nothing is approximated
        // there: the run says what such a sheet prints on, as the printer does in Excel.
        int code = setup?.PaperSize ?? PaperSizes.NoPaperCode;
        if (code == PaperSizes.NoPaperCode)
        {
            report.Add(Features.F_LAY_Paper, FeatureStatus.Rendered, location);
            return PaperSizes.Of(defaultPaper);
        }

        if (PaperSizes.TryGet(code, out PaperSize size))
        {
            report.Add(Features.F_LAY_Paper, FeatureStatus.Rendered, location);
            return size;
        }

        Warn(report, LayoutWarnings.UnknownPaperSize, [code], location);
        report.Add(Features.F_LAY_Paper, FeatureStatus.Approximated, location, UnknownPaperSizeDetail);
        return PaperSizes.Letter;
    }

    /// <summary>§5.3 step 1's fixed scale, or fit mode's two targets.</summary>
    /// <param name="print">The sheet's print carrier, which is where <c>@fitToPage</c> lives.</param>
    /// <param name="setup">The <c>pageSetup</c> carrier, or null.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">The sheet, for the entries this may raise.</param>
    /// <returns>The percent, and the two fit targets — both null outside fit mode.</returns>
    private static (int Percent, int? FitToWidth, int? FitToHeight) ResolveScale(
        PrintSettings? print,
        PageSetup? setup,
        ReportBuilder report,
        ReportLocation location)
    {
        if (print?.FitToPage == true)
        {
            // Steps 2–7. @scale has no meaning at all on this branch — step 1 is the only step that
            // reads it — so no clamp runs, no W3002 is raised, and no F-LAY-scale occurrence is
            // recorded: fit mode's own id is F-LAY-fit and it belongs to the child that searches.
            return (
                DefaultScalePercent,
                setup?.FitToWidth ?? DefaultFitTarget,
                setup?.FitToHeight ?? DefaultFitTarget);
        }

        int stated = setup?.Scale ?? DefaultScalePercent;
        int clamped = StatedScalePercent(print);
        if (clamped == stated)
        {
            report.Add(Features.F_LAY_Scale, FeatureStatus.Rendered, location);
        }
        else
        {
            Warn(report, LayoutWarnings.ScaleClamped, [stated, clamped], location);
            report.Add(Features.F_LAY_Scale, FeatureStatus.Approximated, location, ScaleClampedDetail);
        }

        return (clamped, null, null);
    }

    /// <summary>§5.3 step 1's fixed scale, as far as it is known before the sheet is paginated.</summary>
    /// <param name="print">The sheet's print carrier, or null.</param>
    /// <returns>The percent, within its bounds; 100 for a sheet in fit mode, whose scale is searched for.</returns>
    internal static int StatedScalePercent(PrintSettings? print) => print?.FitToPage == true
        ? DefaultScalePercent
        : Math.Clamp(print?.PageSetup?.Scale ?? DefaultScalePercent, MinScalePercent, MaxScalePercent);

    /// <summary>§5.4's margins and header/footer offsets, in points.</summary>
    /// <param name="margins">The <c>pageMargins</c> carrier, or null.</param>
    /// <returns>The six values.</returns>
    private static MarginsPt ResolveMargins(PageMargins? margins) => new(
        Points(margins?.Left, NormalLeftRightPt),
        Points(margins?.Right, NormalLeftRightPt),
        Points(margins?.Top, NormalTopBottomPt),
        Points(margins?.Bottom, NormalTopBottomPt),
        Points(margins?.Header, NormalHeaderFooterPt),
        Points(margins?.Footer, NormalHeaderFooterPt));

    /// <summary>One margin: §5.4's inches × 72, or its Normal preset where the file states nothing.</summary>
    /// <param name="inches">The stated value in inches, or null.</param>
    /// <param name="presetPt">The Normal preset for this margin, in points.</param>
    /// <returns>The margin in points.</returns>
    /// <remarks>
    /// Per <em>attribute</em> rather than per element. §5.4 keys the preset on the element ("if the
    /// element is absent"), and states nothing for a <c>pageMargins</c> present with only some of its
    /// six attributes — which is out of contract anyway, each one being individually required — so
    /// this is <b>OPEN-18</b>'s implemented reading. A margin wider than the largest sheet of paper leaves
    /// nothing of any sheet, however much wider it is, so it is held to that: Excel keeps a stated
    /// <c>1e300</c> (measured 2026-12-30), and the page would carry the number of three hundred digits.
    /// </remarks>
    private static double Points(double? inches, double presetPt) =>
        inches is { } stated
            ? Math.Clamp(stated * PaperSizes.PointsPerInch, -IrValidator.MaxPageSidePt, IrValidator.MaxPageSidePt)
            : presetPt;

    /// <summary>§5.5's <c>@errors</c> row.</summary>
    /// <param name="setup">The <c>pageSetup</c> carrier, or null.</param>
    /// <returns>What an error cell prints as.</returns>
    /// <remarks>
    /// Resolved and carried, and <b>no occurrence is recorded here</b>: an occurrence of
    /// <c>F-LAY-print-errors</c> is an error cell displayed under this rule, and this stage never
    /// sees a cell. The application point is the §8 cell-content child, which has one.
    /// </remarks>
    private static ErrorDisplay ResolveErrorDisplay(PageSetup? setup) => setup?.Errors switch
    {
        ErrorsBlank => ErrorDisplay.Blank,
        ErrorsDash => ErrorDisplay.Dash,
        ErrorsNotAvailable => ErrorDisplay.NA,

        // `displayed`, absent, and anything outside the set. The last of those is OPEN-17's
        // implemented fallback: the schema's own default, which is also the value that changes
        // nothing about what the cell shows.
        _ => ErrorDisplay.Displayed,
    };

    /// <summary>§6.4's <c>@pageOrder</c>, carried for the pagination child.</summary>
    /// <param name="setup">The <c>pageSetup</c> carrier, or null.</param>
    /// <returns>The emission order.</returns>
    private static PageOrder ResolvePageOrder(PageSetup? setup) =>
        string.Equals(setup?.PageOrder, OverThenDownOrder, StringComparison.Ordinal)
            ? PageOrder.OverThenDown
            : PageOrder.DownThenOver;

    /// <summary>§11.1's ten header/footer facts, with §11.1's defaults applied.</summary>
    /// <param name="headerFooter">The <c>headerFooter</c> carrier, or null.</param>
    /// <returns>The spec, never null.</returns>
    private static HeaderFooterSpec ResolveHeaderFooter(HeaderFooter? headerFooter) =>
        headerFooter is null
            ? HeaderFooterSpec.Defaults
            : new HeaderFooterSpec(
                headerFooter.OddHeader ?? string.Empty,
                headerFooter.OddFooter ?? string.Empty,
                headerFooter.EvenHeader ?? string.Empty,
                headerFooter.EvenFooter ?? string.Empty,
                headerFooter.FirstHeader ?? string.Empty,
                headerFooter.FirstFooter ?? string.Empty,
                headerFooter.DifferentFirst ?? false,
                headerFooter.DifferentOddEven ?? false,
                headerFooter.ScaleWithDoc ?? true,
                headerFooter.AlignWithMargins ?? true);

    /// <summary>§5.5's two reporting rows: <c>@blackAndWhite</c>/<c>@draft</c>, and <c>@cellComments</c>.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">The sheet.</param>
    /// <remarks>
    /// <para>
    /// The other §5.5 rows produce nothing here. <c>@firstPageNumber</c>, <c>@useFirstPageNumber</c>,
    /// <c>@pageOrder</c>, the two centering flags, <c>@gridLines</c>, <c>@headings</c> and
    /// <c>@errors</c> are <em>carried</em> into <see cref="ResolvedPageSetup"/> for the children that
    /// own them, and each of those children raises what its own section states.
    /// </para>
    /// <para>
    /// <c>@horizontalDpi</c>, <c>@verticalDpi</c>, <c>@copies</c> and <c>@usePrinterDefaults</c>
    /// produce nothing anywhere: §5.5 says "ignored silently", and FS-01 §4.10 does not even carry
    /// them, so the silence is structural rather than a branch that could rot.
    /// </para>
    /// </remarks>
    private static void ReportDispositions(Sheet sheet, ReportBuilder report, ReportLocation location)
    {
        PageSetup? setup = sheet.Print?.PageSetup;
        if (setup is null)
        {
            return;
        }

        // One warning and one occurrence per option, because §5.5's template has a {option} hole
        // and a sheet may set both. The occurrences aggregate onto one entry with count 2, which is
        // what FS-09 §6's aggregation is for.
        if (setup.BlackAndWhite == true)
        {
            ReportIgnoredPrintOption(BlackAndWhiteOption, report, location);
        }

        if (setup.Draft == true)
        {
            ReportIgnoredPrintOption(DraftOption, report, location);
        }

        ReportNotes(sheet, setup, report, location);
    }

    /// <summary>
    /// §16: what is not printed of the notes the sheet asks for, or not as in Excel. One warning for the sheet and one
    /// occurrence for each note; nothing where they all are, which the pages themselves record.
    /// </summary>
    private static void ReportNotes(Sheet sheet, PageSetup setup, ReportBuilder report, ReportLocation location)
    {
        bool whole = true;
        if (setup is { Notes: NotePrinting.None, CellComments: not (null or CellCommentsNone) })
        {
            Say(FeatureStatus.Unsupported, location, CellCommentsDetail);
        }

        foreach (SheetNote note in sheet.Notes)
        {
            var cell = ReportLocation.ForCell(sheet.Name, note.Cell.ToA1());
            if (note.IsThreaded)
            {
                // On the sheet itself Excel never shows one, so there nothing is missing.
                if (setup.Notes == NotePrinting.AtEnd)
                {
                    Say(FeatureStatus.Unsupported, cell, ThreadedCommentDetail);
                }
            }
            else if (setup is { Notes: NotePrinting.AsDisplayed, Draft: not true } && note.Box is { Printed: true } box)
            {
                if (box.Anchor is null)
                {
                    Say(FeatureStatus.Unsupported, cell, NoteWithoutPlaceDetail);
                }
                else if (box.Constructs.Count > 0)
                {
                    Say(FeatureStatus.Approximated, cell, NoteBoxDetail + string.Join(", ", box.Constructs));
                }
            }
        }

        if (!whole)
        {
            Warn(report, LayoutWarnings.CellCommentsNotSupported, [setup.CellComments], location);
        }

        void Say(FeatureStatus status, ReportLocation where, string detail)
        {
            whole = false;
            report.Add(Features.F_LAY_CommentsPrint, status, where, detail);
        }
    }

    /// <summary>§10's one exception: the sheet background image.</summary>
    /// <param name="detections">What FS-01 §4.9 found on the sheet.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">The sheet.</param>
    /// <remarks>
    /// <para>
    /// <b>Once per sheet, because the fact is a flag.</b> §10 says "emit <c>W3015</c> info once",
    /// and <c>CT_Worksheet</c> admits at most one <c>picture</c> anyway — so the cadence is a
    /// property of the input rather than of a counter kept here. A sheet that states the element
    /// twice is schema-invalid and FS-01's reader records the same single fact for it.
    /// </para>
    /// <para>
    /// <b><see cref="FeatureStatus.Skipped"/>, which §10 states.</b> FS-09 §3 defines that status
    /// as "present but intentionally outside conversion semantics (not a fidelity gap)", and a
    /// background is exactly that: Excel does not print one either, so the page Rendlio Sheets
    /// draws is the page Excel draws. <c>unsupported</c> would claim a gap that does not exist and
    /// would cost the run exit 2 (FS-10 §4) for a construct that changes nothing.
    /// </para>
    /// </remarks>
    private static void ReportBackground(
        SheetDetections detections,
        ReportBuilder report,
        ReportLocation location)
    {
        if (!detections.Background)
        {
            return;
        }

        Warn(report, LayoutWarnings.BackgroundImageNotPrinted, [], location);
        report.Add(Features.F_LAY_Background, FeatureStatus.Skipped, location, BackgroundImageDetail);
    }

    /// <summary>One <c>@blackAndWhite</c>/<c>@draft</c> row (§5.5, OPEN-19).</summary>
    /// <param name="option">The attribute's name, which is W3018's <c>{option}</c>.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">The sheet.</param>
    /// <remarks>
    /// <see cref="FeatureStatus.Approximated"/> rather than <see cref="FeatureStatus.Unsupported"/>,
    /// which is <b>OPEN-19</b>'s implemented reading and the one FS-09 §3's definition fits: the page
    /// <em>is</em> rendered, in colour and with its drawings, where the file asked for grayscale or a
    /// draft — "rendered, but a documented deviation applies". §5.5 names <c>unsupported</c> outright
    /// in the row above this one and names no status here, and gives W3018 <c>info</c> where the
    /// comments row takes <c>warn</c>; both asymmetries point the same way.
    /// </remarks>
    private static void ReportIgnoredPrintOption(string option, ReportBuilder report, ReportLocation location)
    {
        Warn(report, LayoutWarnings.PrintOptionIgnored, [option], location);
        report.Add(Features.F_LAY_BwDraft, FeatureStatus.Approximated, location, BlackAndWhiteOrDraftDetail);
    }

    /// <summary>Raises a W3xxx at the severity FS-03's own table assigns it.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="code">The code.</param>
    /// <param name="messageArgs">The template's arguments, in FS order.</param>
    /// <param name="location">The sheet.</param>
    private static void Warn(
        ReportBuilder report,
        string code,
        IReadOnlyList<object?> messageArgs,
        ReportLocation location) =>
        report.Warn(code, LayoutWarnings.Severity(code), messageArgs, location);
}
