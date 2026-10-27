using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-13 §2.1's side of a coupling FS-01 §6.7.2 declares out loud: the 14 pinned
/// <c>a:sysClr</c> constants are the Windows 11 light-theme palette, and the paragraph that
/// pins them names the FS-13 oracle rig as what runs that Windows. Nothing checked that the
/// named rig still promises it.
/// </summary>
/// <remarks>
/// <para>Same shape as <see cref="Fs12RatioContractTests"/>, one step over: that class pins an FS
/// module against the code, this one pins two FS modules against each other, which is the
/// direction <c>Fs01ProbeEvidenceTests.Every_fixture_probe_and_test_path_the_evidence_cites_exists</c>
/// already guards for paths. A citation whose target has been rewritten out from under it is a
/// normative rule resting on a promise nobody makes any more, and it fails nothing.</para>
/// <para>It lives in this project rather than with the harness because FS-13's rig is the source
/// of the styles evidence this project owns, and because <c>RepoPaths</c> and the FS-parsing
/// precedent are already here — the reasoning <see cref="Fs01ColorTableTests"/> records for the
/// same choice. <c>tests/Rendlio.Harness</c> would have been the topical home and is the wrong
/// one: it runs only on a corpus checkout (CI nightly), so a pin placed there would not run in
/// the pre-merge suite that has to catch this.</para>
/// <para>FS-01 §6.7.2 asks the rig for <em>two</em> pins, not one — "the rig must pin its Windows
/// theme or `sysClr` baselines will not reproduce either" — and §2.1 pinned only the version. That
/// gap predated RE-493's amendment and was filed rather than asserted here, because a test authored
/// red would have blocked the branch that revealed it. RE-608 added the theme row to §2.1, so the
/// assertion is now here too:
/// <see cref="The_rig_pins_its_desktop_theme_and_not_only_its_Windows_version"/>.</para>
/// <para>The third pin is one step further out: §2.1 names <c>docs/ops/oracle-rig.md</c> as the
/// registration record, and that file restates the probe record's nine inputs because a public
/// path cannot cite an internal one. <see cref="The_runbook_restates_the_probe_record_inputs_and_their_verdicts_exactly"/>
/// holds the copy to its source.</para>
/// </remarks>
public sealed class Fs13OracleRigContractTests
{
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";
    private const string Runbook = "docs/ops/oracle-rig.md";
    private const string ProbeRecord = "docs/internal/oracle-probes/FS-01-open-1-6-7-9.md";

    private const string ThemeColours = "#### 6.7.2 Theme colours";
    private const string MachineAndLicensing = "### 2.1 Machine and licensing";
    private const string ProbeInputs = "## 2. Probe inputs";
    private const string ProbeReRun = "## 6. Re-running the RE-33 probes";

    /// <summary>
    /// A probe-record §2 row — <c>| probe | `path` | `sha256` | verdict |</c>.
    /// </summary>
    private static readonly Regex RecordedInput = new(
        @"^\|[^|]*\|\s*`(?<path>spec/fixtures/[^`]+\.xlsx)`\s*\|\s*`[0-9a-f]{64}`\s*\|\s*(?<verdict>[^|]+?)\s*\|",
        RegexOptions.Multiline);

    /// <summary>
    /// A runbook §6 row — the same pair, numbered instead of hashed: <c>| n | `path` | verdict |</c>.
    /// </summary>
    private static readonly Regex RestatedInput = new(
        @"^\|\s*[0-9]+\s*\|\s*`(?<path>spec/fixtures/[^`]+\.xlsx)`\s*\|\s*(?<verdict>[^|]+?)\s*\|",
        RegexOptions.Multiline);

