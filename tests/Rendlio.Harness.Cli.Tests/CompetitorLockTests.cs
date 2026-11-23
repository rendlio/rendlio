namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>tools/competitors.lock.json</c> — FS-13 §6.3's pin manifest: the committed file, and the
/// reader that will not let a row be wrong quietly.
/// </summary>
/// <remarks>
/// <para>A lock is a file where a typo is silent by construction. A misspelled <c>imageDigest</c>
/// key leaves a competitor unidentified while the row still looks pinned, and a benchmark figure
/// measured from an artefact nobody can name is worse than no figure: it looks like evidence. So the
/// reader rejects undeclared keys and every row is checked whole, the arrangement
/// <c>FontLockReader</c> and <c>HarnessConfigReader</c> already use.</para>
/// <para>The committed file is asserted to pin NOTHING. That is not a placeholder — FS-13 OPEN-6 is
/// undecided, and until legal review has said which competitors may be benchmarked and on what
/// basis, an empty list is the only honest content. It is also FS-13 §6.4's publication fence made
/// mechanical: nothing pinned, nothing runnable, nothing to publish by accident.</para>
/// </remarks>
public sealed class CompetitorLockTests
{
    private const string Path = CompetitorLockReader.RelativePath;

    private const string Digest = "sha256:0000000000000000000000000000000000000000000000000000000000000000";

    [Fact]
    public void The_committed_manifest_reads_and_pins_nothing()
    {
        CompetitorLockReader.Result read = CompetitorLockReader.Load(TestCorpus.RepoRoot);

        read.Findings.ShouldBeEmpty();
        CompetitorLock manifest = read.Lock.ShouldNotBeNull();

        manifest.SchemaVersion.ShouldBe(CompetitorLockReader.SupportedVersion);
        manifest.Competitors.ShouldBeEmpty(
            "FS-13 OPEN-6 has not been decided: the candidate list and each licence's "
                + "benchmark-publication terms are legal review (URS COR-30 / GOV-03), and the "
                + "cleared set belongs in legal/benchmark-clearance.md. A pin landing here without "
                + "that record is the one thing FS-13 §6.4 forbids.");
    }

    [Fact]
    public void The_committed_manifest_says_in_its_own_words_why_it_is_empty()
    {
        // JSON carries no comments, and this is a file whose emptiness is a decision rather than an
        // oversight. The `notes` array is where the reasons travel with the values, the way
        // spec/harness-config.yaml's comments do — and an empty file with no explanation invites
        // exactly the edit it exists to prevent.
        CompetitorLock manifest = CompetitorLockReader.Load(TestCorpus.RepoRoot).Lock.ShouldNotBeNull();
        string notes = string.Join("\n", manifest.Notes);

        notes.ShouldContain("OPEN-6");
        notes.ShouldContain("legal/benchmark-clearance.md");
        notes.ShouldContain("docs/DEVELOPMENT.md §5");
        notes.ShouldContain("operator");
    }

    [Fact]
    public void The_committed_manifest_carries_a_worked_row_the_same_reader_validates()
    {
        // The example is documentation that cannot drift from the schema, because it is read by the
        // code that reads a pin. CompetitorVerbTests holds the other half — that it is never itself
        // a pin.
        CompetitorLock manifest = CompetitorLockReader.Load(TestCorpus.RepoRoot).Lock.ShouldNotBeNull();
        CompetitorPin example = manifest.Example.ShouldNotBeNull();

        example.Distribution.ShouldBe(CompetitorDistribution.Docker);
        example.Artefact.ShouldBe(example.ImageDigest);
        example.LicenceRef.ShouldStartWith("legal/benchmark-clearance.md");
        manifest.Find(example.Name).ShouldBeNull();
    }

    [Fact]
    public void The_committed_manifest_names_no_real_product()
    {
        // FS-13 OPEN-6 lists five candidates and says they are legal review's to decide. A name in
        // this file is a statement that the product may be benchmarked, so the file holds none —
        // including in its worked example, which is why the example is called what it is called.
        string text = File.ReadAllText(
            System.IO.Path.Combine(TestCorpus.RepoRoot, Path.Replace('/', System.IO.Path.DirectorySeparatorChar)));

        foreach (string candidate in new[] { "libreoffice", "aspose", "syncfusion", "gembox", "spreadsheetgear" })
        {
            text.Contains(candidate, StringComparison.OrdinalIgnoreCase).ShouldBeFalse(
                "'" + candidate + "' is an FS-13 OPEN-6 candidate, and naming one here reads as a "
                    + "decision that legal review has not made.");
        }
    }

    [Fact]
    public void A_row_may_be_read_and_carries_the_five_fields_fs13_names()
    {
        CompetitorLockReader.Result read = CompetitorLockReader.Read(
            Manifest(Row("docker", "\"imageDigest\": \"" + Digest + "\"")),
            Path);

        read.Findings.ShouldBeEmpty();
        CompetitorPin pin = read.Lock.ShouldNotBeNull().Competitors.ShouldHaveSingleItem();

        pin.Name.ShouldBe("a-competitor");
        pin.Version.ShouldBe("1.2.3");
        pin.Distribution.ShouldBe(CompetitorDistribution.Docker);
        pin.ImageDigest.ShouldBe(Digest);
        pin.ArtefactSha256.ShouldBeNull();
        pin.LicenceRef.ShouldBe("legal/benchmark-clearance.md#a-competitor");
        pin.Artefact.ShouldBe(Digest);
    }

