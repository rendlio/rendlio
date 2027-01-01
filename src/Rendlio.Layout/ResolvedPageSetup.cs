namespace Rendlio.Layout;

/// <summary>
/// The order pages are emitted in within one print-area range (FS-03 §13, §6.4;
/// <c>pageSetup/@pageOrder</c>).
/// </summary>
public enum PageOrder
{
    /// <summary>
    /// <c>downThenOver</c> — the schema's and §6.4's default: <c>for j in colStrips: for i in
    /// rowBands: emit(i,j)</c>, so the whole first strip prints top-to-bottom before the next strip
    /// starts. First member, so <see langword="default"/> is the format's default.
    /// </summary>
    DownThenOver,

    /// <summary><c>overThenDown</c> — <c>for i in rowBands: for j in colStrips: emit(i,j)</c>.</summary>
    OverThenDown,
}

/// <summary>
/// What an error cell prints as (FS-03 §13, §5.5's <c>pageSetup/@errors</c> row).
/// </summary>
/// <remarks>
/// The four members are the four <c>ST_PrintError</c> values, and §5.5 gives each its display text.
/// The substitution is a display decision, not a value one: the cell's FS-02 string is unchanged and
/// FS-02 §13's canonical error literals are what <see cref="Displayed"/> shows.
/// </remarks>
public enum ErrorDisplay
{
    /// <summary>
    /// <c>displayed</c> — the schema's default: FS-02's string as-is. First member, so
    /// <see langword="default"/> is the format's default.
    /// </summary>
    Displayed,

    /// <summary><c>blank</c> — empty.</summary>
    Blank,

    /// <summary><c>dash</c> — the two characters <c>--</c>.</summary>
    Dash,

    /// <summary><c>NA</c> — the five characters <c>#N/A</c>.</summary>
    NA,
}

/// <summary>
/// A page's four margins and its two header/footer band offsets, in <b>points</b> (FS-03 §13, §5.4).
/// </summary>
/// <remarks>
/// The conversion from the file's inches happened on the way in: §5.4's <c>× 72</c>, and §5.4's
/// Normal preset where <c>pageMargins</c> stated nothing. <c>Rendlio.Model.PageMargins</c> is "the
/// one place in the model that is not in points" precisely so that this conversion and that preset
/// live here, in FS-03, rather than in two modules.
/// </remarks>
/// <param name="Left">Left margin. §5.4: the printable body starts at <c>x = Left</c>.</param>
/// <param name="Right">Right margin. The body ends at <c>x = PaperWPt − Right</c>.</param>
/// <param name="Top">Top margin. The body starts at <c>y = Top</c>.</param>
/// <param name="Bottom">Bottom margin. The body ends at <c>y = PaperHPt − Bottom</c>.</param>
/// <param name="Header">
/// Distance from the page top to the <b>top</b> edge of the header block, where its lines stack
/// downward. §5.4: the body does not move for it, so a <c>Header</c> at or past
/// <paramref name="Top"/> lets the header overlap body content — both are rendered and no warning is
/// raised, because that is what the format means.
/// </param>
/// <param name="Footer">
/// Distance from the page bottom to the <b>bottom</b> edge of the footer block, whose lines stack
/// upward (§5.4).
/// </param>
public sealed record MarginsPt(
    double Left,
    double Right,
    double Top,
    double Bottom,
    double Header,
    double Footer);

