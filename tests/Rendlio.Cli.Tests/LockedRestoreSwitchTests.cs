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
/// updater's own restore still writes lock files, so its pull request carries a regenerated
/// <c>packages.lock.json</c> for CI's locked restore to verify.
/// </para>
/// <para>
/// It carries one, and the one it carries is wrong — the third outcome, which neither branch of
/// that argument named. Run 34895955757, the first <c>nuget</c> run ever to reach a pull request,
/// measured two causes: the updater evaluates a project one target framework at a time, so a
/// multi-targeted project's lock file comes back carrying one of <c>net8.0</c>/<c>net10.0</c> and
/// <c>NU1004</c> reads the framework-set mismatch; and it rewrites lock files only for projects
/// referencing a bumped package <em>directly</em>, so a transitive consumer keeps a
/// <c>CentralTransitive</c> entry pinning the old version. Five of that run's six pull requests
/// were red at <c>Restore</c> (RE-1320). The safety half of the old argument held exactly as
/// written — nothing wrong can merge — and the delivery half did not, so the regeneration became
/// this repository's: <see cref="Regenerator"/> restores the three solutions unlocked, whole and
/// force-evaluated on the dependency branch, verifies the locked restore against what it wrote,
/// pushes the lock files back, and then dispatches the checks that read them. It has to dispatch
/// them, and that is the second thing RE-1320 measured rather than assumed: GitHub raises no
/// workflow run from an event generated with the built-in <c>GITHUB_TOKEN</c>, so the push produces
/// no <c>synchronize</c> event, the runs that already read the updater's files are never asked
/// again, and the corrected head would otherwise carry no check runs at all. That workflow is the
/// reason the switch census below has an exception, and the facts here pin the exception as tightly
/// as the rule.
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

    /// <summary>
    /// The one workflow that restores UNLOCKED, and the only admitted exception to the census
    /// below. Its whole job is to resolve a graph the committed lock files do not yet describe —
    /// which is what locked mode exists to forbid — so that CI's locked restore has a pull request
    /// it can verify. RE-1320.
    /// </summary>
    private const string Regenerator = "dependabot-lockfiles.yml";

    /// <summary>
    /// The step of <see cref="Regenerator"/> that raises the only event the built-in
    /// <c>GITHUB_TOKEN</c> may raise, and so the only thing that puts a check run on the head it
    /// pushed. Named here because three facts read it: the set it dispatches, the order it runs in,
    /// and the guard wiring it to the push.
    /// </summary>
    private const string Restart = "Restart the checks";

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
            + $"'{property.Attribute("Condition")?.Value}'. It is what makes an unlocked restore "
            + "useful: Dependabot restores without locked mode, and this property is why the "
            + "restore it runs writes lock files at all — as does the one "
            + $"{Regenerator} runs, which is what puts lock files CI's locked restore accepts onto "
            + "a dependency branch in the first place (RE-1320). Condition this property on CI and "
            + "neither is left: no restore outside CI writes a lock file, so the drift arrives and "
            + "nothing a contributor, the updater, or that workflow can run regenerates it.");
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
        string[] workflows = WorkflowFiles();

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

        // Two halves, and the second is what stops the exception from being a hole. Declaring the
        // switch is required of every one of them, `false` included: an omission and a deliberate
        // `false` restore identically and read identically from outside the file, so only the
        // declaration distinguishes a decision from the oversight RE-1288 was.
        List<string> undeclared =
        [
            .. invoking.Where(name => SwitchValue(WorkflowLines(name)) is null),
        ];

        undeclared.ShouldBeEmpty(
            $"{string.Join(", ", undeclared)} run `dotnet` without declaring {Switch} in a "
            + "workflow-level `env:` block at all, so their restores are not locked and a drifted "
            + "lock file would resolve to something nobody reviewed instead of failing. The switch "
            + "goes at workflow level rather than in a job, because a job-scoped one silently "
            + "leaves every other job in the file unlocked. A workflow that reaches `dotnet` only "
            + "inside a container passes -p:RestoreLockedMode=true there (no environment variable "
            + "crosses into a build stage) and may declare this one anyway — it costs nothing.");

        string[] unlocked = [.. invoking.Where(name => SwitchValue(WorkflowLines(name)) != "true")];

        unlocked.ShouldContain(
            Regenerator,
            $"{Regenerator} declares {Switch} as 'true', so the one workflow whose job is to "
            + "resolve a graph the committed lock files do NOT describe now restores in locked "
            + "mode — which is the mode that forbids exactly that. It will fail NU1004 on every "
            + "dependency branch it is started for, and the pull requests it exists to repair go "
            + "back to needing a human to regenerate the lock tree by hand (RE-1320).");

        List<string> unexpected = [.. unlocked.Where(name => name != Regenerator)];

        unexpected.ShouldBeEmpty(
            $"{string.Join(", ", unexpected)} declare {Switch} as something other than 'true', so "
            + $"their restores are unlocked. Exactly one workflow may be: {Regenerator}, whose "
            + "whole purpose is writing lock files a locked restore would reject writing. Any "
            + "other one silently resolves a drifted graph to whatever the feed offers, which is "
            + "the supply-chain control of FS-12 §15.1 switched off for that workflow.");
    }

    /// <summary>
    /// The exception held as tightly as the rule. The census above admits one unlocked workflow by
    /// name; the four facts from here down are what make that admission narrow — the file has to be
    /// there, it has to say what it is doing, it has to cover the whole set the locked restore
    /// reads, and it has to prove its own output before it spends the one write scope it holds.
    /// </summary>
    [Fact]
    public void The_lock_file_regenerator_declares_the_switch_and_declares_it_false()
    {
        string[] lines = WorkflowLines(Regenerator);

        Assert.True(
            lines.Length > 0,
            $"{Workflows}/{Regenerator} is missing or empty. It is the step that puts lock files "
            + "CI's locked restore accepts onto a dependency branch: without it a bump touching a "
            + "multi-targeted project or a transitive consumer arrives red at `Restore` and stays "
            + "red until a human regenerates every lock file in the tree, which is RE-1320 and is "
            + "what made FS-12 §15.2's 'security advisories act immediately' undeliverable.");

        string? declared = SwitchValue(lines);

        Assert.True(
            declared is not null,
            $"{Regenerator} no longer declares {Switch} in its workflow-level `env:` block. It "
            + "must, and it must declare it false: an unlocked restore that is unlocked by "
            + "OMISSION is indistinguishable from one nobody remembered to arm, and the sweep that "
            + "arms it is then the obvious next edit — the same edit that reverses this file's "
            + "whole purpose.");

        declared.ShouldNotBe(
            "true",
            $"{Regenerator} declares {Switch} as '{declared}'. See the census above: this workflow "
            + "regenerates lock files, and locked mode forbids resolving anything the lock files "
            + "do not already name.");
    }

    [Fact]
    public void The_lock_file_regenerator_force_evaluates_every_solution_the_locked_restore_reads()
    {
        string[] solutions = SolutionsRestoredBy(Engine);

        // Self-check: the list is read out of build.yml rather than transcribed here, so an empty
        // one would make every assertion below vacuously true while saying nothing.
        solutions.ShouldNotBeEmpty(
            $"no `dotnet restore` line was found in {Engine}'s Restore step, so the set of "
            + "solutions this fact compares against is empty and it is asserting nothing.");

        string[] lines = WorkflowLines(Regenerator);

        List<string> missing =
        [
            .. solutions.Where(solution => !lines.Any(line =>
                line.Contains($"dotnet restore {solution}", StringComparison.Ordinal)
                && line.Contains("force-evaluate", StringComparison.Ordinal))),
        ];

        missing.ShouldBeEmpty(
            $"{Engine}'s locked restore reads {string.Join(", ", solutions)}, and {Regenerator} "
            + $"does not regenerate {string.Join(", ", missing)} with force evaluation. A solution "
            + "it skips keeps the updater's own lock files, which is the NU1004 this exists to "
            + "remove; and a restore that does not force evaluation can no-op on an unchanged "
            + "dgspec hash, writing no lock file at all and exiting 0, so the job would report "
            + "success over a branch it never touched.");
    }

    [Fact]
    public void The_lock_file_regenerator_proves_the_locked_restore_before_it_pushes()
    {
        string[] lines = WorkflowLines(Regenerator);

        int armed = Array.FindIndex(lines, ArmsSwitch);

        Assert.True(
            armed >= 0,
            $"{Regenerator} never re-arms {Switch} at step level, so nothing in it runs the locked "
            + "restore its output exists to satisfy. It would push lock files whose only evidence "
            + "is that an UNLOCKED restore wrote them — which is true of the updater's wrong ones "
            + "too, and is the whole reason this workflow exists.");

        int pushed = Array.FindIndex(lines, RunsGitPush);

        Assert.True(
            pushed >= 0,
            $"{Regenerator} no longer pushes anything, so the lock files it regenerates never "
            + "reach the branch CI reads.");

        Assert.True(
            armed < pushed,
            $"{Regenerator} pushes at line {pushed + 1} before arming {Switch} at line "
            + $"{armed + 1}. The order is the guarantee: a bump needing more than regenerated lock "
            + "files must leave the branch showing its original failure, not a commit from this "
            + "repository over a graph nothing verified.");

        int cleared = Array.FindIndex(lines, ClearsObjectDirectories);

        Assert.True(
            cleared > armed && cleared < pushed,
            $"{Regenerator} does not clear obj/ between arming {Switch} and pushing, so the locked "
            + "restore that is supposed to verify the regenerated files may never read one. NuGet "
            + "no-ops a restore whose dgspec hash is unchanged, and a no-op cannot fail NU1004 — "
            + "the verification exits 0 having verified nothing, with no tell in the log. Measured "
            + "on RE-1288: three of four restore cells did no work at all.");
    }

    [Fact]
    public void The_lock_file_regenerator_is_gated_and_holds_two_write_scopes()
    {
        string[] lines = WorkflowLines(Regenerator);

        Assert.True(
            lines.Any(line => line.TrimStart().StartsWith("if:", StringComparison.Ordinal)
                && line.Contains("dependabot[bot]", StringComparison.Ordinal)),
            $"{Regenerator} has no job-level `if:` naming dependabot[bot], so a job holding "
            + "contents: write runs on every pull request this repository receives. Its scope is "
            + "the updater's branches and a deliberate dispatch, and the gate is what says so.");

        Assert.True(
            lines.Any(line => line.Trim().Equals("contents: write", StringComparison.Ordinal)),
            $"{Regenerator} does not ask for contents: write, so its push is refused and every "
            + "dependency branch keeps the updater's own lock files.");

        Assert.True(
            lines.Any(line => line.Trim().Equals("actions: write", StringComparison.Ordinal)),
            $"{Regenerator} does not ask for actions: write, so the `gh workflow run` that restarts "
            + "the checks is refused — and that is the quietest failure available anywhere in this "
            + "design. The lock files still land, correct and verified; what does not happen is the "
            + "only thing that can put a check run on the head they landed on, because GitHub "
            + "raises no workflow run from a push made with the built-in token. The pull request is "
            + "then not red, which someone would see: it is pending forever.");

        // Comments are dropped here and not above, and the asymmetry is deliberate: the two probes
        // above compare a WHOLE trimmed line, which no comment can equal, while this one is a
        // suffix match over every line in the file. This workflow's header argues about both
        // scopes in prose, so a sentence that happened to end in "contents: write" would be read
        // as a third privilege and redden a file that asks for nothing new.
        string[] allowed = ["contents: write", "actions: write"];

        List<string> extra =
        [
            .. lines
                .Select(line => line.Trim())
                .Where(line => !line.StartsWith('#')
                    && line.EndsWith(": write", StringComparison.Ordinal)
                    && !allowed.Contains(line, StringComparer.Ordinal)),
        ];

        extra.ShouldBeEmpty(
            $"{Regenerator} asks for {string.Join(", ", extra)} on top of "
            + $"{string.Join(" and ", allowed)}. It checks out a branch this repository did not "
            + "write and restores it; the two privileges that buys are pushing the lock files back "
            + "and starting the checks that read them, and anything else is a scope a dependency "
            + "update's own build could reach.");
    }

    /// <summary>
    /// The half a push does not reach on its own, and the reason the three facts from here down
    /// exist at all. GitHub raises no workflow run from an event generated with the built-in
    /// <c>GITHUB_TOKEN</c> — the rule <see cref="Regenerator"/>'s own loop-prevention argument
    /// banks on — so the commit it pushes produces no <c>pull_request: synchronize</c>, and the
    /// checks that already read the updater's lock files on the head it replaced are never asked
    /// again. A branch left there is worse off than red: its pull request sits on a SHA with no
    /// check runs at all, which a branch-protection rule reads as pending rather than as failed,
    /// and re-running the red runs does not reach it either because a re-run replays the event
    /// payload it was raised with. <c>workflow_dispatch</c> is the documented exception to the
    /// rule, and the restart step is where this repository spends it.
    /// </summary>
    [Fact]
    public void The_lock_file_regenerator_restarts_every_check_that_restores_on_a_pull_request()
    {
        string[] checks = ChecksThatRestoreOnAPullRequest();

        // Self-check, and the strongest one available: the set is derived, so an empty or wrong one
        // would make the comparison below vacuously true. build.yml is named because it IS the
        // locked restore this whole workflow feeds — a derivation that has stopped seeing it is
        // reading something other than the gate, whatever else it found.
        checks.ShouldContain(
            Engine,
            $"the set this fact derives from {Workflows} is "
            + $"[{string.Join(", ", checks)}], and {Engine} is not in it — so the reader behind it "
            + "has stopped recognising either the `pull_request:` trigger or the `dotnet restore` "
            + "line, and the comparison below is being made against the wrong set entirely.");

        string[] restarted =
        [
            .. StepLines(Regenerator, Restart)
                .SelectMany(line => line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
                .Select(token => token.Trim('\'', '"', ';', ',', '(', ')'))
                .Where(token => token.EndsWith(".yml", StringComparison.Ordinal)
                    || token.EndsWith(".yaml", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        restarted.ShouldBe(
            checks,
            $"{Regenerator}'s `- name: {Restart}` step names "
            + $"[{string.Join(", ", restarted)}] and the workflows that restore on a pull request "
            + $"are [{string.Join(", ", checks)}]. One missing is a check that never looks at the "
            + "regenerated lock files, so the pull request keeps that gate's verdict on a tree it "
            + "no longer has — or, if that gate had not reported yet, keeps nothing at all. One "
            + "extra is a workflow being started on a dependency branch for no reason anyone wrote "
            + "down. The names in that step are read as the whole list, so a workflow file "
            + "mentioned in its prose counts as one: put the explanation in a comment, which this "
            + "reader drops.");
    }

    [Fact]
    public void The_checks_it_restarts_accept_a_dispatch()
    {
        string[] checks = ChecksThatRestoreOnAPullRequest();

        List<string> deaf =
        [
            .. checks.Where(name =>
                !Triggers(WorkflowLines(name)).Contains("workflow_dispatch", StringComparer.Ordinal)),
        ];

        deaf.ShouldBeEmpty(
            $"{string.Join(", ", deaf)} restore on a pull request and declare no "
            + $"`workflow_dispatch:` trigger, so the `gh workflow run` {Regenerator} issues for "
            + "them is refused and the regenerated branch ends exactly where it would have without "
            + "any of this: a head carrying no check runs. That trigger is the whole reason the one "
            + "event the built-in token may raise can reach these files at all.");
    }

    [Fact]
    public void The_lock_file_regenerator_restarts_the_checks_after_the_push_and_only_if_it_pushed()
    {
        string[] lines = WorkflowLines(Regenerator);

        int pushed = Array.FindIndex(lines, RunsGitPush);
        int restart = Array.FindIndex(
            lines,
            line => line.Trim().Equals($"- name: {Restart}", StringComparison.Ordinal));

        Assert.True(
            restart >= 0,
            $"{Regenerator} has no `- name: {Restart}` step, so nothing raises the one event that "
            + "puts a check run on the head it just pushed.");

        Assert.True(
            pushed >= 0 && restart > pushed,
            $"{Regenerator} restarts the checks at line {restart + 1} and pushes at line "
            + $"{pushed + 1}. A dispatch resolves the branch to its tip at the moment it is made, "
            + "so one raised before the push runs against the updater's own lock files and reports "
            + "the same red a second time.");

        // THE GUARD IS A WIRE, and a wire comes loose without anything nearby looking different:
        // rename the step that carries the `id:`, or drop the line that writes the output, and this
        // `if:` evaluates to false on every run from then on. The branch would still get its
        // corrected lock files; nothing would ever start a check over them, and the log would carry
        // no tell beyond a skipped step. So both ends are asserted, by the names the guard itself
        // uses rather than by names transcribed here.
        string guard = StepLines(Regenerator, Restart)
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.StartsWith("if:", StringComparison.Ordinal))
            ?? string.Empty;

        Assert.True(
            guard.Contains("steps.", StringComparison.Ordinal)
                && guard.Contains(".outputs.", StringComparison.Ordinal),
            $"{Regenerator}'s `- name: {Restart}` step has no `if:` reading a step output (it reads "
            + $"'{guard}'). Without one it dispatches on every run, including the ones that found "
            + "the updater's lock files already correct and pushed nothing — starting a second set "
            + "of runs on a head whose first set is live and valid.");

        string id = guard.Split("steps.", 2)[1].Split('.', 2)[0];
        string output = guard.Split(".outputs.", 2)[1].Split([' ', '=', '\''], 2)[0];

        Assert.True(
            lines.Any(line => line.Trim().Equals($"id: {id}", StringComparison.Ordinal)),
            $"{Regenerator}'s restart step is guarded on steps.{id}.outputs.{output}, and no step "
            + $"in the file declares `id: {id}`. An `if:` naming a step that does not exist is not "
            + "an error on GitHub — it is silently false, so the restart never runs again.");

        Assert.True(
            lines.Any(line => !line.TrimStart().StartsWith('#')
                && line.Contains($"{output}=", StringComparison.Ordinal)
                && line.Contains("GITHUB_OUTPUT", StringComparison.Ordinal)),
            $"{Regenerator}'s restart step is guarded on steps.{id}.outputs.{output}, and nothing "
            + $"in the file writes `{output}` to $GITHUB_OUTPUT. The guard is then false on every "
            + "run and the checks are never restarted — the failure this step exists to prevent, "
            + "reintroduced with no red anywhere to show it.");

        // AND it writes the VALUE the guard compares against, which the probe above cannot see:
        // the push step writes the output on BOTH of its paths, so `pushed=false` alone satisfies
        // it. Deleting the line that writes the true one — the only write that can ever let the
        // restart run — therefore left every fact in this class green while the step was dead on
        // every run, measured on this file. The comparand is read out of the guard rather than
        // spelled here, and an `if:` that does not compare at all is left to the probe above: what
        // shape a guard may take is not this fact's to decide, and pinning one would be pinning
        // punctuation.
        string comparand = guard.Contains("==", StringComparison.Ordinal)
            ? Unquote(guard.Split("==", 2)[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty)
            : string.Empty;

        Assert.True(
            comparand.Length == 0
                || lines.Any(line => !line.TrimStart().StartsWith('#')
                    && line.Contains($"{output}={comparand}", StringComparison.Ordinal)
                    && line.Contains("GITHUB_OUTPUT", StringComparison.Ordinal)),
            $"{Regenerator}'s restart step runs when steps.{id}.outputs.{output} is "
            + $"'{comparand}', and no step in the file ever writes `{output}={comparand}` to "
            + "$GITHUB_OUTPUT. Every run then takes the other branch, the dispatch never happens, "
            + "and the branch this job pushed to ends on a head with no check runs — which a "
            + "branch-protection rule reads as pending rather than as red, so nothing anywhere "
            + "says so.");
    }

    /// <summary>
    /// Whether a workflow runs <c>dotnet</c> on the runner or anywhere else, ignoring comments —
    /// every one of these files EXPLAINS a `dotnet` command it does not run, so a raw text search
    /// would call every file in the directory positive whatever the steps did.
    /// </summary>
    private static bool RunsDotnet(IEnumerable<string> lines) =>
        lines.Any(line =>
        {
            string trimmed = line.TrimStart();
            return !trimmed.StartsWith('#')
                && trimmed.Contains("dotnet ", StringComparison.Ordinal);
        });

    /// <summary>
    /// What the workflow's own top-level <c>env:</c> block declares the switch as, or
    /// <see langword="null"/> when it declares nothing. Scoped to that block deliberately: the same
    /// two lines under a job would satisfy a whole-file search and arm one job out of however many
    /// the file has. The value is returned rather than compared here because the two failures are
    /// different — a workflow that omits the switch and a workflow that declares it false restore
    /// identically, and only one of them has said so on purpose.
    /// </summary>
    private static string? SwitchValue(IEnumerable<string> lines)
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
                return Unquote(trimmed.Split(':', 2)[1]);
            }
        }

        return null;
    }

    /// <summary>
    /// Whether one line arms the switch, wherever in the file it sits. Deliberately unscoped, which
    /// is the difference from <see cref="SwitchValue"/>: what it is looking for is the STEP-level
    /// <c>env:</c> the regenerator uses to turn locked mode back on over its own output, and a
    /// top-level reading is exactly the reading that cannot see it.
    /// </summary>
    private static bool ArmsSwitch(string line)
    {
        string trimmed = line.Trim();

        return trimmed.StartsWith($"{Switch}:", StringComparison.Ordinal)
            && Unquote(trimmed.Split(':', 2)[1]).Equals("true", StringComparison.Ordinal);
    }

    private static string Unquote(string value) => value.Trim().Trim('\'', '"');

    /// <summary>
    /// The solutions a workflow's step named <c>Restore</c> hands to <c>dotnet restore</c>, read
    /// out of that step rather than transcribed into this file. A second copy of the list is a
    /// second thing to go stale, and the fact that consumes it asserts precisely that two files
    /// name the same set — which a transcription would make true by construction.
    /// </summary>
    private static string[] SolutionsRestoredBy(string workflow)
    {
        const string Invocation = "dotnet restore ";

        List<string> solutions = [];

        foreach (string line in StepLines(workflow, "Restore"))
        {
            string trimmed = line.Trim();

            int at = trimmed.IndexOf(Invocation, StringComparison.Ordinal);
            if (at >= 0)
            {
                solutions.Add(trimmed[(at + Invocation.Length)..].Trim());
            }
        }

        return [.. solutions];
    }

    /// <summary>
    /// The body of one <c>- name: &lt;step&gt;</c> step, comments dropped, ending at the next step.
    /// The comment filter is the point of reading a step through this rather than scanning the file:
    /// every probe here is looking for something a step DOES, and these files explain far more than
    /// they run — the regenerator's own header names both workflows its restart step dispatches and
    /// quotes every command it issues, so a raw scan would find all of it in prose.
    /// </summary>
    private static string[] StepLines(string workflow, string step)
    {
        List<string> body = [];
        bool inside = false;

        foreach (string line in WorkflowLines(workflow))
        {
            string trimmed = line.Trim();

            if (trimmed.StartsWith("- name:", StringComparison.Ordinal))
            {
                inside = trimmed.Equals($"- name: {step}", StringComparison.Ordinal);
                continue;
            }

            if (inside && !trimmed.StartsWith('#'))
            {
                body.Add(line);
            }
        }

        return [.. body];
    }

    /// <summary>
    /// The event names a workflow's top-level <c>on:</c> block declares — the keys directly under
    /// it, so a <c>branches:</c> or a <c>paths:</c> list one level deeper is not mistaken for an
    /// event. Comments are dropped, and the block is bounded at the next top-level key for the
    /// reason <see cref="SwitchValue"/> is: unbounded, the scan walks out of <c>on:</c> and reports
    /// whatever it meets next as something this workflow answers to.
    /// </summary>
    private static string[] Triggers(IEnumerable<string> lines)
    {
        List<string> events = [];
        bool inside = false;

        foreach (string line in lines)
        {
            if (line.StartsWith("on:", StringComparison.Ordinal))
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
            if (Indent(line) == 2
                && !trimmed.StartsWith('#')
                && trimmed.Contains(':', StringComparison.Ordinal))
            {
                events.Add(trimmed.Split(':', 2)[0]);
            }
        }

        return [.. events];
    }

    private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

    /// <summary>
    /// Whether a workflow runs an explicit <c>dotnet restore</c> outside a comment. That is what
    /// makes it a READER of the committed lock files on a pull request, and so something a
    /// regenerated branch has to be measured by a second time. Explicit and not implied: a
    /// workflow that builds without restoring first is one whose restore, if it has one at all,
    /// belongs to a job this reader would have to model rather than read.
    /// </summary>
    private static bool RestoresPackages(IEnumerable<string> lines) =>
        lines.Any(line =>
        {
            string trimmed = line.TrimStart();
            return !trimmed.StartsWith('#')
                && trimmed.Contains("dotnet restore ", StringComparison.Ordinal);
        });

    /// <summary>
    /// Every workflow file in <see cref="Workflows"/>, both spellings. GitHub reads <c>.yaml</c> as
    /// readily as <c>.yml</c>, so enumerating only the one every file in the directory happens to
    /// use today would let the next arrive unlocked — or unrestarted — without anything here going
    /// red, which is the shape of failure this whole class exists to close.
    /// </summary>
    private static string[] WorkflowFiles()
    {
        string directory = Path.Combine(RepoRoot(), Workflows.Replace('/', Path.DirectorySeparatorChar));

        return
        [
            .. Directory.GetFiles(directory, "*.yml"),
            .. Directory.GetFiles(directory, "*.yaml"),
        ];
    }

    /// <summary>
    /// The workflows whose own <c>dotnet restore</c> reads the committed lock files on a pull
    /// request — the set a regenerated branch has to be measured by a second time, derived out of
    /// the directory rather than named here so that the next one to arrive cannot be forgotten.
    /// <para>
    /// Two files are outside it and neither is an accident of the predicate.
    /// <see cref="Regenerator"/> is excluded by name, and that is not an exception to the rule but
    /// an instance of it: a workflow that dispatched itself would be the loop its actor gate exists
    /// to prevent. <c>corpus-smoke.yml</c> is excluded by the predicate, and it is the one file
    /// where the two could come apart — it is <c>on: pull_request</c> and declares the switch true,
    /// so an implicit restore of its own would be locked. It has none: its only building job is
    /// <c>[self-hosted, corpus]</c> behind a <c>SMOKE_ENABLED</c> nobody has set and a runner that
    /// does not exist (FS-13 §4.1 rule 2), so nothing of it reads a lock file today. Dispatching it
    /// anyway would cost something rather than nothing: its arming step reads
    /// <c>github.event.pull_request.head.repo.full_name</c>, which a <c>workflow_dispatch</c>
    /// payload does not carry, so once armed a dispatched run would declare itself a fork and report
    /// the smoke set unmeasured. If it ever gains a restore this reader pulls it in, and that is the
    /// point at which the rest of that decision has to be made rather than now.
    /// </para>
    /// </summary>
    private static string[] ChecksThatRestoreOnAPullRequest() =>
    [
        .. WorkflowFiles()
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => !string.Equals(name, Regenerator, StringComparison.Ordinal))
            .Where(name => Triggers(WorkflowLines(name)).Contains("pull_request", StringComparer.Ordinal))
            .Where(name => RestoresPackages(WorkflowLines(name)))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// Whether one line pushes, outside a comment. The filter is not decoration: this workflow
    /// documents its own recovery in prose, and the push step's failure message quotes a
    /// <c>gh workflow run</c> for a human to copy, so a comment-blind probe over this file finds
    /// pushing in several places that do not push.
    /// </summary>
    private static bool RunsGitPush(string line)
    {
        string trimmed = line.TrimStart();

        return !trimmed.StartsWith('#')
            && trimmed.Contains("git push", StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether one line clears the <c>obj/</c> trees, outside a comment — the step that makes the
    /// verifying restore a real one rather than a no-op on an unchanged dgspec hash. The comment
    /// filter is what stops the paragraph explaining that from satisfying the probe instead.
    /// </summary>
    private static bool ClearsObjectDirectories(string line)
    {
        string trimmed = line.TrimStart();

        return !trimmed.StartsWith('#')
            && trimmed.Contains("rm -rf", StringComparison.Ordinal)
            && trimmed.Contains("obj", StringComparison.Ordinal);
    }

    private static string WorkflowPath(string workflow) =>
        Path.Combine(RepoRoot(), Workflows.Replace('/', Path.DirectorySeparatorChar), workflow);

    /// <summary>
    /// A workflow's lines, or none when the file is absent — the caller says what a missing file
    /// costs, because for the regenerator its absence IS the failure and for the census it is not.
    /// </summary>
    private static string[] WorkflowLines(string workflow)
    {
        string path = WorkflowPath(workflow);

        return File.Exists(path) ? File.ReadAllLines(path) : [];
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
