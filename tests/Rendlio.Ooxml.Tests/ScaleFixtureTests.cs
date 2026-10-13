using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The four scale/limit fixtures of FS-12 §2 T7–T9: <c>SEC/sharedstrings-explosion</c> (W8101),
/// <c>SEC/styles-overflow</c> (W8103), <c>SEC/merge-explosion</c> (W8104) and
/// <c>SEC/cells-cap</c> (W8108). FS-12 §Fixtures marks all four "generated", so each directory
/// holds <c>README.md</c> + <c>gen.json</c> and no <c>input.xlsx</c>, and the bytes are produced
/// here at test run.
/// </summary>
/// <remarks>
/// <para><b>What is asserted.</b> The FS-12 §5 caps these fixtures cross are enforced by FS-01's
/// part parsers — the ones that count <c>si</c> entries, <c>cellXfs</c> records,
/// <c>mergeCell</c> entries and used-range cells — and all four of those exist now:
/// <see cref="SharedStringReader"/> (W8101), <see cref="StyleTableReader"/> (W8103),
/// <see cref="MergedCellsReader"/> (W8104), and the <see cref="UsedRangeBudget"/> that
/// <see cref="WorksheetReader"/> spends as a sheet's extent grows (W8108). So each fixture's trip
/// is asserted against the real parse of the real package — W81xx,
/// <c>result.status = "resource-limit"</c>, exit 4, and nothing materialised behind the refusal —
/// one test per fixture, each named in its README.</para>
/// <para><b>What is still not.</b> FS-12 §10's output half — that no output file and no
/// <c>.rendlio-partial</c> remains after the abort — is the engine's output protocol rather than a
/// parser's, needs the CLI front, and so cannot be asserted from this assembly. It stays written
/// out in each fixture's README rather than silently dropped.</para>
/// <para>Everything else the fixtures owe lands here too: the generated shape, the
/// <c>gen.json</c> contract, the quantity each input really carries measured out of the generated
/// bytes, the proof that no <em>other</em> FS-12 §5 cap fires first, the guarded walk over the
/// same package at a legible scale, and — by construction, because it is the half FS-12 owns
/// whichever reader ends up throwing — the abort <see cref="ResourceLimitException"/> builds end
/// to end from a <see cref="LimitKind"/>.</para>
/// <para><b>Why the guarded walk runs at 1,000 rather than at 3,000,000.</b> The walk tests the
/// package's <i>shape</i> — part names, declarations, element depth, text-node lengths — and none
/// of that changes with the count. Walking the full shared-strings fixture costs about 4 s on
/// net10.0 and 15 s on net8.0, both of which this project pays twice; the quantities that do
/// change with the count are asserted numerically instead, at full scale. The four trips are the
/// converse case and do run at full scale, because there the count <em>is</em> the subject: what
/// they pin is that the real composition refuses the real package.</para>
/// </remarks>
public sealed class ScaleFixtureTests
{
    /// <summary>Entries, records or ranges in the package the guarded walk reads.</summary>
    private const int LegibleScale = 1_000;

    private const string ReadmeFile = "README.md";

    private const string GenFile = "gen.json";

    private const string GeneratorType = "Rendlio.Harness.HostileFileFactory";

    private const string WorksheetPart = "xl/worksheets/sheet1.xml";

    private const string DimensionOpen = "<dimension ref=\"";

    /// <summary>The feature id FS-12 §5's rows are registered under.</summary>
    private const string LimitsFeature = "id: F-SEC-limits";

    /// <summary>Every key a <c>gen.json</c> holds (docs/FEATURE-REGISTRY-TOOLING.md §6.5).</summary>
    private static readonly string[] DocumentedGenKeys =
        ["generator", "fixture", "limit", "warning", "parameters"];

    /// <summary>
    /// The cultures this repo's guards are held to (<c>LimitsSurfaceTests</c>): a swapped group
    /// separator, the dotless-i casing rule, and a culture that can select Arabic-Indic digits.
    /// </summary>
    private static readonly string[] HostileCultures = ["de-DE", "tr-TR", "ar-SA"];

    // Generated once per test run rather than once per test: the shared-strings package is 66 MiB
    // and costs about a second to build.
    private static readonly ConcurrentDictionary<string, byte[]> Inputs = new(StringComparer.Ordinal);