    [Fact]
    public void The_palette_FS_01_pins_still_rests_on_a_rig_that_pins_its_Windows()
    {
        // §6.7.2 pins a host-dependent palette as constants, and its whole justification for
        // choosing THOSE constants is one clause: the values are Windows 11's light theme,
        // "which is what the FS-13 oracle rig runs". Drop the Windows version from §2.1 and the
        // clause becomes false with nothing failing — the baselines would then be measured on
        // whatever the rig happens to be, against constants that still claim otherwise.
        //
        // Not hypothetical. RE-493 amended §2.1 from Azure VMs to a local machine and the first
        // pass dropped "Windows 11" along with the VMs; restoring it was a review finding. This
        // is that finding turned into a gate.
        string palette = Subsection(Doc(Fs01), ThemeColours);

        // Self-check the FS-01 slice before asserting over it: a renamed heading would otherwise
        // make the two assertions below vacuous rather than red.
        palette.ShouldNotBeNullOrWhiteSpace();

        palette.ShouldContain(
            "Windows 11 light-theme palette",
            Case.Sensitive,
            $"{Fs01} §6.7.2 no longer states which Windows palette its `a:sysClr` constants are. "
                + $"That sentence is what makes the constants checkable against {Fs13} §2.1; "
                + "re-establish the coupling or retire this test with it.");

        palette.ShouldContain(
            "FS-13",
            Case.Sensitive,
            $"{Fs01} §6.7.2 no longer names the rig its palette was measured on, so nothing "
                + "connects the pinned constants to the machine that produces the baselines.");

        // The whole phrase, and asserted over the REQUIREMENT bullets rather than over §2.1 as a
        // whole. Two looser forms were tried first and both stay green through the regression:
        // §2.1's dated note recounts "two dedicated Azure Windows 11 VMs", so a whole-section
        // search finds the version in the history; and the bullet that names the machine also
        // cites "the Windows 11 light-theme palette", so a bare "Windows 11" search finds it in
        // the citation even after the pin itself is gone from the same line.
        RigRequirements().ShouldContain(
            static line => line.Contains("local Windows 11 machine", StringComparison.Ordinal),
            $"No bullet of {Fs13} §2.1 states the rig is a local Windows 11 machine — the "
                + $"locality is this section's own requirement, the version is {Fs01} §6.7.2's. "
                + "That section pins 14 `a:sysClr` constants to the Windows 11 light-theme "
                + "palette on the strength of what this rig runs, so a rig on another Windows "
                + "version silently invalidates every `sysClr` baseline. Moving the rig is an "
                + "amendment to both sections.");
    }

