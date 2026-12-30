using System.Text;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// <c>spec/recalc-profile-v1.yaml</c> (FS-11 §6) and the reader that holds the engine to it.
/// </summary>
/// <remarks>
/// <para>Two oracles, and neither is a transcription. The <b>committed file</b> is compared against
/// the embedded resource byte for byte, so the promise published on rendlio.com and the promise the
/// preflight refuses against cannot become two documents. The <b>FS itself</b> supplies the shape:
/// §6's fenced example is read out of <c>docs/FS/FS-11-recalculation.md</c> and parsed, so the
/// reader is held to the document rather than to a copy of it that ages.</para>
/// <para>A whole-file <c>ShouldContain</c> would pin nothing here — the file is data and every
/// assertion below reads a structure out of it.</para>
/// </remarks>
public sealed class RecalcProfileTests
{
    /// <summary>
    /// The published promise and the enforced one are one artefact. FS-00 §3 R3 keeps engine code
    /// off the file system, so the profile ships embedded — and the whole point of embedding the
    /// <em>committed</em> file rather than a copy is that a drift is impossible rather than
    /// unlikely.
    /// </summary>
    [Fact]
    public void The_embedded_resource_is_the_committed_file()
    {
        byte[] embedded = RecalcProfile.ReadResource();
        byte[] committed = File.ReadAllBytes(RepoPaths.RecalcProfile);

        embedded.ShouldBe(
            committed,
            $"The resource embedded in Rendlio.Recalc is not '{RecalcProfile.SourcePath}' as "
            + "committed. FS-11 §6 publishes that file and FS-11 §2.7 (c) refuses against it; two "
            + "copies is a published promise the engine does not keep.");
    }

    /// <summary>The header FS-11 §6 fixes: the schema tag, the engine, and the clock binding.</summary>
    [Fact]
    public void The_published_profile_states_its_schema_engine_and_clock_binding()
    {
        RecalcProfile profile = RecalcProfile.Published;

        profile.Schema.ShouldBe(RecalcProfile.SchemaId);
        profile.ProfileVersion.ShouldBe("1.1");
        profile.Engine.ShouldBe("formualizer", "ADR-019 chose Formualizer on capability (FS-11 §5.1).");
        profile.EngineVersion.ShouldNotBeEmpty();
        profile.ClockBinding.ShouldBe(
            RecalcProfile.ReferenceDateClockBinding,
            "FS-11 §6 rule 2 struck the excluded-by-design `clock` list and put this statement in "
            + "its place: NOW and TODAY evaluate to the run's reference date (§2.7 (d), §3.5).");
    }

    /// <summary>
    /// FS-11 §6 rule 4, as amended by RE-1185: the formatting scope is populated and strict-v1 is
    /// not, and the two emptinesses were never the same one.
    /// </summary>
    /// <param name="scope">The scope name.</param>
    [Theory]
    [InlineData(RecalcProfile.FormattingScope)]
    [InlineData(RecalcProfile.StrictV1Scope)]
    public void Both_scopes_are_published(string scope) =>
        RecalcProfile.Published.Scopes.ShouldContainKey(
            scope,
            $"FS-11 §6 states two scopes and '{scope}' is one of them. A scope the document does "
            + "not carry promises nothing, and §2.7 (c) row 1 would then refuse every rule.");

    /// <summary>
    /// The formatting scope carries what phase 3e certified, and strict-v1 carries nothing until
    /// the FS-13 rig has been run at M4.
    /// </summary>
    /// <remarks>
    /// The number is not restated here and could not usefully be: which functions are in the scope
    /// is a MEASUREMENT, and the assembly that takes it is the native lane's
    /// <c>FormattingProfileCertificationTests</c>, which asserts the published list equals the set
    /// of functions with a passing certification row and nothing else. What this row holds is the
    /// half that survives without an engine — that the scope is not empty, and that strict-v1 is.
    /// </remarks>
    [Fact]
    public void The_formatting_scope_is_populated_and_strict_v1_is_not()
    {
        RecalcProfile.Published.FunctionsInScope(RecalcProfile.FormattingScope).ShouldNotBeEmpty(
            "FS-11 §6 rule 4 as amended: phase 3e (RE-1185) certified this scope against "
            + "Excel-saved values. An empty scope here would refuse every conditional-formatting "
            + "expression in the product.");

        RecalcProfile.Published.FunctionsInScope(RecalcProfile.StrictV1Scope).ShouldBeEmpty(
            "FS-11 §6 rule 1 gives strict-v1 a different oracle — the FS-13 Excel rig — and §3 "
            + "ships at M4. Nothing has been run against it, so the scope promises nothing.");
    }

