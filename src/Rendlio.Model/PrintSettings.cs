namespace Rendlio.Model;

/// <summary>
/// One <c>brk</c> child of <c>rowBreaks</c> or <c>colBreaks</c> — a manual page break as the file
/// states it (FS-01 §3, consumed by FS-03 §6.2).
/// </summary>
/// <param name="Id">
/// <c>@id</c> verbatim. FS-03 §6.2 owns what it means ("zero-based per ECMA-376 §18.3.1.3 …
/// a break <em>after</em> 1-based row/column number <c>@id</c>").
/// </param>
/// <param name="Min"><c>@min</c> verbatim. FS-03 §6.2 ignores the span; carried so it does not have to.</param>
/// <param name="Max"><c>@max</c> verbatim.</param>
/// <param name="Manual">
/// <c>@man</c> verbatim. FS-03 §6.2 honours only a manual break ("non-manual ones are Excel's
/// cached auto-breaks; we recompute our own"), and applies the schema default itself.
/// </param>
public sealed record PageBreak(int? Id, int? Min, int? Max, bool? Manual);

/// <summary>Whether and how the notes of a sheet are printed: "Comments and notes" in Excel's page setup.</summary>
public enum NotePrinting
{
    /// <summary>Not at all, as in a sheet that states nothing.</summary>
    None,

    /// <summary>As a list, on pages of its own behind the pages of the sheet.</summary>
    AtEnd,

    /// <summary>In their boxes on the sheet, those that are shown there.</summary>
    AsDisplayed,
}

/// <summary>
/// The <c>pageSetup</c> element as the file states it (FS-01 §3, consumed by FS-03 §5.1–§5.3,
/// §5.5 and §6.4).
/// </summary>
/// <param name="PaperSize">
/// <c>@paperSize</c>, the raw code. FS-03 §5.1 owns the code table and its Letter default.
/// </param>
/// <param name="PaperWidth">
/// <c>@paperWidth</c> as written — an <c>ST_PositiveUniversalMeasure</c> string such as
/// <c>210mm</c> or <c>8.5in</c>. Carried verbatim because FS-03 §5.1 parses the unit suffix
/// ("units mm|cm|in|pt|pc|pi"); converting here would put the same table in two modules.
/// </param>
/// <param name="PaperHeight"><c>@paperHeight</c>, same contract as <paramref name="PaperWidth"/>.</param>
/// <param name="Orientation">
/// <c>@orientation</c> as written. FS-03 §5.2 owns the value set
/// (<c>default</c>|<c>portrait</c>|<c>landscape</c>), its <c>default</c> = portrait rule, and
/// therefore what a value outside the set means.
/// </param>
/// <param name="Scale"><c>@scale</c>, the raw percentage. FS-03 §5.3 step 1 clamps it (W3002).</param>
/// <param name="FitToWidth"><c>@fitToWidth</c>. FS-03 §5.3 step 2, where <c>0</c> means unconstrained.</param>
/// <param name="FitToHeight"><c>@fitToHeight</c>. FS-03 §5.3 step 2.</param>
/// <param name="FirstPageNumber"><c>@firstPageNumber</c>. FS-03 §5.5 → §11.3.</param>
/// <param name="UseFirstPageNumber"><c>@useFirstPageNumber</c>. FS-03 §5.5 → §11.3.</param>
/// <param name="PageOrder">
/// <c>@pageOrder</c> as written (<c>downThenOver</c>|<c>overThenDown</c>). FS-03 §5.5 → §6.4.
/// </param>
/// <param name="Errors">
/// <c>@errors</c> as written (<c>displayed</c>|<c>blank</c>|<c>dash</c>|<c>NA</c>). FS-03 §5.5 owns
/// the display text each selects.
/// </param>
/// <param name="BlackAndWhite"><c>@blackAndWhite</c>. FS-03 §5.5: texts and lines black, no fills.</param>
/// <param name="Draft"><c>@draft</c>. FS-03 §5.5: the texts of the cells alone.</param>
/// <param name="CellComments">
/// <c>@cellComments</c> as written; <see cref="PageSetup.Notes"/> is what it means. The notes are read only
/// where it asks for them (FS-01 §4.16).
/// </param>
/// <remarks>
/// <para><b>What is deliberately not carried</b>, each with the FS-03 §5.5 row that says so:</para>
/// <list type="bullet">
/// <item><description>the <c>r:id</c> to <c>printerSettings*.bin</c> — FS-03 §5 opening paragraph:
/// "ignored (device-specific binary; everything print-semantic is in the XML)";</description></item>
/// <item><description><c>@horizontalDpi</c>, <c>@verticalDpi</c>, <c>@copies</c>,
/// <c>@useprinterDefaults</c> (the schema spells the last one <c>usePrinterDefaults</c>) — FS-03
/// §5.5's own row: "no PDF semantics; PNG dpi comes from FS-10 options; ignored
/// silently".</description></item>
/// </list>
/// <para>Ignored <em>silently</em> is the FS's word, so no member and no report entry: FS-00 §3's
/// "every deviation is a ReportBuilder entry" is about deviations from faithful rendering, and an
/// attribute with no print semantics cannot be one.</para>
/// </remarks>
public sealed record PageSetup(
    int? PaperSize,
    string? PaperWidth,
    string? PaperHeight,
    string? Orientation,
    int? Scale,
    int? FitToWidth,
    int? FitToHeight,
    int? FirstPageNumber,
    bool? UseFirstPageNumber,
    string? PageOrder,
    string? Errors,
    bool? BlackAndWhite,
    bool? Draft,
    string? CellComments)
{
    /// <summary>What <see cref="CellComments"/> asks for. A value that the schema does not have asks for nothing.</summary>
    public NotePrinting Notes => CellComments switch
    {
        "atEnd" => NotePrinting.AtEnd,
        "asDisplayed" => NotePrinting.AsDisplayed,
        _ => NotePrinting.None,
    };
}