    [Fact]
    public void The_rig_pins_its_desktop_theme_and_not_only_its_Windows_version()
    {
        // The other half of the coupling the test above pins, closed by RE-608. §6.7.2 asks for
        // both, because Excel resolves `a:sysClr` from the live OS palette at export time — and the
        // version pin does not imply this one: Windows 11 has a dark theme and a high-contrast
        // mode, the probe run behind the 14 constants varied neither, and a rig that resolved any
        // of them differently would do it with nothing failing anywhere.
        //
        // What either mode actually does to those values is unmeasured — FS-13 OPEN-9 — which is
        // why §2.1 pins the whole theme state rather than the switch someone reasoned was the
        // operative one, and why this test reads the pin and makes no claim about the palette.
        //
        // Asserted on the registry value rather than on the words "light theme". The value is what
        // an operator sets and what the registration record reads back, and loose prose about a
        // theme is precisely what this pin has to survive being rewritten into.
        string[] requirements = RigRequirements();

        // Stated once, and the count is the assertion. A ShouldContain over the bullets is
        // satisfied by any occurrence, so a section that names the value twice — once as the pin,
        // once in the prose citing the evidence it came from — can have the pin itself rewritten
        // with this test still green. That is not hypothetical: RE-608's own second pass put the
        // value in both halves of this bullet, and corrupting the requirement passed 4/4 until
        // this line existed. One canonical mention, and the mutation has nowhere to hide.
        requirements
            .Sum(line => line.Split("AppsUseLightTheme = 1").Length - 1)
            .ShouldBe(
                1,
                $"{Fs13} §2.1 states `AppsUseLightTheme = 1` other than exactly once across its "
                    + "requirement bullets. Prose may describe the pinned theme in words as often "
                    + "as it needs to, but the registry value an operator sets and the "
                    + "registration record reads back is stated once — a second copy is what "
                    + "makes an edit to the first one invisible here.");

        requirements.ShouldContain(
            static line => line.Contains("AppsUseLightTheme = 1", StringComparison.Ordinal),
            $"No bullet of {Fs13} §2.1 pins the rig's desktop theme. {Fs01} §6.7.2 pins 14 "
                + "`a:sysClr` constants to the Windows 11 LIGHT palette and asks this section for "
                + "the pin that keeps them reproducible; without it the baselines are produced on "
                + "whatever palette the rig happens to carry and nothing goes red.");

        requirements.ShouldContain(
            static line => line.Contains("high contrast off", StringComparison.Ordinal),
            $"{Fs13} §2.1 pins the light theme but not high contrast — a separate OS setting from "
                + "the light/dark switch, and no better measured than it is (FS-13 OPEN-9). "
                + "Pinning one and leaving the other free reproduces half of the machine the "
                + "constants were read on, which is not the same as reproducing the machine.");

        // Self-check the far end of the coupling: this assertion exists only because §6.7.2 asks
        // for the pin. A §6.7.2 that stopped asking should retire this test, not leave it
        // enforcing a rule with no author.
        Subsection(Doc(Fs01), ThemeColours).ShouldContain(
            "pin its Windows theme",
            Case.Sensitive,
            $"{Fs01} §6.7.2 no longer asks the rig to pin its Windows theme, so the requirement "
                + "this test holds §2.1 to has lost its source.");
    }

    [Fact]
    public void The_rig_requirement_is_the_local_machine_and_names_Azure_only_as_history()
    {
        // RE-493's amendment: the provisioning is superseded (Azure VMs -> the operator's own
        // machine), the operating requirements are not. The FS-amendment convention keeps the
        // superseded text as dated history, so "Azure" surviving in §2.1 is correct exactly
        // where it is attributed and dated, and a defect anywhere else — a later edit that
        // reintroduces VM provisioning as live requirement text would read as amended prose.
        string[] lines = Subsection(Doc(Fs13), MachineAndLicensing).Split('\n');
        string[] requirements = RigRequirements();

        string[] history = [.. lines.Where(static line => line.StartsWith("**Amended ", StringComparison.Ordinal))];

        // Self-check: the dated note and the bullet list are the two halves this test partitions
        // §2.1 into. An edit that reshapes the section has to re-read this test rather than pass
        // it by emptying one half — an absent note would make the Azure loop vacuous.
        history.ShouldHaveSingleItem();

        foreach (string line in lines.Where(static line => line.Contains("Azure", StringComparison.Ordinal)))
        {
            line.ShouldBe(
                history[0],
                $"{Fs13} §2.1 names Azure outside its dated amendment note. The rig runs on a "
                    + "local Windows machine (operator decision, 2026-10-07); Azure provisioning "
                    + "is history, and history belongs in the attributed note.");
        }

        // The machine the bullets DO name is
        // The_palette_FS_01_pins_still_rests_on_a_rig_that_pins_its_Windows's assertion, so it is
        // not repeated here; this test owns the boundary between requirement and history.
        //
        // The one operating rule the amendment had to carry across intact: Microsoft supports
        // Excel COM in interactive user sessions only, so a headless or service-account rig
        // produces nothing regardless of where the machine lives.
        requirements.ShouldContain(
            static line => line.Contains("interactive user session", StringComparison.Ordinal),
            $"{Fs13} §2.1 no longer requires an interactive user session. Excel COM is supported "
                + "by Microsoft in interactive sessions only — the local rig needs it exactly as "
                + "the VMs did.");
    }

