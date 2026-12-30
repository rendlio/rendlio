using System.IO.Compression;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-09 §4's exit-2 rung read from both verbs over <b>every</b> committed workbook fixture:
/// <c>diagnose</c> reaches <c>unsupported-content</c> exactly when <c>convert</c> does, except on the
/// rows this class states and for the reason it states them (RE-1458).
/// </summary>
/// <remarks>
/// <para>
/// <b>What it is for.</b> FS-09 §4 gives <c>diagnose</c>'s exit 2 one meaning — "this file contains
/// content Rendlio Sheets would not fully render" — so a file a conversion refuses at that rung and a
/// diagnose calls clean is two verdicts for one file, which is the silence FS-00 §7 calls a defect.
/// Eight committed fixtures were exactly that on <c>657d9d750</c>, over nine registered ids raised
/// only by stage-3/4 code FS-09 §5 never ran, and <b>nothing in the tree could see it</b>: the eight
/// READMEs did not mention <c>diagnose</c> and no suite drove both verbs over one workbook. This
/// sweep is what makes the next one red instead of quiet — the shape RE-1395 pinned its sparkline
/// pass in, widened from one fixture to the whole corpus of committed inputs.
/// </para>
/// <para>
/// <b>Why the whole set and not a list.</b> A named list would cover the fixtures whose authors
/// thought about <c>diagnose</c>, which is precisely the set that was never the problem: every one of
/// the eight belonged to a front — print settings, format codes, text shaping — whose fixtures were
/// written against <c>convert</c> alone. A fixture added tomorrow for a fifth such front is covered
/// here on the day it lands, without anyone remembering to add it.
/// </para>
/// <para>
/// <b>Only the rung, deliberately.</b> The two verbs do not produce the same report and are not
/// asked to: <c>diagnose</c> keeps <c>rendered</c> entries FS-09 §3 drops from a conversion, counts a
/// header/footer string once per slot §11.3 can select where a conversion counts the slots its pages
/// selected, and runs over every sheet where a conversion runs over §4.3's selection. What FS-09 §4
/// makes a contract is the verdict, so the verdict is what this compares. The rung below it —
/// <c>warnings</c>/1, which a diagnose still under-reports for the layout ids that need a page — is
/// out of this sweep's scope and named in RE-1458.
/// </para>
/// <para>
/// <b>The conversions are real conversions.</b> Each fixture is converted to a PDF in a scratch
/// directory that is deleted immediately, because FS-09 §4's verdict is a property of the run that
/// wrote the document and a pipeline stopped early would answer for a run nobody makes. That is what
/// this class costs, and the cost is the point. <see cref="WorkbookInspectionTests"/> asks the same
/// question of the handful of workbooks its own rows name; what this adds is that nobody has to have
/// named the workbook.
/// </para>
/// <para>
/// <b>Both verbs are given no formula engine</b> — <see cref="RecalcEngineSources.None"/>, FS-11
/// §2.7 (g) case 1 — because this assembly's rule is to state the source or assert something true
/// in both worlds, and a CF expression rule is exactly what reads one way on a checkout carrying no
/// shim and another on a runner that downloaded it. Stating it makes the sweep the same assertion on
/// every box; the two verbs then agree with each other by construction of the source, which is the
/// equality this class is about.
/// </para>
/// <para>
/// <b>And the committed fixtures are not the whole of it.</b> FS-09 §5 states where the two verbs
/// part and why, and the shapes it argues about are mostly ones no committed workbook carries — a
/// header string §11.3 cannot select, a format code only a blank cell names. Those are pinned by
/// <see cref="A_one_edit_probe_reaches_the_rung_FS09_section_5_states_for_it"/>, each probe one edit
/// to a committed package, so the sentences §5 writes about them are measured rather than argued.
/// </para>
/// </remarks>
public sealed class DiagnoseConvertRungTests
{
    /// <summary>
    /// The committed fixtures whose two verbs are <em>meant</em> to differ on FS-09 §4's exit-2
    /// rung, each with the sentence that makes the difference a design rather than a defect.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every row is also stated in the fixture's own README, which is the surface the next author of
    /// that area reads, and <see cref="Every_stated_row_is_stated_in_its_README_too"/> holds the two
    /// together; this table is what makes the README falsifiable. A row that stops disagreeing fails
    /// <see cref="The_two_verbs_agree_on_the_exit_2_rung"/> — which asserts the difference for a
    /// stated fixture rather than excusing it — so the table cannot outlive its reason.
    /// </para>
    /// <para>
    /// <b>Three shapes, and only three.</b> FS-10 §2's pre-flight: the workbook has no sheet with
    /// printable content, so a <em>conversion</em> never reaches FS-09 §4's ladder at all and answers
    /// <c>invalid-input</c>/3, while the diagnose it cannot stop reads the ladder normally. FS-09
    /// <b>OPEN-6</b>'s text half: the only unsupported ids are FS-06's two text readings, which FS-09
    /// §5 rules outside a diagnose — one turns on this host's fonts rather than on the file, the other
    /// on which cells a run shapes. And FS-05's chart sentence: a <c>c:barChart</c>, <c>c:lineChart</c>,
    /// <c>c:areaChart</c>, <c>c:pieChart</c> or <c>c:scatterChart</c> a conversion draws and grades, which a verb that runs no LAYOUT offers to no
    /// renderer and so leaves at §12's <c>W4021</c> with every construct of the part
    /// <c>unsupported</c> — FS-05 Open 32 (l)'s documented fallback.
    /// </para>
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> Stated = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["PARSE/cli-diagnose"] =
            "no sheet carries printable content, so a conversion is refused by FS-10 §2's pre-flight "
            + "(invalid-input, exit 3) before FS-09 §4's ladder is read at all; the diagnose reads it "
            + "and finds the chartsheet, dialog sheet and macro sheet unsupported.",
        ["PARSE/strict-namespace"] =
            "a conversion refuses a strict workbook by name (FS-10 §2, exit 3) before the ladder is "
            + "read, and diagnose answers the ladder.",
        ["PARSE/workbook-sheets"] =
            "same pre-flight; this is the workbook PARSE/cli-diagnose is a byte-for-byte copy of.",
        ["TXT/cjk-detect"] =
            "its only unsupported id is F-TXT-cjk, whose refusal is 'no face in this run's resolved "
            + "stack covers these characters' — a fact about the host's fonts and not about the file, "
            + "which FS-09 §5 rules outside a diagnose (FS-09 OPEN-6).",
        ["TXT/linebreak-uax14"] =
            "same: F-TXT-cjk alone, and the same ruling.",
        ["TXT/rtl-detect-m1"] =
            "its only unsupported id is F-TXT-rtl, a fact about the file's characters that FS-06 §6.3 "
            + "nonetheless raises once per shaped cell — and which cells a run shapes is FS-03 §4's "
            + "answer, the half of FS-09 OPEN-6 still open.",
        ["CHT/area-basic"] =
            "an area chart, and an area plot beside a line plot on one axis pair, that ChartRenderer "
            + "draws: the conversion grades what it drew and refuses nothing, while a diagnose runs no "
            + "LAYOUT, offers the parts to no renderer and keeps FS-05 §12's sentence — W4021 and every "
            + "construct unsupported (FS-05 Open 32 (l)).",
        ["CHT/bar-clustered-negative"] =
            "a c:barChart ChartRenderer draws: the conversion grades what it drew and refuses nothing, "
            + "while a diagnose runs no LAYOUT, offers the part to no renderer and keeps FS-05 §12's "
            + "sentence — W4021 and every construct unsupported (FS-05 Open 32 (l)).",
        ["CHT/category-label-skip"] =
            "same, over two clustered column charts whose sixty category labels §5 thins by its own "
            + "formula and by an explicit c:tickLblSkip, which the conversion draws and a diagnose "
            + "leaves at FS-05 §12's sentence.",
        ["CHT/column-clustered-basic"] =
            "same: a clustered column chart the conversion draws and a diagnose leaves at FS-05 §12's "
            + "sentence.",
        ["CHT/data-labels-defaults"] =
            "same, over eighteen charts of the five drawn families, each converted with its labels "
            + "approximated (W4013) and left by a diagnose at FS-05 §12's sentence.",
        ["CHT/date-axis"] =
            "same, for a c:lineChart: three line charts on a c:dateAx, which the conversion draws with "
            + "the date axis as a category axis (W4017) and a diagnose leaves at FS-05 §12's sentence.",
        ["CHT/legend-positions"] =
            "same, over eight clustered column charts whose legends sit at every c:legendPos, overlay "
            + "the plot, wrap and clip (W4012) — all drawn by the conversion, all left at FS-05 §12's "
            + "sentence by a diagnose.",
        ["CHT/line-markers-gaps"] =
            "same: three line charts with markers, one per c:dispBlanksAs value, which the conversion "
            + "draws and a diagnose leaves at FS-05 §12's sentence.",
        ["CHT/manual-layout"] =
            "same, over three clustered column charts carrying manual layouts and data labels.",
        ["CHT/no-cache-detect"] =
            "same, over two clustered column charts — one whose series carries no value cache, which "
            + "the conversion draws as no-data with W4001, and one stating no series at all.",
        ["CHT/numfmt-sourcelinked"] =
            "same, over four clustered column charts whose axis labels FS-05 §5 formats through FS-02 "
            + "— linked, explicit, absent, and dates — which the conversion draws and a diagnose "
            + "leaves at FS-05 §12's sentence.",
        ["CHT/scatter-styles"] =
            "the same sentence for FS-05 §3.5's family: seven c:scatterChart parts the conversion draws "
            + "and grades — W4004, W4009, W4014, W4001 and W4010 at info and warn, nothing unsupported "
            + "— which a diagnose offers to no renderer and leaves at FS-05 §12's sentence.",
        ["CHT/series-color-cycle"] =
            "same: an eighteen-series line chart the conversion draws, clipping its legend with W4012, "
            + "and a diagnose leaves at FS-05 §12's sentence.",
        ["CHT/smooth-curves"] =
            "same, over two line and two scatter charts the conversion draws straight (W4004).",
        ["CHT/title-legend-text"] =
            "same, over one clustered column chart with a two-run rich title and its own text "
            + "properties on both axes and the legend, which the conversion draws with two W4010s and "
            + "a diagnose leaves at FS-05 §12's sentence.",
        ["LAY/hash-hinting-budget"] =
            "same bytes as CHT/date-axis, so the same three line charts and the same reason.",
        ["CHT/pie-explosion"] =
            "same, over five pie charts since RE-1163 drew FS-05 §3.3's pie: the conversion reports "
            + "the four explosions and the five label sets approximated (W4007, W4013) and refuses "
            + "nothing, while a diagnose leaves all five at FS-05 §12's sentence.",
        ["CHT/pie-firstsliceang"] =
            "same, over the three pies of FS-05 §3.3's render fixture.",
        ["REAL/yearly-budget"] =
            "same: a whole workbook whose summary has one clustered column chart, and nothing else that either "
            + "verb refuses.",
    };

    /// <summary>
    /// The one-edit probes, each a shape FS-09 §5 makes a statement about and no committed workbook
    /// carries, with the rung it states for each verb.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every probe is <see cref="ProbeBase"/> with one edit — a <c>headerFooter</c> element added to
    /// its worksheet (with the <c>pageSetup</c> that states its first page number, where the probe
    /// turns on one), or a <c>[DBNum1]</c> format code added to its style table with or without a
    /// cell that names it — so a probe that moves a rung moves it for the reason its name gives. The
    /// three controls are the shapes both verbs must refuse; without them a probe answering
    /// "not refused" twice could be a build that refuses nothing.
    /// </para>
    /// <para>
    /// The four that are meant to differ are two of FS-09 §5's places where the verbs part. Three
    /// are the header/footer page residue: §11.3's attributes make a string selectable and a
    /// diagnose reads it, while the page count — one here — and the logical number that page takes
    /// decide that no page takes it, so the conversion never tokenises it. The fourth is the
    /// format-code pass's cell set: a value in a hidden row is a value the file holds, and a cell no
    /// page lays out, so only the diagnose compiles its code. They are asserted as the difference,
    /// so the day either verb's reading moves they redden rather than rot.
    /// </para>
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, Probe> Probes = new Dictionary<string, Probe>(StringComparer.Ordinal)
    {
        ["control: a picture in the odd header"] = new(
            Diagnosed: true,
            Converted: true,
            HeaderFooter: "<headerFooter><oddHeader>&amp;C&amp;G</oddHeader></headerFooter>"),
        ["a picture in an even header no page can select"] = new(
            Diagnosed: false,
            Converted: false,
            HeaderFooter: "<headerFooter><oddHeader>&amp;CPlain</oddHeader><evenHeader>&amp;C&amp;G</evenHeader></headerFooter>"),
        ["a path in a first footer no page can select"] = new(
            Diagnosed: false,
            Converted: false,
            HeaderFooter: "<headerFooter><oddFooter>&amp;CPlain</oddFooter><firstFooter>&amp;C&amp;Z</firstFooter></headerFooter>"),
        ["page residue: an even header a one-page sheet never takes"] = new(
            Diagnosed: true,
            Converted: false,
            HeaderFooter: "<headerFooter differentOddEven=\"1\"><oddHeader>&amp;CPlain</oddHeader><evenHeader>&amp;C&amp;G</evenHeader></headerFooter>"),
        ["page residue: an odd header a one-page sheet under differentFirst never takes"] = new(
            Diagnosed: true,
            Converted: false,
            HeaderFooter: "<headerFooter differentFirst=\"1\"><oddHeader>&amp;C&amp;G</oddHeader><firstHeader>&amp;CPlain</firstHeader></headerFooter>"),

        // FS-03 §11.3 reads parity off the LOGICAL page number, so a sheet whose one page is
        // numbered 2 takes the even pair and never the odd one — the case FS-09 §5's page-residue
        // bullet names as "one whose only page takes an even logical number".
        ["control: an even header the one page takes when the sheet starts on page 2"] = new(
            Diagnosed: true,
            Converted: true,
            HeaderFooter: "<pageSetup firstPageNumber=\"2\" useFirstPageNumber=\"1\"/><headerFooter differentOddEven=\"1\"><oddHeader>&amp;CPlain</oddHeader><evenHeader>&amp;C&amp;G</evenHeader></headerFooter>"),
        ["page residue: an odd header a sheet starting on page 2 under differentOddEven never takes"] = new(
            Diagnosed: true,
            Converted: false,
            HeaderFooter: "<pageSetup firstPageNumber=\"2\" useFirstPageNumber=\"1\"/><headerFooter differentOddEven=\"1\"><oddHeader>&amp;C&amp;G</oddHeader><evenHeader>&amp;CPlain</evenHeader></headerFooter>"),
        ["control: an era code on a cell carrying a value"] = new(
            Diagnosed: true,
            Converted: true,
            EraFormat: true,
            CellB1: "<c r=\"B1\" s=\"1\"><v>1</v></c>"),
        ["an era code on an xf no cell names"] = new(
            Diagnosed: false,
            Converted: false,
            EraFormat: true),
        ["an era code on an xf only a blank cell names"] = new(
            Diagnosed: false,
            Converted: false,
            EraFormat: true,
            CellB1: "<c r=\"B1\" s=\"1\"/>"),
        ["cell residue: an era code only a hidden row's cell carries"] = new(
            Diagnosed: true,
            Converted: false,
            EraFormat: true,
            Row4: "<row r=\"4\" hidden=\"1\"><c r=\"A4\" s=\"1\"><v>1</v></c></row>"),
    };

    /// <summary>
    /// The package every probe is one edit of: one worksheet, three inline-string cells in
    /// <c>A1:A3</c>, one <c>xf</c> and no print settings — a workbook neither verb refuses.
    /// </summary>
    private const string ProbeBase = "PDF/workbook-to-pdf";

    /// <summary>
    /// FS-09 §4's sentence for a diagnose's exit 2, which FS-09 §5's OPEN-6 paragraph and FS-10 §3's
    /// <c>diagnose</c> bullet carry word for word.
    /// </summary>
    private const string ExitTwoSentence =
        "Exit 2 from a `diagnose` is a statement about the file — it holds content Rendlio Sheets "
        + "would not fully render — and not a forecast of a conversion's exit: a conversion that "
        + "selects every sheet reaches the same rung except in the cases FS-09 §5 lists where the two "
        + "verbs part, each with its reason, and every committed workbook fixture that shows one of "
        + "those cases is a stated row of `DiagnoseConvertRungTests`; a `diagnose` below 2 is not the "
        + "claim that a conversion will be.";

    /// <summary>Every committed fixture directory that holds an <c>input.xlsx</c>, as <c>AREA/name</c>.</summary>
    /// <remarks>
    /// Walked off disk rather than listed, which is the whole design: a fixture added for a front
    /// nobody thought to sweep is swept on the day it lands. Ordinal order, so a failure names the
    /// same fixture on every host.
    /// </remarks>
    public static TheoryData<string> Workbooks
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string fixture in CommittedWorkbooks())
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    /// <summary>The names of <see cref="Probes"/>, in ordinal order.</summary>
    public static TheoryData<string> ProbeNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string name in Probes.Keys.Order(StringComparer.Ordinal))
            {
                data.Add(name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void The_two_verbs_agree_on_the_exit_2_rung(string fixture)
    {
        string input = Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

        bool diagnosed = Refused(Diagnose(input));
        bool converted = Refused(Convert(input));

        if (Stated.TryGetValue(fixture, out string? reason))
        {
            diagnosed.ShouldNotBe(
                converted,
                $"{fixture} is a stated exception and no longer differs — delete its row here and "
                + $"the sentence in its README. The row said: {reason}");
            return;
        }

        diagnosed.ShouldBe(
            converted,
            $"FS-09 §4 gives diagnose's exit 2 one meaning — 'this file contains content Rendlio "
            + $"Sheets would not fully render' — so {fixture} may not be unsupported-content from one "
            + "verb and clean from the other. Either the refusal is knowable without a page and FS-09 "
            + "§5 owes it a pass, or it is not and this fixture owes a row in DiagnoseConvertRungTests "
            + "and a sentence in its README (FS-09 OPEN-6). A chart a conversion now draws is the "
            + "second case on FS-05 Open 32 (l)'s ground, stated as the CHT rows here are.");
    }

    [Theory]
    [MemberData(nameof(ProbeNames))]
    public void A_one_edit_probe_reaches_the_rung_FS09_section_5_states_for_it(string name)
    {
        Probe probe = Probes[name];
        using var scratch = new OutputDirectory();
        string input = probe.Build(scratch.PathTo("probe.xlsx"));

        Refused(Diagnose(input)).ShouldBe(
            probe.Diagnosed,
            $"diagnose over '{name}': FS-09 §5 states this shape's rung, and the pass that reads it is "
            + "the one to look at — the header/footer strings §11.3's attributes make selectable, or "
            + "the codes the file's non-blank cells name.");

        Refused(Convert(input)).ShouldBe(
            probe.Converted,
            $"convert over '{name}': the conversion's own reading moved, and FS-09 §5's sentence about "
            + "this shape moves with it.");
    }

    [Fact]
    public void Every_stated_row_names_a_committed_fixture()
    {
        IReadOnlyList<string> committed = CommittedWorkbooks();

        foreach (string fixture in Stated.Keys)
        {
            committed.ShouldContain(
                fixture,
                $"{fixture} is stated as an exception here and has no committed input.xlsx; a row "
                + "that names nothing exempts nothing.");
        }
    }

    [Fact]
    public void Every_stated_row_is_stated_in_its_README_too()
    {
        // The README is where the next author of the area reads why its two verbs differ, so a row
        // added here without the sentence there would be a difference that is stated to the suite
        // and to nobody else.
        foreach (string fixture in Stated.Keys)
        {
            // The whole workbooks under REAL/ share the one README of their folder.
            string home = fixture.StartsWith("REAL/", StringComparison.Ordinal) ? "REAL" : fixture;
            string readme = File.ReadAllText(Path.Combine(RepoPaths.Fixture(home), "README.md"));

            readme.Contains("## Both verbs", StringComparison.Ordinal).ShouldBeTrue(
                $"{fixture}'s README has no '## Both verbs' section, and this table states it as a "
                + "fixture whose two verbs differ by design.");

            readme.Contains(nameof(DiagnoseConvertRungTests), StringComparison.Ordinal).ShouldBeTrue(
                $"{fixture}'s README does not name {nameof(DiagnoseConvertRungTests)}, so its reader "
                + "cannot find the row that holds the difference.");
        }
    }

    [Fact]
    public void The_exit_2_sentence_is_one_sentence_at_its_three_sites()
    {
        // What a diagnose's exit 2 claims is stated where a reader of each document meets it — FS-09
        // §4's ladder, §5's ruling on the text readings, FS-10 §3's command — and three copies of a
        // contract drift unless they are held to one spelling. This class is the one the sentence
        // names, so it is where the spelling is held.
        string fs09 = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "FS", "FS-09-compat-report.md"));
        string fs10 = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "FS", "FS-10-cli.md"));

        Occurrences(fs09).ShouldBe(
            2,
            "FS-09 states a diagnose's exit 2 in §4 and again in §5's OPEN-6 paragraph, in one sentence.");
        Occurrences(fs10).ShouldBe(
            1,
            "FS-10 §3's diagnose bullet carries FS-09 §4's sentence for exit 2, word for word.");

        static int Occurrences(string text)
        {
            int count = 0;
            for (int at = text.IndexOf(ExitTwoSentence, StringComparison.Ordinal);
                at >= 0;
                at = text.IndexOf(ExitTwoSentence, at + ExitTwoSentence.Length, StringComparison.Ordinal))
            {
                count++;
            }

            return count;
        }
    }

    [Fact]
    public void Adding_a_stated_exception_is_an_FS09_section_5_decision()
    {
        // A speed bump rather than a proof, and it is the one thing the theory above cannot be: that
        // theory already fails a row that stops disagreeing (ShouldNotBe), so a row cannot outlive
        // its reason — but it would pass a TWENTY-SIXTH row added to silence a real gap, because
        // silencing is exactly what a row does. This number is what makes that edit visible, and the
        // sentence beside it is what the next author has to answer before moving it. The eleventh
        // and twelfth answered it with FS-09 §5's own sentence: "A chart a conversion draws" is
        // stated for a family FS-05 draws, and since RE-1163 the pie is one.
        Stated.Count.ShouldBe(
            25,
            "twenty-five stated exceptions: three FS-10 §2 pre-flight refusals, where a conversion never "
            + "reaches FS-09 §4's ladder; the three FS-06 text-shaping workbooks FS-09 §5 rules "
            + "outside a diagnose; and nineteen fixtures whose charts a conversion draws and a diagnose "
            + "leaves at FS-05 §12's sentence (FS-05 Open 32 (l)) — eight of bar charts, four of "
            + "line charts, two of the line ones the same bytes under two paths, one of an area chart "
            + "beside an area-and-line combo, two of pies, one of scatters, "
            + "two of several families, and one whole workbook. A twenty-sixth is an "
            + "FS-09 §5 decision — either the refusal is knowable without a page and §5 owes it a "
            + "pass, or §5 owes it a sentence — and not a table edit.");
    }

    /// <summary>FS-09 §4's exit-2 rung for one run.</summary>
    private static bool Refused(ReportStatus status) => status == ReportStatus.UnsupportedContent;

    private static ReportStatus Diagnose(string input) =>
        ConversionEngine.Convert(
            new ConversionRequest
            {
                Input = Identify(input),
                Mode = ReportMode.Diagnose,

                // FS-04 §5.7's date, which the diagnose pipeline requires of its host since RE-1360
                // gave it FS-04 §3's rule collection. The same value the conversion below states, so
                // a timePeriod rule cannot decide the two verbs differently.
                Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
            },
            WorkbookInspection.ForFile(input, RecalcEngineSources.None),
            static _ => { }).Status;

    private static ReportStatus Convert(string input)
    {
        using var output = new OutputDirectory();

        return ConversionEngine.Convert(
            ConversionRun.Request(input, ConversionRun.Options()),
            WorkbookConversion.ForFile(
                input,
                ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName), null),

                RecalcEngineSources.None),
            static _ => { }).Status;
    }

    private static InputInfo Identify(string path) =>
        new(new string('0', 64), new FileInfo(path).Length, Path.GetFileName(path));

    private static IReadOnlyList<string> CommittedWorkbooks()
    {
        string root = Path.Combine(RepoPaths.Root, "spec", "fixtures");

        return
        [
            .. Directory.EnumerateFiles(root, "input.xlsx", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, Path.GetDirectoryName(path)!).Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// One edit of <see cref="ProbeBase"/>'s package, and the rung FS-09 §5 states for each verb.
    /// </summary>
    /// <param name="Diagnosed">Whether a diagnose of the probe reaches exit 2.</param>
    /// <param name="Converted">Whether a conversion of the probe reaches exit 2.</param>
    /// <param name="HeaderFooter">
    /// A <c>headerFooter</c> element appended to the worksheet — after the <c>pageSetup</c> that
    /// states its first page number, where the probe turns on one — or none.
    /// </param>
    /// <param name="EraFormat">
    /// Whether the style table gains <c>numFmt</c> 164 = <c>[DBNum1][$-804]0</c> — FS-02's
    /// <c>CjkEraModifier</c>, decided at compile — and a second <c>xf</c>, index 1, naming it.
    /// </param>
    /// <param name="CellB1">A <c>B1</c> cell added to row 1, or none.</param>
    /// <param name="Row4">A fourth row appended to <c>sheetData</c>, or none.</param>
    /// <remarks>
    /// Not a fixture — nothing but the theory above reads it, it is assembled into a scratch
    /// directory and deleted with it — so it needs no <c>spec/fixtures</c> directory, no README and
    /// no <c>spec/excel-verdicts.json</c> row, on the footing <see cref="WorkbookInspectionTests"/>'
    /// derived packages stand on.
    /// </remarks>
    private sealed record Probe(
        bool Diagnosed,
        bool Converted,
        string? HeaderFooter = null,
        bool EraFormat = false,
        string? CellB1 = null,
        string? Row4 = null)
    {
        /// <summary>Writes the probe's package to <paramref name="path"/>.</summary>
        /// <param name="path">Where the workbook is written.</param>
        /// <returns><paramref name="path"/>.</returns>
        internal string Build(string path)
        {
            using (ZipArchive source = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(ProbeBase), "input.xlsx")))
            using (FileStream file = File.Create(path))
            using (var target = new ZipArchive(file, ZipArchiveMode.Create))
            {
                foreach (ZipArchiveEntry entry in source.Entries)
                {
                    string content;
                    using (var reader = new StreamReader(entry.Open()))
                    {
                        content = reader.ReadToEnd();
                    }

                    content = entry.FullName switch
                    {
                        "xl/worksheets/sheet1.xml" => Sheet(content),
                        "xl/styles.xml" => Styles(content),
                        _ => content,
                    };

                    using Stream written = target.CreateEntry(entry.FullName, CompressionLevel.NoCompression).Open();
                    written.Write(System.Text.Encoding.UTF8.GetBytes(content));
                }
            }

            return path;
        }

        private string Sheet(string content)
        {
            if (CellB1 is not null)
            {
                content = Replace(content, "<dimension ref=\"A1:A3\"/>", "<dimension ref=\"A1:B3\"/>");
                content = Replace(content, "</is></c></row><row r=\"2\">", $"</is></c>{CellB1}</row><row r=\"2\">");
            }

            if (Row4 is not null)
            {
                content = Replace(content, "<dimension ref=\"A1:A3\"/>", "<dimension ref=\"A1:A4\"/>");
                content = Replace(content, "</row></sheetData>", $"</row>{Row4}</sheetData>");
            }

            return HeaderFooter is null
                ? content
                : Replace(content, "</sheetData></worksheet>", $"</sheetData>{HeaderFooter}</worksheet>");
        }

        private string Styles(string content)
        {
            if (!EraFormat)
            {
                return content;
            }

            content = Replace(
                content,
                "<fonts count=\"1\">",
                "<numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"[DBNum1][$-804]0\"/></numFmts><fonts count=\"1\">");

            return Replace(
                content,
                "<cellXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/></cellXfs>",
                "<cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>"
                + "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/></cellXfs>");
        }

        /// <summary>A replacement that fails the test rather than silently doing nothing.</summary>
        private static string Replace(string content, string find, string replacement)
        {
            content.Contains(find, StringComparison.Ordinal).ShouldBeTrue(
                $"{ProbeBase}'s package no longer carries '{find}', so the probe would not be one edit of it.");
            return content.Replace(find, replacement, StringComparison.Ordinal);
        }
    }
}