    /// <summary>
    /// <b>The shape census, and the reason it lives in this assembly rather than in the native
    /// lane.</b> Every published entry carries <c>argForms</c> and a <c>certifiedBy</c> naming a
    /// fixture directory that exists.
    /// </summary>
    /// <remarks>
    /// <para>The certification measurement itself needs the Rust shim, so it is in
    /// <c>native/native.sln</c> and <c>dotnet test rendlio.sln</c> never reaches it. That leaves a
    /// gap this row closes: without it, a later change could add a function to
    /// <c>scopes.formatting</c> with no fixture behind it and every gate the tree runs on every
    /// work item would stay green, while the published promise — which FS-11 §2.7 (c) row 1's
    /// refusal reads — had grown an uncertified entry. Nothing here evaluates anything, so it costs
    /// a file-existence check and runs everywhere.</para>
    /// <para>It is deliberately <b>shape only</b>. It cannot tell whether the named row certifies
    /// the named function, or whether it passes; that is the native lane's, and the two together
    /// are what FS-11 §6 rule 1 asks for.</para>
    /// </remarks>
    [Fact]
    public void Every_published_entry_carries_arg_forms_and_a_certification_fixture_that_exists()
    {
        List<string> broken = [];
        foreach ((string scope, IReadOnlyList<ProfileFunction> functions) in RecalcProfile.Published.Scopes)
        {
            foreach (ProfileFunction function in functions)
            {
                if (function.ArgForms.Count == 0 || function.ArgForms.Any(string.IsNullOrWhiteSpace))
                {
                    broken.Add($"{scope}/{function.Name}: states no argForms");
                }

                // `REC/format-eval-certify-math#row4` — the directory is everything left of the
                // '#', under spec/fixtures/. The row anchor itself is not resolved here: a row
                // number is a fact about bytes this assembly does not open.
                string anchor = function.CertifiedBy;
                string directory = anchor.Split('#')[0];
                if (directory.Length == 0)
                {
                    broken.Add($"{scope}/{function.Name}: certifiedBy '{anchor}' names no fixture");
                    continue;
                }

                string path = Path.Combine(
                    RepoPaths.Root,
                    "spec",
                    "fixtures",
                    directory.Replace('/', Path.DirectorySeparatorChar));

                if (!Directory.Exists(path))
                {
                    broken.Add($"{scope}/{function.Name}: certifiedBy '{anchor}' names "
                        + $"spec/fixtures/{directory}, which does not exist");
                }
            }
        }

        string.Join("; ", broken).ShouldBeEmpty(
            "FS-11 §6 rule 1: a function enters a scope only with at least one certification "
            + "fixture, and §6's format gives every entry argForms as well. An entry failing "
            + "either is a published promise with nothing behind it.");
    }

    /// <summary>
    /// FS-11 §3.4's table, as data. Five categories and no <c>clock</c> one: §6 rule 2 struck it,
    /// and a file still carrying it is stale — which would make this engine refuse the one row
    /// §2.7 (d) binds.
    /// </summary>
    [Fact]
    public void The_excluded_by_design_families_are_section_34s_five_categories()
    {
        RecalcProfile profile = RecalcProfile.Published;

        profile.ExcludedByDesign.Keys.ShouldBe(
            ["rng", "environment", "dynamicReference", "externalData", "pivotCube"],
            ignoreOrder: true,
            "FS-11 §3.4's table has five rows and §6 writes them as these five categories.");

        profile.ExcludedByDesign["rng"].ShouldBe(["RAND", "RANDBETWEEN", "RANDARRAY"]);
        profile.ExcludedByDesign["environment"].ShouldBe(["INFO", "CELL"]);
        profile.ExcludedByDesign["dynamicReference"].ShouldBe(["INDIRECT", "OFFSET"]);
        profile.ExcludedByDesign["externalData"].ShouldBe(["RTD", "WEBSERVICE"]);
        profile.ExcludedByDesign["pivotCube"].Count.ShouldBe(
            8,
            "FS-11 §3.4's pivot/cube row names GETPIVOTDATA and the seven CUBE functions.");
    }

