using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Guards the change-control spine: FS-00 §14 names six family-shared contracts and puts a
/// written-RFC gate in front of each, FS-08 §2 rule 4 extends the IR freeze with a byte-canonical
/// parity requirement, and the <c>spec/features.yaml</c> header declares which engine the registry
/// belongs to. All three are prose, and prose was the one kind of contract in this repo with no
/// gate at all — a later work item can soften "requires a written RFC" to nothing with a one-line
/// edit that no build, analyzer or fixture would notice.
/// <para>
/// The section number is itself load-bearing. FS-00's numbers are cited across the repo (FS-15
/// (<c>CONTRIBUTING.md</c>, and the analyzer and engine suites cite FS-00 §3, §5, §7, §9, §10), so
/// §14 had to be appended rather than inserted, and an insertion later would silently repoint
/// every one of those citations at the wrong section. That is what
/// <see cref="Family_shared_contracts_is_section_14_and_the_cited_sections_are_unrenumbered"/>
/// exists to catch.
/// </para>
/// <para>
/// FS-00 §2 also fixes the container registry, and that row is prose with a cost attached: GHCR is
/// the registry of record, the Docker Hub name is a name-hold with nothing published under it, and
/// the <c>DOCKERHUB_TOKEN</c> secret is deliberately not created. Drift there is not a
/// documentation nit — an unqualified <c>rendlio/sheets</c> in FS-10 §1 or <c>CONTRIBUTING.md</c> is a
/// pull command that fails for whoever copies it, and a workflow that reads the secret is a
/// request to provision one the decision says to do without.
/// <see cref="Ghcr_is_the_container_registry_of_record_and_no_workflow_wires_a_hub_secret"/> holds
/// every place that has to agree.
/// </para>
/// <para>
/// These tests live in this project for the same reason as <see cref="AdrNumberingTests"/> and
/// <see cref="RepoBuildConfigurationTests"/>: it is where repo-wide invariants that no single
/// library owns are asserted.
/// </para>
/// </summary>
public class FamilyContractSpineTests
{
    private const string Fs00 = "docs/FS/FS-00-architecture.md";
    private const string Fs08 = "docs/FS/FS-08-layout-ir.md";
    private const string Fs10 = "docs/FS/FS-10-cli.md";
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";
    private const string ContributingGuide = "CONTRIBUTING.md";
    private const string DevelopmentDoc = "docs/DEVELOPMENT.md";
    private const string ThisFile = "tests/Rendlio.Cli.Tests/FamilyContractSpineTests.cs";
    private const string Workflows = ".github/workflows";
    private const string ReleaseWorkflow = $"{Workflows}/release.yml";
    private const string Registry = "spec/features.yaml";

    /// <summary>The container image's fully qualified name — GHCR is the registry of record.</summary>
    /// <remarks>
    /// The product segment is part of the name (A2.1 / ops DOCKER-REGISTRY-DECISION §6.1): one image
    /// per product, never a combined one, because under A2.16 each engine's release starts its own
    /// shared artifact would tie a sibling's release to this one.
    /// </remarks>
    private const string GhcrImage = "ghcr.io/rendlio/sheets";

    /// <summary>
    /// The Docker Hub names that are name-holds and not publication targets. Both spellings are
    /// held: <c>rendlio/rendlio</c> is what the pre-A2.1 docs named, and <c>rendlio/sheets</c> is
    /// what a reader who learned the new image name would reach for. Nothing is published under
    /// either, so either one in a pull position is a command that fails for whoever copies it.
    /// </summary>
    private static readonly string[] UnpublishedHubImages = ["rendlio/rendlio", "rendlio/sheets"];

    /// <summary>The trees <see cref="RuleCitingSources"/> sweeps — everything but <c>docs/</c>.</summary>
    private static readonly string[] CitationBearingTrees = ["src", "tests", "tools", "spec"];

    /// <summary>The file kinds in those trees that carry prose a rule can be cited from.</summary>
    private static readonly string[] CitationBearingPatterns = ["*.cs", "*.md"];

    /// <summary>A top-level numbered FS section — <c>## 14. Family-shared contracts</c>.</summary>
    private static readonly Regex NumberedSection = new(@"^##\s+(\d+)\.\s+(.+?)\s*$", RegexOptions.None);

    /// <summary>An <c>FS-NN</c> module citation, in prose or in a table cell.</summary>
    private static readonly Regex FsCitation = new(@"\bFS-(\d{2})\b", RegexOptions.None);

    /// <summary>A <c>§N</c> section citation. Only the top-level number is captured.</summary>
    private static readonly Regex SectionCitation = new(@"§(\d+)", RegexOptions.None);

