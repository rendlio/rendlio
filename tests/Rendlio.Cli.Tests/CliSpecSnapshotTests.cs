using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rendlio.Report;
using SpecDiff = Rendlio.Tools.CliSpecEmitter.SpecDiff;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The FS-10 §8 snapshot gate: the committed <c>cli-spec.json</c> under
/// <c>spec/fixtures/PARSE/cli-spec-snapshot/</c> is what <see cref="CliSpec"/> renders from the
/// grammar, byte for byte, and the build wrote that same rendering beside the binary.
/// <para>
/// What it operationalizes is FS-10 §9, quoted in every drift failure below because the developer
/// who reddens this class is about to decide whether a surface change is deliberate: "From first
/// public release: flags are never repurposed; removals go through one minor version of deprecation
/// warnings; exit-code meanings never change; report/IR schema versioning per FS-09/FS-08." A
/// renamed flag, a moved default, a reworded help line or a re-described exit code all change the
/// rendering, and the snapshot stays red until FS-10 §2 is amended first and the file is
/// regenerated on purpose, as one reviewed change — <c>tools/cli-spec/README.md</c> has the
/// command, and so does every failure message here.
/// </para>
/// <para>
/// The version is held the other way round. The snapshot is compared with the rendering for the
/// <em>file's</em> own <c>version</c>, never the build's, so a release build stamped with
/// <c>-p:Version</c> (release.yml runs the whole suite that way) holds the surface and not the
/// number. In an unstamped build the two agree, and the artifact beside the binary is then
/// byte-identical to the snapshot.
/// </para>
/// <para>
/// <c>Category=SpecSnapshot</c> is the trait build.yml's "CLI spec snapshot check" step filters
/// on; this class is what gives that step something to run.
/// </para>
/// </summary>
[Trait("Category", "SpecSnapshot")]
public sealed class CliSpecSnapshotTests
{
    /// <summary>The fixture id spec/features.yaml lists under <c>F-PARSE-cli-convert</c>.</summary>
    private const string Fixture = "PARSE/cli-spec-snapshot";

    /// <summary>The deliberate act. Quoted in every drift failure and in the fixture's README.</summary>
    private const string RegenerateCommand =
        "dotnet run --project tools/cli-spec -- write spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json";

    /// <summary>The generator, whose doc comment quotes FS-10 §9, and the tool's README, which does too.</summary>
    private static readonly string[] SitesQuotingThePromise =
    [
        "src/Rendlio.Cli/CliSpec.cs",
        "tools/cli-spec/README.md",
    ];

    /// <summary>An option token — <c>--format</c>, <c>-o, --output &lt;path&gt;</c> yields the long form.</summary>
    private static readonly Regex OptionToken = new(@"--[a-z][a-z0-9-]*", RegexOptions.None);

    /// <summary>A backticked run, whatever is inside it.</summary>
    private static readonly Regex Backticked = new(@"`([^`]+)`", RegexOptions.None);

    /// <summary>A test method name as this project writes them: words joined by underscores.</summary>
    private static readonly Regex MethodName = new(@"^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$", RegexOptions.None);

