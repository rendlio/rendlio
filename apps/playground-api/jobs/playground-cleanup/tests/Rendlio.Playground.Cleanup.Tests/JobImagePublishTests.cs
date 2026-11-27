using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// The workflow that publishes this job's image, held against the job it publishes.
/// </summary>
/// <remarks>
/// <para>The image has been in the tree since the job landed and nothing put it in a registry; the
/// README said so in as many words, and the infrastructure that consumes it recorded the same gap.
/// This is the other half. Nothing else in either suite compares the publish to the job — so a
/// changed exit code, a renamed setting or a push that stopped waiting for its smoke would leave the
/// registry serving something no check had looked at.</para>
/// <para><b>The job is found by the Dockerfile it builds, never by its name.</b> A job key written
/// down here would go stale on a rename in silence — green, having read a job that no longer
/// exists.</para>
/// </remarks>
public sealed partial class JobImagePublishTests
{
    /// <summary>The published name. The ops repo's Bicep pins this string as its cleanup image.</summary>
    private const string ImageName = "ghcr.io/rendlio/playground-cleanup";

    /// <summary>This job's Dockerfile, repository-relative — which is how the workflow names it.</summary>
    private const string DockerfileRepoPath =
        "apps/playground-api/jobs/playground-cleanup/" + JobFiles.DockerfileRelativePath;

    /// <summary>The build-context exclusions that Dockerfile is built with.</summary>
    /// <remarks>
    /// Written whole rather than composed from <see cref="JobFiles.DockerfileRelativePath"/> and the
    /// extension: the commerce lane's trigger-coverage census reads quoted path literals out of every
    /// <c>*.cs</c> under <c>apps/</c>, and the extension ALONE is the name of a file at the
    /// repository root — so the composed form was read as a reference to that file and demanded a
    /// trigger row for it. Measured, on this file.
    /// </remarks>
    private const string DockerignoreRelativePath = "Dockerfile.dockerignore";

    /// <summary>The workflow that builds, smokes and pushes the image.</summary>
    private const string PublishWorkflowRepoPath = ".github/workflows/apps-publish.yml";

    /// <summary>The immutable tag every run pushes, as it appears in the push step.</summary>
    private const string ShaPush = "docker push \"$CLEANUP_IMAGE:$GITHUB_SHA\"";

    /// <summary>The moving tag, which only a run on the main branch may re-point.</summary>
    private const string MovingTag = "$CLEANUP_IMAGE:main";

    /// <summary>The ref a run has to be on before the moving tag moves.</summary>
    private const string MainRef = "refs/heads/main";

