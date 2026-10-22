using System.Reflection;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// The suite's own acceptance criterion, machine-checked: every FS-16 §13 row is written down and
/// every one of them is run.
/// </summary>
/// <remarks>
/// <para><b>Why this exists at all.</b> "Every §13 row automated" is the acceptance criterion of the
/// work that built this suite, and it is the kind of claim that decays quietly — a row is renamed, a
/// class is deleted because it was slow, a fifteenth id is added to the FS and nobody notices there
/// are fourteen classes. Every assertion below is a way that decay becomes a red build instead of a
/// paragraph in a document that used to be true.</para>
/// <para><b>Nothing here needs an emulator</b>, deliberately: these are the assertions that must
/// still hold on the day storage is missing, and they are what keeps a suite with holes in it from
/// reading as a green one. Same argument, same shape, as <c>AzuriteGuardTests</c>.</para>
/// <para><b>And it carries the suite trait so the gate's own filter runs it.</b> The promote gate
/// selects on <c>Suite=integration</c> and nothing else, so a ledger outside that filter is a
/// ledger the gate never reads — it would hold only on the runs that were already running
/// everything. The class claims no ROW, which is what keeps it out of
/// <see cref="Every_row_is_claimed_by_at_least_one_test_class"/> and its neighbours: it is the
/// ledger, not an entry in it.</para>
/// </remarks>
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
public sealed class FixtureLedgerTests
{
    /// <summary>The §13 table's own length.</summary>
    private const int RowCount = 15;

