using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind the four FS-03 §8.5 / §8.7 fixtures under <c>spec/fixtures/LAY/</c>, and
/// the model each of them declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b> — the arrangement <see cref="LayoutFixtures"/> set and
/// <see cref="AlignmentFixtures"/> followed: each fixture is stated as <c>Rendlio.Model</c> records
/// and the <c>input.xlsx</c> is written from those records, so a declaration nobody regenerated
/// fails <c>WrapShrinkFixtureRegeneration</c> rather than passing quietly.
/// </para>
/// <para>
/// <b>A fourth generator file rather than more arms in any sibling</b>, for the reason
/// <see cref="AlignmentFixtures"/> gives from the same position: the §4 file is edited by every §4
/// fixture, the §6 file by every §6 one and the §8.1–§8.4 file by that front, and a fifth front
/// adding arms to a switch in one of them is a merge collision on a file three children already
/// share.
/// </para>
/// <para>
/// <b>What is deliberately absent.</b> No borders, no fills, no gridlines, no header/footer and no
/// theme part (<c>spec/fixtures/README.md</c> §3) — the goldens here are of §12's layer 6 and its
/// clip alone, so the layers §7 and §9 own contribute nothing to them. One font, Calibri 11,
/// because neither section's rule is about a face: §8.5 divides on a character and §8.7 searches a
/// scale, and a second family would only add a W5003 to two reports.
/// </para>
/// <para>
/// <b>Every workbook states A4 portrait with the Normal margins</b> and
/// <c>sheetFormatPr/@defaultRowHeight="15"</c>, as the §6 and §8.1–§8.4 fixtures do, so a page is
/// 494.48 × 733.89 pt of body and every sheet here is one page.
/// </para>
/// <para>
/// <b>Three fixtures for §8.5 — one per step, and one for its closing paragraph.</b>
/// <see cref="WrapHardLf"/> is step 1 — the half that needs nothing but the string — under
/// <c>wrapText</c> set and cleared, which is also OPEN-7's probe; <see cref="WrapGreedy"/> is step
/// 2's fill, line by line; and
/// <see cref="WrapDictionaryScript"/> is the closing paragraph's <c>F-TXT-linebreak</c> entry, over
/// the scripts that fill is given no opportunities inside. They are separate workbooks and not
/// sheets of one because OPEN-7's rig task is stated over a whole file ("observe Excel print"),
/// because a step-1 golden that moved every time the fill changed would stop being evidence about
/// step 1, and — for the third — because FS-06 OPEN-16 (b) is a second rig task and wants a sheet
/// of its own to print.
/// </para>
/// </remarks>
internal static class WrapShrinkFixtures
{
    /// <summary>
    /// FS-03 §8.5 step 2 — the greedy fill over UAX #14 opportunities: the ordinary division, a hard
    /// LF each of whose halves is filled, the token no fill can narrow, the indent that narrows the
    /// width, and §8.2's justify/distributed rows reaching §8.5 without stating <c>wrapText</c>.
    /// </summary>
    internal const string WrapGreedy = "LAY/wrap-greedy";

    /// <summary>FS-03 §8.5 step 1 and OPEN-7 — hard LF with wrap on and off.</summary>
    internal const string WrapHardLf = "LAY/wrap-hard-lf";

    /// <summary>
    /// FS-03 §8.5's closing paragraph and FS-06 OPEN-16 (b) — the dictionary scripts, whose
    /// <c>F-TXT-linebreak</c> <c>approximated</c> entry step 2 is the point of use for.
    /// </summary>
    internal const string WrapDictionaryScript = "LAY/wrap-dictionary-script";

    /// <summary>
    /// FS-03 §8.7 and OPEN-4 — the search, step 3's quantum (1 % of the cell's own size, measured
    /// 2026-11-28), the floor OPEN-4 is now narrowed to, and W3011.
    /// </summary>
    internal const string ShrinkToFit = "LAY/shrink-to-fit";

    /// <summary>Every fixture this generator produces, in ordinal id order.</summary>
    internal static IReadOnlyList<string> All => [ShrinkToFit, WrapDictionaryScript, WrapGreedy, WrapHardLf];

    /// <summary>A 20-character column as §2.2's reverse formula stores it: 145 px, 108.75 pt at MDW 7.</summary>
    internal const double TwentyChars = 20.7109375;

