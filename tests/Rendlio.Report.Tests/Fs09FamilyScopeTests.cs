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
    /// <summary>The subsection's title, quoted verbatim by FS-00 §8 and by the schema's annotation.</summary>
    private const string SubsectionTitle = "Family scope of this contract";

    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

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
    /// The tail rather than the whole string. The site republishes the rule verbatim on its reference page, so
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

    /// <summary>An FS module by name — <c>FS-09</c>, <c>FS-09-compat-report.md</c>, <c>FS-00 §8</c>.</summary>
    [GeneratedRegex(@"FS-[0-9]{2}", RegexOptions.CultureInvariant)]
    private static partial Regex FsModuleReference();

    /// <summary>One row of FS-00 §8's range table: <c>| W1xxx | domain | owner |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*(?<range>W[0-9x]+)\s*\|\s*(?<domain>[^|]*?)\s*\|\s*(?<owner>[^|]*?)\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex RangeRow();
}
