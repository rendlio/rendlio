using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Holds the <em>wiring</em> of the two <c>release.yml</c> steps that put this product's own
/// licence documents into a release archive and then refuse the archive that lacks them —
/// as opposed to their presence, which
/// <see cref="DependencyNoticeShippingTests.The_release_archives_stage_and_verify_the_repository_licence_and_notice"/>
/// pins.
/// <para>
/// The distinction is the whole reason for this class. That row asks whether the two steps are in
/// the file; a step can be in the file and do nothing. Three ways, each of which leaves every
/// other assertion in the tree green:
/// </para>
/// <list type="number">
/// <item>the <c>cp</c> that stages <c>LICENSE.txt</c>/<c>NOTICE</c> moves <em>after</em> the
/// <c>zip</c>/<c>tar</c> in the same loop, so the files are staged into a directory nobody
/// archives again;</item>
/// <item>the verification moves <em>after</em> the steps that sign, push and release the assets,
/// so it reddens a job whose artefacts already left it;</item>
/// <item>the list of paths it requires drifts from the list the build actually produces — in
/// either direction: a text that goes missing from the artefact unnoticed, or a required path
/// nothing ever writes, which fails every release until someone deletes the line.</item>
/// </list>
/// <para>
/// The workflow runs on a <c>v*</c> tag and on nothing else, so between one release and the next
/// there is no execution of it anywhere to notice any of the three. Reading it as text is the only
/// reading available — the same ground <c>NightlyWorkflowTests</c> stands on for
/// <c>corpus-nightly.yml</c>, including its ordering assertions and the self-check that a scan
/// which stops matching fails loudly instead of passing over nothing.
/// </para>
/// </summary>
public sealed class ReleaseArchiveLicenceGateTests
{
    /// <summary>The workflow that builds, verifies, signs and publishes the release assets.</summary>
    private const string Workflow = ".github/workflows/release.yml";

    /// <summary>The step that publishes each RID, stages the two root documents and archives both.</summary>
    private const string StagingStep = "Publish self-contained CLI archives";

    /// <summary>The step that reads the finished archives back.</summary>
    private const string VerificationStep = "Verify every archive carries its licence texts";

    /// <summary>The step that reads the same documents back out of the finished product image.</summary>
    private const string ImageRefusalStep = "Refuse a product image that carries no licence texts";

    /// <summary>The step that makes the tool package.</summary>
    private const string PackStep = "Pack Rendlio.Sheets.Tool";

    /// <summary>The step that reads the four formula libraries back out of the tool package.</summary>
    private const string PackageLibraryStep = "Refuse a tool package that lacks a formula library";

    /// <summary>
    /// The product image's recipe — the third distribution, and the one whose staging is a
    /// <c>COPY</c> rather than a <c>cp</c>.
    /// </summary>
    private const string ImageDockerfile = "apps/converter-worker/Dockerfile.sheets";

    /// <summary>
    /// Where the image keeps the CLI, and therefore where both root documents and
    /// <see cref="Licenses"/> have to be. Not <c>/usr/share/rendlio/licenses/</c>: the image is a
    /// lift of the worker image's publish directory, so everything is beside the binary, exactly
    /// as it is in an archive.
    /// </summary>
    private const string ImageCliDirectory = "/opt/rendlio";

    /// <summary>
    /// The build context of every image built from this repository (<c>.dockerignore</c>'s own
    /// header says why it is the root), and so the file that decides whether the
    /// <see cref="ImageDockerfile"/> <c>COPY</c> can see what it names.
    /// </summary>
    private const string DockerIgnore = ".dockerignore";

    /// <summary>
    /// The repository variable every publishing step in <see cref="Workflow"/> is conditioned on —
    /// the launch-day switch. The workflow's own comment above the block says what it means:
    /// "Nothing above is lost when the switch is off … What is off is publication."
    /// </summary>
    private const string LaunchDaySwitch = "RELEASE_PACK_ENABLED";

