namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The few claims CONFORMANCE.md §4 makes <em>about this suite</em>, held to it.
/// </summary>
/// <remarks>
/// <para>§4 makes three kinds of cross-reference and every one of them rots silently, because the
/// document is prose: it says where each open row is filed (a resolved row rewritten without its
/// tracker key leaves the next reader with no way back to the reasoning), which suite construct
/// carries the expectation two of the rulings will move (a renamed type leaves the document
/// pointing at nothing), and where the RFC itself lives (a file the engine lane is free to
/// rename). None of the three shows up in a red suite on its own.</para>
/// <para>Deliberately narrow. This is not a test that CONFORMANCE.md says what it says — the
/// document is the contract, and the rows above are its execution. It asserts only the
/// cross-references §4 adds, on stable tokens (a tracker key, a type name, a path) rather than on
/// wording, so rewording a row is free and losing a pointer is not.</para>
/// </remarks>
[Trait("Row", "doc")]
public sealed class ConformanceDocumentTests
{
    /// <summary>The RFC and work item §4 files all three open rows as.</summary>
    private const string Rfc = "RFC-0001";

    /// <summary>The tracker key of the work item that filed it.</summary>
    private const string WorkItem = "RE-236";

    /// <summary>
    /// The RFC document §4 cites by path. Repo-relative with forward slashes, because that is how
    /// the document writes it and this same constant is what the assertion looks for in the prose —
    /// one spelling, so the citation and the file check cannot drift apart. Deliberately not a
    /// <see cref="RepoPaths"/> accessor for that reason: a <c>Path.Combine</c> of segments would be
    /// a second spelling with nothing tying it to the first.
    /// </summary>
    private const string RfcDocument = "docs/rfc/0001-vba-status-fs16-vs-fs09.md";

    [Theory]
    [InlineData("OPEN-A")]
    [InlineData("OPEN-B")]
    [InlineData("OPEN-C")]
    public void Every_open_row_names_the_rfc_and_the_work_item_it_is_filed_as(string row)
    {
        string section = OpenRows();

        section.ShouldContain(row, Case.Sensitive);
        section.ShouldContain(Rfc, Case.Sensitive);
        section.ShouldContain(WorkItem, Case.Sensitive);

        // Per row, not just per section: a row resolved and rewritten in place must either keep a
        // pointer to the reasoning or say it is resolved. Losing both is the failure.
        //
        // The per-row token is the TRACKER KEY, not the RFC number, and that is RFC-0001's call
        // rather than a preference. Its §6, verbatim: "The key sits in the table's `#` column
        // rather than inside the issue cells, and that is deliberate: §3.1 of this document quotes
        // OPEN-C's issue text verbatim and §2.6 proposes replacement text for OPEN-A's, so leaving
        // those cells byte-identical is what keeps both this RFC's quotations and its day-of edit
        // exact." So the row line reads `| OPEN-A — RE-236 |` today, and §2.6(b)'s prescribed
        // *resolved* row keeps RE-236 in the `#` cell while adding RFC-0001 to the issue cell.
        // RE-236 is the token present in both forms, which is what makes it the invariant. The RFC
        // number is named once, in the paragraph under the table, and the section assertion above
        // is what holds that.
        string[] rowLines =
        [
            .. section
                .Split('\n')
                .Where(candidate => candidate.Contains($"| {row} ", StringComparison.Ordinal)),
        ];

        rowLines
            .ShouldHaveSingleItem(
                $"§4's table should carry exactly one row whose `#` cell opens with '{row}'.")
            .ShouldContain(
                WorkItem,
                Case.Sensitive,
                $"§4's {row} row has lost its tracker key. That key is the reader's way back to the "
                + "reasoning, and RFC-0001 §6 puts it in the `#` cell precisely so the issue cell "
                + "can stay byte-identical for the RFC's own quotations.");
    }

    [Theory]
    [InlineData(typeof(VbaContract))]
    [InlineData(typeof(RealLegRosterTests))]
    public void Every_suite_construct_section_4_names_still_exists_under_that_name(Type construct)
    {
        // The pointer direction the compiler cannot check: §4 cites these by name in prose.
        OpenRows().ShouldContain(construct.Name, Case.Sensitive);
    }

    [Fact]
    public void The_rfc_document_section_4_cites_by_path_is_really_there()
    {
        // §4's one filesystem claim, and the last of its cross-references left unchecked. The
        // theory above covers the pointers *into* this suite; this is the pointer out of it, and it
        // rots the same way — the engine lane owns that file, so a rename there leaves this
        // document citing nothing, and no compiler in either lane notices.
        //
        // Held back on purpose until now: while RE-236 was unmerged the citation was a forward
        // reference and this assertion would have been red on a correct branch. RE-236 has landed,
        // so the claim is checkable — and a checkable claim left unchecked is what this class
        // exists to stop. Reading the engine tree is fine here for the same reason reading
        // schemas/compat-report.v1.schema.json is (rule 1 forbids writing to it, not reading it).
        OpenRows().ShouldContain(
            RfcDocument,
            Case.Sensitive,
            "§4 no longer cites the RFC by path. If the citation moved to the key alone that is a "
            + "choice, but make it deliberately — delete this fact with it.");

        File.Exists(Path.Combine(RepoPaths.Root, RfcDocument)).ShouldBeTrue(
            $"CONFORMANCE.md §4 cites '{RfcDocument}' and there is no such file. Either the RFC "
            + "moved and §4 needs the new path, or the citation was wrong when it was written.");
    }

    /// <summary>§4, sliced out of the document.</summary>
    /// <returns>The section text.</returns>
    private static string OpenRows() =>
        ConformanceDocument.Section(ConformanceDocument.OpenRowsHeading);
}
