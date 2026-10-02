namespace Rendlio.Analyzers.Tests;

/// <summary>
/// The parts of <c>src/Rendlio.Report</c> that RENDLIO003 reads, as a compilable stand-in: the
/// hand-written <c>[FeatureId]</c> marker, two generated-style constants, one non-const member, and
/// the accumulator whose <c>Add</c> carries the marker (FS-09 §6).
/// </summary>
/// <remarks>
/// <para>A stand-in rather than the real assembly, and deliberately so. The analyzer matches
/// <c>Rendlio.Report.FeatureIdAttribute</c> and <c>Rendlio.Report.Features</c> by fully-qualified
/// name — it cannot reference the assembly it is loaded to analyse — so a case that only passed
/// against the real types would be exercising the reference rather than the rule.</para>
/// <para>Shared by <see cref="FeatureIdAnalyzerTests"/>, which tests the rule, and
/// <see cref="AnalyzerContractTests"/>, which needs every rule to find something in one
/// compilation. Kept in one place so the two cannot drift into disagreeing about what the contract
/// looks like.</para>
/// </remarks>
internal static class ReportContractSource
{
    /// <summary>The stand-in, as one source file.</summary>
    internal const string Text = """
        namespace Rendlio.Report;

        [System.AttributeUsage(System.AttributeTargets.Parameter)]
        public sealed class FeatureIdAttribute : System.Attribute;

        public enum FeatureStatus
        {
            Rendered,
            Unsupported,
        }

        public static class Features
        {
            public const string F_SEC_ZipGuard = "F-SEC-zip-guard";

            public const string F_STY_Fonts = "F-STY-fonts";

            /// <summary>Not a const — the generated file's All is the real analogue.</summary>
            public static readonly string Newest = F_STY_Fonts;
        }

        public sealed class ReportBuilder
        {
            public void Add([FeatureId] string featureId, FeatureStatus status)
            {
            }

            public void Warn(string code, string detail)
            {
            }
        }
        """;
}