    /// <summary>
    /// The clock row is bound rather than excluded (FS-11 §3.4's closing paragraph, §2.7 (d)). A
    /// profile that excluded it would refuse <c>=D$1=TODAY()</c> into blankness, which is precisely
    /// the fidelity the binding exists to keep.
    /// </summary>
    [Theory]
    [InlineData("NOW")]
    [InlineData("TODAY")]
    public void The_clock_row_is_not_excluded_by_design(string function) =>
        RecalcProfile.Published.IsExcludedByDesign(function).ShouldBeFalse(
            $"FS-11 §3.4: '{function}' is no longer excluded by design in either mode — §2.7 (d) "
            + "binds it to the run's reference date instead.");

    /// <summary>§6's <c>structuralExclusions</c>, which apply to both scopes (rule 2).</summary>
    [Fact]
    public void The_structural_exclusions_are_the_five_the_document_lists() =>
        RecalcProfile.Published.StructuralExclusions.ShouldBe(
            [
                "external-references",
                "iterative-calculation",
                "circular-references",
                "dynamic-arrays",
                "cse-arrays",
            ],
            ignoreOrder: true);

    /// <summary>
    /// The lookup is case-insensitive, which is a decision about this comparison and not about
    /// Excel: the profile is written in the canonical upper-case spelling and the engine's spelling
    /// is the shim's, so an ordinal comparison would turn a spelling difference into a refusal
    /// naming a function the profile names.
    /// </summary>
    [Theory]
    [InlineData("rand")]
    [InlineData("Rand")]
    [InlineData("RAND")]
    public void Excluded_by_design_is_matched_whatever_the_engine_spells_it(string spelling) =>
        RecalcProfile.Published.IsExcludedByDesign(spelling).ShouldBeTrue();

    /// <summary>
    /// The row above is the excluded half of that decision; this is the scope half, which is the
    /// half with a consequence. A scope lookup that missed on casing would refuse a rule "because
    /// the formatting scope does not name it" while the scope names it in another case — the false
    /// refusal FS-11 §2.7 (c)'s "names the function or the cause" exists to avoid, and the one
    /// spelling difference between a certified profile and a shim nobody would think to look for.
    /// A constructed profile is asked rather than <c>RecalcProfile.Published</c> so that the three
    /// spellings are exercised against a scope whose contents this test states — the published one
    /// is a measurement (RE-1185) and a function leaving it would silently retire this row.
    /// </summary>
    /// <param name="spelling">How the engine reported the function.</param>
    [Theory]
    [InlineData("weekday")]
    [InlineData("Weekday")]
    [InlineData("WEEKDAY")]
    public void A_certified_function_is_matched_whatever_the_engine_spells_it(string spelling) =>
        FormattingPreflightTests.CertifyingProfile("WEEKDAY")
            .FunctionsInScope(RecalcProfile.FormattingScope)
            .ShouldContain(spelling);

    /// <summary>A scope the document does not carry promises nothing, rather than throwing.</summary>
    [Fact]
    public void An_unpublished_scope_promises_nothing() =>
        RecalcProfile.Published.FunctionsInScope("no-such-scope").ShouldBeEmpty();

    /// <summary>
    /// FS-11 §4's superset rule, as the assertion CI makes: the YAML is the published promise, the
    /// engine may support more, and a published function the engine cannot evaluate is a promise
    /// the build cannot keep. It is exercised against a CONSTRUCTED pair of profiles as well as
    /// against the published one, because the published one is compared with a fake engine here —
    /// the real superset measurement needs the shim and is the native lane's
    /// <c>The_engine_registry_is_a_superset_of_the_published_formatting_scope</c>. The constructed
    /// pair is what proves the comparison can report a difference at all.
    /// </summary>
    [Fact]
    public void The_engine_must_be_a_superset_of_the_published_promise()
    {
        using var engine = new FakeRecalcEngine();

        RecalcProfile.Published
            .FunctionsMissingFrom(engine.SupportedFunctions(), RecalcProfile.FormattingScope)
            .ShouldBeEmpty(
                "FS-11 §4: SupportedFunctions() is the runtime source of truth and must be a "
                + "superset of spec/recalc-profile-v1.yaml.");

        RecalcProfile published = Parse(Populated("SUM", "WEEKDAY"));
        RecalcProfile narrower = Parse(Populated("SUM"));

        published.FunctionsMissingFrom(narrower, RecalcProfile.FormattingScope).ShouldBe(
            ["WEEKDAY"],
            "An engine that cannot evaluate a published function is what this comparison exists to "
            + "catch.");
        narrower.FunctionsMissingFrom(published, RecalcProfile.FormattingScope).ShouldBeEmpty(
            "The comparison is one-way: an engine supporting more than the promise is the expected "
            + "state and is not a finding.");
    }