    /// <summary>
    /// The directory every distribution carries its third-party texts in (FS-06 §2, FS-10 §1).
    /// </summary>
    private const string Licenses = "licenses";

    /// <summary>
    /// The two repository-root documents the archive owes, which no project's build output can
    /// carry: §11 of the Purpose Source License 1.0 asks that every distributed copy keep the
    /// licence and the notices that came with it, and a release archive is a distributed copy. Transcribed rather
    /// than derived, because — unlike everything under <see cref="Licenses"/> — they are
    /// repository-root documents, and no build output lists them.
    /// </summary>
    private static readonly string[] RootDocuments = ["LICENSE.txt", "NOTICE"];

    /// <summary>
    /// What a step body has to say for an asset to have left the job in it, with the verb for the
    /// failure message. Matched on the body rather than on the step's name so that a renamed or
    /// re-worded step is still caught, and a NEW publishing step inserted above the verification is
    /// caught the first time it is written.
    /// </summary>
    private static readonly (string Marker, string Verb)[] AssetEscapes =
    [
        ("cosign sign-blob", "signs the artefacts into the public transparency log"),
        ("dotnet nuget push", "pushes packages to nuget.org"),
        ("gh release create", "attaches the assets to a GitHub release"),
        ("docker push", "pushes the product image to GHCR"),
    ];

    private static readonly Regex StepHeading =
        new(@"(?m)^      - (?:name|uses): (?<label>.+?)\s*$", RegexOptions.None);

    /// <summary>A <c>for</c> loop's word list, after shell line continuations are joined up.</summary>
    private static readonly Regex ForList =
        new(@"for (?<variable>\w+) in (?<list>[^;]+); do", RegexOptions.None);

    /// <summary>
    /// The one assignment that seeds the required-path list. The accumulating assignment in the
    /// loop below it is <c>required="$required …"</c>, so excluding <c>$</c> from the value picks
    /// out the seed and only the seed.
    /// </summary>
    private static readonly Regex RequiredSeed =
        new(@"required=""(?<seed>[^""$]*)""", RegexOptions.None);

    /// <summary>One platform of the <c>native-shim</c> matrix.</summary>
    private static readonly Regex MatrixLibrary =
        new(@"rid: (?<rid>\S+)\n\s+triple: \S+\n\s+lib: (?<lib>\S+)", RegexOptions.None);

    [Fact]
    public void The_root_documents_are_staged_before_the_archive_is_made()
    {
        // Staging and archiving are two lines of one loop body, and only their ORDER makes the
        // first of them mean anything: `cp` into `artifacts/cli/$rid/` after `zip`/`tar` have
        // already read that directory leaves the asset exactly as it was before this change, with
        // a step in the workflow that looks like it fixed it. The verification step below would
        // still catch it at tag time; nothing else would catch it before one.
        string body = StepBody(StagingStep);

        int staged = body.IndexOf("cp LICENSE.txt NOTICE", StringComparison.Ordinal);
        staged.ShouldBeGreaterThanOrEqualTo(
            0,
            $"'{StagingStep}' no longer stages the repository's {string.Join(" and ", RootDocuments)} "
                + "into the per-RID publish directory.");

        foreach (string archiver in new[] { "zip -qr", "tar -C" })
        {
            int archived = body.IndexOf(archiver, StringComparison.Ordinal);
            archived.ShouldBeGreaterThanOrEqualTo(
                0,
                $"'{StagingStep}' no longer archives with `{archiver}` — this assertion would pass "
                    + "over nothing.");
            staged.ShouldBeLessThan(
                archived,
                $"'{StagingStep}' stages {string.Join(" and ", RootDocuments)} after `{archiver}` has "
                    + "already made the archive, so the archive does not contain them.");
        }
    }