    private static readonly IReadOnlyDictionary<string, ScaleFixture> Rows =
        new Dictionary<string, ScaleFixture>(StringComparer.Ordinal)
        {
            [HostileFileFactory.SharedStringsExplosion] = new(
                LimitKind.SharedStrings,
                "xl/sharedStrings.xml",

                // Every entry opens with <si>, and nothing else in the part does.
                static part => Count(part, "<si>"),
                HostileFileFactory.SharedStringEntries,
                new Dictionary<string, long>(StringComparer.Ordinal)
                {
                    ["sharedStringEntries"] = HostileFileFactory.SharedStringEntries,
                },
                static (_, cap) => [cap],
                static () => HostileFileFactory.BuildSharedStringsExplosion(LegibleScale)),

            [HostileFileFactory.StylesOverflow] = new(
                LimitKind.Styles,
                "xl/styles.xml",

                // The trailing space is load-bearing: it is what keeps this off <xf> forms the
                // cap does not count, and the part carries no cellStyleXfs for the same reason.
                static part => Count(part, "<xf "),
                HostileFileFactory.StyleRecords,
                new Dictionary<string, long>(StringComparer.Ordinal)
                {
                    ["styleRecords"] = HostileFileFactory.StyleRecords,
                },
                static (_, cap) => [cap],
                static () => HostileFileFactory.BuildStylesOverflow(LegibleScale)),

            [HostileFileFactory.MergeExplosion] = new(
                LimitKind.MergedRanges,
                WorksheetPart,

                // Again the trailing space: without it this would also match the <mergeCells>
                // wrapper and report one range too many.
                static part => Count(part, "<mergeCell "),
                HostileFileFactory.MergedRanges,
                new Dictionary<string, long>(StringComparer.Ordinal)
                {
                    ["mergedRanges"] = HostileFileFactory.MergedRanges,
                },
                static (_, cap) => [cap],
                static () => HostileFileFactory.BuildMergeExplosion(LegibleScale)),

            [HostileFileFactory.CellsCap] = new(
                LimitKind.UsedRangeCells,
                WorksheetPart,
                UsedRangeCells,
                HostileFileFactory.UsedRangeCells,
                new Dictionary<string, long>(StringComparer.Ordinal)
                {
                    ["usedRangeColumns"] = HostileFileFactory.UsedRangeColumns,
                    ["usedRangeRows"] = HostileFileFactory.UsedRangeRows,
                },
                static (measured, cap) => [measured, cap],

                // 1.6 KB at full scale — spoofing a used range costs nothing — so unlike its three
                // siblings this fixture's walk is of the fixture itself. Built rather than taken
                // from the Inputs cache so that Legible() returns fresh bytes on every call for
                // every row, which is what keeps the repeat-build and culture pins below from
                // comparing one cached array against itself.
                static () => HostileFileFactory.BuildCellsCap(
                    HostileFileFactory.UsedRangeColumns,
                    HostileFileFactory.UsedRangeRows)),
        };

    public static TheoryData<string> Fixtures => new(HostileFileFactory.ScaleFixtures);