    [Fact]
    public void Given_the_workflow_publishes_this_image_When_its_job_is_read_Then_the_smoke_gates_the_push()
    {
        // The acceptance criterion of a publishing job, as an ordering: a push that happened before
        // the check that could refuse it would publish an artefact nothing had looked at. Step order
        // IS the assertion — GitHub runs steps in file order and there is no other declaration of
        // the sequence.
        string[] steps = Steps(PublishJob());

        int build = Index(steps, "docker build -f " + DockerfileRepoPath);
        int smoke = Index(steps, CleanupSettings.StorageAccountKey);
        int push = Index(steps, ShaPush);

        // Self-check before the comparison: two −1s compare equal to each other and to nothing.
        build.ShouldBeGreaterThanOrEqualTo(0, "the job no longer builds this job's Dockerfile");
        smoke.ShouldBeGreaterThanOrEqualTo(0, "the job no longer runs the image with no storage configured");
        push.ShouldBeGreaterThanOrEqualTo(0, "the job no longer pushes the image");

        smoke.ShouldBeGreaterThan(build, "the job runs an image it has not built yet");
        push.ShouldBeGreaterThan(smoke, "the push now happens before the smoke, so an image that cannot start would ship");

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
    public void Given_the_smoke_is_a_refusal_When_it_is_read_Then_it_expects_the_code_and_the_names_this_job_produces()
    {
        // An unconfigured run is the one question an image with no account and no emulator can be
        // asked, and the answer this job gives is a documented exit code plus a line naming both
        // connection settings. A smoke that only required "non-zero" would pass on the storage
        // failure code and on an unhandled exception alike — and an operator reading a schedule
        // cannot tell those apart either, which is why the code has its own row in the README.
        string[] steps = Steps(PublishJob());
        string smoke = steps[Index(steps, CleanupSettings.StorageAccountKey)];

        smoke.ShouldContain(
            "\"" + CleanupJob.ConfigurationFailure.ToString(CultureInfo.InvariantCulture) + "\"",
            Case.Sensitive,
            $"the smoke does not require exit {CleanupJob.ConfigurationFailure}, which is this job's "
            + "configuration code — any other non-zero code means it reached storage, or did not "
            + "handle its own refusal");

        foreach (string key in new[] { CleanupSettings.StorageAccountKey, CleanupSettings.StorageConnectionKey })
        {
            smoke.ShouldContain(
                key,
                Case.Sensitive,
                $"the smoke does not require the refusal to name {key}, so a refusal that told an "
                + "operator nothing would pass it");
        }

        smoke.ShouldContain(
            "--read-only",
            Case.Sensitive,
            "the smoke no longer runs the image on a read-only root filesystem, which is what FS-16 "
            + "§5 asks for and what this job — which writes nothing — needs nothing outside");
    }

    [Fact]
    public void Given_the_infrastructure_defaults_to_the_moving_tag_When_the_push_is_read_Then_only_main_re_points_it()
    {
        // `:<sha>` is the immutable handle a revision pins and every run of this workflow pushes it;
        // `:main` is what the ops repo's `cleanupImage` parameter defaults to, so an operator
        // dispatch from a branch must not be able to move it. The guard is INSIDE the step rather
        // than an `if:` on it, for the reason the fact above gives.
        string[] steps = Steps(PublishJob());
        string push = steps[Index(steps, ShaPush)];

        // The name itself, where the workflow states it: the push line spells a variable, and a
        // variable pointing at some other repository would satisfy every ordering check.
        Workflow().ShouldContain(
            "CLEANUP_IMAGE: " + ImageName,
            Case.Sensitive,
            $"the workflow no longer publishes {ImageName}, which is the string the ops repo's "
            + "`cleanupImage` parameter defaults to");

        int guard = push.IndexOf(MainRef, StringComparison.Ordinal);
        int moving = push.IndexOf(MovingTag, StringComparison.Ordinal);

        guard.ShouldBeGreaterThanOrEqualTo(0, $"the push step no longer tests the ref against {MainRef}");
        moving.ShouldBeGreaterThanOrEqualTo(0, $"the push step no longer pushes {MovingTag}");
        moving.ShouldBeGreaterThan(
            guard,
            $"{MovingTag} is tagged or pushed before the step decides whether this run is on main, "
            + "so a dispatch from a branch would re-point the tag the scheduled job follows");
    }

    [Fact]
    public void Given_the_registry_is_GHCR_When_the_job_is_read_Then_it_authenticates_with_the_built_in_token_and_nothing_else()
    {
        // The built-in GITHUB_TOKEN and nothing else. The failure this prevents is not a broken
        // build — it is a workflow that quietly acquires a cloud identity in a repository where
        // deploys are the ops repo's job and its own identities'.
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
    public void Given_the_only_build_of_this_image_runs_after_the_merge_When_each_copied_path_is_looked_up_Then_the_repository_holds_it()
    {
        // The twin of the fact this class's sibling in the API lane carries, and for the same
        // reason: the two facts below read the ignore file and the `paths:` filter against the SAME
        // strings the Dockerfile spells, so all three agree with each other about a path the
        // repository does not have. Here the string is one ARG default — change it and the ignore
        // row together, the way a project rename does, and this class stays green. Measured.
        //
        // It became a live property at RE-1140. Before it, nothing built this image in CI at all;
        // now apps-publish.yml builds it on a push to main, so the first `docker build` to meet a
        // stale path is the one on main, and it stops at the COPY.
        string[] sources = ContextCopies();

        foreach (string source in sources)
        {
            string absolute = JobFiles.RepoAbsolute(source);

            (File.Exists(absolute) || Directory.Exists(absolute)).ShouldBeTrue(
                $"the build stage copies '{source}', which is neither a file nor a directory in "
                + "this repository, so `docker build` stops on that COPY. Nothing builds this "
                + "image before a merge, so the run that finds out is the one on main.");
        }
    }

    [Fact]
    public void Given_the_context_is_the_repository_root_When_the_ignore_file_is_read_Then_it_admits_everything_the_image_copies()
    {
        // Dockerfile.dockerignore is an ALLOW-LIST: everything, then the paths the build copies back
        // in. Its failure mode is a COPY added without its allow row, which stops the build at that
        // line — in a workflow that runs ON PUSH TO MAIN, so it is a red main and no published
        // image, discovered after the merge that caused it.
        string[] patterns =
        [
            .. JobFiles.ReadText(DockerignoreRelativePath)
                .Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.Length > 0 && !line.StartsWith('#')),
        ];

        patterns.ShouldNotBeEmpty("the ignore file excludes nothing, so the context is the whole repository");
        patterns[0].ShouldBe("*", "this reader treats the file as an allow-list, and it no longer is");

        string[] allowed = [.. patterns.Where(static line => line.StartsWith('!')).Select(static line => line[1..])];

        foreach (string source in ContextCopies())
        {
            allowed.Any(allow =>
                string.Equals(allow, source, StringComparison.Ordinal)
                || source.StartsWith(allow + "/", StringComparison.Ordinal)).ShouldBeTrue(
                $"the image copies '{source}' out of the build context and no `!` row admits it, so "
                + $"`docker build` stops at that COPY. The allow rows are: {string.Join(" | ", allowed)}");
        }
    }

    [Fact]
    public void Given_the_image_is_built_from_the_repository_root_When_the_publish_filter_is_read_Then_each_path_it_copies_triggers_a_rebuild()
    {
        // A build input the filter does not name is an input whose change ships nothing: main moves,
        // the workflow never runs, and the registry goes on serving an image built from the previous
        // Directory.Packages.props. There is no red anywhere to notice it by — the image is simply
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

        foreach (string source in ContextCopies())
        {
            filter.Any(entry => Covers(entry, source)).ShouldBeTrue(
                $"the build stage copies '{source}', which no `paths:` entry of "
                + $"{PublishWorkflowRepoPath} selects — changing that file would move main without "
                + $"rebuilding the image. The filter is: {string.Join(" | ", filter)}");
        }
    }

    [Fact]
    public void Given_the_image_is_published_now_When_the_README_is_read_Then_it_names_the_image_and_the_workflow()
    {
        // This README carried a section saying the publish workflow did not exist. It does, it
        // builds this image, and a reader acting on the old sentence would go and invent a second
        // one.
        string readme = JobFiles.ReadText(JobFiles.ReadmeRelativePath);

        readme.ShouldContain(ImageName, Case.Sensitive);
        readme.ShouldContain(PublishWorkflowRepoPath.Split('/')[^1], Case.Sensitive);
    }

    /// <summary>The publish workflow's text, whole-line comments dropped.</summary>
    /// <returns>The executable lines, newline-joined.</returns>
    /// <remarks>
    /// The comment filter is not tidiness: that file's header explains the build command and the
    /// tagging rule in prose, and a reader that matched the raw text would satisfy the assertions
    /// here against a sentence about a step rather than the step.
    /// </remarks>
    private static string Workflow() =>
        string.Join(
            '\n',
            JobFiles.ReadRepoText(PublishWorkflowRepoPath)
                .Split('\n')
                .Where(static line => !line.TrimStart().StartsWith('#')));

    /// <summary>The one job of the publish workflow that builds this job's image.</summary>
    /// <returns>The job's whole text, from its key line to the next job's.</returns>
    private static string PublishJob()
    {
        string[] all = Workflow().Split('\n');

        // From `jobs:` onward, and not before it: `on:`'s own `push:` and `workflow_dispatch:` keys
        // sit at the same indent as a job key and match the same shape, so a reader that scanned the
        // whole file would split the trigger block into two "jobs" and then look for a Dockerfile in
        // them.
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
                + $"{DockerfileRepoPath}. None means this job's image is no longer published — and "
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

    /// <summary>The build-context paths this job's Dockerfile copies in.</summary>
    /// <returns>One entry per source argument, trailing separator trimmed, in file order.</returns>
    /// <remarks>
    /// <para><b>Build arguments are resolved, not skipped.</b> This Dockerfile keeps the project's
    /// long path in an <c>ARG</c> and copies through it, so a reader that took the source text
    /// literally would hand every assertion above a path shaped <c>${PROJECT}</c> — which no ignore
    /// row and no <c>paths:</c> row could ever admit, and which names no file to check. Only the
    /// <c>ARG</c> defaults declared in this file are substituted; a source still carrying a
    /// <c>$</c> afterwards fails rather than being dropped, because a source this reader cannot
    /// resolve is an unchecked input and not an absent one.</para>
    /// <para><c>COPY --from=…</c> reads an earlier build stage rather than the context, so it is
    /// skipped: no row anywhere could name it.</para>
    /// </remarks>
    private static string[] ContextCopies()
    {
        string dockerfile = JobFiles.ReadText(JobFiles.DockerfileRelativePath);

        Dictionary<string, string> arguments = [];
        foreach (Match declared in ArgumentDefault().Matches(dockerfile))
        {
            arguments[declared.Groups["name"].Value] = declared.Groups["value"].Value.Trim();
        }

        List<string> sources = [];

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

            sources.AddRange(tokens
                .Where(static token => !token.StartsWith("--", StringComparison.Ordinal))
                .SkipLast(1));
        }

        string[] resolved =
        [
            .. sources.Select(source => arguments.Aggregate(
                source,
                static (text, argument) => text
                    .Replace("${" + argument.Key + "}", argument.Value, StringComparison.Ordinal)
                    .Replace("$" + argument.Key, argument.Value, StringComparison.Ordinal))
                .TrimEnd('/')),
        ];

        resolved.ShouldNotBeEmpty(
            $"{DockerfileRepoPath} copies nothing out of its build context, which for a build rooted "
            + "at the repository means the facts reading this verified nothing about it");

        foreach (string source in resolved)
        {
            source.ShouldNotContain(
                "$",
                Case.Sensitive,
                $"{DockerfileRepoPath} copies '{source}' out of the build context through a build "
                + "argument this reader could not resolve. Whatever it expands to is an unchecked "
                + "input until the argument is declared in this file with a default.");
        }

        return resolved;
    }

    /// <summary>An <c>ARG</c> declaration carrying a default.</summary>
    /// <returns>The matcher.</returns>
    [GeneratedRegex(@"^\s*ARG\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)=(?<value>\S+)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ArgumentDefault();

    /// <summary>A job key: two spaces, a name, a colon, and nothing else on the line.</summary>
    /// <returns>The matcher.</returns>
    [GeneratedRegex(@"^  [A-Za-z0-9_-]+:\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex JobKey();
}