    /// <summary>
    /// FS-11 §6's own fenced example, read out of the FS and parsed. The document is the oracle for
    /// the shape, so a §6 that grows a key moves this test rather than leaving the reader behind.
    /// </summary>
    [Fact]
    public void The_documents_own_example_parses()
    {
        var example = RecalcProfile.Parse(Fs11SupportedProfileExample(), RepoPaths.Fs11);

        example.Schema.ShouldBe(RecalcProfile.SchemaId);
        example.ClockBinding.ShouldBe(RecalcProfile.ReferenceDateClockBinding);
        example.FunctionsInScope(RecalcProfile.FormattingScope).ShouldBe(
            ["SUM", "WEEKDAY"],
            ignoreOrder: true);
        example.FunctionsInScope(RecalcProfile.StrictV1Scope).ShouldBe(["VLOOKUP"]);

        ProfileFunction weekday = example.Scopes[RecalcProfile.FormattingScope]
            .Single(function => function.Name == "WEEKDAY");
        weekday.ArgForms.ShouldBe(
            ["serial[], 1|2|3|11|12|13|14|15|16|17?"],
            "A quoted item carries its own commas; splitting inside the quotes would make one arg "
            + "form into two.");
        weekday.Notes.ShouldNotBeEmpty();

        ProfileFunction sum = example.Scopes[RecalcProfile.FormattingScope]
            .Single(function => function.Name == "SUM");
        sum.CertifiedBy.ShouldBe(
            "REC/format-eval-certify-math#row16",
            "A '#' with no space in front of it is part of the value, not a comment — which is how "
            + "FS-11 §6 writes a fixture row.");
        sum.ArgForms.ShouldBe(["array..."]);
        sum.Notes.ShouldBeEmpty();
    }

    /// <summary>
    /// The reader is a reader for §6's shape and refuses everything else loudly. A profile it could
    /// not hold would be a published promise nobody can check, and guessing at one is the silent
    /// approximation §6 rule 4 is written against.
    /// </summary>
    [Theory]
    [InlineData("engineName: formualizer", "not one of FS-11 §6's keys")]
    [InlineData("scopes:\n\tformatting: []", "tab")]
    [InlineData("engine: a\nengine: b", "stated twice")]
    [InlineData("structuralExclusions: [a, b", "opened and never closed")]
    [InlineData("structuralExclusions: a, b", "not a flow sequence")]
    [InlineData("scopes:", "opens a block with no keys in it")]
    [InlineData("scopes: [SUM]", "opens a block, so nothing follows the colon")]
    [InlineData("scopes:\n  formatting: [SUM]", "only the empty flow sequence")]
    [InlineData("profileVersion: \"1.0", "does not close it")]
    [InlineData("scopes:\n  formatting: []\nscopes:\n  strictV1: []", "'scopes' is stated twice")]
    [InlineData(
        "excludedByDesign:\n  volatile: [NOW]\nexcludedByDesign:\n  pivotCube: [CUBEVALUE]",
        "'excludedByDesign' is stated twice")]
    public void A_document_outside_section_6s_shape_is_refused(string fragment, string because)
    {
        InvalidOperationException refused = Should.Throw<InvalidOperationException>(
            () => RecalcProfile.Parse(fragment, "fragment.yaml"));

        refused.Message.ShouldContain(because);
    }

    /// <summary>
    /// A required key missing is refused by name, so the fix is the message rather than a hunt.
    /// </summary>
    [Theory]
    [InlineData("schema")]
    [InlineData("profileVersion")]
    [InlineData("engine")]
    [InlineData("engineVersion")]
    [InlineData("clockBinding")]
    [InlineData("structuralExclusions")]
    public void A_missing_key_is_refused_by_name(string key)
    {
        string document = string.Join(
            '\n',
            Populated("SUM").Split('\n').Where(line => !line.StartsWith(key, StringComparison.Ordinal)));

        Should.Throw<InvalidOperationException>(() => RecalcProfile.Parse(document, "fragment.yaml"))
            .Message.ShouldContain($"states no '{key}'");
    }

