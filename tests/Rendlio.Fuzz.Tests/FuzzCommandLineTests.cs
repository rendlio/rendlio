namespace Rendlio.Fuzz.Tests;

/// <summary>
/// The command surface <c>.github/workflows/fuzz-nightly.yml</c> depends on. Driven in-process
/// through <see cref="Program.Run(string[], TextWriter, TextWriter)"/> so the assertions see the
/// exact bytes, the arrangement <c>tools/gen-features.Tests</c> uses.
/// </summary>
/// <remarks>
/// The one-argument form is deliberately never invoked here: it hands control to SharpFuzz, which
/// reads the process's stdin, and a test host's stdin is not ours to consume.
/// </remarks>
public class FuzzCommandLineTests
{
    [Fact]
    public void List_names_every_target_with_the_FS12_row_it_implements()
    {
        (int exit, string stdout, string stderr) = Invoke("--list");

        exit.ShouldBe(0);
        stderr.ShouldBeEmpty();
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            stdout.ShouldContain(target.Name);
            stdout.ShouldContain(target.SpecName);
        }
    }

    [Fact]
    public void List_prints_the_target_name_as_the_first_whitespace_separated_field_of_a_line()
    {
        // `--list` stopped being only "the targets, for humans" the moment fuzz-nightly.yml's
        // live probe started parsing it: the probe is `--list > file` then
        // `awk '{print $1}' file | grep -qx <Target>`, so FIELD POSITION is a CI contract.
        //
        // Nothing else pins it. Swapping {0} and {1} in Program.WriteTargets' format string — a
        // plausible cosmetic edit to a method whose own summary calls it human-facing — leaves
        // every other assertion in this file passing, because they only ask whether the name
        // appears somewhere in the buffer. Every matrix entry would then resolve live=false, all
        // eight targets would skip as "pending", and the nightly would report success having
        // fuzzed nothing.
        (int exit, string stdout, string stderr) = Invoke("--list");

        exit.ShouldBe(0);
        stderr.ShouldBeEmpty();

        // Split on any whitespace, as awk does — not on the single spaces the current format
        // happens to pad with.
        string[] firstFields =
        [
            .. stdout
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0]),
        ];

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            firstFields.ShouldContain(
                target.Name,
                $"'{target.Name}' is not the first field of any --list line. The nightly live probe "
                    + "reads field 1 of each line; a target that is not there resolves live=false "
                    + "and is skipped as though it had no entry point.");
        }
    }

    [Fact]
    public void Help_explains_both_invocations()
    {
        (int exit, string stdout, string stderr) = Invoke("--help");

        exit.ShouldBe(0);
        stdout.ShouldContain("<Target> <file>");
        stderr.ShouldBeEmpty();
    }

    [Fact]
    public void No_arguments_is_a_usage_error()
    {
        (int exit, _, string stderr) = Invoke();

        exit.ShouldBe(2);
        stderr.ShouldContain("usage:");
    }

    [Fact]
    public void More_than_two_arguments_is_a_usage_error()
    {
        (int exit, _, string stderr) = Invoke("OoxmlPackage", "one", "too-many");

        exit.ShouldBe(2);
        stderr.ShouldContain("usage:");
    }

    [Fact]
    public void An_unknown_target_is_a_usage_error_that_lists_the_real_ones()
    {
        // The workflow substitutes its matrix value verbatim, so a matrix that drifts from the
        // registry has to fail loudly rather than fuzz something else.
        (int exit, _, string stderr) = Invoke("SheetXML");

        exit.ShouldBe(2);
        stderr.ShouldContain("unknown target 'SheetXML'");
        stderr.ShouldContain("SheetXml");
    }

    [Fact]
    public void A_missing_input_file_is_a_usage_error()
    {
        (int exit, _, string stderr) = Invoke(
            "OoxmlPackage",
            Path.Combine(Path.GetTempPath(), "rendlio-fuzz-no-such-input"));

        exit.ShouldBe(2);
        stderr.ShouldContain("no such input file");
    }

    [Fact]
    public void Replaying_a_committed_seed_reports_what_the_engine_did_with_it()
    {
        // This is the reproduction command from fuzz-nightly.yml's triage step, run for real.
        string seed = RepoTree.Absolute(RepoTree.SeedsDirectory + "/WorkbookXml/minimal-workbook.xml");

        (int exit, string stdout, string stderr) = Invoke("WorkbookXml", seed);

        exit.ShouldBe(0);
        stderr.ShouldBeEmpty();
        stdout.ShouldStartWith("WorkbookXml: completed");
    }

    [Fact]
    public void Replaying_a_hostile_seed_names_the_warning_code_that_refused_it()
    {
        string seed = RepoTree.Absolute(RepoTree.SeedsDirectory + "/OoxmlPackage/traversal-part-names.xlsx");

        (int exit, string stdout, _) = Invoke("OoxmlPackage", seed);

        // A refusal is not a crash: the guard did its job, so the harness exits clean and says so.
        exit.ShouldBe(0);
        stdout.ShouldContain("W8005");
    }

    private static (int Exit, string Out, string Error) Invoke(params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exit = Program.Run(args, stdout, stderr);

        return (exit, stdout.ToString(), stderr.ToString());
    }
}