    /// <summary>What <see cref="TwentyChars"/> resolves to in points.</summary>
    internal const double TwentyCharsPt = OnPaper.TwentyCharsPt;

    /// <summary>
    /// The three column widths FS-03 OPEN-4's discovery task names — <b>30, 20 and 10 px</b> — as a
    /// file stores them at MDW 7.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The row's task is "very long strings in 30/20/10 px cells; measure rendered glyph sizes in
    /// Excel PDF output", so these are the widths the rig will print. They are not round character
    /// counts: §2.2's forward formula is
    /// <c>Truncate((256·w + Truncate(128/MDW)) / 256 · MDW)</c>, and at MDW 7 an integer character
    /// count lands on <c>7n + 5</c> px — 12, 19, 26, 33 — which misses all three. Solving the
    /// formula for the pixel value instead gives these, and
    /// <c>WrapShrinkFixtureTests.The_shrink_columns_are_the_pixel_widths_OPEN_4s_task_names</c>
    /// checks each one back through the real <see cref="GridMath"/> rather than trusting the
    /// arithmetic in this comment.
    /// </para>
    /// <para>
    /// On paper: 23.88, 16.08 and 7.8 pt, so §8.1's inner widths are <b>20.88, 13.08 and 4.8 pt</b>. Those
    /// three are what make one cell shrink and fit, one land on the floor and still fit, and one
    /// land on the floor and not — the three outcomes §8.7 has.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<double> ShrinkColumnChars => [4.25, 2.875, 1.375];

    /// <summary>The <c>@defaultRowHeight</c> every sheet states.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>
    /// The row height <see cref="WrapHardLf"/> states — 60 pt, four default rows, so a two-line
    /// block sits inside the cell and §8.10's wrapper is owed only by the line that overflows.
    /// </summary>
    internal const double TallRowHeightPt = 60.0;

    /// <summary>The two-line probe: one hard break, one short word each side.</summary>
    /// <remarks>
    /// Short enough that both lines fit a 20-character column at 11 pt, so the division is the only
    /// thing the cell's ops can be showing. "Alt+Enter" is what a person types to put the U+000A
    /// here; the generator writes it as the numeric character reference <c>&amp;#10;</c>.
    /// </remarks>
    internal const string TwoLines = "one\ntwo";

    /// <summary>A line wider than any column here, which the fill divides at its spaces.</summary>
    internal const string LongLine = "a single line far wider than any column in this workbook";

    /// <summary>
    /// The row height <see cref="WrapGreedy"/> states — 90 pt, six default rows, so a filled block
    /// of up to six lines sits inside the cell and §8.10's wrapper is owed only by the cell whose
    /// one line no fill can narrow.
    /// </summary>
    internal const double GreedyRowHeightPt = 90.0;

    /// <summary>
    /// The <c>@indent</c> the indented arm of <see cref="WrapGreedy"/> states. Four units, so §8.4's
    /// measured unit (3 × the advance of U+0020 in the workbook's Normal font — OPEN-2, resolved
    /// 2026-11-28) narrows the fill's width by twelve spaces — enough that the same prose is divided
    /// in different places than it is in the cell above, which is how a golden shows that the fill
    /// reads <c>wIn − indentPt</c> and not <c>wIn</c>.
    /// </summary>
    /// <remarks>
    /// The line <em>count</em> is deliberately not the evidence, and the reading is why that
    /// mattered: under the provisional 2 × unit the prose took three lines here and the whole
    /// difference was where each one ended, while at 3 × the four extra spaces push it to four. A
    /// count is the weaker pin either way — it can move for a reason that has nothing to do with the
    /// indent, such as one more character in the text — so what the golden is read for is still the
    /// break positions.
    /// </remarks>
    internal const int GreedyIndent = 4;

    /// <summary>
    /// The prose the fill divides: no hard break, spaces throughout, and far wider than a
    /// twenty-character column at 11 pt.
    /// </summary>
    /// <remarks>
    /// Short words on purpose. §8.5 step 2 places "the longest prefix of break-units" that fits, so
    /// a line's content is decided by where the units fall; with no word near the column's width the
    /// division is the rule's and not a single word's, and the same text under a narrower width
    /// (the indented arm) is re-divided rather than merely re-wrapped at the same places.
    /// </remarks>
    internal const string GreedyProse = "wrap this line of text over as many lines as it takes";

