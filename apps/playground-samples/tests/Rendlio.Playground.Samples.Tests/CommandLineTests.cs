using System.Globalization;
using System.Text.Json;

namespace Rendlio.Playground.Samples.Tests;

/// <summary>
/// The generator's command line: the two verbs, the option grammar, the three exit codes the lane
/// README publishes, and the <c>--base</c> ladder that decides whether a resolved gallery is
/// written at all.
/// </summary>
/// <remarks>
/// <para>Driven through <see cref="Program.Main"/> rather than through
/// <see cref="SampleGeneration.Run"/>, because <b>the release pipeline types a command line</b>.
/// The publish step's invocation is a string in <c>apps-publish.yml</c>, and everything between
/// that string and a gallery — verb dispatch, option parsing, the environment fallbacks, the exit
/// code the shell reads — is code no other row in this suite reaches.
/// <c>LaneDocumentationTests</c> asserts the workflow still spells that invocation; these rows
/// assert it still means something. A refusal that came back as exit 0 would let the publish push
/// an image whose gallery was never built.</para>
/// <para><b>Console is captured, not left to the runner.</b> What the tool tells a release engineer
/// is the only thing standing between a usage error and a silent one, so the rows assert on it.
/// Both writers are restored in a <c>finally</c>.</para>
/// <para><b>Which environment variables these rows may touch, and why only one.</b>
/// <c>CLI_UNDER_TEST</c> and <c>CLI_UNDER_TEST_KIND</c> are the suite's own configuration and other
/// classes in this assembly read them while these rows run, so nothing here writes them.
/// <c>PLAY_SAMPLES_BASE_URL</c> is read by this tool and by nothing else in the tree, and
/// <see cref="CliRunner"/> strips the whole <c>PLAY_*</c> family before it starts a child — so
/// setting it for one row cannot reach a conversion, this one's or anybody else's.</para>
/// </remarks>
public sealed class CommandLineTests
{
    /// <summary>The environment fallback for <c>--base</c>, as the lane README's option table names it.</summary>
    private const string BaseVariable = "PLAY_SAMPLES_BASE_URL";

    [Fact]
    public void The_release_invocation_writes_a_host_free_tree_and_no_resolved_gallery()
    {
        // apps-publish.yml, argument for argument: `generate --out <dir> --cli <binary> --kind
        // stub`, and deliberately NO --base. The artifact it uploads carries paths, because FS-16
        // §3.3 does not say where the samples container is published and the origin is ops' to
        // supply. A --base that crept into the release step would bake one host into a public
        // artifact and silently outrank PLAY_SAMPLES_BASE_URL on the API revision.
        using var scratch = ScratchDirectory.For("cli-release");
        string output = scratch.Child("out");

        (int exit, string stdout, string stderr) = Run(
            "generate", "--out", output, "--cli", LaneFiles.CliUnderTest, "--kind", CliKinds.StubName);

        exit.ShouldBe(0, stderr);
        File.Exists(Path.Combine(output, GalleryDocument.DocumentFileName)).ShouldBeTrue(
            "the release invocation wrote no " + GalleryDocument.DocumentFileName);
        File.Exists(Path.Combine(output, GalleryDocument.GalleryFileName)).ShouldBeFalse(
            "the release artifact is host-free, so no resolved gallery is due without --base");

        stdout.ShouldContain(GalleryDocument.DocumentFileName, Case.Sensitive);
        stdout.ShouldContain(
            "no --base was given",
            Case.Sensitive,
            "a run that wrote one document instead of two says which one and why");
    }

    [Fact]
    public void A_binary_that_is_not_there_is_a_refusal_and_exits_one()
    {
        // Exit 1 is the README's "a refusal", and it is the code that has to be distinguishable
        // from a usage error: a release step reading 2 would look for a typo in its own arguments.
        using var scratch = ScratchDirectory.For("cli-refusal");
        string output = scratch.Child("out");

        (int exit, string _, string stderr) = Run(
            "generate", "--out", output, "--cli", scratch.Child("no-such-binary"));

        exit.ShouldBe(1);
        stderr.ShouldContain("the binary under test is not at", Case.Sensitive);
        Directory.Exists(output).ShouldBeFalse("a refused run left an output directory behind");
    }

