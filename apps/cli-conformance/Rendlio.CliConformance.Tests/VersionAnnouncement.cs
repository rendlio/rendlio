using System.Text.RegularExpressions;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// FS-10 §3's two version fields, and what it takes for a binary to have announced one.
/// </summary>
/// <remarks>
/// <para>
/// §3 names <c>irVersion</c> and <c>reportSchemaVersion</c> as things <c>version</c> reports and
/// stops there: it spells neither a separator nor a line layout. The two binaries read that
/// differently and both keep §3 — the stub appends <c>irVersion 1.0 reportSchemaVersion 1.0</c> to
/// its banner line, the real CLI gives each its own <c>&lt;name&gt;: &lt;value&gt;</c> row. So the
/// separator is exactly what this assertion must not pin. It used to: a literal
/// <c>"reportSchemaVersion 1."</c> matched the stub's space and missed the real binary's colon,
/// which would have made the seam row — whose whole job is to fail for contract reasons only — the
/// first red on the day the real leg was armed (RE-727).
/// </para>
/// <para>
/// Here rather than inside the row for the reason <see cref="CompatReport"/> is: an assertion that
/// has to accept two spellings and still reject an absent field is one a future edit can quietly
/// widen into a tautology, and a seam probe that passes for everything is worse than no probe at
/// all. <see cref="VersionAnnouncementSelfTests"/> is the other half.
/// </para>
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