    /// <summary>
    /// Prose on both sides of a hard break — step 1 and step 2 over one string, in that order.
    /// </summary>
    internal const string GreedyHardAndSoft = "first half of the text\nand the second half of it";

    /// <summary>Two numbers with hyphens, each across the end of a line.</summary>
    internal const string GreedyHyphens = "you can call us at 010-1234-5678 or at 010-9876-5432";

    /// <summary>Two years with an en dash that would still fit the line.</summary>
    internal const string GreedyDash = "for all the years 1990\u20132020 or so";

    /// <summary>
    /// One break-unit wider than any column here: no space, no hyphen, nothing UAX #14 breaks
    /// inside. §8.5 step 2 places it alone and lets it overflow, and §8.10 clips it.
    /// </summary>
    internal const string UnbreakableToken = "unbreakabletokenwiderthanthiscolumnis";

    /// <summary>Text opening with a hard break — the empty first line §8.3's block still pays for.</summary>
    internal const string LeadingBreak = "\nsecond line only";

    /// <summary>
    /// Four Thai words with no space between them — which is how Thai is written, and the whole
    /// reason UAX #14 gives the script class <c>SA</c> and leaves its breaking to a dictionary.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35</c> (<i>sawatdi</i>, "hello"),
    /// <c>\u0E0A\u0E32\u0E27\u0E42\u0E25\u0E01</c> (<i>chao lok</i>, "world"),
    /// <c>\u0E20\u0E32\u0E29\u0E32\u0E44\u0E17\u0E22</c> (<i>phasa thai</i>, "the Thai
    /// language") and <c>\u0E1B\u0E23\u0E30\u0E40\u0E17\u0E28\u0E44\u0E17\u0E22</c>
    /// (<i>prathet thai</i>, "Thailand"). Real words, because FS-06 OPEN-16 (b)'s rig task is to
    /// print this cell and read off where <em>Excel</em> broke it — and a dictionary has nothing to
    /// find in a string of consonants that spells nothing.
    /// </para>
    /// <para>
    /// Declared as escapes rather than as the characters, for the reason <c>TXT/linebreak-uax14</c>
    /// declares its no-break space that way: what a fixture means has to be a property of its
    /// declaration and not of what a font drew in someone's terminal.
    /// </para>
    /// <para>
    /// Twenty-eight code points, so at the bundled face's <c>.notdef</c> advance the run is far
    /// wider than <see cref="TwentyCharsPt"/>'s inner box — and it is <b>one</b> break unit, so
    /// §8.5 step 2 places it alone and lets it overflow. That is the arm the entry exists for.
    /// </para>
    /// </remarks>
    internal const string DictionaryRun =
        "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35"
        + "\u0E0A\u0E32\u0E27\u0E42\u0E25\u0E01"
        + "\u0E20\u0E32\u0E29\u0E32\u0E44\u0E17\u0E22"
        + "\u0E1B\u0E23\u0E30\u0E40\u0E17\u0E28\u0E44\u0E17\u0E22";

    /// <summary>
    /// The same four words with a space between each pair — the other arm: four break units, so the
    /// fill divides the cell and every line of it fits, and the division is still only at the
    /// spaces because no opportunity exists inside a word.
    /// </summary>
    /// <remarks>
    /// A space between Thai words is not how the script is normally written; it is here so that one
    /// cell of this sheet reaches §8.5's trigger through a break the fill <em>took</em> rather than
    /// through one it needed and could not find. Both are the same deviation.
    /// </remarks>
    internal const string DictionaryWords =
        "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35"
        + " \u0E0A\u0E32\u0E27\u0E42\u0E25\u0E01"
        + " \u0E20\u0E32\u0E29\u0E32\u0E44\u0E17\u0E22"
        + " \u0E1B\u0E23\u0E30\u0E40\u0E17\u0E28\u0E44\u0E17\u0E22";

    /// <summary>
    /// One Thai word, narrow enough for the column — the control that gives §8.5's "needed, not
    /// took" its meaning. Same script, same flag, nothing to report.
    /// </summary>
    internal const string DictionaryFits = "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35";

