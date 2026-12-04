namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The image contract of <c>ghcr.io/rendlio/converter-worker</c>, held to the code it carries.
/// </summary>
/// <remarks>
/// <para>The image's own behaviour is asserted where it can only be asserted — inside a running
/// container, by <c>.github/workflows/apps-publish.yml</c>: the uid, PATH resolution, the version
/// line, the writable set and the whole CLI conformance suite against the
/// shipped <c>/opt/rendlio/rendlio</c>. None of that can run here; a unit-test host has no daemon,
/// and a suite that silently skipped when Docker was absent would read as a kept contract.</para>
/// <para>What CAN run here is everything the Dockerfile promises <em>about this project</em>, and
/// those promises are the ones that break quietly. The base image has to match the
/// <c>FrameworkReference</c> in the .csproj; the CLI has to land where <see cref="WorkerSettings"/>
/// looks for it; the swap-day edit (B2-20) has to stay confined to the build stage. Each of those
/// is a two-file agreement, and nothing but a test compares the two files.</para>
/// <para>Same practice as the sibling conformance suite, which reads
/// <c>.github/workflows/apps-ci.yml</c> to hold the real leg's row filter to the traits the suite
/// carries: a hand-kept claim in a file nothing compares against the code it describes is a claim
/// that drifts.</para>
/// </remarks>
public sealed class WorkerImageTests
{
    /// <summary>The published image name. FS-16 §1: internal images are named after the app.</summary>
    private const string ImageName = "ghcr.io/rendlio/converter-worker";

    /// <summary>Where the CLI lives in the image, and the one directory swap day replaces.</summary>
    private const string CliDirectory = "/opt/rendlio";

    /// <summary>
    /// Where the engine's own CLI lives for the duration of the progressive step (CONFORMANCE.md
    /// §5): the binary <c>mode: "diagnose"</c> runs while <c>mode: "convert"</c> is still the stub.
    /// Deliberately not <see cref="CliDirectory"/> and deliberately off PATH — swap day moves the
    /// engine publish into that directory and this one goes away with the second setting.
    /// </summary>
    private const string RealCliDirectory = "/opt/rendlio-real";

    /// <summary>The build stage's output directory for that publish.</summary>
    private const string RealCliOutput = "/out/real-cli";

    /// <summary>The base image family the <c>FrameworkReference</c> below forces.</summary>
    private const string AspNetBase = "mcr.microsoft.com/dotnet/aspnet:";

    /// <summary>The framework the worker host takes instead of a NuGet package.</summary>
    private const string SharedFramework = "Microsoft.AspNetCore.App";

    /// <summary>
    /// Every path uid 10001 can write in the built image: three mode-1777 directories the
    /// <see cref="BaseDistribution"/> base ships and one tmpfs the container runtime mounts. None
    /// of them is this image's doing, and together they are the exact size of the B2-OPEN-2
    /// deviation — which is why the README tabulates them and the publish enumerates them rather
    /// than either one asserting a count.
    /// </summary>
    private static readonly string[] BaseWritablePaths =
        ["/tmp", "/var/tmp", "/run/lock", "/dev/shm"];

    /// <summary>
    /// The distribution those three mode-1777 directories come from, as the README's B2-OPEN-2
    /// paragraph names it and as the publish reads it out of the image. Round 1 of RE-243 said
    /// Debian in four places; neither digest-pinned <c>FROM</c> has ever been Debian.
    /// </summary>
    private const string BaseDistribution = "Ubuntu 24.04";

    /// <summary>
    /// The README section that carries the B2-OPEN-2 deviation record. The base is named twice in
    /// that file — there and in the uid summary ninety lines above it — so an assertion about
    /// the record has to be scoped to the record: a whole-file search is satisfied by the other
    /// copy while this section says something else.
    /// </summary>
    private const string DeviationHeading = "### `[B2-OPEN-2]`";

    /// <summary>
    /// The README section that carries the OTHER of those two namings — the uid summary, which
    /// attributes the same mode-1777 directories to the same base in its own words. Scoped for
    /// the same reason <see cref="DeviationHeading"/> is: an assertion meant for this copy is
    /// satisfied by the record's copy if it searches the whole file, and then neither is held.
    /// </summary>
    private const string OverviewHeading = "## The image";

    /// <summary>
    /// The README section that carries the rebuild recipe and the caveat under it. Scoped like the
    /// two namings above, and sliced by <see cref="SectionWithCode"/> rather than
    /// <see cref="Section"/> because the recipe is a fenced shell block.
    /// </summary>
    private const string RebuildHeading = "### Rebuilding it";

    /// <summary>
    /// The token that identifies the version probe in both files. <c>--entrypoint rendlio</c> makes
    /// docker itself do the PATH lookup, which is what makes that one line a rehearsal of the
    /// worker's own child-process invocation — and it is the only <c>docker run</c> in either file
    /// that asks the CLI anything, every other one going through <c>--entrypoint sh</c>.
    /// </summary>
    private const string VersionProbe = "--entrypoint rendlio";

    /// <summary>
    /// How the publish spells the image it just built. The recipe spells a local <c>:dev</c> tag
    /// instead, which is the one difference between the two lines that is deliberate.
    /// </summary>
    private const string WorkerTagVariable = "\"$WORKER_TAG\"";

    /// <summary>
    /// What that caveat may not say while a project the build stage publishes declares packages.
    /// Each is keyed on the COLLECTIVE subject, which is exactly what made the sentence this
    /// replaces false: the stub CLI really does take none, so a claim about that one publish is
    /// fair and a claim about "its projects", or about the image, is not.
    /// </summary>
    private static readonly string[] ContradictedRestoreClaims =
        ["projects take zero", "projects take no", "is immune"];

    /// <summary>
    /// The README section that says what the rebuild table's two "differs" rows follow from.
    /// Scoped like the three headings above and for the same reason: this file names SourceLink,
    /// the PDB and the MVID in other sections too, and a whole-file search would be satisfied by
    /// those while this paragraph said something else.
    /// </summary>
    private const string DeterminismHeading = "### What \"reproducibly\"";

    /// <summary>
    /// The generator whose emission order is the measured cause of the worker assembly's
    /// irreproducibility, and therefore the input that section has to name. The paragraph is the
    /// task description for RE-413, which owns the chase, so naming the wrong input there does
    /// not cost a sentence — it costs that item's whole first cycle, spent where measurement says
    /// there is nothing to find.
    /// </summary>
    private const string DeterminismCause = "LoggerMessage";

    /// <summary>
    /// The nouns a preceding cardinal turns into a claim about how many sources this project has.
    /// That claim is the one <see cref="DeterminismHeading"/> may not make: the count is free to
    /// move with the next file added, and nothing re-reads the sentence when it does.
    /// </summary>
    private static readonly string[] CountedSourceNouns =
        ["source", "sources", "file", "files"];