/// <summary>
/// The <c>printOptions</c> element as the file states it (FS-01 §3, consumed by FS-03 §6.5 and §7).
/// </summary>
/// <param name="HorizontalCentered"><c>@horizontalCentered</c>. FS-03 §6.5.</param>
/// <param name="VerticalCentered"><c>@verticalCentered</c>. FS-03 §6.5.</param>
/// <param name="Gridlines"><c>@gridLines</c>. FS-03 §7: gridlines print iff this is set.</param>
/// <param name="Headings"><c>@headings</c>: the row numbers and column letters print beside the cells (FS-03 §7).</param>
/// <remarks>
/// <c>@gridLinesSet</c> is deliberately absent: FS-03 §5.5's row for it reads "<c>gridLinesSet</c>
/// is legacy and ignored", so nothing downstream can consume it and carrying it would invite a
/// consumer to.
/// </remarks>
public sealed record PrintOptions(
    bool? HorizontalCentered,
    bool? VerticalCentered,
    bool? Gridlines,
    bool? Headings);

/// <summary>
/// The <c>pageMargins</c> element as the file states it (FS-01 §3, consumed by FS-03 §5.4).
/// </summary>
/// <remarks>
/// Every member is <b>raw inches</b>, not points — the one place in the model that is not in
/// points (FS-00 §6). FS-03 §5.4 owns both the unit conversion ("<c>pageMargins</c> attributes …
/// are <b>inches</b>; × 72 → pt") and the Normal-preset fallback for what the element does not
/// state, and a carrier that converted would leave FS-03's own preset numbers in two places.
/// </remarks>
/// <param name="Left"><c>@left</c>, inches.</param>
/// <param name="Right"><c>@right</c>, inches.</param>
/// <param name="Top"><c>@top</c>, inches.</param>
/// <param name="Bottom"><c>@bottom</c>, inches.</param>
/// <param name="Header"><c>@header</c>, inches — the header band's offset from the page top.</param>
/// <param name="Footer"><c>@footer</c>, inches — the footer band's offset from the page bottom.</param>
public sealed record PageMargins(
    double? Left,
    double? Right,
    double? Top,
    double? Bottom,
    double? Header,
    double? Footer);

/// <summary>
/// The <c>headerFooter</c> element as the file states it (FS-01 §3, consumed by FS-03 §11).
/// </summary>
/// <param name="DifferentFirst"><c>@differentFirst</c>. FS-03 §11.3 selects the variant.</param>
/// <param name="DifferentOddEven"><c>@differentOddEven</c>. FS-03 §11.3.</param>
/// <param name="ScaleWithDoc">
/// <c>@scaleWithDoc</c>. FS-03 §11.4 makes its default <b>true</b>, which is why this — like every
/// other member here — is null when the attribute is absent rather than false.
/// </param>
/// <param name="AlignWithMargins"><c>@alignWithMargins</c>. FS-03 §11.4, default <b>true</b>.</param>
/// <param name="OddHeader"><c>oddHeader</c> text, verbatim.</param>
/// <param name="OddFooter"><c>oddFooter</c> text, verbatim.</param>
/// <param name="EvenHeader"><c>evenHeader</c> text, verbatim.</param>
/// <param name="EvenFooter"><c>evenFooter</c> text, verbatim.</param>
/// <param name="FirstHeader"><c>firstHeader</c> text, verbatim.</param>
/// <param name="FirstFooter"><c>firstFooter</c> text, verbatim.</param>
/// <remarks>
/// The six strings are carried <b>untokenised</b>. FS-03 §11.1 owns the tokenizer — section
/// markers, <c>&amp;&amp;</c>, font and size changes, the toggles, <c>&amp;K</c> colours and
/// §11.2's field codes — and §11.2's expansions depend on the page being emitted, which the model
/// stage cannot know.
/// </remarks>
public sealed record HeaderFooter(
    bool? DifferentFirst,
    bool? DifferentOddEven,
    bool? ScaleWithDoc,
    bool? AlignWithMargins,
    string? OddHeader,
    string? OddFooter,
    string? EvenHeader,
    string? EvenFooter,
    string? FirstHeader,
    string? FirstFooter);