    /// <summary>A run of whitespace, for reading a wrapped quotation as one line.</summary>
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.None);

    /// <summary>The <c>--filter "Name=Value"</c> of a <c>dotnet test</c> line in a workflow step.</summary>
    private static readonly Regex FilterExpression = new(@"--filter\s+""([A-Za-z]+)=([A-Za-z]+)""", RegexOptions.None);

    /// <summary>
    /// One surface change per FS-10 §9 clause, applied to the rendering as a text edit so the gate
    /// is shown red on the change itself rather than on a stale file: a flag repurposed by renaming,
    /// an exit-code meaning, a help line, a default, and a variable's name.
    /// </summary>
    public static TheoryData<string, string, string> SurfaceChanges { get; } = new()
    {
        { "a flag renamed", "\"long\": \"--deterministic\"", "\"long\": \"--reproducible\"" },
        { "an exit code re-described", "\"meaning\": \"clean\"", "\"meaning\": \"ok\"" },
        {
            "a help line reworded",
            "\"summary\": \"render a workbook to PDF, PDF/A-2b or PNG\"",
            "\"summary\": \"render a workbook to PDF\""
        },
        { "a default moved", "\"default\": \"150\"", "\"default\": \"96\"" },
        { "a variable renamed", "\"name\": \"NO_COLOR\"", "\"name\": \"NO_COLOUR\"" },
    };

    /// <summary>The committed snapshot.</summary>
    private static string SnapshotPath { get; } = Path.Combine(
        CliTestPaths.Root,
        "spec",
        "fixtures",
        Fixture.Replace('/', Path.DirectorySeparatorChar),
        CliSpec.FileName);

    /// <summary>The artifact the build writes beside <c>Rendlio.Cli.dll</c>, in this configuration.</summary>
    private static string ArtifactPath => Path.Combine(CliBinary.OutputDirectory(), CliSpec.FileName);

    // ---- the snapshot ------------------------------------------------------------------------

    [Fact]
    public void The_committed_snapshot_is_the_grammar_rendered_for_its_own_version()
    {
        byte[] committed = File.ReadAllBytes(SnapshotPath);
        string version = VersionOf(committed);
        byte[] generated = CliSpec.Utf8Bytes(version);

        committed.AsSpan().SequenceEqual(generated).ShouldBeTrue(Drift(committed, generated));
    }

    [Fact]
    public void The_tools_check_accepts_the_committed_snapshot()
    {
        // The same verdict through the tool a developer reaches for, so `check` and this class
        // cannot disagree about whether the snapshot is current.
        ToolRun run = Tool("check", SnapshotPath);

        run.ExitCode.ShouldBe(0, run.Stderr);
        run.Stdout.ShouldContain("matches what this build generates", Case.Sensitive);
        run.Stderr.ShouldBeEmpty();
    }

    [Fact]
    public void The_build_wrote_this_builds_rendering_beside_the_binary()
    {
        // tools/cli-spec's EmitCliSpec target, after every build of that project — which every build
        // of this one is, because this project references it for exactly this reason.
        File.Exists(ArtifactPath).ShouldBeTrue(
            $"'{ArtifactPath}' is missing. tools/cli-spec writes it after its own build, into the "
            + "referenced Rendlio.Cli's output directory; a build of tests/Rendlio.Cli.Tests or of "
            + "rendlio.sln leaves it there, and a bare build of src/Rendlio.Cli alone does not.");

        File.ReadAllBytes(ArtifactPath).ShouldBe(
            CliSpec.Utf8Bytes(),
            "the artifact beside the binary is not what this build's grammar renders, so the build "
            + "that wrote it is not the build that produced Rendlio.Cli.dll.");
    }

    [Fact]
    public void The_head_and_the_family_block_are_byte_exact_and_are_FS10_section_8s()
    {
        byte[] committed = File.ReadAllBytes(SnapshotPath);
        string version = VersionOf(committed);
        string text = Encoding.UTF8.GetString(committed);

        // FS-10 §8: `{"schemaVersion": 1, "binary": "rendlio", "family": {"product": "sheets",
        // "commandPrefix": "rendlio sheets"}, "version": …}` — the same four keys, in that order,
        // with the family block's two keys in its order, rendered the one way the serializer does.
        string head =
            "{\n"
            + "  \"schemaVersion\": 1,\n"
            + "  \"binary\": \"rendlio\",\n"
            + "  \"family\": {\n"
            + "    \"product\": \"sheets\",\n"
            + "    \"commandPrefix\": \"rendlio sheets\"\n"
            + "  },\n"
            + $"  \"version\": \"{version}\",\n";

        text.ShouldStartWith(head);

        // And the values are the document's own, read out of the one fenced block §8 carries rather
        // than typed here a second time: `binary` names the executable, the family block names what
        // a user types, and the two stay one keystroke apart by that block's say-so.
        using var documented = JsonDocument.Parse(Fs10Section8Block());
        using var snapshot = JsonDocument.Parse(committed);

        JsonElement expected = documented.RootElement;
        JsonElement actual = snapshot.RootElement;

        actual.GetProperty("schemaVersion").GetInt32().ShouldBe(expected.GetProperty("schemaVersion").GetInt32());
        actual.GetProperty("binary").GetString().ShouldBe(expected.GetProperty("binary").GetString());
        actual.GetProperty("family").GetProperty("product").GetString()
            .ShouldBe(expected.GetProperty("family").GetProperty("product").GetString());
        actual.GetProperty("family").GetProperty("commandPrefix").GetString()
            .ShouldBe(expected.GetProperty("family").GetProperty("commandPrefix").GetString());

        string[] documentedOrder = [.. expected.EnumerateObject().Select(static property => property.Name)];
        string[] renderedOrder = [.. actual.EnumerateObject().Select(static property => property.Name).Take(documentedOrder.Length)];
        renderedOrder.ShouldBe(documentedOrder, "the head of the spec is FS-10 §8's, key for key, in §8's order.");
    }

    [Fact]
    public void Every_command_FS10_section_1_lists_is_present_exactly_once_in_that_order()
    {
        // §1: "Commands: `convert`, `diagnose`, `license`, `fonts`, `version`."
        string line = CliTestPaths.Fs10Lines()
            .First(static line => line.Contains("Commands:", StringComparison.Ordinal));
        string[] documented =
        [
            .. Backticked.Matches(line[line.IndexOf("Commands:", StringComparison.Ordinal)..])
                .Select(static match => match.Groups[1].Value),
        ];

        using var snapshot = JsonDocument.Parse(File.ReadAllBytes(SnapshotPath));
        string[] rendered =
        [
            .. snapshot.RootElement.GetProperty("commands").EnumerateArray()
                .Select(static command => command.GetProperty("name").GetString()!),
        ];

        rendered.ShouldBe(documented, "the spec's commands are FS-10 §1's five, in §1's order, each once.");
    }

    [Fact]
    public void Every_option_FS10_section_2_defines_is_present_exactly_once_under_convert()
    {
        string[] documented = Fs10Section2Options();

        // Self-check: §2's table has nineteen rows carrying twenty-one options, so a handful means
        // this is reading the wrong section and a clean comparison would mean nothing.
        documented.Length.ShouldBeGreaterThan(15, $"read only {documented.Length} options out of FS-10 §2.");

        string[] rendered = OptionsOf(CliGrammar.Convert);

        foreach (string option in documented)
        {
            rendered.Count(name => string.Equals(name, option, StringComparison.Ordinal)).ShouldBe(
                1,
                $"FS-10 §2 defines {option}, and the snapshot renders it {rendered.Count(name => string.Equals(name, option, StringComparison.Ordinal))} "
                + "times under convert; every row of the table is in the spec exactly once.");
        }

        string[] sortedRendered = [.. rendered.Order(StringComparer.Ordinal)];
        string[] sortedDocumented = [.. documented.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        sortedRendered.ShouldBe(
            sortedDocumented,
            "a row in the spec that FS-10 §2 does not define is a flag this repo invented, and the "
            + "docs site would publish it.");

        // The row this front added last (RE-666's `--title`), named so a regression reads as one.
        rendered.ShouldContain("--title");
    }

    [Theory]
    [InlineData(CliGrammar.Diagnose)]
    [InlineData(CliGrammar.License)]
    [InlineData(CliGrammar.Fonts)]
    [InlineData(CliGrammar.Version)]
    public void Every_option_FS10_section_3_gives_a_command_is_present_exactly_once_under_it(string command)
    {
        // §3 gives each command one bullet and names its options on that line — in the grammar
        // (`rendlio sheets diagnose <input> [--report <path|->] [--culture …]`) or in its prose
        // (`--json` variant). Only the command's own grammar span and bare option spans are read:
        // the version bullet also spells `rendlio --version`, which is §1's top-level flag and not
        // an option of the command.
        string prefix = $"- `{CliGrammar.Binary} {CliGrammar.ProductSegment} {command}";
        string[] bullets =
        [
            .. CliTestPaths.Fs10Section(3).Split('\n')
                .Where(line => line.StartsWith(prefix, StringComparison.Ordinal)),
        ];
        bullets.ShouldNotBeEmpty($"FS-10 §3 has no bullet for '{command}'.");

        string[] documented =
        [
            .. bullets
                .SelectMany(static line => Backticked.Matches(line).Select(static match => match.Groups[1].Value))
                .Where(span => span.StartsWith($"{CliGrammar.Binary} {CliGrammar.ProductSegment} {command}", StringComparison.Ordinal)
                    || span.StartsWith("--", StringComparison.Ordinal))
                .SelectMany(static span => OptionToken.Matches(span).Select(static match => match.Value))
                .Distinct(StringComparer.Ordinal),
        ];

        string[] rendered = OptionsOf(command);

        foreach (string option in documented)
        {
            rendered.Count(name => string.Equals(name, option, StringComparison.Ordinal)).ShouldBe(
                1,
                $"FS-10 §3 gives {command} {option}, and the snapshot does not render it exactly once there.");
        }

        // What the spec renders beyond §3's own line is the grammar's, and the grammar documents
        // its one departure: `fonts list` carries --use-system-fonts under FS-10 OPEN-7.
        string[] extra = [.. rendered.Except(documented, StringComparer.Ordinal)];
        string[] allowed = string.Equals(command, CliGrammar.Fonts, StringComparison.Ordinal)
            ? [CliGrammar.UseSystemFontsOption]
            : [];
        extra.ShouldBe(allowed, $"'{command}' renders options FS-10 §3 does not give it.");

        rendered.ShouldBe(
            [.. CliGrammar.OptionTableFor(command).Select(static option => option.Name)],
            $"the snapshot's '{command}' options are not the grammar's rows in the grammar's order.");
    }

    [Fact]
    public void The_max_memory_row_states_the_engines_default_and_not_the_disputed_cell()
    {
        // FS-10 OPEN-3: §2's cell prints `1024` MB; FS-12 §5, the single source of truth for every
        // limit, gives the row `unset (no cap)`, and that is what the engine applies. The spec says
        // what a run does. When OPEN-3 is settled the other way, this test and the row change
        // together, deliberately.
        using var snapshot = JsonDocument.Parse(File.ReadAllBytes(SnapshotPath));
        JsonElement row = Option(snapshot.RootElement, CliGrammar.Convert, "--max-memory");

        row.GetProperty("default").ValueKind.ShouldBe(JsonValueKind.Null);
        row.GetProperty("envVar").GetString().ShouldBe("RENDLIO_MAX_MEMORY");
        row.GetProperty("description").GetString()!.ShouldContain("no cap", Case.Sensitive);
    }

    [Fact]
    public void The_snapshot_is_ascii_lf_two_space_indented_and_ends_in_one_newline_without_a_bom()
    {
        byte[] bytes = File.ReadAllBytes(SnapshotPath);

        bytes.Length.ShouldBeGreaterThan(3);
        (bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).ShouldBeFalse(
            "the snapshot starts with a UTF-8 BOM; .editorconfig and the emitter both say none.");
        bytes.ShouldNotContain((byte)'\r', "the snapshot carries CR; the emitter writes LF on every host.");
        bytes.ShouldAllBe(static value => value < 0x80, "the snapshot carries a non-ASCII byte; every string in the grammar is ASCII.");
        bytes[^1].ShouldBe((byte)'\n', "the snapshot does not end in a newline.");
        bytes[^2].ShouldNotBe((byte)'\n', "the snapshot ends in more than one newline.");

        string[] lines = Encoding.ASCII.GetString(bytes).Split('\n');
        foreach (string line in lines)
        {
            line.ShouldBe(line.TrimEnd(), "a line carries trailing whitespace.");
            ((line.Length - line.TrimStart(' ').Length) % 2).ShouldBe(0, $"'{line}' is not indented by a multiple of two spaces.");
        }
    }

    // ---- the gate, shown red -----------------------------------------------------------------

    [Theory]
    [MemberData(nameof(SurfaceChanges))]
    public void A_surface_change_reddens_the_check_and_the_failure_quotes_the_stability_promise(
        string change,
        string before,
        string after)
    {
        string rendering = CliSpec.Render();

        // Self-check: the edit has to land exactly once, or the cell is not about one row.
        Occurrences(rendering, before).ShouldBe(1, $"'{before}' has to appear once in the rendering for the '{change}' cell to name one row.");

        using var scratch = new Scratch();
        string path = scratch.File(CliSpec.FileName);
        File.WriteAllBytes(path, Utf8NoBom.GetBytes(rendering.Replace(before, after, StringComparison.Ordinal)));

        ToolRun run = Tool("check", path);

        run.ExitCode.ShouldBe(1, $"{change} left the check green.\n{run.Stdout}{run.Stderr}");
        run.Stderr.ShouldContain(
            CliSpec.StabilityPromise,
            Case.Sensitive,
            "the developer who reddened the snapshot has to read FS-10 §9 before \"fixing\" the test.");
        run.Stderr.ShouldContain("FS-10 section 9", Case.Sensitive);
        run.Stderr.ShouldContain("first difference at line", Case.Sensitive);
        run.Stderr.ShouldContain(after, Case.Sensitive, "the failure quotes the file's side of the first differing line.");
        run.Stderr.ShouldContain(before, Case.Sensitive, "the failure quotes the generated side of the first differing line.");
        run.Stderr.ShouldContain("amend FS-10 section 2 first", Case.Sensitive);
        run.Stderr.ShouldContain($"cli-spec write {path}", Case.Sensitive, "the failure says how to regenerate, deliberately.");
    }

    [Fact]
    public void A_snapshot_with_the_right_lines_and_the_wrong_bytes_is_still_drift()
    {
        // CRLF and a BOM are the two byte-level ways a snapshot can stop being the emitter's while
        // reading identically line by line; the check compares bytes and says so.
        string rendering = CliSpec.Render();

        using var scratch = new Scratch();
        string crlf = scratch.File("crlf.json");
        File.WriteAllBytes(crlf, Utf8NoBom.GetBytes(rendering.Replace("\n", "\r\n", StringComparison.Ordinal)));
        string bom = scratch.File("bom.json");
        File.WriteAllBytes(bom, [0xEF, 0xBB, 0xBF, .. Utf8NoBom.GetBytes(rendering)]);

        ToolRun crlfRun = Tool("check", crlf);
        crlfRun.ExitCode.ShouldBe(1, crlfRun.Stdout);
        crlfRun.Stderr.ShouldContain("differs from what this build generates", Case.Sensitive);

        ToolRun bomRun = Tool("check", bom);
        bomRun.ExitCode.ShouldBe(1, bomRun.Stdout);
        bomRun.Stderr.ShouldContain("differs from what this build generates", Case.Sensitive);
    }

    // ---- the tool ----------------------------------------------------------------------------

    [Fact]
    public void Write_puts_this_builds_rendering_at_the_path_and_is_idempotent()
    {
        using var scratch = new Scratch();
        string path = Path.Combine(scratch.Directory, "nested", CliSpec.FileName);

        ToolRun first = Tool("write", path);
        first.ExitCode.ShouldBe(0, first.Stderr);
        first.Stdout.ShouldContain("wrote", Case.Sensitive);
        File.ReadAllBytes(path).ShouldBe(CliSpec.Utf8Bytes());

        // A build that changed nothing leaves the artifact alone, which is what keeps its timestamp
        // from advancing on every build of tools/cli-spec.
        ToolRun second = Tool("write", path);
        second.ExitCode.ShouldBe(0, second.Stderr);
        second.Stdout.ShouldContain("up to date", Case.Sensitive);
        File.ReadAllBytes(path).ShouldBe(CliSpec.Utf8Bytes());
    }

    [Fact]
    public void Check_reports_an_unreadable_file_as_exit_2_and_a_bad_command_line_as_exit_3()
    {
        using var scratch = new Scratch();

        ToolRun missing = Tool("check", Path.Combine(scratch.Directory, "absent.json"));
        missing.ExitCode.ShouldBe(2);
        missing.Stderr.ShouldContain("not found", Case.Sensitive);

        string versionless = scratch.File("versionless.json");
        File.WriteAllBytes(versionless, Utf8NoBom.GetBytes("{}\n"));
        ToolRun noVersion = Tool("check", versionless);
        noVersion.ExitCode.ShouldBe(2);
        noVersion.Stderr.ShouldContain("'version'", Case.Sensitive);

        string notJson = scratch.File("not.json");
        File.WriteAllBytes(notJson, Utf8NoBom.GetBytes("not json\n"));
        Tool("check", notJson).ExitCode.ShouldBe(2);

        Tool().ExitCode.ShouldBe(3);
        Tool("write").ExitCode.ShouldBe(3);
        Tool("frobnicate", "x").ExitCode.ShouldBe(3);
        Tool("check", "a", "b").ExitCode.ShouldBe(3);

        ToolRun help = Tool("--help");
        help.ExitCode.ShouldBe(0);
        help.Stdout.ShouldContain("usage:", Case.Sensitive);
        help.Stdout.ShouldContain("cli-spec write <path>", Case.Sensitive);
        help.Stdout.ShouldContain("cli-spec check <path>", Case.Sensitive);
    }

    [Fact]
    public void Check_holds_the_surface_and_not_the_number()
    {
        // release.yml runs the suite with -p:Version set to the tag, so `check` compares a file with
        // the rendering for the FILE's own version: the surface is what is held, the number is the
        // file's. Both READMEs say so; this is the row that makes it a measured contract rather than
        // a described one, and the two rows above cannot — their files all carry this build's version.
        const string other = "7.7.7-rc.1";
        RendlioBuild.Version.ShouldNotBe(other, "the cell is about a version that is not this build's.");

        using var scratch = new Scratch();
        string current = scratch.File("other-version.json");
        File.WriteAllBytes(current, CliSpec.Utf8Bytes(other));

        ToolRun match = Tool("check", current);
        match.ExitCode.ShouldBe(0, match.Stderr);
        match.Stdout.ShouldContain($"(version {other})", Case.Sensitive, "check names the version it rendered for, which is the file's.");
        match.Stderr.ShouldBeEmpty();

        // The same file with one help line reworded: the number is still the file's, the surface is
        // no longer this build's, and the surface is what reddens.
        const string before = "\"description\": \"write the canonical layout IR here; diagnostic\"";
        const string after = "\"description\": \"write the canonical layout IR here; for diagnosis\"";
        string rendering = CliSpec.Render(other);
        Occurrences(rendering, before).ShouldBe(1, "the edit has to land on one row.");

        string drifted = scratch.File("other-version-drifted.json");
        File.WriteAllBytes(drifted, Utf8NoBom.GetBytes(rendering.Replace(before, after, StringComparison.Ordinal)));

        ToolRun drift = Tool("check", drifted);
        drift.ExitCode.ShouldBe(1, drift.Stdout);
        drift.Stderr.ShouldContain(CliSpec.StabilityPromise, Case.Sensitive);
        drift.Stderr.ShouldContain("first difference at line", Case.Sensitive);
        drift.Stderr.ShouldContain(after, Case.Sensitive);
        drift.Stderr.ShouldContain(before, Case.Sensitive);
        drift.Stderr.ShouldNotContain(other, Case.Sensitive, "the version line is not what differs, so the report does not quote it.");
    }

    [Fact]
    public void The_drift_report_names_a_bom_or_crlf_before_any_line_and_reads_the_version_past_a_bom()
    {
        // SpecDiff is what `check` and The_committed_snapshot_is_the_grammar_rendered_for_its_own_version
        // both put in front of the developer who reddened the gate. A BOM and CRLF read identically
        // line by line, so a line comparison would quote two lines that print the same; each is named
        // by its byte instead, and the version is read past a BOM so that the verdict is drift (exit
        // 1) rather than "not a spec" (exit 2).
        byte[] generated = CliSpec.Utf8Bytes();
        string text = CliSpec.Render();

        byte[] bom = [0xEF, 0xBB, 0xBF, .. generated];
        SpecDiff.StartsWithBom(bom).ShouldBeTrue();
        SpecDiff.StartsWithBom(generated).ShouldBeFalse();
        SpecDiff.VersionOf(bom).ShouldBe(
            RendlioBuild.Version,
            "the version is read past a BOM, so a file that differs by three bytes is drift and not unreadable.");
        SpecDiff.Describe(bom, generated).ShouldBe("the file starts with a UTF-8 byte-order mark; the generated spec carries none");

        byte[] crlf = Utf8NoBom.GetBytes(text.Replace("\n", "\r\n", StringComparison.Ordinal));
        SpecDiff.Describe(crlf, generated).ShouldBe("the file has CRLF line endings; the generated spec is LF on every host");

        // And through the tool, so the sentence is what reaches stderr.
        using var scratch = new Scratch();
        string path = scratch.File("bom.json");
        File.WriteAllBytes(path, bom);
        ToolRun run = Tool("check", path);
        run.ExitCode.ShouldBe(1, run.Stdout);
        run.Stderr.ShouldContain("byte-order mark", Case.Sensitive);

        // One line changed: the 1-based line number and both sides, the file's first.
        string[] lines = text.Split('\n');
        int index = Array.FindIndex(lines, static line => line.Contains("\"long\": \"--dpi\"", StringComparison.Ordinal));
        index.ShouldBeGreaterThan(0);
        string[] changed = [.. lines];
        changed[index] = changed[index].Replace("--dpi", "--resolution", StringComparison.Ordinal);

        string described = SpecDiff.Describe(Utf8NoBom.GetBytes(string.Join('\n', changed)), generated);
        described.ShouldStartWith($"first difference at line {(index + 1).ToString(CultureInfo.InvariantCulture)}:");
        described.ShouldContain($"file:      {changed[index]}", Case.Sensitive);
        described.ShouldContain($"generated: {lines[index]}", Case.Sensitive);

        // A file that lost its final newline reads line for line as the rendering and is one line
        // short of it; the report says so in counts rather than quoting a blank first difference.
        SpecDiff.Describe(Utf8NoBom.GetBytes(text.TrimEnd('\n')), generated).ShouldBe(
            $"the file has {(lines.Length - 1).ToString(CultureInfo.InvariantCulture)} lines where the generated spec has "
            + $"{lines.Length.ToString(CultureInfo.InvariantCulture)}; the shorter is a prefix of the longer");
    }

    // ---- the promise -------------------------------------------------------------------------

    [Fact]
    public void The_stability_promise_is_FS10_section_9_verbatim()
    {
        // §9 is one sentence, and the constant the generator's doc comment and the check's failure
        // both quote has to be that sentence rather than a paraphrase of it.
        CliTestPaths.Fs10Section(9).Trim().ShouldBe(
            CliSpec.StabilityPromise,
            "CliSpec.StabilityPromise and FS-10 §9 have to be the same sentence.");
    }

    [Fact]
    public void The_promise_is_quoted_where_the_generator_and_the_tool_are_read()
    {
        // Quoted at both sites the WI names — the generator's doc comment and the snapshot failure
        // (measured on the tool's output by the theory above) — and at the README that tells a
        // developer how to regenerate. A wrapped quotation is read as one line.
        foreach (string source in SitesQuotingThePromise)
        {
            string prose = Whitespace.Replace(Read(source).Replace("///", " ", StringComparison.Ordinal), " ");
            prose.ShouldContain(
                CliSpec.StabilityPromise,
                Case.Sensitive,
                $"{source} no longer quotes FS-10 §9 verbatim.");
        }
    }

    // ---- the fixture's README ----------------------------------------------------------------

    [Fact]
    public void The_fixture_readme_names_real_tests_the_regeneration_command_and_its_FS10_row()
    {
        string readme = Read($"spec/fixtures/{Fixture}/README.md");

        readme.ShouldContain(RegenerateCommand, Case.Sensitive);
        readme.ShouldContain(CliSpec.FileName, Case.Sensitive);

        // FS-10's Fixtures table names this directory for `CLI/spec-snapshot`, under the
        // `CLI/<name>` → `<AREA>/cli-<name>` mapping the table records.
        Read("docs/FS/FS-10-cli.md").ShouldContain(
            $"| CLI/spec-snapshot | `spec/fixtures/{Fixture}` |",
            Case.Sensitive);

        string[] named =
        [
            .. Section(readme, "## Assertions")
                .Split('`')
                // Odd indices are the backticked spans: `a `x` b `y` c` splits to [a, x, b, y, c].
                .Where(static (span, index) => index % 2 == 1)
                .Where(static span => MethodName.IsMatch(span))
                .Distinct(StringComparer.Ordinal),
        ];

        named.Length.ShouldBeGreaterThan(
            10,
            "the §Assertions section names every test in the two classes; a handful would mean the "
            + "extraction stopped matching rather than that the list shrank.");

        string[] declared =
        [
            .. typeof(CliSpecSnapshotTests).Assembly.GetTypes()
                .SelectMany(static type => type.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Select(static method => method.Name),
        ];

        string[] missing = [.. named.Where(name => !declared.Contains(name, StringComparer.Ordinal))];
        missing.ShouldBeEmpty(
            $"spec/fixtures/{Fixture}/README.md §Assertions names {missing.Length} method(s) this "
            + $"assembly does not declare: {string.Join(", ", missing)}.");
    }

    // ---- the CI step -------------------------------------------------------------------------

    [Fact]
    public void The_ci_steps_filter_selects_this_class_by_the_trait_it_carries()
    {
        // build.yml's "CLI spec snapshot check" is a filtered re-run of this project, and `dotnet
        // test` given a filter that matches nothing prints "No test matches" and exits 0 — so the
        // step is vacuous the moment its filter and this class's trait disagree, and green while it
        // is. The filter is read from the workflow and the trait from the class, so neither can be
        // renamed without the other noticing.
        string[] step = WorkflowStep("CLI spec snapshot check");
        string run = Whitespace.Replace(string.Join(' ', step), " ");

        run.ShouldContain("dotnet test tests/Rendlio.Cli.Tests", Case.Sensitive, "the step runs this project.");

        Match filter = FilterExpression.Match(run);
        filter.Success.ShouldBeTrue($"the step carries no --filter \"Name=Value\": {run}");

        (string Name, string Value)[] traits =
        [
            .. typeof(CliSpecSnapshotTests).GetCustomAttributesData()
                .Where(static attribute => attribute.AttributeType == typeof(TraitAttribute))
                .Select(static attribute => (
                    (string)attribute.ConstructorArguments[0].Value!,
                    (string)attribute.ConstructorArguments[1].Value!)),
        ];

        traits.ShouldContain(
            (filter.Groups[1].Value, filter.Groups[2].Value),
            $"build.yml filters on {filter.Value} and this class carries no such trait, so the step would select nothing and exit 0.");
    }

    // ---- helpers -----------------------------------------------------------------------------

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>What one in-process tool invocation produced, LF-normalised.</summary>
    private sealed record ToolRun(int ExitCode, string Stdout, string Stderr);

    /// <summary>
    /// Runs <c>tools/cli-spec</c> in process, the arrangement gen-features.Tests and test-gate.Tests
    /// use, so the host's console configuration is not part of the verdict. Fully qualified because
    /// this namespace sits inside <c>Rendlio.Cli</c>, whose own entry point is also <c>Program</c>.
    /// </summary>
    private static ToolRun Tool(params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exitCode = Rendlio.Tools.CliSpecEmitter.Program.Run(args, stdout, stderr);
        return new ToolRun(exitCode, Normalize(stdout.ToString()), Normalize(stderr.ToString()));
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The drift message: what differs, FS-10 §9, and the deliberate way to move the snapshot.</summary>
    private static string Drift(byte[] committed, byte[] generated) =>
        $"spec/fixtures/{Fixture}/{CliSpec.FileName} differs from what this build's grammar renders. "
        + Rendlio.Tools.CliSpecEmitter.SpecDiff.Describe(committed, generated)
        + $"\nFS-10 section 9: {CliSpec.StabilityPromise}"
        + "\nA difference is a CLI surface change. Amend FS-10 section 2 first, then regenerate deliberately with "
        + $"'{RegenerateCommand}' and review the diff against that promise.";

    /// <summary>The <c>version</c> a spec document carries.</summary>
    private static string VersionOf(byte[] spec)
    {
        using var document = JsonDocument.Parse(spec);
        document.RootElement.TryGetProperty("version", out JsonElement version).ShouldBeTrue(
            "the spec carries no 'version'; the check renders for the file's own version and has nothing to render for.");
        version.ValueKind.ShouldBe(JsonValueKind.String);
        return version.GetString()!;
    }

    /// <summary>The one <c>```json</c> block of FS-10 §8, which is the shape of the head.</summary>
    private static string Fs10Section8Block()
    {
        string[] lines = CliTestPaths.Fs10Section(8).Split('\n');
        int open = Array.FindIndex(lines, static line => string.Equals(line, "```json", StringComparison.Ordinal));
        Assert.True(open >= 0, "FS-10 §8 carries no ```json block.");
        int close = Array.FindIndex(lines, open + 1, static line => line.StartsWith("```", StringComparison.Ordinal));
        Assert.True(close > open, "FS-10 §8's ```json block is unterminated.");
        return string.Join('\n', lines[(open + 1)..close]);
    }

    /// <summary>Every option FS-10 §2 defines: the table's first-cell tokens, plus the <c>-o</c> prose bullet.</summary>
    private static string[] Fs10Section2Options()
    {
        List<string> names = [];
        foreach (string line in CliTestPaths.Fs10Section(2).Split('\n'))
        {
            if (!line.StartsWith('|'))
            {
                continue;
            }

            string[] cells = line.Split('|');
            if (cells.Length < 3)
            {
                continue;
            }

            names.AddRange(OptionToken.Matches(cells[1]).Select(static match => match.Value));
        }

        // §2 states the output option above the table rather than in it, because it is required
        // rather than optional. It is still one of the options the spec has to carry.
        if (CliTestPaths.Fs10Section(2).Contains(
                $"`{CliGrammar.ShortOutputOption}, {CliGrammar.OutputOption} <path>`",
                StringComparison.Ordinal))
        {
            names.Add(CliGrammar.OutputOption);
        }

        return [.. names];
    }

    /// <summary>The <c>long</c> names of one command's options in the committed snapshot, in order.</summary>
    private static string[] OptionsOf(string command)
    {
        using var snapshot = JsonDocument.Parse(File.ReadAllBytes(SnapshotPath));
        return
        [
            .. Command(snapshot.RootElement, command).GetProperty("options").EnumerateArray()
                .Select(static option => option.GetProperty("long").GetString()!),
        ];
    }

    private static JsonElement Command(JsonElement root, string name) =>
        root.GetProperty("commands").EnumerateArray()
            .Single(command => string.Equals(command.GetProperty("name").GetString(), name, StringComparison.Ordinal));

    private static JsonElement Option(JsonElement root, string command, string name) =>
        Command(root, command).GetProperty("options").EnumerateArray()
            .Single(option => string.Equals(option.GetProperty("long").GetString(), name, StringComparison.Ordinal));

    private static int Occurrences(string text, string needle)
    {
        int count = 0;
        for (int at = text.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>A repo-relative file, LF-normalised.</summary>
    private static string Read(string relativePath) => Normalize(File.ReadAllText(
        Path.Combine(CliTestPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)),
        Encoding.UTF8));

    /// <summary>The body under a markdown heading, up to the next heading of the same level.</summary>
    private static string Section(string markdown, string heading)
    {
        string[] lines = markdown.Split('\n');
        int start = Array.IndexOf(lines, heading);
        Assert.True(start >= 0, $"No '{heading}' heading.");
        int end = Array.FindIndex(lines, start + 1, static line => line.StartsWith("## ", StringComparison.Ordinal));
        return string.Join('\n', lines[(start + 1)..(end < 0 ? lines.Length : end)]);
    }

    /// <summary>
    /// One named step of <c>.github/workflows/build.yml</c>, from its <c>- name:</c> line to the
    /// next step's, comment lines dropped.
    /// </summary>
    private static string[] WorkflowStep(string name)
    {
        string[] lines = Read(".github/workflows/build.yml").Split('\n');
        int start = Array.FindIndex(lines, line => string.Equals(line.TrimStart(), $"- name: {name}", StringComparison.Ordinal));
        Assert.True(start >= 0, $"build.yml has no step named '{name}'.");
        int end = Array.FindIndex(lines, start + 1, static line => line.TrimStart().StartsWith("- name:", StringComparison.Ordinal));

        return [.. lines[start..(end < 0 ? lines.Length : end)].Where(static line => !line.TrimStart().StartsWith('#'))];
    }

    /// <summary>A throwaway directory of this test's own, removed on dispose.</summary>
    private sealed class Scratch : IDisposable
    {
        internal Scratch()
        {
            Directory = Path.Combine(Path.GetTempPath(), "rendlio-cli-spec-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(Directory);
        }

        internal string Directory { get; }

        internal string File(string name) => Path.Combine(Directory, name);

        public void Dispose()
        {
            try
            {
                System.IO.Directory.Delete(Directory, recursive: true);
            }
            catch (IOException)
            {
                // A stray handle on a temp tree must never fail a test.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