    [Fact]
    public void The_ledger_is_the_fifteen_rows_FS_16_lists()
    {
        PlaygroundFixtures.All.Count.ShouldBe(RowCount);
        PlaygroundFixtures.All.Distinct(StringComparer.Ordinal).Count().ShouldBe(RowCount);
        PlaygroundFixtures.All.ShouldAllBe(id => id.StartsWith("play-", StringComparison.Ordinal));

        // The ids are FS-16's own and are how an ops runbook and a test result name one thing.
        // Lower-case and dashed, so a directory name, a trait value and a --filter expression are all
        // the same string on every platform.
        PlaygroundFixtures.All.ShouldAllBe(id =>
            id.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-'));
    }

    [Fact]
    public void Every_row_has_a_fixture_directory_carrying_its_own_text()
    {
        Directory.Exists(PlaygroundFixtures.Root).ShouldBeTrue(PlaygroundFixtures.Root);

        foreach (string id in PlaygroundFixtures.All)
        {
            string directory = PlaygroundFixtures.DirectoryOf(id);
            Directory.Exists(directory).ShouldBeTrue($"{id} has no fixture directory at {directory}");

            string readme = PlaygroundFixtures.ReadmeOf(id);

            // The heading names the row, so a directory that was copied from its neighbour and not
            // edited is a failure rather than a duplicate nobody reads.
            readme.ShouldStartWith(PlaygroundFixtures.ReadmeHeading + "`" + id + "`");

            // The row's own two columns, quoted. A README that did not carry them would be a
            // description of what somebody remembered the row saying.
            readme.ShouldContain("## What FS-16 §13 says", Case.Sensitive);
            readme.ShouldContain("## How this suite drives it", Case.Sensitive);
        }
    }

    [Fact]
    public void The_fixture_tree_holds_nothing_that_is_not_a_row()
    {
        // The other direction. A directory left behind by a renamed row would otherwise sit there
        // looking like coverage.
        string[] onDisk =
        [
            .. Directory.EnumerateDirectories(PlaygroundFixtures.Root)
                .Select(Path.GetFileName)
                .Where(name => name is not null)
                .Select(name => name!)
                .Order(StringComparer.Ordinal),
        ];

        onDisk.ShouldBe([.. PlaygroundFixtures.All.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void Every_row_is_claimed_by_at_least_one_test_class()
    {
        Dictionary<string, string[]> claims = Claims();

        string[] unclaimed =
        [
            .. PlaygroundFixtures.All.Where(id => !claims.ContainsKey(id)).Order(StringComparer.Ordinal),
        ];

        unclaimed.ShouldBeEmpty(
            "these FS-16 §13 rows have a README and no test: a row nothing runs is a row nobody "
            + "automated, whatever the ledger says");
    }

    [Fact]
    public void Every_claiming_class_still_holds_a_test()
    {
        // ROUND 1 [Low]: the row above proves a CLASS carries the trait, which a class emptied of its
        // [ServiceFact]s satisfies just as well — and "a class is deleted because it was slow" is
        // this ledger's own stated decay, of which "a class is hollowed out because it was slow" is
        // the quieter half. xUnit reports nothing for a test class with no tests.
        string[] hollow =
        [
            .. ClaimingTypes()
                .Where(type => !type
                    .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Any(method => method.GetCustomAttributes(typeof(FactAttribute), inherit: true).Length != 0))
                .Select(type => type.Name)
                .Order(StringComparer.Ordinal),
        ];

        hollow.ShouldBeEmpty(
            "these classes claim an FS-16 §13 row and hold no test at all, so the row they name runs "
            + "nowhere while the ledger goes on saying it is covered");
    }

    [Fact]
    public void Nothing_claims_a_row_that_is_not_in_the_ledger()
    {
        Dictionary<string, string[]> claims = Claims();

        string[] unknown =
        [
            .. claims.Keys
                .Where(id => !PlaygroundFixtures.All.Contains(id, StringComparer.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        unknown.ShouldBeEmpty("a trait naming a row FS-16 §13 does not list is a typo, not coverage");
    }

    [Fact]
    public void Every_claiming_class_is_inside_the_promote_gate_filter()
    {
        // The acceptance criterion's second half: "suite is the promote gate for play-staging →
        // play-prod". The gate selects on ONE trait, so a class that carried a row trait and not the
        // suite trait would be a row the gate silently does not run.
        string[] missing =
        [
            .. ClaimingTypes()
                .Where(type => !Traits(type).Any(trait =>
                    trait.Name == PlaygroundFixtures.SuiteTraitName
                    && trait.Value == PlaygroundFixtures.SuiteTraitValue))
                .Select(type => type.Name)
                .Order(StringComparer.Ordinal),
        ];

        missing.ShouldBeEmpty(
            $"every row class carries [Trait(\"{PlaygroundFixtures.SuiteTraitName}\", "
            + $"\"{PlaygroundFixtures.SuiteTraitValue}\")], which is what "
            + "`dotnet test --filter \"Suite=integration\"` selects on");
    }

    [Fact]
    public void Every_claiming_class_joins_the_one_collection_that_owns_the_emulator()
    {
        // Two classes running in parallel would each start a stack, and the second would find the
        // first's job on its queue and its blobs in the containers. The collection is what serialises
        // them, and a class that forgot it would be an intermittent failure in a sibling row.
        string[] loose =
        [
            .. ClaimingTypes()
                .Where(type => CollectionOf(type) != ServiceIntegrationSuite.Name)
                .Select(type => type.Name)
                .Order(StringComparer.Ordinal),
        ];

        loose.ShouldBeEmpty(
            $"every row class carries [Collection({nameof(ServiceIntegrationSuite)}.Name)]");
    }

    [Fact]
    public void The_two_rows_a_stub_hook_stands_in_for_say_so_in_their_own_README()
    {
        // The swap-day debt, where a reader of the row will meet it. A hook that quietly became
        // permanent is the failure mode this exists against.
        foreach (string id in PlaygroundFixtures.StubHookRows)
        {
            PlaygroundFixtures.All.ShouldContain(id);

            string readme = PlaygroundFixtures.ReadmeOf(id);
            readme.ShouldContain("## Swap day", Case.Sensitive, id);
            readme.ShouldContain("spec/fixtures/SEC/", Case.Sensitive, id);
        }

        // And the rows that do NOT use a hook must not claim a swap-day debt they do not have.
        foreach (string id in PlaygroundFixtures.All.Except(PlaygroundFixtures.StubHookRows, StringComparer.Ordinal))
        {
            PlaygroundFixtures.ReadmeOf(id).ShouldNotContain("## Swap day", Case.Sensitive, id);
        }
    }

    [Fact]
    public void The_suite_README_table_lists_every_row_exactly_once()
    {
        // The ledger a human reads. It is written by hand and this is what stops it drifting from
        // the ledger the runner reads.
        //
        // Counted inside the TABLE and not over the whole file, because the promote gate's own
        // section above it names three rows a second time — the three its deployed leg can ask, with
        // a reason each — and those are BACKTICKED, so a whole-file count of one would fail on them.
        // ROUND 2 [Medium]: that was the stated reason before it was a true one. Those three ids were
        // written bare, the whole-file count was still one, and a guard had been narrowed for a
        // reason the file did not support. The backticks are now in the file, which is what makes
        // this narrowing true — and the second count below is what makes it SAFE.
        string readme = PlaygroundFixtures.SuiteReadme();

        string table = PlaygroundFixtures.SectionOf(readme, PlaygroundFixtures.RowTableHeading)
            .ShouldNotBeNull(
                $"the suite README has no '{PlaygroundFixtures.RowTableHeading}' section, so there "
                + "is no table to count");

        string promoteGate = PlaygroundFixtures.SectionOf(readme, PlaygroundFixtures.PromoteGateHeading)
            .ShouldNotBeNull(
                $"the suite README has no '{PlaygroundFixtures.PromoteGateHeading}' section, so the "
                + "count below cannot tell an intended second mention from a stray one");

        foreach (string id in PlaygroundFixtures.All)
        {
            PlaygroundFixtures.MentionsOf(table, id).ShouldBe(
                1,
                $"{id} should appear in the suite README's row table exactly once");

            // The whole file, expressed as the two sections that are allowed to name a row. This is
            // what a narrowed count needs to stay honest: a mention that drifted into some third
            // paragraph would otherwise be invisible to both halves, and either half could then be
            // satisfied by prose the other one meant.
            PlaygroundFixtures.MentionsOf(readme, id).ShouldBe(
                1 + PlaygroundFixtures.MentionsOf(promoteGate, id),
                $"{id} is mentioned in the suite README outside its row table and outside "
                + $"'{PlaygroundFixtures.PromoteGateHeading}'. Those are the two sections a row may "
                + "be named in — StagingLegTests owns the second and pins exactly which rows belong "
                + "there");
        }
    }

    /// <summary>Which row ids this assembly claims, and by which classes.</summary>
    private static Dictionary<string, string[]> Claims()
    {
        var claims = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (Type type in ClaimingTypes())
        {
            foreach ((string name, string value) in Traits(type))
            {
                if (name != PlaygroundFixtures.RowTraitName)
                {
                    continue;
                }

                if (!claims.TryGetValue(value, out List<string>? classes))
                {
                    classes = [];
                    claims[value] = classes;
                }

                classes.Add(type.Name);
            }
        }

        return claims.ToDictionary(entry => entry.Key, entry => entry.Value.ToArray(), StringComparer.Ordinal);
    }

    /// <summary>
    /// The collection a type joins, or <see langword="null"/> when it joins none.
    /// </summary>
    /// <remarks>
    /// Read as attribute DATA for the same reason <see cref="Traits"/> is: xUnit v2's
    /// <see cref="CollectionAttribute"/> keeps its constructor argument nowhere an instance can be
    /// asked for it.
    /// </remarks>
    private static string? CollectionOf(Type type) =>
        type.GetCustomAttributesData()
            .Where(attribute => attribute.AttributeType == typeof(CollectionAttribute)
                && attribute.ConstructorArguments.Count == 1)
            .Select(attribute => attribute.ConstructorArguments[0].Value as string)
            .FirstOrDefault();

    /// <summary>Every type in this assembly carrying a row trait.</summary>
    private static Type[] ClaimingTypes() =>
    [
        .. typeof(PlaygroundFixtures).Assembly.GetTypes()
            .Where(type => Traits(type).Any(trait => trait.Name == PlaygroundFixtures.RowTraitName))
            .OrderBy(type => type.Name, StringComparer.Ordinal),
    ];

    /// <summary>
    /// A type's <see cref="TraitAttribute"/>s, read as attribute DATA rather than as instances.
    /// </summary>
    /// <remarks>
    /// <see cref="TraitAttribute"/> keeps neither constructor argument as a property, so an instance
    /// says nothing. The metadata is the only place the pair survives — and it is also what xUnit's
    /// own discoverer reads, so this asks the same question the runner does.
    /// </remarks>
    private static (string Name, string Value)[] Traits(Type type) =>
    [
        .. type.GetCustomAttributesData()
            .Where(attribute => attribute.AttributeType == typeof(TraitAttribute)
                && attribute.ConstructorArguments.Count == 2)
            .Select(attribute => (
                Name: attribute.ConstructorArguments[0].Value as string ?? string.Empty,
                Value: attribute.ConstructorArguments[1].Value as string ?? string.Empty)),
    ];
}
