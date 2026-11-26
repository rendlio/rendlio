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

    /// <summary>
    /// The directory every distribution carries its third-party texts in (FS-06 §2, FS-10 §1).
    /// </summary>
    private const string Licenses = "licenses";

    /// <summary>
    /// The two repository-root documents the archive owes, which no project's build output can
    /// carry: §11 of the Purpose Source License 1.0 asks that every distributed copy keep the
    /// licence and the notices that came with it, and a release archive is a distributed copy. Transcribed rather
    /// than derived, because — unlike everything under <see cref="Licenses"/> — they are
    /// build to derive them from until RE-1122 lands them at the repository root.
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
        string body = JoinContinuations(StepBody(VerificationStep));

        MatchCollection seeds = RequiredSeed.Matches(body);
        seeds.Count.ShouldBe(
            1,
            $"'{VerificationStep}' should seed its required-path list exactly once; this scan reads "
                + $"{seeds.Count} literal `required=\"…\"` assignments, so it can no longer say what "
                + "the step requires.");

        body.ShouldContain(
            @"required=""$required licenses/$text.txt""",
            customMessage:
                $"'{VerificationStep}' no longer builds its required paths as `{Licenses}/<name>.txt`, "
                    + "so the names this assertion reads out of its `for` list are not the paths it "
                    + "looks for.");

        string[] required =
        [
            .. seeds[0].Groups["seed"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            .. WordList(body, "text").Select(text => $"{Licenses}/{text}.txt"),
        ];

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