/// <summary>
/// One sheet's print model after FS-03 §5 has resolved it — the single input pagination (§6),
/// gridlines (§7), centering (§6.5) and headers/footers (§11) read (FS-03 §13).
/// </summary>
/// <remarks>
/// <para>
/// <b>Resolved means every default, clamp, table lookup and unit conversion has already happened</b>,
/// and every warning they justify has already been raised: <c>W3001</c> for an unknown
/// <c>@paperSize</c>, <c>W3002</c> for a clamped <c>@scale</c>, <c>W3014</c> for an unreachable
/// fit-to-page target. Nothing downstream of this type re-reads
/// <c>Rendlio.Model.PrintSettings</c> — which is the raw carrier by design ("no unit conversion, no
/// clamping, no enum mapping") — so nothing downstream can reach a different answer than §5 did.
/// </para>
/// <para>
/// Two facts §5 resolves are deliberately <em>not</em> here, because they are not per-sheet page
/// setup: the printed range (§4, per print area, and a sheet may have several) and the print titles
/// (§6.1, whose row and column bands belong to pagination's own state). §6.3 consumes those beside
/// this record and emits <see cref="PageSlice"/>.
/// </para>
/// </remarks>
/// <param name="PaperWPt">
/// Page width in points, after §5.1's paper table or explicit <c>@paperWidth</c>, and after §5.2's
/// landscape swap. The physical sheet, not the printable area.
/// </param>
/// <param name="PaperHPt">Page height in points, on the same terms as <paramref name="PaperWPt"/>.</param>
/// <param name="Landscape">
/// Whether §5.2 resolved <c>@orientation</c> to landscape. The swap is <em>already applied</em> to
/// <paramref name="PaperWPt"/>/<paramref name="PaperHPt"/>; this is carried because the report grades
/// <c>F-LAY-paper</c> on it and because a page that is wider than it is tall is not by itself
/// evidence of the attribute.
/// </param>
/// <param name="ScalePercent">
/// The effective scale <c>s</c> as an integer percent (§5.3) — the fixed <c>@scale</c> clamped to
/// 10–400, or the integer the fit search settled on. §5.3's closing paragraph is what makes one
/// number enough: pagination runs in unscaled sheet space against budgets inflated by
/// <c>printable / (s/100)</c>, and every coordinate, font size and glyph advance is multiplied by
/// <c>s/100</c> at emission.
/// </param>
/// <param name="FitToWidth">
/// The fit-to-width target, or <see langword="null"/> when fit mode is off — <see langword="null"/>
/// is §5.3 step 1's branch (<c>sheetPr/pageSetUpPr/@fitToPage</c> not true), where <c>@fitToWidth</c>
/// has no meaning at all and <paramref name="ScalePercent"/> is the whole answer. In fit mode this is
/// the effective <c>fw</c> with §5.3 step 2's default of 1 applied, and <c>0</c> keeps its stated
/// meaning: that axis is unconstrained.
/// </param>
/// <param name="FitToHeight">
/// The fit-to-height target on the same terms — <see langword="null"/> outside fit mode, otherwise
/// <c>fh</c>. Either both are <see langword="null"/> or neither is: §5.3 keys the branch on one flag.
/// </param>
/// <param name="Margins">The margins and header/footer offsets in points (§5.4).</param>
/// <param name="HCenter"><c>printOptions/@horizontalCentered</c> — §6.5 centres the content block horizontally.</param>
/// <param name="VCenter"><c>printOptions/@verticalCentered</c> — §6.5, vertically.</param>
/// <param name="Order">Page emission order within a range (§6.4).</param>
/// <param name="PrintGridlines">
/// <c>printOptions/@gridLines</c> — §7 draws gridlines iff this is set. §10 is why the screen toggle
/// never reaches here: <c>sheetView/@showGridLines</c> has no print semantics, and
/// <c>@gridLinesSet</c> is legacy and ignored.
/// </param>
/// <param name="PrintHeadings">
/// <c>printOptions/@headings</c>: the row numbers and column letters print beside the cells (§7).
/// </param>
/// <param name="Errors">What an error cell prints as (§5.5).</param>
/// <param name="FirstPageNumber">
/// <c>pageSetup/@firstPageNumber</c>. Meaningful only when <paramref name="UseFirstPageNumber"/> is
/// set: §11.3 restarts the document's logical page counter at it for this sheet's first page, and
/// later sheets continue from wherever the counter then is.
/// </param>
/// <param name="UseFirstPageNumber"><c>pageSetup/@useFirstPageNumber</c> (§11.3).</param>
/// <param name="Hf">
/// The sheet's header and footer, sections raw and attributes defaulted (§11.1). Never
/// <see langword="null"/>: a sheet with no <c>headerFooter</c> element takes
/// <see cref="HeaderFooterSpec.Defaults"/>.
/// </param>
public sealed record ResolvedPageSetup(
    double PaperWPt,
    double PaperHPt,
    bool Landscape,
    int ScalePercent,
    int? FitToWidth,
    int? FitToHeight,
    MarginsPt Margins,
    bool HCenter,
    bool VCenter,
    PageOrder Order,
    bool PrintGridlines,
    bool PrintHeadings,
    ErrorDisplay Errors,
    int FirstPageNumber,
    bool UseFirstPageNumber,
    HeaderFooterSpec Hf)
{
    /// <summary>
    /// <c>pageSetup/@blackAndWhite</c> (§5.5): texts and lines print black and no cell has a fill; shapes are white
    /// with black lines, and pictures and charts are grey.
    /// </summary>
    public bool BlackAndWhite { get; init; }

    /// <summary>
    /// <c>pageSetup/@draft</c> (§5.5): of the cells only the texts print, and no drawing does. Never set for a
    /// chartsheet, which Excel prints as if it were not asked.
    /// </summary>
    public bool Draft { get; init; }

    /// <summary>Whether the cells print their fills, bars, icons and sparklines, which both options leave out.</summary>
    internal bool PrintsCellFills => !BlackAndWhite && !Draft;
}
