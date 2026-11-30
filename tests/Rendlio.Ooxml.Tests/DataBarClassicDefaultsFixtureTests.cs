using System.Globalization;
using System.IO.Compression;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/CF/data-bar-classic-defaults</c> — FS-04 §1's <b>classic</b> default column for
/// the five <c>dataBar</c> attributes §1 otherwise defaults only on <c>x14:dataBar</c>, asserted
/// against the committed bytes the oracle probe was run on.
/// </summary>
/// <remarks>
/// The five expected values are <b>not</b> derived from Rendlio. They were measured on licensed
/// desktop Excel and are recorded in <c>docs/internal/oracle-probes/FS-04-open-9.md</c>, so these
/// assertions are double entry rather than a tautology. Two of them reversed what the reader
/// shipped before the probe: <c>AxisPosition</c> was <c>Automatic</c> and
/// <c>NegativeSameAsPositive</c> was <see langword="false"/> — the x14 defaults, which Excel does
/// not apply to a twinless element.
/// </remarks>
public sealed class DataBarClassicDefaultsFixtureTests
{
    /// <summary>The blocks' <c>@sqref</c> ranges, in the document order the generator writes them.</summary>
    private static readonly CellRange[] BlockRanges =
    [
        Range(2, 1, 6, 1),      // A2:A6  positive-only
        Range(2, 2, 6, 2),      // B2:B6  spans zero
        Range(9, 3, 10, 3),     // C9:C10 tall rows
        Range(13, 4, 14, 4),    // D13:D14 short rows
    ];

