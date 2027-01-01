using System.IO.Compression;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-09 §4's exit-2 rung read from both verbs over <b>every</b> committed workbook fixture:
/// <c>diagnose</c> reaches <c>unsupported-content</c> exactly when <c>convert</c> does, except in the
/// three cases of FS-09 §5 that a committed workbook shows, each read off the two reports (RE-1458).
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
    /// The cases of FS-09 §5 in which the two verbs part over a committed workbook. Each is read off the
    /// two reports and holds nothing else, so a workbook that shows one needs no entry here, and a
    /// difference that is none of them is red.
    /// </summary>
    private enum Parting
    {
        /// <summary>None of them: a defect, or a case FS-09 §5 has no sentence for.</summary>
        None,

        /// <summary>
        /// No sheet has printable content: FS-10 §2's pre-flight ends the conversion at
        /// <c>invalid-input</c>, exit 3, before FS-09 §4's ladder is read, and the diagnose reads it.
        /// </summary>
        NoPrintableSheet,

        /// <summary>
        /// The conversion refuses FS-06's two text readings and nothing else. One turns on the fonts of
        /// this host and the other on which cells a run shapes, and FS-09 §5 rules both outside a
        /// diagnose (OPEN-6).
        /// </summary>
        TextReadings,

        /// <summary>
        /// The diagnose refuses charts and nothing else, and the conversion says of each feature it refuses
        /// that it drew it, right or nearly. A diagnose runs no LAYOUT, so a chart keeps FS-05 §12's
        /// sentence there (FS-05 Open 32 (l)).
        /// </summary>
        DrawnChart,
    }

    /// <summary>
    /// The workbooks with nothing to print, by name: a conversion that says so of any other loses a whole
    /// document, and no report could tell the two apart.
    /// </summary>
    private static readonly string[] NothingToPrint =
    [
        "LAY/form-control-flagged",
        "PARSE/cli-diagnose",
        "PARSE/workbook-sheets",
    ];

    /// <summary>
    /// The one-edit probes, each a shape FS-09 §5 makes a statement about and no committed workbook
    /// carries, with the rung it states for each verb.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every probe is <see cref="ProbeBase"/> with one edit — a <c>headerFooter</c> element added to
    /// its worksheet (with the <c>pageSetup</c> that states its first page number, where the probe
    /// turns on one), or an <c>[ENG]</c> format code added to its style table with or without a
    /// cell that names it — so a probe that moves a rung moves it for the reason its name gives. The
    /// three controls are the shapes both verbs must refuse; without them a probe answering
    /// "not refused" twice could be a build that refuses nothing.
    /// </para>
    /// <para>
    /// The four that are meant to differ are two of FS-09 §5's places where the verbs part. Three
    /// are the header/footer page residue: §11.3's attributes make a string selectable and a
    /// diagnose reads it, while the page count — one here — and the place of that page in the print
    /// decide that no page takes it, so the conversion never tokenises it. The fourth is the
    /// format-code pass's cell set: a value in a hidden row is a value the file holds, and a cell no
    /// page lays out, so only the diagnose compiles its code. They are asserted as the difference,
    /// so the day either verb's reading moves they redden rather than rot.
    /// </para>
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, Probe> Probes = new Dictionary<string, Probe>(StringComparer.Ordinal)
    {
        ["control: a path in the odd header"] = new(
            Diagnosed: true,
            Converted: true,
            HeaderFooter: "<headerFooter><oddHeader>&amp;C&amp;Z</oddHeader></headerFooter>"),
        ["a picture code in the header of a sheet that holds no picture"] = new(
            Diagnosed: false,
            Converted: false,
            HeaderFooter: "<headerFooter><oddHeader>&amp;C&amp;G</oddHeader></headerFooter>"),
        ["a path in an even header no page can select"] = new(
            Diagnosed: false,
            Converted: false,
            HeaderFooter: "<headerFooter><oddHeader>&amp;CPlain</oddHeader><evenHeader>&amp;C&amp;Z</evenHeader></headerFooter>"),
        ["a path in a first footer no page can select"] = new(
            Diagnosed: false,
            Converted: false,
            HeaderFooter: "<headerFooter><oddFooter>&amp;CPlain</oddFooter><firstFooter>&amp;C&amp;Z</firstFooter></headerFooter>"),
        ["page residue: an even header a one-page sheet never takes"] = new(
            Diagnosed: true,
            Converted: false,
            HeaderFooter: "<headerFooter differentOddEven=\"1\"><oddHeader>&amp;CPlain</oddHeader><evenHeader>&amp;C&amp;Z</evenHeader></headerFooter>"),
        ["page residue: an odd header a one-page sheet under differentFirst never takes"] = new(
            Diagnosed: true,
            Converted: false,
            HeaderFooter: "<headerFooter differentFirst=\"1\"><oddHeader>&amp;C&amp;Z</oddHeader><firstHeader>&amp;CPlain</firstHeader></headerFooter>"),

        // FS-03 §11.3 asks for the place of the page in the print and never for the number on it: the
        // one page of a sheet numbered from 2 is still the first of the print, so it takes the odd pair.
        ["control: the odd header the one page takes when the sheet is numbered from 2"] = new(
            Diagnosed: true,
            Converted: true,
            HeaderFooter: "<pageSetup firstPageNumber=\"2\" useFirstPageNumber=\"1\"/><headerFooter differentOddEven=\"1\"><oddHeader>&amp;C&amp;Z</oddHeader><evenHeader>&amp;CPlain</evenHeader></headerFooter>"),
        ["page residue: an even header the one page of a sheet numbered from 2 never takes"] = new(
            Diagnosed: true,
            Converted: false,
            HeaderFooter: "<pageSetup firstPageNumber=\"2\" useFirstPageNumber=\"1\"/><headerFooter differentOddEven=\"1\"><oddHeader>&amp;CPlain</oddHeader><evenHeader>&amp;C&amp;Z</evenHeader></headerFooter>"),
        ["control: a code with a dropped modifier on a cell carrying a value"] = new(
            Diagnosed: true,
            Converted: true,
            DroppedFormat: true,
            CellB1: "<c r=\"B1\" s=\"1\"><v>1</v></c>"),
        ["a code with a dropped modifier on an xf no cell names"] = new(
            Diagnosed: false,
            Converted: false,
            DroppedFormat: true),
        ["a code with a dropped modifier on an xf only a blank cell names"] = new(
            Diagnosed: false,
            Converted: false,
            DroppedFormat: true,
            CellB1: "<c r=\"B1\" s=\"1\"/>"),
        ["cell residue: a code with a dropped modifier only a hidden row's cell carries"] = new(
            Diagnosed: true,
            Converted: false,
            DroppedFormat: true,
            Row4: "<row r=\"4\" hidden=\"1\"><c r=\"A4\" s=\"1\"><v>1</v></c></row>"),
    };

    /// <summary>
    /// The package every probe is one edit of: one worksheet, three inline-string cells in
    /// <c>A1:A3</c>, one <c>xf</c> and no print settings — a workbook neither verb refuses.
    /// </summary>
    private const string ProbeBase = "PDF/workbook-to-pdf";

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

        ConversionOutcome diagnosed = Diagnose(input);
        ConversionOutcome converted = Convert(input);

        if (Refused(diagnosed) == Refused(converted))
        {
            return;
        }

        CaseOf(fixture, diagnosed, converted).ShouldNotBe(
            Parting.None,
            $"FS-09 §4 gives diagnose's exit 2 one meaning — 'this file contains content Rendlio "
            + $"Sheets would not fully render' — so {fixture} may not be unsupported-content from one "
            + $"verb and clean from the other. A diagnose refuses [{string.Join(", ", Unsupported(diagnosed))}], a "
            + $"conversion [{string.Join(", ", Unsupported(converted))}], and of what the diagnose refuses the conversion's report "
            + $"has [{string.Join(", ", Unsupported(diagnosed).Except(Drawn(converted)))}] not as drawn. "
            + "Either the refusal is knowable without a page and FS-09 §5 owes it a pass, or it is not and FS-09 §5 owes it a "
            + "sentence, the fixture's README the same and this class a case (FS-09 OPEN-6).");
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

    [Theory]
    [InlineData("LAY/form-control-flagged", nameof(Parting.NoPrintableSheet))]
    [InlineData("PARSE/cli-diagnose", nameof(Parting.NoPrintableSheet))]
    [InlineData("PARSE/workbook-sheets", nameof(Parting.NoPrintableSheet))]
    [InlineData("TXT/cjk-detect", nameof(Parting.TextReadings))]
    [InlineData("TXT/rtl-detect-m1", nameof(Parting.TextReadings))]
    [InlineData("CHT/column-clustered-basic", nameof(Parting.DrawnChart))]
    public void A_committed_workbook_shows_each_case_in_which_the_verbs_part(string fixture, string expected)
    {
        string input = Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");
        ConversionOutcome diagnosed = Diagnose(input);
        ConversionOutcome converted = Convert(input);

        Refused(diagnosed).ShouldNotBe(Refused(converted), $"{fixture} no longer shows the case FS-09 §5 states.");
        CaseOf(fixture, diagnosed, converted).ToString().ShouldBe(expected);
    }

    [Fact]
    public void A_chart_of_which_the_conversion_says_nothing_is_not_a_drawn_one()
    {
        const string Fixture = "CHT/column-clustered-basic";
        string input = Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");
        ConversionOutcome diagnosed = Diagnose(input);
        ConversionOutcome converted = Convert(input);
        string one = Unsupported(diagnosed)[0];

        // Every word on the chart gone, and one of its features alone: dropped in silence, both times.
        CaseOf(Fixture, diagnosed, Without(converted, id => id.StartsWith("F-CHT-", StringComparison.Ordinal))).ShouldBe(Parting.None);
        CaseOf(Fixture, diagnosed, Without(converted, id => id == one)).ShouldBe(Parting.None, one);

        static ConversionOutcome Without(ConversionOutcome run, Func<string, bool> gone) =>
            run with { Report = run.Report with { Features = [.. run.Report.Features.Where(feature => !gone(feature.Id))] } };
    }

    [Fact]
    public void Another_workbook_that_ends_in_nothing_to_print_is_none_of_the_cases()
    {
        string input = Path.Combine(RepoPaths.Fixture("PARSE/workbook-sheets"), "input.xlsx");

        CaseOf("PARSE/some-other-workbook", Diagnose(input), Convert(input)).ShouldBe(Parting.None);
    }

    /// <summary>FS-09 §4's exit-2 rung for one run.</summary>
    private static bool Refused(ConversionOutcome run) => run.Status == ReportStatus.UnsupportedContent;

    /// <summary>The feature ids one run could not render at all.</summary>
    private static string[] Unsupported(ConversionOutcome run) => Ids(run, static status => status == FeatureStatus.Unsupported);

    /// <summary>The feature ids one run says it drew, right or nearly.</summary>
    private static string[] Drawn(ConversionOutcome run) => Ids(run, static status => status is FeatureStatus.Rendered or FeatureStatus.Approximated);

    private static string[] Ids(ConversionOutcome run, Func<FeatureStatus, bool> wanted) =>
        [.. run.Report.Features.Where(feature => wanted(feature.Status)).Select(feature => feature.Id).Distinct()];

    /// <summary>Which case of FS-09 §5 two runs of one workbook show, when their rungs differ.</summary>
    private static Parting CaseOf(string fixture, ConversionOutcome diagnosed, ConversionOutcome converted)
    {
        if (converted.Failure is NoPrintableContentException)
        {
            return NothingToPrint.Contains(fixture) ? Parting.NoPrintableSheet : Parting.None;
        }

        string[] refused = Refused(diagnosed) ? Unsupported(diagnosed) : Unsupported(converted);
        if (refused.Length == 0)
        {
            return Parting.None;
        }

        if (!Refused(diagnosed))
        {
            return refused.All(id => id is Features.F_TXT_Cjk or Features.F_TXT_Rtl) ? Parting.TextReadings : Parting.None;
        }

        string[] drawn = Drawn(converted);
        return converted.Status is ReportStatus.Success or ReportStatus.Warnings
            && refused.All(id => id.StartsWith("F-CHT-", StringComparison.Ordinal) && drawn.Contains(id))
                ? Parting.DrawnChart
                : Parting.None;
    }

    private static ConversionOutcome Diagnose(string input) =>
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
            static _ => { });

    private static ConversionOutcome Convert(string input)
    {
        using var output = new OutputDirectory();

        return ConversionEngine.Convert(
            // The mode is the report's alone: in this one it keeps what was drawn right, which FS-09 §3 leaves
            // out of a conversion's report and no verdict depends on.
            ConversionRun.Request(input, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
            WorkbookConversion.ForFile(
                input,
                ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName), null),

                RecalcEngineSources.None),
            static _ => { });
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
    /// <param name="DroppedFormat">
    /// Whether the style table gains <c>numFmt</c> 164 = <c>[ENG]0</c> — FS-02's
    /// <c>UnrecognisedBracketedModifier</c>, decided at compile — and a second <c>xf</c>, index 1, naming it.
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
        bool DroppedFormat = false,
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
            if (!DroppedFormat)
            {
                return content;
            }

            content = Replace(
                content,
                "<fonts count=\"1\">",
                "<numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"[ENG]0\"/></numFmts><fonts count=\"1\">");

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
