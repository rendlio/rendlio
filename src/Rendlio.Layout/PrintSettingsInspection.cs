using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-09 §5's print-settings pass: FS-03 §5's classification for one sheet — the
/// <c>pageSetup</c> / <c>printOptions</c> dispositions and §11.1's tokenizer over
/// every <c>headerFooter</c> string §11.3 can select — with no geometry and no page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a diagnose owes these at all</b> (RE-1458, FS-09 §5, FS-09 OPEN-6). FS-09 §4 defines exit 2
/// as "this file contains content Rendlio Sheets would not fully render", and three registered ids
/// were reachable only from a conversion although not one of them needs a page:
/// <c>F-LAY-comments-print</c> from <c>pageSetup/@cellComments ≠ none</c>,
/// and <c>F-LAY-hf-path</c> /
/// <c>F-LAY-hf-picture</c> from a <c>&amp;Z</c> or <c>&amp;G</c> in a header or footer string. Each is
/// an attribute or a character a producer wrote into the worksheet part, so a workbook whose only
/// unsupported construct is one of them exited 2 from <c>convert</c> and 0 from <c>diagnose</c> —
/// two verbs disagreeing about one file, which is the silence FS-00 §7 calls a defect. That is the
/// argument <see cref="SparklineLayer.Classify"/> and FS-04 §3's collection were admitted on, reaching
/// a third front unchanged.
/// </para>
/// <para>
/// <b>What it runs, and that it is the conversion's own call.</b> <see cref="PageSetupResolver"/>
/// resolves §5 exactly as <c>SheetPaginator</c> resolves it and raises the same entries on the way —
/// §5.1's paper, §5.4's margins, §5.5's two disposition rows, §10's background —
/// for a worksheet that prints no page as much as for one that
/// prints many. What it does <b>not</b> run is everything that needs a page: no print region, no
/// pagination, no titles — so §4.2's <c>W3021</c> and every §6 entry stay a conversion's, as they
/// must, since each is a statement about pages.
/// </para>
/// <para>
/// <b>A worksheet and a chartsheet are classified; a dialog or macro sheet is skipped</b>, which is
/// <c>SheetPaginator</c>'s rule rather than a narrowing invented here. FS-03 §4.3 gives a chartsheet a
/// page of its own and §5 resolves its setup — <c>CT_CsPageSetup</c>'s attributes, its margins and its
/// <c>headerFooter</c> — so a <c>@blackAndWhite</c>, an unknown <c>@paperSize</c> or a <c>&amp;Z</c> in
/// its footer is raised by both verbs, as for a worksheet. A dialog or macro sheet has no page setup at
/// all — "§5's occurrences would describe pages that do not exist" — and FS-01 §4.9's unrendered-sheet
/// pass is what the report owes those, which <c>WorkbookInspection</c> already runs over the whole
/// workbook.
/// </para>
/// <para>
/// <b>Every string §11.3 can select, each slot read once</b> (§11.1, §11.3). Which of a sheet's six
/// strings a page uses is §11.3's choice, made from two attributes and from the page's own position
/// and parity: the odd pair serves every page neither attribute takes, the even pair is reachable
/// only under <c>@differentOddEven</c> and the first pair only under <c>@differentFirst</c>. The
/// attributes are markup and are read here, so a string neither makes selectable — an even header
/// while <c>@differentOddEven</c> is clear — is one no conversion tokenises, and this pass does not
/// either. The position and the parity are a pagination's and are not read, so a string the
/// attributes make selectable is read whether or not a page would take it: the odd pair of a
/// one-page sheet under <c>@differentFirst</c>, the even pair of a sheet no page of which takes an
/// even place in the print, the first pair of a sheet that does not hold the print's first paper, and
/// every string of a worksheet that prints no page are reported here and by no conversion. FS-09 §5 states that as one of the places the two verbs part, and it runs one
/// way only: nothing a conversion tokenises is skipped here. Each slot is tokenised once, which is
/// the conversion's own cache — <c>HeaderFooterSheetState</c> keys it on the slot, not on the text —
/// so two slots holding the same text are two strings, here as in a conversion whose pages select
/// both.
/// </para>
/// <para>
/// <b>Privacy (ENG-12, FS-09 §5).</b> Nothing here puts a cell's contents anywhere, nor a character of a
/// header or footer. The entries for <c>&amp;Z</c>, <c>&amp;G</c> and a theme colour carry the fixed
/// details of <see cref="HeaderFooterTokenizer"/> and <see cref="HeaderFooterResolution"/>; what
/// <c>W3008</c> and <c>W3023</c> add is the name of a media part, the place of the picture
/// (<c>LH</c>) and names of attributes. §5's own entries carry either fixed text or a token of the
/// markup — <c>@cellComments</c>'s value, which <c>W3016</c> quotes — the class <c>c/@t</c>'s value
/// is already in and the half of §5's sentence <c>DiagnoseCellContentPrivacyTests</c> pins as
/// permitted. No template here reads <c>sheetData</c>.
/// </para>
/// </remarks>
public static class PrintSettingsInspection
{
    /// <summary>
    /// Whether a note of a sheet is printed (FS-03 §16), as far as the file alone says it: a sheet without a cell then has
    /// a page all the same.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>Whether one is.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    public static bool PrintsNotes(Sheet sheet) => PrintedNotes.AtEnd(sheet).Any() || PrintedNotes.Shown(sheet).Count > 0;

