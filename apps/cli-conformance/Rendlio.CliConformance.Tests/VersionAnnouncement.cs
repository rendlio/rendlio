using System.Text.RegularExpressions;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// FS-10 §3's two version fields, and what it takes for a binary to have announced one.
/// </summary>
/// <remarks>
/// §3 names the two fields and spells neither a separator nor a line layout, so this does not pin one.
/// </remarks>
internal static class VersionAnnouncement
{
    /// <summary>FS-10 §3's IR-version field (FS-08 §2).</summary>
    internal const string IrVersionField = "irVersion";

    /// <summary>FS-10 §3's report-schema field (FS-09 §2).</summary>
    internal const string ReportSchemaVersionField = "reportSchemaVersion";

    /// <summary>
    /// The schema major this suite's validators are written for. A binary announcing anything else
    /// is validating its reports against a schema it does not claim to write.
    /// </summary>
    internal const string SchemaMajor = "1";

    /// <summary>
    /// Asserts that <paramref name="stderr"/> announces <paramref name="field"/> at major version
    /// <see cref="SchemaMajor"/> — whatever the binary writes between the name and the number.
    /// </summary>
    /// <param name="stderr">The captured stderr of the <c>version</c> invocation.</param>
    /// <param name="field">The FS-10 §3 field name to look for.</param>
    internal static void ShouldAnnounceSchemaMajor(string stderr, string field) =>
        Regex.IsMatch(stderr, $@"{Regex.Escape(field)}\s*:?\s*{SchemaMajor}\.")
            .ShouldBeTrue(
                $"FS-10 §3: `{Invocations.ProductSegment} version` reports `{field}`, and this "
                + $"suite validates against schema v{SchemaMajor}, so the binary has to announce "
                + $"`{field}` at {SchemaMajor}.x — in any punctuation, since §3 spells none. "
                + $"stderr was:{Environment.NewLine}{stderr}");
}
