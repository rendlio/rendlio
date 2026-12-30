using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>tools/private-inputs/private-inputs.ps1</c>, the instrument that identifies a set of files a
/// local acceptance run measures. FS-13 §1.1 keeps those files out of this repository and the
/// maintainer's register of them is not published, so what a build can hold is the instrument's own
/// control and the claims its documentation makes about which of its exit codes a build holds.
/// </summary>
public sealed class PrivateInputsRecordTests
{
    /// <summary>The instrument — PowerShell, not a project: nothing in the solution builds it.</summary>
    private const string Script = "tools/private-inputs/private-inputs.ps1";

    /// <summary>The instrument's own documentation.</summary>
    private const string Readme = "tools/private-inputs/README.md";

    /// <summary>The manifest line, which is what a set digest is taken over.</summary>
    private const string ManifestLineShape = "<sha256>  <length>  <name>";

    /// <summary>
    /// The self-test is four small files and a few hashes, so this is a diagnosis and no measurement. Two minutes
    /// were too few with the computer at work: it takes one or two seconds, and once it took longer than that.
    /// </summary>
    private const int PatienceMilliseconds = 600_000;

    /// <summary>
    /// How many checks the control ran when this floor was set. A floor in the shape
    /// <c>spec/test-assemblies.json</c> uses, and for the same reason: adding a check costs nothing,
    /// and losing one has to be a deliberate edit here rather than a control that quietly got
    /// smaller.
    /// </summary>
    private const int SelfTestChecks = 13;

    /// <summary>This suite, by the path the instrument's documentation names it by.</summary>
    private const string RecordSuite = "tests/Rendlio.Harness.Cli.Tests/PrivateInputsRecordTests.cs";

    /// <summary>The suite the same section names as what holds the mode dispatch's exit codes.</summary>
    private const string ToolSuite = "tests/Rendlio.Harness.Cli.Tests/PrivateInputsToolTests.cs";

    /// <summary>The heading whose section claims a build, rather than a person, holds those codes.</summary>
    private const string CoverageHeading = "## 4. What runs on every build, and what only a registered set can answer";

    /// <summary>
    /// How many tests <see cref="ToolSuite"/> held when <see cref="CoverageHeading"/> was written. A
    /// floor for the same reason as <see cref="SelfTestChecks"/>, and a sharper one: the section's
    /// claim is "every test in it", which is true of a suite with one test left and true of an empty
    /// one. <c>spec/test-assemblies.json</c> floors the assembly, not this class.
    /// </summary>
    private const int ToolSuiteTests = 8;