    /// <summary>
    /// A citation of one of FS-00 §15's numbered rules, in the module-qualified form only.
    /// </summary>
    /// <remarks>
    /// The bare <c>§15 rule N</c> spelling is deliberately not matched. FS-02 §15 is "Locale
    /// modifiers" and owns four rules of its own, cited that way from roughly fifty places across
    /// <c>src</c>, <c>tests</c>, <c>tools</c> and <c>spec</c>, so an unqualified pattern would
    /// census that module instead of this one and read its rule 4 as a dangling citation of a
    /// section that stops at three.
    /// </remarks>
    private static readonly Regex Fs00RuleCitation =
        new(@"FS-00\s+\*{0,2}§15\*{0,2}(?:'s)?,?\s*rule\s+(\d+)", RegexOptions.None);

    /// <summary>Any citation of a <c>§15</c> rule, with or without the owning module.</summary>
    private static readonly Regex AnyFifteenRuleCitation =
        new(@"(?:FS-\d\d\s+\*{0,2})?§15\*{0,2}(?:'s)?,?\s*rule\s+\d+", RegexOptions.None);

    /// <summary>The first backticked cell of a table row — the <c>op</c> token column of §3.1.</summary>
    private static readonly Regex FirstBacktickedCell = new(@"^\|\s*`([^`]+)`\s*\|", RegexOptions.None);

    /// <summary>
    /// The FS-00 section numbers this repo cites normatively, with the titles they are cited
    /// under. Deliberately not the whole document: a retitle is a documentation edit, but a
    /// *renumber* breaks every citation of the number, and from the number alone the two are
    /// indistinguishable. Everything on this list is quoted by a test, an FS module or
    /// <c>CONTRIBUTING.md</c> today.
    /// </summary>
    private static readonly (int Number, string Title)[] CitedSections =
    [
        (3, "The pipeline"),
        (4, "Solution layout"),
        (5, "Platform & dependency policy"),
        (6, "Units, coordinates, colors"),
        (7, "The feature registry — `spec/features.yaml`"),
        (8, "Warning codes & exit codes"),
        (9, "Enforced invariants (Roslyn analyzers)"),
        (10, "Error philosophy"),
        (11, "Testing & definition of done"),
        (14, "Family-shared contracts"),
        (15, "Reconciling peer-module conflicts"),
    ];

    /// <summary>
    /// The three rules of FS-00 §15, each with the lead-in that names it and one clause the repo
    /// leans on when it cites that rule by number.
    /// </summary>
    /// <remarks>
    /// Positions, not just text: every citation of these rules names one by its place in the list,
    /// so reordering them is indistinguishable from rewording them at the call site.
    /// </remarks>
    private static readonly (int Number, string LeadIn, string Clause)[] PeerConflictRules =
    [
        (1, "The module that owns the construct states what is drawn.", "placement, not scope"),
        (2, "Fidelity breaks the tie.", "report entry at the moment of decision"),
        (3, "Close it in every module a reader arrives from.", "in the same change"),
    ];

    /// <summary>
    /// The frozen nine of FS-08 §3.1, which the rule-4 rider now refers to by that name. Kept as
    /// a literal rather than read off <c>IrOpNames</c> on purpose: this asserts what the
    /// *document* says, and the document is what the RFC gate protects. A tenth row arriving here
    /// without an RFC is the exact edit FS-08 §2 rule 4 forbids.
    /// </summary>
    private static readonly string[] FrozenNine =
        ["save", "restore", "clipRect", "fillRect", "line", "fillPath", "strokePath", "text", "image"];

    /// <summary>The FS modules owning the six contracts §14 declares, ordinal-ordered.</summary>
    private static readonly string[] FamilyContractModules = ["02", "06", "08", "09", "12", "15"];

    [Fact]
    public void Family_shared_contracts_is_section_14_and_the_cited_sections_are_unrenumbered()
    {
        Dictionary<int, string> sections = NumberedSections(ReadDoc(Fs00));

        // Self-check: an empty map would make every assertion below vacuous.
        Assert.NotEmpty(sections);

        int[] numbers = [.. sections.Keys.Order()];
        Assert.Equal(Enumerable.Range(1, numbers.Length), numbers);

        foreach ((int number, string title) in CitedSections)
        {
            Assert.True(
                sections.TryGetValue(number, out string? actual),
                $"{Fs00} has no §{number}, but the repo cites it as \"{title}\".");

            Assert.True(
                string.Equals(actual, title, StringComparison.Ordinal),
                $"{Fs00} §{number} is now \"{actual}\"; the repo cites §{number} as \"{title}\". "
                    + "FS-00's numbers are quoted by the FS modules, CONTRIBUTING.md and several test "
                    + "suites, so inserting or renumbering a section repoints those citations at "
                    + "the wrong text — append instead. If this was a deliberate retitle, update "
                    + "this map in the same commit as the citations.");
        }
    }

