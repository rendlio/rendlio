using System.Text.Json;
using Rendlio.Images.Tests;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-09 §5: <c>diagnose</c> says of a workbook what <c>convert</c> says of it, and ends with the same exit
/// code. Asked of every committed workbook, so that no fixture has to be named here.
/// </summary>
/// <remarks>
/// Each workbook is converted to a PDF in a scratch directory, because the verdict is a property of the run
/// that wrote the document. Both runs are given no formula engine (<see cref="RecalcEngineSources.None"/>),
/// so that the answer is the same on a checkout that carries the native library and on one that does not.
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
            string root = Path.Combine(RepoPaths.Root, "spec", "fixtures");
            return
            [
                .. Directory.EnumerateFiles(root, "input.xlsx", SearchOption.AllDirectories)
                    .Select(path => Path.GetRelativePath(root, Path.GetDirectoryName(path)!).Replace(Path.DirectorySeparatorChar, '/'))
                    .Order(StringComparer.Ordinal),
            ];
        }
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void Both_commands_say_the_same_of_a_workbook(string fixture)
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

    /// <summary>A limit that ends the conversion ends the diagnose: here in the middle of the page layout.</summary>
    [Fact]
    public void Both_commands_end_at_the_same_limit()
    {
        string input = Path.Combine(RepoPaths.Fixture("LAY/manual-breaks"), "input.xlsx");
        ResourceLimits limits = ResourceLimits.Defaults with { MaxPages = 1 };

        ConversionOutcome diagnosed = Diagnose(input, limits);

        diagnosed.ExitCode.ShouldBe(ReportStatus.ResourceLimit.ToExitCode());
        diagnosed.FailureCode.ShouldBe(SecurityWarnings.PagesExceeded);
        Said(diagnosed).ShouldBe(Said(Convert(input, limits)));
    }

    /// <summary>A picture whose header reads and whose stream does not is found out where it is drawn, in both commands.</summary>
    [Fact]
    public void Both_commands_name_a_picture_that_only_the_drawing_finds_broken()
    {
        using var folder = new OutputDirectory();
        string input = folder.PathTo("input.xlsx");
        File.WriteAllBytes(input, MediaPackages.Build(
            "Logos",
            [new MediaPart("xl/media/image1.jpg", "jpg", "image/jpeg", System.Convert.FromBase64String(AnchoredPicturesConversionTests.MisframedJpegBase64))],
            [new PictureFrame("Logo", MediaPart.EmbedId(0))]));

        ConversionOutcome diagnosed = Diagnose(input);

        diagnosed.ExitCode.ShouldBe(2);
        diagnosed.Report.Warnings.ShouldContain(static warning => warning.Code == Rendlio.Render.Pdf.PdfWarnings.ImageNotDrawn);
        Said(diagnosed).ShouldBe(Said(Convert(input)));
    }

    /// <summary>What a report says to a reader, without what only one of the two commands has: its rendered entries, its pages and its times.</summary>
    private static string Said(ConversionOutcome outcome)
    {
        CompatibilityReport report = outcome.Report;
        return JsonSerializer.Serialize(
            new
            {
                outcome.ExitCode,
                Features = report.Features.Where(static entry => entry.Status != FeatureStatus.Rendered),
                report.Warnings,
                report.Fonts,
                report.Formulas,
                Sheets = report.Sheets.Select(static sheet => new { sheet.Name, sheet.Index, sheet.Printed, sheet.Hidden }),
            },
            Indented);
    }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static ConversionOutcome Diagnose(string input, ResourceLimits? limits = null) =>
        ConversionEngine.Convert(
            new ConversionRequest
            {
                Input = new(new string('0', 64), new FileInfo(input).Length, Path.GetFileName(input)),
                Mode = ReportMode.Diagnose,
                Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
                Limits = limits ?? ResourceLimits.Defaults,
            },
            WorkbookInspection.ForFile(input, RecalcEngineSources.None),
            static _ => { });

    private static ConversionOutcome Convert(string input, ResourceLimits? limits = null)
    {
        using var run = new ConversionRunResult(path: input, limits: limits);
        return run.Outcome;
    }
}
