using System.Xml.Linq;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Holds the wiring of FS-12 §15.1's locked-mode restore to the switch that turns it on.
/// <para>
/// The lock files are a supply-chain control and a drifted one is a red — but <em>which</em>
/// restores are locked is itself a decision, and for four weekly runs it was the wrong one.
/// <c>RestoreLockedMode</c> was conditioned on the ambient <c>GITHUB_ACTIONS</c>, which is true
/// inside Dependabot's updater container as well, because "Dependabot Updates" is an Actions run
/// like any other. So the updater computed a bump, wrote it into its working copy of
/// <c>Directory.Packages.props</c>, and then restored — locked — against the committed lock files
/// that bump had just invalidated. Every project discovery failed <c>NU1004</c>, no candidate
/// survived to a pull request, and three of the four runs reported success while doing it
/// (RE-1288). The same updater serves NuGet <em>security</em> updates, so FS-12 §15.2's "security
/// advisories act immediately" had the same blocker.
/// </para>
/// <para>
/// The repair is a switch this repository owns: <see cref="Switch"/>, declared by every workflow in
/// <c>.github/workflows/</c>. Nothing observes Dependabot's own job from inside the tree — the
/// failure was visible only in a run log on the mirror — so what is pinned here is the shape that
/// made it possible: the condition names the repo's switch and not the ambient one, every workflow
/// that runs <c>dotnet</c> declares it, <c>ContinuousIntegrationBuild</c> four lines above goes on
/// reading the ambient one because it answers a different question, and
/// <c>RestorePackagesWithLockFile</c> stays unconditional,
/// which is the half of the design that makes an unlocked restore safe. Unconditional means the
/// updater's own restore still writes lock files, so its pull request is <em>expected</em> to carry
/// the regenerated <c>packages.lock.json</c> for CI's locked restore to verify — expected, and not
/// observed, because no updater run has ever reached that point. The safety holds either way: a
/// pull request that arrives without them describes the old graph and reds at CI's locked restore
/// instead, which is the same loud failure one step later.
/// </para>
/// </summary>
public sealed class LockedRestoreSwitchTests
{
    /// <summary>The repo's own CI switch — family-prefixed per FS-00 §2.</summary>
    private const string Switch = "RENDLIO_LOCKED_RESTORE";

    /// <summary>
    /// The ambient variable the switch replaced. Still correct for
    /// <c>ContinuousIntegrationBuild</c> — a Dependabot build that normalised its paths would harm
    /// nothing — and wrong for this one, which is the distinction these facts exist to keep.
    /// </summary>
    private const string Ambient = "GITHUB_ACTIONS";

    /// <summary>
    /// The other property in <see cref="Props"/> that reads an environment variable, and the one
    /// that still reads the ambient one.
    /// </summary>
    private const string CiBuild = "ContinuousIntegrationBuild";

    private const string Props = "Directory.Build.props";
    private const string Workflows = ".github/workflows";

    /// <summary>
    /// The workflow whose restore is the guarantee behind every other fact here: if the
    /// enumeration below ever stops finding it, the rule is being applied to nothing that matters.
    /// </summary>
    private const string Engine = "build.yml";

    [Fact]
    public void The_locked_restore_condition_names_the_repositorys_own_switch()
    {
        XElement property = LockedModeProperty();
        string condition = property.Attribute("Condition")?.Value ?? string.Empty;

        condition.ShouldContain(
            Switch,
            Case.Sensitive,
            $"RestoreLockedMode in {Props} is conditioned on '{condition}'. Locked mode has to be "
            + $"keyed on a switch this repository sets deliberately — {Switch}, declared by the "
            + "workflows — because any variable the GitHub Actions RUNTIME sets is also set inside "
            + "Dependabot's updater, where a restore must be free to regenerate the lock files the "
            + "bump it just computed invalidated.");
    }

    [Fact]
    public void The_locked_restore_condition_is_not_the_ambient_actions_variable()
    {
        XElement property = LockedModeProperty();
        string condition = property.Attribute("Condition")?.Value ?? string.Empty;

        condition.ShouldNotContain(
            Ambient,
            Case.Sensitive,
            $"RestoreLockedMode in {Props} is conditioned on '{condition}'. {Ambient} is true "
            + "inside Dependabot's updater container too — 'Dependabot Updates' is an Actions "
            + "workflow — so this condition locks the one restore that cannot be locked: the one "
            + "the updater runs against lock files its own bump has just invalidated. That is "
            + "RE-1288, four weekly runs and zero NuGet pull requests, and it fails silently: the "
            + "updater reports success with no PR to show for it.");
    }