/// <summary>
/// A sheet's print markup, parsed and carried but not interpreted (FS-01 §3, §4.1's
/// <c>PrintSettings? Print</c>): "parsed into <c>PrintSettings</c>, semantics owned by the
/// layout/print module".
/// </summary>
/// <param name="FitToPage">
/// <c>sheetPr/pageSetUpPr/@fitToPage</c> (§3: "stored for print module"), or
/// <see langword="null"/> when the sheet states no <c>pageSetUpPr</c>. FS-03 §5.3 step 1 keys its
/// whole fit-versus-scale branch on it, which is why it belongs here rather than beside the
/// <c>sheetPr</c> facts §3 discards.
/// </param>
/// <param name="PageSetup">The <c>pageSetup</c> element, or <see langword="null"/> when absent.</param>
/// <param name="PrintOptions">The <c>printOptions</c> element, or <see langword="null"/> when absent.</param>
/// <param name="PageMargins">The <c>pageMargins</c> element, or <see langword="null"/> when absent.</param>
/// <param name="HeaderFooter">The <c>headerFooter</c> element, or <see langword="null"/> when absent.</param>
/// <param name="RowBreaks"><c>rowBreaks/brk</c> in document order; empty when the element is absent.</param>
/// <param name="ColumnBreaks"><c>colBreaks/brk</c> in document order; empty when the element is absent.</param>
/// <remarks>
/// <para><b>A raw carrier, and nothing more.</b> Three properties hold for every member, and each
/// is a decision rather than an omission:</para>
/// <list type="number">
/// <item><description><b>Verbatim.</b> No unit conversion, no clamping, no enum mapping. The
/// numbers are the file's numbers and the enumerated attributes are the file's strings, because
/// FS-03 §5.1–§5.5 states the paper table, the scale clamp and the value sets, and a value outside
/// one of those sets is FS-03's to report (W3001, W3002) — not this module's to
/// silence.</description></item>
/// <item><description><b>Nullable when absent.</b> FS-03 owns the defaults, several of which are
/// not the schema's zero: <c>@scale</c> is 100 (§5.3), <c>@fitToWidth</c>/<c>@fitToHeight</c> are 1
/// (§5.3), <c>@scaleWithDoc</c> and <c>@alignWithMargins</c> are <b>true</b> (§11.4), and absent
/// margins take the Normal preset (§5.4). A non-nullable member would hand FS-03 a fabricated
/// <c>false</c> or <c>0</c> it could not tell from a stated one.</description></item>
/// <item><description><b>No semantics.</b> Nothing here decides whether a page is landscape, how
/// wide it is, where a break falls or what a header says. <see cref="PrintSettings"/> is what
/// FS-03 §5's "All from <c>xl/worksheets/sheetN.xml</c> <c>pageSetup</c>, <c>pageMargins</c>,
/// <c>printOptions</c>, <c>sheetPr/pageSetUpPr</c>" reads, and FS-03 §13's
/// <c>ResolvedPageSetup</c> is what it produces.</description></item>
/// </list>
/// <para>An absent <c>rowBreaks</c>/<c>colBreaks</c> element and a present-but-empty one both give
/// an empty list. FS-03 §6.2 acts on the breaks and never on the element's presence, so the
/// distinction would be a fact with no reader; every other member keeps its absent case because
/// FS-03 does distinguish those.</para>
/// </remarks>
public sealed record PrintSettings(
    bool? FitToPage,
    PageSetup? PageSetup,
    PrintOptions? PrintOptions,
    PageMargins? PageMargins,
    HeaderFooter? HeaderFooter,
    IReadOnlyList<PageBreak> RowBreaks,
    IReadOnlyList<PageBreak> ColumnBreaks);