    [Fact]
    public void No_asset_leaves_the_job_before_the_archives_are_verified()
    {
        // A gate downstream of the thing it gates is decoration. cosign publishes a signature to a
        // public log, `nuget push` is irrevocable, and `gh release create` attaches the files —
        // after any of those, a failing verification reddens a job whose artefacts a consumer can
        // already fetch.
        List<(string Label, string Body)> steps = Steps();

        int verification = steps.FindIndex(step => string.Equals(step.Label, VerificationStep, StringComparison.Ordinal));
        verification.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Workflow} no longer has a '{VerificationStep}' step.");

        foreach ((string marker, string verb) in AssetEscapes)
        {
            int escape = steps.FindIndex(step => step.Body.Contains(marker, StringComparison.Ordinal));
            escape.ShouldBeGreaterThanOrEqualTo(
                0,
                $"No step in {Workflow} runs `{marker}` any more — this assertion would pass over "
                    + "nothing. If the step that " + verb + " was rewritten, put its new marker in "
                    + nameof(AssetEscapes) + ".");
            verification.ShouldBeLessThan(
                escape,
                $"{Workflow} runs the step that {verb} (`{marker}`) BEFORE '{VerificationStep}', so "
                    + "an archive missing its licence texts reaches consumers whether the "
                    + "verification passes or not.");
        }
    }

    [Fact]
    public void The_verification_requires_exactly_what_a_release_archive_contains()
    {
        // Cross-check, not transcription: the expected side is read from the build output this
        // suite runs out of — the same directory
        // `DependencyNoticeShippingTests.The_licences_directory_enumerates_every_third_party_component`
        // holds to the shipped set, and the one a publish copies into the archive — plus the two
        // root documents, which only release.yml can stage. So a sixth text added to `licenses/` by
        // any project is a red here until release.yml knows to look for it, and a path required
        // from a workflow nobody writes to is a red here rather than a failed release.
        //
        // This subsumes DependencyNoticeShippingTests' `workflow.Contains(…)` cross-check, which is
        // unanchored and extension-blind: it accepts the name in a comment, and would accept
        // `licenses/Carlito-OFL.md` while the workflow looked for `.txt`. Both rows red together
        // on a rename; only this one reds on a drift the other's substring still satisfies.
        string[] required = RequiredPaths(VerificationStep);

        string[] carried =
        [
            .. RootDocuments,
            .. Directory
                .EnumerateFiles(BuildOutputLicences())
                .Select(path => $"{Licenses}/{Path.GetFileName(path)}"),
        ];

        required.Order(StringComparer.Ordinal).ShouldBe(
            carried.Order(StringComparer.Ordinal),
            $"'{VerificationStep}' does not require exactly the documents a release archive carries. "
                + "Every text in the build output's `licenses/` is an attribution obligation that "
                + "travels with the binary, and the two root documents are the licence's own — the "
                + "workflow is what makes an archive missing any of them fail, and it can only do "
                + "that for the paths it names.");
    }

    [Fact]
    public void The_verification_reads_every_archive_the_publish_loop_writes()
    {
        // The verification repeats the RID list rather than sharing it, deliberately — so that it
        // fails on an archive that was never produced instead of globbing over whatever is there.
        // The cost of that choice is two lists, and a RID added to the publish loop alone ships an
        // archive nothing reads back.
        string[] published = WordList(JoinContinuations(StepBody(StagingStep)), "rid");
        string[] verified = WordList(JoinContinuations(StepBody(VerificationStep)), "rid");

        published.ShouldNotBeEmpty($"'{StagingStep}' no longer loops over a RID list this scan can read.");
        verified.ShouldBe(
            published,
            $"'{VerificationStep}' reads a different set of RIDs than '{StagingStep}' writes, so at "
                + "least one release archive is attached without its licence texts ever being "
                + "checked (or a RID is checked that no step produces, failing every release).");
    }

    [Fact]
    public void The_product_image_stages_the_root_documents_from_the_build_context()
    {
        // The image is the THIRD distribution of the same two documents, and the only one whose
        // staging is not a `cp`. `release.yml` builds `ghcr.io/rendlio/sheets` on every tag and
        // pushes it behind the launch-day switch; `Dockerfile.sheets` calls it "The image a
        // user pulls". Its whole content contract used to be one line — the lift of the worker
        // image's `/opt/rendlio/`, which carries `licenses/` because it is a publish of
        // src/Rendlio.Cli, and carries neither root document because no publish of any project
        // can. So the image needed a `COPY` of its own, and this row is what keeps it there:
        // nothing else in the repository builds this Dockerfile, so between releases there is no
        // execution of it anywhere to notice the line going missing.
        //
        // Not an `<None Include="../../LICENSE.txt">` on src/Rendlio.Cli, deliberately, and
        // `Directory.Build.targets` records why: apps/converter-worker's image tests derive the
        // Dockerfile's COPY set from each published project's own file includes, and an include
        // reaching out to the repo root would demand the file in a build context that has no such
        // file.
        string dockerfile = ReadRepositoryText(ImageDockerfile);

        dockerfile.ShouldContain(
            $"COPY {string.Join(' ', RootDocuments)} {ImageCliDirectory}/",
            customMessage:
                $"{ImageDockerfile} no longer copies {string.Join(" and ", RootDocuments)} out of the "
                    + $"build context into {ImageCliDirectory}/, so the image a user pulls carries "
                    + "no licence of its own. §11 of the Purpose Source License 1.0 asks that every "
                    + "distributed copy keep the licence and the notices that came with it, and FS-10 "
                    + "§1 says every distribution carries it.");

        // Self-check: the lift is what puts `licenses/` in the image, and the assertion above is
        // only interesting alongside it. A Dockerfile that stopped lifting the CLI directory would
        // be a different image entirely.
        dockerfile.ShouldContain(
            $"COPY --from=worker-image {ImageCliDirectory}/ {ImageCliDirectory}/",
            customMessage:
                $"{ImageDockerfile} no longer lifts {ImageCliDirectory}/ from the worker image, so "
                    + $"`{Licenses}/` reaches the image by some route this class cannot see.");

        // And the context has to be able to see them. This is the silent break the `COPY` above
        // cannot defend itself against: `.dockerignore` sits at the repo root because a build
        // context cannot reach above its own directory, it applies to every image built here, and
        // an entry excluding either document turns the `COPY` into a build failure on a tag —
        // which is the one place nobody is watching. `WorkerImageTests` makes the same
        // cross-check for the worker Dockerfile, from the other side.
        string[] excluded =
        [
            .. ReadRepositoryText(DockerIgnore)
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && !line.StartsWith('#')),
        ];

        excluded.ShouldNotBeEmpty(
            $"{DockerIgnore} excludes nothing at all, so this assertion would pass over nothing — "
                + "and an image build would be copying bin/ and obj/ into the context.");

        foreach (string document in RootDocuments)
        {
            excluded.ShouldNotContain(
                document,
                customMessage:
                    $"{DockerIgnore} excludes '{document}' from every build context in this "
                        + $"repository, so {ImageDockerfile}'s `COPY` of it cannot succeed and the "
                        + "image build fails on a tag.");
        }
    }

    [Fact]
    public void The_product_image_is_built_with_the_repository_root_as_its_context()
    {
        // The other half of the `.dockerignore` cross-check above, on the same argument. That one
        // holds the context's EXCLUSIONS; this one holds which directory the context is. A `COPY`
        // naming a repo-root file is satisfiable only from a context rooted there, and
        // `Dockerfile.sheets`' own comment states the dependency as a fact about this workflow —
        // "The build context is the repository root (release.yml passes `.`)". Narrow the context
        // to `apps/converter-worker/` and every assertion in this class stays green while the two
        // root documents leave the reach of the `COPY` that carries them.
        //
        // The failure it prevents is a build failure rather than a silent ship, which is exactly
        // what the row above prevents too, and the reason both are worth holding is the reason
        // that row gives: the workflow runs on a `v*` tag and on nothing else, so the one place
        // this breaks is the one place nobody is watching.
        //
        // Docker takes the context as the last positional argument, so that is what this reads —
        // not a substring match on " .", which the `-f` path or an image tag could satisfy.
        List<(string Label, string Body)> steps = Steps();

        (string Label, string Body)[] builds =
        [
            .. steps.Where(step => step.Body.Contains($"docker build -f {ImageDockerfile}", StringComparison.Ordinal)),
        ];

        builds.Length.ShouldBe(
            1,
            $"{Workflow} has {builds.Length} steps running `docker build -f {ImageDockerfile}`, not "
                + "one. This assertion reads the context out of that command, so it can no longer "
                + "say what the image is built from.");

        string command = builds[0].Body[builds[0].Body.IndexOf("docker build", StringComparison.Ordinal)..];

        string[] words = command.Split(
            [' ', '\t', '\n', '\r'],
            StringSplitOptions.RemoveEmptyEntries);

        words[^1].ShouldBe(
            ".",
            $"'{builds[0].Label}' builds {ImageDockerfile} with a context of '{words[^1]}', not the "
                + $"repository root. {ImageDockerfile} copies {string.Join(" and ", RootDocuments)} "
                + "straight out of the context, and those are root documents — from any narrower "
                + "context that `COPY` cannot resolve them and the release fails on the tag.");
    }

    [Fact]
    public void The_product_image_is_read_back_and_requires_what_an_archive_requires()
    {
        // The image's half of "read the finished artefact, not the directory it was built from".
        // Two mechanisms promise those seven paths — a `COPY` for the two root documents and the
        // worker lift for the five under `licenses/` — and a step that reads the built image is the
        // only thing that can say whether either happened. The required list is cross-checked
        // against the build output for the same reason the archive's is: a sixth text added to
        // `licenses/` by any project is a red here until the workflow knows to look for it.
        string[] required = RequiredPaths(ImageRefusalStep);

        string[] carried =
        [
            .. RootDocuments,
            .. Directory
                .EnumerateFiles(BuildOutputLicences())
                .Select(path => $"{Licenses}/{Path.GetFileName(path)}"),
        ];

        required.Order(StringComparer.Ordinal).ShouldBe(
            carried.Order(StringComparer.Ordinal),
            $"'{ImageRefusalStep}' does not require exactly the documents the product image carries. "
                + "The image is a distribution in this same tree — the one a user pulls — so it "
                + "owes every text an archive owes, and the step can only refuse an image for the "
                + "paths it names.");

        // `test -s`, not `test -f`: a zero-byte licence file is a missing licence file, and the two
        // read identically to `-f`.
        string body = JoinContinuations(StepBody(ImageRefusalStep));

        body.ShouldContain(
            @"[ -s ""$want"" ]",
            customMessage:
                $"'{ImageRefusalStep}' no longer tests each path with `test -s`, so a zero-byte "
                    + "document would satisfy it.");
    }

    [Fact]
    public void The_product_image_is_refused_before_it_can_be_pushed()
    {
        // Ordering, for the same reason the archive verification has it: `docker push` to a
        // registry is irrevocable, and a refusal downstream of it reddens a job whose image a
        // user can already pull. Held against every escape rather than only `docker push`,
        // because the image and the archives leave this job through one shared release.
        List<(string Label, string Body)> steps = Steps();

        int refusal = steps.FindIndex(step => string.Equals(step.Label, ImageRefusalStep, StringComparison.Ordinal));
        refusal.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Workflow} no longer has a '{ImageRefusalStep}' step, so nothing reads the product "
                + "image back and a dropped `COPY` in "
                + ImageDockerfile
                + " ships in silence.");

        int build = steps.FindIndex(step => step.Body.Contains("Dockerfile.sheets", StringComparison.Ordinal));
        build.ShouldBeGreaterThanOrEqualTo(
            0,
            $"No step in {Workflow} builds {ImageDockerfile} any more — this assertion would pass "
                + "over nothing.");
        build.ShouldBeLessThan(
            refusal,
            $"{Workflow} runs '{ImageRefusalStep}' before the image it reads has been built.");

        foreach ((string marker, string verb) in AssetEscapes)
        {
            int escape = steps.FindIndex(step => step.Body.Contains(marker, StringComparison.Ordinal));
            escape.ShouldBeGreaterThanOrEqualTo(
                0,
                $"No step in {Workflow} runs `{marker}` any more — this assertion would pass over "
                    + "nothing. If the step that " + verb + " was rewritten, put its new marker in "
                    + nameof(AssetEscapes) + ".");
            refusal.ShouldBeLessThan(
                escape,
                $"{Workflow} runs the step that {verb} (`{marker}`) BEFORE '{ImageRefusalStep}', so "
                    + "a product image missing its licence texts reaches consumers whether the "
                    + "refusal passes or not.");
        }
    }

    [Fact]
    public void Every_step_behind_the_launch_day_switch_is_downstream_of_both_gates()
    {
        // DERIVED, where <see cref="AssetEscapes"/> is transcribed — and that difference is the
        // point of this row existing beside the two ordering rows above it.
        //
        // A list of markers can only catch a publication channel somebody remembered to add to it.
        // PR #5 added a fourth (`docker push`, to GHCR) and nothing in this class noticed — which is
        // exactly the hole its own summary claims to close: "a NEW publishing step inserted above
        // the verification is caught the first time it is written". For a new *channel* that was not
        // true, and it is not made true by adding the marker: deleting a row from `AssetEscapes`
        // leaves every other assertion here green, so the list can never be its own guard. Measured,
        // as a mutation cell, before this row was written.
        //
        // What the workflow does state machine-readably is which of its steps publish.
        // `RELEASE_PACK_ENABLED` is the launch-day switch and the comment above the block says what
        // it means: "Nothing above is lost when the switch is off … What is off is publication." So
        // every step carrying that condition sends something outward, whoever writes it and whatever
        // command it runs, and all of them belong downstream of both licence gates. A fifth channel
        // added behind the switch is caught with no list to update.
        //
        // `cosign sign-blob` and `gh release create` are NOT behind the switch — a draft release
        // carries every artefact whether publication is on or not — so they stay transcribed in
        // `AssetEscapes`. The two rows are complements, not duplicates.
        List<(string Label, string Body)> steps = Steps();

        (string Label, int Index)[] gates =
        [
            (VerificationStep, steps.FindIndex(step => string.Equals(step.Label, VerificationStep, StringComparison.Ordinal))),
            (ImageRefusalStep, steps.FindIndex(step => string.Equals(step.Label, ImageRefusalStep, StringComparison.Ordinal))),
        ];

        foreach ((string label, int index) in gates)
        {
            index.ShouldBeGreaterThanOrEqualTo(0, $"{Workflow} no longer has a '{label}' step.");
        }

        // Comments are stripped from every body before this runs, so a workflow that merely
        // *mentions* the switch in prose contributes nothing here.
        string[] gated =
        [
            .. steps
                .Where(step => step.Body.Contains(LaunchDaySwitch, StringComparison.Ordinal))
                .Select(step => step.Label),
        ];

        // Self-check: without this, a workflow that stopped gating publication — or renamed the
        // switch — would make the loop below vacuous and pass rather than fail.
        gated.Length.ShouldBeGreaterThan(
            0,
            $"No step in {Workflow} is conditioned on `{LaunchDaySwitch}` any more, so this "
                + "assertion would pass over nothing. Either publication is no longer gated — a much "
                + "larger decision than this test — or the switch was renamed, in which case rename "
                + $"{nameof(LaunchDaySwitch)} with it.");

        foreach (string label in gated)
        {
            int publication = steps.FindIndex(step => string.Equals(step.Label, label, StringComparison.Ordinal));

            foreach ((string gate, int index) in gates)
            {
                index.ShouldBeLessThan(
                    publication,
                    $"{Workflow} runs '{label}' — a step behind `{LaunchDaySwitch}`, so a step that "
                        + $"publishes — before '{gate}'. Every distribution this job produces is "
                        + "gated on carrying its licence texts, and a gate downstream of the "
                        + "publication it gates is decoration.");
            }
        }
    }

    [Fact]
    public void No_tool_package_leaves_the_job_before_its_formula_libraries_are_read_back()
    {
        // A package packed without the libraries looks like any other: the pack is green, and the
        // tool converts and says only in its report that rules were skipped. A release collects them
        // before it builds, and this holds that the package itself is opened too, on every tag,
        // between the pack and everything that sends the package out.
        List<(string Label, string Body)> steps = Steps();
        int pack = steps.FindIndex(static step => string.Equals(step.Label, PackStep, StringComparison.Ordinal));
        int check = steps.FindIndex(static step => string.Equals(step.Label, PackageLibraryStep, StringComparison.Ordinal));

        pack.ShouldBeGreaterThanOrEqualTo(0, $"{Workflow} no longer has a '{PackStep}' step.");
        check.ShouldBeGreaterThan(pack, $"'{PackageLibraryStep}' has to read the package '{PackStep}' made.");
        steps[check].Body.ShouldNotContain(
            "if: ${{",
            Case.Sensitive,
            $"'{PackageLibraryStep}' is conditional: the draft release carries the package anyway.");
        foreach ((string marker, string verb) in AssetEscapes)
        {
            check.ShouldBeLessThan(
                steps.FindIndex(step => step.Body.Contains(marker, StringComparison.Ordinal)),
                $"{Workflow} runs the step that {verb} (`{marker}`) before '{PackageLibraryStep}'.");
        }
    }

    [Fact]
    public void The_tool_package_is_asked_for_every_library_the_release_builds()
    {
        // The matrix that builds the libraries is the list; the two steps that spell it out again
        // are held to it, so that a fifth platform cannot be built and then left out unnoticed.
        string[] built =
        [
            .. MatrixLibrary.Matches(ReadWorkflow())
                .Select(static match => $"{match.Groups["rid"].Value}:{match.Groups["lib"].Value}")
                .Order(StringComparer.Ordinal),
        ];
        built.Length.ShouldBe(4, $"{Workflow}'s native-shim matrix no longer reads as rid, triple and lib.");

        foreach (string step in new[] { "Every shipping RID brought a library", PackageLibraryStep })
        {
            string[] asked = [.. WordList(JoinContinuations(StepBody(step)), "pair").Order(StringComparer.Ordinal)];
            asked.ShouldBe(built, $"'{step}' does not name the libraries the matrix builds.");
        }

        string body = StepBody(PackageLibraryStep);
        body.ShouldContain(@"want=""tools/net10.0/any/runtimes/$rid/native/$lib""");
        body.ShouldContain(@"unzip -p ""$nupkg"" ""$want"" | cmp -s - ""$built""");
        body.ShouldContain(@"exit ""$status""");
    }

    /// <summary>
    /// The paths one <c>required="…"</c>-building step demands, read out of its own shell rather
    /// than transcribed. Shared by the archive and image rows so the two cannot drift apart in how
    /// they read a list they both hold to the same build output.
    /// </summary>
    /// <param name="label">The step's <c>name:</c>.</param>
    /// <returns>Its required paths, seed words first.</returns>
    private static string[] RequiredPaths(string label)
    {
        string body = JoinContinuations(StepBody(label));

        MatchCollection seeds = RequiredSeed.Matches(body);
        seeds.Count.ShouldBe(
            1,
            $"'{label}' should seed its required-path list exactly once; this scan reads "
                + $"{seeds.Count} literal `required=\"…\"` assignments, so it can no longer say what "
                + "the step requires.");

        body.ShouldContain(
            @"required=""$required licenses/$text.txt""",
            customMessage:
                $"'{label}' no longer builds its required paths as `{Licenses}/<name>.txt`, "
                    + "so the names this assertion reads out of its `for` list are not the paths it "
                    + "looks for.");

        return
        [
            .. seeds[0].Groups["seed"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            .. WordList(body, "text").Select(text => $"{Licenses}/{text}.txt"),
        ];
    }

    /// <summary>Reads a repo-relative text file, newlines normalised to LF.</summary>
    /// <param name="relative">Repo-relative path, with forward slashes.</param>
    /// <returns>Its text.</returns>
    private static string ReadRepositoryText(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The build output's <see cref="Licenses"/> directory, which a publish copies whole.</summary>
    /// <returns>Its absolute path.</returns>
    private static string BuildOutputLicences()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, Licenses);

        Directory.Exists(directory).ShouldBeTrue(
            $"'{Licenses}/' is not in the build output at '{directory}', so this assertion has "
                + "nothing to hold the workflow to.");

        return directory;
    }

    /// <summary>Every job step in file order, as a label and the text that follows it.</summary>
    /// <returns>The steps, with YAML and shell comment lines removed from each body.</returns>
    private static List<(string Label, string Body)> Steps()
    {
        string workflow = ReadWorkflow();
        MatchCollection headings = StepHeading.Matches(workflow);

        headings.Count.ShouldBeGreaterThan(
            0,
            $"No step in {Workflow} matches this scan, so every assertion in this class would pass "
                + "over nothing.");

        var steps = new List<(string Label, string Body)>(headings.Count);
        for (int index = 0; index < headings.Count; index++)
        {
            int start = headings[index].Index;
            int end = index + 1 < headings.Count ? headings[index + 1].Index : workflow.Length;

            steps.Add((headings[index].Groups["label"].Value, StripComments(workflow[start..end])));
        }

        return steps;
    }

    /// <summary>The body of one named step.</summary>
    /// <param name="label">The step's <c>name:</c>.</param>
    /// <returns>Its text, comments removed.</returns>
    private static string StepBody(string label)
    {
        (string Label, string Body) step = Steps()
            .SingleOrDefault(candidate => string.Equals(candidate.Label, label, StringComparison.Ordinal));

        step.Body.ShouldNotBeNull($"{Workflow} has no step named '{label}'.");

        return step.Body;
    }

    /// <summary>
    /// Drops comment lines. A marker or a path named in a comment documents the step; it does not
    /// make the step do anything, and an assertion that cannot tell the two apart is satisfied by
    /// the sentence that explains why the code was removed.
    /// </summary>
    /// <param name="text">One step's text.</param>
    /// <returns>The same text without whole-line comments.</returns>
    private static string StripComments(string text) =>
        string.Join(
            '\n',
            text.Split('\n').Where(line => !line.TrimStart().StartsWith('#')));

    /// <summary>Joins shell line continuations, as the shell does, so one command reads as one line.</summary>
    /// <param name="text">Step text.</param>
    /// <returns>The text with <c>\</c>-newline pairs collapsed to a single space.</returns>
    private static string JoinContinuations(string text) =>
        Regex.Replace(text, @"\\\n\s*", " ");

    /// <summary>The words a named <c>for</c> loop iterates.</summary>
    /// <param name="body">Step text with continuations already joined.</param>
    /// <param name="variable">The loop variable, e.g. <c>rid</c>.</param>
    /// <returns>The words, in file order.</returns>
    private static string[] WordList(string body, string variable)
    {
        Match loop = ForList.Matches(body)
            .FirstOrDefault(match => string.Equals(match.Groups["variable"].Value, variable, StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                $"No `for {variable} in …; do` loop in the step this scan was given — {Workflow} was "
                    + "rewritten in a shape these assertions cannot read.");

        return [.. loop.Groups["list"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }

    private static string ReadWorkflow() =>
        File.ReadAllText(Path.Combine(RepoRoot(), Workflow.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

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