    /// <summary>
    /// FS-11 §6 rule 1: "a function enters a scope only with at least one certification fixture",
    /// and <c>certifiedBy</c> names the fixture row — "so a scope entry with no fixture is visible
    /// as a missing key rather than as an absent argument".
    /// </summary>
    [Fact]
    public void A_scope_entry_with_no_certification_fixture_is_refused()
    {
        string document = Populated("SUM").Replace(
            "      certifiedBy: REC/format-eval-certify-math#row3\n",
            string.Empty,
            StringComparison.Ordinal);

        Should.Throw<InvalidOperationException>(() => RecalcProfile.Parse(document, "fragment.yaml"))
            .Message.ShouldContain("states no 'certifiedBy'");
    }

    /// <summary>
    /// Two parses of the same bytes give the same document — FS-00 §3 R4, read at the one place
    /// where a dictionary's iteration order could otherwise leak into a refusal message.
    /// </summary>
    /// <summary>
    /// A form that is not in §6's notation stops the profile where it is read. Later it would be a
    /// function certified in no form or in any, and the rules that call it could not tell.
    /// </summary>
    [Theory]
    [InlineData("array..., number")]
    [InlineData("(range, any), number")]
    [InlineData("number,, number")]
    [InlineData("number|")]
    [InlineData("?")]
    public void A_form_outside_the_notation_is_refused_with_the_profile(string form)
    {
        string document = Populated("COUNTIF");
        document.ShouldContain("[\"any\"]");

        Record.Exception(() => Parse(document.Replace("[\"any\"]", "[\"" + form + "\"]", StringComparison.Ordinal)))
            .ShouldNotBeNull();
    }

    [Fact]
    public void Two_parses_of_the_committed_file_agree()
    {
        var first = RecalcProfile.Load();
        var second = RecalcProfile.Load();

        first.ShouldNotBeSameAs(second);
        first.Schema.ShouldBe(second.Schema);
        first.EngineVersion.ShouldBe(second.EngineVersion);
        first.StructuralExclusions.ShouldBe(second.StructuralExclusions);
        first.ExcludedByDesign["pivotCube"].ShouldBe(second.ExcludedByDesign["pivotCube"]);
        first.FunctionsInScope(RecalcProfile.FormattingScope)
            .ShouldBe(second.FunctionsInScope(RecalcProfile.FormattingScope), ignoreOrder: true);
    }

    private static RecalcProfile Parse(string document) => RecalcProfile.Parse(document, "fragment.yaml");

    /// <summary>A profile in §6's shape whose formatting scope carries <paramref name="functions"/>.</summary>
    private static string Populated(params string[] functions)
    {
        StringBuilder document = new StringBuilder()
            .Append("schema: ").Append(RecalcProfile.SchemaId).Append('\n')
            .Append("profileVersion: \"1.0\"\n")
            .Append("engine: formualizer\n")
            .Append("engineVersion: \"0.9.3\"\n")
            .Append("clockBinding: ").Append(RecalcProfile.ReferenceDateClockBinding).Append('\n')
            .Append("scopes:\n")
            .Append("  formatting:\n");

        foreach (string function in functions)
        {
            document
                .Append("    - name: ").Append(function).Append('\n')
                .Append("      argForms: [\"any\"]\n")
                .Append("      certifiedBy: REC/format-eval-certify-math#row3\n")
                .Append("      notes: \"\"\n");
        }

        return document
            .Append("  strict-v1: []\n")
            .Append("excludedByDesign:\n")
            .Append("  rng: [RAND]\n")
            .Append("structuralExclusions: [cse-arrays]\n")
            .ToString();
    }

    /// <summary>FS-11 §6's fenced YAML example, read out of the document.</summary>
    private static string Fs11SupportedProfileExample()
    {
        string fs11 = File.ReadAllText(RepoPaths.Fs11);

        int section = fs11.IndexOf("## 6. Supported Profile document", StringComparison.Ordinal);
        section.ShouldBeGreaterThanOrEqualTo(0, "FS-11 §6 is where the profile's shape is stated.");

        int open = fs11.IndexOf("```yaml", section, StringComparison.Ordinal);
        open.ShouldBeGreaterThanOrEqualTo(0, "FS-11 §6 no longer fences its example as yaml.");

        int start = fs11.IndexOf('\n', open) + 1;
        int close = fs11.IndexOf("```", start, StringComparison.Ordinal);
        close.ShouldBeGreaterThan(start, "FS-11 §6's example block is not closed.");

        return fs11[start..close];
    }
}