    /// <summary>A repo file, read whole.</summary>
    /// <param name="relative">Its forward-slashed path from the repo root.</param>
    /// <returns>The text.</returns>
    private static string Text(string relative) =>
        File.ReadAllText(Path.Combine(TestCorpus.RepoRoot, relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>One section of a markdown document — its heading included, up to the next heading.</summary>
    /// <param name="relative">The document's forward-slashed path from the repo root.</param>
    /// <param name="heading">The section's heading line.</param>
    /// <returns>The section's text.</returns>
    private static string Section(string relative, string heading)
    {
        string[] lines = Text(relative).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith(heading, StringComparison.Ordinal));
        start.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{relative} no longer has a '{heading}' section, so this suite is reading nothing. If "
                + "the section was renamed, move these assertions with it rather than letting them "
                + "pass over an empty string.");

        int end = Array.FindIndex(lines, start + 1, line => line.StartsWith("## ", StringComparison.Ordinal));
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    [Fact]
    public void The_manifest_line_the_readme_describes_is_the_line_the_instrument_writes()
    {
        Text(Readme).ShouldContain(
            ManifestLineShape,
            Case.Sensitive,
            customMessage: $"{Readme} is the instrument's documentation and must state the same line.");

        // The documents describe a format; this is the one place it is produced. Two spaces between
        // the columns, and the columns in that order: a change to either silently re-bases every
        // digest the register states, and the sets it identifies are not in this repository to
        // re-measure.
        Text(Script).ShouldContain(
            "'{0}  {1}  {2}' -f $entry.sha256, $entry.length, $entry.name",
            Case.Sensitive,
            customMessage: $"{Script} no longer writes the manifest line the documents describe.");
    }

    [Fact]
    public void The_instruments_self_test_constant_is_the_digest_its_readme_derives_by_hand()
    {
        Match constant = Regex.Match(Text(Script), @"^\$SelfTestDigest = '(?<hex>[0-9a-f]{64})'$", RegexOptions.Multiline);

        constant.Success.ShouldBeTrue(
            $"{Script} states its control digest as a constant so the recipe cannot move under it "
                + "unnoticed. This suite reads that constant by name.");

        Text(Readme).ShouldContain(
            constant.Groups["hex"].Value,
            Case.Sensitive,
            customMessage: $"{Readme} works the control digest out by hand from four known files — "
                + "the one derivation of this recipe that needs no PowerShell. If it no longer "
                + "carries the constant the script holds itself to, the by-hand check has stopped "
                + "checking the script.");
    }

    [Fact]
    public void The_instrument_passes_its_own_self_test()
    {
        (int exit, string output) = RunSelfTest();

        output.ShouldContain(
            "SELF-TEST PASSED",
            Case.Sensitive,
            customMessage: $"{Script}'s control did not pass.\n{output}");

        exit.ShouldBe(0, $"{Script} -SelfTest exited {exit}.\n{output}");

        // A control that ran NO check still prints that banner and still exits 0, so the two
        // assertions above hold over an empty self-test. Count what it reported.
        output.Split('\n')
            .Count(line => line.TrimStart().StartsWith("PASS ", StringComparison.Ordinal))
            .ShouldBeGreaterThanOrEqualTo(
                SelfTestChecks,
                $"{Script}'s control reported fewer than the {SelfTestChecks} checks it held when "
                    + "this floor was set. The instrument has no other control — the sets it "
                    + $"identifies are not in this repository — so a shrinking one is the failure.\n{output}");
    }

    [Fact]
    public void The_section_that_moves_the_exit_codes_onto_a_build_names_the_suites_that_hold_them()
    {
        string section = Section(Readme, CoverageHeading);

        // Both directions, because a citation that only points one way is what went stale here
        // before: §4 once closed with "the exit codes of the four modes, which are a person's
        // command", a sentence made false inside its own change by the suite that landed below it,
        // and the suite's own remarks then quoted the retired sentence in the present tense. What
        // stops that recurring is not the wording — it is that each side names the other by path, so
        // renaming or deleting either reddens instead of leaving a document describing a tree that
        // has moved on.
        string[] suites = [RecordSuite, ToolSuite];
        foreach (string suite in suites)
        {
            section.ShouldContain(
                suite,
                Case.Sensitive,
                customMessage: $"{Readme} §4 claims the instrument's exit codes are held by a build "
                    + $"rather than by somebody's command. It must name what holds them, and {suite} "
                    + "is no longer named. An unattributed claim of coverage is the one that cannot "
                    + "be checked when it stops being true.");

            File.Exists(Path.Combine(TestCorpus.RepoRoot, suite.Replace('/', Path.DirectorySeparatorChar)))
                .ShouldBeTrue(
                    $"{Readme} §4 names {suite} as a suite that runs on every build, and no such file "
                        + "is in the tree.");
        }

        Text(ToolSuite).ShouldContain(
            Readme,
            Case.Sensitive,
            customMessage: $"{ToolSuite} no longer cites {Readme}, whose §4 points at it. The "
                + "section would then be the only side of the pair, and nothing would notice the "
                + "next time it went false.");
    }

    [Fact]
    public void Every_test_in_the_suite_that_section_names_asserts_the_code_that_came_back()
    {
        string source = Text(ToolSuite).Replace("\r\n", "\n", StringComparison.Ordinal);

        // One block per test, from its attribute to the next one. The attribute is the boundary and
        // not the signature because two of the eight are theories, whose InlineData rows sit between
        // the two — and those rows are the cases the claim is really about.
        MatchCollection attributes = Regex.Matches(source, @"^    \[(Fact|Theory)\]$", RegexOptions.Multiline);

        attributes.Count.ShouldBeGreaterThanOrEqualTo(
            ToolSuiteTests,
            $"{ToolSuite} holds fewer than the {ToolSuiteTests} tests it held when {Readme} §4 was "
                + "written. The assertion below says 'every test in it' — which an empty suite "
                + "satisfies — so the count is floored here rather than left to the sentence.");

        List<string> silent = [];
        for (int at = 0; at < attributes.Count; at++)
        {
            int start = attributes[at].Index;
            int end = at + 1 < attributes.Count ? attributes[at + 1].Index : source.Length;
            string block = source[start..end];

            // The two shapes a driven run takes in that suite: asserted inline off the tuple's Exit,
            // or deconstructed into an int first. Both of its drivers — RunTool and RunUnderCulture —
            // hand back (int Exit, string Output), so the deconstruction is the general form and the
            // identifier it binds is what the assertion has to name.
            bool asserted = Regex.IsMatch(block, @"\.Exit\.Should(Be|NotBe)\(")
                || Regex.Matches(block, @"\(int (?<code>\w+), string \w+\) = Run\w*\(")
                    .Any(run => Regex.IsMatch(block, $@"\b{run.Groups["code"].Value}\.Should(Be|NotBe)\("));

            if (!asserted)
            {
                Match name = Regex.Match(block, @"public void (?<name>\w+)\(");
                silent.Add(name.Success ? name.Groups["name"].Value : $"the block at offset {start}");
            }
        }

        silent.ShouldBeEmpty(
            $"{Readme} §4 states that every test in {ToolSuite} asserts the code that came back, and "
                + $"{silent.Count} do(es) not: {string.Join(", ", silent)}. Either assert the exit "
                + "code there or stop §4 claiming a build holds it — the codes are a published "
                + $"contract in {Readme} §2, and a test that drives the instrument without reading "
                + "the code it returned cannot tell 2 from 1.");
    }

    /// <summary>
    /// Runs the instrument's own control as a <c>pwsh</c> child. The script opens
    /// <c>#Requires -Version 7</c>, so a box without PowerShell 7 cannot run the instrument at all:
    /// this fails rather than skipping, exactly as <c>ColumnFitToolTests</c> does for the other
    /// PowerShell instrument in this repository.
    /// </summary>
    /// <returns>The child's exit code and everything it wrote.</returns>
    private static (int Exit, string Output) RunSelfTest()
    {
        var startInfo = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = TestCorpus.RepoRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(Path.Combine(TestCorpus.RepoRoot, Script.Replace('/', Path.DirectorySeparatorChar)));
        startInfo.ArgumentList.Add("-SelfTest");

        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start 'pwsh'.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                $"pwsh is not on PATH, so {Script} cannot be run here at all: it opens `#Requires "
                    + "-Version 7`. Install PowerShell 7 rather than deleting this test.",
                exception);
        }

        using (process)
        {
            // Both pipes go to a reader BEFORE the wait. Draining them in turn is the redirect
            // deadlock, and a child that hangs hangs the test HOST — TRN003/004/005, a whole-solution
            // re-run carrying no verdict at all.
            Task<string> outDrain = process.StandardOutput.ReadToEndAsync();
            Task<string> errDrain = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(PatienceMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail(
                    $"pwsh did not exit within {PatienceMilliseconds} ms and was killed. The control "
                        + "stages four small files and hashes them, so a ceiling reached here is a "
                        + "diagnosis and not a measurement.");
            }

            string stdout = outDrain.GetAwaiter().GetResult();
            string stderr = errDrain.GetAwaiter().GetResult();

            return (process.ExitCode, stdout + stderr);
        }
    }
}
