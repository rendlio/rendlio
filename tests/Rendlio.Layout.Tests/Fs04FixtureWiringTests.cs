using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The wiring FS-00 §7 and §11 require of every fixture this child landed: a directory with its
/// input and its README, a registry entry that lists it, and a row in FS-04's own Fixtures table.
/// </summary>
/// <remarks>
/// <c>gen-features validate</c> already enforces most of this (REG003–REG006) and
/// <c>fixture-verdicts check</c> enforces the ledger, both through <c>dotnet test rendlio.sln</c>.
/// What neither can see is <em>which</em> entry claims a fixture, or whether FS-04's own table
/// mentions it at all — REG006 is satisfied by any entry, and the Fixtures table is not machine-read
/// anywhere. Those two are what this class adds.
/// </remarks>
public sealed class Fs04FixtureWiringTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";
    private const string Fs10 = "docs/FS/FS-10-cli.md";
    private const string IconsReadme = "spec/icons/README.md";
    private const string Registry = "spec/features.yaml";

    // Both fields below back the collision census in
    // The_percentile_rows_number_is_the_one_every_source_citing_it_prints, and are fields rather
    // than arguments written at the call site because CA1861 is on.

    // Where this assembly's sources live. Both directories are flat, so a top-level enumeration is
    // the whole of each — which is also what keeps `bin`/`obj` out of the census.
    private static readonly string[] LayoutSourceDirectories =
        ["src/Rendlio.Layout", "tests/Rendlio.Layout.Tests"];

    // The files allowed to print FS-04's percentile row's number while meaning another module's.
    // CfDomain cites FS-01's row of that number; the two ManualBreaks files cite FS-03's — the
    // `brk` with no `@id` (RE-616) — which landed on the same number by the same coincidence of
    // per-module numbering. Each names its module beside the citation, so a reader is not sent to
    // FS-04's table by either.
    private static readonly string[] CiteAnotherModulesRow =
    [
        "src/Rendlio.Layout/CfDomain.cs",
        "src/Rendlio.Layout/ManualBreaks.cs",
        "tests/Rendlio.Layout.Tests/ManualBreaksTests.cs",

        // The third module to land on this number, and the third coincidence of the same
        // kind: FS-10 has an OPEN row of that number too — "--active-sheet and --sheets are
        // two selections" (RE-1152) — which these three files cite where they implement,
        // document and perturb the refusal. Each names FS-10 beside the citation, so a reader
        // is not sent to FS-04's table by any of them.
        "src/Rendlio.Layout/LayoutEngine.cs",
        "src/Rendlio.Layout/RenderOptions.cs",
        "tests/Rendlio.Layout.Tests/LayoutSeamRecordTests.cs",

        // The fourth module, and the entrant this assertion was written to catch — caught, read
        // and admitted rather than absorbed. FS-19 gained an OPEN row of the same number at
        // RE-1239: `upArrow` is a member of ST_ShapeType and ECMA-376's own electronic attachment
        // states no definition for it, so nothing is invented for that preset. This file is the
        // one that carries the fact, and it names FS-19 beside the citation, so a reader is not
        // sent to FS-04's table by it either.
        "tests/Rendlio.Layout.Tests/Fs19Tier1.cs",
    ];

    [Theory]
    [InlineData(CfFixtureNames.PriorityStop)]
    [InlineData(CfFixtureNames.BlanksErrors)]
    [InlineData(CfFixtureNames.TextRules)]
    [InlineData(CfFixtureNames.DupUnique)]
    [InlineData(CfFixtureNames.ExpressionDetect)]
    [InlineData(CfFixtureNames.ExpressionRefused)]
    [InlineData(CfFixtureNames.ExpressionGantt)]
    [InlineData(CfFixtureNames.DefinedNameToday)]
    [InlineData(CfFixtureNames.PivotDetect)]
    [InlineData(CfFixtureNames.CellIsOperators)]
    [InlineData(CfFixtureNames.CellIsCellRef)]
    [InlineData(CfFixtureNames.CellIsMixedTypes)]
    [InlineData(CfFixtureNames.CellIsComputed)]
    [InlineData(CfFixtureNames.CfvoFormula)]
    [InlineData(CfFixtureNames.TimePeriod)]
    [InlineData(CfFixtureNames.Top10Variants)]
    [InlineData(CfFixtureNames.AboveAverage)]
    [InlineData(CfFixtureNames.DxfMerge)]
    [InlineData(CfFixtureNames.DataBarClassic)]
    [InlineData(CfFixtureNames.DataBarClassicDefaults)]
    [InlineData(CfFixtureNames.DataBarX14)]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent)]
    [InlineData(CfFixtureNames.ColorScale)]
    [InlineData(CfFixtureNames.IconSetsAll)]
    public void Each_fixture_is_a_directory_with_an_input_and_a_README(string fixture)
    {
        // FS-00 §11's layout. The README is where a fixture's intent and its Excel verdict are
        // declared, and `spec/fixtures/README.md` §4 makes the second of those a gate.
        File.Exists(LayoutRepoPaths.FixtureInput(fixture)).ShouldBeTrue(fixture);
        File.Exists(Path.Combine(LayoutRepoPaths.Fixture(fixture), "README.md")).ShouldBeTrue(fixture);
        new FileInfo(LayoutRepoPaths.FixtureInput(fixture)).Length.ShouldBeLessThan(200 * 1024, fixture);
    }

    [Fact]
    public void The_cell_reference_fixture_carries_its_second_workbook_and_says_why()
    {
        // FS-04 §5.1 states a wrap at both sheet bounds and FS-12 §5's used-range cap forbids one
        // sheet holding a cell at XFD *and* one at row 1 048 576 — 17 179 869 184 cells against a
        // 50 000 000 limit. So the row wrap is a second workbook, and the README has to explain
        // that rather than leave a reader wondering which file is the fixture.
        string second = LayoutRepoPaths.FixtureFile(CfFixtureNames.CellIsCellRef, CfFixtureNames.CellIsRowWrapFile);

        File.Exists(second).ShouldBeTrue(second);
        new FileInfo(second).Length.ShouldBeLessThan(200 * 1024);

        string readme = File.ReadAllText(
            Path.Combine(LayoutRepoPaths.Fixture(CfFixtureNames.CellIsCellRef), "README.md"));

        readme.ShouldContain(CfFixtureNames.CellIsRowWrapFile, Case.Sensitive);
        readme.ShouldContain("FS-12 §5", Case.Sensitive);
    }

    [Theory]
    [InlineData(Features.F_CF_Blanks, CfFixtureNames.BlanksErrors)]
    [InlineData(Features.F_CF_Errors, CfFixtureNames.BlanksErrors)]
    [InlineData(Features.F_CF_TextMatch, CfFixtureNames.TextRules)]
    [InlineData(Features.F_CF_DupUnique, CfFixtureNames.DupUnique)]
    [InlineData(Features.F_CF_Expression, CfFixtureNames.ExpressionDetect)]
    [InlineData(Features.F_CF_Expression, CfFixtureNames.ExpressionRefused)]
    [InlineData(Features.F_CF_Expression, CfExpressionBudgetFixture.Fixture)]
    [InlineData(Features.F_CF_Expression, CfFixtureNames.ExpressionGantt)]
    [InlineData(Features.F_CF_Expression, CfFixtureNames.DefinedNameToday)]
    [InlineData(Features.F_CF_CellisExpr, CfFixtureNames.DefinedNameToday)]
    [InlineData(Features.F_CF_Pivot, CfFixtureNames.PivotDetect)]
    [InlineData(Features.F_CF_Dxf, CfFixtureNames.PriorityStop)]
    [InlineData(Features.F_CF_Cellis, CfFixtureNames.CellIsOperators)]
    [InlineData(Features.F_CF_Cellis, CfFixtureNames.CellIsCellRef)]
    [InlineData(Features.F_CF_Cellis, CfFixtureNames.CellIsMixedTypes)]
    [InlineData(Features.F_CF_CellisExpr, CfFixtureNames.CellIsOperators)]
    [InlineData(Features.F_CF_CellisExpr, CfFixtureNames.CellIsComputed)]
    [InlineData(Features.F_CF_CfvoFormula, CfFixtureNames.CfvoFormula)]
    [InlineData(Features.F_CF_CfvoFormula, CfFixtureNames.X14CfvoTwin)]
    [InlineData(Features.F_CF_DataBar, CfFixtureNames.CfvoFormula)]
    [InlineData(Features.F_CF_TimePeriod, CfFixtureNames.TimePeriod)]
    [InlineData(Features.F_CF_Top10, CfFixtureNames.Top10Variants)]
    [InlineData(Features.F_CF_AboveAvg, CfFixtureNames.AboveAverage)]
    [InlineData(Features.F_CF_Dxf, CfFixtureNames.DxfMerge)]
    [InlineData(Features.F_CF_DataBar, CfFixtureNames.DataBarClassic)]
    [InlineData(Features.F_CF_DataBar, CfFixtureNames.DataBarClassicDefaults)]
    [InlineData(Features.F_CF_DataBar, CfFixtureNames.DataBarX14)]
    [InlineData(Features.F_CF_DataBar, CfFixtureNames.DataBarAutomaticAxis)]
    [InlineData(Features.F_CF_DataBar, CfFixtureNames.NegativeBorderColorAbsent)]
    [InlineData(Features.F_CF_ColorScale, CfFixtureNames.ColorScale)]
    [InlineData(Features.F_CF_IconSet, CfFixtureNames.IconSetsAll)]
    [InlineData(Features.F_CF_IconCustom, CfFixtureNames.IconSetsAll)]
    public void The_registry_entry_that_owns_a_fixture_lists_it(string featureId, string fixture)
    {
        // REG006 only asks that *some* entry list a fixture, so a fixture attached to the wrong
        // feature passes the tool and tells a reader the wrong thing. These pairs are the
        // mapping the FS-04 front intends: CF/priority-stop is §3's claiming ORDER and
        // CF/dxf-merge is §6's claimed VALUES, and both are F-CF-dxf's.
        string entry = LayoutRepoPaths.Doc(Registry).Split('\n')
            .SingleOrDefault(line => line.Contains("id: " + featureId + ",", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{Registry} has no entry for {featureId}.");

        entry.ShouldContain("fixtures: [", Case.Sensitive);
        entry.ShouldContain(fixture, Case.Sensitive);
    }

    [Theory]
    [InlineData(CfFixtureNames.PriorityStop)]
    [InlineData(CfFixtureNames.BlanksErrors)]
    [InlineData(CfFixtureNames.TextRules)]
    [InlineData(CfFixtureNames.DupUnique)]
    [InlineData(CfFixtureNames.ExpressionDetect)]
    [InlineData(CfFixtureNames.ExpressionGantt)]
    [InlineData(CfFixtureNames.DefinedNameToday)]
    [InlineData(CfFixtureNames.PivotDetect)]
    [InlineData(CfFixtureNames.CellIsOperators)]
    [InlineData(CfFixtureNames.CellIsCellRef)]
    [InlineData(CfFixtureNames.CellIsMixedTypes)]
    [InlineData(CfFixtureNames.CellIsComputed)]
    [InlineData(CfFixtureNames.CfvoFormula)]
    [InlineData(CfFixtureNames.TimePeriod)]
    [InlineData(CfFixtureNames.Top10Variants)]
    [InlineData(CfFixtureNames.AboveAverage)]
    [InlineData(CfFixtureNames.DxfMerge)]
    [InlineData(CfFixtureNames.DataBarClassic)]
    [InlineData(CfFixtureNames.DataBarClassicDefaults)]
    [InlineData(CfFixtureNames.DataBarX14)]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent)]
    [InlineData(CfFixtureNames.ColorScale)]
    [InlineData(CfFixtureNames.IconSetsAll)]

    [InlineData(CfFixtureNames.ExpressionRefused)]

    // FS-04 §8's three, which have no `input.xlsx` to check above and no ledger row below — a
    // generated fixture's `gen.json` is the fixture — but owe the table a row like every other.
    // `CF/expression-budget` is generated for the same reason and owes one too, though it breaches
    // no *published* cap and so is not one of `CfCapFixtures`'.
    [InlineData(CfCapFixtures.CapRules)]
    [InlineData(CfCapFixtures.CapStats)]
    [InlineData(CfCapFixtures.CapEvaluations)]
    [InlineData(CfExpressionBudgetFixture.Fixture)]
    public void FS_04s_own_Fixtures_table_names_each_one(string fixture)
    {
        // The FS is the requirement, and its Fixtures table is where a reader looks for what a
        // fixture is meant to exercise. Nothing machine-reads that table, so this is the only thing
        // that keeps it in step with the tree.
        string document = LayoutRepoPaths.Doc(Fs04);
        int start = document.IndexOf("\n## Fixtures", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "FS-04 has no Fixtures section.");

        int end = document.IndexOf("\n## ", start + 3, StringComparison.Ordinal);
        string section = end < 0 ? document[start..] : document[start..end];

        section.ShouldContain("| " + fixture + " |", Case.Sensitive);
    }

    [Fact]
    public void The_ledger_carries_a_row_for_every_one_of_them()
    {
        // `fixture-verdicts check` enforces this over the whole tree; naming the four here is what
        // makes a *removed* row read as this child's regression rather than as somebody else's.
        string ledger = LayoutRepoPaths.Doc("spec/excel-verdicts.json");

        foreach (string fixture in CfFixtureNames.All)
        {
            ledger.ShouldContain("spec/fixtures/" + fixture + "/input.xlsx", Case.Sensitive);
        }

        // The ledger is per *workbook*, not per fixture directory, so the second one needs its own
        // row — and `fixture-verdicts check` would say so (XLV030) rather than let it ship
        // unobserved.
        ledger.ShouldContain(
            "spec/fixtures/" + CfFixtureNames.CellIsCellRef + "/" + CfFixtureNames.CellIsRowWrapFile,
            Case.Sensitive);
    }

    [Fact]
    public void The_two_workbooks_Excel_refuses_declare_the_refusal_in_their_own_README()
    {
        // `spec/fixtures/README.md` §4 step 4: a refusal is only "by design" if a README says so,
        // and the probe driver can never promote one on its own. Both of these were measured —
        // the record is cited from each README — so the declaration is a reading of evidence
        // rather than a claim.
        foreach (string fixture in new[] { CfFixtureNames.PriorityStop, CfFixtureNames.BlanksErrors })
        {
            string readme = File.ReadAllText(Path.Combine(LayoutRepoPaths.Fixture(fixture), "README.md"));

            readme.ShouldContain("Excel verdict: refuses-by-design", Case.Sensitive);
            readme.ShouldContain("FS-04-cf-evaluation-fixture-load.md", Case.Sensitive);
        }

        File.Exists(Path.Combine(
                LayoutRepoPaths.Root,
                "docs", "internal", "oracle-probes", "FS-04-cf-evaluation-fixture-load.md"))
            .ShouldBeTrue();
    }

    [Fact]
    public void FS_04s_open_decision_16_records_the_unpaired_operator_and_operand_count()
    {
        // The row §5.1's arity gap earned. It is pinned for the reason Open 12's is: the
        // alternative to raising it was shipping an unmeasured answer silently, and a row that
        // quietly disappears would leave `CfCellIs.IsApplicable` refusing rules with nothing in the
        // FS saying why. `PARSE/cf-blocks-parse` is named because a live example of the shape is
        // what makes the row a defect rather than a hypothetical.
        string row = Array.Find(
                LayoutRepoPaths.Doc(Fs04).Split('\n'),
                static line => line.StartsWith("| 16 |", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("FS-04 has no open-decision row 16.");

        row.ShouldContain("@operator", Case.Sensitive);
        row.ShouldContain("PARSE/cf-blocks-parse", Case.Sensitive);
        row.ShouldContain("F-CF-cellis", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_24_records_the_percentile_domain_and_its_refusal()
    {
        // §4 states percentile(V, p) as an index into the sorted values and states no range for p,
        // which is a silence rather than a licence: outside 0–100 the index addresses no element.
        // The row is what keeps the refusal a documented fallback instead of an implementation
        // detail — without it the module would be quietly narrower than the section it implements.
        string row = OpenRow(24);

        row.ShouldContain("percentile", Case.Sensitive);
        row.ShouldContain("W2505", Case.Sensitive);
        row.ShouldContain("CfCfvoTests", Case.Sensitive);

        // The other half of the reading, which is what makes the refusal narrow: `percent` states
        // the same p and is resolved, because its expression indexes nothing.
        row.ShouldContain("`percent`", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_30_records_the_colour_scale_stop_count_and_its_refusal()
    {
        // §5.8 defines its thresholds for m = 2 or 3 and FS-01's reader deliberately hands it every
        // other count, so the refusal in CfColorScaleRamp.IsApplicable is a documented fallback only
        // while this row is here to document it. Without the row the module is quietly narrower than
        // the section it implements, and a reader meeting an `unsupported` colour scale has nothing
        // to look up.
        string row = OpenRow(30);

        row.ShouldContain("colorScale", Case.Sensitive);
        row.ShouldContain("F-CF-color-scale", Case.Sensitive);

        // No warning code, and the row has to say why rather than leave the silence to be noticed:
        // FS-04's table has none for the shape, which is Open 16's disposition on §5.1's arity.
        row.ShouldContain("Open 16", Case.Sensitive);

        // The implementation cites the row, so a renumber that missed one side is visible the way
        // the percentile row's is below.
        LayoutRepoPaths.Doc("src/Rendlio.Layout/CfColorScale.cs")
            .ShouldContain("OPEN-30", Case.Sensitive);
    }

    [Fact]
    public void The_percentile_rows_number_is_the_one_every_source_citing_it_prints()
    {
        // The row above has been renumbered four times, each time because two branches off one
        // base both picked "the next number" and git merged the two rows with no conflict. The
        // uniqueness census below catches the collision; this catches its aftermath, which is the
        // half a renumber misses — a citation left behind points a reader at somebody else's open
        // question while every other assertion in this class stays green. Not hypothetical: the
        // move onto row 17 carried the table, §4's prose and this class, and left all six source
        // citations reading 16, by then main's unpaired-arity row and a different subject entirely.
        // Both sides are read out of the documents, so a complete renumber passes and only a
        // half-finished one reddens.
        // The fourth move was the widest: one landing on the base branch took 17, 18, 19 and 20
        // at once, so this row went to 21 rather than to the next number after its own. The fifth
        // took 21 and 22 the same way and put it on 23.
        int inFs = CitedNumber(LayoutRepoPaths.Doc(Fs04), "is not applied — **Open ");

        CitedNumber(LayoutRepoPaths.Doc(Fs04), "(§4, Open ").ShouldBe(inFs);
        OpenRow(inFs).ShouldContain("percentile", Case.Sensitive);

        // A bare `OPEN-` census over these five is only safe because they cite FS-04's row and no
        // other module's. `Rendlio.Layout` also carries FS-03's OPEN-16 and OPEN-17 — the
        // half-stated paper measure and the out-of-set enumerated attribute — in its page-setup
        // files. Open-decision ids are numbered per FS module, so those must never move with this
        // row, and a sweep matching on the number alone rewrites another front's files.
        string[] sources =
        [
            "src/Rendlio.Layout/CfCfvo.cs",
            "src/Rendlio.Layout/CfStatistics.cs",
            "tests/Rendlio.Layout.Tests/CfCfvoRefusalTests.cs",
            "tests/Rendlio.Layout.Tests/CfCfvoTests.cs",
            "tests/Rendlio.Layout.Tests/CfStatisticsTests.cs",
        ];

        foreach (string source in sources)
        {
            int[] cited = [.. CitedNumbers(LayoutRepoPaths.Doc(source), "OPEN-")];

            cited.Length.ShouldBeGreaterThan(0, source);
            cited.ShouldAllBe(number => number == inFs, source);
        }

        // The list above is by file, which is only safe while no *other* file of this assembly
        // prints the same number. Since the move that put this row on its current one, exactly one
        // does: `CfDomain.cs` — this work item's own file — cites FS-01's open row of the same
        // number, the one settling which `row` element a cell belongs to. So the hazard the
        // paragraph above describes with FS-03's page-setup rows is now live, one assembly and one
        // number away, in a file this branch had just added and a sweeper would not have looked in.
        //
        // A subset rather than an exact set, deliberately: the collision is a coincidence of
        // numbering, so when this row next moves the set empties on its own and this assertion
        // goes quiet instead of reddening a correct renumber. What it does catch is the entrant —
        // a sixth FS-04 citation landing outside `sources`, or another module's citation drifting
        // onto this number — which is the case no other assertion in this class can see.
        //
        // No number is spelled out above, and this class's own file is left out of the census
        // below, for one reason: its prose cites example row numbers to explain the hazard, and a
        // census that counted those would read an illustration as a citation. The first version of
        // this assertion did exactly that and failed on its own comment.
        string[] alsoPrinting =
        [
            .. LayoutSourceDirectories
                .SelectMany(directory => Directory
                    .EnumerateFiles(
                        Path.Combine(LayoutRepoPaths.Root, directory.Replace('/', Path.DirectorySeparatorChar)),
                        "*.cs")
                    .Select(path => $"{directory}/{Path.GetFileName(path)}"))
                .Where(source => !sources.Contains(source, StringComparer.Ordinal))
                .Where(source => !source.EndsWith(
                    $"/{nameof(Fs04FixtureWiringTests)}.cs", StringComparison.Ordinal))
                .Where(source => LayoutRepoPaths.Doc(source).Contains($"OPEN-{inFs}", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        alsoPrinting.ShouldBeSubsetOf(CiteAnotherModulesRow);
    }

    [Fact]
    public void FS_04s_section_4_names_the_used_range_it_intersects_with()
    {
        // Two used ranges are in play — FS-01 §3's, computed from the sheet's actual cells, and
        // FS-03 §4.2's trimmed print range, whose clause (d) is a function of evaluated CF. §4
        // originally named neither, and the module cannot pick by inference: the second would make
        // a rule's statistics domain depend on the rule's own output.
        string section = Section("\n## 4. Range statistics", "\n## 5.");

        section.ShouldContain("FS-01 §3", Case.Sensitive);
        section.ShouldContain("used range computed from actual cells", Case.Sensitive);
        section.ShouldContain("FS-03 §4.2", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_12_records_the_case_folding_divergence()
    {
        // The row CfTextFold's measurement earned. Pinned because the alternative to raising it was
        // shipping a bespoke folding table silently, and a row that quietly disappears would leave
        // the code diverging from §5.1's wording with nothing saying so.
        string row = OpenRow(12);

        row.ShouldContain("CfTextFold", Case.Sensitive);
        foreach (string code in new[] { "U+212A", "U+212B", "U+1E9E", "U+03F4", "U+2126" })
        {
            row.ShouldContain(code, Case.Sensitive);
        }
    }

    [Fact]
    public void FS_04s_open_decision_13_records_the_unstated_rule_for_a_twins_cfvos()
    {
        // §1's twin-merge bullet states the override for the x14 attributes and for the ten members
        // with no classic source, and says nothing about the twin's two x14:cfvo children — while
        // §1's read list and §5.9 both name autoMin/autoMax. `CfTwinMerge.Override` implements the
        // documented fallback (the classic pair stands) and this row is what says so out loud; a
        // row that quietly disappeared would leave the merge silently answering an open question.
        OpenRow(13).ShouldContain("autoMin", Case.Sensitive);
        OpenRow(13).ShouldContain("x14:cfvo", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_31_records_the_end_5_9s_gradient_does_not_name()
    {
        // §5.9 puts the gradient's strip 0 "at the axis/leading end", and `automatic`'s
        // `barMax ≤ 0` arm has neither — no Line, and a bar that does not reach the leading edge.
        // `CfDataBar.Extent` implements the documented fallback and this row is what says so out
        // loud; without it the builder would be quietly answering an open question, and the reading
        // is byte-visible on any gradient bar over all-negative data.
        string row = OpenRow(31);

        row.ShouldContain("barMax ≤ 0", Case.Sensitive);
        row.ShouldContain("CfDataBar.Extent", Case.Sensitive);
        row.ShouldContain("CF/data-bar-x14", Case.Sensitive);

        // The half that keeps the golden fixture honest: the block for this arm is solid, so
        // nothing asserted against committed bytes rests on the unmeasured reading.
        row.ShouldContain("deliberately solid", Case.Sensitive);

        // And §5.9 itself has to point at it, or the row is a note in a table no implementer of that
        // section reads — the same pin row 28 carries, for the same reason.
        Section("\n### 5.9 dataBar", "\n### 5.10").ShouldContain("Open 31", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_14_records_what_the_unread_content_flag_cannot_carry()
    {
        // §1 routes "any other x14-only rule content" to W2507/W2501 and §2 recorded the fact as
        // one boolean, which could not separate §5.10's custom icons (approximated, still
        // rendered) from §4's formula cfvo (unsupported, not applied). The routing shipped keys on
        // the matched classic rule instead, and W2501's operand-shaped template takes a fixed
        // subject — both inferences, so both are written down here rather than left in a code
        // comment.
        string row = OpenRow(14);

        row.ShouldContain("CarriesUnreadContent", Case.Sensitive);
        row.ShouldContain("W2507", Case.Sensitive);
        row.ShouldContain("W2501", Case.Sensitive);

        // The carrier half landed with the parse front, and the row has to say so or it reads as a
        // request for something the tree already has. What it must NOT say is that the row is
        // closed: `CfTwinMerge` still routes on the classic rule's type and still passes
        // `UnreadContentSubject`, so the two inferences above are live and this file's other
        // assertions about them are the ones that would go quiet.
        row.ShouldContain("CfUnreadX14Content", Case.Sensitive);
        row.ShouldContain("RE-1177", Case.Sensitive);
        CfTwinMerge.UnreadContentSubject.ShouldBe("x14:cfRule content");
    }

    [Fact]
    public void FS_04s_open_decision_15_records_that_5_10s_artwork_is_the_assets_own()
    {
        // §5.10 makes `spec/icons/cf-icons.json` normative for geometry and states no shape for any
        // of its ids and no colour anywhere, so the committed glyphs are original artwork read off
        // each id's name rather than a reading of anything Excel draws. That gap is the row's whole
        // subject: without it the asset would be tacitly claiming a fidelity nothing has measured,
        // which is the "never guess Excel behaviour" rule in its quietest form.
        OpenRow(15).ShouldContain("spec/icons/cf-icons.json", Case.Sensitive);
        OpenRow(15).ShouldContain("clean room", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_21_records_what_5_7_states_no_rule_for()
    {
        // §5.7's table is keyed on a `d` and on a `@timePeriod`, and three shapes reach the matcher
        // with neither of those: FS-01 §4.4's InvalidDate, its two dates the Gregorian calendar does
        // not have, and a rule stating no window. CfTimePeriod implements the documented fallback —
        // no match — and this row is what says so out loud rather than leaving the matcher quietly
        // answering an open question.
        string row = OpenRow(21);

        row.ShouldContain("CfTimePeriod", Case.Sensitive);
        row.ShouldContain("InvalidDate", Case.Sensitive);
        foreach (string shape in new[] { "(a)", "(b)", "(c)" })
        {
            row.ShouldContain(shape, Case.Sensitive);
        }
    }

    [Fact]
    public void The_number_5_7s_own_row_takes_is_the_one_every_document_citing_it_prints()
    {
        // The row above pins what §5.7 leaves unstated; this one pins the number it is filed under.
        // It was written as 15 and became 16 at the rebase, because `main` landed §5.10's row
        // against the same base and git merges two "next number" rows with no conflict at all. A
        // renumber then has to reach every document that cites it, and one site was in fact left
        // behind — caught only because it happened to sit inside a test method's *name*, which no
        // prose-citation pattern matches. The citations of row 22 are held from both sides by
        // `The_two_run_date_channels…`; these six were held by nothing, so a stale `OPEN 15` in the
        // matcher would send a reader to §5.10's artwork question with the whole suite still green.
        // The number is read out of the row rather than written here, so a finished renumber passes
        // and only a half-finished one reddens; the counts are pinned because dropping one stale
        // site out of four is the shape this failed in, and that leaves the other three green.
        //
        // The documents below are a censused list, not a walk of the tree: they are every file in
        // the repository citing this row at the time of writing, less FS-04 itself and the
        // per-round records under `docs/internal/`, which are deliberately left in the numbering
        // each round ran under. A new document citing the row therefore has to be added here, and
        // that is the list's one weakness — the general form of it, across every FS module, is
        // filed off RE-630 rather than solved here.
        int inFs = OpenRowNumberNaming("CfTimePeriod");

        foreach ((string document, int citations) in new[]
        {
            ("src/Rendlio.Layout/CfTimePeriod.cs", 4),
            ("tests/Rendlio.Layout.Tests/CfTimePeriodTests.cs", 5),
            ("tests/Rendlio.Layout.Tests/TimePeriodFixtureTests.cs", 1),
            ("tests/Rendlio.Ooxml.Tests/CfFixtures.cs", 1),
            ("spec/fixtures/CF/time-period/README.md", 3),
            ("spec/excel-verdicts.json", 1),
            ("docs/internal/oracle-probes/FS-04-cf-evaluation-fixture-load.md", 2),
        })
        {
            // `CfFixtures.cs` also cites Open 9, which is a different row and stays its own number,
            // so this counts the row's own citations rather than requiring every one to be it.
            RowNumbersCited(LayoutRepoPaths.Doc(document)).Count(number => number == inFs)
                .ShouldBe(citations, $"{document} cites §5.7's open row {citations}×");
        }
    }

    [Fact]
    public void The_glyph_rows_number_is_the_one_every_document_citing_it_prints()
    {
        // That row has been renumbered twice already, both times because two branches off one base
        // each picked "the next number" and git merged both rows with no conflict — after which the
        // pins above began reading the other branch's question. The row above catches the collision;
        // this one catches its aftermath, which is the half a renumber misses: §5.10's prose and
        // `spec/icons/README.md` cite the number twice over, and a citation left behind points a
        // reader at somebody else's open question while every other assertion here stays green.
        // Both sides are read out of the documents, so the next renumber passes and only a
        // half-finished one reddens.
        int inFs = CitedNumber(LayoutRepoPaths.Doc(Fs04), "the oracle rig is **Open ");
        int[] inReadme = [.. CitedNumbers(LayoutRepoPaths.Doc(IconsReadme), "OPEN-")];

        inReadme.Length.ShouldBe(2, $"{IconsReadme} cites the row twice — its provenance and its palette");
        inReadme.ShouldAllBe(number => number == inFs);
        OpenRow(inFs).ShouldContain("spec/icons/cf-icons.json", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_22_records_the_conflict_5_7s_precedence_is_in()
    {
        // §5.7's precedence is implemented verbatim and disagrees with FS-03 §11.2 about what
        // `--deterministic` does to a stated reference date, while FS-10 §7.1 folds two of its three
        // branches into one value before the engine is called. FS-00 governs a cross-module conflict
        // and says to file it; this row is the filing, and it is what keeps `CfReferenceDate` from
        // being read as a module that simply overlooked `RenderOptions`.
        string row = OpenRow(22);

        row.ShouldContain("RenderOptions", Case.Sensitive);
        row.ShouldContain("FS-03 §11.2", Case.Sensitive);
        row.ShouldContain("FS-10 §7.1", Case.Sensitive);
    }

    [Fact]
    public void The_FS_10_sections_open_decision_22_cites_are_the_ones_that_carry_its_rules()
    {
        // A section number is worth only the heading it lands on. This row first cited `FS-10 §5`
        // for the host-resolves-the-default rule, which says nothing about dates — the rule is in
        // §7.1's canonical-options table, which nests under §7 "Environment variables" and is easy
        // to mis-number from memory. Both of Open 22's FS-10 citations are therefore held against
        // FS-10's own text.
        string row = OpenRow(22);

        // §2's flags table: the option's default, and this feature named as its consumer.
        string flagsTable = Fs10Section("## 2. ");
        row.ShouldContain("FS-10 §2", Case.Sensitive);
        flagsTable.ShouldContain("default = today UTC", Case.Sensitive);
        flagsTable.ShouldContain("Anchors timePeriod CF (FS-04)", Case.Sensitive);

        // §7.1: the sentence divergence (b) rests on — one value reaches the engine, so it cannot
        // tell §5.7's first branch from its third.
        string canonicalForm = Fs10Section("### 7.1 ");
        row.ShouldContain("FS-10 §7.1", Case.Sensitive);
        canonicalForm.ShouldContain("before the form is built", Case.Sensitive);
    }

    [Fact]
    public void The_two_run_date_channels_name_each_other_and_FS_04s_open_row()
    {
        // The finding this pins is that `Rendlio.Layout` now holds two injected run-date channels —
        // `RenderOptions.ReferenceDateTime` and `CfEvaluationContext.ReferenceDate` — and that the
        // second was added without the first being mentioned anywhere. A reader arriving at either
        // one must meet the other, so the cross-reference is asserted from both sides rather than
        // left as prose that can rot: delete either mention and this fails.
        foreach (string source in new[] { "CfReferenceDate.cs", "RenderOptions.cs" })
        {
            string text = File.ReadAllText(
                Path.Combine(LayoutRepoPaths.Root, "src", "Rendlio.Layout", source));

            text.ShouldContain("Open 22", Case.Sensitive, source);
        }

        LayoutRepoPaths.Doc("src/Rendlio.Layout/CfReferenceDate.cs")
            .ShouldContain("RenderOptions.ReferenceDateTime", Case.Sensitive);
        LayoutRepoPaths.Doc("src/Rendlio.Layout/RenderOptions.cs")
            .ShouldContain("CfReferenceDate.Resolve", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_28_records_the_unstated_gradient_rounding()
    {
        // §5.9 gives two per-channel expressions and no rounding for either, while an IR colour is
        // 8-bit — so a mode had to be chosen, and a chosen mode with no row is an inference nobody
        // can find. The row names the reachable tie case and the primitive the fallback goes
        // through; a row that quietly disappeared would leave `CfDataBar.GradientTip` answering an
        // open question in silence.
        string row = OpenRow(28);

        row.ShouldContain("0.85", Case.Sensitive);
        row.ShouldContain("half away from zero", Case.Sensitive);
        row.ShouldContain("GradientFills.Interpolate", Case.Sensitive);
        row.ShouldContain("CfDataBar", Case.Sensitive);

        // And §5.9 itself has to point at it, or the row is a note in a table no implementer of that
        // section reads.
        Section("\n### 5.9 dataBar", "\n### 5.10").ShouldContain("Open 28", Case.Sensitive);
    }

    [Fact]
    public void Every_open_decision_row_of_FS_04_carries_a_number_no_other_row_carries()
    {
        // Two branches off one base both pick "the next number" and git merges both rows with no
        // conflict, after which two questions share an id and one of the pins above starts reading
        // the other's row. Cheap to assert, and it fails at the rebase rather than in review.
        string[] ids =
        [
            .. LayoutRepoPaths.Doc(Fs04).Split('\n')
                .Where(static line => line.StartsWith("| ", StringComparison.Ordinal))
                .Select(static line => line.Split('|')[1].Trim().Trim('~'))
                .Where(static cell => cell.Length > 0 && cell.All(char.IsAsciiDigit)),
        ];

        ids.ShouldBeUnique();

        // The same shape every replay: two fronts append "the next number" to the table, both
        // raise this count to it, and git merges the two edits with no conflict at all — leaving
        // the merged table one row longer than the count asserts. That is the failure this
        // assertion exists for, caught at the replay rather than in review, and it is why the
        // count is stated here while the rows themselves are found by their own text everywhere
        // else in this class. Re-measure the count off the table when a replay moves it —
        // incrementing it is the mistake it catches.
        //
        // Which fronts collided, and at which number, is deliberately not written down. This
        // front's row has taken a new id at nearly every base it has been replayed onto, so a
        // comment naming one episode sends the next reader to a collision that is no longer the
        // current one — and being prose, it would go stale with the whole suite still green.
        ids.Length.ShouldBe(45);
    }

    [Fact]
    public void FS_04s_open_decision_for_an_absent_rank_records_it()
    {
        // §5.5 defines k as @rank and says only what a STATED zero does — Open 5 measured that and
        // says outright that the attribute carries no default. So an absent one is a silence, and
        // the two readings a reader could fill it with differ on nearly every cell of the range.
        // The code refuses such a rule (CfTop10.RankOf) and reports it unsupported, which is a
        // documented fallback only while this row is here to document it. Found by the marker its
        // own text carries rather than by its number, for the reason §5.2's row gives.
        int number = OpenRowNumberNaming("CfTop10.RankOf");
        string row = OpenRow(number);

        row.ShouldContain("not applied", Case.Sensitive);
        row.ShouldContain("F-CF-top10", Case.Sensitive);
        row.ShouldContain(CfFixtureNames.Top10Variants, Case.Sensitive);

        // One row, not two — two branches off one base both choose the same id and git merges the
        // pair with no conflict.
        LayoutRepoPaths.Doc(Fs04).Split('\n')
            .Count(line => line.StartsWith($"| {number} |", StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_absent_rank_rows_number_is_the_one_every_document_citing_it_prints()
    {
        // The row above pins the row; this pins its aftermath. Open-decision ids are picked by
        // appending "the next number", so a sibling reaching `main` first renumbers this one and
        // every citation left behind then points a reader at somebody else's question. Each number
        // below is read out of the thing that prints it, so a complete renumber passes and a
        // half-finished one reddens.
        int inSection = CitedNumber(LayoutRepoPaths.Doc(Fs04), "no clause above reaches it (Open ");
        int inFixtureTable = CitedNumber(LayoutRepoPaths.Doc(Fs04), "the rank-less rule of Open ");
        int inReadme = CitedNumber(
            File.ReadAllText(Path.Combine(LayoutRepoPaths.Fixture(CfFixtureNames.Top10Variants), "README.md")),
            "— FS-04 **OPEN-");
        int inReport = CitedNumber(CfRuleCollection.RankAbsentDetail, "(OPEN-");

        inFixtureTable.ShouldBe(inSection, "FS-04's Fixtures table cites the row §5.5 raises");
        inReadme.ShouldBe(inSection, "the fixture README cites the row its eleventh rule carries");
        inReport.ShouldBe(inSection, "the report detail is where a reader meets the row at runtime");
        OpenRow(inSection).ShouldContain("CfTop10.RankOf", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_for_a_stdDev_outside_one_to_three_records_it()
    {
        // §5.6's branch condition is written "if @stdDev s present (1–3)", and whether the
        // parenthetical guards the branch or describes the attribute is not stated. The module
        // applies the section's arithmetic at whatever s the file carries, which is a documented
        // fallback only while this row is here to say the other reading was seen and declined.
        int number = OpenRowNumberNaming("CfAboveAverage.Matches");
        string row = OpenRow(number);

        row.ShouldContain("@stdDev", Case.Sensitive);
        row.ShouldContain("total in `s`", Case.Sensitive);

        LayoutRepoPaths.Doc(Fs04).Split('\n')
            .Count(line => line.StartsWith($"| {number} |", StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_stdDev_range_rows_number_is_the_one_every_document_citing_it_prints()
    {
        // Its aftermath, for the reason the row above this one gives. Three citations: the section
        // that raises it, the source file that implements the fallback, and the README of the
        // fixture that deliberately does NOT carry the shape — which is worth citing precisely
        // because a reader looking for it there has to be told why it is absent.
        int inSection = CitedNumber(LayoutRepoPaths.Doc(Fs04), "guard on the branch (**Open ");
        int inSource = CitedNumber(
            LayoutRepoPaths.Doc("src/Rendlio.Layout/CfAboveAverage.cs"),
            "FS-04 OPEN-");
        int inReadme = CitedNumber(
            File.ReadAllText(Path.Combine(LayoutRepoPaths.Fixture(CfFixtureNames.AboveAverage), "README.md")),
            "OPEN-");

        inSource.ShouldBe(inSection, "the matcher's remark cites the row its branch condition is in");
        inReadme.ShouldBe(inSection, "the fixture README says which row it declines to exercise");
        OpenRow(inSection).ShouldContain("CfAboveAverage.Matches", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_for_section_8s_cadences_and_the_FS_09_conflict_records_them()
    {
        // §8 states one sentence of consequence and leaves two cadences and one cross-module
        // conflict inside it. The cadences are documented fallbacks, which is what this row makes
        // them rather than implementation details; the conflict is FS-00's "file it" case, because
        // §8's "exit code ≥ 2" and FS-09 §4's ladder cannot both be honoured — §4's second
        // disjunct stops at `warnings` / 1 for a `warn` or `error` warning, and it is normative
        // that no module exempts its own code, so a W2512 at `error` beside `skipped` occurrences
        // reaches exit 1. A row that quietly disappeared would leave
        // CfCaps answering an open question in silence and the two documents drifting apart.
        //
        // Found by the marker its own text carries rather than by its number, for the reason
        // §5.2's and §5.5's rows give — and this row has the scar already: a sibling reaching `main`
        // first renumbered it 26 → 28 mid-branch, and an assertion addressing a row BY id reads
        // whichever question took the old number.
        int number = OpenRowNumberNaming("CfCaps.Trip");
        string row = OpenRow(number);

        row.ShouldContain("FS-09 §4", Case.Sensitive);
        row.ShouldContain("CfCaps", Case.Sensitive);
        row.ShouldContain("skipped", Case.Sensitive);
        foreach (string fixture in CfCapFixtures.All)
        {
            row.ShouldContain(fixture, Case.Sensitive);
        }

        // One row, not two — two branches off one base both choose the same id and git merges the
        // pair with no conflict.
        LayoutRepoPaths.Doc(Fs04).Split('\n')
            .Count(line => line.StartsWith($"| {number} |", StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_cap_rows_number_is_the_one_every_document_citing_it_prints()
    {
        // The row above pins the row; this pins its aftermath, which is the half a renumber
        // misses. §8's bullet cites the row twice — once in its heading, and once in the sentence
        // that tells a reader where §8's two unstated cadences and its conflict with FS-09 §4 are
        // recorded. The replay that moved this row 26 → 28 renumbered the heading and left the
        // body naming §5.5's rank-less-`top10` question instead, which is a normative
        // cross-reference pointing a reader at somebody else's row. Nothing read that sentence, so
        // the whole suite stayed green with it in. Each number below is read out of the thing that
        // prints it, so a complete renumber passes and a half-finished one reddens.
        int inFs = OpenRowNumberNaming("CfCaps.Trip");
        string readme = File.ReadAllText(
            Path.Combine(LayoutRepoPaths.Fixture(CfCapFixtures.CapRules), "README.md"));

        CitedNumber(LayoutRepoPaths.Doc(Fs04), "**Cadence of the report — Open ")
            .ShouldBe(inFs, "§8's bullet heads the cadence it states nowhere else with the row recording it");
        CitedNumber(LayoutRepoPaths.Doc(Fs04), "§8 states neither cadence, and Open ")
            .ShouldBe(inFs, "§8's bullet sends a reader to the row that records both cadences");
        CitedNumber(readme, "## Exit code — FS-04 Open ")
            .ShouldBe(inFs, "the fixture README heads its exit-code section with the row");
        CitedNumber(readme, "**Open ")
            .ShouldBe(inFs, "the fixture README names the row this run's exit code waits on");
    }

    [Fact]
    public void FS_04s_open_decision_for_a_cfvo_count_its_set_does_not_take_records_it()
    {
        // §5.10 requires n cfvos for n icons and says nothing about a rule stating a different
        // number, which leaves its `idx` walk with an index it can neither bound nor dereference.
        // CfIconSelection.Refusal implements the documented fallback — the rule is not applied — and
        // this row is what says so out loud; a row that quietly disappeared would leave the module
        // declining a rule with no question attached to it. The absence of a warning code is pinned
        // as hard as the refusal, because inventing a W25xx is the thing the fallback is avoiding.
        //
        // Found by a marker its own text carries rather than by its number, for the reason §5.2's
        // row gives: ids are picked by appending "the next number", so a sibling reaching `main`
        // first renumbers this one and every assertion addressing it by id would then read whichever
        // row took the old id.
        string row = OpenRow(OpenRowNumberNaming(nameof(CfIconSelectionTests)));

        row.ShouldContain("not applied", Case.Sensitive);
        row.ShouldContain("No warning code", Case.Sensitive);
        row.ShouldContain("F-CF-icon-set", Case.Sensitive);
        row.ShouldContain(CfFixtureNames.IconSetsAll, Case.Sensitive);
    }

    [Fact]
    public void The_cfvo_count_rows_number_is_the_one_every_document_citing_it_prints()
    {
        // The row above pins the row; this pins its aftermath, which is the half a renumber misses.
        // Four documents carry the number and one of them is a string an operator reads at runtime,
        // so a citation left behind sends them to somebody else's open question with the whole suite
        // green. Every number is read out of the thing that prints it, so a renumber that moves all
        // four passes and a half-finished one reddens.
        int inSection = CitedNumber(LayoutRepoPaths.Doc(Fs04), "That is **Open ");
        int inFixtureTable = CitedNumber(LayoutRepoPaths.Doc(Fs04), "the count mismatch of Open ");
        int inReadme = CitedNumber(
            File.ReadAllText(Path.Combine(LayoutRepoPaths.Fixture(CfFixtureNames.IconSetsAll), "README.md")),
            "**FS-04 Open ");

        // The report detail, built rather than transcribed: this is the sentence an operator meets
        // when a workbook carries the shape, and it is the one citation no document census reaches.
        int inReport = CitedNumber(CountMismatchDetail(), "(FS-04 §5.10, OPEN-");

        inFixtureTable.ShouldBe(inSection, "FS-04's Fixtures table cites the row §5.10 raises");
        inReadme.ShouldBe(inSection, "the fixture README's row 28 cites the row its rule carries");
        inReport.ShouldBe(inSection, "the report detail is where a reader meets the row at runtime");
        OpenRow(inSection).ShouldContain(nameof(CfIconSelectionTests), Case.Sensitive);
    }

    /// <summary>The FS-09 §3 detail §5.10's count mismatch reports, as the engine builds it.</summary>
    private static string CountMismatchDetail()
    {
        Cfvo cfvo = new(CfvoType.Percent, 0, Gte: true, Formula: null);
        IconSetSpec threeAgainstFour = new("4Rating", [cfvo, cfvo, cfvo], ShowValue: true, Reverse: false);

        return CfIconSelection.Refusal(threeAgainstFour).ShouldNotBeNull().Detail;
    }

    [Fact]
    public void FS_04s_open_decision_for_an_absent_text_attribute_records_it()
    {
        // §5.2 says T = @text and what an EMPTY T does, and says nothing about an absent one. The
        // code refuses such a rule outright (CfMatcher.MatchesText) and reports it unsupported,
        // which is a documented fallback only while this row is here to document it — a row that
        // quietly disappeared would leave a refusal with no question attached to it. The row also
        // names the fixture that carries the shape, which is what makes it answerable by opening a
        // committed workbook rather than by authoring one.
        //
        // Found by the marker its own text carries rather than by its number, using the helper
        // §5.7 landed for the same job. Open-decision ids are picked by appending "the next
        // number", so this row has been renumbered six times by siblings reaching `main` first —
        // 13, 15, 16, 17, 21, and now 23 — and every one of those was a chance to leave an
        // assertion addressing whichever row took the old id. OpenRowNumberNaming carries the
        // duplicate guard too: it requires exactly one row to name the marker.
        int number = OpenRowNumberNaming("MatchesText");
        string row = Array.Find(
                LayoutRepoPaths.Doc(Fs04).Split('\n'),
                line => line.StartsWith($"| {number} |", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"FS-04 has no open-decision row {number}.");

        row.ShouldContain("not applied", Case.Sensitive);
        row.ShouldContain(CfFixtureNames.TextRules, Case.Sensitive);

        // One row, not two. Two branches off one base both choose the same id and git merges both
        // rows with no conflict — and an assertion addressing a row BY id would then read whichever
        // copy came first.
        LayoutRepoPaths.Doc(Fs04).Split('\n')
            .Count(line => line.StartsWith($"| {number} |", StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_absent_needle_rows_number_is_the_one_every_document_citing_it_prints()
    {
        // The row above pins the row; this pins its aftermath, which is the half a renumber misses.
        // This row has been renumbered twice — authored 13, moved to 15, then to 16 — each time
        // because another FS-04 front appended "the next number" to the same base and reached `main`
        // first. Each time a citation was left behind, because a marker conflict only covers the
        // commit that raises it and the rest replay clean; the second time one survived to HEAD,
        // where §7's Fixtures table still read `(Open 15)` — by then §5.10's glyph question, so the
        // sentence sent a reader to a row about artwork. Every number below is read out of the thing
        // that prints it, so a renumber that moves all four passes and a half-finished one reddens.
        int inSection = CitedNumber(LayoutRepoPaths.Doc(Fs04), "this section states no rule for it (Open ");
        int inFixtureTable = CitedNumber(LayoutRepoPaths.Doc(Fs04), "counted `unsupported` (Open ");
        int inReadme = CitedNumber(
            File.ReadAllText(Path.Combine(LayoutRepoPaths.Fixture(CfFixtureNames.TextRules), "README.md")),
            "the absent needle — FS-04 Open ");
        int inReport = CitedNumber(CfRuleCollection.NeedleAbsentDetail, "(OPEN-");

        inFixtureTable.ShouldBe(inSection, "FS-04 §7's Fixtures table cites the row §5.2 raises");
        inReadme.ShouldBe(inSection, "the fixture README's column D cites the row its rules carry");
        inReport.ShouldBe(inSection, "the report detail is where a reader meets the row at runtime");
        OpenRow(inSection).ShouldContain("MatchesText", Case.Sensitive);
    }

    /// <summary>The number of the open-decisions row whose text names a marker.</summary>
    /// <param name="marker">Text carried by exactly one row.</param>
    /// <returns>That row's number.</returns>
    private static int OpenRowNumberNaming(string marker)
    {
        int[] numbers =
        [
            .. LayoutRepoPaths.Doc(Fs04).Split('\n')
                .Where(line => line.StartsWith("| ", StringComparison.Ordinal)
                    && line.Contains(marker, StringComparison.Ordinal))
                .Select(static line => line.Split('|')[1].Trim().Trim('~'))
                .Where(static cell => cell.Length > 0 && cell.All(char.IsAsciiDigit))
                .Select(static cell => int.Parse(cell, CultureInfo.InvariantCulture)),
        ];

        numbers.Length.ShouldBe(1, $"exactly one open-decision row should name '{marker}'");
        return numbers[0];
    }

    /// <summary>Every open-decision row number a text cites, in either spelling.</summary>
    /// <param name="text">The text to read.</param>
    /// <returns>
    /// The numbers cited. Only the form these documents use for a citation — <c>Open</c> or
    /// <c>OPEN</c>, a space, digits — counts, so prose about opening a workbook is not one.
    /// </returns>
    private static IEnumerable<int> RowNumbersCited(string text)
    {
        foreach (string spelling in new[] { "Open ", "OPEN " })
        {
            for (int at = text.IndexOf(spelling, StringComparison.Ordinal);
                at >= 0;
                at = text.IndexOf(spelling, at + spelling.Length, StringComparison.Ordinal))
            {
                int start = at + spelling.Length;
                int end = start;
                while (end < text.Length && char.IsAsciiDigit(text[end]))
                {
                    end++;
                }

                if (end > start)
                {
                    yield return int.Parse(text[start..end], CultureInfo.InvariantCulture);
                }
            }
        }
    }

    [Fact]
    public void FS_04s_open_decision_25_records_the_two_facet_values_section_6_does_not_state()
    {
        // §6 names the numFmt facet and never says what a dxf's `numFmt` claims when it writes no
        // @formatCode, and its "first gradient stop" does not say first by what. Both readings ship
        // implemented rather than refused, so this row is what says so out loud — a row that
        // quietly disappeared would leave CfComposition answering two open questions in silence.
        //
        // Numbered 25, and not any of 15…24, because every one of those was taken while this front
        // was being written: §5.10's icon-set clean-room row landed on main as 15, §5.1's unpaired
        // operator/operand row as 16, §5.4's, §5.10's and §5.7's six rows as 17–22, §5.2's
        // absent-@text row as 23 and §4's percentile-domain row as 24, across the replays that
        // moved this branch onto them. Two branches both picking "the next number" is a merge git
        // resolves with NO conflict, so the row above is what catches it — and taking the next
        // free number against the observed main is what keeps this branch from needing it to.
        OpenRow(25).ShouldContain("@formatCode", Case.Sensitive);
        OpenRow(25).ShouldContain("CfComposition", Case.Sensitive);
        OpenRow(25).ShouldContain("gradient stop", Case.Sensitive);
        OpenRow(25).ShouldContain("document order", Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_25_says_where_the_ladders_substituted_codes_are_reported()
    {
        // The half of the row that is not a reading but a reporting decision, and the one a reader
        // cannot infer: the id-only arm resolves through a ladder whose own contract is "the caller
        // emits", so two of its four outcomes hand the cell a code the file did not write. §6 has
        // no code for that and FS-02 §5's carrier row books the nearest one somewhere else, at
        // another cadence — both divergences are the row's to state, because a sentence about the
        // custom-over-built-in collision (which §6.3 really does make warning-free) does not cover
        // them and an implementation left to be inferred from it would be reporting by accident.
        OpenRow(25).ShouldContain("W2001", Case.Sensitive);
        OpenRow(25).ShouldContain("W2103", Case.Sensitive);
        OpenRow(25).ShouldContain("CfDxfReport", Case.Sensitive);
        OpenRow(25).ShouldContain("once per **rule**", Case.Sensitive);

        // And the arm that stays unreported, so "not reported" cannot quietly widen back over the
        // other three: a numFmt stating neither attribute substituted nothing.
        OpenRow(25).ShouldContain("That arm alone is unreported", Case.Sensitive);
    }

    /// <summary>The single open-decision number a document cites after a marker.</summary>
    /// <param name="document">The document's text.</param>
    /// <param name="marker">The words the number follows.</param>
    /// <returns>The number cited.</returns>
    private static int CitedNumber(string document, string marker)
    {
        int[] numbers = [.. CitedNumbers(document, marker)];

        numbers.Length.ShouldBe(1, $"'{marker}' should be written exactly once, and carry the row's number");
        return numbers[0];
    }

    /// <summary>Every open-decision number a document cites after a marker, in reading order.</summary>
    /// <param name="document">The document's text.</param>
    /// <param name="marker">The words each number follows.</param>
    /// <returns>The numbers cited.</returns>
    private static IEnumerable<int> CitedNumbers(string document, string marker)
    {
        for (int at = document.IndexOf(marker, StringComparison.Ordinal);
            at >= 0;
            at = document.IndexOf(marker, at + marker.Length, StringComparison.Ordinal))
        {
            int start = at + marker.Length;
            int end = start;
            while (end < document.Length && char.IsAsciiDigit(document[end]))
            {
                end++;
            }

            end.ShouldBeGreaterThan(start, $"'{marker}' is written without a row number after it");
            yield return int.Parse(document[start..end], CultureInfo.InvariantCulture);
        }
    }

    /// <summary>An FS-10 section, from its heading to the next <c>##</c> one.</summary>
    /// <param name="heading">The start of the heading line, e.g. <c>"### 7.1 "</c>.</param>
    /// <returns>The section text, heading included.</returns>
    private static string Fs10Section(string heading)
    {
        string[] lines = LayoutRepoPaths.Doc(Fs10).Split('\n');
        int start = Array.FindIndex(lines, line => line.StartsWith(heading, StringComparison.Ordinal));
        if (start < 0)
        {
            throw new InvalidOperationException($"FS-10 has no heading starting '{heading}'.");
        }

        int next = Array.FindIndex(
            lines, start + 1, static line => line.StartsWith("## ", StringComparison.Ordinal));

        return string.Join('\n', lines[start..(next < 0 ? lines.Length : next)]);
    }

    /// <summary>The open-decisions row with a given number.</summary>
    private static string OpenRow(int number)
    {
        string prefix = string.Create(CultureInfo.InvariantCulture, $"| {number} |");

        return Array.Find(
                LayoutRepoPaths.Doc(Fs04).Split('\n'),
                line => line.StartsWith(prefix, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"FS-04 has no open-decision row {number}.");
    }

    /// <summary>One section of FS-04, bounded by the heading that follows it.</summary>
    private static string Section(string from, string to)
    {
        string document = LayoutRepoPaths.Doc(Fs04);

        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);

        int end = document.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
