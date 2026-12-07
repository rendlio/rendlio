namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>spec/harness-config.yaml</c> — that it loads, and that its pins say what the documents they
/// were copied from say.
///
/// <para>Two values in it were deliberately unset for most of this repository's life, and neither
/// is any more: both were filled on 2026-11-27. The oracle <c>build</c> and <c>channel</c> carry
/// what the commissioning registered in <c>docs/ops/oracle-rig.md</c> §1 (RE-1143), and
/// <c>rubric.signedDate</c> carries the date RUBRIC §12 was signed on (RE-1144). Both are asserted
/// here rather than described, and in both directions — an equivalence row holds each against the
/// document it was copied from, and a head-on row says which of the two states the repository is
/// in, so blanking the source and nulling the pin together could not pass unnoticed.</para>
/// </summary>
public sealed class ConfigTests
{
    private const string Rubric = "docs/RUBRIC.md";

    /// <summary>The registration record FS-13 §2.3 copies the oracle pin out of.</summary>
    private const string RigRecord = "docs/ops/oracle-rig.md";

    /// <summary>The registration record FS-13 §1.6's store pin is held equal to.</summary>
    private const string ConfidentialStoreRecord = "docs/ops/confidential-store.md";

    /// <summary>
    /// The Excel build the committed config pins, as <see cref="RigRecord"/> §1 registers it.
    /// A literal here and a row there, held equal by
    /// <see cref="The_oracle_pin_is_the_build_and_channel_the_ops_record_registers"/> — so this
    /// constant cannot be the only thing that moved.
    /// </summary>
    private const string PinnedBuild = "16.0.20326.20144";

    /// <summary>The channel code pinned beside it — FS-13 §2.3's <c>&lt;channelCode&gt;</c>.</summary>
    private const string PinnedChannel = "CC";

    /// <summary><see cref="RigRecord"/>'s heading for the first export's result.</summary>
    private const string FirstExportResult = "### 7.3 Result";

    /// <summary>
    /// <see cref="RigRecord"/>'s headings for every export the record keeps a result for, in the
    /// order it keeps them. §7.3 is the commissioning smoke and is permanent; a §7.n beyond it is
    /// the same smoke re-taken after a §2.4 re-baseline, which the pinned build has to be named by
    /// somewhere — and after a move it is not §7.3 that names it. Sections beyond the first are
    /// OPTIONAL by design: a repository whose pin has never moved has only §7.3, and this list must
    /// not oblige a heading that no re-baseline has earned.
    /// </summary>
    private static readonly string[] ExportResults = [FirstExportResult, "### 7.4 Result"];

    /// <summary>
    /// The phrase that record writes while a measurement is still outstanding — the same one its
    /// §4.4 uses for the unrun soak.
    /// </summary>
    private const string NotYetRun = "Not yet run";

    private static HarnessConfig Committed
    {
        get
        {
            HarnessConfigReader.Result loaded = HarnessConfigReader.Load(TestCorpus.RepoRoot);
            loaded.Findings.ShouldBeEmpty();
            return loaded.Config.ShouldNotBeNull();
        }
    }

    [Fact]
    public void The_committed_config_loads()
    {
        Committed.Version.ShouldBe(HarnessConfigReader.SupportedVersion);
    }

