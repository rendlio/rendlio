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
    /// <summary>Every committed fixture directory that holds an <c>input.xlsx</c>, as <c>AREA/name</c>, in ordinal order.</summary>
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

        Said(diagnosed).ShouldBe(Said(Convert(input)));
        PublicWarningCodes.ShouldHold(diagnosed.Report);
        PlainSentences.ShouldHold(diagnosed.Report);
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