    /// <summary>
    /// FS-00 §15's three rules are prose that other modules cite by number, and until this test
    /// nothing in the tree read them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// §15 arrived with the FS-03/FS-04 clip-wrapper reconciliation and was load-bearing on the day
    /// it landed: FS-03 §8.10 closes its scope paragraph with "(FS-00 §15, rule 2)" to say why an
    /// unclipped CF icon owes no report entry, FS-04's Open 22 cites rule 3 for where a
    /// reconciliation has to be restated, and <c>docs/DEVELOPMENT.md</c> tells every contributor that a
    /// peer pair is settled by "FS-00 §15's three rules — scope first, then fidelity". All of them
    /// name a rule by its position, so dropping one, inserting one or swapping two repoints every
    /// citation at different text with nothing to say so — measured, not assumed: replacing all
    /// three rule bodies with placeholder prose and reverting the DEVELOPMENT sentence left all
    /// thirty assemblies green.
    /// </para>
    /// <para>
    /// <see cref="Family_shared_contracts_is_section_14_and_the_cited_sections_are_unrenumbered"/>
    /// pins §15's number and title; this pins what is inside it. They fail apart, which is why both
    /// exist — a retitle and a gutted body are different edits and neither implies the other.
    /// </para>
    /// </remarks>
    [Fact]
    public void Section_15s_three_rules_still_carry_the_subjects_the_repo_cites_them_by()
    {
        string[] section = Section(ReadDoc(Fs00), 15);

        Assert.True(
            Prose(section).Contains("three rules", StringComparison.Ordinal),
            $"{Fs00} §15's opening sentence no longer promises \"three rules\", which "
                + $"{DevelopmentDoc} repeats verbatim.");

        foreach ((int number, string leadIn, string clause) in PeerConflictRules)
        {
            string rule = PeerConflictRule(section, number);

            Assert.True(
                rule.Contains(leadIn, StringComparison.Ordinal),
                $"{Fs00} §15 rule {number} no longer leads with \"{leadIn}\". The repo cites these "
                    + "rules by position, so reordering or replacing one silently repoints every "
                    + "citation of that number. If the rule genuinely changed, restate its "
                    + "citations in the same commit — which is rule 3.");

            Assert.True(
                rule.Contains(clause, StringComparison.Ordinal),
                $"{Fs00} §15 rule {number} no longer says \"{clause}\", which is the part its "
                    + "citations lean on.");
        }

        // A fourth rule would renumber nothing but would falsify the count that DEVELOPMENT and
        // §15's own opening sentence both state. `4. ` at the start of a line is what one looks like.
        Assert.DoesNotContain(
            section,
            line => line.StartsWith($"{PeerConflictRules.Length + 1}. ", StringComparison.Ordinal));

        // The order is asserted too, because DEVELOPMENT states it as well as the count and it is
        // the file a contributor reads before any FS module.
        Assert.True(
            ReadDoc(DevelopmentDoc).Contains("scope first, then fidelity", StringComparison.Ordinal),
            $"{DevelopmentDoc} summarises {Fs00} §15 as \"scope first, then fidelity\", which is rule 1 "
                + "then rule 2. It no longer says so, or the rules moved under it.");
    }

    /// <summary>
    /// Every numbered citation of FS-00 §15's rules names a rule that exists, and names it in the
    /// module-qualified form.
    /// </summary>
    /// <remarks>
    /// The qualifier is not decoration. FS-02 §15 owns four rules of its own and is cited as "§15
    /// rule 1".."§15 rule 4" from roughly fifty places in this repo, so the bare phrase already has
    /// an owner and it is not this section. Dropping "FS-00" from FS-03 §8.10's citation would not
    /// dangle visibly — it would quietly read as a sentence about number formats.
    /// <para>
    /// <c>docs/internal</c> is out of scope on purpose: those are frozen per-change records, and a
    /// note that was accurate when written is not drift.
    /// </para>
    /// <para>
    /// The scope is the eighteen documents <see cref="RuleCitingDocuments"/> names and nothing
    /// else, so "every" is only true of the tree with
    /// <see cref="Every_FS_00_rule_citation_outside_the_reader_facing_documents_names_a_rule_that_exists"/>
    /// beside it. Code, tools and fixture READMEs cite these rules too.
    /// </para>
    /// </remarks>
    [Fact]
    public void Every_numbered_citation_of_FS_00s_peer_conflict_rules_names_a_rule_that_exists()
    {
        var cited = new List<string>();

        foreach (string relative in RuleCitingDocuments())
        {
            string document = ReadDoc(relative);

            foreach (Match citation in Fs00RuleCitation.Matches(document))
            {
                int number = int.Parse(citation.Groups[1].Value, CultureInfo.InvariantCulture);
                cited.Add($"{relative}: {citation.Value}");

                Assert.True(
                    number >= 1 && number <= PeerConflictRules.Length,
                    $"{relative} cites \"{citation.Value}\", and {Fs00} §15 states "
                        + $"{PeerConflictRules.Length} rules. Either the rule was removed and its "
                        + "citations were not, or the citation was written against a draft.");
            }

            // A module with no §15 of its own leaves an unqualified citation nothing local to
            // resolve against, and FS-02's four rules are what a reader will have seen instead.
            if (!relative.StartsWith("docs/FS/", StringComparison.Ordinal)
                || NumberedSections(document).ContainsKey(15))
            {
                continue;
            }

            foreach (Match citation in AnyFifteenRuleCitation.Matches(document))
            {
                Assert.True(
                    citation.Value.StartsWith("FS-", StringComparison.Ordinal),
                    $"{relative} has no §15 of its own, so \"{citation.Value}\" must name the "
                        + "module it means. FS-02 §15 owns four rules cited in exactly this shape.");
            }
        }

        // Self-check: a regex that matched nothing would make the loop above vacuous, which is the
        // state this test was written to leave behind rather than reproduce.
        Assert.NotEmpty(cited);
    }

