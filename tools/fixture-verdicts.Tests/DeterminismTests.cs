using Rendlio.Tools.FixtureVerdicts;

namespace FixtureVerdicts.Tests;

/// <summary>
/// The properties that make the ledger reviewable and the probe idempotent. Both are asserted
/// without Excel: the renderer is a pure function, and the committed file is on disk.
/// </summary>
public sealed class DeterminismTests
{
    [Fact]
    public void Rendering_is_a_pure_function_of_the_rows()
    {
        IReadOnlyList<VerdictRow> rows = [Row("spec/fixtures/PARSE/b/input.xlsx"), Row("spec/fixtures/PARSE/a/input.xlsx")];

        VerdictLedger.Render(rows).ShouldBe(VerdictLedger.Render(rows));
    }

    [Fact]
    public void Rendering_sorts_by_path_regardless_of_the_order_it_is_given()
    {
        string ascending = VerdictLedger.Render(
            [Row("spec/fixtures/PARSE/a/input.xlsx"), Row("spec/fixtures/PARSE/b/input.xlsx")]);
        string descending = VerdictLedger.Render(
            [Row("spec/fixtures/PARSE/b/input.xlsx"), Row("spec/fixtures/PARSE/a/input.xlsx")]);

        descending.ShouldBe(ascending);
        ascending.IndexOf("PARSE/a", StringComparison.Ordinal)
            .ShouldBeLessThan(ascending.IndexOf("PARSE/b", StringComparison.Ordinal));
    }

    [Fact]
    public void Rendered_bytes_are_lf_terminated_with_no_carriage_returns()
    {
        // .editorconfig wants LF and a final newline, and `dotnet format --verify-no-changes` gates
        // on it — so a Windows developer running the probe must not produce a file CI then rejects.
        string rendered = VerdictLedger.Render([Row("spec/fixtures/PARSE/a/input.xlsx")]);

        rendered.ShouldNotContain("\r");
        rendered.ShouldEndWith("}\n");
    }

    [Fact]
    public void Null_fields_are_omitted_rather_than_written_as_null()
    {
        string rendered = VerdictLedger.Render(
            [Row("spec/fixtures/PARSE/a/input.xlsx") with { ExcelBuild = null, Remediation = null }]);

        rendered.ShouldNotContain("null");
        rendered.ShouldNotContain("excelBuild");
        rendered.ShouldNotContain("remediation");
    }

    [Fact]
    public void Prose_in_an_evidence_pointer_survives_a_round_trip_unescaped()
    {
        // Escaped section signs and em dashes would make the diff this file exists to be read as
        // unreadable, so the renderer uses a relaxed encoder. Pinned here because it is a
        // serializer option somebody could "tidy up".
        using var repo = TestRepo.Create();
        const string Evidence = "docs/FS/FS-00-architecture.md §11 — the fixture's intent isn't a guess";
        string sha = repo.WriteWorkbook(TestRepo.DefaultWorkbook, "workbook-a");

        string rendered = VerdictLedger.Render([Row(TestRepo.DefaultWorkbook) with { Sha256 = sha, Evidence = Evidence }]);

        rendered.ShouldContain("§11 — the fixture's intent isn't a guess");
        rendered.ShouldNotContain("\\u");

        repo.WriteLedger(Slice(rendered));
        VerdictLedger.Load(repo.Root).Rows.ShouldNotBeNull().ShouldHaveSingleItem().Evidence.ShouldBe(Evidence);
    }

    [Fact]
    public void What_the_renderer_writes_is_what_the_loader_reads_back()
    {
        // The idempotency the probe contract promises, minus the Excel half: rows in, same rows out.
        using var repo = TestRepo.Create();
        string a = repo.WriteWorkbook("spec/fixtures/PARSE/a/input.xlsx", "a");
        string b = repo.WriteWorkbook("spec/fixtures/PARSE/b/input.xlsx", "b");
        IReadOnlyList<VerdictRow> rows =
        [
            Row("spec/fixtures/PARSE/a/input.xlsx") with { Sha256 = a },
            Row("spec/fixtures/PARSE/b/input.xlsx") with
            {
                Sha256 = b,
                Verdict = Verdict.RefusesUndeclared,
                Remediation = "Bug: something owns this",
            },
        ];

        repo.WriteLedger(Slice(VerdictLedger.Render(rows)));

        VerdictLedger.Load(repo.Root).Rows.ShouldBe(rows);
    }

    [Fact]
    public void The_committed_ledger_is_exactly_what_the_probe_would_write()
    {
        // The acceptance criterion "re-running the probe on an unchanged tree leaves no diff", for
        // everything except the Excel observation itself. If someone hand-edits the committed file
        // into a shape the renderer would not produce, the next probe run would rewrite it and the
        // diff would be noise nobody could review.
        VerdictLedger.Result loaded = VerdictLedger.Load(RepoRoot.Path);
        IReadOnlyList<VerdictRow> rows = loaded.Rows.ShouldNotBeNull();

        string committed = File.ReadAllText(RepoLocator.Absolute(RepoRoot.Path, Message.LedgerRelativePath))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        VerdictLedger.Render(rows).ShouldBe(committed);
    }

    private static string Slice(string rendered)
    {
        int start = rendered.IndexOf('[', StringComparison.Ordinal);
        int end = rendered.LastIndexOf(']');
        return rendered[start..(end + 1)];
    }

    private static VerdictRow Row(string path) => new(
        path,
        "0e01502e6ecce222383d49189150d2d5e58e17d3522bd044810809f08d36f139",
        Verdict.Opens,
        UnsafeToProbe: false,
        "spec/fixtures/PARSE/thing/README.md §Intent — a synthetic row",
        "16.0.20326",
        Remediation: null);
}