    /// <summary>
    /// The half of the repair that is an absence, and so has nothing else to hold it: moving
    /// <c>RestoreLockedMode</c> off the ambient variable had to leave <see cref="CiBuild"/> on it.
    /// </summary>
    [Fact]
    public void The_path_normalising_property_still_keys_on_the_ambient_variable()
    {
        XElement? property = PropsProperties()
            .FirstOrDefault(element => element.Name.LocalName == CiBuild);

        Assert.True(
            property is not null,
            $"{Props} no longer sets {CiBuild}, so a build on CI embeds the absolute path of the "
            + "directory it happened to run in and FS-00 §3 R4's determinism rule is off for every "
            + "assembly CI produces.");

        string condition = property!.Attribute("Condition")?.Value ?? string.Empty;

        condition.ShouldContain(
            Ambient,
            Case.Sensitive,
            $"{CiBuild} in {Props} is conditioned on '{condition}'. The question it answers is "
            + "'is a runner building this?', and the variable the GitHub Actions runtime sets is "
            + $"exactly the right answer to it. {Switch} four lines below answers a different "
            + "question — 'may this restore resolve anything the lock files do not already name?' "
            + "— and the sweep that carries this property along with that one is the plausible "
            + "next edit here, because every comment this file gained says the ambient variable "
            + "was the wrong switch. It was the wrong switch for locked mode only.");

        condition.ShouldNotContain(
            Switch,
            Case.Sensitive,
            $"{CiBuild} in {Props} is conditioned on '{condition}', so path normalisation now "
            + "follows the locked-restore switch. Fusing the two decisions costs the day they "
            + "differ: a workflow that deliberately restores UNLOCKED — regenerating lock files "
            + "is the obvious one, and RE-1288 is the whole argument that such a restore must be "
            + "possible — would then also stop normalising paths, and ship assemblies carrying "
            + "the builder's own directory against FS-00 §3 R4. Nothing else in this repository "
            + "reads this condition, so nothing else would go red.");
    }

    [Fact]
    public void Lock_files_are_written_unconditionally_so_a_bumps_pull_request_carries_them()
    {
        XElement? property = PropsProperties()
            .FirstOrDefault(element => element.Name.LocalName == "RestorePackagesWithLockFile");

        Assert.True(property is not null, $"{Props} no longer sets RestorePackagesWithLockFile.");

        property!.Value.Trim().ShouldBe(
            "true",
            $"{Props} must keep writing lock files everywhere.");

        Assert.True(
            property.Attribute("Condition") is null,
            "RestorePackagesWithLockFile has acquired the condition "
            + $"'{property.Attribute("Condition")?.Value}'. It is what makes the unlocked restore "
            + "safe: Dependabot restores without locked mode, and this property is why the restore "
            + "it runs writes lock files at all, so the pull request it opens is EXPECTED to carry "
            + "the regenerated packages.lock.json for CI's locked restore to verify. Expected, and "
            + "not observed — no updater run has ever reached that point — but the guarantee "
            + "survives either way, because a PR without them describes the old graph and reds at "
            + "that same locked restore. Condition this property on CI and neither half is left: "
            + "no restore outside CI writes a lock file, so the drift arrives and nothing a "
            + "contributor or the updater can run regenerates it.");
    }

    [Fact]
    public void The_condition_is_explained_where_it_is_written()
    {
        string[] comments =
        [
            .. XDocument
                .Load(Path.Combine(RepoRoot(), Props))
                .DescendantNodes()
                .OfType<XComment>()
                .Select(comment => comment.Value),
        ];

        Assert.NotEmpty(comments);

        string[] naming = [.. comments.Where(comment => comment.Contains(Switch, StringComparison.Ordinal))];

        naming.ShouldNotBeEmpty(
            $"no comment in {Props} names {Switch}. A switch nothing in the build sets by accident "
            + "reads as an oversight to the next person who meets it, and the obvious repair — "
            + $"'restore {Ambient}, it works on CI' — is the defect RE-1288 was.");

        Assert.True(
            naming.Any(comment => comment.Contains("Dependabot", StringComparison.Ordinal)),
            $"{Props} names {Switch} but not the tool the ambient variable caught. The reason has "
            + "to travel with the condition: without it the comment says what the build does and "
            + "not why it may not do the obvious thing instead.");
    }