    [Fact]
    public void The_oracle_pin_is_the_build_and_channel_the_ops_record_registers()
    {
        // FS-13 §2.1 registers the machine, its Windows build, and its Excel build + channel in
        // docs/ops/oracle-rig.md, and §2.3 COPIES THE LAST TWO HERE. That copy is the whole of what
        // this asserts, and it is asserted rather than assumed for the reason §2.3 gives the pin at
        // all: a build number nobody measured is indistinguishable from a measured one once it is
        // sitting in a config file, so the value here has to be traceable to the row an operator
        // filled in from the machine.
        //
        // Until 2026-11-27 this test said the opposite — both halves null, because no rig had been
        // registered — and it carried the note that it would change to this form rather than be
        // deleted when one was. RE-1143 commissioned the rig; this is that change. It is still the
        // test that says which state the repo is in, and it still cannot be satisfied by a value
        // typed into the config alone: the registration row has to say the same thing.
        Committed.Oracle.IsPinned.ShouldBeTrue();
        Committed.Oracle.BaselineDirectory.ShouldBe(PinnedBuild + "-" + PinnedChannel);

        string registered = RegistrationValue("Excel build + channel");

        registered.ShouldBe(
            PinnedBuild + "-" + PinnedChannel,
            $"{RigRecord} §1 registers an Excel build + channel that spec/harness-config.yaml does "
                + "not pin. FS-13 §2.3 copies that row into the config, so a disagreement means "
                + "either the pin moved without the record or the record moved without the pin — "
                + "and every score published under it would name a build the rig never ran.");

        Committed.Oracle.Build.ShouldBe(PinnedBuild);
        Committed.Oracle.Channel.ShouldBe(PinnedChannel);

        // And the machine's two digests, which are the other half of §2.2's cross-check: a sidecar
        // compares against these rows, so a blank one is a cross-check with nothing on the far side.
        RegistrationValue("Machine name").ShouldNotBeNullOrWhiteSpace();
        RegistrationValue("Font-list hash").ShouldNotBeNullOrWhiteSpace();
        RegistrationValue("Resolved system palette hash").ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_pin_and_the_first_export_it_rests_on_stand_or_fall_together()
    {
        // The test above holds the pin to §1's registration table — to what the machine IS. This
        // one holds it to the single thing §1 cannot vouch for: that the machine it registers has
        // actually printed a PDF. docs/ops/oracle-rig.md §7.1 makes the pin a PRECONDITION of that
        // first export and §7.3 records its outcome, so of the four combinations of "a build is
        // pinned" and "an export has been run" exactly one is a state this repository may be in.
        //
        // Both of the other two are quiet. A pin left standing over a §7.3 that says nothing was
        // ever exported names oracle/<build>-<channelCode>/ as the tree every published score is
        // measured against while the record underneath says no run ever produced one — which is
        // the state this repository was in for its whole life before 2026-11-27, and the state a
        // revert of that record alone would put it back into without touching a single pin. A §7.3
        // reporting a passing export with no pin behind it is the mirror: §7.1's preconditions say
        // the run could not have started, so the result came from somewhere else.
        //
        // A re-baseline (§2.4) moves the pin off the build §7.3 exported under, and the invariant
        // survives it unchanged: the record must name the CURRENTLY pinned tree in SOME export
        // result, not in §7.3 specifically. That is why the containment below is over every §7.n
        // Result section the record carries rather than over the first one. The alternative — hold
        // §7.3 to the moved pin — would ask a dated record of the 2026-11-27 run to name a build it
        // did not run under, which is the one thing a result section may never do.
        bool pinned = Committed.Oracle.IsPinned;
        string result = RigSection(FirstExportResult);
        bool exported = !result.Contains(NotYetRun, StringComparison.Ordinal);

        exported.ShouldBe(
            pinned,
            pinned
                ? $"{RigRecord} §7.3 still reads \"{NotYetRun}\" while "
                    + RepoLocator.ConfigRelativePath + " pins a build. The pin names a baseline "
                    + "tree, §7.1 makes the pin a precondition of the export that fills it, and "
                    + "§7.3 is where that export's outcome is recorded — so a pin over an unrun "
                    + "§7.3 publishes scores against a rig its own record says never exported."
                : $"{RigRecord} §7.3 records a first export while "
                    + RepoLocator.ConfigRelativePath + " pins no build. §7.1 lists the pin among "
                    + "the preconditions of that run, so either the result was produced somewhere "
                    + "the preconditions did not hold, or the pin was removed and the record it "
                    + "rested on was left behind.");

        if (!pinned)
        {
            return;
        }

        // Positive evidence, not merely the absence of the phrase: an emptied §7.3 contains no
        // "Not yet run" either, and would otherwise read as a recorded export.
        string pinnedTree = Committed.Oracle.BaselineDirectory.ShouldNotBeNull();
        string[] present = [.. ExportResults.Where(RigHasSection)];

        present.ShouldNotBeEmpty($"{RigRecord} carries no export result section at all.");
        present.Select(RigSection).ShouldContain(
            section => section.Contains(pinnedTree, StringComparison.Ordinal),
            $"no export result in {RigRecord} §7 names the baseline tree "
                + RepoLocator.ConfigRelativePath + " pins (" + pinnedTree + "), so no export into "
                + "it can be shown to have happened. §7.2 step 2 writes that directory and each "
                + "result table carries it in the \"Baseline tree written\" row. After a §2.4 "
                + "re-baseline this is the assertion that catches a pin moved without the smoke "
                + "being re-taken on the new build — the state in which the pinned tree exists "
                + "nowhere but in the config.");
    }

    [Fact]
    public void A_pinned_oracle_names_the_directory_fs13_keys_baselines_on()
    {
        // §2.3's worked example, exercised on the type rather than committed as data.
        var pinned = new OraclePin("16.0.19029.20144", "MEC");

        pinned.IsPinned.ShouldBeTrue();
        pinned.BaselineDirectory.ShouldBe("16.0.19029.20144-MEC");
    }

    [Fact]
    public void The_recorded_signature_state_is_the_one_the_rubrics_own_rows_are_in()
    {
        // RUBRIC §12 carries three signature rows and the config records whether they are filled.
        // Two copies of one fact, so this compares them — in the direction that is true today and in
        // the one that was true before RE-1144. The row is an equivalence rather than an assertion
        // of either state, which is why signing the rubric did not require rewriting it.
        string rubric = File.ReadAllText(Absolute(Rubric));
        int section = rubric.IndexOf("## 12. Signature", StringComparison.Ordinal);
        section.ShouldBeGreaterThan(-1, $"{Rubric} has no '## 12. Signature' heading.");

        bool blank = rubric[section..].Contains("| ______________________ |", StringComparison.Ordinal);

        Committed.Rubric.IsSigned.ShouldBe(
            !blank,
            blank
                ? $"{Rubric} §12 has blank signature rows, so rubric.signedDate must be null."
                : $"{Rubric} §12 has been signed — record the date in spec/harness-config.yaml.");
    }

    [Fact]
    public void The_rubric_is_signed_and_the_date_is_the_one_section_12_states()
    {
        // The state the repository is actually in since RE-1144, asserted head-on rather than left
        // to the equivalence above — which would hold just as well if someone blanked §12 and
        // nulled the date together. This is the row that says WHICH of the two states this is, and
        // it is the precondition every scoring verb is gated on: a corpus run gets past the
        // rubric-signature gate because of this value and nothing else.
        DateOnly signed = Committed.Rubric.SignedDate.ShouldNotBeNull(
            $"{Rubric} §12 is signed, so spec/harness-config.yaml must record the date.");

        signed.ShouldBe(new DateOnly(2026, 11, 27));

        // And the document states the same date in all three places it states one — the header's
        // Status field, the header's Applies-from field, and §12's own row. A config date that
        // drifted from §12's would attest a signature no reader of the rubric can find; a header
        // still calling the document unsigned would contradict the section beneath it, and it is
        // the line a reader of the published rubric meets first. The literals are safe to spell
        // because the line above pins the value they have to match. Only the word and the date are
        // pinned in the Status field — what follows it in parentheses is free text about how the
        // signature was obtained, and nothing reads it.
        const string Iso = "2026-11-27";
        string rubric = File.ReadAllText(Absolute(Rubric));

        rubric.ShouldContain($"**Status:** signed {Iso}");
        rubric.ShouldContain($"**Applies from:** {Iso}");
        rubric[rubric.IndexOf("## 12. Signature", StringComparison.Ordinal)..]
            .ShouldContain($"| {Iso} |");
    }

    [Fact]
    public void The_rubric_version_matches_the_rubric_document()
    {
        // The version travels into every score.json (FS-13 §3.1 RubricVersion) and into the
        // scoreboard. Two copies of a version number is one copy too many unless something checks
        // them.
        string header = File.ReadAllText(Absolute(Rubric))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .First(line => line.StartsWith("**Version:**", StringComparison.Ordinal));

        header.ShouldContain(Committed.Rubric.Version);
    }

    [Fact]
    public void The_font_profiles_are_the_two_fs13_defines()
    {
        Committed.FontProfiles.ShouldBe(["ms-fonts", "ofl-only"], ignoreOrder: false);
        HarnessConfigReader.KnownFontProfiles.ShouldBe(["ms-fonts", "ofl-only"], ignoreOrder: false);
    }

    [Fact]
    public void The_paths_are_the_fs13_layout_and_the_two_git_ignored_ones_are_ignored()
    {
        Committed.Paths.Corpus.ShouldBe("corpus");
        Committed.Paths.Oracle.ShouldBe("oracle");
        Committed.Paths.Runs.ShouldBe("runs");

        // The corpus is real-world workbooks we have no right to publish and the oracle renders are
        // real Excel output; both are the project's moat (FS-13 §1.1, URS SEC-07). A committed one
        // would be a licensing incident, not a mistake.
        //
        // Each rule is matched as a whole LINE, not as a substring of the file. `corpus/` also occurs
        // inside .gitignore's own comments (the block naming `corpus/public`, the fuzzing block naming
        // `spec/fuzz-corpus/`), so a whole-file substring test stayed green with the rule itself
        // deleted — the one mutation this guard exists to catch (RE-920). The two root-anchored
        // siblings were never ambiguous; they take the same form so the three read alike. No control
        // is needed: a reader that goes blind returns no lines at all, and that reddens rather than
        // passes.
        string[] ignoreRules =
        [
            .. File.ReadAllText(Absolute(".gitignore")).Split('\n').Select(line => line.TrimEnd('\r')),
        ];

        ignoreRules.ShouldContain(
            "corpus/",
            ".gitignore no longer carries `corpus/` as a rule of its own — the other mentions of those "
                + "characters in that file are prose. Either the corpus tier moved (FS-13 §1.1 keeps it "
                + "out of git, and URS SEC-07 is why), or the rule was dropped and a corpus checkout at "
                + "the FS-13 §1.2 path is one `git add -A` away from a licensing incident.");
        ignoreRules.ShouldContain(
            "/oracle/",
            ".gitignore no longer carries `/oracle/` as a rule of its own (FS-13 §1.2, root-anchored).");
        ignoreRules.ShouldContain(
            "/runs/",
            ".gitignore no longer carries `/runs/` as a rule of its own (FS-13 §1.2, root-anchored).");
    }

    [Fact]
    public void The_reference_date_is_the_deterministic_anchor_fs04_already_defines()
    {
        // FS-04 §5.7: with no --reference-date, a --deterministic run anchors to 2000-01-01, and
        // FS-13 §3 step 1 renders with --deterministic. Stating it here rather than defaulting to it
        // is what keeps a clock out of this project.
        Committed.ReferenceDate.ShouldBe(new DateOnly(2000, 1, 1));

        File.ReadAllText(Absolute("docs/FS/FS-04-conditional-formatting.md"))
            .ShouldContain("in `--deterministic` mode 2000-01-01");
    }

    [Fact]
    public void The_release_under_test_is_the_gate_rubric_7_computes_its_denominator_for()
    {
        // RUBRIC §7 opens "For the M1 engine-alpha gate (G1)" and §7.1 defines M1's committed scope
        // as "every tag's milestone in spec/features.yaml is M1" — the one release whose scope the
        // rubric states. FS-13 OPEN-29 carries what a later one commits to, so this pin does not
        // move ahead of that row.
        Committed.Release.ShouldBe("M1");

        File.ReadAllText(Absolute(Rubric)).ShouldContain(
            "For the M1 engine-alpha gate (G1):",
            Case.Sensitive,
            $"{Rubric} §7 is what this pin is set from.");
    }

    [Fact]
    public void The_releases_a_config_may_name_are_the_registrys_milestones_less_out()
    {
        // Not a list restated here: FS-00 §7 fixes the vocabulary and gen-features is its gate, so
        // the pin's admissible values move with that file. OUT is dropped because RUBRIC §8 puts it
        // beyond every release, which a release equal to it could not be.
        HarnessConfigReader.KnownReleases.ShouldBe(
            ["M1", "M1S", "M2", "M4", "M5", "M6"],
            ignoreOrder: false);

        HarnessConfigReader.KnownReleases.ShouldContain(Committed.Release);
    }

    [Fact]
    public void A_config_naming_a_release_the_registry_does_not_use_is_rejected()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            Valid().Replace("release: M1", "release: M3", StringComparison.Ordinal));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains("release 'M3'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_config_naming_out_as_the_release_is_rejected()
    {
        // OUT is a milestone and never a release: RUBRIC §8 reads it as beyond every release, so a
        // run pinned to it would put every OUT-tagged feature both inside and outside its own scope.
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            Valid().Replace("release: M1", "release: OUT", StringComparison.Ordinal));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains("release 'OUT'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_config_with_no_release_is_rejected_rather_than_defaulted()
    {
        // A default would be the same value with nobody's name on it, and RUBRIC §8's whole verdict
        // turns on it.
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            Valid().Replace("release: M1\n", string.Empty, StringComparison.Ordinal));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains("declares no 'release'", StringComparison.Ordinal));
    }

