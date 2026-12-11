using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-09 §5's third diagnose pass: FS-03 §5's print-settings classification for one sheet — the
/// <c>pageSetup</c> / <c>printOptions</c> dispositions, §7's headings flag and §11.1's tokenizer over
/// every <c>headerFooter</c> string the sheet states — with no geometry and no page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a diagnose owes these at all</b> (RE-1458, FS-09 §5, FS-09 OPEN-6). FS-09 §4 defines exit 2
/// as "this file contains content Rendlio Sheets would not fully render", and four registered ids
/// were reachable only from a conversion although not one of them needs a page:
/// <c>F-LAY-comments-print</c> from <c>pageSetup/@cellComments ≠ none</c>,
/// <c>F-LAY-headings</c> from <c>printOptions/@headings</c>, and <c>F-LAY-hf-path</c> /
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
/// §5.1's paper, §5.4's margins, §5.5's two disposition rows, §10's background — and
/// <see cref="PrintHeadings"/> is handed the result, which is what a conversion does with it in
/// <c>LayoutEngine</c>'s first pass. One sheet earns the same entries from either verb, because
/// nothing decided here reads a rectangle, a page or a sheet selection. What it does <b>not</b> run is
/// everything that needs one: no print region, no pagination, no titles — so §4.2's <c>W3021</c> and
/// every §6 entry stay a conversion's, as they must, since each is a statement about pages.
/// </para>
/// <para>
/// <b>Non-worksheets are skipped, and that is <c>SheetPaginator</c>'s rule rather than a narrowing
/// invented here.</b> FS-03 §4.3 gives a chartsheet (or a dialog or macro sheet) no page setup at
/// all — "§5's occurrences would describe pages that do not exist" — and FS-01 §4.9's unrendered-sheet
/// pass is what the report owes those, which <c>WorkbookInspection</c> already runs over the whole
/// workbook.
/// </para>
/// <para>
/// <b>Every string the sheet states, each read once</b> (§11.1, §11.3). A conversion tokenises a
/// variant when a page selects it, so which of the six strings it reads is a function of how many
/// pages the sheet has and of their parity; a run that paginates nothing cannot ask that and must not
/// guess, so it reads all six — an empty one is §11.3's "no header/footer" and has nothing to report.
/// Identical strings are read once: §11.3 selects <em>one</em> string for a page, so a sheet that
/// states the same text as both its odd and its even header states one header, and tokenising it
/// twice would put a count in the report that no page could earn. The counts a diagnose reports are
/// therefore per stated string where a conversion's are per selected page, and FS-09 §4's ladder is
/// blind to the difference: both verbs reach the same <c>(featureId, status)</c> pairs, which is what
/// the rung is read off.
/// </para>
/// <para>
/// <b>Privacy (ENG-12, FS-09 §5).</b> Nothing here puts a cell's contents anywhere. The tokenizer's
/// two entries carry the fixed details <see cref="HeaderFooterTokenizer"/> owns and no part of the
/// string, and §5's own entries carry either fixed text or a markup token — <c>@cellComments</c>'s
/// value, an attribute a producer wrote — which is the class <c>c/@t</c>'s value is already in and
/// the half of §5's sentence <c>DiagnoseCellContentPrivacyTests</c> pins as permitted. No template
/// here reads <c>sheetData</c>.
/// </para>
/// </remarks>
public static class PrintSettingsInspection
{
    /// <summary>
    /// Classifies one sheet's print settings into the report, keeping nothing.
    /// </summary>
    /// <param name="sheet">The sheet, whose <see cref="Sheet.Print"/> is read.</param>
    /// <param name="report">The run accumulator; FS-03 §5, §7 and §11.1's entries land here.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// The resolved setup is discarded by the member itself: it is the input to a pagination this
    /// pipeline does not run, and what a diagnose wants is what the resolution put in the report on
    /// the way past — <see cref="SparklineLayer.Classify"/>'s shape, for its reason.
    /// </remarks>
    public static void Classify(Sheet sheet, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(report);

        // FS-03 §4.3, as SheetPaginator applies it: a sheet that is not a worksheet has no page
        // setup resolved at all, from either verb.
        if (sheet.Kind != SheetKind.Worksheet)
        {
            return;
        }

        ResolvedPageSetup setup = PageSetupResolver.Resolve(sheet, report);

        // §7's headings half, over the resolved flag — the call LayoutEngine makes for a sheet whose
        // setup resolved, whether or not that sheet went on to print a page.
        PrintHeadings.Report(sheet, setup, report);

        var location = ReportLocation.ForSheet(sheet.Name);
        HeaderFooterSpec hf = setup.Hf;
        string[] stated =
        [
            hf.OddHeader,
            hf.OddFooter,
            hf.EvenHeader,
            hf.EvenFooter,
            hf.FirstHeader,
            hf.FirstFooter,
        ];

        // Ordinal, because these are markup strings and two that differ by case are two strings a
        // producer wrote (FS-00 §6). Document order, so the locations a repeated code earns are
        // recorded in the order the part states them.
        var read = new HashSet<string>(StringComparer.Ordinal);
        foreach (string text in stated)
        {
            if (text.Length != 0 && read.Add(text))
            {
                _ = HeaderFooterTokenizer.Tokenize(text, report, location);
            }
        }
    }
}
