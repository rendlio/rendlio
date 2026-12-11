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
/// header/footer string once per string where a conversion counts it once per selected page, and
/// runs over every sheet where a conversion runs over §4.3's selection. What FS-09 §4 makes a
/// contract is the verdict, so the verdict is what this compares. The rung below it —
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
    /// that area reads; this table is what makes the README falsifiable. A row that stops
    /// disagreeing fails <see cref="The_two_verbs_agree_on_the_exit_2_rung"/> — which asserts the
    /// difference for a stated fixture rather than excusing it — so the table cannot outlive its
    /// reason.
    /// </para>
    /// <para>
    /// <b>Two shapes, and only two.</b> The first three are FS-10 §2's pre-flight: the workbook has
    /// no sheet with printable content, so a <em>conversion</em> never reaches FS-09 §4's ladder at
    /// all and answers <c>invalid-input</c>/3, while the diagnose it cannot stop reads the ladder
    /// normally. The last three are FS-09 <b>OPEN-6</b>'s remaining half: their only unsupported ids
    /// are FS-06's two text readings, which FS-09 §5 rules outside a diagnose — one turns on this
    /// host's fonts rather than on the file, the other on which cells a run shapes.
    /// </para>
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> Stated = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["PARSE/cli-diagnose"] =
            "no sheet carries printable content, so a conversion is refused by FS-10 §2's pre-flight "
            + "(invalid-input, exit 3) before FS-09 §4's ladder is read at all; the diagnose reads it "
            + "and finds the chartsheet, dialog sheet and macro sheet unsupported.",
        ["PARSE/strict-namespace"] =
            "same pre-flight: the strict-namespace workbook reaches no printable sheet, so convert "
            + "answers exit 3 and diagnose answers the ladder.",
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
    };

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
            + "and a sentence in its README (FS-09 OPEN-6).");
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
    public void Adding_a_stated_exception_is_an_FS09_section_5_decision()
    {
        // A speed bump rather than a proof, and it is the one thing the theory above cannot be: that
        // theory already fails a row that stops disagreeing (ShouldNotBe), so a row cannot outlive
        // its reason — but it would pass a SEVENTH row added to silence a real gap, because silencing
        // is exactly what a row does. This number is what makes that edit visible, and the sentence
        // beside it is what the next author has to answer before moving it.
        Stated.Count.ShouldBe(
            6,
            "six stated exceptions: three FS-10 §2 pre-flight refusals, where a conversion never "
            + "reaches FS-09 §4's ladder, and the three FS-06 text-shaping workbooks FS-09 §5 rules "
            + "outside a diagnose. A seventh is an FS-09 §5 decision — either the refusal is knowable "
            + "without a page and §5 owes it a pass, or §5 owes it a sentence — and not a table edit.");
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
            WorkbookInspection.ForFile(input),
            static _ => { }).Status;

    private static ReportStatus Convert(string input)
    {
        using var output = new OutputDirectory();

        return ConversionEngine.Convert(
            ConversionRun.Request(input, ConversionRun.Options()),
            WorkbookConversion.ForFile(
                input,
                ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName), null),

                // Unlicensed, as every run in this assembly is: FS-15 §12's W9001 is an `info`
                // warning and FS-09 §4's severity floor keeps it off the ladder, so it moves neither
                // verb's rung.
                ConversionRun.Unlicensed),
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
}
