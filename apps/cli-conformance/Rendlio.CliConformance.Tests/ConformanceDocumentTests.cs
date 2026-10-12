namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The few claims CONFORMANCE.md §4 makes <em>about this suite</em>, held to it.
/// </summary>
/// <remarks>
/// <para>§4 says where each open row is filed and, for two of them, which suite construct carries
/// the expectation the ruling will move. Both halves rot silently: a resolved row rewritten without
/// its tracker key leaves the next reader with no way back to the reasoning, and a renamed type
/// leaves the document pointing at nothing. Neither shows up in a red suite, because the document
/// is prose.</para>
/// <para>Deliberately narrow. This is not a test that CONFORMANCE.md says what it says — the
/// document is the contract, and the rows above are its execution. It asserts only the
/// cross-references §4 adds, on stable tokens (a tracker key, a type name) rather than on wording,
/// so rewording a row is free and losing a pointer is not.</para>
/// </remarks>
[Trait("Row", "doc")]
public sealed class ConformanceDocumentTests
{
    /// <summary>The RFC and work item §4 files all three open rows as.</summary>
    private const string Rfc = "RFC-0001";

    /// <summary>The tracker key of the work item that filed it.</summary>
    private const string WorkItem = "RE-236";

    private static readonly Lazy<string> LazyOpenRows = new(static () =>
    {
        string document = File.ReadAllText(RepoPaths.ConformanceDocument);

        int start = document.IndexOf("## 4. Open rows", StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, $"'{RepoPaths.ConformanceDocument}' has no §4 heading.");

        int end = document.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    });

    [Theory]
    [InlineData("OPEN-A")]
    [InlineData("OPEN-B")]
    [InlineData("OPEN-C")]
    public void Every_open_row_names_the_rfc_and_the_work_item_it_is_filed_as(string row)
    {
        string section = LazyOpenRows.Value;

        section.ShouldContain(row, Case.Sensitive);
        section.ShouldContain(Rfc, Case.Sensitive);
        section.ShouldContain(WorkItem, Case.Sensitive);

        // Per row, not just per section: a row resolved and rewritten in place must either keep a
        // pointer to the reasoning or say it is resolved. Losing both is the failure.
        string line = section
            .Split('\n')
            .Single(candidate => candidate.Contains($"| {row} ", StringComparison.Ordinal));

        line.ShouldContain(Rfc, Case.Sensitive);
    }

    [Theory]
    [InlineData(typeof(VbaContract))]
    [InlineData(typeof(RealLegRosterTests))]
    public void Every_suite_construct_section_4_names_still_exists_under_that_name(Type construct)
    {
        // The pointer direction the compiler cannot check: §4 cites these by name in prose.
        LazyOpenRows.Value.ShouldContain(construct.Name, Case.Sensitive);
    }
}