    /// <summary>
    /// The string every <see cref="ShrinkToFit"/> cell of the width sheet carries. Twenty characters,
    /// so at 11 pt it is far wider than all three columns and the search has somewhere to go.
    /// </summary>
    internal const string ShrinkProbe = "shrink to fit please";

    /// <summary>A two-line shrink subject: §8.7 sizes the widest line, not each one.</summary>
    internal const string ShrinkMultiLine = "i\na much longer second line";

    /// <summary>Text short enough that §8.7 step 1 is satisfied at the natural size.</summary>
    internal const string ShrinkFits = "ok";

    /// <summary>The number the shrink sheet puts in a narrow column — §8.1's "no shrink-that-fits".</summary>
    internal const double WideNumber = 123456789012345.0;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// The workbook's <c>cellXfs</c>, record beside markup — the sibling's arrangement, so an index
    /// a sheet writes and the format FS-01 §6.2 resolves for it cannot drift apart.
    /// </summary>
    private static readonly (CellFormat Record, string Xml)[] CellFormats =
    [
        (CellFormat.Default with { StyleXfId = 0 }, """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""),
        Aligned(wrapText: true),
        Aligned(shrinkToFit: true),
        Aligned(wrapText: true, shrinkToFit: true),
        Aligned(vertical: VerticalAlignment.Top),
        Aligned(wrapText: true, vertical: VerticalAlignment.Top),
        Aligned(vertical: VerticalAlignment.Top, horizontal: HorizontalAlignment.Justify),
        Aligned(vertical: VerticalAlignment.Top, horizontal: HorizontalAlignment.Distributed),
        Aligned(
            wrapText: true,
            vertical: VerticalAlignment.Top,
            horizontal: HorizontalAlignment.Left,
            indent: GreedyIndent),
    ];

    /// <summary>The <c>cellXfs</c> index that states <c>wrapText="1"</c> and nothing else.</summary>
    internal const int WrapXf = 1;

    /// <summary>The <c>cellXfs</c> index that states <c>shrinkToFit="1"</c> and nothing else.</summary>
    internal const int ShrinkXf = 2;

    /// <summary>The index that states both — §8.7's <c>wrapText=0</c> precondition, failed.</summary>
    internal const int ShrinkWrapXf = 3;

    /// <summary>The index that states <c>vertical="top"</c>, so a divided block grows downwards.</summary>
    internal const int TopXf = 4;

    /// <summary>The index that states <c>wrapText="1"</c> and <c>vertical="top"</c>.</summary>
    internal const int WrapTopXf = 5;

    /// <summary>
    /// The index that states <c>horizontal="justify"</c> — §8.2's M4 row, which implies wrap even
    /// with <c>wrapText</c> cleared, so the cell reaches §8.5 without stating it.
    /// </summary>
    internal const int JustifyTopXf = 6;

    /// <summary>The index that states <c>horizontal="distributed"</c> — "like justify" (§8.2).</summary>
    internal const int DistributedTopXf = 7;

    /// <summary>
    /// The index that states <c>wrapText="1"</c>, <c>horizontal="left"</c> and an
    /// <see cref="GreedyIndent"/>-unit indent — §8.4's "indent reduces <c>wIn</c> for wrapping".
    /// </summary>
    internal const int WrapIndentTopXf = 8;

    /// <summary>The sheets of each fixture, in workbook order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<string> SheetNames(string fixture) => fixture switch
    {
        WrapDictionaryScript => ["Dictionary"],
        WrapGreedy => ["Greedy"],
        WrapHardLf => ["HardLf"],
        ShrinkToFit => ["Widths", "Cases"],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY wrap/shrink fixture."),
    };

    /// <summary>The sheets a fixture declares, in workbook order, as FS-01 would build them.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        WrapDictionaryScript =>
        [
            // FS-03 §8.5's closing paragraph, over the four cells that separate its two arms from
            // its two controls. One 60 pt row — four default rows, so the tallest block here sits
            // inside its cell and only the run no fill can narrow is clipped.
            Worksheet(
                "Dictionary",
                index: 0,
                columns: [Span(1, 4, TwentyChars)],
                rows:
                [
                    Row(
                        1,
                        TallRowHeightPt,

                        // A1 — the cell the entry exists for. One break unit, because UAX #14 leaves
                        // the interior opportunities of Thai to a dictionary this engine has none
                        // of, so step 2 places it alone and §8.10 clips it. The break was NEEDED and
                        // not taken, which is why the trigger is not worded the other way.
                        Text("A1", DictionaryRun, WrapTopXf),

                        // B1 — the same words with spaces. The fill divides here and every line
                        // fits, so nothing on the page looks wrong; the division is still only at
                        // the spaces, which is the same deviation seen from its tidy end.
                        Text("B1", DictionaryWords, WrapTopXf),

                        // C1 — one word, narrower than the column. It needed no break and took
                        // none, so it was rendered faithfully and owes nothing however much Thai it
                        // holds. Without this cell the trigger could be "the text carries the
                        // script" and every assertion here would still pass.
                        Text("C1", DictionaryFits, WrapTopXf),

                        // D1 — the ordinary case: Latin prose the fill divides three ways, in a cell
                        // that took a soft break and carries no dictionary script. Without it the
                        // trigger could be "the fill broke something" and, again, nothing would say
                        // so.
                        Text("D1", GreedyProse, WrapTopXf)),
                ]),
        ],
        WrapGreedy =>
        [
            // §8.5 step 2 across the six shapes that differ. Four twenty-character columns and two
            // 90 pt rows, so a filled block of up to six lines sits inside its cell and only the
            // cell the fill cannot narrow is clipped. Four and not six columns because six of these
            // widths is 652.5 pt against a body of 494.48, and the sheet would paginate — a second
            // page proves nothing here and would make every assertion name a page as well as a cell.
            // The three cells that are variations on A1 sit UNDER it, in its own column, so the
            // golden shows one text filled to three widths at one x origin.
            Worksheet(
                "Greedy",
                index: 0,
                columns: [Span(1, 4, TwentyChars)],
                rows:
                [
                    Row(
                        1,
                        GreedyRowHeightPt,

                        // A1 — the fill itself: prose with no hard break, divided at its spaces,
                        // every line inside `wIn`.
                        Text("A1", GreedyProse, WrapTopXf),

                        // B1 — step 1 then step 2, in that order and over one string: the LF ends a
                        // line whatever room is left on it, and each half is filled on its own.
                        Text("B1", GreedyHardAndSoft, WrapTopXf),

                        // C1 — the line no fill can narrow. §8.5 step 2's own sentence: "a single
                        // break-unit wider than the line is placed alone and overflows (clipped by
                        // §8.10)". The one cell of this workbook that carries a wrapper.
                        Text("C1", UnbreakableToken, WrapTopXf),

                        // D1 — §8.2's justify row: it "implies wrap even if wrapText=0", so this
                        // cell reaches §8.5 without stating the flag and is filled exactly as A1 is.
                        // Its M4 fallback (left + W3010) is §8.2's and is unchanged by the fill.
                        Text("D1", GreedyProse, JustifyTopXf)),
                    Row(
                        2,
                        GreedyRowHeightPt,

                        // A2 — §8.4: "indent reduces `wIn` for wrapping purposes". A1's text under a
                        // four-unit indent, in A1's own column, so the fill has less room and breaks
                        // it in different places than the cell directly above it.
                        Text("A2", GreedyProse, WrapIndentTopXf),

                        // B2 — a hyphen ends a line, between two digits as well, where UAX #14 keeps
                        // the number whole. C2 — an en dash ends none, where UAX #14 lets it.
                        Text("B2", GreedyHyphens, WrapTopXf),
                        Text("C2", GreedyDash, WrapTopXf),

                        // D2 — §8.2's distributed row is "like justify", so it implies wrap too and
                        // takes the same M4 fallback. A1's text again, under D1: the two M4 rows
                        // must fill alike, and alike with the cell that states the flag outright.
                        Text("D2", GreedyProse, DistributedTopXf)),
                ]),
        ],
        WrapHardLf =>
        [
            // §8.5 step 1 across the four shapes that differ. Four 20-character columns and one 60 pt
            // row, so a two-line block sits inside its cell and only C1's long line is clipped.
            Worksheet(
                "HardLf",
                index: 0,
                columns: [Span(1, 4, TwentyChars)],
                rows:
                [
                    Row(
                        1,
                        TallRowHeightPt,

                        // A1 — OPEN-7's probe cell: Alt+Enter text with wrap CLEARED. Excel prints it
                        // on one line.
                        Text("A1", TwoLines, TopXf),

                        // B1 — the same text with wrap set: two lines.
                        Text("B1", TwoLines, WrapTopXf),

                        // C1 — a wrapped line no hard break divides and no soft break can, in this
                        // release. Drawn whole, clipped by §8.10, and recorded `unsupported`.
                        Text("C1", LongLine, WrapTopXf),

                        // D1 — text opening with a break in a cell that does not wrap: the break is
                        // nothing there, so the text stands on the first line.
                        Text("D1", LeadingBreak, TopXf)),
                ]),
        ],
        ShrinkToFit =>
        [
            // OPEN-4's rig geometry: one string, three columns, the three outcomes §8.7 has.
            Worksheet(
                "Widths",
                index: 0,
                columns: [.. ShrinkColumnChars.Select((chars, at) => Span(at + 1, at + 1, chars))],
                rows:
                [
                    PlainRow(
                        1,
                        Text("A1", ShrinkProbe, ShrinkXf),
                        Text("B1", ShrinkProbe, ShrinkXf),
                        Text("C1", ShrinkProbe, ShrinkXf)),
                ]),

            // The rules around the search: step 1's early exit, the widest-line rule, the
            // precondition that excludes a wrapped cell, and §8.1's "no shrink-that-fits".
            Worksheet(
                "Cases",
                index: 1,
                columns: [Span(1, 3, TwentyChars), Span(4, 4, ShrinkColumnChars[0])],
                rows:
                [
                    Row(
                        1,
                        TallRowHeightPt,
                        Text("A1", ShrinkFits, ShrinkXf),
                        Text("B1", ShrinkMultiLine, ShrinkXf),
                        Text("C1", LongLine, ShrinkWrapXf),
                        Number("D1", WideNumber, ShrinkXf)),
                ]),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY wrap/shrink fixture."),
    };

    /// <summary>The committed <c>input.xlsx</c> of one fixture, written from its declaration.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    internal static byte[] Workbook(string fixture)
    {
        IReadOnlyList<Sheet> sheets = Worksheets(fixture);

        List<ZipEntrySpec> entries =
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(sheets.Count)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheets)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels(sheets.Count)),
        ];

        for (int index = 0; index < sheets.Count; index++)
        {
            entries.Add(ZipEntrySpec.Text(
                string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{index + 1}.xml"),
                WorksheetPart(sheets[index])));
        }

        entries.Add(ZipEntrySpec.Text("xl/styles.xml", StylesPart()));
        return ZipBuilder.BuildStored([.. entries]);
    }

    /// <summary>The <c>cellXfs</c> a fixture's cells address, as FS-01 §6.2 resolves them.</summary>
    /// <returns>The formats, by index.</returns>
    internal static IReadOnlyList<CellFormat> Formats() => [.. CellFormats.Select(static entry => entry.Record)];

    /// <summary>
    /// One <c>xf</c> that states an <c>alignment</c> and nothing else, as markup and as the record
    /// FS-01 §6.2 resolves it to.
    /// </summary>
    /// <remarks>
    /// The index each of these lands at is <see cref="CellFormats"/>' own order, and the
    /// <c>…Xf</c> constants name it; <c>WrapShrinkFixtureRegeneration</c> checks that each constant
    /// addresses the record it claims, so a row inserted above one cannot silently renumber the
    /// cells that address it.
    /// </remarks>
    private static (CellFormat Record, string Xml) Aligned(
        bool wrapText = false,
        bool shrinkToFit = false,
        VerticalAlignment vertical = VerticalAlignment.Bottom,
        HorizontalAlignment horizontal = HorizontalAlignment.General,
        int indent = 0)
    {
        var xml = new StringBuilder();
        xml.Append("<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment");

        // §8.2's default is `general` and FS-01 §6.8 stores the schema default for an `alignment`
        // that states no `horizontal`, so a row that wants the default states nothing — the same
        // arrangement `vertical` takes below.
        if (horizontal != HorizontalAlignment.General)
        {
            xml.Append(CultureInfo.InvariantCulture, $" horizontal=\"{Token(horizontal)}\"");
        }

        // §8.3's default is `bottom`, and FS-01 §6.8 stores the schema default for an `alignment`
        // that states no `vertical` — so a row that wants the default states nothing.
        if (vertical != VerticalAlignment.Bottom)
        {
            xml.Append(CultureInfo.InvariantCulture, $" vertical=\"{Token(vertical)}\"");
        }

        if (wrapText)
        {
            xml.Append(" wrapText=\"1\"");
        }

        if (indent != 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $" indent=\"{indent}\"");
        }

        if (shrinkToFit)
        {
            xml.Append(" shrinkToFit=\"1\"");
        }

        xml.Append("/></xf>");

        return (
            new CellFormat(
                0,
                0,
                0,
                0,
                CellAlignment.Default with
                {
                    WrapText = wrapText,
                    ShrinkToFit = shrinkToFit,
                    Vertical = vertical,
                    Horizontal = horizontal,
                    Indent = indent,
                },
                CellProtection.Default,
                StyleXfId: 0),
            xml.ToString());
    }

    private static string Token(HorizontalAlignment alignment) => alignment switch
    {
        HorizontalAlignment.Left => "left",
        HorizontalAlignment.Justify => "justify",
        HorizontalAlignment.Distributed => "distributed",
        _ => throw new ArgumentOutOfRangeException(
            nameof(alignment),
            alignment,
            "Only the three rows these fixtures state are spelled here; add the token with the cell that needs it."),
    };

    private static string Token(VerticalAlignment alignment) => alignment switch
    {
        VerticalAlignment.Top => "top",
        VerticalAlignment.Center => "center",
        VerticalAlignment.Bottom => "bottom",
        VerticalAlignment.Justify => "justify",
        VerticalAlignment.Distributed => "distributed",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "FS-01 §6.8 defines five."),
    };

    private static Sheet Worksheet(
        string name,
        int index,
        IReadOnlyList<ColumnSpan> columns,
        IReadOnlyList<Row> rows) => new(
        index,
        SheetId: index + 1,
        name,
        SheetKind.Worksheet,
        SheetVisibility.Visible,
        RightToLeft: false,
        new SheetFormat(
            DefaultRowHeightPt: DefaultRowHeightPt,
            CustomHeight: false,
            BaseColumnWidth: null,
            DefaultColumnWidthChars: null,
            ZeroHeight: false),
        columns,
        rows,
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        A4Portrait(),
        SheetDetections.None,
        Drawings: []);

    private static ColumnSpan Span(int min, int max, double widthChars) => new(
        min,
        max,
        widthChars,
        Hidden: false,
        CustomWidth: true,
        StyleXf: null,
        OutlineLevel: 0);

    private static Row PlainRow(int index1, params Cell[] cells) => new(
        index1,
        HeightPt: null,
        Hidden: false,
        CustomHeight: false,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    private static Row Row(int index1, double heightPt, params Cell[] cells) => new(
        index1,
        heightPt,
        Hidden: false,
        CustomHeight: true,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    private static Cell Text(string a1, string text, int? style = null) =>
        new(TestSheets.Ref(a1), new CellValue.Text(RichText.Plain(text)), style, Formula: null);

    private static Cell Number(string a1, double value, int? style = null) =>
        new(TestSheets.Ref(a1), new CellValue.Number(value), style, Formula: null);

    private static PageSetup A4PageSetup { get; } = new(
        PaperSize: 9,
        PaperWidth: null,
        PaperHeight: null,
        Orientation: null,
        Scale: null,
        FitToWidth: null,
        FitToHeight: null,
        FirstPageNumber: null,
        UseFirstPageNumber: null,
        PageOrder: null,
        Errors: null,
        BlackAndWhite: null,
        Draft: null,
        CellComments: null);

    private static PrintSettings A4Portrait() => new(
        FitToPage: null,
        A4PageSetup,
        PrintOptions: null,
        new PageMargins(0.7, 0.7, 0.75, 0.75, 0.3, 0.3),
        HeaderFooter: null,
        RowBreaks: [],
        ColumnBreaks: []);

    private static string ContentTypes(int sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        xml.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append("""<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        for (int index = 1; index <= sheets; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/worksheets/sheet{index}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        }

        xml.Append("""<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string WorkbookRels(int sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (int index = 1; index <= sheets; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{index}" Type="{Relationships}/worksheet" Target="worksheets/sheet{index}.xml"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets + 1}" Type="{Relationships}/styles" Target="styles.xml"/>""");
        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string WorkbookPart(IReadOnlyList<Sheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<workbook xmlns="{Main}" xmlns:r="{Relationships}"><sheets>""");
        for (int index = 0; index < sheets.Count; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{Escape(sheets[index].Name)}" sheetId="{index + 1}" r:id="rId{index + 1}"/>""");
        }

        xml.Append("</sheets></workbook>");
        return xml.ToString();
    }

