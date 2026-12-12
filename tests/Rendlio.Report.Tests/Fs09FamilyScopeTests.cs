using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Report.Tests;

/// <summary>
/// FS-09 §2.1 "Family scope of this contract" splits the report's top level into a
/// <em>family envelope core</em> that every future Rendlio engine's report shares and
/// <em>grid-engine payload sections</em> that only this schema carries. That split is a prose
/// sentence in one file and a <c>required</c> list in another, and nothing connected them: the
/// day <c>schemas/compat-report.v1.schema.json</c> gains a fourteenth top-level member, the
/// subsection silently starts describing a shape that no longer exists, and the first reader to
/// notice is whoever is trying to publish the sibling schema the subsection promises. So these
/// tests read both files and pin one to the other.
/// <para>
/// Same shape as <see cref="RepoEncodingHygieneTests"/> — a repo-oracle suite living here
/// because <see cref="RepoPaths"/> already resolves the root, because this project already
/// treats the committed schema as the contract (<see cref="SchemaConformanceTests"/>), and
/// because <c>dotnet test</c> is the one gate every contributor already runs. FS-01
/// has the same arrangement in <c>ParseWarningsTests.FsTable</c>.
/// </para>
/// </summary>
public sealed partial class Fs09FamilyScopeTests
{
    private const string Fs09 = "docs/FS/FS-09-compat-report.md";
    private const string Fs00 = "docs/FS/FS-00-architecture.md";

    /// <summary>The subsection's title, quoted verbatim by FS-00 §8 and by the schema's annotation.</summary>
    private const string SubsectionTitle = "Family scope of this contract";

    private const string SubsectionHeading = "### 2.1 " + SubsectionTitle;

    /// <summary>The last numbered section FS-09 has; §1–§7 are cited from other modules and tests.</summary>
    private const int LastNumberedSection = 7;

    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    /// <summary>
    /// The placement ruling this subsection shipped under: appended inside §2 as an h3, because
    /// FS-09's section numbers are cited across the repo and renumbering them silently rots every
    /// citation. A new <c>## N.</c> inserted above §7 is what this catches.
    /// </summary>
    [Fact]
    public void The_subsection_is_an_h3_inside_section_2_and_renumbers_nothing()
    {
        string document = Fs09Text();

        int heading = document.IndexOf(SubsectionHeading, StringComparison.Ordinal);
        heading.ShouldBeGreaterThanOrEqualTo(0, $"'{SubsectionHeading}' is gone from {Fs09}.");
        document.IndexOf(SubsectionHeading, heading + 1, StringComparison.Ordinal)
            .ShouldBe(-1, $"'{SubsectionHeading}' appears twice in {Fs09}.");

        int sectionTwo = document.IndexOf("\n## 2. ", StringComparison.Ordinal);
        int sectionThree = document.IndexOf("\n## 3. ", StringComparison.Ordinal);
        heading.ShouldBeGreaterThan(sectionTwo, $"The subsection escaped §2 in {Fs09}.");
        heading.ShouldBeLessThan(sectionThree, $"The subsection escaped §2 in {Fs09}.");

        int previous = -1;
        for (int section = 1; section <= LastNumberedSection; section++)
        {
            int index = document.IndexOf($"\n## {section}. ", StringComparison.Ordinal);
            index.ShouldBeGreaterThan(
                previous,
                $"{Fs09} §{section} is missing or out of order — FS-09's section numbers are cited "
                + "from other FS modules, from tests and from work items, so they never renumber.");
            previous = index;
        }
    }

    /// <summary>
    /// The load-bearing one. Every top-level member of the schema is either envelope core or
    /// grid-engine payload — there is no third category and no unclassified member, because the
    /// sibling schema the subsection promises is built by keeping one list and replacing the other.
    /// </summary>
    [Fact]
    public void The_envelope_core_and_the_payload_sections_partition_the_schemas_top_level()
    {
        string[] envelope = DeclaredNames(EnvelopeSentence(), "family envelope core");
        string[] payload = DeclaredNames(PayloadSentence(), "grid-engine payload sections");

        envelope.ShouldNotBeEmpty();
        payload.ShouldNotBeEmpty();
        envelope.Intersect(payload, StringComparer.Ordinal).ShouldBeEmpty(
            "A field cannot be both envelope core and grid-engine payload.");

        string[] classified = [.. envelope, .. payload];

        classified.ShouldBe(
            SchemaTopLevelRequired(),
            ignoreOrder: true,
            $"{Fs09} §2.1 and the schema's `required` list disagree about the report's top level. "
            + "A member added to one belongs in the other — classify it as envelope core (shared by "
            + "every future engine) or as grid-engine payload (this schema only).");

        classified.ShouldBe(
            SchemaTopLevelProperties(),
            ignoreOrder: true,
            $"{Fs09} §2.1 and the schema's `properties` disagree — an optional top-level member is "
            + "still a member of the family contract and must be classified.");
    }