    [Fact]
    public void The_confidential_store_is_the_machine_both_ops_records_register()
    {
        // FS-13 §1.6's store is a machine, and three documents name it: the pin, the rig record and
        // the store record. Held equal here so a move cannot be half-applied — the failure that
        // would otherwise follow is a run on the moved machine reading a store path from a record
        // nobody updated, which is a corpus that appears to have shrunk.
        ConfidentialRunnerPin pin = Committed.ConfidentialRunner.ShouldNotBeNull(
            $"{ConfidentialStoreRecord} registers a confidential store, so spec/harness-config.yaml "
                + "has to pin the machine it is on. FS-13 OPEN-5's sign-off is what put it there.");

        RegistrationValue("Machine name").ShouldContain(
            pin.Machine,
            Case.Sensitive,
            $"{RigRecord} §1 registers the rig on a machine the confidential-store pin does not name.");

        StoreRegistrationValue("Machine name").ShouldContain(
            pin.Machine,
            Case.Sensitive,
            $"{ConfidentialStoreRecord} §1 registers a machine the pin does not name.");

        StoreRegistrationValue("Store path").ShouldContain(
            pin.Store,
            Case.Sensitive,
            $"{ConfidentialStoreRecord} §1 registers a store path the pin does not name.");
    }

    [Fact]
    public void The_store_record_states_what_the_sign_off_does_not_cover()
    {
        // The half of OPEN-5 that is NOT decided. A record that listed only what was met would read
        // as a hardened store, which is the one thing §3 of it exists to prevent — so the section
        // has to be there and has to be unticked.
        string record = File.ReadAllText(Absolute(ConfidentialStoreRecord))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        record.ShouldContain("## 3. What is NOT met");
        record.ShouldContain("Nothing in this list is waived.");
        record.ShouldContain("- [ ]", customMessage:
            $"{ConfidentialStoreRecord} §3 has no outstanding item left. Either the container, the "
                + "RBAC, the access logging, the runner and the confidential band baseline are all "
                + "met — in which case FS-13 §1.6 and OPEN-5 move too — or the list stopped being a "
                + "list of what is outstanding.");
    }

