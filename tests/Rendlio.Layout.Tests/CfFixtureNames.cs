namespace Rendlio.Layout.Tests;

/// <summary>
/// The CF fixtures this module asserts against, and the sheet each declares.
/// </summary>
/// <remarks>
/// The workbooks themselves are built by <c>tests/Rendlio.Ooxml.Tests/CfFixtures.cs</c>, which
/// owns how a package is put together; FS-04 owns what they are for, so the expectations and these
/// names live here. The ids are spelt out rather than shared because the generator is
/// <c>internal</c> to its own assembly — and because <c>gen-features</c>' REG005 credits a fixture
/// only when the literal <c>AREA/name</c> appears in a test source file.
/// </remarks>
internal static class CfFixtureNames
{
    /// <summary>FS-04 §3 — priority, <c>stopIfTrue</c>, one-per-kind, missing dxf, merged anchor.</summary>
    internal const string PriorityStop = "CF/priority-stop";

    /// <summary>The sheet <see cref="PriorityStop"/> declares.</summary>
    internal const string PriorityStopSheet = "Rules";

    /// <summary>FS-04 §5.3 — the four blank/error rule types.</summary>
    internal const string BlanksErrors = "CF/blanks-errors";

    /// <summary>The sheet <see cref="BlanksErrors"/> declares.</summary>
    internal const string BlanksErrorsSheet = "Cells";

    /// <summary>FS-04 §5 — an <c>expression</c> rule, detected and reported.</summary>
    internal const string ExpressionDetect = "CF/expression-detect";

    /// <summary>The sheet <see cref="ExpressionDetect"/> declares.</summary>
    internal const string ExpressionDetectSheet = "Expr";

    /// <summary>FS-04 §Scope — a <c>@pivot="1"</c> block, skipped and reported.</summary>
    internal const string PivotDetect = "CF/pivot-detect";

    /// <summary>The sheet <see cref="PivotDetect"/> declares.</summary>
    internal const string PivotDetectSheet = "Pivot";

    /// <summary>Every fixture FS-04's evaluation front asserts against.</summary>
    internal static IReadOnlyList<string> All => [PriorityStop, BlanksErrors, ExpressionDetect, PivotDetect];
}