    [Fact]
    public void No_extLst_appears_anywhere_in_the_package()
    {
        // The defining property of the fixture, and the reason it had to be hand-authored: Excel
        // writes the x14 twin by default, so a workbook it saved is never this case. An extLst
        // creeping in would silently turn every reading below into the twinned case — where §1's
        // override runs and the classic column is never consulted — while the assertions still
        // passed. Checked over every part, not just the worksheet, because the sheet-level carrier
        // the x14 twin actually lives in is a different element from the rule's own.
        using ZipArchive package = ZipFile.OpenRead(
            RepoPaths.FixtureInput(CfFixtures.DataBarClassicDefaults));

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            reader.ReadToEnd().ShouldNotContain("extLst", Case.Insensitive, entry.FullName);
        }
    }

    [Fact]
    public void The_four_blocks_come_back_in_document_order_with_their_sqref_ranges()
    {
        // One classic dataBar rule per block, so a reader that dropped or merged a block would be
        // asserting the five defaults against fewer bars than the probe measured.
        IReadOnlyList<CfBlock> blocks = Blocks();

        blocks.Select(static block => block.Ranges).ShouldBe(BlockRanges.Select(static range => new[] { range }));
        blocks.Select(static block => block.Rules.Count).ShouldBe([1, 1, 1, 1]);
        blocks.SelectMany(static block => block.Rules).Select(static rule => rule.Type)
            .ShouldAllBe(type => type == CfRuleType.DataBar);
        blocks.SelectMany(static block => block.Rules).Select(static rule => rule.Priority)
            .ShouldBe([1, 2, 3, 4]);
    }

    [Fact]
    public void Every_block_takes_FS_04_1s_classic_defaults_for_the_five_x14_only_attributes()
    {
        // The probe's whole point. All four blocks are asserted, not just one: the readings were
        // taken at three row heights (15 pt, 60 pt, 9 pt) and across positive-only and
        // zero-spanning data, and Excel gave the same five values for every one of them.
        foreach ((string label, DataBarSpec bar) in Bars())
        {
            bar.Gradient.ShouldBeTrue(label);
            bar.Border.ShouldBeFalse(label);
            bar.AxisPosition.ShouldBe(DataBarAxisPosition.None, label);
            bar.NegativeSameAsPositive.ShouldBeTrue(label);

            // Measured, not assumed to be indistinguishable from LeftToRight: Excel's object model
            // reported `context`, and `context` is also the value that stays correct when RTL
            // sheets land at M5 (§5.9).
            bar.Direction.ShouldBe(DataBarDirection.Context, label);
        }
    }

    [Fact]
    public void The_four_x14_colours_stay_unset_rather_than_being_materialised()
    {
        // §1: they have no classic counterpart. §5.9 derives the effective colour from the flags
        // above, so filling these in would fabricate an authored value the file never stated —
        // and would make a later `negativeFillColor` indistinguishable from its absence.
        //
        // `NegativeBorderColor` joined the class with RE-151, after the probe ran, and is null by a
        // different route: §1 states no x14 default for it either, which is Open 11. Same assertion,
        // so a member added to the class cannot slip through untested.
        foreach ((string label, DataBarSpec bar) in Bars())
        {
            bar.BorderColor.ShouldBeNull(label);
            bar.NegativeFill.ShouldBeNull(label);
            bar.NegativeBorderColor.ShouldBeNull(label);
            bar.AxisColor.ShouldBeNull(label);
        }
    }

    [Fact]
    public void The_three_members_with_a_classic_source_keep_it()
    {
        // The tripwire that makes the rest of the probe admissible. @minLength/@maxLength are the
        // two attributes with BOTH a classic default (10/90) and an x14 one (0/100): the oracle
        // resolved this file at 10/90 while an Excel-authored data bar in the same session gave
        // 0/100, which is how "Excel injected a twin on load" was refuted. A reader that reached
        // for x14's defaults here would erase that evidence.
        foreach ((string label, DataBarSpec bar) in Bars())
        {
            bar.MinLength.ShouldBe(10, label);
            bar.MaxLength.ShouldBe(90, label);
            bar.ShowValue.ShouldBeTrue(label);
        }
    }

    [Fact]
    public void Every_bar_resolves_the_stated_fill_opaque_and_takes_min_max_cfvos()
    {
        // The fill is what the gradient's C0 was read as on the oracle's PDF, so it has to be the
        // same colour here for the probe's C1 measurement to describe these bytes. FS-01 §6.7: the
        // @rgb alpha nibble pair is honoured, and FF is opaque.
        foreach ((string label, DataBarSpec bar) in Bars())
        {
            bar.Fill.ShouldBe(Rgba.FromRgb(0x0000FFu), label);
            bar.Min.ShouldBe(new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null), label);
            bar.Max.ShouldBe(new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null), label);
        }
    }

    [Fact]
    public void A_faithful_classic_dataBar_parse_reports_nothing()
    {
        // Every rule here is representable, so the read owes the report no warning — least of all
        // one saying the five defaults were approximated. Supplying a documented default is not a
        // deviation; had the probe found Excel doing something Rendlio cannot express, THAT would
        // have been the entry.
        WorksheetRunResult run = Run();

        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
        run.Features.ShouldAllBe(static entry => !entry.Id.StartsWith("F-CF-", StringComparison.Ordinal));
    }

    [Fact]
    public void The_feature_registry_lists_this_fixture_under_F_CF_data_bar()
    {
        // Unlike PARSE/cf-blocks-parse — which is registered under the parse front because it
        // exercises the streamed read — this fixture exists for a rule FS-04 §1 states, so it is
        // FS-04's feature that claims it. gen-features' REG006 catches a fixture directory no
        // entry lists; nothing checks which entry claims it.
        string[] registry = File.ReadAllLines(Path.Combine(RepoPaths.Root, "spec", "features.yaml"));
        string entry = Array.Find(
                registry,
                static line => line.Contains(Features.F_CF_DataBar + ",", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("spec/features.yaml has no F-CF-data-bar entry.");

        entry.ShouldContain(CfFixtures.DataBarClassicDefaults);
        Directory.Exists(RepoPaths.Fixture(CfFixtures.DataBarClassicDefaults)).ShouldBeTrue();
    }

    [Fact]
    public void The_committed_fixture_still_matches_its_generator()
    {
        // The probe's readings describe THESE bytes and are cited by FS-04 §1 as measured on them.
        // If the generator drifts from the tree the citation silently stops being true, so this is
        // the gate that forces the driver to be re-run and the write-up's hash updated in the same
        // commit.
        File.ReadAllBytes(RepoPaths.FixtureInput(CfFixtures.DataBarClassicDefaults))
            .ShouldBe(CfFixtures.Build(CfFixtures.DataBarClassicDefaults));
    }

    [Fact]
    public void The_geometry_fixtures_workbook_is_this_probe_inputs_own_bytes()
    {
        // `spec/fixtures/CF/data-bar-classic` is FS-04 §5.9's geometry fixture and its `input.xlsx`
        // is a COPY of this one — deliberately, because these are the only committed bytes real
        // Excel has rendered, and its assertions are compared with the rectangles that render
        // produced. `spec/excel-verdicts.json` carries one row per workbook, and the copy's row
        // records the same sha256 and the same observation as this one's; if the two files ever
        // stopped being equal, that row would be describing a file nobody probed.
        //
        // Both directories are written from one `CfFixtures.Build` arm, so this is what would catch
        // a hand edit to either — and it fails naming the pair rather than as a stale ledger hash
        // three commits later.
        File.ReadAllBytes(RepoPaths.FixtureInput(CfFixtures.DataBarClassic))
            .ShouldBe(File.ReadAllBytes(RepoPaths.FixtureInput(CfFixtures.DataBarClassicDefaults)));

        CfFixtures.Build(CfFixtures.DataBarClassic)
            .ShouldBe(CfFixtures.Build(CfFixtures.DataBarClassicDefaults));

        File.Exists(Path.Combine(RepoPaths.Fixture(CfFixtures.DataBarClassic), "README.md"))
            .ShouldBeTrue();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Reading_the_fixture_under_any_current_culture_changes_nothing(string culture)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)". Worth pinning on this
        // fixture specifically rather than leaning on PARSE/cf-blocks-parse: the five values
        // asserted above are normative FS-04 §1 text whose only justification is one oracle run,
        // and `-100`/`-50` are cell values here, which under de-DE a reader using the ambient
        // culture reads as −10000/−5000 — a barMin the bars' widths would then be computed off.
        // tr-TR's dotless i changes how `dataBar` compares under a culture-sensitive Equals, and
        // ar-SA can select Arabic-Indic digits.
        string invariant = Describe();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Describe().ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void The_generator_repacks_to_identical_bytes()
    {
        // The probe record §2 claims "repacking twice yields an identical SHA-256", and FS-04 §1
        // cites a hash of these bytes as the thing the readings were taken from. If the generator
        // were not deterministic that citation could never be re-derived — and the failure would
        // surface as an unexplained diff against the committed input rather than as its cause.
        CfFixtures.Build(CfFixtures.DataBarClassicDefaults)
            .ShouldBe(CfFixtures.Build(CfFixtures.DataBarClassicDefaults));
    }

    [Fact]
    public void The_input_is_packed_the_reproducible_way_the_probe_record_claims()
    {
        // The other half of that claim, asserted on the committed bytes rather than the
        // generator: "entries in fixed order, every entry timestamped 1980-01-01" (probe record
        // §2). Same pin FS-01's probe inputs carry — a packer that started stamping the clock
        // would reproduce the readings' input only by accident.
        using ZipArchive package = ZipFile.OpenRead(
            RepoPaths.FixtureInput(CfFixtures.DataBarClassicDefaults));
        string[] names = [.. package.Entries.Select(static entry => entry.FullName)];

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            entry.LastWriteTime.DateTime.ShouldBe(new DateTime(1980, 1, 1), entry.FullName);
        }

        names.Distinct(StringComparer.Ordinal).Count().ShouldBe(names.Length);
    }

    /// <summary>
    /// The four bars flattened to text, for the comparisons that have to survive a record's
    /// generated <c>Equals</c> comparing its list members by reference. Formatted invariantly on
    /// purpose: a parse that read a number under the ambient culture then shows up as a different
    /// string, which is exactly what the culture theory is looking for.
    /// </summary>
    private static string Describe() => string.Join(
        '\n',
        Bars().Select(static entry => string.Create(
            CultureInfo.InvariantCulture,
            $"{entry.Label} min={entry.Bar.MinLength} max={entry.Bar.MaxLength} show={entry.Bar.ShowValue} " +
            $"grad={entry.Bar.Gradient} border={entry.Bar.Border} dir={entry.Bar.Direction} " +
            $"axis={entry.Bar.AxisPosition} ns={entry.Bar.NegativeSameAsPositive} " +
            $"fill={entry.Bar.Fill} bc={entry.Bar.BorderColor} nf={entry.Bar.NegativeFill} " +
            $"ac={entry.Bar.AxisColor} cfvos={entry.Bar.Min},{entry.Bar.Max}")));

    private static CellRange Range(int fromRow, int fromColumn, int toRow, int toColumn) =>
        new(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn));

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(CfFixtures.DataBarClassicDefaults));

    private static IReadOnlyList<CfBlock> Blocks() => Run().Only.Sheet.ConditionalFormatting;

    /// <summary>
    /// The four blocks' data bars in document order, each paired with the generator's own label for
    /// its block. The label is carried so a failure names the case that failed — "spans-zero" rather
    /// than one of four indistinguishable bars — which matters here because the four differ only in
    /// data sign and row height, and those are exactly the axes the probe varied.
    /// </summary>
    private static List<(string Label, DataBarSpec Bar)> Bars()
    {
        List<DataBarSpec> bars = [.. Blocks()
            .SelectMany(static block => block.Rules)
            .Select(static rule => rule.DataBar)
            .OfType<DataBarSpec>()];

        bars.Count.ShouldBe(BlockRanges.Length);
        CfFixtures.BlockLabels.Count.ShouldBe(bars.Count);
        return [.. bars.Select((bar, index) => (CfFixtures.BlockLabels[index], bar))];
    }
}