    [Fact]
    public void The_runbook_restates_the_probe_record_inputs_and_their_verdicts_exactly()
    {
        // §2.1 names docs/ops/oracle-rig.md as the registration record, and that file's §6 — the
        // step that re-runs the RE-33 probes on the commissioned rig — has to carry its own copy
        // of the nine inputs and their verdicts, because a public path cannot cite the internal
        // record they come from. A second copy of a table is a second thing to keep true, and
        // nothing else reads this one: Fs01ProbeEvidenceTests scans the record, the FS and the
        // fixture READMEs, and stops there.
        //
        // The verdicts are the half worth pinning. Three of the nine are refusals, and the runbook
        // says so — "a rig that opens input 6 or input 7 disagrees with the reading FS-01
        // encodes". A verdict that drifts in the copy sends the re-run looking for the wrong
        // result, which is the one failure this step cannot afford.
        (string Path, string Verdict)[] recorded = InputRows(RecordedInput, ProbeRecord, ProbeInputs);
        (string Path, string Verdict)[] restated = InputRows(RestatedInput, Runbook, ProbeReRun);

        // Self-check both ends before comparing them: a renamed heading or a reshaped table would
        // otherwise let the two agree by being empty together.
        recorded.ShouldNotBeEmpty($"{ProbeRecord} §2 no longer tabulates its probe inputs.");
        restated.ShouldNotBeEmpty($"{Runbook} §6 no longer tabulates the inputs to re-run.");

        // Set equality rather than a count, so a tenth probe input has to reach both documents
        // instead of just the number in a sentence. Ordering is deliberately not pinned: the
        // record groups by probe and the runbook numbers a worklist, and neither order is a fact.
        restated.ShouldBe(
            recorded,
            $"{Runbook} §6 no longer lists exactly what {ProbeRecord} §2 recorded. That table is a "
                + "copy of the record — same inputs, same verdicts — kept because docs/ops is a "
                + "public path and cannot cite the record directly. Re-copy it rather than "
                + "editing the copy: the record is the evidence, and three of these rows are "
                + "refusals that the re-run has to expect in order to interpret them.");
    }

    /// <summary>
    /// The <c>(path, verdict)</c> pairs one document's input table states, ordered by path so the
    /// two tables compare on content rather than on the order each has its own reason to keep.
    /// </summary>
    private static (string Path, string Verdict)[] InputRows(Regex row, string document, string heading) =>
    [
        .. row.Matches(Subsection(Doc(document), heading))
            .Select(static match => (
                Path: match.Groups["path"].Value,

                // Both documents bold their refusals and leave "opens" plain, so the emphasis is
                // the markdown's and not the verdict's.
                Verdict: match.Groups["verdict"].Value.Replace("*", string.Empty, StringComparison.Ordinal)))
            .OrderBy(static pair => pair.Path, StringComparer.Ordinal),
    ];

    /// <summary>
    /// §2.1's bullet list — the live requirement, as distinct from the dated amendment note above
    /// it that recounts the superseded Azure provisioning.
    /// </summary>
    private static string[] RigRequirements()
    {
        string[] requirements =
        [
            .. Subsection(Doc(Fs13), MachineAndLicensing)
                .Split('\n')
                .Where(static line => line.StartsWith("- ", StringComparison.Ordinal)),
        ];

        // Self-check: every caller asserts that some bullet says a thing, which an empty list
        // could never satisfy loudly enough to name the cause.
        requirements.ShouldNotBeEmpty($"{Fs13} §2.1 has no bullet list to read requirements from.");
        return requirements;
    }

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// One <c>### N.M</c> / <c>#### N.M.P</c> subsection, sliced by heading. Closes on the next
    /// heading at any level, so a subsection never bleeds into its sibling or its parent's tail.
    /// </summary>
    private static string Subsection(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);

        int end = markdown.IndexOf("\n#", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }
}