    /// <summary>
    /// Cardinals spelled out. Digits need no list; these do, and the sentence this guard was
    /// written for — "embeds all twenty source files into the PDB" — spelled its number.
    /// </summary>
    private static readonly string[] SpelledCardinals =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen",
        "nineteen", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety",
        "hundred", "thousand", "dozen",
    ];

    /// <summary>
    /// The path pattern the licence scan uses to catch a licence file whatever it is named. The
    /// fixed-string half of that scan names the current filename and only it — FS-15 §4: "the probe
    /// list carries the current filename only — there is no legacy probe" — so every other spelling
    /// reaches the gate through this pattern or through nothing.
    /// </summary>
    private const string LicencePathPattern = @"(^|/)[^/]*\.licen[sc]e$";

    /// <summary>
    /// The licence filename the scan looks for, as FS-15 §4 fixes it. One source of truth, because a
    /// rename has to move every copy of it in the workflow at once and this file is what says so.
    /// </summary>
    private const string LicenceFilename = "Rendlio.Sheets.license";

    /// <summary>
    /// The environment variable that carries a licence without being a file. FS-16 §1 forbids both,
    /// and they fail differently — a file in a layer, a variable in the image config.
    /// </summary>
    private const string LicenceVariable = "RENDLIO_LICENSE";

    /// <summary>
    /// The push every run of the publish workflow performs, and what identifies its step. One
    /// constant because two facts locate that step by it — three times between them — and a rename
    /// has to move every copy of the line at once.
    /// </summary>
    private const string ShaPush = "docker push \"$IMAGE:$GITHUB_SHA\"";

    /// <summary>
    /// The tag that MOVES. The commit sha is the immutable handle a revision pins; this is the one
    /// a puller who names no revision follows, and the two ACA jobs beside this one spell theirs
    /// <c>:main</c> because that is what the ops repo's Bicep parameters default to.
    /// </summary>
    private const string MovingTag = "$IMAGE:latest";

    /// <summary>The one ref the moving tag may be re-pointed from.</summary>
    private const string MainRef = "refs/heads/main";

    private static readonly Lazy<string> LazyLaneRoot = new(ResolveLaneRoot);

    [Fact]
    public void Given_the_worker_Dockerfile_When_its_stages_are_read_Then_every_base_is_pinned_by_digest()
    {
        // "Image rebuilds reproducibly" is a promise about a tag that MOVES. mcr republishes 10.0
        // whenever a servicing release lands, so the same commit built a week apart would carry a
        // different runtime — and the difference would show up as a behaviour change nobody could
        // attribute to a diff. The digest is what makes the base an input rather than a variable.
        string[] froms = FromLines(Dockerfile);

        // Self-check: a Dockerfile this test could not parse would make the loop below vacuous.
        froms.Length.ShouldBe(2, string.Join(" | ", froms));

        foreach (string from in froms)
        {
            from.ShouldContain(
                "@sha256:",
                Case.Sensitive,
                $"'{from}' names a floating tag. Pin it: `docker pull <tag>` then "
                + "`docker inspect --format '{{index .RepoDigests 0}}' <tag>`, and record the tag "
                + "beside the digest so the channel being tracked stays readable.");
        }
    }

    [Fact]
    public void Given_the_host_takes_a_FrameworkReference_When_the_final_stage_is_read_Then_its_base_is_the_aspnet_runtime()
    {
        // The two-file agreement that fails at RUN TIME and nowhere earlier. The worker host takes
        // its generic-host libraries from the ASP.NET Core shared framework because Lane B may not
        // add NuGet pins (DEP008, apps/README.md "Dependencies"), so on
        // mcr.microsoft.com/dotnet/runtime:10.0 the image builds clean and every container then
        // dies with "No frameworks were found". Measured, not predicted: swapping the base is what
        // apps-publish.yml's boot smoke exists to catch, and this is the same claim held statically.
        //
        // Keyed off the .csproj rather than asserted flat, so the day the FrameworkReference goes
        // away — the adapters of B2-04b could bring Microsoft.Extensions.Hosting as a package once
        // the policy rows are widened — this test stops demanding a base that is no longer needed.
        string project = File.ReadAllText(
            Path.Combine(
                LaneRoot,
                "src",
                "Rendlio.Playground.Worker",
                "Rendlio.Playground.Worker.csproj"));

        if (!project.Contains(SharedFramework, StringComparison.Ordinal))
        {
            return;
        }

        string final = FromLines(Dockerfile)[^1];

        final.ShouldContain(
            AspNetBase,
            Case.Sensitive,
            $"Rendlio.Playground.Worker.csproj still carries a FrameworkReference on "
            + $"{SharedFramework}, so the image's final stage must be the ASP.NET Core runtime. "
            + $"'{final}' is not. Nothing here serves HTTP — the shared framework is the host "
            + "library, not a web server.");
    }

    [Fact]
    public void Given_the_worker_invokes_the_CLI_by_name_When_the_image_is_read_Then_that_name_resolves_to_the_CLI_directory()
    {
        // FS-16 §5 step 3 runs `rendlio`, not a path: WorkerSettings defaults both CLI settings to
        // the bare name. Three lines have to agree for that to work in the image, and they live in
        // two files — the default here, the COPY destination and the PATH entry there.
        WorkerSettings.DefaultCli.ShouldBe("rendlio");

        string dockerfile = Dockerfile;

        dockerfile.ShouldContain(
            $"COPY --from=build /out/cli/ {CliDirectory}/",
            Case.Sensitive,
            $"the CLI no longer lands in {CliDirectory}/. That path is the swap-day contract: the "
            + "real binary occupies it unchanged, which is what makes the worker's invocation line "
            + "byte-identical against stub and real CLI.");

        dockerfile.ShouldContain(
            $"ENV PATH=\"{CliDirectory}:${{PATH}}\"",
            Case.Sensitive,
            $"{CliDirectory} is no longer on PATH, so `{WorkerSettings.DefaultCli}` would not "
            + "resolve and every job would fail at FS-16 §5 step 3.");
    }

    [Fact]
    public void Given_diagnose_went_real_before_convert_When_the_image_is_read_Then_each_mode_is_pointed_at_its_own_binary()
    {
        // CONFORMANCE.md §5's whole claim about the worker: "no code change in the worker, two
        // config values and an image rebuild". The two config values are the contract, and they are
        // the kind that fails SILENTLY — an ENV whose name the worker does not read, or a path no
        // file occupies, leaves every job running on whichever binary the default happened to
        // resolve to. Nothing in a green suite or a green publish would say so: convert jobs would
        // still work, and diagnose jobs would still work, on the stub, months after the point of
        // the progressive step was to have them on the engine.
        //
        // So: the names against the constants the worker actually reads, and the values against the
        // two directories the stages copy into. The publish asks the other half of the same
        // question — it runs the file PLAY_CLI_DIAGNOSE names and makes it answer FS-10 §3 — which
        // is the half no static read can make.
        // Comments dropped, like every other assertion in this class and for its reason: this file
        // and both lane READMEs quote `PLAY_CLI_CONVERT=/opt/rendlio/rendlio` verbatim in prose, so
        // a guard reading the raw text would one day be satisfied by a comment about the line
        // rather than by the line.
        string dockerfile = Executable(Dockerfile);

        dockerfile.ShouldContain(
            $"COPY --from=build {RealCliOutput}/ {RealCliDirectory}/",
            Case.Sensitive,
            $"the engine CLI no longer lands in {RealCliDirectory}/, which is the directory "
            + $"{WorkerSettings.DiagnoseCliKey} names below. Swap day removes this COPY and moves "
            + $"the publish behind it to {CliDirectory}; until then a diagnose job needs a file at "
            + "that path.");

        foreach ((string key, string binary) in new[]
        {
            (WorkerSettings.ConvertCliKey, $"{CliDirectory}/{WorkerSettings.DefaultCli}"),
            (WorkerSettings.DiagnoseCliKey, $"{RealCliDirectory}/{WorkerSettings.DefaultCli}"),
        })
        {
            dockerfile.ShouldContain(
                $"ENV {key}={binary}",
                Case.Sensitive,
                $"the image does not point {key} at '{binary}'. During the transition the two "
                + "settings name different binaries (CONFORMANCE.md §5) — the stub for convert, "
                + "the engine for diagnose — and neither can be left to its `rendlio` default, "
                + "because a default resolves through PATH and PATH has exactly one of them on it.");
        }

        // And the reason the values are absolute. One name resolving to one binary is what FS-16 §5
        // step 3's bare `rendlio`, the publish's `command -v rendlio` and the path swap day
        // replaces all depend on; a second directory on PATH would make which binary answers depend
        // on the order of two entries nobody reads.
        //
        // Read off the PATH LINES rather than as a prefix of one. `ShouldNotContain("ENV PATH=\"" +
        // RealCliDirectory)` catches the directory only as the FIRST entry, and every realistic way
        // of putting it on PATH puts it second — `ENV PATH="/opt/rendlio:/opt/rendlio-real:${PATH}"`,
        // or a second `ENV PATH` appending it. So does `command -v rendlio` in the publish, which
        // answers with the first match and would go on saying /opt/rendlio/rendlio. Scoping to the
        // line is also what keeps this assertion off the directory's two legitimate occurrences
        // above, which is what the prefix was narrowing for.
        string[] pathLines =
        [
            .. dockerfile
                .Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.StartsWith("ENV PATH", StringComparison.Ordinal)),
        ];

        // Self-check: a Dockerfile with no ENV PATH at all would make the loop below vacuous — and
        // would be a defect in its own right, since /opt/rendlio being on PATH is what makes the
        // worker's bare `rendlio` resolve (asserted above).
        pathLines.ShouldNotBeEmpty(
            "the Dockerfile declares no `ENV PATH`, so nothing was checked about what is on it.");

        foreach (string line in pathLines)
        {
            line.ShouldNotContain(
                RealCliDirectory,
                Case.Sensitive,
                $"{RealCliDirectory} has been put on PATH by '{line}'. It is reachable through "
                + $"{WorkerSettings.DiagnoseCliKey}'s absolute path precisely so that "
                + $"`{WorkerSettings.DefaultCli}` keeps meaning one file — and which of two "
                + "entries answers a bare name is an order nobody reads.");
        }
    }

    [Fact]
    public void Given_the_playground_runs_licence_less_When_the_image_definition_is_read_Then_nothing_in_it_names_licence_material()
    {
        // FS-16 §1: "No licence file is present in the image or environment by design — every
        // playground conversion runs in evaluation watermark mode (FS-15 §9)." apps-publish.yml
        // greps the built filesystem AND every layer, which is the real gate; this one fails on the
        // PR that WRITES the line rather than on the publish that ships it.
        //
        // Comments are dropped, and only they: the header has to be free to say what is absent and
        // why, while a COPY or an ENV naming the same thing is the defect. The same line the engine
        // suite's own workflow assertions draw (FamilyContractSpineTests).
        foreach ((string what, string text) in new[]
        {
            ("the worker Dockerfile", Dockerfile),
            ("the conformance Dockerfile", ConformanceDockerfile),
        })
        {
            string executable = Executable(text);

            executable.ShouldNotContain(
                "RENDLIO_LICENSE",
                Case.Insensitive,
                $"{what} wires RENDLIO_LICENSE. The playground is licence-less by design, and a "
                + "licence reaching the engine would make every playground conversion silently "
                + "misrepresent the product.");

            executable.ShouldNotContain(
                ".license",
                Case.Insensitive,
                $"{what} names a licence file.");
        }
    }

    [Fact]
    public void Given_swap_day_replaces_one_binary_When_the_stages_are_read_Then_only_the_build_stage_knows_about_the_stub()
    {
        // B2-20's whole promise, from the bootstrap README §3: "Change the worker Dockerfile's build
        // stage to copy the real CLI publish output instead of building apps/stub-cli. Nothing else
        // in the image or the worker host changes." A final stage that referred to the stub — by
        // name, by path, or by a tag — would make that a two-place edit, and the second place is
        // the one that gets forgotten.
        string dockerfile = Dockerfile;
        string[] froms = FromLines(dockerfile);
        int finalStage = dockerfile.IndexOf(froms[^1], StringComparison.Ordinal);

        // Self-check: a final stage this test could not locate would make the assertion vacuous.
        finalStage.ShouldBeGreaterThan(0);

        string buildStage = Executable(dockerfile[..finalStage]);
        string finalStageText = Executable(dockerfile[finalStage..]);

        buildStage.ShouldContain(
            "apps/stub-cli",
            Case.Sensitive,
            "the build stage no longer builds the stub. If this is swap day, delete this assertion "
            + "in the same commit that points the stage at the real CLI.");

        finalStageText.ShouldNotContain(
            "stub",
            Case.Insensitive,
            "the image's final stage names the stub. Swap day is meant to be a one-stage diff.");
    }

    [Fact]
    public void Given_the_conformance_image_When_it_is_read_Then_it_points_the_suite_at_the_shipped_binary()
    {
        // CONFORMANCE.md's header: CI runs the suite "always at least against the binary baked into
        // the current worker image". The value is what makes that literal — an absolute in-image
        // path, not a rebuild of the same sources, so a COPY that started picking up something else
        // would be caught by apps-publish.yml's SHA-256 comparison rather than hidden by a green run.
        string conformance = ConformanceDockerfile;

        conformance.ShouldContain(
            $"COPY --from=worker-image {CliDirectory}/ {CliDirectory}/",
            Case.Sensitive,
            "the conformance image no longer lifts the worker image's own CLI directory.");

        conformance.ShouldContain(
            $"ENV CLI_UNDER_TEST={CliDirectory}/{WorkerSettings.DefaultCli}",
            Case.Sensitive,
            "the suite is no longer pointed at the in-image path.");

        conformance.ShouldContain(
            "ENV CLI_UNDER_TEST_KIND=stub",
            Case.Sensitive,
            "CLI_UNDER_TEST_KIND no longer says `stub`, so the stub-only rows would skip and "
            + "RealLegGaps would report a contract nothing checked. At swap day this becomes "
            + "`real` in the same commit that changes the build stage.");
    }

    [Fact]
    public void Given_the_publish_workflow_When_it_is_read_Then_it_pushes_to_GHCR_with_no_credential_of_its_own()
    {
        // SECRETS-INVENTORY §2: the built-in GITHUB_TOKEN and nothing else. The failure this
        // prevents is not a broken build — it is a workflow that quietly acquires a cloud identity
        // in the engine repo, where deploys are Rendlio/ops' job and its own identities'.
        string workflow = Executable(PublishWorkflow);

        workflow.ShouldContain(
            ImageName,
            Case.Sensitive,
            $"the publish workflow no longer names {ImageName}. Internal images are named after "
            + "the app (FS-16 §1); the product image is ghcr.io/rendlio/sheets.");

        workflow.ShouldContain(
            "packages: write",
            Case.Sensitive,
            "the GHCR push has no permission to write packages, so it would fail with a 403 that "
            + "reads like a missing secret.");

        foreach (string forbidden in new[] { "azure/login", "AZURE_", "client-secret" })
        {
            workflow.ShouldNotContain(
                forbidden,
                Case.Insensitive,
                $"the publish workflow wires '{forbidden}'. No Azure login belongs in the engine "
                + "repo's CI — deploys run from Rendlio/ops through its own identities.");
        }
    }

    [Fact]
    public void Given_the_publish_workflow_When_it_is_read_Then_the_conformance_run_and_the_licence_scan_both_gate_the_push()
    {
        // The acceptance criteria of this image, as an ordering: a push that happened before the
        // gates would publish an artefact nothing had checked. Line order is the assertion because
        // GitHub runs steps in file order and there is no other declaration of the sequence.
        //
        // Comments are dropped first, and that is not tidiness: over the raw text a commented-out
        // `docker push`, or a documentation copy of it in a header, satisfies every index below
        // while the real push sits somewhere else entirely.
        string workflow = Executable(PublishWorkflow);

        int conformance = workflow.IndexOf("docker run --name conformance", StringComparison.Ordinal);
        int scan = workflow.IndexOf("docker save \"$WORKER_TAG\"", StringComparison.Ordinal);
        int push = workflow.IndexOf(ShaPush, StringComparison.Ordinal);

        conformance.ShouldBeGreaterThan(0, "the workflow no longer runs the conformance suite.");
        scan.ShouldBeGreaterThan(0, "the workflow no longer scans the image's layers.");
        push.ShouldBeGreaterThan(0, "the workflow no longer pushes the image.");

        push.ShouldBeGreaterThan(
            conformance,
            "the push now happens before the conformance suite runs, so a red suite would ship.");

        push.ShouldBeGreaterThan(
            scan,
            "the push now happens before the licence scan, so a licence-bearing layer would ship.");

        // Both spellings, because they fail differently: a file in a layer, and a variable in the
        // config. FS-16 §1 forbids each, and the acceptance criterion names both by name.
        foreach (string spelling in new[] { LicenceFilename, LicenceVariable })
        {
            workflow.ShouldContain(
                spelling,
                Case.Sensitive,
                $"the licence scan no longer looks for '{spelling}'.");
        }

        // Ordering is necessary and not sufficient. A gate that annotates instead of failing, or a
        // push that runs whatever happened before it, ships exactly the image this test exists to
        // stop — with every index above still green.
        string[] steps = Steps(workflow);

        // Self-check: a workflow this test could not split into steps would make the rest vacuous.
        steps.Length.ShouldBeGreaterThan(8, string.Join(" | ", steps.Select(FirstLine)));

        foreach (string step in steps)
        {
            step.ShouldNotContain(
                "continue-on-error",
                Case.Insensitive,
                $"'{FirstLine(step)}' carries continue-on-error. Every step in this workflow is "
                + "either a gate or the push it protects, and a gate that only annotates is not a "
                + "gate — the push would run anyway.");
        }

        string pushStep = steps.Single(step => step.Contains(ShaPush, StringComparison.Ordinal));

        foreach (string line in pushStep.Split('\n').Select(text => text.TrimStart()))
        {
            line.ShouldNotStartWith(
                "if:",
                Case.Sensitive,
                "the push step carries a step-level `if:`. `if: always()` — or anything else that "
                + "survives a failed step — is how a red gate publishes an image while every "
                + "ordering assertion above stays green. GitHub's default, no `if:` at all, is the "
                + "one that means \"only when everything before me passed\".");
        }
    }

    [Fact]
    public void Given_the_infrastructure_defaults_to_the_moving_tag_When_the_push_is_read_Then_only_main_re_points_it()
    {
        // The commit sha is pushed on every run of this workflow, and that includes an operator's
        // `workflow_dispatch` from a branch — which this workflow accepts. `:latest` is what a
        // puller who names no revision gets, so a dispatch from a branch must not re-point it: the
        // step's own comment says exactly that, and nothing compared that sentence against the code
        // under it. The guard is INSIDE the step rather than an `if:` on it, for the reason the
        // fact above gives — an `if:` there is how a red gate publishes anyway.
        //
        // Comments are dropped first, and that is not tidiness: inside a `run:` block a shell
        // comment is text like any other, so a commented-out guard line left above an unguarded
        // `docker tag` satisfies the comparison below while the step it describes has no guard.
        //
        // The twin of this fact holds the two ACA images to the same shape (`ApiImageTests`,
        // `JobImagePublishTests`), with `:main` in place of `:latest` because that is the tag the
        // ops repo's `apiImage`/`cleanupImage` parameters default to.
        string[] steps = Steps(Executable(PublishWorkflow));
        string push = steps.Single(step => step.Contains(ShaPush, StringComparison.Ordinal));

        int guard = push.IndexOf(MainRef, StringComparison.Ordinal);
        int moving = push.IndexOf(MovingTag, StringComparison.Ordinal);

        guard.ShouldBeGreaterThanOrEqualTo(0, $"the push step no longer tests the ref against {MainRef}.");
        moving.ShouldBeGreaterThanOrEqualTo(0, $"the push step no longer pushes {MovingTag}.");
        moving.ShouldBeGreaterThan(
            guard,
            $"{MovingTag} is tagged or pushed before the step decides whether this run is on main, "
            + "so a workflow_dispatch from a branch would re-point the tag a puller who names no "
            + "revision follows.");
    }

    [Fact]
    public void Given_the_fixed_strings_name_one_filename_When_the_licence_scan_is_read_Then_the_path_pattern_covers_both_surfaces()
    {
        // The scan's fixed strings name the current licence filename and nothing else, because
        // FS-15 §4 gives the probe list the current filename only: "there is no legacy probe,
        // because no licence has ever been minted under an earlier name". That is the right list to
        // PROBE with and the wrong list to SCAN AN IMAGE with — a licence saved under any other
        // name (a sibling engine's filename, a customer's own, a spelling this product retired) is
        // licence material in exactly the FS-16 §1 sense, and the fixed strings walk past it.
        //
        // LicencePathPattern is what catches those, and it has to catch them on BOTH surfaces. The
        // step's own comment says the two answer different questions: `docker export` is the truth
        // about what a running container can see, and the layer walk is where a file added in one
        // step and deleted in a later one still lives. A pattern present on one surface only leaves
        // the other asking the narrower question, and nothing in the step would say so.
        string step = Steps(Executable(PublishWorkflow))
            .Single(block => block.Contains("$scan/fs.tar", StringComparison.Ordinal));

        int layers = step.IndexOf("docker save \"$WORKER_TAG\"", StringComparison.Ordinal);
        layers.ShouldBeGreaterThan(
            0,
            "the licence step no longer saves the image, so it has no layer surface to scan — and "
            + "the split below would otherwise measure the filesystem half twice and pass.");

        foreach ((string Surface, string Half) surface in new[]
        {
            (Surface: "the flattened filesystem (docker export)", Half: step[..layers]),
            (Surface: "every layer blob (docker save)", Half: step[layers..]),
        })
        {
            surface.Half.ShouldContain(
                LicencePathPattern,
                Case.Sensitive,
                $"the licence scan no longer path-matches {surface.Surface}. The fixed strings it "
                + "keeps name one filename, so without this pattern a licence file under any other "
                + "name ships — silently, with this step still green.");
        }
    }

    [Fact]
    public void Given_a_licence_is_a_file_or_a_variable_When_the_scan_is_read_Then_both_spellings_are_grepped_on_both_surfaces()
    {
        // The fact above holds the PATH pattern to both surfaces; this one holds the FIXED STRINGS
        // to them, and it is deliberately not the whole-step search the ordering fact uses. The
        // step names each spelling twice, once per surface, so a search over the whole text is
        // satisfied by either copy while the other surface has quietly stopped looking. That is not
        // a hypothetical: a rename has to edit both occurrences, and until this fact existed
        // nothing compared them — a typo in either one left the image's primary licence detector
        // off on that surface with every assertion in this file still green.
        //
        // `-F` with `-e` is what picks the two out: fixed-string, multi-operand. The image-config
        // scan further down is `-F` with a single operand and looks for the variable alone, which
        // is correct — a filename cannot be baked into a config the way a variable can — so it is
        // not one of the two and must not be counted as one.
        string step = Steps(Executable(PublishWorkflow))
            .Single(block => block.Contains("$scan/fs.tar", StringComparison.Ordinal));

        string[] fixedScans =
            [.. step.Split('\n')
                .Select(line => line.Trim())
                .Where(line =>
                    line.Contains("grep", StringComparison.Ordinal)
                    && line.Contains("-F", StringComparison.Ordinal)
                    && line.Contains("-e", StringComparison.Ordinal))];

        fixedScans.Length.ShouldBe(
            2,
            "the licence scan no longer greps fixed strings on exactly two surfaces. One is the "
            + "flattened filesystem and one is the layer walk, and losing either leaves a whole "
            + $"class of licence-bearing image unexamined. Found: {string.Join(" | ", fixedScans)}");

        foreach (string scan in fixedScans)
        {
            foreach (string spelling in new[] { LicenceFilename, LicenceVariable })
            {
                scan.ShouldContain(
                    spelling,
                    Case.Sensitive,
                    $"a fixed-string licence scan stopped naming '{spelling}'. Both spellings "
                    + "belong on both surfaces; the one that kept it does not cover the one that "
                    + $"did not. The scan reads: {scan}");
            }
        }

        // And one on EACH surface, not two on the same one: the count above is satisfied by a
        // layer walk that grew a second grep while the filesystem scan lost its own.
        int layers = step.IndexOf("docker save \"$WORKER_TAG\"", StringComparison.Ordinal);
        layers.ShouldBeGreaterThan(0, "the licence step no longer saves the image.");

        string flattened = step[..layers];
        fixedScans
            .Count(scan => flattened.Contains(scan, StringComparison.Ordinal))
            .ShouldBe(
                1,
                "the two fixed-string scans are no longer one per surface. Exactly one belongs "
                + "before the image is saved (the flattened filesystem) and one after it (the "
                + "layer walk).");
    }

    [Fact]
    public void Given_the_deviation_record_names_a_writable_set_When_the_publish_is_read_Then_it_enumerates_that_set_inside_the_image()
    {
        // The B2-OPEN-2 write-up is a deliverable of RE-243, and it is the document a
        // future engineer reads at ACA Sandboxes (PLAY-12, M5) to decide what readOnlyRootFilesystem
        // still buys. A round-1 review found it claiming one writable path where the built image had
        // four — a claim no gate measured, in a lane whose standard two sections above is "measured".
        // So the workflow reads the set out of the image and compares it, and this test holds the
        // README and that comparison to each other: the two cannot drift apart silently again.
        string publish = Executable(PublishWorkflow);
        string readme = File.ReadAllText(Path.Combine(LaneRoot, "README.md"));

        publish.ShouldContain(
            "find / -xdev -type d -writable",
            Case.Sensitive,
            "the publish no longer ENUMERATES the image's writable directories, so the README's "
            + "[B2-OPEN-2] table is prose again and the next base bump outdates it in silence.");

        publish.ShouldContain(
            "--read-only",
            Case.Sensitive,
            "the publish no longer rehearses the missing control. `docker run --read-only` IS "
            + "readOnlyRootFilesystem at the OCI level, and booting the host under it is the one "
            + "claim the deviation record cannot make without running it: that closing B2-OPEN-2 is "
            + "a revision setting and not a rework.");

        // Three of those four paths are the BASE's, not this image's, so the record is only usable
        // if it says which base — and the enumeration above names none. It does not silently take
        // a swap either: measured on aspnet:9.0-bookworm-slim under this same USER 10001, the three
        // 1777 directories are identical in mode and owner, but the walk returns nine paths — the
        // six extras being /usr/share/dotnet/shared/Microsoft.AspNetCore.App and its version
        // directory, and /usr/share/man/man{1,5,7,8}: group-writable there, drwxr-xr-x on noble,
        // and reachable because the uid runs with gid=0. So a re-pin reds the enumeration as six
        // unexpected /usr/share entries, whose obvious answer is to widen the expected list while
        // the README goes on naming the old base. Reading /etc/os-release names the cause instead,
        // which is why the publish does it and why the README's name for the base is held here.
        //
        // Sliced, not searched whole: the uid summary above the deviation record names the base too,
        // and a whole-file search is satisfied by that copy while the record itself says Debian —
        // which is not hypothetical. It is the finding RE-243 was sent back for.
        string deviation = Section(readme, DeviationHeading);

        // Self-check: the slice has to STOP at the next heading. One that ran to the end of the file
        // would be everything below this heading, and the assertion under it a whole-file search
        // over most of the README again — which is the hole this scoping closes.
        deviation.Length.ShouldBeLessThan(
            readme.Length - readme.IndexOf(DeviationHeading, StringComparison.Ordinal),
            $"nothing follows '{DeviationHeading}', so the slice is the rest of the README rather "
            + "than the section, and the assertion below is not scoped to anything.");

        deviation.ShouldContain(
            BaseDistribution,
            Case.Sensitive,
            $"the README's [B2-OPEN-2] section no longer names {BaseDistribution} as the base the "
            + "mode-1777 directories come from. The section is what a PLAY-12 reader consults to "
            + "decide what readOnlyRootFilesystem still buys, and a set attributed to the wrong "
            + "base is looked up against the wrong image.");

        // The command, not the path: the step's own error message names /etc/os-release as well, so
        // a probe rewritten to `echo "ubuntu 24.04"` — comparing a constant with itself, reading
        // nothing out of any image — satisfies a search for the bare path.
        publish.ShouldContain(
            ". /etc/os-release; echo",
            Case.Sensitive,
            "the publish no longer READS the base out of the image. Without that read, "
            + $"'{BaseDistribution}' in the README is prose again: a re-pin reds the enumeration as "
            + "unexpected /usr/share paths, which invites widening the expected list rather than "
            + "re-measuring the base the record names.");

        // ...and compares what it read against the base this file and the README name. ID is
        // lower-case by the os-release spec, so the machine-readable spelling of the name above is
        // its lower-case form; when the two disagree, the publish is asserting a base no document
        // claims.
        publish.ShouldContain(
            $"!= \"{BaseDistribution.ToLowerInvariant()}\"",
            Case.Sensitive,
            $"the publish no longer compares what it read against '{BaseDistribution}', which is "
            + "the base the README's [B2-OPEN-2] section names.");

        foreach (string path in BaseWritablePaths)
        {
            readme.ShouldContain(
                path,
                Case.Sensitive,
                $"the README no longer names {path}, which uid 10001 can write in the built image. "
                + "The deviation's size is the whole of what B2-OPEN-2 documents.");

            publish.ShouldContain(
                path,
                Case.Sensitive,
                $"the publish no longer expects or probes {path}, so the README names a path "
                + "nothing measures.");
        }
    }

    [Fact]
    public void Given_ACA_exposes_no_securityContext_When_the_lane_README_is_read_Then_the_B2_OPEN_2_deviation_is_written_down()
    {
        // FS-16 §5 asks for readOnlyRootFilesystem and Azure Container Apps offers no way to set
        // it, so the image enforces a non-root uid instead. A deviation from an FS is only a
        // deviation while it is written down; undocumented, it is indistinguishable from an
        // oversight, and the next person to read §5 has no way to tell which one they found.
        string readme = File.ReadAllText(Path.Combine(LaneRoot, "README.md"));

        readme.ShouldContain("B2-OPEN-2", Case.Sensitive);
        readme.ShouldContain("readOnlyRootFilesystem", Case.Sensitive);

        Executable(Dockerfile).ShouldContain(
            "USER 10001",
            Case.Sensitive,
            "the image no longer declares a non-root uid, which is the whole of the B2-OPEN-2 "
            + "fallback the README documents.");
    }

    [Fact]
    public void Given_the_README_names_the_base_in_two_places_When_each_is_read_Then_neither_can_drift_from_the_other()
    {
        // The deviation record's naming of the base is held — scoped to its section, and to the
        // publish that reads /etc/os-release out of the image. The uid summary ninety lines above
        // it makes the SAME attribution in its own words, and nothing held that one: measured,
        // rewriting that sentence alone to "Debian 12 base" left all fifteen facts of this class
        // green. A README that names two different bases in two paragraphs is the same defect
        // RE-243 was already sent back for once, moved one section up — and the reader who meets
        // the wrong copy first has no way to know it is the wrong one.
        string readme = File.ReadAllText(Path.Combine(LaneRoot, "README.md"));
        string overview = Section(readme, OverviewHeading);

        // Self-check, and the point of slicing at all: this assertion is about the copy the
        // deviation record does NOT carry, so the slice has to STOP before the record. One that
        // ran on into it would be satisfied by the naming that is already held, and this test
        // would pass while the sentence it exists for said something else.
        //
        // Checked by position rather than by searching the slice for the record's heading: Section
        // stops at the first line beginning with '#', so no slice it returns can ever contain a
        // heading, and an assertion that the heading is absent could never fail. Where the slice
        // ENDS can. A missing record heading lands here too — IndexOf returns -1, and no end
        // position is below that.
        int overviewStart = readme.IndexOf(OverviewHeading, StringComparison.Ordinal);
        int recordStart = readme.IndexOf(DeviationHeading, StringComparison.Ordinal);

        (overviewStart + overview.Length).ShouldBeLessThan(
            recordStart,
            $"the '{OverviewHeading}' slice does not end before '{DeviationHeading}', so the "
            + "assertion below is satisfied by the naming that section already holds rather than "
            + "by the uid summary this test exists for.");

        overview.ShouldContain(
            BaseDistribution,
            Case.Sensitive,
            $"the README's '{OverviewHeading}' section no longer names {BaseDistribution} as the "
            + "base whose mode-1777 directories uid 10001 can write, while the [B2-OPEN-2] record "
            + "below still does. Both describe one image, so one of them is now wrong and nothing "
            + "in the file says which.");
    }

    [Fact]
    public void Given_the_build_stage_copies_repo_root_files_When_the_publish_filter_is_read_Then_each_of_them_triggers_a_rebuild()
    {
        // apps-publish.yml runs on `push` to main behind a `paths:` filter whose only wildcard is
        // `apps/**` — and the build stage copies four files from the repo ROOT, outside it. A build
        // input the filter does not name is an input whose change ships nothing: main moves, the
        // workflow never runs, and the registry keeps serving an image built from the previous
        // Directory.Build.props. Nothing else compares the two lists, and there is no red anywhere
        // to notice it by; the image is simply older than the commit that should have rebuilt it.
        string[] sources = CopySources(Dockerfile);

        // Self-check, deliberately a LOWER bound: an added COPY is the case this test exists to
        // catch, so an exact count would fail first and with the wrong message.
        sources.Length.ShouldBeGreaterThan(3, string.Join(" | ", sources));

        string[] filter = PathFilter();
        filter.Length.ShouldBeGreaterThan(2, string.Join(" | ", filter));

        foreach (string source in sources)
        {
            filter.Any(entry => Covers(entry, source)).ShouldBeTrue(
                $"the build stage copies '{source}', which no `paths:` entry of apps-publish.yml "
                + "selects — changing that file would move main without rebuilding the image. "
                + $"The filter is: {string.Join(" | ", filter)}");
        }
    }

    [Fact]
    public void Given_the_build_context_is_the_repo_root_When_the_ignore_file_is_read_Then_it_excludes_nothing_the_Dockerfile_copies()
    {
        // Dockerfile.dockerignore is what keeps a developer's bin/ and obj/ trees — full of
        // host-absolute paths — out of the build stage, and it is a repo-root exclusion list living
        // beside a Dockerfile that copies repo-root paths. The two are edited for different reasons
        // and nothing compares them.
        //
        // The break is loud when it happens (the build stops at the COPY) but it happens in
        // apps-publish.yml, which runs ON PUSH TO MAIN: a red main and no published image,
        // discovered after the merge that caused it. The plausible edit is a tidy-up — `src/` and
        // `tests/` are anchored at the context root today, and turning either into `**/src/` would
        // take apps/converter-worker/src/ with it.
        string[] patterns = IgnorePatterns(IgnoreFile);
        patterns.Length.ShouldBeGreaterThan(4, string.Join(" | ", patterns));

        foreach (string source in CopySources(Dockerfile))
        {
            string? excluded = Excluded(patterns, source);

            excluded.ShouldBeNull(
                $"'{excluded}' keeps '{source}' out of the build context, and the Dockerfile "
                + "copies it — `docker build` stops there. Mind the anchoring: a pattern without "
                + "`**` is relative to the context root, so `src/` excludes the repo's own src/ "
                + "only, while `**/src/` would also exclude this lane's.");
        }
    }

    [Fact]
    public void Given_a_published_project_references_a_sibling_When_the_build_stage_is_read_Then_the_copy_set_names_that_directory_too()
    {
        // A COPY set enumerates directories; a ProjectReference reaches out of one. Nothing made
        // the two agree, and RE-249 is what that cost: it gave the worker a reference into
        // apps/playground-telemetry — the FS-16 §9 metric contract — while the build stage named
        // only the directories of the projects it publishes. `dotnet publish` then fails AT THE
        // COMPILER, and that is the whole reason the message below names codes: restore prints
        // `Skipping project "…" because it was not found.` and SUCCEEDS — locked mode included,
        // since it validates package ids and not project ones — then MSBuild reports the dangling
        // reference as `warning MSB9008`, drops it, and the build stops on `CS0234`/`CS0246` for
        // every type that project provided. One warning followed by a wall of ordinary compile
        // errors reads as "someone broke the worker's source", which is the wrong conclusion and
        // the one the real output invites. Measured on the SDK the Dockerfile pins.
        //
        // Silent to every gate that runs on a developer box, which is why this is a test and not a
        // note in the Dockerfile. `dotnet build`, this suite and the whole apps lane are green
        // either way, because the directory is missing from the image's BUILD CONTEXT and not from
        // the tree MSBuild reads — so the two files drift apart in a diff that touches neither of
        // them, written by someone working on a third lane. It surfaces in apps-publish.yml, which
        // runs ON PUSH TO MAIN: a red main and no published image, discovered after the merge that
        // caused it.
        string[] projects = PublishedProjects(Dockerfile);

        // Self-check, a LOWER bound like the paths:-filter test's: a third publish is a change this
        // test should survive rather than fail on.
        projects.Length.ShouldBeGreaterThan(1, string.Join(" | ", projects));

        string[] sources = CopySources(Dockerfile);
        sources.Length.ShouldBeGreaterThan(3, string.Join(" | ", sources));

        string[] closure = ProjectClosure(projects);

        // The premise, stated the way the restore caveat's is: this test does work only while
        // something the build stage publishes reaches outside its own directory. If that stops
        // being true the COPY set may name the published directories alone, and this line is the
        // notice to re-read the build stage rather than to delete the guard.
        closure.Length.ShouldBeGreaterThan(
            projects.Length,
            "nothing the build stage publishes declares a ProjectReference any more, so the COPY "
            + "set has nothing left to disagree with and this test is holding nothing: "
            + string.Join(" | ", closure));

        foreach (string project in closure)
        {
            sources.Any(source => Carries(source, project)).ShouldBeTrue(
                $"'{project}' is in the ProjectReference closure of what the build stage "
                + "publishes, and no COPY line puts it in the build context. Restore skips it and "
                + "still succeeds; MSBuild then reports `warning MSB9008`, drops the reference, "
                + "and the compiler fails with `CS0234`/`CS0246` on every type it provided. Copy "
                + "the directory holding it, and its lock file with it, before the publish that "
                + $"needs it. The COPY set is: {string.Join(" | ", sources)}");
        }

        // AND THE OTHER WAY A PROJECT REACHES OUT OF ITS OWN DIRECTORY, which the closure above
        // cannot see: a FILE include. `src/Rendlio.Layout` embeds `..\..\spec\icons\cf-icons.json`
        // because FS-04 §5.10 makes that file the normative artefact and a copy under src/ would be
        // a second one — so the engine publish needs a path that is neither a project nor under any
        // project's cone. Measured when the third publish was added: with `COPY src/` alone and
        // `spec/` on the ignore list, `docker build` stops at
        // `CSC : error CS1566: Error reading resource 'Rendlio.Layout.cf-icons.json' -- 'Could not
        // find a part of the path '/src/spec/icons/cf-icons.json''`. Every fact in this class was
        // green over that, because every one of them reasons about projects.
        //
        // Silent to the same three gates the ProjectReference fact names, and worse than a dangling
        // reference in one respect: restore does not even warn. It is a compile error in a project
        // nobody edited, blamed on whoever last touched the Dockerfile.
        //
        // THERE ARE FOUR OF THEM NOW, and the two RE-1154 added to `src/Rendlio.Cli` are why this
        // derivation reads wildcards instead of dropping them (RE-1255). One is a plain path —
        // `../../schemas/regional-profile.v1.schema.json`, FS-10 §2's schema — and it failed the
        // image build exactly as cf-icons.json once did, on main, with nothing before the merge to
        // catch it. The other is `../../spec/regional-profiles/*.json`, FS-02 §16.4's presets, and
        // it is the case this fact was BLIND to twice over: the glob was skipped here, and a glob
        // whose directory is absent from the build context matches nothing rather than failing, so
        // the compiler says nothing either. The image would have published a CLI whose preset
        // catalogue is empty. A guard that sees only the loud half of a class is the half that
        // teaches everyone the class is handled.
        //
        // THE FOURTH IS RE-1176's, and it is what settles that no count written here is a closed
        // set. `src/Rendlio.Recalc` embeds `..\..\spec\recalc-profile-v1.yaml`, FS-11 §6's
        // published promise, and `src/Rendlio.Engine` references that project — so the build
        // stage's publish reaches it through two hops rather than one, which is why a reader of
        // the Dockerfile's own COPY set did not see it coming. Plain, so the loud half again, and
        // it landed on main exactly as the schema had: six consecutive landing pushes built no
        // converter-worker at all before RE-1357 copied it in, this fact red beside each of them.
        string[] foreign = ForeignFileIncludes(closure);

        // Its own premise, in the shape the ProjectReference half above already uses — and this
        // derivation needs one more than that one does, because it can empty itself without any
        // build input moving. `FileIncludes` is line-based: it takes lines opening with the item
        // element and reads `Include="` from that same line. All four of the out-of-cone includes
        // — the ones the message below names, in Rendlio.Layout.csproj, Rendlio.Cli.csproj and
        // Rendlio.Recalc.csproj — are written the same way, `Include` on the element's own line and
        // `LogicalName` wrapped beneath it — so wrapping `Include` too, the tidy-up an item already
        // spanning two lines invites, takes whichever one it is out of this derivation's reach.
        //
        // At the strength it has NOW rather than the one it had when there was a single include:
        // emptying the set takes all FOUR reformatted, and only then does the line below fire.
        // Reformat ONE and `foreign` still holds three, the loop still runs, and the include that
        // left is held by nothing — a premise asserting non-emptiness cannot see a set that merely
        // got smaller. That narrowing is the live hazard; the empty set is only its loudest end.
        //
        // And nothing else covers the gap, though other assertions do name the path:
        // Fs04FixtureWiringTests holds FS-04's OPEN-15 prose over spec/icons/cf-icons.json,
        // RepoPaths and CfIconAssetTests read the committed asset, and AppsTriggerCoverageTests
        // carries it as the census row for the coupling this derivation creates. Each is about the
        // FILE, not about the image. And the census one is why the MESSAGE below spells the path
        // out rather than gesturing at it: that census scans apps/**/*.cs for QUOTED repository
        // paths — a path in a COMMENT is prose to it, deliberately, so this paragraph does not
        // answer for it — and it holds a declared row to being named by some file OTHER than its
        // own table, which leaves this message the only site in the apps/ tree that answers the
        // row. Reword it without the literal and a suite two lanes away reds, reporting a trigger
        // row nothing in the tree points at any more.
        foreign.ShouldNotBeEmpty(
            "nothing the build stage publishes includes a file from outside its own directory any "
            + "more, so the loop below is holding nothing. src/Rendlio.Layout embeds "
            + "spec/icons/cf-icons.json (FS-04 §5.10 makes that file the normative artefact), "
            + "which is the include this was written for; src/Rendlio.Cli has since added two of "
            + "its own under spec/ and schemas/, and src/Rendlio.Recalc a fourth under spec/ — "
            + "FS-11 §6's recalc profile, named here in prose rather than as a literal, because "
            + "the census that reads this file's quoted paths would then want a trigger row for "
            + "it. If they moved, or if EVERY `Include` was reformatted onto a second line, this "
            + "is the notice to re-read the build stage's COPY set rather than to delete the "
            + "guard.");

        foreach (string include in foreign)
        {
            sources.Any(source => Carries(source, include)).ShouldBeTrue(
                $"'{include}' is included by a project the build stage publishes, from outside "
                + "that project's own directory — as itself, or as the directory a wildcard "
                + "include globs — and no COPY line puts it in the build context. Restore says "
                + "nothing. A plain include then fails the compiler with `CS1566` in a project the "
                + "diff did not touch; a WILDCARD one fails nothing at all and publishes that "
                + "resource set EMPTY, which is the worse half of the same break. Copy the "
                + "directory holding it — and if the ignore file excludes an ancestor, re-include "
                + "it there with a `!` line, which is a pattern this suite's reader understands. "
                + $"The COPY set is: {string.Join(" | ", sources)}");
        }
    }

    [Theory]
    // The two live out-of-cone includes RE-1255 measured, in the spelling each project file uses.
    [InlineData("../../spec/regional-profiles/*.json", "../../spec/regional-profiles")]
    [InlineData("../../schemas/regional-profile.v1.schema.json", "../../schemas/regional-profile.v1.schema.json")]
    // Backslashes, because src/Rendlio.Layout writes its include that way and a reader that splits
    // on one separator resolves that one against the wrong directory on a Linux runner.
    [InlineData(@"..\..\spec\icons\cf-icons.json", @"..\..\spec\icons\cf-icons.json")]
    [InlineData(@"..\..\spec\icons\*.json", "../../spec/icons")]
    // `?` is a wildcard too, and an intermediate wildcard asks for the directory above it.
    [InlineData("../../spec/icons/cf-icon?.json", "../../spec/icons")]
    [InlineData("../../spec/*/cf-icons.json", "../../spec")]
    // The branch nothing in this repo exercises, and the one the in-cone filter is written for.
    [InlineData("*.json", "")]
    [InlineData("**/*.cs", "")]
    public void Given_an_include_wildcards_When_its_wildcard_free_ancestor_is_taken_Then_it_names_the_directory_the_context_owes(
        string include,
        string expected)
    {
        // ForeignFileIncludes asks this of every include before resolving it, and the answer decides
        // what the build stage's COPY set is held to. Three of these rows are spellings a live
        // project file uses as it stands — the two above and Rendlio.Layout.csproj's backslashed
        // one. The fourth live include, Rendlio.Recalc.csproj's recalc profile, is row three's
        // shape exactly — backslashed and wildcard-free, so it resolves to itself — and what earns
        // a row here is a SHAPE the resolver has not been asked before, not an include. The rest
        // are not live, and the last two are the reason this is a Theory rather than
        // a reading of the live project files: `*.json` beside a project file truncates to the
        // EMPTY string, which resolves back to the project's own directory, and it is only the
        // caller's equality clause that then drops it as in-cone. The empty string is the input that
        // makes that clause necessary, so it is pinned here rather than left to the day an include
        // first spells it.
        WildcardFreeAncestor(include).ShouldBe(
            expected,
            $"'{include}' should ask the build context for '{expected}'.");
    }

    [Fact]
    public void Given_an_include_truncates_to_nothing_When_it_is_resolved_Then_only_equality_can_see_it_is_in_cone()
    {
        // The premise the in-cone filter rests on, and the half of it that is platform-sensitive
        // (DEVELOPMENT §6 row 2): an include truncating to "" resolves to the project's own
        // directory EXACTLY — no trailing separator — so `StartsWith(directory + separator)` cannot
        // see it and the equality clause beside it is load-bearing rather than defensive. Whether
        // the two strings are even comparable is a BCL question this composes rather than argues:
        // ForeignFileIncludes combines a forward-slashed repo-relative project path onto RepoRoot,
        // which leaves mixed separators on Windows, and it is `Path.GetDirectoryName` normalising
        // them that makes the comparison hold. Measured on both platforms — this assembly runs
        // under the Linux leg too.
        //
        // What this does NOT do is catch the equality clause being deleted: no include in this repo
        // wildcards its first segment, so `foreign` is unchanged either way today. It pins the
        // reason the clause is there, so that a reader who finds it redundant has the measurement
        // instead of the argument.
        //
        // The project path below is a STAND-IN, and names nothing on disk: this fact composes and
        // compares strings and opens no file, so all that carries meaning is the shape —
        // forward-slashed segments, so that the combine leaves a separator to normalise. Do not
        // "helpfully" spell it as a real engine project.
        string absolute = Path.Combine(RepoRoot, "a-directory/a-project/a-project.csproj");
        string directory = Path.GetDirectoryName(absolute).ShouldNotBeNull();

        string resolved = Path.GetFullPath(
            Path.Combine(directory, WildcardFreeAncestor("*.json").Replace('\\', Path.DirectorySeparatorChar)));

        // ONE assertion, and the only one there is to make. `StartsWith(directory + separator)`
        // asked of `resolved` is false BY LENGTH the moment these two strings are equal — every
        // input, both platforms — so spelling it out beneath an equality that has already thrown
        // would be an assertion that cannot fail, advertising a tripwire welded shut. The
        // notification it would promise is delivered here instead: the one way the StartsWith half
        // could ever start seeing this case is the combine leaving a trailing separator, and that
        // reddens this line.
        resolved.ShouldBe(
            directory,
            "a first-segment wildcard resolves to the project's own directory EXACTLY — no trailing "
            + "separator — which is what makes the equality half of ForeignFileIncludes' in-cone "
            + "filter load-bearing and its StartsWith half blind to this case. If this ever "
            + "resolves to that directory PLUS a separator, StartsWith covers it and the equality "
            + "clause may be dropped; anything else, and the filter wants re-reading before this "
            + "line is changed.");
    }

    [Fact]
    public void Given_the_build_stage_publishes_by_repo_relative_path_When_its_copy_destinations_are_read_Then_none_of_them_moves_a_source()
    {
        // Naming the directory is only half of putting a project where the publish can find it:
        // `COPY <src>... <dest>` also says WHERE, and the two publish lines name their projects by
        // repo-relative path while every ProjectReference between them resolves relatively. A
        // destination that does not put a source back at its own path leaves the file in the
        // context and the build broken anyway — measured on this Dockerfile, the failure is the
        // one the fact above describes, to the line: `Skipping project "…" because it was not
        // found.` twice, restore SUCCEEDS, `warning MSB9008`, then `CS0234` and `CS0246`, exit 1.
        // So the sibling fact and this one fail the same build for different reasons, and only
        // together do they cover `COPY`.
        //
        // Not a stray edit to guard against, either: this file's own header calls the
        // repo-relative layout "the one deliberate departure from the bootstrap README §2 sketch
        // (it publishes from a flat `/s/stub-cli/`)". The flat form is written down, in the
        // document this image was built from, as the thing a reader may believe belongs here — and
        // swap day (B2-20) edits exactly these lines. Silent to every gate on a developer box for
        // the reason the sibling fact gives: the tree MSBuild reads is fine, only the build
        // CONTEXT is wrong, so it surfaces in apps-publish.yml on push to main.
        (string[] Sources, string Destination)[] copies = ContextCopies(Dockerfile);

        // Self-check, a LOWER bound like the sibling fact's: a sixth COPY is a change this test
        // should survive rather than fail on.
        copies.Length.ShouldBeGreaterThan(
            3,
            string.Join(" | ", copies.Select(copy => copy.Destination)));

        // One WORKDIR governs the whole stage, so every relative destination below is read against
        // the same root and the comparison is between repo-relative paths on both sides.
        foreach ((string[] sources, string destination) in copies)
        {
            string landing = ContextRelative(destination);

            foreach (string source in sources)
            {
                string absolute = Path.Combine(RepoRoot, source);
                string[] accepted;

                if (Directory.Exists(absolute))
                {
                    // A trailing-slash directory source spills its CONTENTS into the destination,
                    // so the destination is where that directory itself has to be.
                    accepted = [source];
                }
                else if (File.Exists(absolute))
                {
                    // A file lands AT the destination, or inside it when the destination names a
                    // directory — so a file accepts its own path and the path of the directory
                    // holding it. `COPY global.json … ./` is the second form.
                    accepted = [source, Holding(source)];
                }
                else
                {
                    throw new FileNotFoundException(
                        $"the build stage copies '{source}', which is neither a file nor a "
                        + "directory in this repo, so `docker build` stops on that COPY before "
                        + "anything this test is about can matter.",
                        absolute);
                }

                accepted.ShouldContain(
                    landing,
                    $"`COPY {source} {destination}` puts it at '{landing}' in the build context "
                    + $"rather than back at '{source}'. The publish lines name their projects by "
                    + "repo-relative path and the ProjectReferences between them resolve "
                    + "relatively, so a moved source builds nothing: restore prints `Skipping "
                    + "project \"…\" because it was not found.` and still SUCCEEDS, MSBuild "
                    + "reports `warning MSB9008` and drops the reference, and the compiler fails "
                    + "with `CS0234`/`CS0246`. The flat layout of the bootstrap README §2 sketch "
                    + "is the one this Dockerfile deliberately departs from — see its header.");
            }
        }
    }

    [Fact]
    public void Given_both_Dockerfiles_pin_a_base_When_their_stages_are_read_Then_the_pins_are_digests_and_the_shared_one_agrees()
    {
        // The worker image's own pins are asserted above; this is the conformance image's — the SDK
        // that compiles the suite gating the push — plus the agreement between the two files, which
        // is the half neither can state alone. Both name mcr.microsoft.com/dotnet/sdk:10.0, and
        // refreshing one digest without the other leaves the gate on a toolchain nobody chose while
        // both files still look pinned. README.md's refresh recipe is one procedure for exactly
        // this reason.
        Dictionary<string, string> pins = new(StringComparer.Ordinal);
        int compared = 0;

        foreach ((string what, string text) in new[]
        {
            ("the worker Dockerfile", Dockerfile),
            ("the conformance Dockerfile", ConformanceDockerfile),
        })
        {
            foreach (string from in FromLines(text))
            {
                string reference = from.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1];

                // `FROM ${WORKER_IMAGE}` is the image under test, handed in by the publish. It is
                // pinned by being the image just built — not by a digest this file could carry.
                if (reference.StartsWith("${", StringComparison.Ordinal))
                {
                    continue;
                }

                reference.ShouldContain(
                    "@sha256:",
                    Case.Sensitive,
                    $"{what} names the floating tag '{reference}'.");

                string[] halves = reference.Split('@');

                if (pins.TryGetValue(halves[0], out string? already))
                {
                    compared++;
                    halves[1].ShouldBe(
                        already,
                        $"{what} pins {halves[0]} at {halves[1]} while the other file pins the same "
                        + $"tag at {already}. Refresh both in one commit, with the recipe under "
                        + "README.md \"Rebuilding it\" — a gate compiled by a different SDK than "
                        + "the image it gates is a gate nobody chose.");
                }
                else
                {
                    pins[halves[0]] = halves[1];
                }
            }
        }

        // Self-check: the comparison above only happens for a tag BOTH files name. Without this the
        // test would stay green across two files that had drifted onto different SDK channels,
        // which is the drift it exists to notice.
        compared.ShouldBe(
            1,
            "the two Dockerfiles no longer share a base tag, so no pin was compared: "
            + string.Join(" | ", pins.Select(pin => $"{pin.Key}@{pin.Value}")));
    }

    [Fact]
    public void Given_the_suite_writes_its_results_in_the_container_When_the_publish_collects_them_Then_it_reads_that_directory()
    {
        // Three links across two files, and every break silent. The `--results-directory` is in the
        // conformance Dockerfile; the workflow's `docker cp` names that path and swallows its own
        // failure (`|| true`); the upload step names the local destination. Change any one and
        // apps-publish still goes green with nothing to show for the run it just gated — and the
        // run whose evidence matters is the FAILING one, on main, on a runner that is already gone.
        string resultsDirectory = EntrypointOperand(ConformanceDockerfile, "--results-directory");

        resultsDirectory.ShouldStartWith(
            "/",
            Case.Sensitive,
            "the conformance ENTRYPOINT no longer passes an absolute --results-directory, so where "
            + "the trx lands depends on the WORKDIR of whoever runs the image.");

        string publish = Executable(PublishWorkflow);

        publish.ShouldContain(
            $"docker cp conformance:{resultsDirectory}/.",
            Case.Sensitive,
            $"the suite writes its results to '{resultsDirectory}' inside the container and the "
            + "publish copies them out of somewhere else. That `docker cp` ends in `|| true`, so "
            + "the run stays green and the artifact is empty.");

        string destination = publish
            .Split('\n')
            .Select(line => line.Trim())
            .Single(line => line.StartsWith("docker cp conformance:", StringComparison.Ordinal))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)[3]
            .TrimEnd('/');

        publish.ShouldContain(
            $"path: {destination}",
            Case.Sensitive,
            $"the results are copied to '{destination}' on the runner and the upload step "
            + "publishes a different path, so the artifact would be empty.");
    }

    [Fact]
    public void Given_the_conformance_image_copies_the_repo_whole_When_its_ignore_file_is_read_Then_what_the_suite_reads_is_kept()
    {
        // `COPY . .` in Dockerfile.conformance is not laziness: the suite walks up for rendlio.sln
        // and then reads the report schema, CONFORMANCE.md and apps-ci.yml, which its own header
        // says. Its ignore file is therefore deliberately much shorter than the worker image's —
        // and the two sit one directory apart, which is what makes copying a line from the long
        // list into the short one an easy edit. `.github/` is excluded from the worker's context
        // and READ by the suite here; `spec/` and `schemas/` are the same shape. A row that loses
        // its input fails inside apps-publish.yml: on main, after the merge.
        string[] patterns = IgnorePatterns(ConformanceIgnoreFile);
        patterns.Length.ShouldBeGreaterThan(2, string.Join(" | ", patterns));

        foreach (string read in new[]
        {
            "rendlio.sln",
            "schemas/compat-report.v1.schema.json",
            "apps/cli-conformance/CONFORMANCE.md",
            ".github/workflows/apps-ci.yml",
        })
        {
            // Self-check: a path the suite reads that is not in the tree would make the row below
            // vacuous — and would be worth knowing for its own sake.
            File.Exists(Path.Combine(RepoRoot, read)).ShouldBeTrue(
                $"'{read}' is not in the repo, so nothing was checked about it.");

            string? excluded = Excluded(patterns, read);

            excluded.ShouldBeNull(
                $"'{excluded}' keeps '{read}' out of the conformance build context, and the suite "
                + "reads it (see Dockerfile.conformance's `COPY . .` comment).");
        }
    }

    [Fact]
    public void Given_a_published_project_declares_packages_When_the_rebuild_caveat_is_read_Then_it_does_not_tell_the_reader_otherwise()
    {
        // The caveat under the recipe is a claim about what the build stage downloads, and RE-358
        // changed the answer underneath it: the worker project took nothing when that paragraph
        // was written and takes two packages now. Nothing compared the two, so the caveat told a
        // developer who had just met NU1301 that the image was immune and the fault had to be
        // theirs — while this same README's §Dependencies heading, four hundred lines above, named
        // the two packages. One file, two incompatible statements, and no red anywhere; the same
        // defect the base-name pair above is held against, one section further down.
        string readme = File.ReadAllText(Path.Combine(LaneRoot, "README.md"));
        string recipe = SectionWithCode(readme, RebuildHeading);

        // Self-check, and the reason the slice is SectionWithCode's rather than Section's: the
        // recipe is a fenced shell block whose comment lines begin with '#', and Section stops at
        // the first line that does. Measured, Section's slice of this heading is three lines — the
        // heading, a blank and a fence marker — and every assertion below would have run on that.
        recipe.Length.ShouldBeGreaterThan(
            Section(readme, RebuildHeading).Length,
            $"the '{RebuildHeading}' slice is no longer than a fence-blind one, so the recipe is "
            + "not inside it and nothing below is scoped to the paragraph it is written for.");

        // Upper bound, held by position for the reason the base-name pair states: a slice that ran
        // on past its own section would be satisfied by prose that belongs to another one.
        int recipeStart = readme.IndexOf(RebuildHeading, StringComparison.Ordinal);
        int recordStart = readme.IndexOf(DeviationHeading, StringComparison.Ordinal);

        (recipeStart + recipe.Length).ShouldBeLessThan(
            recordStart,
            $"the '{RebuildHeading}' slice does not end before '{DeviationHeading}', so it spans "
            + "sections and nothing below is an assertion about the recipe's own caveat.");

        string[] projects = PublishedProjects(Dockerfile);

        // Self-check, deliberately a LOWER bound, the same way the paths:-filter test uses one: a
        // third publish is a change this test should survive rather than fail on.
        projects.Length.ShouldBeGreaterThan(1, string.Join(" | ", projects));

        int restoring = 0;

        foreach (string project in projects)
        {
            if (PackageReferenceCount(Path.Combine(RepoRoot, project)) == 0)
            {
                continue;
            }

            restoring++;

            recipe.ShouldContain(
                Path.GetFileNameWithoutExtension(project),
                Case.Sensitive,
                $"the build stage publishes '{project}', which declares packages and therefore "
                + "restores, and the caveat does not name it. A reader who meets NU1301 there has "
                + "nothing in this section pointing at the stage that went to the network.");
        }

        // Premise and self-check in one: the claims below are forbidden BECAUSE a published
        // project restores. If that stops being true they become sayable again, and this line is
        // the notice to revisit the paragraph rather than to delete the guard.
        restoring.ShouldBeGreaterThan(
            0,
            "no project the build stage publishes declares a PackageReference any more, so the "
            + $"'{RebuildHeading}' caveat may say so again and this test now asserts the wrong "
            + "thing.");

        foreach (string claim in ContradictedRestoreClaims)
        {
            recipe.ShouldNotContain(
                claim,
                Case.Insensitive,
                $"the '{RebuildHeading}' caveat says '{claim}' while {restoring} of the "
                + $"{projects.Length} projects the build stage publishes declare packages and do "
                + "restore. That sentence sends a developer who has just met NU1301 looking for a "
                + "fault in the Dockerfile, and §Dependencies above already contradicts it.");
        }
    }

    [Fact]
    public void Given_the_same_claim_was_written_in_two_files_When_every_lane_document_is_read_Then_none_of_them_makes_it_again()
    {
        // The sentence RE-243 corrected was written TWICE — in README.md's rebuild caveat, and in
        // the Dockerfile comment that explains why RestoreLockedMode is passed — and the correction
        // rightly changed both. The assertion above holds one of the two, and only inside one
        // section. Measured: reverting the Dockerfile's copy to "(Both projects take zero packages
        // today; the assertion is what keeps that true.)", or leaving the caveat alone and writing
        // the same sentence one heading further down under §"What 'reproducibly' does and does not
        // mean here", leaves every other fact in this class green. Either way the reader who meets
        // NU1301 is told the image is immune, which is what the correction was for.
        //
        // That is the base-name pair's defect a third time — a claim held where it happened to be
        // written rather than wherever it can be written — so this fact is scoped to the lane's
        // documents WHOLE and takes no view on which of them says it. It is deliberately weaker
        // than the assertion above and deliberately wider: that one also requires the caveat to
        // NAME the project that restores, which is the advice a reader needs; this one only refuses
        // the contradiction, everywhere it can appear.
        string[] documents = Directory.GetFiles(LaneRoot);

        // Self-check. Enumerating the directory is what makes this fact cover a lane document that
        // does not exist yet, and it is also what could silently stop covering the two that do: an
        // enumeration that came back short would pass every assertion below by reading nothing.
        string[] names = [.. documents.Select(document => Path.GetFileName(document))];

        foreach (string required in new[] { "README.md", "Dockerfile" })
        {
            names.ShouldContain(
                required,
                $"'{required}' is not among the {names.Length} files this fact enumerates "
                + $"({string.Join(", ", names)}), so the document RE-243 corrected the claim in is "
                + "not held by anything here.");
        }

        int restoring = PublishedProjects(Dockerfile)
            .Count(project => PackageReferenceCount(Path.Combine(RepoRoot, project)) > 0);

        // The premise, stated for the same reason the assertion above states it: these sentences
        // are forbidden BECAUSE a project the build stage publishes restores. If that stops being
        // true they are sayable again, and this line is the notice to re-read the paragraphs rather
        // than to delete the guard.
        restoring.ShouldBeGreaterThan(
            0,
            "no project the build stage publishes declares a PackageReference any more, so the "
            + "lane's documents may say so again and this test now asserts the wrong thing.");

        foreach (string document in documents)
        {
            string text = Read(document);

            foreach (string claim in ContradictedRestoreClaims)
            {
                text.ShouldNotContain(
                    claim,
                    Case.Insensitive,
                    $"'{Path.GetFileName(document)}' says '{claim}' while {restoring} of the "
                    + "projects the build stage publishes declare packages and do restore. Behind "
                    + "an intercepting proxy that sentence sends the reader looking for a fault in "
                    + "the Dockerfile instead of at their own certificate store — and §Dependencies "
                    + "in the README already contradicts it.");
            }
        }
    }

    [Fact]
    public void Given_the_recipe_quotes_the_publish_version_probe_When_both_are_read_Then_they_type_the_same_command()
    {
        // The recipe's second line is introduced as "What CI then asks of it, in order, before
        // anything is pushed" — a verbatim quotation of a command in apps-publish.yml, and the
        // usual two-file agreement with nothing comparing the two files. Measured: RE-642 moved the
        // publish onto FS-10 §1's product segment (`sheets version`) and this copy kept the bare
        // verb, so the line made two false claims at once — not what CI asks, and not a command the
        // shipped binary answers — with the whole lane green. A reader following the recipe by hand
        // gets exit 3 and no way to tell whether the image or the documentation is wrong.
        //
        // What is asserted is the command *after the image reference*: the reference itself
        // differs on purpose (a local `:dev` tag here, `$WORKER_TAG` there), and everything after
        // it is what the binary is actually asked, which is the half that has to agree.
        string readme = File.ReadAllText(Path.Combine(LaneRoot, "README.md"));
        string recipe = SectionWithCode(readme, RebuildHeading);

        // Self-check, for the reason the caveat's own slice states it: Section stops at the first
        // line beginning with '#', the recipe is a fenced block full of shell comments, and a
        // fence-blind slice of this heading is three lines that contain no docker command at all.
        recipe.Length.ShouldBeGreaterThan(
            Section(readme, RebuildHeading).Length,
            $"the '{RebuildHeading}' slice is no longer than a fence-blind one, so the recipe is "
            + "not inside it and the quotation below is not being read.");

        string documented = SingleCommand(
            recipe,
            VersionProbe,
            $"the '{RebuildHeading}' recipe in apps/converter-worker/README.md");
        string executed = SingleCommand(
            PublishWorkflow,
            VersionProbe,
            ".github/workflows/apps-publish.yml");

        string documentedCommand = CommandAfter(documented, $"{ImageName}:dev");
        string executedCommand = CommandAfter(executed, WorkerTagVariable);

        // Self-check on both extractions: two empty strings compare equal, and a line whose shape
        // changed under the parser would report agreement by having read nothing off either side.
        executedCommand.ShouldNotBeEmpty(
            $"nothing follows {WorkerTagVariable} in the publish's version probe: {executed}");
        documentedCommand.ShouldNotBeEmpty(
            $"nothing follows the image reference in the recipe's version probe: {documented}");

        documentedCommand.ShouldBe(
            executedCommand,
            $"the recipe says CI asks the image for '{documentedCommand}' and apps-publish.yml asks "
            + $"it for '{executedCommand}'. One of them is not what the shipped binary answers, and "
            + "the recipe is what a developer types by hand when the publish has already failed.");
    }

    [Fact]
    public void Given_the_determinism_paragraph_describes_another_task_When_it_is_read_Then_it_names_the_varying_input_and_counts_no_sources()
    {
        // This paragraph is the whole of what RE-413, which owns the irreproducibility, reads
        // before it starts, and it was wrong in both halves at once: it said the PDB "embeds all
        // twenty source files", which is not the document count, not the tracked-source count and
        // not the embedded count — and it named SourceLink and EmbedUntrackedSources as the cause,
        // which the measurement printed two sentences later already refuted. A task description nothing
        // compares against the build it describes sends its reader to the wrong place, and the two
        // ways it did so are the two this fact holds.
        //
        // The count half is held as a SHAPE rather than as a number, deliberately. Asserting the
        // paragraph says "28" would be the same defect one turn later: the right statement about
        // an embedded set is WHICH documents are in it, and any count of this project's sources
        // goes stale the moment a file is added. So the rule is that the section states no such
        // count at all, while the source tree underneath it stays free to move.
        string readme = File.ReadAllText(Path.Combine(LaneRoot, "README.md"));
        string section = SectionWithCode(readme, DeterminismHeading);

        // Upper bound, held by position for the reason the base-name pair states: a slice that ran
        // on past its own section would be satisfied by prose belonging to another one. Sliced by
        // SectionWithCode rather than Section because the repro this section now carries is a
        // fenced block — the same reason the rebuild caveat is.
        int start = readme.IndexOf(DeterminismHeading, StringComparison.Ordinal);
        int next = readme.IndexOf(DeviationHeading, StringComparison.Ordinal);

        (start + section.Length).ShouldBeLessThan(
            next,
            $"the '{DeterminismHeading}' slice does not end before '{DeviationHeading}', so it "
            + "spans sections and nothing below is an assertion about the determinism paragraph.");

        // The premise. The generator this paragraph names runs BECAUSE these sources declare
        // partial methods for it; if none of them does, it is no longer an input to this build and
        // the cause has to be re-measured — this line is the notice to do that rather than to
        // delete the guard. bin/ and obj/ are dropped because a built tree puts the generator's
        // own output under them, and counting that as a source would read the effect as the cause.
        string[] sources =
            [.. Directory
                .GetFiles(Path.Combine(LaneRoot, "src"), "*.cs", SearchOption.AllDirectories)
                .Where(source => !Generated(source))];

        int declaring = sources.Count(source =>
            File.ReadAllText(source).Contains("[LoggerMessage", StringComparison.Ordinal));

        declaring.ShouldBeGreaterThan(
            0,
            $"none of the {sources.Length} sources under 'src/' declares a [LoggerMessage] partial "
            + "method any more, so the generator this section names is no longer an input to the "
            + "build and its cause needs re-measuring. Re-measure it; do not delete this guard.");

        // Which input varies, positively. It doubles as the slice's lower bound: a section read
        // short — a renamed heading, a heading inserted above the paragraph — fails here rather
        // than passing everything below by reading nothing.
        section.ShouldContain(
            DeterminismCause,
            Case.Sensitive,
            $"the '{DeterminismHeading}' section does not name '{DeterminismCause}' while "
            + $"{declaring} of this project's {sources.Length} sources declare one. The section is "
            + "RE-413's task description, and one that does not name the varying input sends it "
            + "back to SourceLink, where the measurement recorded here says there is nothing.");

        // How many there are, negatively.
        string? counted = CountedSourceClaim(section);

        counted.ShouldBeNull(
            $"the '{DeterminismHeading}' section says '{counted}'. There are {sources.Length} "
            + "sources under 'src/' today and the next commit may add one; nothing re-reads this "
            + "sentence when it does, which is exactly how 'all twenty source files' outlived "
            + "being true. Name which input varies, not how many there are.");
    }

    /// <summary><c>apps/converter-worker/</c>.</summary>
    private static string LaneRoot => LazyLaneRoot.Value;

    /// <summary>The repo root — two directories above <see cref="LaneRoot"/>.</summary>
    private static string RepoRoot => Path.GetFullPath(Path.Combine(LaneRoot, "..", ".."));

    private static string Dockerfile => Read(Path.Combine(LaneRoot, "Dockerfile"));

    private static string ConformanceDockerfile =>
        Read(Path.Combine(LaneRoot, "Dockerfile.conformance"));

    private static string PublishWorkflow =>
        Read(Path.Combine(RepoRoot, ".github", "workflows", "apps-publish.yml"));

    private static string IgnoreFile => Read(Path.Combine(LaneRoot, "Dockerfile.dockerignore"));

    private static string ConformanceIgnoreFile =>
        Read(Path.Combine(LaneRoot, "Dockerfile.conformance.dockerignore"));

    /// <summary>Reads a file the image contract is spread across.</summary>
    /// <param name="path">Its absolute path.</param>
    /// <returns>The text, with line endings left alone.</returns>
    /// <exception cref="FileNotFoundException">The file is not committed.</exception>
    private static string Read(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"'{path}' is missing. The image contract is spread across the Dockerfiles, the "
                + "publish workflow and this project's own settings; a missing half is a contract "
                + "with nothing on the other side of it.",
                path);
        }

        return File.ReadAllText(path);
    }

    /// <summary>Every <c>FROM</c> line, in file order.</summary>
    /// <param name="dockerfile">The Dockerfile's text.</param>
    /// <returns>The lines, trimmed.</returns>
    private static string[] FromLines(string dockerfile) =>
        [
            .. dockerfile
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("FROM ", StringComparison.Ordinal)),
        ];

    /// <summary>
    /// The workflow's steps, one string each — a step being everything from its <c>- name:</c> or
    /// <c>- uses:</c> line up to the next one.
    /// </summary>
    /// <param name="workflow">The workflow's text.</param>
    /// <returns>The blocks, in file order. Whatever precedes the first step is not one.</returns>
    private static string[] Steps(string workflow)
    {
        string[] lines = workflow.Split('\n');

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

    /// <summary>Names a step in an assertion message.</summary>
    /// <param name="step">A block from <see cref="Steps"/>.</param>
    /// <returns>Its first line, trimmed.</returns>
    private static string FirstLine(string step) =>
        step.Split('\n')[0].Trim();

    /// <summary>
    /// The one executable line of a text that carries a token, comments excluded.
    /// </summary>
    /// <param name="text">A workflow, or a section of a Markdown document.</param>
    /// <param name="token">What identifies the line.</param>
    /// <param name="where">The file or section, for the message when there is not exactly one.</param>
    /// <returns>The line, trimmed.</returns>
    /// <remarks>
    /// Exactly one, because both halves of the failure matter: none means the line this assertion
    /// is about has been renamed out from under it, and two means the assertion would be reading
    /// one of them and saying nothing about the other. The comment filter is
    /// <see cref="Executable"/>'s — the publish explains this probe in a comment directly above it,
    /// and prose that names a command is not the command.
    /// </remarks>
    private static string SingleCommand(string text, string token, string where) =>
        Executable(text)
            .Split('\n')
            .Where(line => line.Contains(token, StringComparison.Ordinal))
            .Select(line => line.Trim())
            .ToArray()
            .ShouldHaveSingleItem(
                $"{where} should carry exactly one command containing '{token}'.");

    /// <summary>
    /// What a <c>docker run</c> line asks of the container: everything after the image reference,
    /// up to the shell syntax that ends the command.
    /// </summary>
    /// <param name="line">The command line.</param>
    /// <param name="image">How that line spells the image.</param>
    /// <returns>The arguments, single-spaced.</returns>
    /// <exception cref="InvalidOperationException">The line does not name that image.</exception>
    /// <remarks>
    /// A redirection, the close of a command substitution and a line continuation all belong to the
    /// shell rather than to the container, so they stop the read: the publish wraps this probe in
    /// <c>$( … 2>&amp;1)</c> and the README does not, and that difference is not a disagreement
    /// about what the binary is asked.
    /// </remarks>
    private static string CommandAfter(string line, string image)
    {
        int at = line.IndexOf(image, StringComparison.Ordinal);

        if (at < 0)
        {
            throw new InvalidOperationException(
                $"'{line}' does not name the image as '{image}', so what it asks of the container "
                + "cannot be read off it.");
        }

        return string.Join(
            ' ',
            line[(at + image.Length)..]
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .TakeWhile(token =>
                    !token.Contains('>', StringComparison.Ordinal)
                    && !token.StartsWith(')')
                    && token != "\\"));
    }

    /// <summary>
    /// The text with whole-line comments removed, so a header may name what it forbids.
    /// </summary>
    /// <param name="text">A Dockerfile or a workflow.</param>
    /// <returns>The executable lines, newline-joined.</returns>
    private static string Executable(string text) =>
        string.Join(
            '\n',
            text.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));

    /// <summary>
    /// One section of a Markdown document: the heading line, and everything under it up to the next
    /// heading. Scoping an assertion to the section that makes a claim is what stops a second copy
    /// of the same words elsewhere in the file from satisfying it.
    /// </summary>
    /// <param name="markdown">The document's text.</param>
    /// <param name="heading">The start of the heading line, its <c>#</c>s included.</param>
    /// <returns>The section, heading line included.</returns>
    /// <exception cref="InvalidOperationException">No line starts with that heading.</exception>
    private static string Section(string markdown, string heading)
    {
        string[] lines = markdown.Split('\n');
        int start = Array.FindIndex(lines, line => line.StartsWith(heading, StringComparison.Ordinal));

        if (start < 0)
        {
            throw new InvalidOperationException(
                $"'{heading}' is not a heading in this document. It scopes an assertion to the "
                + "section under it, and a renamed heading would move that assertion silently onto "
                + "whatever text happens to follow.");
        }

        int end = Array.FindIndex(lines, start + 1, line => line.StartsWith('#'));

        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    /// <summary>
    /// The slice <see cref="Section"/> takes, for a section whose body contains a fenced code
    /// block. <see cref="Section"/> ends at the first line beginning with <c>#</c>, and a shell
    /// comment inside a fence begins with one — so on a section like the rebuild recipe it stops
    /// three lines in, and an assertion scoped that way is left holding a heading and a fence
    /// marker. Fenced lines are skipped here; everything else is <see cref="Section"/>'s rule.
    /// </summary>
    /// <param name="markdown">The document's text.</param>
    /// <param name="heading">The start of the heading line, its <c>#</c>s included.</param>
    /// <returns>The section, heading line included, its fenced blocks whole.</returns>
    /// <exception cref="InvalidOperationException">No line starts with that heading.</exception>
    private static string SectionWithCode(string markdown, string heading)
    {
        string[] lines = markdown.Split('\n');
        int start = Array.FindIndex(lines, line => line.StartsWith(heading, StringComparison.Ordinal));

        if (start < 0)
        {
            throw new InvalidOperationException(
                $"'{heading}' is not a heading in this document. It scopes an assertion to the "
                + "section under it, and a renamed heading would move that assertion silently onto "
                + "whatever text happens to follow.");
        }

        int end = lines.Length;
        bool fenced = false;

        for (int i = start + 1; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
            }
            else if (!fenced && lines[i].StartsWith('#'))
            {
                end = i;
                break;
            }
        }

        return string.Join('\n', lines[start..end]);
    }

    /// <summary>
    /// The build-context paths a Dockerfile copies: every <c>COPY</c> source except those taken
    /// from an earlier stage, which are that stage's output and not the context's.
    /// </summary>
    /// <param name="dockerfile">The Dockerfile's text.</param>
    /// <returns>The sources, trailing slash removed, in file order.</returns>
    private static string[] CopySources(string dockerfile) =>
        [
            .. Executable(dockerfile)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("COPY ", StringComparison.Ordinal))
                .Where(line => !line.Contains("--from=", StringComparison.Ordinal))
                .SelectMany(line =>
                {
                    // `COPY <src>... <dest>`: every operand but the last is a source.
                    string[] operands = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    return operands[1..^1];
                })
                .Select(source => source.TrimEnd('/')),
        ];

    /// <summary>Whether a <c>COPY</c> source puts a context-relative path in the build context.</summary>
    /// <param name="source">One entry from <see cref="CopySources"/>, with no trailing slash.</param>
    /// <param name="path">A repo-relative path, <c>/</c>-separated.</param>
    /// <returns><see langword="true"/> when that copy carries it.</returns>
    private static bool Carries(string source, string path) =>
        string.Equals(source, path, StringComparison.Ordinal)
        || path.StartsWith(source + "/", StringComparison.Ordinal);

    /// <summary>
    /// Every context <c>COPY</c> in a Dockerfile kept whole — the same lines
    /// <see cref="CopySources"/> reads, with the destination still attached.
    /// </summary>
    /// <param name="dockerfile">The Dockerfile's text.</param>
    /// <returns>One entry per line, sources trailing-slash-trimmed, in file order.</returns>
    private static (string[] Sources, string Destination)[] ContextCopies(string dockerfile) =>
        [
            .. Executable(dockerfile)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("COPY ", StringComparison.Ordinal))
                .Where(line => !line.Contains("--from=", StringComparison.Ordinal))
                .Select(line =>
                {
                    // `COPY <src>... <dest>`: every operand but the last is a source, which is the
                    // split CopySources makes too — this one keeps the other side of it.
                    string[] operands = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    string[] sources =
                        [.. operands[1..^1].Select(source => source.TrimEnd('/'))];

                    return (Sources: sources, Destination: operands[^1]);
                }),
        ];

    /// <summary>
    /// A <c>COPY</c> destination as a context-relative path — the leading <c>./</c> and the
    /// trailing <c>/</c> the build stage writes them with, removed.
    /// </summary>
    /// <param name="destination">The last operand of a <c>COPY</c> line.</param>
    /// <returns>The path, <c>/</c>-separated, empty for the context root.</returns>
    private static string ContextRelative(string destination) =>
        (destination.StartsWith("./", StringComparison.Ordinal) ? destination[2..] : destination)
            .TrimEnd('/');

    /// <summary>The directory holding a context-relative path.</summary>
    /// <param name="path">A context-relative, <c>/</c>-separated path.</param>
    /// <returns>Its directory, empty when the path sits at the context root.</returns>
    private static string Holding(string path)
    {
        int slash = path.LastIndexOf('/');

        return slash < 0 ? string.Empty : path[..slash];
    }

    /// <summary>
    /// The project files the build stage publishes — the "its projects" that any claim about what
    /// this image downloads is a claim about.
    /// </summary>
    /// <param name="dockerfile">The Dockerfile's text.</param>
    /// <returns>The repo-relative paths, in file order.</returns>
    private static string[] PublishedProjects(string dockerfile) =>
        [
            .. Executable(dockerfile)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("RUN dotnet publish ", StringComparison.Ordinal))

                // `RUN dotnet publish <project> …`: the fourth token, whatever follows it.
                .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[3]),
        ];

    /// <summary>
    /// Every project the build stage needs in its context: the ones it publishes, and everything
    /// their <c>ProjectReference</c>s reach, transitively.
    /// </summary>
    /// <param name="published">Repo-relative paths, as <see cref="PublishedProjects"/> returns them.</param>
    /// <returns>The closure, repo-relative and <c>/</c>-separated, the published projects first.</returns>
    /// <exception cref="FileNotFoundException">A reference resolves to a path that is not there.</exception>
    private static string[] ProjectClosure(string[] published)
    {
        List<string> closure = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        Queue<string> pending = new(published);

        while (pending.Count > 0)
        {
            string project = pending.Dequeue();

            if (!seen.Add(project))
            {
                continue;
            }

            closure.Add(project);

            string absolute = Path.Combine(RepoRoot, project);
            string directory = Path.GetDirectoryName(absolute)
                ?? throw new InvalidOperationException($"'{project}' names no directory.");

            foreach (string include in ProjectReferenceIncludes(Read(absolute)))
            {
                // A .csproj spells these Windows-style and the suite runs on both platforms; a
                // COPY source is repo-relative with forward slashes, so the closure is too.
                string resolved = Path.GetFullPath(
                    Path.Combine(directory, include.Replace('\\', Path.DirectorySeparatorChar)));

                pending.Enqueue(
                    Path.GetRelativePath(RepoRoot, resolved)
                        .Replace(Path.DirectorySeparatorChar, '/'));
            }
        }

        return [.. closure];
    }

    /// <summary>
    /// Every FILE a set of projects includes from outside its own directory — the build inputs a
    /// <c>ProjectReference</c> closure cannot find.
    /// </summary>
    /// <param name="projects">Repo-relative project paths, as <see cref="ProjectClosure"/> returns them.</param>
    /// <returns>The paths, repo-relative and <c>/</c>-separated, deduplicated and ordered.</returns>
    /// <remarks>
    /// <para>Only the ones that LEAVE the project's directory: an include under the project's own
    /// cone travels with the directory the COPY set already names, and every project has dozens of
    /// them. The item types are the ones that carry a path into the compiler or the output —
    /// <c>EmbeddedResource</c>, <c>Content</c>, <c>None</c>, <c>Compile</c>.</para>
    /// <para><strong>A wildcard include is read down to its directory, not skipped</strong>, and
    /// that is the correction RE-1255 paid for. This used to drop any include carrying a
    /// <c>*</c> — "this repo has none reaching outside a cone", which src/Rendlio.Cli stopped
    /// being true of the moment it embedded <c>../../spec/regional-profiles/*.json</c> — and the
    /// skip is worse than the gap it was avoiding: a glob whose directory is missing from the
    /// build context matches NOTHING and the publish succeeds, so the case this derivation cannot
    /// see is exactly the one no compiler error will report either. Globbing is still not
    /// re-implemented here: the answer the build context needs is which DIRECTORY has to be in it,
    /// which is the include truncated at its first wildcard segment. A pattern that wildcards an
    /// intermediate segment therefore asks for the whole directory above it — stricter than the
    /// build needs, and loud rather than silent, which is the direction this fact errs in.</para>
    /// </remarks>
    private static string[] ForeignFileIncludes(string[] projects) =>
        [.. projects
            .SelectMany(project =>
            {
                string absolute = Path.Combine(RepoRoot, project);
                string directory = Path.GetDirectoryName(absolute)
                    ?? throw new InvalidOperationException($"'{project}' names no directory.");

                return FileIncludes(Read(absolute))
                    .Select(WildcardFreeAncestor)
                    .Select(include => Path.GetFullPath(
                        Path.Combine(directory, include.Replace('\\', Path.DirectorySeparatorChar))))
                    // In-cone is everything BELOW the directory AND the directory itself, and the
                    // second half is not redundant. `WildcardFreeAncestor` truncates an include
                    // whose FIRST segment wildcards to the empty string, and
                    // `Path.GetFullPath(Path.Combine(dir, ""))` is `dir` exactly, with no trailing
                    // separator — so `StartsWith` alone keeps it, and this would report a
                    // project's own directory as foreign to itself. Nothing reds on that today:
                    // no include in the repo wildcards its first segment, and the COPY set carries
                    // every published project's directory anyway, so `Carries` below is satisfied.
                    // What it costs is the `ShouldNotBeEmpty` premise its caller asserts — the
                    // guard whose own comment argues this derivation must not be able to empty
                    // itself unnoticed. One `*.json` beside any project file in the closure would
                    // hold that guard up for free, and permanently.
                    .Where(resolved =>
                        !resolved.StartsWith(
                            directory + Path.DirectorySeparatorChar,
                            StringComparison.Ordinal)
                        && !string.Equals(resolved, directory, StringComparison.Ordinal))
                    .Select(resolved => Path.GetRelativePath(RepoRoot, resolved)
                        .Replace(Path.DirectorySeparatorChar, '/'));
            })
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>
    /// The part of an include that names something the build context has to carry: the path itself
    /// when it holds no wildcard, and everything ABOVE the first wildcard segment when it does.
    /// </summary>
    /// <param name="include">One <c>Include</c> as written, with either separator.</param>
    /// <returns>The path truncated at its first <c>*</c> or <c>?</c> segment.</returns>
    /// <remarks>
    /// An include whose FIRST segment wildcards returns the empty string, which resolves back to
    /// the project's own directory and is then dropped as in-cone by the caller — which is right:
    /// <c>*.json</c> beside the project file needs nothing of the context the project itself does
    /// not already bring.
    /// </remarks>
    private static string WildcardFreeAncestor(string include)
    {
        string[] segments = include.Split('/', '\\');

        int wildcard = Array.FindIndex(
            segments,
            static segment => segment.Contains('*', StringComparison.Ordinal)
                || segment.Contains('?', StringComparison.Ordinal));

        return wildcard < 0 ? include : string.Join('/', segments[..wildcard]);
    }

    /// <summary>
    /// The <c>Include</c> of every file-carrying item a project file declares, whatever the item
    /// type is.
    /// </summary>
    /// <param name="csproj">The project file's text.</param>
    /// <returns>The paths as written, relative to that project's own directory.</returns>
    private static string[] FileIncludes(string csproj) =>
        [.. csproj
            .Split('\n')
            .Select(static line => line.TrimStart())

            // The angle bracket for the reason ProjectReferenceIncludes states: these project
            // files argue about their own items in prose, and the word alone reads a sentence as
            // an item.
            .Where(static line =>
                line.StartsWith("<EmbeddedResource", StringComparison.Ordinal)
                || line.StartsWith("<Content", StringComparison.Ordinal)
                || line.StartsWith("<None", StringComparison.Ordinal)
                || line.StartsWith("<Compile", StringComparison.Ordinal))
            .Select(static line =>
            {
                const string attribute = "Include=\"";
                int at = line.IndexOf(attribute, StringComparison.Ordinal);
                int end = at < 0 ? -1 : line.IndexOf('"', at + attribute.Length);

                // An item with no Include is a Remove/Update, which names nothing new.
                return end < 0 ? null : line[(at + attribute.Length)..end];
            })
            .OfType<string>()];

    /// <summary>The <c>Include</c> of every <c>ProjectReference</c> a project file declares.</summary>
    /// <param name="csproj">The project file's text.</param>
    /// <returns>The paths as written, relative to that project's own directory.</returns>
    /// <exception cref="InvalidOperationException">One of them carries no <c>Include</c>.</exception>
    private static string[] ProjectReferenceIncludes(string csproj) =>
        [
            .. csproj
                .Split('\n')
                .Select(line => line.TrimStart())

                // The angle bracket matters for the reason PackageReferenceCount states: these
                // project files argue about their own references in prose, and the word alone
                // would read a sentence as an item.
                .Where(line => line.StartsWith("<ProjectReference", StringComparison.Ordinal))
                .Select(line =>
                {
                    const string attribute = "Include=\"";
                    int at = line.IndexOf(attribute, StringComparison.Ordinal);
                    int end = at < 0 ? -1 : line.IndexOf('"', at + attribute.Length);

                    if (end < 0)
                    {
                        throw new InvalidOperationException(
                            $"'{line.Trim()}' is a ProjectReference this test cannot read an "
                            + "Include out of, so the closure would silently miss what it points "
                            + "at — which is the whole of what the closure is for.");
                    }

                    return line[(at + attribute.Length)..end];
                }),
        ];

    /// <summary>The number of <c>PackageReference</c> items a project declares.</summary>
    /// <param name="csproj">The project file's absolute path.</param>
    /// <returns>The count — zero for a project that restores nothing from a feed.</returns>
    /// <exception cref="FileNotFoundException">The Dockerfile publishes a path that is not there.</exception>
    private static int PackageReferenceCount(string csproj) =>
        Read(csproj)
            .Split('\n')

            // The angle bracket matters: this project's .csproj discusses its own first
            // PackageReference in a comment, and the word alone would count that sentence.
            .Count(line => line.TrimStart().StartsWith("<PackageReference", StringComparison.Ordinal));

    /// <summary>
    /// The publish workflow's <c>paths:</c> filter — the file changes that trigger a rebuild.
    /// </summary>
    /// <returns>The entries, unquoted, in file order.</returns>
    /// <exception cref="InvalidOperationException">The workflow declares no filter.</exception>
    private static string[] PathFilter()
    {
        // Comments are dropped first, which is also what lets the list be read as a contiguous
        // block: the filter has an explanatory comment in the middle of it.
        string[] lines = Executable(PublishWorkflow).Split('\n');
        int start = Array.FindIndex(lines, line => line.Trim() == "paths:");

        if (start < 0)
        {
            throw new InvalidOperationException(
                "apps-publish.yml declares no `paths:` filter, so every push to main would rebuild "
                + "and republish the image — which is not what this workflow says it does.");
        }

        return
        [
            .. lines[(start + 1)..]
                .Select(line => line.Trim())
                .TakeWhile(line => line.StartsWith("- '", StringComparison.Ordinal))
                .Select(line => line.Trim('-', ' ', '\'')),
        ];
    }

    /// <summary>Whether a GitHub <c>paths:</c> entry selects a build-context path.</summary>
    /// <param name="entry">One filter entry, e.g. <c>apps/**</c>.</param>
    /// <param name="path">A path the Dockerfile copies, with no trailing slash.</param>
    /// <returns><see langword="true"/> when a change to that path triggers the workflow.</returns>
    /// <remarks>
    /// A <c>**</c> entry covers the path AT its prefix as well as everything below it, and the
    /// difference is not pedantry: a COPY source can be a whole top-level directory — <c>src/</c>
    /// is, since the build stage started publishing the engine CLI — and <see cref="CopySources"/>
    /// hands those over with the trailing slash trimmed. Prefix-matching alone then asks whether
    /// <c>src</c> starts with <c>src/</c>, which is false, and the caller reports an untriggered
    /// input while `src/**` selects every file the directory can contain. Until that COPY existed
    /// every source was a file or a nested directory and the case could not arise.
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

    /// <summary>A <c>.dockerignore</c>'s patterns, comments and blank lines dropped.</summary>
    /// <param name="text">The ignore file's text.</param>
    /// <returns>The patterns, in file order.</returns>
    private static string[] IgnorePatterns(string text) =>
        [
            .. Executable(text)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0),
        ];

    /// <summary>
    /// Whether an ignore file keeps a path out of the build context, and which line decided it.
    /// </summary>
    /// <param name="patterns">The file's patterns, in order, as <see cref="IgnorePatterns"/> gives them.</param>
    /// <param name="path">A context-relative path, with no trailing slash.</param>
    /// <returns>The deciding pattern when the path is excluded, otherwise <see langword="null"/>.</returns>
    /// <remarks>
    /// <para><strong>Last match wins, and a <c>!</c> re-includes</strong> — docker's rule, and the
    /// reason this is a whole-file question rather than a per-pattern one. Asking each pattern in
    /// turn and taking the FIRST that matches gets the answer backwards the moment a negation is
    /// in play: the worker image's ignore file excludes <c>spec/</c> and then re-includes
    /// <c>spec/icons/</c>, which the engine publish needs
    /// (<c>src/Rendlio.Layout</c> embeds <c>spec/icons/cf-icons.json</c>), and a first-match reader
    /// reports that COPY as excluded while <c>docker build</c> is perfectly happy.</para>
    /// <para>The negation also has to be read the other way round from an exclusion: <c>!a/b/</c>
    /// re-includes <c>a/b</c> and everything under it, and it also has to answer for <c>a</c> —
    /// a parent whose only surviving content is a re-included child is not itself excluded, or
    /// docker could not walk into it.</para>
    /// </remarks>
    private static string? Excluded(string[] patterns, string path)
    {
        string? decided = null;

        foreach (string pattern in patterns)
        {
            bool negated = pattern.StartsWith('!');
            string body = negated ? pattern[1..] : pattern;

            if (!Matches(body, path) && !(negated && Reaches(body, path)))
            {
                continue;
            }

            decided = negated ? null : pattern;
        }

        return decided;
    }

    /// <summary>
    /// Whether a <c>.dockerignore</c> pattern names a path — the path itself, or a directory above
    /// it. Patterns are anchored at the context root unless they open with <c>**/</c>, which is the
    /// whole difference between <c>src/</c> and <c>**/src/</c>.
    /// </summary>
    /// <param name="pattern">One pattern, its leading <c>!</c> already removed.</param>
    /// <param name="path">A context-relative path, with no trailing slash.</param>
    /// <returns><see langword="true"/> when the pattern names it.</returns>
    private static bool Matches(string pattern, string path)
    {
        string trimmed = pattern.TrimEnd('/');

        if (trimmed.StartsWith("**/", StringComparison.Ordinal))
        {
            return path.Split('/').Contains(trimmed[3..], StringComparer.Ordinal);
        }

        return string.Equals(trimmed, path, StringComparison.Ordinal)
            || path.StartsWith(trimmed + "/", StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether a pattern names something UNDER a path — which is what makes a negation answer for
    /// the directories above the thing it re-includes.
    /// </summary>
    /// <param name="pattern">One pattern, its leading <c>!</c> already removed.</param>
    /// <param name="path">A context-relative path, with no trailing slash.</param>
    /// <returns><see langword="true"/> when the pattern names a descendant of it.</returns>
    private static bool Reaches(string pattern, string path) =>
        pattern.TrimEnd('/').StartsWith(path + "/", StringComparison.Ordinal);

    /// <summary>The operand following a flag in a Dockerfile's exec-form <c>ENTRYPOINT</c>.</summary>
    /// <param name="dockerfile">The Dockerfile's text.</param>
    /// <param name="flag">The flag, e.g. <c>--results-directory</c>.</param>
    /// <returns>The operand after it.</returns>
    /// <exception cref="InvalidOperationException">The flag is absent, or has no operand.</exception>
    private static string EntrypointOperand(string dockerfile, string flag)
    {
        // The exec form is a JSON array that may be wrapped over several lines with a trailing
        // backslash, so its operands are read as quoted tokens rather than by position. Read from
        // the ENTRYPOINT onwards so an earlier quoted ENV value cannot shift the alternation.
        string executable = Executable(dockerfile);
        int at = executable.IndexOf("ENTRYPOINT", StringComparison.Ordinal);

        if (at < 0)
        {
            throw new InvalidOperationException(
                "the conformance Dockerfile declares no ENTRYPOINT, so `docker run` on it would "
                + "start the SDK's own default rather than the suite.");
        }

        string[] tokens =
            [.. executable[at..].Split('"').Where((_, index) => index % 2 == 1)];

        int flagAt = Array.IndexOf(tokens, flag);

        if (flagAt < 0 || flagAt + 1 >= tokens.Length)
        {
            throw new InvalidOperationException(
                $"no ENTRYPOINT operand follows '{flag}': {string.Join(" | ", tokens)}");
        }

        return tokens[flagAt + 1];
    }

    /// <summary>Whether a path sits in a build output rather than in the sources.</summary>
    /// <param name="path">An absolute path.</param>
    /// <returns><see langword="true"/> when a <c>bin</c> or <c>obj</c> segment holds it.</returns>
    private static bool Generated(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment => segment is "bin" or "obj");

    /// <summary>
    /// The words in a stretch of prose: runs of letters and digits, with everything else a break.
    /// Backticks, hyphens and dots break, so <c>SourceLink</c> and <c>EmbedUntrackedSources</c>
    /// are each one word and neither is <c>source</c> — which is what keeps a paragraph free to
    /// name the property it is ruling out.
    /// </summary>
    /// <param name="text">The prose.</param>
    /// <returns>The words, in order.</returns>
    private static string[] Words(string text)
    {
        List<string> words = [];
        int at = 0;

        while (at < text.Length)
        {
            if (!char.IsLetterOrDigit(text[at]))
            {
                at++;
                continue;
            }

            int start = at;

            while (at < text.Length && char.IsLetterOrDigit(text[at]))
            {
                at++;
            }

            words.Add(text[start..at]);
        }

        return [.. words];
    }

    /// <summary>Whether a word states a number.</summary>
    /// <param name="word">One word from <see cref="Words"/>, never empty.</param>
    /// <returns><see langword="true"/> for digits and for a spelled cardinal.</returns>
    private static bool IsCardinal(string word) =>
        word.All(char.IsDigit)
        || SpelledCardinals.Contains(word, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The first phrase in a section that puts a cardinal in front of a
    /// <see cref="CountedSourceNouns">source-file noun</see> — the shape of the claim the
    /// determinism paragraph may not make.
    /// </summary>
    /// <param name="text">The section's text.</param>
    /// <returns>The phrase, or <see langword="null"/> when the section makes no such claim.</returns>
    private static string? CountedSourceClaim(string text)
    {
        string[] words = Words(text);

        for (int at = 0; at < words.Length; at++)
        {
            if (!CountedSourceNouns.Contains(words[at], StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            // Three words of slack, which is what both shapes of the claim need: "all twenty
            // source files" and "twenty of the source files". Wider than three and the paragraph's
            // own opening — "The one input that moves between two builds of the same commit is the
            // file …" — would read as a count of files, which it is not.
            for (int back = Math.Max(0, at - 3); back < at; back++)
            {
                if (IsCardinal(words[back]))
                {
                    return string.Join(' ', words[back..(at + 1)]);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// <c>apps/converter-worker/</c>, walked up from the test assembly rather than taken from a
    /// compile-time source path, so the suite works from any working directory.
    /// </summary>
    /// <returns>The absolute path.</returns>
    private static string ResolveLaneRoot()
    {
        // bin/<Configuration>/<TFM>/ is pinned repo-wide by Directory.Build.props (FS-00 §5), so
        // the layout above this assembly is known: .../converter-worker/tests/<project>/bin/<c>/<tfm>.
        DirectoryInfo directory = new(AppContext.BaseDirectory);
        for (int up = 0; up < 5 && directory.Parent is not null; up++)
        {
            directory = directory.Parent;
        }

        directory.Name.ShouldBe(
            "converter-worker",
            $"Unexpected output layout under '{AppContext.BaseDirectory}'.");

        return directory.FullName;
    }
}