    [Fact]
    public void Every_scale_fixture_has_a_row_in_this_suite()
    {
        // Without this, adding an id to HostileFileFactory.ScaleFixtures and forgetting a row
        // here would leave the new fixture listed in features.yaml and asserted by nothing.
        Rows.Keys.Order(StringComparer.Ordinal)
            .ShouldBe(HostileFileFactory.ScaleFixtures.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_scale_fixture_carries_the_generated_shape(string fixture)
    {
        // FS-12 §Fixtures and docs/FEATURE-REGISTRY-TOOLING.md §6.5: a generated fixture's input
        // slot is filled by gen.json. Satisfying REG004 by committing the 66 MiB workbook instead
        // is the failure this catches — and it would pass every other test in this file.
        string[] expected = [ReadmeFile, GenFile];
        string[] present =
        [
            .. new DirectoryInfo(RepoPaths.Fixture(fixture))
                .EnumerateFileSystemInfos()
                .Select(static entry => entry.Name)
                .Order(StringComparer.Ordinal),
        ];

        File.Exists(RepoPaths.FixtureInput(fixture)).ShouldBeFalse(fixture);
        present.ShouldBe(expected, fixture);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_gen_json_declares_what_the_generator_builds(string fixture)
    {
        // gen.json is the fixture directory's whole input, so it has to say what the generator
        // does — not approximately. Pinned against the FS-12 §5 registry and the generator's own
        // constants, so a number cannot move on one side alone.
        ScaleFixture row = Rows[fixture];
        LimitDefinition definition = ResourceLimitRegistry.For(row.Limit);
        using var document = JsonDocument.Parse(File.ReadAllBytes(GenPath(fixture)));
        JsonElement root = document.RootElement;

        root.GetProperty("generator").GetString().ShouldBe(GeneratorType, fixture);
        root.GetProperty("fixture").GetString().ShouldBe(fixture, fixture);
        root.GetProperty("limit").GetString().ShouldBe(definition.EnvironmentVariable, fixture);
        root.GetProperty("warning").GetString().ShouldBe(definition.WarningCode, fixture);
        Pairs(Parameters(root)).ShouldBe(Pairs(row.Parameters), fixture);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_generated_input_really_exceeds_its_cap(string fixture)
    {
        // The self-check the whole fixture rests on: the quantity is recovered from the bytes the
        // generator produced, not restated from the constant that produced them, so a generator
        // that wrote the wrong number could not pass by agreeing with itself.
        ScaleFixture row = Rows[fixture];
        long measured = row.Measure(Part(fixture, row.Part));

        measured.ShouldBe(row.Declared, fixture);
        measured.ShouldBeGreaterThan(ResourceLimits.Defaults.Value(row.Limit), fixture);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_generated_input_crosses_no_other_cap(string fixture)
    {
        // A fixture that tripped an earlier guard would be green for the wrong reason for as long
        // as FS-01's counter is missing, and would go on being green after it lands. Every
        // container-level FS-12 §5 quantity is therefore measured, not assumed.
        ResourceLimits limits = ResourceLimits.Defaults;
        byte[] container = Input(fixture);
        using var archive = new ZipArchive(new MemoryStream(container, writable: false), ZipArchiveMode.Read);

        ((long)container.Length).ShouldBeLessThan(limits.MaxFileSizeBytes, fixture);
        archive.Entries.Count.ShouldBeLessThan(limits.MaxZipEntries, fixture);

        long total = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            entry.Length.ShouldBeLessThan(limits.MaxEntryUncompressed, entry.FullName);
            total += entry.Length;

            // FS-12 §3.1 step 5: the ratio guard only looks past the 1 MB floor, which is exactly
            // where the three big parts live — and they are Stored, so the ratio is 1:1.
            if (entry.Length > ResourceLimits.CompressionRatioFloorBytes)
            {
                (entry.Length / entry.CompressedLength)
                    .ShouldBeLessThanOrEqualTo(limits.MaxCompressionRatio, entry.FullName);
            }
        }

        total.ShouldBeLessThan(limits.MaxUncompressedTotal, fixture);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_package_walks_clean_at_a_legible_scale(string fixture)
    {
        // The control case for the scale group, and the reason the numeric assertions above can
        // be trusted: the same generator's package, at a size a human can read, trips no guard
        // that exists — so nothing but the missing FS-01 counter can stop the full-scale fixture,
        // and the part that counter has to open is reached and read to the end.
        ScaleFixture row = Rows[fixture];
        GuardedRunResult result = GuardedRun.Walk(row.Legible());

        result.Fault.ShouldBeNull(fixture);
        result.ExitCode.ShouldBe(0, fixture);
        result.Status.ShouldBe(ReportStatus.Success, fixture);
        result.Warnings.ShouldBeEmpty(fixture);
        result.PartsRead.ShouldContain(row.Part, fixture);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_abort_each_fixture_is_built_for_is_already_wired(string fixture)
    {
        // The counter belongs to FS-01; the abort belongs to FS-12, and that half is testable now.
        // Built from the fixture's own measured quantity, so this is the report entry the eventual
        // parser will produce for this input: the FS-12 §5 code, error severity, exit 4,
        // resource-limit, and a message naming the variable that tunes it (§10.4). What FS-01 adds
        // is the throw.
        ScaleFixture row = Rows[fixture];
        LimitDefinition definition = ResourceLimitRegistry.For(row.Limit);
        long cap = ResourceLimits.Defaults.Value(row.Limit);
        long[] arguments = row.MessageArgs(row.Declared, cap);
        GuardFault fault = new ResourceLimitException(
            row.Limit,
            Array.ConvertAll(arguments, static value => (object?)value)).Fault;

        fault.Code.ShouldBe(definition.WarningCode, fixture);
        fault.Severity.ShouldBe(WarningSeverity.Error, fixture);
        fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit, fixture);
        fault.ExitCode.ShouldBe(ReportStatus.ResourceLimit.ToExitCode(), fixture);

        string message = fault.Format(SecurityWarnings.Messages);
        message.ShouldStartWith(definition.WarningCode + ": ", customMessage: fixture);
        message.ShouldContain(definition.EnvironmentVariable, customMessage: fixture);
        foreach (long argument in arguments)
        {
            message.ShouldContain(argument.ToString(CultureInfo.InvariantCulture), customMessage: fixture);
        }
    }

    [Fact]
    public void The_styles_overflow_fixture_now_actually_trips_W8103()
    {
        // The trip SEC/styles-overflow was built for, at full scale and through the real reader.
        // Its README wrote this out as "pending that parser" because FS-01's styles.xml counter did
        // not exist; it does now, so the assertion is the fixture's rather than a description of
        // one. Each of the four scale fixtures has its own trip test, this being styles'.
        StyleRunResult run = StyleRun.Build(Input(HostileFileFactory.StylesOverflow));

        run.FaultCode.ShouldBe(SecurityWarnings.StylesExceeded);
        run.Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.Styles);
        run.Status.ShouldBe(ReportStatus.ResourceLimit);
        run.ExitCode.ShouldBe(4);
        run.Styles.ShouldBeNull();

        // The abort happens while the table is being counted, so the message quotes the cap and
        // names the variable that tunes it (FS-12 §10.4) rather than the count of a table the
        // reader deliberately stopped materialising.
        run.Warning(SecurityWarnings.StylesExceeded).Message.ShouldBe(
            FormattableString.Invariant(
                $"Style record count exceeds {ResourceLimits.Defaults.MaxStyles} (RENDLIO_MAX_STYLES)"));
    }

    [Fact]
    public void The_styles_overflow_fixture_is_accepted_below_the_cap()
    {
        // The control: the same generator at a legible scale reads to the end and builds a table,
        // so the refusal above is the cap and not something else about the package's shape.
        StyleRunResult run = StyleRun.Build(HostileFileFactory.BuildStylesOverflow(LegibleScale));

        run.Fault.ShouldBeNull();
        run.Table.CellFormats.Count.ShouldBe(LegibleScale);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_shared_strings_explosion_fixture_really_trips_W8101_at_the_table_parse()
    {
        // The trip SEC/sharedstrings-explosion was built for, now that SharedStringReader counts
        // `si` entries against the cap. Through WorksheetRun rather than a reader call, because the
        // claim is about the composition: the workbook is read, the theme is read, and the table is
        // refused — so nothing downstream of the sst ever gets the chance to hold three million
        // strings. SharedStringReaderTests pins the counter itself, on a four-entry part at a cap
        // of three; what only the real package can show is that no earlier guard fires first and
        // that the abort lands on entry 2,000,001 of a genuine 66 MiB explosion.
        //
        // At full scale deliberately, and it is the most expensive assertion in this file: roughly
        // a few seconds per target framework — it about triples this class's own run time — at a
        // transient managed heap measured near 0.5 GB. A lowered cap would have cost nothing and
        // proved only the wiring, which the reader's own tests already prove; the count is this
        // fixture's whole subject, so full scale is what there is to assert.
        WorksheetRunResult run = WorksheetRun.Build(Input(HostileFileFactory.SharedStringsExplosion));

        run.FaultCode.ShouldBe(SecurityWarnings.SharedStringsExceeded);
        run.Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.SharedStrings);
        run.Status.ShouldBe(ReportStatus.ResourceLimit);
        run.ExitCode.ShouldBe(4);
        run.Warning(SecurityWarnings.SharedStringsExceeded).Severity.ShouldBe(WarningSeverity.Error);

        // Refused, not merely reported: the parse never reached a worksheet, so no cell resolved an
        // index into a table that was abandoned mid-read (threat T7's whole point).
        run.Contents.ShouldBeEmpty();

        // The abort happens on the entry that would pass the cap, so the message quotes the cap and
        // names the variable that tunes it (FS-12 §10.4) rather than the count of a table the
        // reader deliberately stopped materialising.
        run.Warning(SecurityWarnings.SharedStringsExceeded).Message.ShouldBe(
            FormattableString.Invariant(
                $"Shared string count exceeds {ResourceLimits.Defaults.MaxSharedStrings} (RENDLIO_MAX_SHARED_STRINGS)"));
    }

    [Fact]
    public void The_cells_cap_fixture_puts_a_real_cell_in_the_far_corner()
    {
        // Without a cell at the far corner the fixture would spoof `dimension` and nothing more,
        // and a parser that derived the used range from the cells it read would find one cell and
        // let 60 million cells of declared work through. FS-12's row asks for a sparse sheet whose
        // used range *is* 60M cells, so both readings have to reach the same number.
        string corner = HostileFileFactory.ColumnName(HostileFileFactory.UsedRangeColumns)
            + HostileFileFactory.UsedRangeRows.ToString(CultureInfo.InvariantCulture);
        string sheet = Encoding.UTF8.GetString(Part(HostileFileFactory.CellsCap, WorksheetPart));

        sheet.ShouldContain($"{DimensionOpen}A1:{corner}\"/>");
        sheet.ShouldContain($"<c r=\"{corner}\" ");
    }

    [Fact]
    public void The_cells_cap_fixture_really_trips_W8108_at_the_sheet_parse()
    {
        // The trip SEC/cells-cap was built for, now that WorksheetReader spends a UsedRangeBudget
        // as each row widens the extent. Full scale costs nothing here — the fixture is 1.6 KB, and
        // that asymmetry *is* threat T9 — so this is the whole 60,014,592-cell demand through the
        // real parse. WorksheetReaderTests pins the accounting on a lowered cap; what the real
        // package adds is the property the README calls graceful: a 1.6 KB file asking for sixty
        // million cells comes back as a report rather than as an OutOfMemoryException.
        WorksheetRunResult run = WorksheetRun.Build(Input(HostileFileFactory.CellsCap));

        run.FaultCode.ShouldBe(SecurityWarnings.UsedRangeCellsExceeded);
        run.Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.UsedRangeCells);
        run.Status.ShouldBe(ReportStatus.ResourceLimit);
        run.ExitCode.ShouldBe(4);
        run.Warning(SecurityWarnings.UsedRangeCellsExceeded).Severity.ShouldBe(WarningSeverity.Error);

        // Refused before the sheet was spent, not after: no content came back and the workbook
        // total is still zero, so the extent was tested as it grew rather than totalled at the end.
        run.Contents.ShouldBeEmpty();
        run.Budget.Committed.ShouldBe(0);

        // §10.4: the message quotes the extent the sheet actually spanned — recovered from the
        // generated bytes by `The_generated_input_really_exceeds_its_cap`, not restated here — the
        // cap that refused it, and the variable that tunes it.
        run.Warning(SecurityWarnings.UsedRangeCellsExceeded).Message.ShouldBe(
            FormattableString.Invariant(
                $"Used range totals {HostileFileFactory.UsedRangeCells} cells; limit is {ResourceLimits.Defaults.MaxUsedRangeCells} (RENDLIO_MAX_CELLS)"));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_generator_writes_the_same_bytes_every_time(string fixture)
    {
        // A generated fixture's whole contract is that gen.json's parameters reproduce it: the
        // bytes a reviewer inspected are not in the tree, so "the same parameters give the same
        // input" is the only thing standing in for the committed provenance its siblings have
        // (FS-00 §3 R4). ZipBuilder's 1980-01-01 timestamps are what make it hold, and nothing
        // else here would notice a clock or a hash order leaking into the generator.
        // At LegibleScale rather than at full scale: same builders, same writer, same formatting,
        // and 138 MB of shared strings compared twice is not worth the second it would add.
        ScaleFixture row = Rows[fixture];

        row.Legible().ShouldBe(row.Legible(), fixture);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_generator_ignores_the_current_culture(string fixture)
    {
        // Every quantity in these packages is written into XML as a number — si indices, the
        // cellXfs and mergeCells counts, row references, the dimension corner — and a generator
        // that formatted one of them through the ambient culture would emit a fixture that is
        // hostile in a different way, or not at all, on a German or Turkish machine. de-DE swaps
        // the group separator, tr-TR has the dotless-i casing rule, ar-SA can select Arabic-Indic
        // digits. Compared against invariant bytes rather than merely re-parsed: a fixture nobody
        // commits has no golden to fall back on.
        ScaleFixture row = Rows[fixture];
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            byte[] invariant = row.Legible();

            foreach (string culture in HostileCultures)
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);

                // Without this the assertion would pass on a runtime that pinned the culture
                // (InvariantGlobalization), which the csproj turns off for exactly this reason.
                CultureInfo.CurrentCulture.Name.ShouldBe(culture);
                row.Legible().ShouldBe(invariant, fixture + " under " + culture);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_gen_json_carries_no_undocumented_key(string fixture)
    {
        // docs/FEATURE-REGISTRY-TOOLING.md §6.5 records this shape because four sibling WIs are
        // about to write more generated fixtures against it, and nothing in gen-features reads
        // the file — REG004 only checks that it is there. So a key the documented shape does not
        // have is a key no reader would ever look at, and the assertion above would not see it.
        using var document = JsonDocument.Parse(File.ReadAllBytes(GenPath(fixture)));
        string[] expected = [.. DocumentedGenKeys.Order(StringComparer.Ordinal)];
        string[] present =
        [
            .. document.RootElement.EnumerateObject()
                .Select(static property => property.Name)
                .Order(StringComparer.Ordinal),
        ];

        present.ShouldBe(expected, fixture);
    }

    [Fact]
    public void The_merge_explosion_fixture_really_trips_W8104_at_the_sheet_parse()
    {
        // The half `The_abort_each_fixture_is_built_for_is_already_wired` could only assert by
        // construction, now that FS-01 §4.7's counter exists: the full-scale package through the
        // real parse, refused at the cap rather than after 150,000 ranges were built. This is the
        // merged-ranges trip of the four; W8101, W8103 and W8108 have theirs.
        //
        // FS-12 §10's other half — that no output file and no `.rendlio-partial` remains — needs
        // the CLI and is not this assembly's to make.
        WorksheetRunResult run = WorksheetRun.Build(Input(HostileFileFactory.MergeExplosion));

        run.FaultCode.ShouldBe(SecurityWarnings.MergedRangesExceeded);
        run.Status.ShouldBe(ReportStatus.ResourceLimit);
        run.ExitCode.ShouldBe(4);
        run.Warning(SecurityWarnings.MergedRangesExceeded).Severity.ShouldBe(WarningSeverity.Error);

        // Refused, not merely reported: no sheet came back, so the ranges the file asked for were
        // never materialised (threat T8's whole point).
        run.Contents.ShouldBeEmpty();
    }

    [Fact]
    public void The_feature_registry_lists_every_scale_fixture_under_its_feature()
    {
        // FS-12 §5's rows belong to F-SEC-limits, and the definition of done ties a feature entry
        // to real fixture directories. gen-features' REG006 catches a directory no feature lists
        // at all, but nothing checks *which* feature claims it — a fixture parked under some
        // other entry would leave the registry, the FS table and the tests disagreeing with each
        // other while every gate stayed green.
        string[] registry = File.ReadAllLines(Path.Combine(RepoPaths.Root, "spec", "features.yaml"));
        string entry = Array.Find(registry, static line => line.Contains(LimitsFeature + ",", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("spec/features.yaml has no " + LimitsFeature + " entry.");

        entry.ShouldContain("fs: FS-12");
        foreach (string fixture in HostileFileFactory.ScaleFixtures)
        {
            entry.ShouldContain(fixture, customMessage: fixture);
            Directory.Exists(RepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
        }
    }

    private static byte[] Input(string fixture) => Inputs.GetOrAdd(fixture, HostileFileFactory.Build);

    private static string GenPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), GenFile);

    private static byte[] Part(string fixture, string partName)
    {
        using var archive = new ZipArchive(new MemoryStream(Input(fixture), writable: false), ZipArchiveMode.Read);
        ZipArchiveEntry entry = archive.GetEntry(partName).ShouldNotBeNull(fixture);
        byte[] content = new byte[entry.Length];
        using Stream stream = entry.Open();

        stream.ReadExactly(content);
        return content;
    }

    private static Dictionary<string, long> Parameters(JsonElement root)
    {
        var parameters = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (JsonProperty parameter in root.GetProperty("parameters").EnumerateObject())
        {
            parameters.Add(parameter.Name, parameter.Value.GetInt64());
        }

        return parameters;
    }

    // Compared as sorted text rather than as dictionaries: it makes the assertion independent of
    // the order gen.json happens to list its parameters in, and a mismatch reads as one diff.
    private static string[] Pairs(IReadOnlyDictionary<string, long> parameters) =>
    [
        .. parameters
            .Select(static pair => pair.Key + "=" + pair.Value.ToString(CultureInfo.InvariantCulture))
            .Order(StringComparer.Ordinal),
    ];

    private static long Count(byte[] content, string marker)
    {
        ReadOnlySpan<byte> needle = Encoding.UTF8.GetBytes(marker);
        ReadOnlySpan<byte> remaining = content;
        long count = 0;
        for (int at = remaining.IndexOf(needle); at >= 0; at = remaining.IndexOf(needle))
        {
            count++;
            remaining = remaining[(at + needle.Length)..];
        }

        return count;
    }

    // "A1:XFD3663" → 16,384 × 3,663. Both corners are parsed, so a dimension that started
    // somewhere other than A1 would be counted for what it spans rather than for its last cell.
    private static long UsedRangeCells(byte[] sheet)
    {
        string text = Encoding.UTF8.GetString(sheet);
        int open = text.IndexOf(DimensionOpen, StringComparison.Ordinal);
        open.ShouldBeGreaterThanOrEqualTo(0, DimensionOpen);

        int start = open + DimensionOpen.Length;
        int end = text.IndexOf('"', start);
        string[] corners = text[start..end].Split(':');
        corners.Length.ShouldBe(2, text[start..end]);

        (int FirstColumn, int FirstRow) first = Corner(corners[0]);
        (int LastColumn, int LastRow) last = Corner(corners[1]);

        return (long)(last.LastColumn - first.FirstColumn + 1) * (last.LastRow - first.FirstRow + 1);
    }

    private static (int Column, int Row) Corner(string reference)
    {
        int letters = 0;
        while (letters < reference.Length && char.IsAsciiLetterUpper(reference[letters]))
        {
            letters++;
        }

        // Bijective base-26, the inverse of HostileFileFactory.ColumnName.
        int column = 0;
        foreach (char letter in reference.AsSpan(0, letters))
        {
            column = (column * 26) + (letter - 'A' + 1);
        }

        return (column, int.Parse(reference.AsSpan(letters), CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// One row of the scale group: which FS-12 §5 cap it crosses, where the hostile quantity
    /// lives, how to recover that quantity from the generated bytes, what <c>gen.json</c> must
    /// declare, and how the eventual abort's message is filled in.
    /// </summary>
    /// <param name="Limit">The FS-12 §5 registry row the input is built to cross.</param>
    /// <param name="Part">The OPC part carrying the hostile quantity.</param>
    /// <param name="Measure">Recovers the quantity from <paramref name="Part"/>'s bytes.</param>
    /// <param name="Declared">The quantity the generator's own constants say it writes.</param>
    /// <param name="Parameters">The <c>parameters</c> object <c>gen.json</c> must hold.</param>
    /// <param name="MessageArgs">
    /// The warning template's arguments, given the measured quantity and the cap — the FS-12 §5
    /// templates take one or both, and in different orders.
    /// </param>
    /// <param name="Legible">Builds the same package at a size the guarded walk can read.</param>
    private sealed record ScaleFixture(
        LimitKind Limit,
        string Part,
        Func<byte[], long> Measure,
        long Declared,
        IReadOnlyDictionary<string, long> Parameters,
        Func<long, long, long[]> MessageArgs,
        Func<byte[]> Legible);
}