    [Theory]
    [InlineData("nuget")]
    [InlineData("msi")]
    public void A_file_distribution_carries_an_artefact_hash_rather_than_an_image_digest(string distribution)
    {
        CompetitorLockReader.Result read = CompetitorLockReader.Read(
            Manifest(Row(distribution, "\"artefactSha256\": \"" + new string('b', 64) + "\"")),
            Path);

        read.Findings.ShouldBeEmpty();
        CompetitorPin pin = read.Lock.ShouldNotBeNull().Competitors.ShouldHaveSingleItem();

        pin.ArtefactSha256.ShouldBe(new string('b', 64));
        pin.ImageDigest.ShouldBeNull();
        pin.Artefact.ShouldBe(new string('b', 64));
    }

    [Fact]
    public void A_row_carrying_both_artefact_names_is_refused()
    {
        // FS-13 §6.3 writes "artefactSha256 or imageDigest". A row naming two artefacts identifies
        // none of them, which is the whole of what a pin is for.
        CompetitorLockReader.Result read = CompetitorLockReader.Read(
            Manifest(Row(
                "docker",
                "\"imageDigest\": \"" + Digest + "\", \"artefactSha256\": \"" + new string('b', 64) + "\"")),
            Path);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Contains("as well as", StringComparison.Ordinal));
    }

    [Fact]
    public void A_row_carrying_neither_artefact_name_is_refused()
    {
        CompetitorLockReader.Result read = CompetitorLockReader.Read(
            Manifest(Row("docker", "\"licenceRef\": \"legal/benchmark-clearance.md\"")),
            Path);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Contains("carries no 'imageDigest'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_docker_row_whose_digest_is_not_a_digest_is_refused()
    {
        // The prefix matters: `sha256:` plus 64 lower-case hex is what an OCI digest is, and a bare
        // hash would silently pull whatever the tag points at today.
        CompetitorLockReader.Result read = CompetitorLockReader.Read(
            Manifest(Row("docker", "\"imageDigest\": \"" + new string('0', 64) + "\"")),
            Path);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Contains("not sha256: plus 64", StringComparison.Ordinal));
    }

    [Fact]
    public void A_distribution_outside_the_three_fs13_admits_is_refused()
    {
        CompetitorLockReader.Result read = CompetitorLockReader.Read(
            Manifest(Row("zip", "\"artefactSha256\": \"" + new string('b', 64) + "\"")),
            Path);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Contains("not one of nuget, docker, msi", StringComparison.Ordinal));
    }

    [Fact]
    public void An_undeclared_key_is_refused_rather_than_ignored()
    {
        // A misspelled key is the failure a lock file has by construction: the value the author
        // meant is absent and the row still parses.
        CompetitorLockReader.Result read = CompetitorLockReader.Read(
            Manifest(Row("docker", "\"imageDigest\": \"" + Digest + "\", \"imagedigest\": \"x\"")),
            Path);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding =>
            finding.Contains("'competitors[].imagedigest' is not one of", StringComparison.Ordinal));
    }

    [Fact]
    public void One_competitor_cannot_be_pinned_twice()
    {
        // Two rows for one name: --name would pick one of them, and which one would depend on the
        // file's order.
        string row = Row("docker", "\"imageDigest\": \"" + Digest + "\"");
        CompetitorLockReader.Result read = CompetitorLockReader.Read(Manifest(row + ",\n" + row), Path);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Contains("is pinned twice", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("not json at all", "is not JSON")]
    [InlineData("[]", "the document root is not an object")]
    [InlineData("{\"notes\": [], \"competitors\": []}", "'schemaVersion' is missing")]
    [InlineData("{\"schemaVersion\": 2, \"notes\": [], \"competitors\": []}", "this build reads 1")]
    [InlineData("{\"schemaVersion\": 1, \"competitors\": []}", "'notes' is missing")]
    [InlineData("{\"schemaVersion\": 1, \"notes\": []}", "'competitors' is missing")]
    [InlineData("{\"schemaVersion\": 1, \"notes\": [], \"competitors\": [], \"extra\": 1}", "'extra' is not one of")]
    public void A_manifest_that_is_not_one_says_which_way(string json, string expected)
    {
        CompetitorLockReader.Result read = CompetitorLockReader.Read(json, Path);

        read.Lock.ShouldBeNull();
        read.Findings.ShouldContain(finding => finding.Contains(expected, StringComparison.Ordinal));
        read.Findings.ShouldAllBe(finding => finding.StartsWith(Path, StringComparison.Ordinal));
    }

    [Fact]
    public void An_empty_competitors_list_is_valid()
    {
        // The state the committed file is in, asserted through the reader rather than only over the
        // committed bytes: an empty list must be readable, or the refusal it produces would be a
        // parse error rather than FS-13 OPEN-6's answer.
        CompetitorLockReader.Result read = CompetitorLockReader.Read(
            "{\"schemaVersion\": 1, \"notes\": [\"why\"], \"competitors\": []}",
            Path);

        read.Findings.ShouldBeEmpty();
        read.Lock.ShouldNotBeNull().Competitors.ShouldBeEmpty();
        read.Lock.Example.ShouldBeNull();
    }

    private static string Manifest(string rows) =>
        "{\n  \"schemaVersion\": 1,\n  \"notes\": [\"synthetic\"],\n  \"competitors\": [\n"
            + rows + "\n  ]\n}\n";

    private static string Row(string distribution, string artefact) =>
        "    {\n"
            + "      \"name\": \"a-competitor\",\n"
            + "      \"version\": \"1.2.3\",\n"
            + "      \"distribution\": \"" + distribution + "\",\n"
            + "      " + artefact + ",\n"
            + "      \"licenceRef\": \"legal/benchmark-clearance.md#a-competitor\"\n"
            + "    }";
}
