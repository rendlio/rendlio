namespace Rendlio.Harness.Cli.Tests;

/// <summary>The one thing in <c>build.yml</c> that enforces FS-13 §4.2's merge freeze.</summary>
public sealed class MergeFreezeStepTests
{
    private const string Build = ".github/workflows/build.yml";

    [Fact]
    public void Build_yml_is_what_enforces_the_merge_freeze()
    {
        // FS-13 §4.2 rule 3's freeze is a committed marker, and a marker nothing reads is a note.
        // This is the one thing in the repository that turns it into a gate: build.yml runs on every
        // pull request and on every push to main, and fails while the marker says frozen.
        string yaml = Read(Build);

        yaml.ShouldContain(MergeFreeze.RelativePath);
        yaml.ShouldContain("Merge freeze");
        yaml.ShouldContain(
            "exit 1",
            customMessage: "a freeze step that did not fail the build would be a freeze that only "
                + "printed.");
    }

    [Fact]
    public void The_freeze_read_fails_closed_on_a_marker_nobody_can_parse()
    {
        // The shape, because the shape IS the property. `if [ "$(jq …)" = "true" ]` swallows jq's
        // exit status — the substitution is an argument to `[`, not the command `set -e` inspects —
        // so a missing or malformed marker printed "off" and exited 0. Measured both ways in the SDK
        // image with jq 1.7; the assertions below pin the spelling that came back non-zero.
        //
        // This step is the ONLY enforcement in the whole of FS-13 §4.2's freeze design, and its own
        // message invites the hand-edit most likely to produce a malformed marker, so a fail-open
        // read here is the difference between a gate and a note.
        string step = Step(Read(Build), "Merge freeze");

        step.ShouldNotContain(
            "[ \"$(jq",
            customMessage: "the freeze value must not be read inside a `[` test: jq's exit status is "
                + "discarded there and an unreadable marker passes the build.");

        step.ShouldContain(
            "if ! frozen=$(jq",
            customMessage: "the read has to be a command whose failure the step can see — an "
                + "assignment in an `if !` condition, so a missing or malformed marker takes the "
                + "explicit failure branch.");

        step.ShouldNotContain(
            "jq -er",
            customMessage: "`jq -e` reports the VALUE, so `-e` on `.frozen` would fail every "
                + "UNfrozen build; the filter asserts the shape instead.");

        step.ShouldContain(
            "boolean",
            customMessage: "a `.frozen` that is not a boolean is a state nobody can act on and must "
                + "fail like a missing file.");
    }

    /// <summary>One step's block: its `- name:` line, down to the next step at the same indent.</summary>
    /// <param name="yaml">The workflow.</param>
    /// <param name="name">A distinctive part of the step's name.</param>
    /// <returns>The step's text.</returns>
    /// <remarks>
    /// Scoped to the step, because <c>build.yml</c> is twenty of them and a whole-file assertion
    /// would be satisfied by any other step happening to carry the same characters.
    /// </remarks>
    private static string Step(string yaml, string name)
    {
        string[] lines = yaml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int start = Array.FindIndex(
            lines,
            line => line.TrimStart().StartsWith("- name:", StringComparison.Ordinal)
                && line.Contains(name, StringComparison.Ordinal));

        start.ShouldBeGreaterThanOrEqualTo(0, $"{Build} declares no step named '{name}'.");

        int indent = lines[start].Length - lines[start].TrimStart().Length;
        var block = new List<string> { lines[start] };
        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index];
            if (line.Trim().Length > 0
                && line.Length - line.TrimStart().Length <= indent
                && line.TrimStart().StartsWith("- ", StringComparison.Ordinal))
            {
                break;
            }

            block.Add(line);
        }

        return string.Join('\n', block);
    }

    private static string Read(string relativePath) =>
        File.ReadAllText(
            Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
}