    [Fact]
    public void No_secret_shaped_value_is_in_the_committed_config()
    {
        // The file is committed and the repo goes public at M2. The corpus containers are reached
        // with the nightly workflow's federated OIDC identity, so there is nothing here to leak —
        // which is a property worth asserting rather than remembering.
        string text = File.ReadAllText(Absolute("spec/harness-config.yaml"));

        foreach (string shape in new[]
        {
            "AccountKey",
            "sig=",
            "sv=20",
            "DefaultEndpointsProtocol",
            "SharedAccessSignature",
            "client_secret",
        })
        {
            text.ShouldNotContain(shape, Case.Insensitive);
        }
    }

    [Fact]
    public void A_config_naming_an_undefined_font_profile_is_rejected()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            Valid().Replace("  - ofl-only", "  - ofl-onlt", StringComparison.Ordinal));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains("ofl-onlt", StringComparison.Ordinal));
    }

    [Fact]
    public void A_config_pinning_half_an_oracle_is_rejected()
    {
        // A build with no channel names a directory §2.3 cannot spell; a channel with no build is a
        // claim about a rig nobody registered.
        //
        // Built by REMOVING the committed channel rather than by adding a build to an empty pin:
        // since RE-1143 the committed config pins both halves, and the old rewrite — which looked
        // for `build: null` — would match nothing and hand the reader a valid config.
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(HalfPinned());

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains("pins only half the oracle", StringComparison.Ordinal));
    }

    [Fact]
    public void A_config_naming_no_font_profile_says_so_even_beside_an_unrelated_problem()
    {
        // The guard on this finding counts what the fontProfiles block itself added, not the whole
        // file's list. Counted from zero it would go unsaid on any config that also had an earlier
        // problem — and the oracle block is read first, so "pins only half the oracle" is enough to
        // hide it.
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            HalfPinned()
                .Replace(
                    "fontProfiles:\n  - ms-fonts\n  - ofl-only\n",
                    "fontProfiles: []\n",
                    StringComparison.Ordinal));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(
            finding => finding.Contains("pins only half the oracle", StringComparison.Ordinal));
        loaded.Findings.ShouldContain(
            finding => finding.Contains("names no font profile", StringComparison.Ordinal),
            "an empty fontProfiles is a run that would score nothing, whatever else is wrong with "
                + "the file.");
    }

    [Fact]
    public void An_undeclared_config_key_is_rejected()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(Valid() + "ssimFloor: 0.97\n");

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains("'ssimFloor'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_config_of_another_schema_version_is_rejected_rather_than_read_anyway()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read(
            Valid().Replace("version: 1\n", "version: 2\n", StringComparison.Ordinal));

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldContain(finding => finding.Contains("declares version 2", StringComparison.Ordinal));
    }

    [Fact]
    public void A_config_that_will_not_parse_names_the_line()
    {
        HarnessConfigReader.Result loaded = HarnessConfigReader.Read("version: 1\noracle: \"never closed\n");

        loaded.Config.ShouldBeNull();
        loaded.Findings.ShouldHaveSingleItem();
        loaded.Findings[0].ShouldContain("line ");
    }

    /// <summary>The committed file's text — the starting point every negative case breaks one line of.</summary>
    private static string Valid() =>
        File.ReadAllText(Absolute("spec/harness-config.yaml"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// The committed config with its channel struck — a build pinned and no channel, which is
    /// FS-13 §2.3's "only half the oracle".
    /// </summary>
    /// <returns>The config text, one line short of a baseline directory.</returns>
    /// <remarks>
    /// Self-checked, because the failure it guards against is silent: a rewrite that matched
    /// nothing would return the committed config unchanged, the reader would load it clean, and the
    /// negative case would be reported as a red about the reader.
    /// </remarks>
    private static string HalfPinned()
    {
        string committed = Valid();
        string half = committed.Replace(
            "  channel: " + PinnedChannel,
            "  channel: null",
            StringComparison.Ordinal);

        half.ShouldNotBe(
            committed,
            $"spec/harness-config.yaml no longer writes `channel: {PinnedChannel}`, so the half-pin "
                + "these cases are built from was never made.");

        return half;
    }

    /// <summary>
    /// One section of <c>docs/ops/oracle-rig.md</c>, sliced by heading and closing on the next
    /// heading at any level.
    /// </summary>
    /// <param name="heading">The section's heading line, exactly as the record writes it.</param>
    /// <returns>The section including its heading.</returns>
    /// <remarks>
    /// Self-checked on both ends. A heading that has moved fails by name rather than by returning
    /// nothing, and a section with no body fails too — a passage that says nothing agrees with
    /// every claim made about what it says.
    /// </remarks>
    private static string RigSection(string heading)
    {
        string document = File.ReadAllText(Absolute(RigRecord))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        int start = document.IndexOf(heading, StringComparison.Ordinal);

        start.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{RigRecord} no longer holds a \"{heading}\" heading, so the passage this reads is "
                + "not the one the record keeps that state in any more.");

        int next = document.IndexOf("\n#", start + heading.Length, StringComparison.Ordinal);
        string section = next < 0 ? document[start..] : document[start..next];

        section[heading.Length..].ShouldNotBeNullOrWhiteSpace(
            $"{RigRecord}'s \"{heading}\" section is a heading with nothing under it.");

        return section;
    }

    /// <summary>Whether <c>docs/ops/oracle-rig.md</c> carries a heading at all.</summary>
    /// <param name="heading">The heading, as the record spells it.</param>
    /// <returns><see langword="true"/> when the record has it.</returns>
    /// <remarks>
    /// Split out from <see cref="RigSection"/>, which asserts the heading is present: §7.4 and any
    /// later one is earned by a re-baseline, so asking whether one is there must not be the same
    /// call as demanding it.
    /// </remarks>
    private static bool RigHasSection(string heading) =>
        File.ReadAllText(Absolute(RigRecord))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Contains(heading, StringComparison.Ordinal);

    /// <summary>
    /// The <c>Value</c> cell of one row of <c>docs/ops/oracle-rig.md</c> §1's registration table.
    /// </summary>
    /// <param name="field">The row's <c>Field</c> cell, exactly as the table writes it.</param>
    /// <returns>The registered value, trimmed of the backticks the record sets hashes in.</returns>
    private static string RegistrationValue(string field)
    {
        string[] rows =
        [
            .. File.ReadAllLines(Absolute(RigRecord))
                .Select(static line => line.Trim())
                .Where(line => line.StartsWith("| " + field + " |", StringComparison.Ordinal)),
        ];

        string row = rows.ShouldHaveSingleItem(
            $"{RigRecord} §1 holds {rows.Length} rows for \"{field}\", not one.");

        return row.Split('|')[2].Trim().Trim('`');
    }

    /// <summary>
    /// The <c>Value</c> cell of one row of <c>docs/ops/confidential-store.md</c> §1's registration
    /// table.
    /// </summary>
    /// <param name="field">The row's <c>Field</c> cell, exactly as the table writes it.</param>
    /// <returns>The registered value, trimmed of the backticks the record sets paths in.</returns>
    /// <remarks>
    /// The same reader as <see cref="RegistrationValue"/> over the other record, and self-checked
    /// the same way: a row that has been renamed fails by name rather than by matching nothing,
    /// because a cell nobody found agrees with every claim made about it.
    /// </remarks>
    private static string StoreRegistrationValue(string field)
    {
        string[] rows =
        [
            .. File.ReadAllLines(Absolute(ConfidentialStoreRecord))
                .Select(static line => line.Trim())
                .Where(line => line.StartsWith("| " + field + " |", StringComparison.Ordinal)),
        ];

        string row = rows.ShouldHaveSingleItem(
            $"{ConfidentialStoreRecord} §1 holds {rows.Length} rows for \"{field}\", not one.");

        return row.Split('|')[2].Trim().Trim('`');
    }

    private static string Absolute(string relativePath) =>
        Path.Combine(TestCorpus.RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
