using Rendlio.Harness.Cli;

namespace Rendlio.Harness.OracleRunner;

/// <summary>
/// The three readings FS-13 §2.2 rule 3 cross-checks before an export is attributed to a build.
/// </summary>
/// <param name="ApplicationVersion"><c>Application.Version</c> over COM, e.g. <c>16.0</c>.</param>
/// <param name="ApplicationBuild"><c>Application.Build</c> over COM, e.g. <c>20228</c>.</param>
/// <param name="ProductReleaseIds">
/// Click-to-Run <c>ProductReleaseIds</c> from the registry, e.g. <c>O365ProPlusRetail</c>. Recorded
/// as evidence that the configuration key being read is the one belonging to the installed Office,
/// and named in the disagreement message when the two readings do not line up.
/// </param>
/// <param name="VersionToReport">
/// Click-to-Run <c>VersionToReport</c> from the registry, e.g. <c>16.0.19029.20144</c> — the full
/// four-component build, and the one FS-13 §2.3 keys a baseline tree on.
/// </param>
/// <remarks>
/// <para><strong>Why the relation is a prefix and not equality.</strong> The two readings are not the
/// same shape. <c>Application.Version</c> and <c>Application.Build</c> together give three components
/// — <c>tools/fixture-verdicts</c> joins them and documents the result as "e.g. <c>16.0.20326</c>" —
/// while the registry's <c>VersionToReport</c> carries four. Requiring equality would refuse every
/// real rig; ignoring the pair would leave the registry value unchecked, which is the whole of what
/// rule 3 asks for. So: the COM pair must be a dot-component prefix of the registry value, and the
/// registry value is what a sidecar records. Two readings of one install agree; a registry key
/// belonging to a different Office does not.</para>
/// <para><strong>The channel is not derived from any of this.</strong> FS-13 OPEN-2 has not chosen a
/// channel and §2.1 registers it by hand in <c>docs/ops/oracle-rig.md</c>, whence §2.3 copies it into
/// <c>spec/harness-config.yaml</c>. Reading a channel out of a Click-to-Run key would be inventing a
/// derivation the FS does not state, for a value the FS says is registered.</para>
/// </remarks>
internal sealed record ExcelBuildIdentity(
    string ApplicationVersion,
    string ApplicationBuild,
    string? ProductReleaseIds,
    string? VersionToReport)
{
    /// <summary>The registry key both Click-to-Run values are read from.</summary>
    internal const string ConfigurationKey = @"SOFTWARE\Microsoft\Office\ClickToRun\Configuration";

    /// <summary>The COM reading, joined — the form <c>tools/fixture-verdicts</c> records.</summary>
    internal string ComBuild => ApplicationVersion + "." + ApplicationBuild;

    /// <summary>
    /// Resolves the build an export is attributed to, or says why the readings do not agree.
    /// </summary>
    /// <param name="build">The build to record, or null.</param>
    /// <param name="reason">Why the readings disagree, or null.</param>
    /// <returns><see langword="true"/> when the readings agree.</returns>
    internal bool TryResolve(out string? build, out string? reason)
    {
        build = null;
        reason = null;

        if (!OracleBaseline.IsBuild(ComBuild))
        {
            reason = "Excel reports Version '" + ApplicationVersion + "' and Build '"
                + ApplicationBuild + "', which do not join into a build number.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(VersionToReport))
        {
            reason = "the registry key HKLM\\" + ConfigurationKey + " carries no VersionToReport, so"
                + " Excel's own reading of " + ComBuild + " has nothing to be cross-checked against"
                + " (FS-13 §2.2 rule 3).";
            return false;
        }

        if (!OracleBaseline.IsBuild(VersionToReport))
        {
            reason = "the registry reports VersionToReport '" + VersionToReport
                + "', which is not a build number.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(ProductReleaseIds))
        {
            reason = "the registry key HKLM\\" + ConfigurationKey + " carries no ProductReleaseIds,"
                + " so it is not the configuration of an installed Office (FS-13 §2.2 rule 3).";
            return false;
        }

        if (!IsComponentPrefix(ComBuild, VersionToReport))
        {
            reason = "Excel reports build " + ComBuild + " and the registry reports VersionToReport "
                + VersionToReport + " for " + ProductReleaseIds + ". The two readings are of"
                + " different installs, so neither can be recorded as the build that produced a"
                + " baseline (FS-13 §2.2 rule 3).";
            return false;
        }

        build = VersionToReport;
        return true;
    }

    /// <summary>
    /// Whether every dot-separated component of <paramref name="prefix"/> equals the component at
    /// the same position in <paramref name="whole"/>.
    /// </summary>
    /// <param name="prefix">The shorter reading.</param>
    /// <param name="whole">The longer one.</param>
    /// <returns><see langword="true"/> when the two readings agree as far as both go.</returns>
    /// <remarks>
    /// Component-wise rather than <see cref="string.StartsWith(string, StringComparison)"/>: as text,
    /// <c>16.0.2</c> is a prefix of <c>16.0.20228.20190</c>, and accepting that would let a build
    /// from a different servicing branch pass as agreement.
    /// </remarks>
    private static bool IsComponentPrefix(string prefix, string whole)
    {
        string[] mine = prefix.Split('.');
        string[] theirs = whole.Split('.');

        if (mine.Length > theirs.Length)
        {
            return false;
        }

        for (int index = 0; index < mine.Length; index++)
        {
            if (!string.Equals(mine[index], theirs[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