    /// <summary>
    /// The same rule over the rest of the tree: a citation of FS-00 §15's rules in source, a tool
    /// or a fixture README names a rule that exists too.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Every_numbered_citation_of_FS_00s_peer_conflict_rules_names_a_rule_that_exists"/>
    /// reads the eighteen reader-facing documents and that is the whole of its scope, so it cannot
    /// see the two citations that already sit outside it —
    /// <c>tests/Rendlio.Ooxml.Tests/Fs04ProbeEvidenceTests.cs</c> cites rule 3 for why a
    /// reconciliation has to be restated in both modules, and this file cites rule 2 in its own
    /// prose. Both are in range today and both would dangle in silence if §15 ever dropped to two
    /// rules, which is the single thing that guard exists to refuse.
    /// </para>
    /// <para>
    /// Only the module-qualified spelling is censused, and unlike the document sweep there is no
    /// second assertion demanding the qualifier. FS-02 §15 owns the bare phrase and this tree cites
    /// it that way from roughly sixty places — most of <c>src/Rendlio.NumberFormats</c>, its tests
    /// and <c>tools/gen-cultures</c> — every one of them correct. A comment that means FS-00 has to
    /// say so itself, and no assertion here can tell the two apart.
    /// </para>
    /// </remarks>
    [Fact]
    public void Every_FS_00_rule_citation_outside_the_reader_facing_documents_names_a_rule_that_exists()
    {
        string[] sources = RuleCitingSources();
        var cited = new List<string>();

        foreach (string relative in sources)
        {
            foreach (Match citation in Fs00RuleCitation.Matches(ReadDoc(relative)))
            {
                int number = int.Parse(citation.Groups[1].Value, CultureInfo.InvariantCulture);
                cited.Add($"{relative}: {citation.Value}");

                Assert.True(
                    number >= 1 && number <= PeerConflictRules.Length,
                    $"{relative} cites \"{citation.Value}\", and {Fs00} §15 states "
                        + $"{PeerConflictRules.Length} rules. A citation in code dangles as quietly "
                        + "as one in a document and no document sweep reads this file.");
            }
        }

        // Two self-checks, because they fail for different reasons. The first is belt-and-braces
        // only — a tree renamed out from under the sweep throws out of `EnumerateFiles` before this
        // runs, so it catches the narrower case of a tree that exists and holds neither kind of
        // file. The second is the one that earns its place: a sweep that only ever finds this
        // file's own prose is one edit away from vacuous, and the citation it exists for — a
        // dangling rule number in code, which no document sweep reads — is in another assembly.
        Assert.NotEmpty(sources);
        Assert.Contains(
            cited,
            static found => !found.StartsWith(ThisFile, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_family_shared_contract_row_names_an_owner_and_a_resolvable_fs_anchor()
    {
        string[][] rows = TableRows(Section(ReadDoc(Fs00), 14));

        Assert.Equal(FamilyContractModules.Length, rows.Length);

        var modules = new List<string>();
        foreach (string[] row in rows)
        {
            Assert.Equal(3, row.Length);

            string contract = row[0];
            string anchor = row[1];
            string owner = row[2];

            Assert.False(
                string.IsNullOrWhiteSpace(contract),
                $"{Fs00} §14 carries a row with no contract name.");

            Assert.False(
                string.IsNullOrWhiteSpace(owner),
                $"{Fs00} §14 row \"{contract}\" has an empty Owner cell, but the section says "
                    + "\"Each has a named owner\". A placeholder is a name; blank is not.");

            string[] cited =
            [
                .. FsCitation.Matches(anchor)
                    .Select(match => match.Groups[1].Value)
                    .Distinct(StringComparer.Ordinal),
            ];

            Assert.True(
                cited.Length == 1,
                $"{Fs00} §14 row \"{contract}\" must anchor on exactly one FS module; its anchor "
                    + $"cell is \"{anchor}\".");

            modules.Add(cited[0]);

            string module = FsModule(cited[0]);
            Dictionary<int, string> owned = NumberedSections(File.ReadAllText(module));

            foreach (Match section in SectionCitation.Matches(anchor))
            {
                int number = int.Parse(section.Groups[1].Value, CultureInfo.InvariantCulture);
                Assert.True(
                    owned.ContainsKey(number),
                    $"{Fs00} §14 row \"{contract}\" points at {Path.GetFileName(module)} §{number}, "
                        + "which does not exist. A dangling anchor makes the RFC gate "
                        + "unenforceable, because nobody can tell what was frozen.");
            }
        }

        string[] ordered = [.. modules.Order(StringComparer.Ordinal)];
        Assert.Equal(FamilyContractModules, ordered);
    }

    [Fact]
    public void The_section_14_prose_and_table_name_the_same_six_contracts()
    {
        string[] section = Section(ReadDoc(Fs00), 14);

        string[] fromProse =
        [
            .. FsCitation.Matches(Prose(section))
                .Select(match => match.Groups[1].Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        string[] fromTable =
        [
            .. TableRows(section)
                .SelectMany(row => FsCitation.Matches(row[1]).Select(match => match.Groups[1].Value))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        // The prose is the normative sentence and the table is its index; each is a complete list
        // on its own, which is exactly how the two drift apart unnoticed.
        Assert.Equal(FamilyContractModules, fromProse);
        Assert.Equal(FamilyContractModules, fromTable);
    }

    [Fact]
    public void Changing_a_family_shared_contract_requires_a_cross_product_rfc()
    {
        string prose = Prose(Section(ReadDoc(Fs00), 14));

        Assert.Contains("Each has a named owner.", prose, StringComparison.Ordinal);
        Assert.Contains(
            "Changing one requires a written RFC with cross-product impact review; "
                + "for the Layout IR the owner's default answer is **no**.",
            prose,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Fs08_freeze_rule_4_carries_the_parity_and_internal_only_rider()
    {
        string rule = NumberedListItem(Section(ReadDoc(Fs08), 2), 4);

        // FS-00 §14 cites this as "FS-08 (freeze: §2 rule 4)", so the rider has to stay on rule 4
        // and rule 4 has to stay the freeze — a reordered list breaks the anchor silently.
        Assert.StartsWith("4. **Versioned.**", rule, StringComparison.Ordinal);

        Assert.Contains(
            "Any operation beyond the frozen nine requires an RFC demonstrating byte-canonical "
                + "parity impact across **all** implementations, present and planned — a second "
                + "implementation of this IR must always be able to emit identical bytes.",
            rule,
            StringComparison.Ordinal);

        Assert.Contains(
            "This IR is a permanently internal contract: it is never published as an external "
                + "spec, and `--emit-ir` output carries no compatibility promise beyond the engine "
                + "version that produced it.",
            rule,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_frozen_nine_is_exactly_the_nine_ops_of_fs08_section_3_1()
    {
        string[] ops =
        [
            .. Section(ReadDoc(Fs08), 3, "3.1")
                .Select(line => FirstBacktickedCell.Match(line))
                .Where(match => match.Success)
                .Select(match => match.Groups[1].Value)
                .Where(token => !string.Equals(token, "op", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        string[] expected = [.. FrozenNine.Order(StringComparer.Ordinal)];
        Assert.Equal(expected, ops);
    }

    [Fact]
    public void The_feature_registry_header_declares_its_family_scope()
    {
        string[] lines = File.ReadAllLines(
            Path.Combine(RepoRoot(), "spec", "features.yaml"));

        string[] header = [.. lines.TakeWhile(line => line.Length == 0 || line.StartsWith('#'))];

        // Self-check: YAML has no "header" concept. The note is only a note if it precedes the
        // first key, and only inert to gen-features if every line of it is a comment.
        Assert.NotEmpty(header);

        int at = Array.FindIndex(
            header,
            line => string.Equals(
                line,
                "# Family scope: this registry belongs to the grid engine. A future Rendlio engine gets its own",
                StringComparison.Ordinal));

        Assert.True(
            at >= 0,
            $"{Registry}'s leading comment block no longer declares the registry's family scope. "
                + "Without it the F-* namespace reads as engine-local, and a sibling engine's "
                + "registry would be free to reuse an id this one already claims.");

        Assert.Equal(
            "# sibling registry file sharing the AREA vocabulary; F-* ids are unique family-wide.",
            header.ElementAtOrDefault(at + 1));
    }

    [Fact]
    public void Ghcr_is_the_container_registry_of_record_and_no_workflow_wires_a_hub_secret()
    {
        string[] dockerRow =
        [
            .. TableRows(Section(ReadDoc(Fs00), 2))
                .Where(row => string.Equals(row[0], "Docker image", StringComparison.Ordinal))
                .Select(row => row[1]),
        ];

        // Self-check: a retitled "Thing" cell would make every row assertion below vacuous.
        Assert.Single(dockerRow);

        // Adjacency is the assertion. "(registry of record)" sitting next to the *other* name is
        // the precise inversion this guards, and from either name alone the two read the same.
        Assert.Contains(
            $"`{GhcrImage}` (registry of record)",
            dockerRow[0],
            StringComparison.Ordinal);

        // The other half of the decision: Docker Hub is a name-hold, not a publication target.
        // Losing this clause is how a reserved name comes to read as a shipped one. The hold is on
        // the *account* — it holds the namespace and implies no `rendlio/sheets` publication
        // (ops DOCKER-REGISTRY-DECISION §6.3), which is why the row names the account and not an
        // image: an image-shaped hold would read as a reserved tag somebody could push to.
        Assert.Contains("account `rendlio` is reserved", dockerRow[0], StringComparison.Ordinal);
        Assert.Contains("deferred", dockerRow[0], StringComparison.Ordinal);

        // FS-10 §1 and CONTRIBUTING.md are where a user and a contributor respectively copy the pull
        // target from, so an unqualified name in either is the defect that reaches people:
        // `docker pull rendlio/sheets` resolves to Docker Hub, where nothing is published.
        var pullTargets = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [$"{Fs10} §1"] = string.Join('\n', Section(ReadDoc(Fs10), 1)),
            [ContributingGuide] = ReadDoc(ContributingGuide),
        };

        foreach ((string where, string text) in pullTargets)
        {
            Assert.True(
                text.Contains($"Docker `{GhcrImage}`", StringComparison.Ordinal),
                $"{where} no longer names the pull target `{GhcrImage}`. FS-00 §2 makes GHCR the "
                    + "registry of record; this is one of the two places the name is copied from.");

            foreach (string hub in UnpublishedHubImages)
            {
                // Qualified by the word "Docker" on purpose: `rendlio/rendlio` is also the GitHub
                // repository, which is NOT renamed (A2.1) and which CONTRIBUTING.md has to be free to
                // name. Only the pull position is forbidden.
                Assert.False(
                    text.Contains($"Docker `{hub}`", StringComparison.Ordinal),
                    $"{where} names the bare Docker Hub image `{hub}` as a pull target. Nothing "
                        + "is published there — the account holds the namespace only (FS-00 §2) — "
                        + "so the pull fails for whoever copies it.");
            }
        }

        // FS-13 §2.5's `ofl-only` row names the image that profile's container run happens in.
        // It is one token inside a font-profile table, which is exactly how it drifts unnoticed —
        // and a font profile citing a dead pull target sends its reader to Docker Hub for a
        // container that was never published there.
        string[] oflOnly =
        [
            .. TableRows(Section(ReadDoc(Fs13), 2, "2.5"))
                .Where(row => string.Equals(row[0], "`ofl-only`", StringComparison.Ordinal))
                .Select(row => string.Join(" | ", row)),
        ];

        // Self-check: a renamed profile would make the assertion below vacuous.
        Assert.Single(oflOnly);

        Assert.Contains($"`{GhcrImage}` image", oflOnly[0], StringComparison.Ordinal);

        string[] workflows =
        [
            .. Directory.EnumerateFiles(
                Path.Combine(RepoRoot(), Workflows.Replace('/', Path.DirectorySeparatorChar))),
        ];

        // Self-check: a renamed workflow directory would make the loop below iterate nothing.
        Assert.NotEmpty(workflows);

        foreach (string workflow in workflows)
        {
            string name = Path.GetFileName(workflow);

            // Whole-line comments are dropped, and only they: the release workflow's credential
            // map has to be free to *name* the secret in order to record that it is deliberately
            // absent, while an `env:`/`secrets.` wiring of that same name is the thing forbidden.
            // Dropping only `^\s*#` lines keeps trailing comments in scope, which errs wide.
            string executable = string.Join(
                '\n',
                Lines(File.ReadAllText(workflow))
                    .Where(line => !line.TrimStart().StartsWith('#')));

            Assert.False(
                executable.Contains("DOCKERHUB_TOKEN", StringComparison.Ordinal),
                $"{Workflows}/{name} wires DOCKERHUB_TOKEN. That secret is deliberately not "
                    + "created (FS-00 §2): Docker Hub publication is deferred until an explicit "
                    + "signal, and a workflow that reads the secret is a request to provision it.");

            Assert.False(
                executable.Contains("docker.io/rendlio", StringComparison.Ordinal),
                $"{Workflows}/{name} names an explicit docker.io/rendlio target. GHCR is the "
                    + "registry of record; a Docker Hub step waits for the re-open signal and then "
                    + "sits behind RELEASE_PACK_ENABLED-style gating, like Pack and Push.");
        }

        // And the deliberate absence stays documented. Without this the credential map's entry
        // could be deleted, leaving a future operator to read "no Docker Hub secret" as an
        // oversight to fix rather than a decision to honour.
        Assert.Contains("`DOCKERHUB_TOKEN`", ReadDoc(ReleaseWorkflow), StringComparison.Ordinal);
    }

    [Fact]
    public void The_cli_spec_family_block_carries_the_product_segment_without_moving_the_binary()
    {
        // FS-10 §8's spec is the seventh family-shared surface: the site generates every CLI page
        // and example from `family.commandPrefix`, and the site lives in another repository, so
        // this JSON is a cross-repo contract whose normative copy here is a fenced block in a
        // document. The build now emits the file (`CliSpec`, `tools/cli-spec`) and
        // `CliSpecSnapshotTests` holds the emitted block against this one; what this test keeps is
        // the document's side — the block the generator is measured against has to keep saying it.
        string[] section = Section(ReadDoc(Fs10), 8);
        string[] fenced = [.. FencedBlocks(section, "json")];

        // Self-check: a §8 that stopped carrying the shape would make every assertion below throw
        // rather than silently pass, but it should say why.
        Assert.True(
            fenced.Length == 1,
            $"{Fs10} §8 carries {fenced.Length} fenced json blocks; the cli-spec shape is one of "
                + "them and the assertions below have no other source for it.");

        using var spec = JsonDocument.Parse(fenced[0]);
        JsonElement root = spec.RootElement;

        Assert.True(
            root.TryGetProperty("family", out JsonElement family),
            $"{Fs10} §8's cli-spec shape has no `family` block. That block is where the "
                + "product-segment grammar is recorded (ops FS-17 §8.2); without it the site has "
                + "nothing to render its command pages under.");

        Assert.Equal("sheets", family.GetProperty("product").GetString());
        Assert.Equal("rendlio sheets", family.GetProperty("commandPrefix").GetString());

        // The binary is the half A2 explicitly did NOT rename, and the two are one keystroke
        // apart: a reader who learned `rendlio sheets` reaches for it here too, and moving it
        // renames the executable, the container ENTRYPOINT and the archive at once.
        string? binary = root.GetProperty("binary").GetString();
        Assert.Equal("rendlio", binary);

        Assert.Equal(
            $"{binary} {family.GetProperty("product").GetString()}",
            family.GetProperty("commandPrefix").GetString());

        // Option A (ops DOCKER-REGISTRY-DECISION §6.4): the ENTRYPOINT is that bare binary, so the
        // product segment is typed inside the container too — one grammar everywhere. An image
        // whose documented invocation drops the segment is the shape this decision rejected.
        Assert.Contains(
            $"docker run {GhcrImage} sheets ",
            string.Join('\n', section),
            StringComparison.Ordinal);
    }

    /// <summary>The bodies of every <c>```lang</c> fenced block in a section.</summary>
    private static IEnumerable<string> FencedBlocks(string[] section, string language)
    {
        for (int index = 0; index < section.Length; index++)
        {
            if (!string.Equals(section[index], $"```{language}", StringComparison.Ordinal))
            {
                continue;
            }

            int close = Array.FindIndex(
                section,
                index + 1,
                line => line.StartsWith("```", StringComparison.Ordinal));

            Assert.True(close > index, $"An unterminated ```{language} block.");

            yield return string.Join('\n', section[(index + 1)..close]);
            index = close;
        }
    }

    /// <summary>Reads a repo-relative document.</summary>
    private static string ReadDoc(string relative) =>
        File.ReadAllText(
            Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// The reader-facing documents that may cite FS-00 §15's rules: every FS module, the development
    /// guide and <c>CONTRIBUTING.md</c>. Enumerated rather than listed so a new FS module is covered the
    /// day it lands.
    /// </summary>
    private static string[] RuleCitingDocuments() =>
        [
            .. Directory
                .EnumerateFiles(Path.Combine(RepoRoot(), "docs", "FS"), "FS-*.md")
                .Select(static path => $"docs/FS/{Path.GetFileName(path)}")
                .Order(StringComparer.Ordinal),
            DevelopmentDoc,
            ContributingGuide,
        ];

    /// <summary>
    /// Everything else that can carry an FS-00 §15 rule citation: authored <c>*.cs</c> and
    /// <c>*.md</c> under the four trees that are neither <c>docs/</c> nor build output.
    /// </summary>
    /// <remarks>
    /// <c>bin/</c> and <c>obj/</c> are dropped the way
    /// <c>RegexMatchTimeoutPolicyTests.AuthoredSources</c> drops them — generated sources are not
    /// this repo's to keep coherent. <c>docs/</c> is excluded whole: its FS modules are
    /// <see cref="RuleCitingDocuments"/>'s, and <c>docs/internal</c> is frozen per-change records.
    /// </remarks>
    private static string[] RuleCitingSources()
    {
        string root = RepoRoot();

        return
        [
            .. CitationBearingTrees
                .SelectMany(tree => CitationBearingPatterns.SelectMany(pattern =>
                    Directory.EnumerateFiles(
                        Path.Combine(root, tree),
                        pattern,
                        SearchOption.AllDirectories)))
                .Where(static path => !IsBuildOutput(path))
                .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>Whether a path runs through a <c>bin</c> or <c>obj</c> directory.</summary>
    private static bool IsBuildOutput(string path) =>
        path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar])
            .Any(static segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase));

    /// <summary>Absolute path of <c>docs/FS/FS-NN-*.md</c>, which must be exactly one file.</summary>
    private static string FsModule(string number)
    {
        string[] matches =
        [
            .. Directory.EnumerateFiles(
                Path.Combine(RepoRoot(), "docs", "FS"),
                $"FS-{number}-*.md"),
        ];

        Assert.True(matches.Length == 1, $"docs/FS/FS-{number}-*.md matched {matches.Length} files.");
        return matches[0];
    }

    /// <summary>Number to title of every <c>## N.</c> heading in a document.</summary>
    private static Dictionary<int, string> NumberedSections(string document)
    {
        var sections = new Dictionary<int, string>();
        foreach (string line in Lines(document))
        {
            Match heading = NumberedSection.Match(line);
            if (heading.Success)
            {
                int number = int.Parse(heading.Groups[1].Value, CultureInfo.InvariantCulture);

                Assert.False(
                    sections.ContainsKey(number),
                    $"Two sections claim §{number}, so every citation of it is ambiguous.");

                sections[number] = heading.Groups[2].Value;
            }
        }

        return sections;
    }

    /// <summary>
    /// The body lines of <c>## number.</c>, optionally narrowed to the <c>### sub</c> subsection
    /// inside it. Excludes the heading itself and stops at the next heading of that level.
    /// </summary>
    private static string[] Section(string document, int number, string? sub = null)
    {
        string[] lines = Lines(document);

        string opening = sub is null ? $"## {number}." : $"### {sub}";
        string closing = sub is null ? "## " : "### ";

        int start = Array.FindIndex(lines, line => line.StartsWith(opening, StringComparison.Ordinal));
        Assert.True(start >= 0, $"No '{opening}' heading found.");

        int end = Array.FindIndex(
            lines,
            start + 1,
            line => line.StartsWith(closing, StringComparison.Ordinal)
                || (sub is not null && line.StartsWith("## ", StringComparison.Ordinal)));

        return lines[(start + 1)..(end < 0 ? lines.Length : end)];
    }

    /// <summary>The section's first paragraph — its normative sentence.</summary>
    private static string Prose(string[] section)
    {
        string[] paragraphs =
        [
            .. section.Where(line => line.Length > 0 && !line.StartsWith('|')),
        ];

        Assert.NotEmpty(paragraphs);
        return paragraphs[0];
    }

    /// <summary>
    /// Cells of every data row of the first table in <paramref name="section"/>, with the header
    /// row and the <c>|---|</c> delimiter dropped.
    /// </summary>
    private static string[][] TableRows(string[] section) =>
        [
            .. section
                .Where(line => line.StartsWith('|'))
                .Select(Cells)
                .Where(static cells => !cells[0].StartsWith("---", StringComparison.Ordinal))
                .Skip(1),
        ];

    private static string[] Cells(string row) =>
        [.. row.Trim().Trim('|').Split('|').Select(cell => cell.Trim())];

    /// <summary>One rule of FS-00 §15, sliced to itself.</summary>
    /// <remarks>
    /// <see cref="NumberedListItem"/> stops at the next blank line, and §15's rules are consecutive
    /// lines with no blank between them, so it returns every rule from <paramref name="number"/>
    /// onward. That is enough to pin the <i>order</i> — the suffix starting at 3 is one rule, so
    /// position 3 must be rule 3, which forces 2 and then 1 — but not enough to pin that a clause
    /// is still inside the rule it belongs to, which is what these assertions claim.
    /// </remarks>
    private static string PeerConflictRule(string[] section, int number)
    {
        string item = NumberedListItem(section, number);
        int next = item.IndexOf($"\n{number + 1}. ", StringComparison.Ordinal);

        return next < 0 ? item : item[..next];
    }

    /// <summary>The <c>N. …</c> item of a numbered list, including its continuation lines.</summary>
    private static string NumberedListItem(string[] section, int number)
    {
        string prefix = $"{number}. ";

        int start = Array.FindIndex(section, line => line.StartsWith(prefix, StringComparison.Ordinal));
        Assert.True(start >= 0, $"No '{prefix}' list item in the section.");

        int end = Array.FindIndex(section, start + 1, string.IsNullOrWhiteSpace);
        return string.Join('\n', section[start..(end < 0 ? section.Length : end)]);
    }

    private static string[] Lines(string document) =>
        document.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
