using System.Globalization;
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
    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    private const string ProbeRecord = "unpublished oracle-probe record FS-01-open-1-6-7-9";

    private const string ThemeColours = "#### 6.7.2 Theme colours";
    private const string MachineAndLicensing = "### 2.1 Machine and licensing";
    private const string ProbeInputs = "## 2. Probe inputs";
    private const string ProbeReRun = "## 6. Re-running the RE-33 probes";

    // Runbook headings, sliced by number rather than by title: the number is the anchor every
    // cross-reference in that file and in FS-13 uses, and the titles are prose.
    private const string RegistrationRecord = "## 1. Registration record";
    private const string RunProfile = "## 2. Run profile";
    private const string CommissioningChecklist = "## 3. Commissioning checklist";
    private const string SoakPreconditions = "### 4.1";
    private const string SoakResults = "### 4.4";
    private const string ChannelMeasurement = "### 5.2";

    /// <summary>
    /// The locale FS-01 OPEN-4's discovery task needs Excel to be able to display, and the one the
    /// runbook makes a commissioning blocker over. Latin locales come with any Office install;
    /// this one is the reason the item exists.
    /// </summary>
    private const string CjkLocale = "ja-JP";

    /// <summary>
    /// The banner §1 carries while the table under it is still empty. Its presence is a claim
    /// about the machine, not a decoration — see
    /// <see cref="The_registration_record_is_blank_exactly_while_it_says_it_is_not_commissioned"/>.
    /// </summary>
    private const string NotCommissioned = "Status: not commissioned";

    /// <summary>
    /// FS-13 §2.1's own enumeration of what the registration record holds, quoted exactly. Read as
    /// a self-check rather than as an assertion: if this sentence moves, the row list in
    /// <see cref="The_runbook_carries_a_registration_row_for_every_field_the_FS_enumerates"/> has
    /// to be re-derived from the new one instead of continuing to enforce this one.
    /// </summary>
    private const string RegisteredFields =
        "name, Windows build, Excel build + channel (§2.3), font-list hash (§2.5), the named "
        + "account the Office install is signed in under, operator, date";

    /// <summary>
    /// The licence scope §2.1 gives the registered machine, quoted from the same bullet as
    /// <see cref="RegisteredFields"/>. It is why the record registers a signed-in account and not
    /// a licence assignment — see
    /// <see cref="The_runbook_records_the_licence_scope_the_FS_gives_the_machine"/>.
    /// </summary>
    private const string SiblingEngineScope =
        "The same machine and licence cover Word and PowerPoint";

    /// <summary>The half of §2.1's theme pin that is a separate OS setting from the light/dark switch.</summary>
    private const string HighContrast = "high contrast off";

    /// <summary>
    /// A backticked registry pin — <c>`AppsUseLightTheme = 1`</c>. Key and value are captured
    /// separately so a mirror can be held to whatever value the FS states, rather than to a second
    /// copy of the literal kept here.
    /// </summary>
    private static readonly Regex BacktickedRegistryPin =
        new(@"`(?<key>[A-Za-z][A-Za-z0-9]*) = (?<value>[0-9]+)`", RegexOptions.None);

    /// <summary>
    /// The same value stated anywhere, backticks optional and spacing free — the shape the runbook
    /// repeats it in, once inside a registry path and once inside a table cell.
    /// </summary>
    private static readonly Regex StatedRegistryValue =
        new(@"(?<key>[A-Za-z][A-Za-z0-9]*)\s*=\s*(?<value>[0-9]+)", RegexOptions.None);

    /// <summary>
    /// An open-decisions citation — <c>OPEN-12</c>. Upper case only, so the probe record's
    /// filename (<c>FS-01-open-1-6-7-9.md</c>) is not read as four of them.
    /// </summary>
    private static readonly Regex CitedOpenRow = new(@"\bOPEN-[0-9]+\b", RegexOptions.None);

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

    /// <summary>One numbered rule of the runbook's §2 list — <c>1. **A permanently …</c>.</summary>
    private static readonly Regex NumberedRule = new(@"^(?<n>[0-9]+)\. ", RegexOptions.Multiline);

    /// <summary>Any run of whitespace, for <see cref="Collapse"/>.</summary>
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.None);

    /// <summary>
    /// §3's count of those rules — the <c>eight</c> of "configured to all eight rules in §2". The
    /// noun phrase is the anchor rather than the item number, so re-ordering the checklist does
    /// not move it.
    /// </summary>
    private static readonly Regex CountedRules =
        new(@"all (?<count>[a-z]+) rules in §2", RegexOptions.None);

    /// <summary>
    /// One checklist box of §3 and whether it is ticked — <c>- [x] **11. First oracle export**</c>.
    /// Anchored to the start of a line, so the indented prose under an item cannot contribute one.
    /// </summary>
    private static readonly Regex ChecklistBox = new(@"^- \[(?<mark>[ x])\] ", RegexOptions.Multiline);

    /// <summary>
    /// §3's own tally of those boxes — the "Eight ticked, five empty." that closes the section.
    /// The first word is matched case-insensitively in shape because it opens a sentence.
    /// </summary>
    private static readonly Regex CountedBoxes =
        new(@"(?<ticked>[A-Za-z]+) ticked, (?<empty>[A-Za-z]+) empty", RegexOptions.None);

    /// <summary>
    /// The restatements of §3's <em>empty</em> count that live outside §3 — the status banner's
    /// "the five unticked boxes in §3 are the list" and §1's "the five §3 items that could not be
    /// completed are unticked". Both are written under their own authority rather than quoted from
    /// §3, so each is a copy that can rot on its own. Matched over collapsed whitespace, like every
    /// cardinal here, because both sentences wrap mid-phrase.
    /// </summary>
    private static readonly Regex RestatedEmptyBoxes = new(
        @"(?<word>[A-Za-z]+) (?:unticked boxes in §3|§3 items that could not be completed are unticked)",
        RegexOptions.None);

    /// <summary>
    /// §3's enumeration of <em>which</em> boxes are empty, the sentence after its tally — "The five
    /// are items 1 and 2 (…), item 5 (…), item 9 (…) and item 12 (…)". The list runs to the first
    /// full stop; a parenthetical written with one inside it would truncate the list, and the
    /// assertion then names exactly what it read.
    /// </summary>
    private static readonly Regex EnumeratedEmptyBoxes =
        new(@"The (?<word>[A-Za-z]+) are (?<list>items? [0-9][^.]*)", RegexOptions.None);

    /// <summary>
    /// A parenthetical aside, stripped from that list before its numbers are read. The asides cite
    /// sections — <c>(the §1 workstation ruling)</c> — and those digits are not item numbers.
    /// </summary>
    private static readonly Regex Parenthetical = new(@"\([^)]*\)", RegexOptions.None);

    /// <summary>
    /// A checklist box together with its own item number — the <c>11</c> of
    /// <c>- [x] **11. First oracle export**</c>. A trailing letter is carried because a step
    /// inserted between two others is numbered <c>7a</c> rather than renumbering the rest, and the
    /// sentence that lists the empty boxes refers to it by exactly that label.
    /// </summary>
    private static readonly Regex ChecklistBoxNumber =
        new(@"^- \[(?<mark>[ x])\] \*\*(?<n>[0-9]+[a-z]?)\.", RegexOptions.Multiline);

    /// <summary>One item number, as either the checklist or its enumeration writes it.</summary>
    private static readonly Regex ItemNumber = new(@"[0-9]+[a-z]?", RegexOptions.None);

    /// <summary>
    /// §4.1's copy of that same count, written as a range — the <c>10</c> of "§2 rules 1–10
    /// configured". The dash is matched loosely because which dash it is is typography; the number
    /// after it is the claim.
    /// </summary>
    private static readonly Regex ConfiguredRuleRange =
        new(@"§2 rules 1[–—-](?<last>[0-9]+) configured", RegexOptions.None);

    /// <summary>
    /// §3's citation of an FS-01 open row together with the words it quotes from it — <c>FS-01
    /// OPEN-4's discovery task ("save fixtures under …")</c>. Both halves in one match, because the
    /// assertion is that they agree with each other.
    /// </summary>
    private static readonly Regex QuotedDiscoveryTask =
        new(@"FS-01 (?<open>OPEN-[0-9]+)'s discovery task \(""(?<task>[^""]+)""\)", RegexOptions.Singleline);

    /// <summary>
    /// Number words the runbook counts in — §3 item 2's count of §2's rules, §3's own tally of its
    /// boxes, the two restatements of that tally's empty half above §3, and the word that opens §3's
    /// list of which boxes those are. Four consumers of one table, because they are four copies of
    /// two counts. Bounded deliberately at the longest of the lists counted: a count this far past
    /// what it counts is a different defect, and an unreadable word fails loudly rather than being
    /// scored zero. The box counts reach the low end because a box count may legitimately fall to
    /// none — that is what a finished checklist says.
    /// </summary>
    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["zero"] = 0,
        ["one"] = 1,
        ["two"] = 2,
        ["three"] = 3,
        ["four"] = 4,
        ["five"] = 5,
        ["six"] = 6,
        ["seven"] = 7,
        ["eight"] = 8,
        ["nine"] = 9,
        ["ten"] = 10,
        ["eleven"] = 11,
        ["twelve"] = 12,
        ["thirteen"] = 13,
    };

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
        // What either mode actually does to those values is unmeasured — FS-13 OPEN-12 — which is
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
                + "the light/dark switch, and no better measured than it is (FS-13 OPEN-12). "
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
    public void The_theme_pin_cites_the_open_row_that_actually_carries_its_measurement()
    {
        // A bare OPEN-n resolves against whatever holds that number today, so a citation into this
        // module's own table goes on reading as live while naming a different decision entirely.
        // It is the duplicate-ADR-number failure one table down, and it has already happened here:
        // this pin's row was OPEN-9 until RE-605 landed the FS-13 §7 harness foundation and
        // claimed OPEN-9, OPEN-10 and OPEN-11 in the same table. The two rows sat at different
        // offsets, so git raised no conflict over them, and the renumber that followed moved the
        // runbook's four citations and this class's three while leaving §2.1's own behind —
        // pointing at a decision about `meta.yaml`. Nothing went red at any point.
        //
        // So the assertion is a relation rather than a number: whatever id the pin cites, the row
        // it names has to be the one about the palette. Renumber both ends and this stays green;
        // renumber one and it cannot.
        string themePin = RigRequirements()
            .Where(static line => BacktickedRegistryPin.IsMatch(line))
            .ToArray()
            .ShouldHaveSingleItem(
                $"{Fs13} §2.1 states a backticked registry pin in other than exactly one "
                    + "requirement bullet, so the bullet whose citation this test follows is not "
                    + "identifiable.");

        string[] cited =
        [
            .. CitedOpenRow.Matches(themePin)
                .Select(static match => match.Value)
                .Distinct(StringComparer.Ordinal),
        ];

        string open = cited.ShouldHaveSingleItem(
            $"{Fs13} §2.1's theme pin cites {cited.Length} open-decision rows rather than one, so "
                + "which row carries the measurement that could narrow the pin is ambiguous.");

        // `sysClr` rather than the row's full text: it is the one token no other decision in this
        // table can borrow, and the row may be reworded freely as long as it stays about the
        // palette. OpenRow itself reds if the id matches no row, or more than one.
        OpenRow(open).ShouldContain(
            "sysClr",
            Case.Sensitive,
            $"{Fs13} §2.1's theme pin cites {open}, but that row is not about the `sysClr` "
                + "palette — it is whichever decision holds that number today. The pin's own "
                + "evidence row moves when the table is renumbered, and every citation of it has "
                + "to move in the same commit: a bare OPEN-n that resolves is not evidence that it "
                + "resolves to the right thing.");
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

        // Self-check: the dated notes and the bullet list are the two halves this test partitions
        // §2.1 into. An edit that reshapes the section has to re-read this test rather than pass
        // it by emptying one half — an absent note would make the Azure loop vacuous.
        //
        // The count of notes is deliberately NOT pinned. §2.1 amends under FS-13's dated-note
        // convention and does so more than once: RE-493 superseded the provisioning, and RE-1277
        // (2026-12-02) admitted FS-13 §1.8's battery population to the isolation bullet. What this
        // test owns is the boundary between live requirement and dated history, which is a property
        // of the partition rather than of how many times the section has been amended. What has to
        // stay single is the note the loop below resolves every Azure mention to.
        history.ShouldNotBeEmpty();

        string[] provisioning =
        [
            .. history.Where(static line => line.Contains("Azure", StringComparison.Ordinal)),
        ];

        string superseded = provisioning.ShouldHaveSingleItem(
            $"{Fs13} §2.1 should carry exactly one dated note naming the Azure provisioning it "
                + "superseded. With none, the loop below asserts over nothing; with two, which of "
                + "them a live mention of Azure is allowed to be is ambiguous.");

        foreach (string line in lines.Where(static line => line.Contains("Azure", StringComparison.Ordinal)))
        {
            line.ShouldBe(
                superseded,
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

    [Fact(Skip = Unpublished)]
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

    [Fact]
    public void The_runbook_states_the_same_theme_pin_the_FS_does()
    {
        // The pin above is held in the FS. It is also written out in docs/ops/oracle-rig.md, which
        // is the document an operator actually follows while configuring the machine — and nothing
        // held that copy. A runbook that said `AppsUseLightTheme = 0`, or a §1 registration row
        // reading back a different value than §2 rule 8 sets, would send the rig to a palette
        // FS-01 §6.7.2's constants were never read on, with the FS still green and the operator
        // still doing exactly what the document told them.
        //
        // The value is read OUT of the FS rather than restated here, so the two move together:
        // whatever §2.1 pins is what every copy in the runbook has to carry. A literal in this
        // test would be a third copy, and the third copy drifts the same way the second one does.
        // Cast because MatchCollection's public GetEnumerator is the non-generic one, so a bare
        // spread yields object.
        Match[] pins =
        [
            .. BacktickedRegistryPin.Matches(string.Join('\n', RigRequirements())).Cast<Match>(),
        ];

        Match pin = pins.ShouldHaveSingleItem(
            $"{Fs13} §2.1 states {pins.Length} backticked `Key = value` registry pins, not one. "
                + "This test mirrors the pin into the runbook and cannot tell which of several is "
                + "the theme pin — split them into their own assertions or give this one a "
                + "narrower anchor.");

        string key = pin.Groups["key"].Value;
        string[] mirrored =
        [
            .. StatedRegistryValue.Matches(Doc(Runbook))
                .Where(match => match.Groups["key"].Value == key)
                .Select(static match => match.Groups["value"].Value),
        ];

        mirrored.ShouldNotBeEmpty(
            $"{Runbook} never states `{key}`, so the runbook does not carry the theme pin "
                + $"{Fs13} §2.1 makes. §2.1 is the requirement and this file is what the operator "
                + "reads while setting the machine up; a requirement that reaches neither the "
                + "registration record nor the run-profile rules is one nobody will apply.");

        // Every copy, not the first one found. The runbook states the value twice — in §1's
        // read-back row and in §2 rule 8's registry path — and a ShouldContain over the file is
        // satisfied by either, which is precisely how this WI's own second pass shipped a
        // corrupted pin under a green assertion.
        mirrored.ShouldAllBe(
            value => value == pin.Groups["value"].Value,
            $"{Runbook} states `{key}` with a value {Fs13} §2.1 does not pin. Every place the "
                + "runbook repeats this pin has to repeat the same number: §1 is what the "
                + "registration reads back and §2 rule 8 is what the operator sets, so a "
                + "disagreement between them is a rig configured one way and recorded another.");

        // The other half of the pin, which is a separate OS setting and separately unmeasured
        // (FS-13 OPEN-12). Self-checked on the FS first: a §2.1 that stopped requiring it should
        // retire this assertion rather than leave it enforcing a rule with no author.
        string.Join('\n', RigRequirements()).ShouldContain(
            HighContrast,
            Case.Sensitive,
            $"{Fs13} §2.1 no longer pins high contrast, so the requirement this test mirrors into "
                + "the runbook has lost its source.");

        Subsection(Doc(Runbook), RunProfile).ShouldContain(
            HighContrast,
            Case.Sensitive,
            $"{Runbook} §2's run-profile rules pin the light theme but not high contrast, which "
                + $"{Fs13} §2.1 requires. Reproducing one of the two settings the constants were "
                + "read on is not reproducing the machine they were read on.");
    }

    [Fact]
    public void The_runbook_carries_a_registration_row_for_every_field_the_FS_enumerates()
    {
        // §2.1 does not merely point at docs/ops/oracle-rig.md, it says what that file has to
        // hold — and the sidecars (§2.2) cross-check against those fields. A record missing one of
        // them is a rig whose baselines cannot be tied back to the machine that produced them, and
        // the table is a document rather than a schema, so nothing else notices a dropped row.
        string[] requirements = RigRequirements();

        // Self-check both halves of the FS's sentence before holding the runbook to it: the list of
        // fields, and the file named as the record.
        requirements.ShouldContain(
            static line => line.Contains(RegisteredFields, StringComparison.Ordinal),
            $"{Fs13} §2.1 no longer enumerates the registration fields as \"{RegisteredFields}\". "
                + "That sentence is where the rows below come from — re-derive them from the new "
                + "wording rather than leaving this test enforcing the old one.");

        requirements.ShouldContain(
            static line => line.Contains(Runbook, StringComparison.Ordinal),
            $"{Fs13} §2.1 no longer names {Runbook} as the registration record, so this test is "
                + "holding a file the FS has stopped asking for.");

        // The FS's term, and the row heading that answers it. Kept as a pair so a failure names
        // the requirement rather than only the missing string.
        (string Field, string Row)[] required =
        [
            ("name", "| Machine name"),
            ("Windows build", "| Windows"),
            ("Excel build + channel", "| Excel build"),
            ("font-list hash", "| Font-list hash"),

            // The field RE-745 restored with the rest of §2.1: the amendment removed the per-VM
            // named accounts and left nothing in their place, so the signed-in account is the only
            // thing that says which licence an install runs under. It is the one row here whose
            // absence would not show up as a missing cross-check — it is a fact about the licence
            // rather than about a sidecar field — which is why the FS names it and this holds it.
            ("the named account the Office install is signed in under", "| Office signed-in account"),
            ("operator", "| Operator"),
            ("date", "| Registered on"),
        ];

        string[] rows = RegistrationRows();

        foreach ((string field, string row) in required)
        {
            rows.ShouldContain(
                candidate => candidate.StartsWith(row, StringComparison.OrdinalIgnoreCase),
                $"{Runbook} §1 has no row for the \"{field}\" {Fs13} §2.1 registers. That "
                    + "enumeration is what ties a baseline back to the machine that produced it — "
                    + "most of its fields through an `oracle.json` cross-check (§2.2) — so a "
                    + "missing row is a fact about the rig that nothing anywhere records.");
        }
    }

    [Fact]
    public void The_runbook_records_the_licence_scope_the_FS_gives_the_machine()
    {
        // The fifth rule RE-745 restored, and the only one of the five that is not a run-profile
        // rule: §2.1 says the registered machine and its licence cover Word and PowerPoint for the
        // later sibling-engine oracles. It is the premise the signed-in-account row rests on —
        // with no per-machine licence assignment left to record, the account is what a sibling
        // oracle commissioned later checks it is running under, and a record that never mentions
        // the scope is a record whose reader has no reason to keep that row true.
        //
        // Held on both documents for the reason every row above is: the FS is the requirement, the
        // runbook is what a human reads, and the two have already drifted apart over this exact
        // section once — the whole point of the restore.
        string[] requirements = RigRequirements();

        // Self-check the FS end first, as the rows above do: a §2.1 that stopped saying this
        // should retire the assertion rather than leave it holding the runbook to nobody's rule.
        requirements.ShouldContain(
            static line => line.Contains(SiblingEngineScope, StringComparison.Ordinal),
            $"{Fs13} §2.1 no longer states that \"{SiblingEngineScope}\". That sentence is why the "
                + "registration record registers an account at all, so re-derive this test from "
                + "the amended section instead of leaving it enforcing the old one.");

        Subsection(Doc(Runbook), RegistrationRecord).ShouldContain(
            SiblingEngineScope,
            Case.Sensitive,
            $"{Runbook} §1 does not record that {Fs13} §2.1's machine and licence also cover Word "
                + "and PowerPoint. The record reads as registering one machine for Excel, and the "
                + "signed-in-account row then looks like bookkeeping rather than the one thing "
                + "that identifies the licence every sibling oracle will share.");
    }

    [Fact]
    public void The_registration_record_is_blank_exactly_while_it_says_it_is_not_commissioned()
    {
        // The runbook states this rule about itself — "a half-filled record is worse than an empty
        // one: it reads as a commissioned rig" — and stating a rule is not enforcing it. The
        // failure is specific and quiet: someone fills three rows from the machine in front of
        // them, leaves the rest for later, and the banner above the table still says nothing has
        // been registered while the table says otherwise.
        //
        // Written as an equivalence rather than as "the table is empty", so commissioning does not
        // have to delete a test to proceed. Filling the record and striking the banner is one
        // commit either way round; doing half of it is what this catches.
        string[] values = [.. RegistrationRows().Select(ValueCell)];

        values.ShouldNotBeEmpty($"{Runbook} §1 has no registration rows to read values from.");

        bool banner = Doc(Runbook).Contains(NotCommissioned, StringComparison.Ordinal);
        bool anyFilled = Array.Exists(values, static value => value.Length > 0);

        anyFilled.ShouldBe(
            !banner,
            banner
                ? $"{Runbook} §1 carries a filled-in value under a \"{NotCommissioned}\" banner. "
                    + "One of the two is wrong: either the rig was commissioned and the banner "
                    + "should be struck in the same commit that fills the record, or the value "
                    + "came from somewhere that is not the registered machine — which is the one "
                    + "thing this record must never hold."
                : $"{Runbook} §1 has dropped its \"{NotCommissioned}\" banner while rows are still "
                    + "blank. A record with no banner reads as registered; every value in it has "
                    + "to be filled from the machine before the banner goes.");

        // And the halves agree with each other, not just with the banner. A record that is
        // half-filled reads as commissioned for the rows that are there, whichever way the banner
        // points.
        values.ShouldAllBe(
            value => (value.Length > 0) == anyFilled,
            $"{Runbook} §1 is half-filled — some values registered, some blank. The file says why "
                + "that is worse than an empty table: it reads as a commissioned rig. Fill it in "
                + "one pass, with the §3 checklist completed in the same commit.");
    }

    [Fact]
    public void The_FS_and_the_runbook_agree_on_which_measurements_have_not_been_taken()
    {
        // Two open decisions are recorded in two places each: FS-13's OPEN row is the requirement,
        // and the runbook section is where the answer lands when it is finally measured. While
        // nothing has been measured both say so, and the WI that wrote them was under a rail —
        // do not fabricate a soak result, do not fake churn data — that only holds for as long as
        // the two documents cannot drift apart.
        //
        // The drift that matters runs one way: a result written into the runbook while the FS row
        // still says "not run" is a measurement nobody promoted, and an FS row struck while the
        // runbook still says "not run" is a closed decision with no evidence behind it. Asserted
        // as an equivalence so whichever moves first drags the other along.
        SaysUnmeasured(OpenRow("OPEN-8"), "Not yet run").ShouldBe(
            SaysUnmeasured(Subsection(Doc(Runbook), SoakResults), "Not yet run"),
            $"{Fs13} OPEN-8 and {Runbook} §4.4 disagree about whether the 72-hour soak has been "
                + "run. OPEN-8 points at §4.4 for the surviving configuration, so the row is "
                + "struck in the same commit that records the result — and until a result is "
                + "recorded there, neither document may read as though one exists.");

        SaysUnmeasured(OpenRow("OPEN-2"), "No churn figures").ShouldBe(
            SaysUnmeasured(Subsection(Doc(Runbook), ChannelMeasurement), "No churn figures"),
            $"{Fs13} OPEN-2 and {Runbook} §5.2 disagree about whether channel churn has been "
                + "measured. The pin in force until it is measured is a documented fallback, not "
                + "a resolution, and it stops being one the moment either document claims a "
                + "figure the other does not have.");
    }

    [Fact]
    public void The_runbook_restates_every_operating_rule_the_FS_makes_a_requirement()
    {
        // §2.1's operating rules and the runbook's §2 are the same requirements written for two
        // readers: the FS states them normatively, and §2 is what the operator actually configures
        // the machine from. Only one of them was held by anything — the theme, by the test above —
        // so the runbook could lose BitLocker, or the cloud-sync prohibition, or the rule that the
        // session stays interactive, and the FS would still read as satisfied while the document a
        // human follows had stopped asking for it.
        //
        // Matched on the one token per rule that no other rule can borrow, ignoring case: the FS
        // writes these mid-sentence and the runbook opens a numbered rule with them, so "screen
        // lock" and "Screen lock" are the same requirement and a case-sensitive compare would be
        // pinning typography. The prose around each token is free to be rewritten in either
        // document — what is pinned is that both still state the rule.
        //
        // "high contrast off" is deliberately absent: it is the theme pin's other half and
        // The_runbook_states_the_same_theme_pin_the_FS_does owns it, on both documents already.
        //
        // Four rows arrived with RE-745, which restored five §2.1 rules that had never reached
        // main. Their tokens are picked so no neighbouring rule can satisfy them: "stock font set"
        // is nowhere else in either document's rule lists, "curated corpus" is not the
        // "confidential corpus" of the BitLocker rule, and the updates row moved off "disabled in
        // the run profile" — the wording the restored bullet replaces with the mechanism — onto
        // "disabled in-app at a recorded build", which is the rule the FS now actually states. A
        // token a neighbour also carries is a row that passes while its own rule is gone.
        //
        // Read from the numbered rules rather than from §2 as a whole. The section closes with a
        // commentary paragraph explaining what the rules are for, and prose that talks ABOUT a
        // requirement is not the operator's copy of it — rule 6 already cites BitLocker while
        // being a different rule, so a section-wide search would let that aside stand in for the
        // rule itself. What a deleted rule costs the count is
        // The_commissioning_checklist_counts_the_run_profile_rules_it_sends_the_operator_to's;
        // this test owns whether each rule still says what the FS requires.
        string[] requirements = RigRequirements();
        string profile = string.Join('\n', RunProfileRules());

        // The FS's term, and what the requirement is, so a failure names the rule rather than only
        // the missing string.
        (string Token, string Rule)[] operating =
        [
            ("interactive user session", "Excel COM is supported in interactive sessions only"),
            ("runner executes inside", "the runner runs inside that session rather than beside it"),
            ("screen lock", "the screen does not lock during a run"),
            ("sleep", "the machine does not sleep during a run"),
            ("focus", "nothing steals focus during a run"),
            ("hands off the machine", "nobody touches the machine while a run executes"),
            ("network boundary", "isolation is a property of the profile, not of the network"),
            ("BitLocker", "the disk carrying the confidential corpus is encrypted"),
            ("cloud-sync", "no sync client sees the corpus or oracle working directories"),
            ("curated corpus", "the rig opens curated corpus files and never fuzz, zoo or hostile ones"),
            ("stock font set", "the font set is the audited stock one and any drift stops the run"),
            ("disabled in-app at a recorded build", "updates are off at a recorded build and the channel is pinned"),
        ];

        foreach ((string token, string rule) in operating)
        {
            // Self-check the FS end first. Every row below is here because §2.1 requires it; a
            // §2.1 that stopped requiring one should retire that row rather than leave this test
            // holding the runbook to a rule with no author.
            requirements.ShouldContain(
                line => line.Contains(token, StringComparison.OrdinalIgnoreCase),
                $"{Fs13} §2.1 no longer states \"{token}\" — {rule}. Re-derive this test's row "
                    + "list from the amended section instead of leaving it enforcing the old one.");

            profile.ShouldContain(
                token,
                Case.Insensitive,
                $"{Runbook} §2 does not restate {Fs13} §2.1's rule that {rule}. §2 is the list an "
                    + "operator configures the machine from, and a requirement that reaches the FS "
                    + "but not the runbook is one nobody will apply — the FS goes on reading as "
                    + "satisfied while the machine is set up without it.");
        }
    }

    [Fact]
    public void The_commissioning_checklist_counts_the_run_profile_rules_it_sends_the_operator_to()
    {
        // §3's second item does not restate §2, it counts it — "configured to all eight rules in
        // §2" — which makes the count a second copy of a fact held one section away. Add a ninth
        // rule and the checklist tells the operator to configure eight, they tick it having done
        // eight, and the record then says a run profile was verified that was not.
        //
        // The same failure the theme pin had (a value stated twice, one copy edited), one section
        // over and in a form that reads as prose rather than as data.
        string[] rules = RunProfileRules();

        // The rules are numbered 1..n and the checklist counts them, so a list that skips or
        // repeats a number is counted wrongly by anything, this test included.
        rules
            .Select(static (rule, index) => (
                Stated: int.Parse(NumberedRule.Match(rule).Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture),
                Expected: index + 1))
            .ShouldAllBe(
                pair => pair.Stated == pair.Expected,
                $"{Runbook} §2's rules are not numbered 1..{rules.Length} in order, so the count "
                    + "§3 item 2 states cannot be checked against them.");

        Match counted = CountedRules.Match(Subsection(Doc(Runbook), CommissioningChecklist));

        counted.Success.ShouldBeTrue(
            $"{Runbook} §3 no longer says how many of §2's rules the run profile is configured to. "
                + "Either restore the count — it is what tells an operator when that item is "
                + "finished — or, if the item deliberately stopped claiming one, retire this test "
                + "with it rather than leaving an unchecked number somewhere else.");

        string word = counted.Groups["count"].Value;

        NumberWords.ShouldContainKey(
            word,
            $"{Runbook} §3 item 2 counts §2's rules as \"{word}\", which this test cannot read as "
                + $"a number. Spell it as one of: {string.Join(", ", NumberWords.Keys)}.");

        NumberWords[word].ShouldBe(
            rules.Length,
            $"{Runbook} §3 item 2 sends the operator to \"{word}\" rules in §2, which holds "
                + $"{rules.Length}. The checklist item is what an operator ticks; a count that "
                + "trails the list it counts is a run profile signed off with rules nobody "
                + "applied. Both move in the same commit.");
    }

    [Fact]
    public void The_commissioning_checklist_tallies_the_boxes_it_actually_carries()
    {
        // §3 closes by counting itself — "Eight ticked, five empty". A self-count is false the
        // moment a box moves without it, and here that is the NORMAL shape of the next edit rather
        // than an unlikely slip: §3 says in terms that items 9 and 12 cannot be completed in one
        // sitting, so the file is designed to be returned to one box at a time, by whoever is in
        // front of the rig that day.
        //
        // What the drift costs is the reason the tally exists. It is what a reader takes the rig's
        // state from without counting thirteen boxes, and "registered, not qualified" is a claim
        // about exactly which ones are empty.
        //
        // The tally is NOT the only copy, which is why this test does not stop at §3. The status
        // banner and §1 each restate the empty count in their own words, and neither quotes §3 —
        // so a box that moves silently falsifies three sentences, not one. That is not theoretical:
        // §1 said "four" from this branch's first commit while the boxes said five, past three
        // review rounds, because nothing read it.
        string section = Subsection(Doc(Runbook), CommissioningChecklist);
        string[] marks = [.. ChecklistBox.Matches(section).Select(static match => match.Groups["mark"].Value)];

        marks.ShouldNotBeEmpty($"{Runbook} §3 no longer holds a checklist to count.");

        Match tally = CountedBoxes.Match(section);

        tally.Success.ShouldBeTrue(
            $"{Runbook} §3 no longer states its own \"<n> ticked, <n> empty\" tally. Restore it "
                + "rather than retiring this test with it: a checklist whose state a reader has to "
                + "reconstruct by counting boxes is one nobody re-counts, and §1's status banner "
                + "is written from that sentence.");

        int ticked = marks.Count(static mark => mark == "x");

        TallyCount(tally, "ticked").ShouldBe(
            ticked,
            $"{Runbook} §3 tallies a different number of ticked boxes from the {ticked} it "
                + $"carries. A commissioning step that was completed and not counted understates "
                + "the rig; one counted and not completed is a step nobody took reading as done.");

        int empty = marks.Length - ticked;

        TallyCount(tally, "empty").ShouldBe(
            empty,
            $"{Runbook} §3 tallies a different number of empty boxes from the "
                + $"{empty} it carries. The empty ones are the list of what a "
                + "registered rig still owes before it is a qualified one, so the count that names "
                + "them is the one a reader trusts.");

        // And the two copies of that count that live above §3, each in its own words.
        MatchCollection restated = RestatedEmptyBoxes.Matches(Collapse(Doc(Runbook)));

        restated.Count.ShouldBe(
            2,
            $"{Runbook} states §3's empty-box count in two places outside §3 — the status banner "
                + "and §1's closing paragraph — and this test found a different number of them. If "
                + "a sentence was reworded, bring it back within reach of this assertion or move "
                + "the assertion to it; if one was added, add it here too. A restatement nothing "
                + $"reads is how {Runbook} came to say \"four\" for five boxes across three review "
                + "rounds.");

        foreach (Match copy in restated)
        {
            NumberWord(copy.Groups["word"].Value, "the empty-box count it restates").ShouldBe(
                empty,
                $"{Runbook} restates §3's empty-box count as "
                    + $"\"{copy.Groups["word"].Value}\" where §3 carries {empty} empty boxes: "
                    + $"\"{copy.Value}\". §3's tally, the status banner and §1 all move in the "
                    + "commit that ticks or adds a box — a count is the part of a citation that "
                    + "rots without ever looking wrong.");
        }
    }

    [Fact]
    public void The_commissioning_checklist_names_the_same_boxes_it_leaves_empty()
    {
        // §3 does not stop at counting its empty boxes. The sentence after the tally says WHICH
        // ones they are — "The five are items 1 and 2 (…), item 5 (…), item 9 (…) and item 12 (…)"
        // — and that list is what §1's "registered, not qualified" resolves to: a reader takes what
        // the rig still owes from four or five item numbers, never by re-reading thirteen boxes.
        //
        // The tally next door is held to those boxes already, and it is a weaker pin than it looks.
        // Ticking item 5 while striking a different item out of this sentence keeps the count at
        // five and leaves the list naming a step that is done while the step that is not goes
        // unnamed — an edit that is arithmetically sound the whole way through. The count word
        // inside this sentence is a third copy again, and until this test there was nothing
        // between either of them and a reader.
        string section = Subsection(Doc(Runbook), CommissioningChecklist);
        MatchCollection boxes = ChecklistBoxNumber.Matches(section);

        boxes.Count.ShouldBe(
            ChecklistBox.Count(section),
            $"{Runbook} §3 carries a checklist box whose item number this test cannot read. Every "
                + "box is written `- [ ] **<n>. <title>**`, and that number is the only handle the "
                + "sentence listing the empty ones has on it.");

        string[] unticked =
        [
            .. boxes.Where(static box => box.Groups["mark"].Value == " ")
                .Select(static box => box.Groups["n"].Value),
        ];

        Match enumerated = EnumeratedEmptyBoxes.Match(Collapse(section));
        string listed = enumerated.Success ? enumerated.Groups["list"].Value : string.Empty;
        string[] named =
        [
            .. ItemNumber.Matches(Parenthetical.Replace(listed, " "))
                .Select(static number => number.Value),
        ];

        named.ShouldBe(
            unticked,
            ignoreOrder: true,
            $"{Runbook} §3 names {ItemList(named)} as the boxes it leaves empty, where the boxes "
                + $"it carries leave {ItemList(unticked)} unticked. The tally beside that sentence "
                + "can stay right while the list goes wrong, so the list is asserted against the "
                + "boxes rather than against the count. If the last empty box was ticked, the "
                + "sentence goes with it — a rig that owes nothing has nothing to list.");

        if (enumerated.Success)
        {
            NumberWord(enumerated.Groups["word"].Value, "the number of empty boxes it lists").ShouldBe(
                unticked.Length,
                $"{Runbook} §3 opens its list of empty boxes with "
                    + $"\"{enumerated.Groups["word"].Value}\" and then lists "
                    + $"{ItemList(named)}. That word is the fourth place this one count is written "
                    + "— §3's tally, §1's closing paragraph, the status banner, and here — and it "
                    + "is the one sitting closest to the list it is supposed to be counting.");
        }
    }

    [Fact]
    public void The_soak_preconditions_require_every_run_profile_rule_there_is()
    {
        // §3 item 2 is not the only place the runbook counts §2's rules. §4.1 restates the same
        // count as a range — "§2 rules 1–10 configured" — and a range is a count written so it
        // does not read as one. The_commissioning_checklist_counts_the_run_profile_rules_it_sends_the_operator_to
        // holds §3's copy and stops there, so this one moved by hand twice while nothing watched:
        // once when RE-608 added the theme rule, once when RE-745 restored the font-set and
        // curated-corpus rules. Getting it right twice is not the same as it being held.
        //
        // The soak is where a short range costs most. §4 is a 72-hour run whose only value is that
        // the profile it measures is the profile §2 requires; a precondition that stops short of the
        // last rule certifies a session nobody finished configuring, and §4.4 then records the
        // result as though it had been. Unlike every other rule in this file the shortfall leaves
        // no trace — the operator ticks a precondition that was true as written.
        string[] rules = RunProfileRules();

        Match configured = ConfiguredRuleRange.Match(Subsection(Doc(Runbook), SoakPreconditions));

        configured.Success.ShouldBeTrue(
            $"{Runbook} §4.1 no longer says which of §2's rules the soak needs configured. That "
                + "range is what makes the soak a measurement of the required profile rather than "
                + "of whatever state the machine was in; restore it, or retire this test with it "
                + "rather than leaving an unchecked number behind.");

        int last = int.Parse(
            configured.Groups["last"].Value, NumberStyles.None, CultureInfo.InvariantCulture);

        last.ShouldBe(
            rules.Length,
            $"{Runbook} §4.1 requires §2 rules 1–{last} before the soak, but §2 holds "
                + $"{rules.Length}. The rules past the range are ones the soak never asked for, so "
                + "a 72-hour result is recorded in §4.4 against a profile that was never fully "
                + "configured. Both move in the same commit, as §3 item 2's count does.");
    }

    [Fact]
    public void The_locale_requirement_quotes_the_FS_01_row_that_actually_carries_the_CJK_task()
    {
        // §3 item 5 makes ja-JP a commissioning blocker rather than a preference, and it earns
        // that by quoting the discovery task it is a precondition for. The quote is the load-
        // bearing part: this is a public path and cannot cite an internal record, so a reader
        // checking whether the item is still justified has only the quoted words and the OPEN id.
        //
        // Both halves can go stale silently and in opposite directions. FS-01's row can be
        // reworded — its task is unrun, so it is live text, not a settled record — leaving the
        // runbook quoting a sentence that is nowhere; or the id can be renumbered, which is the
        // failure that already happened once in this WI's own table and is the reason
        // The_theme_pin_cites_the_open_row_that_actually_carries_its_measurement exists.
        //
        // So the assertion is a relation, as that test's is: whatever row the item cites has to be
        // the row the item quotes. Reword both ends together and this stays green.
        string item = Subsection(Doc(Runbook), CommissioningChecklist)
            .Split("\n- [ ] ")
            .Where(static entry => entry.Contains(CjkLocale, StringComparison.Ordinal))
            .ToArray()
            .ShouldHaveSingleItem(
                $"{Runbook} §3 states {CjkLocale} in other than exactly one checklist item, so the "
                    + "item whose citation this test follows is not identifiable.");

        Match citation = QuotedDiscoveryTask.Match(item);

        citation.Success.ShouldBeTrue(
            $"{Runbook} §3's {CjkLocale} item no longer quotes an FS-01 OPEN row's discovery task. "
                + "That quote is what makes the locale packs a commissioning blocker rather than a "
                + "preference — this is a public path and cannot cite the internal probe record, "
                + "so the quoted words are the whole justification a reader can check.");

        string quoted = Collapse(citation.Groups["task"].Value);

        // Non-vacuous: an empty capture would be contained by every row in the table.
        quoted.ShouldNotBeNullOrWhiteSpace();
        quoted.ShouldContain(
            CjkLocale,
            Case.Sensitive,
            $"{Runbook} §3 quotes an FS-01 discovery task that does not mention {CjkLocale}, so the "
                + "quote no longer supports the requirement it is attached to.");

        string open = citation.Groups["open"].Value;

        // Case-insensitively, and on whitespace collapsed out of both: the runbook wraps the quote
        // across two indented lines and lower-cases its opening word to sit inside a sentence.
        // Neither is a difference in what was cited.
        Collapse(OpenRow(open, Fs01)).ShouldContain(
            quoted,
            Case.Insensitive,
            $"{Runbook} §3's {CjkLocale} item quotes {open}'s discovery task as \"{quoted}\", and "
                + $"{Fs01}'s {open} row does not say that. Either the row was reworded and the "
                + "quote was left behind, or the citation was renumbered onto whichever decision "
                + "holds that id today — a bare OPEN-n that resolves is not evidence it resolves "
                + "to the right thing.");
    }

    /// <summary>One half of §3's tally, as a number.</summary>
    /// <param name="tally">The matched tally sentence.</param>
    /// <param name="group">Which half — <c>ticked</c> or <c>empty</c>.</param>
    /// <returns>The count that half states.</returns>
    private static int TallyCount(Match tally, string group) =>
        NumberWord(tally.Groups[group].Value, $"§3's tally of its {group} boxes");

    /// <summary>
    /// A set of checklist item numbers, for a failure message. An empty set is spelled rather than
    /// left blank, because "names as the boxes it leaves empty" followed by nothing reads like a
    /// truncated message rather than like the claim it is.
    /// </summary>
    /// <param name="items">The item numbers, in the order they were read.</param>
    /// <returns>The list as prose, or <c>no items</c> when there are none.</returns>
    private static string ItemList(string[] items) =>
        items.Length == 0 ? "no items" : $"items {string.Join(", ", items)}";

    /// <summary>A count the runbook spells as a word, read back as a number.</summary>
    /// <param name="word">The word as the document writes it.</param>
    /// <param name="what">What it counts, for the failure message.</param>
    /// <returns>The number it spells.</returns>
    private static int NumberWord(string word, string what)
    {
        // Matched case-insensitively against the table's lower-case keys, because a word that
        // opens a sentence is capitalised — that is the sentence's punctuation, not a different
        // number.
        string[] spellings =
        [
            .. NumberWords.Keys.Where(key => string.Equals(key, word, StringComparison.OrdinalIgnoreCase)),
        ];

        string spelling = spellings.ShouldHaveSingleItem(
            $"{Runbook} writes {what} as \"{word}\", which this test cannot read as "
                + $"a number. Spell it as one of: {string.Join(", ", NumberWords.Keys)}.");

        return NumberWords[spelling];
    }

    /// <summary>
    /// Whether a passage still states that its measurement has not been taken. Non-vacuous by
    /// construction: an empty passage cannot answer, and would otherwise agree with anything.
    /// </summary>
    /// <param name="passage">The FS row or runbook section that records the state.</param>
    /// <param name="claim">The phrase both documents use while nothing has been measured.</param>
    /// <returns><see langword="true"/> while the passage says the measurement is outstanding.</returns>
    private static bool SaysUnmeasured(string passage, string claim)
    {
        passage.ShouldNotBeNullOrWhiteSpace(
            $"a passage that should record whether \"{claim}\" still holds is empty, so both "
                + "sides of this comparison would agree by saying nothing");

        return passage.Contains(claim, StringComparison.Ordinal);
    }

    /// <summary>One row of an FS module's open-decisions table, by its identifier.</summary>
    /// <param name="open">The <c>OPEN-n</c> id in the row's first cell.</param>
    /// <param name="document">
    /// The module holding the table. Defaults to FS-13, whose own table most callers read; OPEN
    /// ids are scoped per module, so a cross-module citation has to say which one it means.
    /// </param>
    /// <returns>The whole row, pipes included.</returns>
    private static string OpenRow(string open, string document = Fs13)
    {
        string[] rows =
        [
            .. Doc(document)
                .Split('\n')
                .Where(line => line.StartsWith($"| {open} |", StringComparison.Ordinal)),
        ];

        return rows.ShouldHaveSingleItem(
            $"{document}'s open-decisions table holds {rows.Length} rows for {open}, not one.");
    }

    /// <summary>
    /// One line of text with every run of whitespace collapsed to a single space. Markdown wraps
    /// prose and indents continuation lines, so a passage quoted across a line break is the same
    /// quote — and comparing it raw would fail on the layout rather than on the words.
    /// </summary>
    /// <param name="text">The passage as the document stores it.</param>
    /// <returns>The passage on one line, single-spaced and trimmed.</returns>
    private static string Collapse(string text) => Whitespace.Replace(text, " ").Trim();

    /// <summary>
    /// The body rows of §1's registration table — the header dropped, so a caller reads registered
    /// fields rather than column titles. The <c>|---|</c> separator never starts with <c>"| "</c>
    /// and falls out on its own.
    /// </summary>
    private static string[] RegistrationRows()
    {
        string[] rows =
        [
            .. Subsection(Doc(Runbook), RegistrationRecord)
                .Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.StartsWith("| ", StringComparison.Ordinal)),
        ];

        rows.ShouldNotBeEmpty($"{Runbook} §1 no longer holds a registration table.");
        rows[0].ShouldStartWith(
            "| Field | Value |",
            Case.Sensitive,
            $"{Runbook} §1's table no longer opens with the header this reads past — its columns "
                + "have moved, and every row offset below is now pointing at the wrong cell.");

        return [.. rows.Skip(1)];
    }

    /// <summary>The <c>Value</c> cell of a registration row — the one an operator fills in.</summary>
    /// <param name="row">A row of §1's table, pipes included.</param>
    /// <returns>The trimmed cell contents, empty while the field is unregistered.</returns>
    private static string ValueCell(string row) => row.Split('|')[2].Trim();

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
    /// The runbook §2's numbered rules, one string per rule and each carrying its whole body — the
    /// operator's copy of FS-13 §2.1's operating requirements. The section's closing commentary
    /// paragraph is not one of them and falls outside the last rule's block only because it is not
    /// numbered; that is deliberate, since prose explaining the rules must not be able to stand in
    /// for a rule that was removed.
    /// </summary>
    /// <returns>The rules in document order.</returns>
    private static string[] RunProfileRules()
    {
        string section = Subsection(Doc(Runbook), RunProfile);
        Match[] starts = [.. NumberedRule.Matches(section).Cast<Match>()];

        starts.ShouldNotBeEmpty($"{Runbook} §2 no longer holds a numbered list of run-profile rules.");

        // Each rule runs to the next one; the last runs to the commentary that follows the list,
        // which is the first line after it that is neither indented nor a numbered rule.
        return
        [
            .. starts.Select((start, index) =>
            {
                int end = index + 1 < starts.Length ? starts[index + 1].Index : Commentary(section, start.Index);
                return section[start.Index..end];
            }),
        ];
    }

    /// <summary>
    /// Where the last numbered rule stops — the first unindented line after it that does not
    /// continue the list. Markdown continuation lines are indented; the paragraph that follows the
    /// list is not.
    /// </summary>
    /// <param name="section">The whole of §2.</param>
    /// <param name="lastRule">Offset of the last rule's first character.</param>
    /// <returns>The offset the last rule's text ends at.</returns>
    private static int Commentary(string section, int lastRule)
    {
        int offset = lastRule;
        while (true)
        {
            int newline = section.IndexOf('\n', offset);
            if (newline < 0 || newline + 1 >= section.Length)
            {
                return section.Length;
            }

            offset = newline + 1;
            char first = section[offset];
            if (first is not (' ' or '\t' or '\n' or '\r'))
            {
                return offset;
            }
        }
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
