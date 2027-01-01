namespace Rendlio.CliConformance.Tests;

/// <summary>
/// What rows T7 and T12 expect of a workbook carrying <c>xl/vbaProject.bin</c>: macros are never run, the
/// report says so (FS-09 §3), and the document is written. The page is the one Excel prints, so the run ends with 0.
/// </summary>
internal static class VbaContract
{
    /// <summary>The exit code of a convert and of a diagnose.</summary>
    internal const int ExitCode = 0;

    /// <summary><c>result.status</c>: the FS-09 §4 ladder's value for <see cref="ExitCode"/>.</summary>
    internal const string Status = "success";

    /// <summary>The <c>features[].status</c> of the VBA entry.</summary>
    internal const string FeatureStatus = "skipped";

    /// <summary>The VBA entry's feature id, as <c>spec/features.yaml</c> registers it.</summary>
    internal const string FeatureId = "F-PARSE-macros";

    /// <summary>The warning codes the report carries beside the entry.</summary>
    internal static readonly string[] RequiredWarningCodes = ["W1010"];
}