    [Fact]
    public void Every_workflow_that_runs_dotnet_declares_the_switch()
    {
        string directory = Path.Combine(RepoRoot(), Workflows.Replace('/', Path.DirectorySeparatorChar));

        // Both spellings. GitHub reads `.yaml` as readily as `.yml`, so enumerating only the one
        // all nine files happen to use today would let the tenth arrive unlocked without anything
        // here going red — a silent gap in the rule, which is the shape of failure this whole class
        // exists to close.
        string[] workflows =
        [
            .. Directory.GetFiles(directory, "*.yml"),
            .. Directory.GetFiles(directory, "*.yaml"),
        ];

        // Self-check: a renamed directory or a changed extension would leave the loop below with
        // nothing to be false about, which is the one way this fact could pass while the switch was
        // gone from every file it covers.
        Assert.NotEmpty(workflows);

        string[] invoking =
        [
            .. workflows
                .Where(workflow => RunsDotnet(File.ReadAllLines(workflow)))
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal),
        ];

        invoking.ShouldContain(
            Engine,
            $"{Workflows}/{Engine} is not among the {invoking.Length} workflows this fact found a "
            + $"`dotnet` invocation in ({string.Join(", ", invoking)}), so the restore that IS the "
            + "drifted-lock-file guarantee is not being held to the switch that arms it.");

        List<string> offenders =
        [
            .. invoking.Where(name => !DeclaresSwitch(
                File.ReadAllLines(Path.Combine(RepoRoot(), Workflows.Replace('/', Path.DirectorySeparatorChar), name)))),
        ];

        offenders.ShouldBeEmpty(
            $"{string.Join(", ", offenders)} run `dotnet` without declaring {Switch}: 'true' in a "
            + $"workflow-level `env:` block, so their restores are no longer locked and a drifted "
            + "lock file would resolve to something nobody reviewed instead of failing. The switch "
            + "goes at workflow level rather than in a job, because a job-scoped one silently "
            + "leaves every other job in the file unlocked. A workflow that reaches `dotnet` only "
            + "inside a container passes -p:RestoreLockedMode=true there (no environment variable "
            + "crosses into a build stage) and may declare this one anyway — it costs nothing.");
    }

    /// <summary>
    /// Whether a workflow runs <c>dotnet</c> on the runner or anywhere else, ignoring comments —
    /// every one of these files EXPLAINS a `dotnet` command it does not run, so a raw text search
    /// would call all nine positive whatever the steps did.
    /// </summary>
    private static bool RunsDotnet(IEnumerable<string> lines) =>
        lines.Any(line =>
        {
            string trimmed = line.TrimStart();
            return !trimmed.StartsWith('#')
                && trimmed.Contains("dotnet ", StringComparison.Ordinal);
        });

    /// <summary>
    /// Whether the workflow's own top-level <c>env:</c> block declares the switch. Scoped to that
    /// block deliberately: the same two lines under a job would satisfy a whole-file search and
    /// arm one job out of however many the file has.
    /// </summary>
    private static bool DeclaresSwitch(IEnumerable<string> lines)
    {
        bool inside = false;

        foreach (string line in lines)
        {
            if (line.StartsWith("env:", StringComparison.Ordinal))
            {
                inside = true;
                continue;
            }

            if (!inside)
            {
                continue;
            }

            // The block ends at the next top-level key. Blank lines and comments sit inside it.
            if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && !line.StartsWith('#'))
            {
                inside = false;
                continue;
            }

            string trimmed = line.Trim();
            if (trimmed.StartsWith($"{Switch}:", StringComparison.Ordinal))
            {
                return trimmed
                    .Split(':', 2)[1]
                    .Trim()
                    .Trim('\'', '"')
                    .Equals("true", StringComparison.Ordinal);
            }
        }

        return false;
    }

    private static XElement LockedModeProperty()
    {
        XElement? property = PropsProperties()
            .FirstOrDefault(element => element.Name.LocalName == "RestoreLockedMode");

        Assert.True(
            property is not null,
            $"{Props} no longer sets RestoreLockedMode at all, so nothing in this repository "
            + "restores in locked mode and FS-12 §15.1's lock files guarantee nothing.");

        return property!;
    }

    private static IEnumerable<XElement> PropsProperties() =>
        XDocument.Load(Path.Combine(RepoRoot(), Props)).Descendants();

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
