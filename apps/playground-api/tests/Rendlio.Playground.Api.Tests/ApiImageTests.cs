using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Playground.Api.Endpoints;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The lane's container image and the workflow that publishes it, held against the running code.
/// </summary>
/// <remarks>
/// <para>The image is what the Container Apps revision runs, and the workflow is the only thing
/// that puts it in a registry. Neither is compiled, so nothing else in this suite can say that the
/// port the app binds is the port the image declares, that the entry point names the assembly this
/// project builds, or that the publish still happens after the check that could refuse it.</para>
/// <para><b>The publish job is found by the Dockerfile it builds, never by its name.</b> A job key
/// written down here would go stale on a rename in silence — green, having read a job that no
/// longer exists — which is the failure the trigger-coverage suite in the commerce lane already
/// records against a comment naming a renamed job.</para>
/// </remarks>
public sealed partial class ApiImageTests
{
    /// <summary>The published name. The ops repo's Bicep pins this string as its API image.</summary>
    private const string ImageName = "ghcr.io/rendlio/playground-api";

    /// <summary>The Dockerfile, repository-relative — which is how the workflow names it.</summary>
    private const string DockerfileRepoPath = "apps/playground-api/" + LaneFiles.DockerfileRelativePath;

    /// <summary>The workflow that builds, smokes and pushes the image.</summary>
    private const string PublishWorkflowRepoPath = ".github/workflows/apps-publish.yml";

    /// <summary>The immutable tag every run pushes, as it appears in the push step.</summary>
    private const string ShaPush = "docker push \"$API_IMAGE:$GITHUB_SHA\"";

    /// <summary>The moving tag, which only a run on the main branch may re-point.</summary>
    private const string MovingTag = "$API_IMAGE:main";

    /// <summary>The ref a run has to be on before the moving tag moves.</summary>
    private const string MainRef = "refs/heads/main";

    [Fact]
    public void Given_the_revision_names_a_runAsUser_When_the_image_is_read_Then_the_last_USER_is_that_uid()
    {
        // FS-16 §5 asks for readOnlyRootFilesystem, which Container Apps exposes no securityContext
        // for; the documented fallback is a non-root uid baked into the image, so it holds whatever
        // the revision forgets to say. The LAST instruction is the one the container runs as, so a
        // later `USER root` would undo the line while leaving it in the file.
        string[] users =
        [
            .. LaneFiles.ReadText(LaneFiles.DockerfileRelativePath)
                .Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.StartsWith("USER ", StringComparison.Ordinal)),
        ];

