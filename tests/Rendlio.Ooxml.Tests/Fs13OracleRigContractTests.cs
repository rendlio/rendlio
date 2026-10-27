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
/// </remarks>
public sealed class Fs13OracleRigContractTests
{
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";

    private const string ThemeColours = "#### 6.7.2 Theme colours";
    private const string MachineAndLicensing = "### 2.1 Machine and licensing";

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
        // mode, and on either of them all 14 pinned constants re-export to different values with
        // nothing failing anywhere.
        //
        // Asserted on the registry value rather than on the words "light theme". The value is what
        // an operator sets and what the registration record reads back, and loose prose about a
        // theme is precisely what this pin has to survive being rewritten into.
        string[] requirements = RigRequirements();

        requirements.ShouldContain(
            static line => line.Contains("AppsUseLightTheme = 1", StringComparison.Ordinal),
            $"No bullet of {Fs13} §2.1 pins the rig's desktop theme. {Fs01} §6.7.2 pins 14 "
                + "`a:sysClr` constants to the Windows 11 LIGHT palette and asks this section for "
                + "the pin that keeps them reproducible; without it a re-themed rig re-exports "
                + "every one of them to a different value and nothing goes red.");

        requirements.ShouldContain(
            static line => line.Contains("high contrast off", StringComparison.Ordinal),
            $"{Fs13} §2.1 pins the light theme but not high contrast, which overrides the system "
                + "palette independently of the light/dark setting — so the pin would have a hole "
                + "the exact size of the thing it exists to prevent.");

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