    /// <summary>
    /// The schema's own annotation repeats the envelope core for whoever reads the published
    /// contract without the FS. Two copies of a list is two chances to be wrong, so the copy is
    /// pinned to the original rather than to a third transcription here.
    /// <para>
    /// It repeats the rule and cites nothing: the annotation used to close on "see
    /// docs/FS/FS-09-compat-report.md §2", which is a path into this repo published on a public
    /// URL. <see cref="The_published_schema_points_at_nothing_inside_this_repo"/> is what keeps it
    /// out; the pinning this test does is what makes the citation unnecessary.
    /// </para>
    /// </summary>
    [Fact]
    public void The_schemas_annotation_repeats_the_envelope_core()
    {
        Schema.RootElement.TryGetProperty("$comment", out JsonElement comment).ShouldBeTrue(
            "The schema no longer carries the family-scope annotation (FS-09 §2.1).");

        string text = comment.GetString()!;

        Match parenthetical = AnnotationEnvelopeList().Match(text);
        parenthetical.Success.ShouldBeTrue(
            "The annotation no longer spells the envelope core as 'envelope core (a, b, …)', which "
            + "is the form this test reads it in.");

        string[] listed = [.. parenthetical.Groups["list"].Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

        listed.ShouldBe(
            DeclaredNames(EnvelopeSentence(), "family envelope core"),
            ignoreOrder: true,
            $"The schema's annotation and {Fs09} §2.1 disagree about which fields are envelope core.");
    }

    /// <summary>
    /// This file is the published contract literally: the website vendors these bytes and serves
    /// them unmodified at the <c>$id</c> URL, so whatever is written here is publication. A repo
    /// path or an FS module name is therefore not a harmless annotation — it puts this repo's
    /// layout on a public URL, and the consumer who reads it has nothing to follow, because the
    /// document it names ships to nobody.
    /// <para>
    /// The whole file rather than <c>$comment</c> alone: the leak is "an internal pointer reaches a
    /// public URL", and a <c>description</c> publishes one exactly as well as an annotation does.
    /// A bare <c>§</c> is deliberately not on the list — a section sign is punctuation, and every
    /// citation this is meant to catch carries the module name <see cref="FsModuleReference"/>
    /// matches, so forbidding it would cost a legitimate wording without closing anything.
    /// </para>
    /// </summary>
    [Fact]
    public void The_published_schema_points_at_nothing_inside_this_repo()
    {
        const string Rule = "The schema is served verbatim at its $id URL, so an internal pointer "
            + "here is published. State the rule in the schema and leave the citation in the FS.";

        string schema = File.ReadAllText(RepoPaths.CompatReportSchema);

        schema.ShouldNotContain("docs/", customMessage: Rule);
        schema.ShouldNotContain(".md", customMessage: Rule);
        schema.ShouldNotContain(SubsectionTitle, customMessage: Rule);
        FsModuleReference().Matches(schema).ShouldBeEmpty(Rule);
    }

    /// <summary>
    /// Where the annotation stops is the whole of the edit this test was written for: the internal
    /// citation that used to close it sat between the rule and the rule's period, so "the pointer
    /// is gone" and "the annotation ends here" are one statement measured two ways.
    /// <see cref="The_published_schema_points_at_nothing_inside_this_repo"/> is the denylist, and
    /// it catches the clause that was actually removed; this is the boundary, and it catches the
    /// next one too — a clause naming no FS module and no file would walk through the denylist
    /// intact, and it would still be published.
    /// <para>
    /// The tail rather than the whole string: the envelope list is already pinned to FS-09 §2.1 by
    /// <see cref="The_schemas_annotation_repeats_the_envelope_core"/>, and transcribing it a third
    /// time here would give one list two masters. What follows that list is a rule with no second
    /// copy anywhere in the repo, and the site republishes it verbatim on its reference page — so
    /// it is pinned literally, and nothing may trail it.
    /// </para>
    /// </summary>
    [Fact]
    public void The_annotation_closes_on_the_family_rule_with_nothing_after_it()
    {
        const string ClosingRule = "This schema is never extended to carry another format.";

        Schema.RootElement.TryGetProperty("$comment", out JsonElement comment).ShouldBeTrue(
            "The schema no longer carries the family-scope annotation (FS-09 §2.1).");

        comment.GetString()!.ShouldEndWith(
            ClosingRule,
            Case.Sensitive,
            $"The annotation no longer ends on '{ClosingRule}'. Whatever trails it is published: "
            + "the site serves this file's bytes unmodified at the $id URL and renders the "
            + "annotation on its public reference page. A citation belongs in FS-09 §2.1, which "
            + "ships to nobody.");
    }

    /// <summary>
    /// <c>$comment</c> is an annotation only where the validator never looks it up as a schema
    /// member. At the root it is inert; inside a <c>properties</c> map it is a property
    /// <em>name</em> (proved below), and reports would then be validated against a member no
    /// engine emits. So the committed schema carries exactly one, at the root.
    /// </summary>
    [Fact]
    public void The_schema_carries_exactly_one_annotation_and_it_is_at_the_root()
    {
        List<string> paths = [];
        CollectAnnotations(Schema.RootElement, "$", paths);

        paths.ShouldBe(
            ["$"],
            $"A $comment below the schema root is not an annotation to {nameof(JsonSchemaValidator)} — "
            + "inside `properties` it names a member, and elsewhere it is dropped silently. Document "
            + "individual fields in FS-09 §2 instead.");
    }

    [Fact]
    public void An_annotation_beside_a_constraint_suppresses_nothing()
    {
        using var schema = JsonDocument.Parse("""{"$comment": "annotation", "type": "string", "pattern": "^a$"}""");
        using var violating = JsonDocument.Parse("\"b\"");
        using var conforming = JsonDocument.Parse("\"a\"");

        JsonSchemaValidator.Validate(schema.RootElement, violating.RootElement)
            .ShouldContain(error => error.Contains("does not match pattern", StringComparison.Ordinal));
        JsonSchemaValidator.Validate(schema.RootElement, conforming.RootElement).ShouldBeEmpty();
    }

    /// <summary>The reason for the root-only rule above, stated as behaviour rather than as a claim.</summary>
    [Fact]
    public void An_annotation_inside_properties_is_read_as_a_member_name()
    {
        using var schema = JsonDocument.Parse("""{"type": "object", "properties": {"$comment": {"type": "string"}}}""");
        using var instance = JsonDocument.Parse("""{"$comment": 1}""");

        JsonSchemaValidator.Validate(schema.RootElement, instance.RootElement)
            .ShouldContain(error => error.Contains("$.$comment: expected type string", StringComparison.Ordinal));
    }

    /// <summary>
    /// FS-09 §2.1 reserves W0xxx–W8xxx to this engine and shares W9xxx with the family. FS-00 §8
    /// is where the ranges are actually handed out, so the two drift the moment one is edited
    /// alone — the cross-reference line under that table exists to stop it, and this pins it.
    /// </summary>
    [Fact]
    public void FS_00_hands_out_ranges_inside_the_space_FS_09_reserves()
    {
        (string Range, string Owner)[] rows =
        [
            .. RangeRow().Matches(Fs00WarningCodeSection()).Select(static row => (
                row.Groups["range"].Value,
                row.Groups["owner"].Value)),
        ];

        rows.Length.ShouldBeGreaterThan(5, $"The §8 range table is gone from {Fs00} or has changed shape.");

        foreach ((string range, string owner) in rows)
        {
            range.Length.ShouldBe(
                5,
                $"'{range}' is wider than four digits, so it falls outside the W0xxx–W9xxx space "
                + "FS-09 §2.1 reserves. Widening that space is an amendment to both documents.");

            if (range[1] == '9')
            {
                owner.ShouldContain(
                    "reserved",
                    customMessage: "FS-09 §2.1 makes W9xxx family-shared and reserved; "
                        + $"'{range}' hands it to '{owner}' instead.");
            }
        }

        rows.ShouldContain(row => row.Range[1] == '9', "No W9xxx row is left in the §8 table.");
    }

    [Fact]
    public void FS_00_points_at_the_subsection_that_owns_the_family_rule()
    {
        string section = Fs00WarningCodeSection();

        int crossReference = section.IndexOf(SubsectionTitle, StringComparison.Ordinal);
        crossReference.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Fs00} §8 no longer cites FS-09's '{SubsectionTitle}', so the two can drift apart "
            + "unnoticed — that line is the only thing joining them.");