        users.ShouldNotBeEmpty("the image declares no USER, so it would run as root");
        users[^1].ShouldBe("USER 10001:10001");
    }

    [Fact]
    public void Given_the_bases_are_republished_When_the_stages_are_read_Then_every_one_is_pinned_by_digest()
    {
        // A floating tag makes "the same commit produces the same image" untrue on the day
        // Microsoft republishes 10.0 — the determinism rule (FS-00 §3 R4), applied to the container.
        string[] stages =
        [
            .. LaneFiles.ReadText(LaneFiles.DockerfileRelativePath)
                .Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.StartsWith("FROM ", StringComparison.Ordinal)),
        ];

        // Self-check: a file this reader found no stage in would make the loop below vacuous, and
        // this image is multi-stage by construction — the SDK builds it and the runtime runs it.
        stages.Length.ShouldBeGreaterThan(1, string.Join(" | ", stages));

        foreach (string stage in stages)
        {
            Digest().IsMatch(stage).ShouldBeTrue(
                $"'{stage}' pins no sha256 digest, so this image stops rebuilding reproducibly the "
                + "day its base tag is republished");
        }
    }

    [Fact]
    public void Given_the_app_binds_one_port_When_the_image_is_read_Then_EXPOSE_names_that_port()
    {
        // The port is the ingress's targetPort and the probe's, so the image and the host agreeing
        // is not documentation: a disagreement is an ingress that answers nothing. Read off
        // DefaultUrls rather than written down, so changing the host's default cannot leave the
        // image declaring the old one.
        LaneFiles.ReadText(LaneFiles.DockerfileRelativePath)
            .Split('\n')
            .Select(static line => line.Trim())
            .ShouldContain(
                "EXPOSE " + DefaultPort(),
                $"the image does not declare the port {nameof(PlaygroundApiHost)}.{nameof(PlaygroundApiHost.DefaultUrls)} binds");
    }

    [Fact]
    public void Given_the_entry_point_runs_a_dll_When_the_image_is_read_Then_it_is_the_assembly_this_project_builds()
    {
        // A renamed AssemblyName that left the ENTRYPOINT behind would build, publish, push, and
        // then fail on the revision's first start.
        //
        // Read off the ENTRYPOINT LINE rather than the file, and the difference is luck rather than
        // nothing: measured, the dll's name appears in this Dockerfile exactly once — on that line —
        // so a whole-file search reads the same string today. But the header already names the
        // PROJECT in prose, and one comment that added the extension would leave a whole-file
        // search green while the instruction named something else.
        string assembly = typeof(PlaygroundApiHost).Assembly.GetName().Name
            ?? throw new InvalidOperationException("the assembly under test has no simple name");

        string entrypoint = LaneFiles.ReadText(LaneFiles.DockerfileRelativePath)
            .Split('\n')
            .Select(static line => line.Trim())
            .Where(static line => line.StartsWith("ENTRYPOINT ", StringComparison.Ordinal))
            .ToArray()
            .ShouldHaveSingleItem(
                "the image should declare exactly one ENTRYPOINT — none means it inherits the base "
                + "image's, and two means this fact reads one of them and says nothing about the "
                + "one that wins");

        entrypoint.ShouldContain(assembly + ".dll", Case.Sensitive);
    }

    [Fact]
    public void Given_the_only_build_of_this_image_runs_after_the_merge_When_each_copied_path_is_looked_up_Then_the_repository_holds_it()
    {
        // The two facts below read the ignore file and the `paths:` filter against the SAME strings
        // this Dockerfile spells, so they agree with it about a path the repository does not have:
        // rename a copied directory and update the Dockerfile and the ignore file from each other
        // rather than from the tree, and every assertion in this class still passes. Measured, on
        // this file and this class — the tree is the third party none of them consult.
        //
        // What that costs is set by WHERE the build runs. apps-publish.yml is triggered by a push
        // to main, so nothing builds this image before the merge: the first run of `docker build`
        // is the one on main, and it stops at the COPY with
        // `failed to compute cache key: "/<path>": not found` — measured, exit 1. A red main and no
        // published image, from an edit every pre-merge gate called clean.
        string[] sources = [.. ContextCopies(LaneFiles.ReadText(LaneFiles.DockerfileRelativePath))];

        // Self-check, and a lower bound rather than a count: this image copies the root MSBuild
        // files, the lane's .editorconfig and two project trees, so a reader that found fewer than
        // a handful has stopped reading COPY rather than found a smaller Dockerfile.
        sources.Length.ShouldBeGreaterThan(3, string.Join(" | ", sources));

        foreach (string source in sources)
        {
            string absolute = LaneFiles.RepoAbsolute(source);

            (File.Exists(absolute) || Directory.Exists(absolute)).ShouldBeTrue(
                $"the build stage copies '{source}', which is neither a file nor a directory in "
                + "this repository, so `docker build` stops on that COPY. Nothing builds this "
                + "image before a merge, so the run that finds out is the one on main.");
        }
    }

    [Fact]
    public void Given_the_context_is_the_repository_root_When_the_ignore_file_is_read_Then_it_admits_everything_the_image_copies()
    {
        // Dockerfile.dockerignore is an ALLOW-LIST: everything, then the paths the build copies
        // back in. That shape is what keeps the context from silently growing to whatever directory
        // somebody adds next — and its failure mode is the mirror image: a COPY added without its
        // allow row stops the build at that line, in a workflow that runs ON PUSH TO MAIN. A red
        // main and no published image, discovered after the merge that caused it.
        string[] patterns =
        [
            .. LaneFiles.ReadText(LaneFiles.DockerignoreRelativePath)
                .Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.Length > 0 && !line.StartsWith('#')),
        ];

        // The premise every assertion below rests on. Read rather than assumed: against a
        // deny-list the allow rows would mean the opposite of what this test reads them as.
        patterns.ShouldNotBeEmpty("the ignore file excludes nothing, so the context is the whole repository");
        patterns[0].ShouldBe("*", "this reader treats the file as an allow-list, and it no longer is");

        string[] allowed = [.. patterns.Where(static line => line.StartsWith('!')).Select(static line => line[1..])];

        foreach (string source in ContextCopies(LaneFiles.ReadText(LaneFiles.DockerfileRelativePath)))
        {
            allowed.Any(allow =>
                string.Equals(allow, source, StringComparison.Ordinal)
                || source.StartsWith(allow + "/", StringComparison.Ordinal)).ShouldBeTrue(
                $"the image copies '{source}' out of the build context and no `!` row admits it, so "
                + $"`docker build` stops at that COPY. The allow rows are: {string.Join(" | ", allowed)}");
        }
    }

    [Fact]
    public void Given_the_image_is_built_from_the_repository_root_When_the_publish_filter_is_read_Then_each_root_path_it_copies_triggers_a_rebuild()
    {
        // The build stage copies files from the repo ROOT, outside the `apps/**` row. A build input
        // the filter does not name is an input whose change ships nothing: main moves, the workflow
        // never runs, and the registry goes on serving an image built from the previous
        // Directory.Build.props. There is no red anywhere to notice it by — the image is simply
        // older than the commit that should have rebuilt it.
        string[] filter = PathFilter();

        filter.Length.ShouldBeGreaterThan(2, string.Join(" | ", filter));

        // The matcher below reads two shapes only, so a row written any other way would be silently
        // treated as an exact path and could report a covered input as uncovered.
        foreach (string entry in filter)
        {
            entry.Contains('*', StringComparison.Ordinal)
                .ShouldBe(
                    entry.EndsWith("**", StringComparison.Ordinal),
                    $"the `paths:` row '{entry}' uses a glob shape this reader does not translate");
        }

        foreach (string source in ContextCopies(LaneFiles.ReadText(LaneFiles.DockerfileRelativePath)))
        {
            filter.Any(entry => Covers(entry, source)).ShouldBeTrue(
                $"the build stage copies '{source}', which no `paths:` entry of "
                + $"{PublishWorkflowRepoPath} selects — changing that file would move main without "
                + $"rebuilding the image. The filter is: {string.Join(" | ", filter)}");
        }
    }

    [Fact]
    public void Given_the_workflow_publishes_this_image_When_its_job_is_read_Then_the_smoke_gates_the_push()
    {
        // The acceptance criterion of a publishing job, as an ordering: a push that happened before
        // the check that could refuse it would publish an artefact nothing had looked at. Step order
        // IS the assertion — GitHub runs steps in file order and there is no other declaration of
        // the sequence.
        string[] steps = Steps(PublishJob());

        int build = Index(steps, "docker build -f " + DockerfileRepoPath);
        int smoke = Index(steps, HealthEndpoint.Path);
        int push = Index(steps, ShaPush);

        // Self-check before the comparison: two −1s compare equal to each other and to nothing.
        build.ShouldBeGreaterThanOrEqualTo(0, "the job no longer builds this lane's Dockerfile");
        smoke.ShouldBeGreaterThanOrEqualTo(0, "the job no longer probes the health route in the image");
        push.ShouldBeGreaterThanOrEqualTo(0, "the job no longer pushes the image");

        smoke.ShouldBeGreaterThan(build, "the job probes an image it has not built yet");
        push.ShouldBeGreaterThan(smoke, "the push now happens before the smoke, so an image that answers nothing would ship");

        // Ordering is necessary and not sufficient. A gate that annotates instead of failing, or a
        // push that runs whatever happened before it, publishes exactly the image this test exists
        // to stop — with every index above still green.
        foreach (string step in steps)
        {
            step.ShouldNotContain(
                "continue-on-error",
                Case.Insensitive,
                $"'{FirstLine(step)}' carries continue-on-error, and a gate that only annotates is "
                + "not a gate — the push would run anyway");
        }

        foreach (string line in steps[push].Split('\n').Select(static text => text.TrimStart()))
        {
            line.ShouldNotStartWith(
                "if:",
                Case.Sensitive,
                "the push step carries a step-level `if:`. `if: always()` — or anything else that "
                + "survives a failed step — is how a red gate publishes an image while the ordering "
                + "above stays green. GitHub's default, no `if:` at all, is the one that means "
                + "\"only when everything before me passed\".");
        }
    }

    [Fact]
    public void Given_the_infrastructure_defaults_to_the_moving_tag_When_the_push_is_read_Then_only_main_re_points_it()
    {
        // `:<sha>` is the immutable handle a revision pins and every run of this workflow pushes it;
        // `:main` is what the ops repo's `apiImage` parameter defaults to, so an operator dispatch
        // from a branch must not be able to move it. The guard is INSIDE the step rather than an
        // `if:` on it, for the reason the fact above gives.
        string[] steps = Steps(PublishJob());
        string push = steps[Index(steps, ShaPush)];

        // The name itself, where the workflow states it: the push line spells a variable, and a
        // variable pointing at some other repository would satisfy every ordering check below.
        Workflow().ShouldContain(
            "API_IMAGE: " + ImageName,
            Case.Sensitive,
            $"the workflow no longer publishes {ImageName}, which is the string the ops repo's "
            + "`apiImage` parameter defaults to");

        int guard = push.IndexOf(MainRef, StringComparison.Ordinal);
        int moving = push.IndexOf(MovingTag, StringComparison.Ordinal);

        guard.ShouldBeGreaterThanOrEqualTo(0, $"the push step no longer tests the ref against {MainRef}");
        moving.ShouldBeGreaterThanOrEqualTo(0, $"the push step no longer pushes {MovingTag}");
        moving.ShouldBeGreaterThan(
            guard,
            $"{MovingTag} is tagged or pushed before the step decides whether this run is on main, "
            + "so a dispatch from a branch would re-point the tag the deployed revision follows");
    }

    [Fact]
    public void Given_the_smoke_is_the_only_check_When_it_is_read_Then_it_asks_the_container_what_the_probe_asks()
    {
        // This app starts with no configuration at all, so — unlike the two ACA jobs beside it,
        // whose smoke is a refusal — the only thing worth asking its image is the thing the platform
        // will ask it: the health route, on the port the ingress targets, from outside the container.
        // A smoke that merely started the image would go green on a process that bound nothing.
        string[] steps = Steps(PublishJob());
        string smoke = steps[Index(steps, HealthEndpoint.Path)];

        smoke.ShouldContain(
            $"\"service\":\"{HealthEndpoint.ServiceName}\"",
            Case.Sensitive,
            "the smoke does not check WHICH service answered, so a 200 from anything else holding "
            + "the runner-side port would pass it");

        smoke.ShouldContain(
            "--read-only",
            Case.Sensitive,
            "the smoke no longer runs the image on a read-only root filesystem, which is what FS-16 "
            + "§5 asks for and what the image's own comment says it needs nothing outside");

        // The container side of the port mapping, which is the only half the image controls. Read
        // out of the mapping rather than matched as a literal: the runner side is deliberately a
        // different number, and a check that matched either would pass on a mapping that published
        // the wrong port of the container.
        string[] published =
        [
            .. PortMapping().Matches(smoke).Select(static match => match.Groups["container"].Value),
        ];

        published.ShouldNotBeEmpty("the smoke publishes no container port, so nothing outside could reach it");
        published.Where(port => port != DefaultPort()).ToArray().ShouldBeEmpty(
            $"the smoke publishes a container port other than {DefaultPort()}, which is the one "
            + $"{nameof(PlaygroundApiHost)}.{nameof(PlaygroundApiHost.DefaultUrls)} binds");
    }

    [Fact]
    public void Given_the_registry_is_GHCR_When_the_job_is_read_Then_it_authenticates_with_the_built_in_token_and_nothing_else()
    {
        // SECRETS-INVENTORY §2: the built-in GITHUB_TOKEN and nothing else. The failure this
        // prevents is not a broken build — it is a workflow that quietly acquires a cloud identity
        // in the engine repo, where deploys are the ops repo's job and its own identities'.
        string job = PublishJob();

        job.ShouldContain("docker login ghcr.io", Case.Sensitive);
        job.ShouldContain("secrets.GITHUB_TOKEN", Case.Sensitive);

        Workflow().ShouldContain(
            "packages: write",
            Case.Sensitive,
            "the GHCR push has no permission to write packages, so it would fail with a 403 that "
            + "reads like a missing secret");

        foreach (string forbidden in new[] { "azure/login", "client-secret" })
        {
            job.ShouldNotContain(
                forbidden,
                Case.Insensitive,
                $"the publish job wires '{forbidden}'. No cloud login belongs in this repository's "
                + "CI — deploys run from the ops repo through its own identities.");
        }
    }

    [Fact]
    public void Given_the_image_is_published_now_When_the_lane_README_is_read_Then_it_names_the_image_and_the_workflow()
    {
        // The README said for two milestones that this lane had no image. It has one, it is
        // published, and an operator reading the old sentence would go looking for a registry entry
        // they were told did not exist.
        string readme = LaneFiles.ReadText(LaneFiles.ReadmeRelativePath);

        readme.ShouldContain(ImageName, Case.Sensitive);
        readme.ShouldContain(PublishWorkflowRepoPath.Split('/')[^1], Case.Sensitive);
        readme.ShouldContain(LaneFiles.DockerfileRelativePath, Case.Sensitive);
    }

    /// <summary>The port <see cref="PlaygroundApiHost.DefaultUrls"/> binds, as written.</summary>
    /// <returns>The port, in decimal.</returns>
    private static string DefaultPort() =>
        new Uri(PlaygroundApiHost.DefaultUrls).Port.ToString(CultureInfo.InvariantCulture);

    /// <summary>The publish workflow's text, whole-line comments dropped.</summary>
    /// <returns>The executable lines, newline-joined.</returns>
    /// <remarks>
    /// The comment filter is not tidiness: this file's own header explains the build command and
    /// the tagging rule in prose, and a reader that matched the raw text would satisfy every
    /// assertion below against a sentence about a step rather than the step.
    /// </remarks>
    private static string Workflow() =>
        string.Join(
            '\n',
            LaneFiles.ReadRepoText(PublishWorkflowRepoPath)
                .Split('\n')
                .Where(static line => !line.TrimStart().StartsWith('#')));

    /// <summary>The one job of the publish workflow that builds this lane's image.</summary>
    /// <returns>The job's whole text, from its key line to the next job's.</returns>
    private static string PublishJob()
    {
        string[] all = Workflow().Split('\n');

        // From `jobs:` onward, and not before it: `on:`'s own `push:` and `workflow_dispatch:` keys
        // sit at the same indent as a job key and match the same shape, so a reader that scanned the
        // whole file would split the trigger block into two pseudo-jobs and then look for a
        // Dockerfile in them. Neither contains one today, which is why this is a hazard closed
        // rather than a defect fixed — and why it is closed the same way in the sibling class.
        int mapping = Array.FindIndex(all, static line => line.TrimEnd() == "jobs:");

        mapping.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{PublishWorkflowRepoPath} declares no `jobs:` mapping, so nothing here was read");

        string[] lines = all[mapping..];

        int[] starts =
            [.. Enumerable
                .Range(0, lines.Length)
                .Where(index => JobKey().IsMatch(lines[index]))];

        starts.Length.ShouldBeGreaterThan(
            0,
            $"{PublishWorkflowRepoPath} declares no jobs this reader can find");

        string[] blocks =
        [
            .. starts.Select((start, index) => string.Join(
                '\n',
                lines[start..(index + 1 < starts.Length ? starts[index + 1] : lines.Length)])),
        ];

        return blocks
            .Where(static block => block.Contains("-f " + DockerfileRepoPath, StringComparison.Ordinal))
            .ToArray()
            .ShouldHaveSingleItem(
                $"{PublishWorkflowRepoPath} should declare exactly one job building "
                + $"{DockerfileRepoPath}. None means this lane's image is no longer published — and "
                + "nothing else would say so; two means the assertions here read one of them and "
                + "say nothing about the other.");
    }

    /// <summary>
    /// A job's steps, one string each — a step being everything from its <c>- name:</c> or
    /// <c>- uses:</c> line up to the next one.
    /// </summary>
    /// <param name="job">The job's text.</param>
    /// <returns>The blocks, in file order. Whatever precedes the first step is not one.</returns>
    private static string[] Steps(string job)
    {
        string[] lines = job.Split('\n');

        int[] starts =
            [.. Enumerable
                .Range(0, lines.Length)
                .Where(index =>
                {
                    string trimmed = lines[index].TrimStart();
                    return trimmed.StartsWith("- name:", StringComparison.Ordinal)
                        || trimmed.StartsWith("- uses:", StringComparison.Ordinal);
                })];

        return
        [
            .. starts.Select((start, index) => string.Join(
                '\n',
                lines[start..(index + 1 < starts.Length ? starts[index + 1] : lines.Length)])),
        ];
    }

    /// <summary>The position of the first step carrying a token.</summary>
    /// <param name="steps">A job's steps, in file order.</param>
    /// <param name="token">What identifies the step.</param>
    /// <returns>The index, or <c>-1</c>.</returns>
    private static int Index(string[] steps, string token) =>
        Array.FindIndex(steps, step => step.Contains(token, StringComparison.Ordinal));

    /// <summary>Names a step in an assertion message.</summary>
    /// <param name="step">A block from <see cref="Steps"/>.</param>
    /// <returns>Its first line, trimmed.</returns>
    private static string FirstLine(string step) =>
        step.Split('\n')[0].Trim();

    /// <summary>The publish workflow's <c>paths:</c> filter, in file order.</summary>
    /// <returns>The entries, quotes and list marker stripped.</returns>
    private static string[] PathFilter()
    {
        string[] lines = Workflow().Split('\n');
        int start = Array.FindIndex(lines, static line => line.Trim() == "paths:");

        if (start < 0)
        {
            throw new InvalidOperationException(
                $"{PublishWorkflowRepoPath} declares no `paths:` filter, so every push to main "
                + "would rebuild and republish every image — which is not what it says it does.");
        }

        return
        [
            .. lines[(start + 1)..]
                .Select(static line => line.Trim())
                .TakeWhile(static line => line.StartsWith("- '", StringComparison.Ordinal))
                .Select(static line => line.Trim('-', ' ', '\'')),
        ];
    }

    /// <summary>Whether a GitHub <c>paths:</c> entry selects a build-context path.</summary>
    /// <param name="entry">One filter entry, e.g. <c>apps/**</c>.</param>
    /// <param name="path">A path the Dockerfile copies, with no trailing slash.</param>
    /// <returns><see langword="true"/> when a change to that path triggers the workflow.</returns>
    /// <remarks>
    /// A <c>**</c> entry covers the path AT its prefix as well as everything below it: a COPY source
    /// can be a whole directory, and prefix-matching alone would then ask whether <c>apps</c> starts
    /// with <c>apps/</c>, which is false.
    /// </remarks>
    private static bool Covers(string entry, string path)
    {
        if (!entry.EndsWith("**", StringComparison.Ordinal))
        {
            return string.Equals(entry, path, StringComparison.Ordinal);
        }

        string prefix = entry[..^2];

        return path.StartsWith(prefix, StringComparison.Ordinal)
            || string.Equals(prefix.TrimEnd('/'), path, StringComparison.Ordinal);
    }

    /// <summary>The build-context paths a Dockerfile's text copies in.</summary>
    /// <param name="dockerfile">The Dockerfile's text.</param>
    /// <returns>One entry per source argument, trailing separator trimmed, in file order.</returns>
    /// <remarks>
    /// <c>COPY --from=…</c> reads an earlier build stage rather than the context, so it is skipped:
    /// no <c>paths:</c> row and no ignore row could ever name it. Continuations are joined first, or
    /// the last token of a continued instruction would be read as its destination.
    /// </remarks>
    private static IEnumerable<string> ContextCopies(string dockerfile)
    {
        foreach (string line in dockerfile.Replace("\\\n", " ", StringComparison.Ordinal).Split('\n'))
        {
            string trimmed = line.Trim();

            if (!trimmed.StartsWith("COPY ", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string[] tokens = [.. trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)];

            if (tokens.Any(static token => token.StartsWith("--from=", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            foreach (string source in tokens
                .Where(static token => !token.StartsWith("--", StringComparison.Ordinal))
                .SkipLast(1))
            {
                yield return source.TrimEnd('/');
            }
        }
    }

    /// <summary>A <c>FROM</c> line that pins its base by digest.</summary>
    /// <returns>The matcher.</returns>
    [GeneratedRegex("@sha256:[0-9a-f]{64}", RegexOptions.CultureInvariant)]
    private static partial Regex Digest();

    /// <summary>A job key: two spaces, a name, a colon, and nothing else on the line.</summary>
    /// <returns>The matcher.</returns>
    [GeneratedRegex(@"^  [A-Za-z0-9_-]+:\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex JobKey();

    /// <summary>A docker port publication, capturing the CONTAINER side.</summary>
    /// <returns>The matcher.</returns>
    [GeneratedRegex(@"-p\s+\S*?(?<container>\d+)(?:/\w+)?(?=\s)", RegexOptions.CultureInvariant)]
    private static partial Regex PortMapping();
}
