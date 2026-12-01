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
    private const string Fs11 = "docs/FS/FS-11-recalculation.md";

    /// <summary>The optional member FS-09 §2's rule sentence and FS-11 §2.7 (h) are about.</summary>
    private const string OptionalMember = "expressionEvaluator";

    /// <summary>The section of FS-09 that carries both the ledger and the rule.</summary>
    private const string SectionTwo = "## 2. ";

    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    /// <summary>
    /// The load-bearing one. FS-09 §2's rule names the minor the emitted string takes "in the
    /// build that first emits the object, and not before", so the two states it admits are
    /// decided by the serializer rather than by prose: while nothing writes the member the
    /// emitted version is below that minor, and once something does it is exactly that minor.
    /// </summary>
    /// <remarks>
    /// The serializer is asked rather than the record type, because what the rule is about is the
    /// emitted document. A member added to <see cref="FormulaReport"/> and not written would
    /// leave the version claim just as empty as no member at all.
    /// </remarks>
    [Fact]
    public void The_emitted_schema_version_is_where_section_2s_rule_puts_it()
    {
        Version stated = RuleVersion(Fs09, Section(Fs09, SectionTwo), RuleSentenceFs09());
        Version emitted = new(CompatibilityReport.SchemaVersion);

        if (EmitsTheOptionalMember())
        {
            emitted.ShouldBe(
                stated,
                $"{Fs09} §2 says the emitted `schemaVersion` moves to {stated} in the build that "
                + $"first emits `formulas.{OptionalMember}`, and this build emits it while "
                + $"CompatibilityReport.SchemaVersion reads {emitted}.");
            return;
        }

        emitted.ShouldBeLessThan(
            stated,
            $"{Fs09} §2 says the emitted `schemaVersion` moves to {stated} in the build that first "
            + $"emits `formulas.{OptionalMember}` \"and not before\", and no build emits it yet — "
            + $"CompatibilityReportSerializer writes no `{OptionalMember}` key. "
            + $"CompatibilityReport.SchemaVersion already reads {emitted}, so the rule names a "
            + "minor this schema has already spent: §2's own ledger attributes it to another "
            + "change. Name the next minor in both §2 and FS-11 §2.7 (h), or state the rule "
            + "against the version the ledger leaves free.");
    }

    /// <summary>
    /// The twin of the rule sentence in FS-11 §2.7 (h). It is the sentence phase 2 is built from,
    /// and it has to name the version FS-09 names — FS-09 §2 owns the schema contract, and a
    /// module restating it is a copy, not a second source.
    /// </summary>
    [Fact]
    public void FS_11_states_the_same_minor_for_the_optional_member_as_FS_09()
    {
        Version fs09 = RuleVersion(Fs09, Section(Fs09, SectionTwo), RuleSentenceFs09());
        Version fs11 = RuleVersion(Fs11, Read(Fs11), RuleSentenceFs11());

        fs11.ShouldBe(
            fs09,
            $"{Fs11} §2.7 (h) says the emitted `schemaVersion` moves to {fs11} and {Fs09} §2 says "
            + $"{fs09}. One of them is a stale copy; FS-09 §2 owns the schema's version contract.");
    }

    /// <summary>
    /// §2's ledger records which minor added which fields, and a sentence calling some member
    /// "the schema's first additive optional field" is a claim about the same ledger. The claim
    /// is optional — a change that withdraws it rather than correcting it is a fine outcome — but
    /// while it is written it has to name a field the ledger's earliest post-1.0 minor added.
    /// </summary>
    /// <remarks>
    /// Two "first exercise of the semver rule" sentences naming different fields is the drift
    /// this catches, and it survives every other gate in this assembly: the schema validates, the
    /// report conforms, and the two sentences sit four paragraphs apart in one section.
    /// </remarks>
    [Fact]
    public void No_member_is_called_the_first_additive_field_unless_the_ledger_says_so()
    {
        string section = Section(Fs09, SectionTwo);

        Match ledger = LedgerSentence().Match(section);
        ledger.Success.ShouldBeTrue(
            $"{Fs09} §2 no longer records which minor first exercised the semver rule in the "
            + "sentence form this test reads. That ledger is what a 'first additive optional "
            + "field' claim is measured against — reword the FS and this test together.");

        string[] ledgerFields =
            [.. BacktickedName().Matches(ledger.Groups["list"].Value).Select(static m => m.Groups["name"].Value)];
        ledgerFields.ShouldNotBeEmpty($"{Fs09} §2's ledger names no field for v{ledger.Groups["v"].Value}.");

        string attributed = string.Join(", ", ledgerFields.Select(static field => $"`{field}`"));

        foreach (Match claim in FirstAdditiveFieldClaim().Matches(section))
        {
            ledgerFields.ShouldContain(
                claim.Groups["field"].Value,
                $"{Fs09} §2 calls `{claim.Groups["field"].Value}` the schema's first additive "
                + $"optional field, and the same section's ledger attributes v{ledger.Groups["v"].Value} — "
                + $"the first exercise of that rule — to {attributed}. Both cannot be first.");
        }
    }

    /// <summary>
    /// The member's field list is transcribed three times — the schema, FS-09 §2's example and
    /// FS-11 §2.7 (h)'s block — and joined by nothing. A key added to one and not the others is
    /// the shape a consumer reads out of the wrong document.
    /// </summary>
    [Fact]
    public void The_three_copies_of_the_members_field_list_agree()
    {
        string[] schema =
            [.. MemberSchema().GetProperty("properties").EnumerateObject().Select(static p => p.Name)];
        schema.ShouldNotBeEmpty("The schema declares no properties for the optional member.");

        ExampleKeys(Fs09).ShouldBe(
            schema,
            ignoreOrder: true,
            $"{Fs09} §2's example of `formulas.{OptionalMember}` and the schema's properties disagree.");

        ExampleKeys(Fs11).ShouldBe(
            schema,
            ignoreOrder: true,
            $"{Fs11} §2.7 (h)'s block and the schema's properties disagree. FS-09 §2 is the "
            + "contract; this block is a copy of it.");

        // Every key required, which is what lets `name` and `version` carry a state in their
        // value: FS-09 §2 rule 4 and FS-11 §2.7 (h) rule 2 both turn on the key being present.
        string[] required =
            [.. MemberSchema().GetProperty("required").EnumerateArray().Select(static name => name.GetString()!)];
        required.ShouldBe(
            schema,
            ignoreOrder: true,
            $"{Fs09} §2 rule 4 states the identity fields are required and carry their state in "
            + "their value, so no property of this member is optional.");
    }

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

    /// <summary>Whether the serializer writes the member for a report exercising the formula block.</summary>
    private static bool EmitsTheOptionalMember() =>
        CompatibilityReportSerializer
            .ToJson(ReportFactory.Builder().Build(ReportFactory.Envelope(
                formulas: new FormulaReport(1420, 12, RecalcMode.Off, null))))
            .Contains($"\"{OptionalMember}\"", StringComparison.Ordinal);

    private static JsonElement MemberSchema() =>
        Schema.RootElement
            .GetProperty("properties").GetProperty("formulas")
            .GetProperty("properties").GetProperty(OptionalMember);

    /// <summary>
    /// The keys of the member's object as one document writes it out — the fenced example in
    /// FS-09 §2 and the block in FS-11 §2.7 (h). Neither carries a nested object, so the first
    /// closing brace after the opening key ends it.
    /// </summary>
    private static string[] ExampleKeys(string relativePath)
    {
        string document = Read(relativePath);
        string opening = $"\"{OptionalMember}\": {{";

        int start = document.IndexOf(opening, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{relativePath} no longer writes out `{OptionalMember}` as an object literal.");
        document.IndexOf(opening, start + opening.Length, StringComparison.Ordinal).ShouldBe(
            -1,
            $"{relativePath} writes `{OptionalMember}` out twice, so this test would read one of "
            + "two copies. Keep one.");

        int end = document.IndexOf('}', start + opening.Length);
        end.ShouldBeGreaterThan(start, $"{relativePath}'s `{OptionalMember}` block is not closed.");

        return [.. ObjectKey().Matches(document[(start + opening.Length)..end])
            .Select(static m => m.Groups["key"].Value)];
    }

    /// <summary>The minor a rule sentence names, required to appear exactly once in its scope.</summary>
    private static Version RuleVersion(string relativePath, string scope, Regex sentence)
    {
        MatchCollection found = sentence.Matches(scope);

        found.Count.ShouldBe(
            1,
            $"{relativePath} was expected to carry exactly one sentence naming the minor the "
            + $"emitted `schemaVersion` moves to when `{OptionalMember}` is first written, and "
            + $"carries {found.Count}. A reworded sentence is a deliberate edit — move this "
            + "pattern with it rather than leaving the version claim unread.");

        return new Version(found[0].Groups["v"].Value);
    }

    /// <summary>One <c>##</c> section, closed by the next heading of the same level.</summary>
    private static string Section(string relativePath, string heading)
    {
        string document = Read(relativePath);

        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{heading}' is gone from {relativePath}.");

        int end = document.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    private static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    [GeneratedRegex(@"emitted `schemaVersion` moves to `(?<v>1\.[0-9]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex RuleSentenceFs09();

    [GeneratedRegex(@"`schemaVersion` string emitted moves to `(?<v>1\.[0-9]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex RuleSentenceFs11();

    /// <summary>§2's ledger: which minor first exercised the semver rule, and what it added.</summary>
    [GeneratedRegex(
        @"\*\*v(?<v>1\.[0-9]+)\*\* adds (?<list>.+?) and is the first exercise of that rule",
        RegexOptions.CultureInvariant)]
    private static partial Regex LedgerSentence();

    [GeneratedRegex(
        @"`(?<field>[^`]+)` is the schema's first additive optional field",
        RegexOptions.CultureInvariant)]
    private static partial Regex FirstAdditiveFieldClaim();

    [GeneratedRegex(@"`(?<name>[^`]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex BacktickedName();

    /// <summary>A JSON object key at the start of a line, inside a documented example.</summary>
    [GeneratedRegex(@"^\s*""(?<key>[A-Za-z][A-Za-z0-9]*)"":", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ObjectKey();
}