    [Theory]
    [InlineData("http://assets.example.test/samples/", "not an absolute https URL")]
    [InlineData("assets.example.test/samples/", "not an absolute https URL")]
    [InlineData("https://assets.example.test/samples/?v=2", "carries a query or a fragment")]
    [InlineData("https://assets.example.test/samples/#top", "carries a query or a fragment")]
    [InlineData("https://assets.example.test/samples", "must end in '/'")]
    public void A_base_the_service_would_refuse_to_boot_with_is_refused_here(string configured, string expected)
    {
        // The tool validates --base against the rule the SERVICE applies to PLAY_SAMPLES_BASE_URL,
        // so a gallery cannot be generated on a base the API would then refuse to start with. The
        // trailing-slash row is the one that is not obviously an error: Uri(Uri, string) REPLACES
        // the last segment of a base that does not end in '/', which would drop the container name
        // out of every asset URL and still produce a document that parses.
        using var scratch = ScratchDirectory.For("cli-base");
        string output = scratch.Child("out");

        (int exit, string _, string stderr) = Run(
            "generate", "--out", output, "--cli", LaneFiles.CliUnderTest, "--base", configured);

        exit.ShouldBe(2, "a bad --base is a usage error, not a refusal");
        stderr.ShouldContain(expected, Case.Sensitive);
        stderr.ShouldContain(configured, Case.Sensitive, "the message does not quote what was given");
        Directory.Exists(output).ShouldBeFalse(
            "--base is validated before anything is converted, so nothing should have been written");
    }

    [Fact]
    public void The_base_may_come_from_the_environment_and_every_url_is_built_on_it()
    {
        // The ops half sets PLAY_SAMPLES_BASE_URL; the lane README's option table promises the
        // fallback and nothing else executes it. Written back in a finally, and safe to write at
        // all for the reason in this class's remarks.
        using var scratch = ScratchDirectory.For("cli-base-env");
        string output = scratch.Child("out");
        string? previous = Environment.GetEnvironmentVariable(BaseVariable);

        int exit;
        string stderr;
        try
        {
            Environment.SetEnvironmentVariable(BaseVariable, GeneratedGallery.AssetBase);
            (exit, _, stderr) = Run("generate", "--out", output, "--cli", LaneFiles.CliUnderTest);
        }
        finally
        {
            Environment.SetEnvironmentVariable(BaseVariable, previous);
        }

        exit.ShouldBe(0, stderr);

        string gallery = Path.Combine(output, GalleryDocument.GalleryFileName);
        File.Exists(gallery).ShouldBeTrue(
            "a base was configured, so the FS-16 §3.3 gallery is due beside the host-free document");

        using var body = JsonDocument.Parse(File.ReadAllBytes(gallery));
        int urls = 0;
        foreach (JsonElement sample in body.RootElement.GetProperty("samples").EnumerateArray())
        {
            foreach (string member in new[] { "thumbnailUrl", "resultUrl", "reportUrl" })
            {
                // The configured base is the one every URL was built on, or the fallback was read
                // and then ignored.
                sample.GetProperty(member).GetString().ShouldStartWith(GeneratedGallery.AssetBase, Case.Sensitive);
                urls++;
            }
        }

        urls.ShouldBe(SampleSet.All.Count * 3);
    }

    [Fact]
    public void No_verb_prints_the_usage_and_exits_two()
    {
        (int exit, string _, string stderr) = Run();

        exit.ShouldBe(2);
        stderr.ShouldContain("usage: rendlio-samples generate", Case.Sensitive);
        stderr.ShouldContain("rendlio-samples fixtures", Case.Sensitive);
        stderr.ShouldContain(
            CliKinds.EnvironmentVariable,
            Case.Sensitive,
            "the usage names the environment fallbacks, because an option with one is still required");
    }

