using System.Globalization;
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

    /// <summary>
    /// The four counts FS-09 §2 rule 5 partitions the rules that needed the engine into — one
    /// bucket each, none in two. <c>prepared</c> stands apart and is not one of them.
    /// </summary>
    private static readonly string[] Dispositions = ["evaluated", "partial", "refused", "skipped"];

    /// <summary>The five counts, in the order both documents quote FS-11 §2.7 (g) case 1's run.</summary>
    private static readonly string[] CountOrder =
        ["prepared", "evaluated", "partial", "refused", "skipped"];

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
    /// §2 opens with the top-level shape block, and once the rule below moved off the minor the
    /// block emits, that block acquired a note naming the other one: the example shows what a
    /// build writes today and says, in a comment, what a report carrying the optional member
    /// reads instead. That is a fourth copy of one version claim, and rule 3 owns the number.
    /// </summary>
    /// <remarks>
    /// It is the copy nothing else can reach. The schema's `schemaVersion` is a pattern rather
    /// than a `const`, so no validation run reads this block; it is a fenced example, so no
    /// serializer test reads it either; and the two rule sentences this assembly already holds to
    /// each other are four paragraphs further down. A version move that updates the rules and
    /// forgets the block leaves the first thing a consumer copies stating the old minor.
    /// </remarks>
    [Fact]
    public void The_shape_blocks_version_note_names_the_minor_the_rule_names()
    {
        string section = Section(Fs09, SectionTwo);
        Version stated = RuleVersion(Fs09, section, RuleSentenceFs09());

        MatchCollection notes = ShapeBlockVersionNote().Matches(section);
        notes.Count.ShouldBe(
            1,
            $"{Fs09} §2's shape block was expected to carry exactly one note naming the minor a "
            + $"report carrying `{OptionalMember}` reads, and carries {notes.Count}. The block is "
            + "the example a consumer copies, so the note moves with the rule rather than being "
            + "dropped — reword it and this pattern together.");

        new Version(notes[0].Groups["carrying"].Value).ShouldBe(
            stated,
            $"{Fs09} §2's shape block says a report carrying `{OptionalMember}` reads "
            + $"schemaVersion {notes[0].Groups["carrying"].Value}, and rule 3 of the same section "
            + $"says {stated}. Rule 3 owns the number; this block is a copy of it.");
    }

    /// <summary>
    /// Rule 3 does not merely name a minor, it argues for the one it names: that it is the first
    /// minor §2's ledger leaves free. That claim is exactly the one this section lost once —
    /// `1.1` was free when the rule was written and was spent by a change that landed underneath
    /// it — so it is held rather than trusted. The minor the rule reserves must stand above every
    /// minor the ledger has issued.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The ledger is read over the <em>whole</em> of §2 and not over the opening sentence that
    /// names v1.1, because this section records a minor in more than one place: RE-1145 added
    /// `sheets[].pages` in an amendment paragraph four screens below the opener rather than by
    /// extending it. A read scoped to the opening paragraph would pass through that shape of
    /// change — which is the one this file has actually seen — so the scope is the section the
    /// rule itself names.
    /// </para>
    /// <para>
    /// Only the <c>v1.N</c> spelling counts as issuance, which is how §2 writes a minor it has
    /// spent ("v1.0 frozen at M1", "**v1.1** adds …", "a v1.0 consumer reading a v1.1 report").
    /// Rule 3's own reserved number and the shape block's note are written bare and backticked, so
    /// neither is read as an issue by this test — the reserved minor cannot satisfy itself. A
    /// recorded minor gaining another field does not red this either: it reads the numbers, not
    /// the field lists. It reds when the section issues the minor the rule is still holding.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_minor_the_rule_names_is_one_the_ledger_leaves_free()
    {
        string section = Section(Fs09, SectionTwo);
        Version stated = RuleVersion(Fs09, section, RuleSentenceFs09());

        Version[] issued =
            [.. MinorMention().Matches(section).Select(static m => new Version(m.Groups["v"].Value))];

        issued.ShouldNotBeEmpty(
            $"{Fs09} §2 no longer writes any minor it has issued in the `v1.N` form this test "
            + "reads, so the ledger it holds rule 3's reservation against cannot be read off the "
            + "section at all. Reword the FS and this pattern together rather than leaving the "
            + "reservation unmeasured.");

        stated.ShouldBeGreaterThan(
            issued.Max(),
            $"{Fs09} §2 rule 3 reserves schemaVersion {stated} for the build that first emits "
            + $"`{OptionalMember}` and calls it the first minor the ledger leaves free, while the "
            + $"same section has issued v{issued.Max()}. Move the rule to the next minor the "
            + "ledger leaves free, and FS-11 §2.7 (h)'s copy and §2's shape block with it.");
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

    /// <summary>
    /// The two worked examples, number for number. The field <em>list</em> is held together
    /// above; the <em>values</em> beside it were not, and they are transcribed the same way —
    /// one block in FS-09 §2, one in FS-11 §2.7 (h), joined by nothing but whoever last read
    /// both. A corrected count in one copy and not the other leaves two runs' arithmetic in the
    /// document the report is built from.
    /// </summary>
    [Fact]
    public void The_two_copies_of_the_examples_counts_agree()
    {
        Dictionary<string, int> fs09 = ExampleCounts(Fs09);
        Dictionary<string, int> fs11 = ExampleCounts(Fs11);

        fs09.ShouldNotBeEmpty($"{Fs09} §2's example carries no counts, so this test reads nothing.");
        fs09.Keys.ShouldBe(
            fs11.Keys,
            ignoreOrder: true,
            $"{Fs09} §2's example and {Fs11} §2.7 (h)'s name different counts.");

        foreach ((string count, int stated) in fs09)
        {
            fs11[count].ShouldBe(
                stated,
                $"{Fs09} §2's example says `{count}: {stated}` and {Fs11} §2.7 (h)'s copy says "
                + $"`{count}: {fs11[count]}`. One block was corrected and the other was not — "
                + "FS-09 §2 owns the report's shape and FS-11 §2.7 (h) is a copy of it.");
        }
    }

    /// <summary>
    /// The examples held to the rule that defines them. FS-09 §2 rule 5 says what a consumer may
    /// rely on everywhere — <c>evaluated + partial ≤ prepared</c>, and the four-way identity in
    /// which <c>evaluated + partial + refused + skipped</c> is the number of rules that needed
    /// the engine — so a worked example that breaks either is an example of nothing.
    /// </summary>
    /// <remarks>
    /// The four-way sum is compared to <c>prepared</c> only where <c>prepared</c> is non-zero.
    /// Rule 5 is explicit that the two sets coincide "only where every rule reached
    /// <c>PrepareExpression</c>", and names the one shape where they do not — FS-11 §2.7 (g)
    /// case 1, which reports <c>prepared: 0</c> beside a non-zero <c>refused</c>. An example
    /// rewritten to illustrate that case passes here without being weakened into vacuity,
    /// because <see cref="The_two_copies_of_the_case_1_example_agree_and_still_break_the_subtraction"/>
    /// reads it.
    /// </remarks>
    [Theory]
    [InlineData(Fs09)]
    [InlineData(Fs11)]
    public void The_examples_counts_satisfy_the_rule_that_defines_them(string relativePath)
    {
        Dictionary<string, int> counts = ExampleCounts(relativePath);

        foreach (string name in Dispositions)
        {
            counts.ShouldContainKey(
                name,
                $"{relativePath}'s example dropped `{name}`, which FS-09 §2 rule 5 counts among "
                + "the four dispositions.");
        }

        counts.ShouldContainKey("prepared", $"{relativePath}'s example dropped `prepared`.");

        int prepared = counts["prepared"];
        int reached = counts["evaluated"] + counts["partial"];
        int needed = Dispositions.Sum(name => counts[name]);

        reached.ShouldBeLessThanOrEqualTo(
            prepared,
            $"{relativePath}'s example has `evaluated + partial` = {reached} against "
            + $"`prepared` = {prepared}. FS-09 §2 rule 5 states `evaluated + partial ≤ prepared` "
            + "as the thing a consumer may rely on everywhere, because a rule must be prepared "
            + "before the engine can be asked for a single cell of it.");

        if (prepared > 0)
        {
            needed.ShouldBe(
                prepared,
                $"{relativePath}'s example has `evaluated + partial + refused + skipped` = "
                + $"{needed} against `prepared` = {prepared}. Rule 5 makes the four a partition "
                + "of the rules that needed the engine, and every one of them reached "
                + "`PrepareExpression` in an example that prepared anything at all — a budget-"
                + "`skipped` rule included, which FS-04 §7 prepares at collection before the cap "
                + "can cut it. Either the example's arithmetic is wrong, or it is now "
                + "illustrating FS-11 §2.7 (g) case 1, which reports `prepared: 0`.");
        }
    }

    /// <summary>
    /// The one worked example both documents quote inline rather than fence: FS-11 §2.7 (g)
    /// case 1, where nothing reaches <c>PrepareExpression</c>. It is quoted to carry an argument
    /// — that <c>refused</c> is not <c>prepared − evaluated</c> — so a copy edited into
    /// arithmetic agreement would silently withdraw the counterexample while leaving both
    /// sentences reading as though it stood.
    /// </summary>
    [Fact]
    public void The_two_copies_of_the_case_1_example_agree_and_still_break_the_subtraction()
    {
        int[] fs09 = CaseOneCounts(Fs09);
        int[] fs11 = CaseOneCounts(Fs11);

        fs11.ShouldBe(
            fs09,
            $"{Fs09} §2 rule 5 and {Fs11} §2.7 (h) rule 3 quote the same case-1 run with "
            + $"different numbers — [{string.Join(", ", fs09)}] against "
            + $"[{string.Join(", ", fs11)}].");

        // Order is the quotation's: prepared, evaluated, partial, refused, skipped.
        (fs09[1] + fs09[2]).ShouldBeLessThanOrEqualTo(
            fs09[0],
            "The case-1 quotation breaks the one identity rule 5 says holds everywhere.");
        fs09[3].ShouldNotBe(
            fs09[0] - fs09[1],
            $"{Fs09} §2 rule 5 quotes this run to show `refused` is not `prepared − evaluated`, "
            + "and in the run as quoted it now is. The counterexample has been edited into an "
            + "example; both sentences that lean on it are left claiming something their own "
            + "evidence no longer shows.");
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
    private static string[] ExampleKeys(string relativePath) =>
        [.. ObjectKey().Matches(ExampleBlock(relativePath)).Select(static m => m.Groups["key"].Value)];

    /// <summary>
    /// The numeric counts of the same block. Read as a map rather than a list because the two
    /// copies are compared count by count: a swapped pair of values reads as one list.
    /// </summary>
    private static Dictionary<string, int> ExampleCounts(string relativePath) =>
        ExampleCount().Matches(ExampleBlock(relativePath)).ToDictionary(
            static m => m.Groups["key"].Value,
            static m => int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture),
            StringComparer.Ordinal);

    /// <summary>
    /// FS-11 §2.7 (g) case 1's run as each document quotes it — <c>prepared</c> first, then the
    /// four dispositions in <see cref="CountOrder"/>.
    /// </summary>
    private static int[] CaseOneCounts(string relativePath)
    {
        MatchCollection found = CaseOneRun().Matches(Read(relativePath));

        found.Count.ShouldBe(
            1,
            $"{relativePath} was expected to quote FS-11 §2.7 (g) case 1's run exactly once and "
            + $"quotes it {found.Count} times. A reworded quotation is a deliberate edit — move "
            + "this pattern with it rather than leaving the counterexample unread.");

        return
        [
            .. CountOrder.Select(name =>
                int.Parse(found[0].Groups[name].Value, CultureInfo.InvariantCulture)),
        ];
    }

    /// <summary>The body of the one <c>expressionEvaluator</c> object a document writes out.</summary>
    private static string ExampleBlock(string relativePath)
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

        return document[(start + opening.Length)..end];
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

    /// <summary>§2's shape block: the minor a report carrying the optional member reads.</summary>
    [GeneratedRegex(
        @"""schemaVersion"":\s*""1\.[0-9]+"",\s*//\s*(?<carrying>1\.[0-9]+) in a report carrying",
        RegexOptions.CultureInvariant)]
    private static partial Regex ShapeBlockVersionNote();

    /// <summary>
    /// A minor this section has issued, written <c>v1.N</c> — the spelling §2 uses for a minor
    /// that exists, and never for the one rule 3 reserves.
    /// </summary>
    [GeneratedRegex(@"\bv(?<v>1\.[0-9]+)\b", RegexOptions.CultureInvariant)]
    private static partial Regex MinorMention();

    [GeneratedRegex(@"`(?<name>[^`]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex BacktickedName();

    /// <summary>A JSON object key at the start of a line, inside a documented example.</summary>
    [GeneratedRegex(@"^\s*""(?<key>[A-Za-z][A-Za-z0-9]*)"":", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ObjectKey();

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
