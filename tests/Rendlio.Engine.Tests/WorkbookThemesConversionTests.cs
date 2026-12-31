using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The workbooks of <c>spec/fixtures/STY/workbook-themes</c> through the whole conversion, beside Excel's own PDF
/// export of the same files (<c>excel.json</c>). <c>Rendlio.Layout.Tests</c> holds every rule of theirs with a face
/// and a size that the test itself puts together (FS-01 §6.4, §6.7.3); that the engine puts the same ones together
/// is asked here.
/// </summary>
public sealed class WorkbookThemesConversionTests
{
    private const string Fixture = "STY/workbook-themes";

    /// <summary>The printer Excel laid the pages out for has 600 dots to the inch.</summary>
    private const double PixelPt = 0.12;

    [Theory]
    [InlineData("input")]
    [InlineData("no-styles")]
    [InlineData("version-2007")]
    [InlineData("version-2013")]
    [InlineData("part")]
    [InlineData("first-font")]
    public void The_rows_of_a_converted_workbook_are_as_high_as_in_Excel(string workbook)
    {
        using ConversionRunResult run = Convert(workbook);

        run.Outcome.Failure.ShouldBeNull();
        IrPage page = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages.ShouldHaveSingleItem();
        int[] ours = [.. page.Ops.OfType<IrTextOp>().Where(static op => IsRow(op.Unicode)).Select(static op => (int)Math.Round(op.YBaselinePt / PixelPt))];
        int[] excel = [.. Excel(workbook).Where(static text => IsRow(text.Text)).Select(static text => text.Baseline)];

        excel.Length.ShouldBe(5);
        ours.Select(at => at - ours[0]).ShouldBe(excel.Select(at => at - excel[0]));
    }

    [Theory]
    [InlineData("no-styles", 1, "Aptos Display", "Aptos Narrow")]
    [InlineData("input", 1, "Aptos Display", "Aptos Narrow")]
    [InlineData("version-2007", 0)]
    public void A_user_is_told_of_the_fonts_that_Excels_theme_asks_for_and_that_are_not_there(
        string workbook, int exitCode, params string[] missing)
    {
        // The body typeface has no stand-in as wide as it, and the header asks for the heading typeface with `&"+"`.
        // The two of 2007 have one each, so the same sheet has nothing to warn of.
        using ConversionRunResult run = Convert(workbook);

        run.Outcome.ExitCode.ShouldBe(exitCode);
        run.Report.Warnings
            .Where(static warning => warning.Severity >= WarningSeverity.Warn)
            .Select(static warning => warning.Message.Split('\'')[1])
            .ShouldBe(missing, ignoreOrder: true);
        run.Report.Warnings.Count(static warning => warning.Code == TextWarnings.NoMetricCompatibleSubstitute)
            .ShouldBe(exitCode, "the first font of the workbook");
    }

    [Fact]
    public void A_workbook_without_a_theme_converts_to_the_same_bytes_again_and_under_another_culture()
    {
        // The theme it gets is a text of the engine's own that is read once for the process (FS-00 §3 R4).
        byte[] first = Pdf();

        Pdf().ShouldBe(first);
        InCommaDecimalCulture(Pdf).ShouldBe(first);

        static byte[] Pdf()
        {
            using ConversionRunResult run = Convert("input");
            return run.Pdf;
        }
    }

    private static ConversionRunResult Convert(string workbook) => ConversionRun.Run(
        emitIr: true,
        path: Path.Combine(RepoPaths.Fixture(Fixture), workbook + ".xlsx"));

    private static bool IsRow(string text) => text.StartsWith("Row ", StringComparison.Ordinal);

    /// <summary>Excel's texts of one workbook and the baselines they stand on, in its printer's pixels.</summary>
    private static List<(string Text, int Baseline)> Excel(string workbook)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepoPaths.Fixture(Fixture), "excel.json")));
        return [.. answers.RootElement.GetProperty("workbooks").GetProperty(workbook).EnumerateArray()
            .Select(static text => (text[0].GetString()!, text[1].GetInt32()))];
    }

    /// <summary>
    /// Runs under a comma for the decimal point. The repo builds with <c>InvariantGlobalization=true</c>, so a clone
    /// of the invariant culture stands for a German one, as in <see cref="OutputCultureInvarianceTests"/>.
    /// </summary>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            CultureInfo.CurrentCulture = culture;
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