        section[..crossReference].ShouldContain("FS-09");
        section[crossReference..].ShouldNotContain("| W", Case.Sensitive);
    }

    /// <summary>The reservation wording the ranges above are measured against.</summary>
    [Fact]
    public void The_namespace_paragraph_reserves_the_sub_nine_thousand_space()
    {
        string subsection = Subsection();

        // The FS writes the range with an en dash (U+2013), not a hyphen.
        subsection.ShouldContain("`W0xxx–W8xxx` are scoped to this engine");
        subsection.ShouldContain("`W9xxx`");
        subsection.ShouldContain("family-shared");
    }

    private static string Fs09Text() => Read(Fs09);

    private static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>FS-09 §2.1, sliced out so no other paragraph of §2 can contribute a match.</summary>
    private static string Subsection()
    {
        string document = Fs09Text();

        int start = document.IndexOf(SubsectionHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{SubsectionHeading}' is gone from {Fs09}.");

        int end = document.IndexOf("\n## ", start, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>FS-00 §8, sliced by heading so no other table in the module can contribute rows.</summary>
    private static string Fs00WarningCodeSection()
    {
        const string Heading = "## 8. Warning codes & exit codes";
        string document = Read(Fs00);

        int start = document.IndexOf(Heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{Heading}' is gone from {Fs00}.");

        int end = document.IndexOf("\n## ", start + Heading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>The backticked field names of one of §2.1's two declaring sentences.</summary>
    private static string[] DeclaredNames(Regex sentence, string what)
    {
        Match match = sentence.Match(Subsection());
        match.Success.ShouldBeTrue(
            $"{Fs09} §2.1 no longer declares the {what} in the sentence form this test reads. Reword "
            + "the FS and this test together — the split is the contract, the wording is not.");

        return [.. BacktickedName().Matches(match.Groups["list"].Value)
            .Select(static name => name.Groups["name"].Value)];
    }

    private static string[] SchemaTopLevelRequired() =>
        [.. Schema.RootElement.GetProperty("required").EnumerateArray().Select(static name => name.GetString()!)];

    private static string[] SchemaTopLevelProperties() =>
        [.. Schema.RootElement.GetProperty("properties").EnumerateObject().Select(static member => member.Name)];

    private static void CollectAnnotations(JsonElement element, string path, List<string> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty member in element.EnumerateObject())
                {
                    if (string.Equals(member.Name, "$comment", StringComparison.Ordinal))
                    {
                        found.Add(path);
                        continue;
                    }

                    CollectAnnotations(member.Value, $"{path}.{member.Name}", found);
                }

                break;
            case JsonValueKind.Array:
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    CollectAnnotations(item, $"{path}[{index++}]", found);
                }

                break;
            default:
                break;
        }
    }

    [GeneratedRegex(@"The fields (?<list>.+?) form the \*\*family envelope core\*\*", RegexOptions.CultureInvariant)]
    private static partial Regex EnvelopeSentence();

    [GeneratedRegex(@"The sections (?<list>.+?) are \*\*grid-engine payload sections\*\*", RegexOptions.CultureInvariant)]
    private static partial Regex PayloadSentence();

    [GeneratedRegex(@"`(?<name>[A-Za-z][A-Za-z0-9]*)`", RegexOptions.CultureInvariant)]
    private static partial Regex BacktickedName();

    [GeneratedRegex(@"envelope core \((?<list>[^)]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex AnnotationEnvelopeList();

    /// <summary>An FS module by name — <c>FS-09</c>, <c>FS-09-compat-report.md</c>, <c>FS-00 §8</c>.</summary>
    [GeneratedRegex(@"FS-[0-9]{2}", RegexOptions.CultureInvariant)]
    private static partial Regex FsModuleReference();

    /// <summary>One row of FS-00 §8's range table: <c>| W1xxx | domain | owner |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*(?<range>W[0-9x]+)\s*\|\s*(?<domain>[^|]*?)\s*\|\s*(?<owner>[^|]*?)\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex RangeRow();
}