    [Fact]
    public void An_unknown_verb_names_itself_and_exits_two()
    {
        // `publish` specifically: it is the verb somebody will reach for, and the one this tool
        // deliberately does not have. Uploading the tree is the ops repository's step.
        (int exit, string _, string stderr) = Run("publish");

        exit.ShouldBe(2);
        stderr.ShouldContain("unknown verb 'publish'", Case.Sensitive);
    }

    [Fact]
    public void The_output_directory_is_required_and_has_no_environment_fallback()
    {
        // --out is the one option a run cannot guess: it names the directory the run DELETES and
        // replaces. A fallback for it would put that delete one stale export away.
        (int exit, string _, string stderr) = Run("generate", "--cli", LaneFiles.CliUnderTest);

        exit.ShouldBe(2);
        stderr.ShouldContain("'--out' is required", Case.Sensitive);
        stderr.ShouldNotContain("or set", Case.Sensitive, "--out must not advertise an environment fallback");
    }

    [Fact]
    public void An_option_with_no_value_is_refused()
    {
        (int exit, string _, string stderr) = Run("generate", "--out");

        exit.ShouldBe(2);
        stderr.ShouldContain("option '--out' requires a value", Case.Sensitive);
    }

    [Fact]
    public void An_option_given_twice_is_refused_rather_than_last_one_wins()
    {
        // Silently taking one of them is how a run converts into a directory nobody named.
        (int exit, string _, string stderr) = Run("generate", "--out", "first", "--out", "second");

        exit.ShouldBe(2);
        stderr.ShouldContain("option '--out' is given twice", Case.Sensitive);
    }

    [Fact]
    public void A_bare_argument_is_not_an_option()
    {
        (int exit, string _, string stderr) = Run("generate", "somewhere");

        exit.ShouldBe(2);
        stderr.ShouldContain("'somewhere' is not an option", Case.Sensitive);
    }

    [Fact]
    public void An_option_the_verb_does_not_read_is_refused_and_named()
    {
        // `fixtures` reads only --out. An option it ignores would be a release engineer believing
        // they had configured something.
        (int exit, string _, string stderr) = Run("fixtures", "--cli", "somewhere", "--kind", CliKinds.RealName);

        exit.ShouldBe(2);
        stderr.ShouldContain("unknown option(s): --cli, --kind", Case.Sensitive);
    }

    [Fact]
    public void The_fixtures_verb_writes_the_committed_workbooks_byte_for_byte()
    {
        // The verb behind fixtures/README.md's reproducibility claim. FixtureIntegrityTests holds
        // the RECIPE to the committed packages; this holds the verb to the recipe, which is what
        // makes "run `fixtures` to rebuild them" a command rather than a sentence.
        using var scratch = ScratchDirectory.For("cli-fixtures");
        string output = scratch.Child("fixtures");

        (int exit, string stdout, string stderr) = Run("fixtures", "--out", output);

        exit.ShouldBe(0, stderr);

        foreach ((string fileName, byte[] content) in SampleWorkbooks.BuildAll())
        {
            string path = Path.Combine(output, fileName);
            File.Exists(path).ShouldBeTrue($"the verb wrote no {fileName}");
            File.ReadAllBytes(path).ShouldBe(content, $"{fileName} is not what the recipe built");
            stdout.ShouldContain(fileName, Case.Sensitive);
        }

        Directory.EnumerateFiles(output).Count().ShouldBe(
            SampleSet.All.Count,
            "the verb wrote a file the sample set does not declare");
    }

    /// <summary>
    /// Runs one command line through the tool's entry point with both console writers captured.
    /// </summary>
    /// <param name="args">The command line, verb first.</param>
    /// <returns>The exit code and everything the run printed.</returns>
    private static (int Exit, string StdOut, string StdErr) Run(params string[] args)
    {
        TextWriter previousOut = Console.Out;
        TextWriter previousError = Console.Error;
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);

        try
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
            return (Program.Main(args), stdout.ToString(), stderr.ToString());
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
        }
    }
}