    private static string WorksheetPart(Sheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{AddressedExtent(sheet)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<sheetFormatPr defaultRowHeight="{Number(sheet.Format.DefaultRowHeightPt!.Value)}"/>""");

        if (sheet.Columns.Count > 0)
        {
            xml.Append("<cols>");
            foreach (ColumnSpan span in sheet.Columns)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<col min="{span.Min}" max="{span.Max}" width="{Number(span.WidthChars!.Value)}" customWidth="1"/>""");
            }

            xml.Append("</cols>");
        }

        xml.Append("<sheetData>");
        foreach (Row row in sheet.Rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row.Index1}" """);
            if (row.HeightPt is double height)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""ht="{Number(height)}" """);
            }

            if (row.CustomHeight)
            {
                xml.Append("""customHeight="1" """);
            }

            xml.Length--;
            xml.Append('>');
            foreach (Cell cell in row.Cells)
            {
                xml.Append(CellXml(cell));
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        PageMargins margins = sheet.Print!.PageMargins!;
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<pageMargins left="{Number(margins.Left!.Value)}" right="{Number(margins.Right!.Value)}" top="{Number(margins.Top!.Value)}" bottom="{Number(margins.Bottom!.Value)}" header="{Number(margins.Header!.Value)}" footer="{Number(margins.Footer!.Value)}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<pageSetup paperSize="{sheet.Print!.PageSetup!.PaperSize!.Value}"/>""");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    private static string CellXml(Cell cell)
    {
        string reference = cell.Ref.ToA1();
        string style = cell.XfIndex is int index
            ? string.Create(CultureInfo.InvariantCulture, $" s=\"{index}\"")
            : string.Empty;

        return cell.Value switch
        {
            CellValue.Text text =>
                $"<c r=\"{reference}\"{style} t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(Concatenated(text.Value))}</t></is></c>",
            CellValue.Number number =>
                $"<c r=\"{reference}\"{style}><v>{Number(number.Value)}</v></c>",
            _ => $"<c r=\"{reference}\"{style}/>",
        };
    }

    /// <summary>The one font these fixtures use, and the smallest <c>styles.xml</c> Excel accepts.</summary>
    private static string StylesPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append("""<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>""");
        xml.Append("""<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");

        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{CellFormats.Length}">""");
        foreach ((_, string entry) in CellFormats)
        {
            xml.Append(entry);
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    private static string AddressedExtent(Sheet sheet)
    {
        int top = int.MaxValue;
        int left = int.MaxValue;
        int bottom = 0;
        int right = 0;

        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                top = Math.Min(top, cell.Ref.Row1);
                left = Math.Min(left, cell.Ref.Col1);
                bottom = Math.Max(bottom, cell.Ref.Row1);
                right = Math.Max(right, cell.Ref.Col1);
            }
        }

        return bottom == 0
            ? "A1"
            : $"{new CellRef(top, left).ToA1()}:{new CellRef(bottom, right).ToA1()}";
    }

    private static string Number(double value) => value.ToString("0.##########", CultureInfo.InvariantCulture);

    private static string Concatenated(RichText text) =>
        string.Concat(text.Runs.Select(static run => run.Text));

    /// <summary>
    /// XML-escapes a string, and writes the hard break as the numeric character reference
    /// <c>&amp;#10;</c>.
    /// </summary>
    /// <remarks>
    /// A literal U+000A inside an element is subject to XML's own line-ending normalization, so what
    /// a parser hands back for it depends on what preceded it in the byte stream. A character
    /// reference is not: <c>&amp;#10;</c> is U+000A after normalization has already run, on every
    /// conforming parser. §8.5 step 1's whole subject is that character, so the fixture states it in
    /// the one spelling that cannot be re-folded.
    /// </remarks>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\n", "&#10;", StringComparison.Ordinal);
}
