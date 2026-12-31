using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Report.Tests;

/// <summary>
/// FS-09 §2 says two separate things about <c>schemaVersion</c>, and nothing in the build held
/// them to each other or to the constant the serializer writes. The first is a <em>ledger</em> —
/// "v1.0 frozen at M1; <b>v1.1</b> adds <c>sheets[].hidden</c> and <c>sheets[].output</c>
/// (RE-1152) and is the first exercise of that rule" — which records, per minor, what that minor
/// added. The second is a <em>rule</em> for when the emitted string moves, written by whichever
/// change adds the next optional member. A rule that names a minor the ledger has already spent
/// is a version claim about a version that exists, and it reaches whoever builds the next phase
/// as an instruction to do something already done.
/// <para>
/// That is not hypothetical: <see cref="CompatibilityReport.SchemaVersion"/> moved to
/// <c>1.1</c> with RE-1152, so a later member's rule naming <c>1.1</c> describes a build that
/// shipped before it was written. These tests read the document and the constant and refuse the
/// combination — they take no view on which minor is right, only that the document's own two
/// sentences and the emitted string cannot disagree.
/// </para>
/// <para>
/// Same arrangement and same reasons as <see cref="Fs09FamilyScopeTests"/>: the committed schema
/// and the FS are the oracles, <see cref="RepoPaths"/> already resolves the root, and
/// <c>dotnet test</c> is the gate every contributor runs. FS-11 §2.7 (h) carries a twin of the
/// rule sentence, so it is read here too — two copies of one version claim are two chances to be
/// wrong, and the second copy lives in a module this assembly would otherwise never open.
/// </para>
/// </summary>
public sealed partial class Fs09SchemaVersionLedgerTests
{
    private const string Fs09 = "docs/FS/FS-09-compat-report.md";

    /// <summary>The optional member FS-09 §2's rule sentence and FS-11 §2.7 (h) are about.</summary>
    private const string OptionalMember = "expressionEvaluator";

    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    /// <summary>
    /// The identity pair, whose nullability is the whole of FS-09 §2 rule 4: <c>null</c> marks
    /// the one state in which no engine handle was ever produced, so both are nullable strings
    /// and neither may be dropped to a bare string.
    /// </summary>
    [Theory]
    [InlineData("name")]
    [InlineData("version")]
    public void The_identity_fields_are_nullable_strings(string field)
    {
        string[] types =
        [
            .. MemberSchema().GetProperty("properties").GetProperty(field)
                .GetProperty("type").EnumerateArray().Select(static t => t.GetString()!),
        ];

        types.ShouldBe(
            ["string", "null"],
            ignoreOrder: true,
            $"{Fs09} §2 rule 4 has `{field}` carry the missing-handle state as `null` rather than "
            + "as an absent key or a placeholder string.");
    }

    private static JsonElement MemberSchema() =>
        Schema.RootElement
            .GetProperty("properties").GetProperty("formulas")
            .GetProperty("properties").GetProperty(OptionalMember);

    /// <summary>§2's ledger: which minor first exercised the semver rule, and what it added.</summary>
    [GeneratedRegex(
        @"\*\*v(?<v>1\.[0-9]+)\*\* adds (?<list>.+?) and is the first exercise of that rule",
        RegexOptions.CultureInvariant)]
    private static partial Regex LedgerSentence();

    /// <summary>§2's shape block: the minor a report carrying the optional member reads.</summary>
    [GeneratedRegex(
        @"""schemaVersion"":\s*""1\.[0-9]+"",\s*//\s*(?<carrying>1\.[0-9]+) in a report carrying",
        RegexOptions.CultureInvariant)]
    private static partial Regex ShapeBlockVersionNote();

    /// <summary>The same, restricted to the keys whose value is a count.</summary>
    [GeneratedRegex(
        @"^\s*""(?<key>[A-Za-z][A-Za-z0-9]*)"":\s*(?<n>[0-9]+)",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ExampleCount();

    /// <summary>FS-11 §2.7 (g) case 1's run, quoted inline by FS-09 §2 rule 5 and FS-11 rule 3.</summary>
    [GeneratedRegex(
        @"`prepared: (?<prepared>[0-9]+), evaluated: (?<evaluated>[0-9]+), partial: "
        + @"(?<partial>[0-9]+), refused: (?<refused>[0-9]+), skipped: (?<skipped>[0-9]+)`",
        RegexOptions.CultureInvariant)]
    private static partial Regex CaseOneRun();
}