    /// <summary>
    /// Classifies one sheet's print settings into the report, keeping nothing.
    /// </summary>
    /// <param name="sheet">The sheet, whose <see cref="Sheet.Print"/> is read.</param>
    /// <param name="pictures">The run's picture inspection: what a header's <c>&amp;G</c> is read from (§11.5).</param>
    /// <param name="report">The run accumulator; FS-03 §5 and §11's entries land here.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// The resolved setup is discarded by the member itself: it is the input to a pagination this
    /// pipeline does not run, and what a diagnose wants is what the resolution put in the report on
    /// the way past — <see cref="SparklineLayer.Classify"/>'s shape, for its reason.
    /// </remarks>
    public static void Classify(Sheet sheet, PictureInspection pictures, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(report);

        // FS-03 §4.3, as SheetPaginator applies it: a dialog or macro sheet has no page setup
        // resolved at all, from either verb; a worksheet and a chartsheet do.
        if (sheet.Kind is not (SheetKind.Worksheet or SheetKind.Chartsheet))
        {
            return;
        }

        ResolvedPageSetup setup = PageSetupResolver.Resolve(sheet, report);

        var location = ReportLocation.ForSheet(sheet.Name);
        HeaderFooterSpec hf = setup.Hf;
        var resolution = new HeaderFooterResolution(pictures.Sources, pictures.Theme, report);

        // §11.3's variants as far as its two attributes decide them, in HeaderFooterVariant's
        // order: the odd pair always, the other two only where their attribute lets a page reach
        // them. Which of these a page then takes is the part §11.3 reads off the page, and is not
        // asked.
        Tokenize(HeaderFooterVariant.Odd);
        if (hf.DifferentOddEven)
        {
            Tokenize(HeaderFooterVariant.Even);
        }

        if (hf.DifferentFirst)
        {
            Tokenize(HeaderFooterVariant.First);
        }

        void Tokenize(HeaderFooterVariant variant)
        {
            Read(HeaderFooterVariants.Header(hf, variant), variant, footer: false);
            Read(HeaderFooterVariants.Footer(hf, variant), variant, footer: true);
        }

        // HeaderFooterComposer.Compose's own test before it tokenises a slot: an empty string is
        // §11.3's "no header/footer" and is never handed to the tokenizer.
        void Read(string text, HeaderFooterVariant variant, bool footer)
        {
            if (text.Length != 0)
            {
                _ = resolution.Resolve(sheet, variant, footer, HeaderFooterTokenizer.Tokenize(text, report, location));
            }
        }
    }
}
