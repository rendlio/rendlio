using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The part-level half of FS-01 §5: the streaming pass over <c>sharedStrings.xml</c>, its FS-12 §5
/// cap (W8101) and its FS-12 §6 item 3 checkpoint cadence. What one <c>si</c> becomes belongs to
/// <see cref="RichTextFixtureTests"/>.
/// </summary>
public sealed class SharedStringReaderTests
{
    [Fact]
    public void A_workbook_with_no_shared_string_part_reads_an_empty_table_in_silence()
    {
        // An absent optional part is not a finding. The table is empty rather than null so §4.3's
        // W1017 has one out-of-range rule instead of two.
        byte[] container = TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml")],
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()));

        RichTextRunResult result = RichTextRun.Build(container);

        result.Fault.ShouldBeNull();
        result.Strings.ShouldBeEmpty();
        result.HasFeature(Features.F_PARSE_SharedStrings, FeatureStatus.Rendered).ShouldBeFalse();
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_table_is_read_and_recorded()
    {
        RichTextRunResult result = RichTextRun.Build(Table(entries: 0));

        result.Fault.ShouldBeNull();
        result.Strings.ShouldBeEmpty();
        result.Feature(Features.F_PARSE_SharedStrings, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void Exactly_the_cap_is_read()
    {
        RichTextRunResult result = RichTextRun.Build(
            Table(entries: 3),
            ResourceLimits.Defaults with { MaxSharedStrings = 3 });

        result.Fault.ShouldBeNull();
        result.Strings.Count.ShouldBe(3);
    }

    [Fact]
    public void One_entry_past_the_cap_is_W8101_at_exit_4()
    {
        RichTextRunResult result = RichTextRun.Build(
            Table(entries: 4),
            ResourceLimits.Defaults with { MaxSharedStrings = 3 });

        result.FaultCode.ShouldBe(SecurityWarnings.SharedStringsExceeded);
        result.ExitCode.ShouldBe(4);
        result.Status.ShouldBe(ReportStatus.ResourceLimit);

        ReportWarning warning = result.Warning(SecurityWarnings.SharedStringsExceeded);
        warning.Severity.ShouldBe(WarningSeverity.Error);

        // FS-12 §5's message quotes the cap and names the variable that raises it — never the
        // count, which a hostile table can make arbitrarily large.
        warning.Message.ShouldContain("3");
        warning.Message.ShouldContain("RENDLIO_MAX_SHARED_STRINGS");
    }

    [Fact]
    public void The_cap_stops_the_pass_before_the_entry_past_it_is_materialised()
    {
        // The point of a cap on a hostile file is that it is not paid first. Asserted through the
        // deviation the pass would show if it read the entry and then checked: the F-PARSE-rich-text
        // occurrence the fourth entry would have raised must not be in the report.
        byte[] container = Table(entries: 3, richFourth: true);

        RichTextRunResult result = RichTextRun.Build(
            container,
            ResourceLimits.Defaults with { MaxSharedStrings = 3 });

        result.FaultCode.ShouldBe(SecurityWarnings.SharedStringsExceeded);
        result.HasFeature(Features.F_PARSE_RichText, FeatureStatus.Rendered).ShouldBeFalse();
        result.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
    }

    [Fact]
    public void The_pass_takes_one_checkpoint_per_ten_thousand_entries()
    {
        // FS-12 §6 item 3, isolated. GuardedXmlReader keeps its own node counter on the SAME
        // governor (§6's other half for XML), so a raw checkpoint count is the sum of two
        // cadences. The difference between reading the part through this reader and draining the
        // identical part through a bare loop cancels the node half exactly, leaving only the
        // entries — which is the interval this reader is responsible for.
        int entries = (2 * ResourceGovernor.EntryCheckpointInterval) + 1;
        byte[] container = Table(entries);

        int withEntries = Checkpoints(container, useSharedStringReader: true);
        int nodesOnly = Checkpoints(container, useSharedStringReader: false);

        (withEntries - nodesOnly).ShouldBe(2);
    }

    [Fact]
    public void The_declared_count_never_bounds_the_pass()
    {
        // §3: "@count/@uniqueCount attributes ignored, actual count used". Under-declared here so
        // that a reader trusting the attribute would stop two entries short.
        byte[] container = Table(entries: 5, declaredCount: 1);

        RichTextRun.Build(container).Strings.Count.ShouldBe(5);
    }

    [Fact]
    public void An_over_declared_count_never_bounds_the_pass_either()
    {
        // §3's rule from the other side, and the side a hostile file uses: a reader that sized
        // its table from the attribute would try to reserve two billion slots on a 400-byte part,
        // which is an out-of-memory reached BEFORE MaxSharedStrings is ever consulted. The cap
        // only protects the run if the declaration buys nothing.
        RichTextRunResult result = RichTextRun.Build(Table(entries: 5, declaredCount: int.MaxValue));

        result.Fault.ShouldBeNull();
        result.Strings.Count.ShouldBe(5);
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_cap_of_zero_admits_an_empty_table_and_refuses_the_first_entry()
    {
        // The cap's lower boundary. The check is `count >= max`, so at zero it has to refuse entry
        // one rather than entry two — an off-by-one here would read exactly one entry more than
        // the operator asked for at every cap, and only a zero cap makes that visible without
        // counting to two million.
        ResourceLimits none = ResourceLimits.Defaults with { MaxSharedStrings = 0 };

        RichTextRunResult empty = RichTextRun.Build(Table(entries: 0), none);
        empty.Fault.ShouldBeNull();
        empty.Strings.ShouldBeEmpty();

        RichTextRunResult one = RichTextRun.Build(Table(entries: 1), none);
        one.FaultCode.ShouldBe(SecurityWarnings.SharedStringsExceeded);
        one.ExitCode.ShouldBe(4);
        one.Strings.ShouldBeEmpty();
        one.Warning(SecurityWarnings.SharedStringsExceeded).Message.ShouldContain("0");
    }

    [Fact]
    public void A_malformed_table_ends_the_run_at_exit_3()
    {
        // FS-01 §2.1 makes the table required-when-referenced, and PartReader treats that as fatal
        // for a part it is actually reading: the workbook's own relationship to it is the reference.
        byte[] container = Package("""<?xml version="1.0" encoding="UTF-8"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><si><t>unclosed""");

        RichTextRunResult result = RichTextRun.Build(container);

        result.FaultCode.ShouldBe(ParseWarnings.MalformedRequiredPart);
        result.ExitCode.ShouldBe(3);
        result.Status.ShouldBe(ReportStatus.InvalidInput);
    }

    /// <summary>
    /// Counts governor checkpoints over one read of <paramref name="container"/> — either through
    /// <see cref="SharedStringReader"/> or by draining the same part node by node.
    /// </summary>
    private static int Checkpoints(byte[] container, bool useSharedStringReader)
    {
        int checkpoints = 0;
        var report = new ReportBuilder(GuardedRun.Messages);

        using var stream = new MemoryStream(container, writable: false);

        // The memory probe is the only observable a checkpoint has, and it is only consulted when
        // a cap is set — so one is, high enough that no sample can reach it.
        using var governor = new ResourceGovernor(
            ResourceLimits.Defaults with { MaxMemoryBytes = 8L * 1024 * 1024 * 1024 },
            TimeProvider.System,
            () =>
            {
                checkpoints++;
                return 0L;
            },
            static () => { },
            CancellationToken.None);

        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, report);

        if (useSharedStringReader)
        {
            SharedStringReader.Read(
                package,
                graph,
                governor,
                report,
                new RichTextReader(report, null, IndexedPalette.Default));
            return checkpoints;
        }

        OpcPart part = package.Parts.Single(entry =>
            string.Equals(entry.Name, "xl/sharedStrings.xml", StringComparison.Ordinal));
        PartReader.Read(
            package,
            governor,
            report,
            part,
            PartRequirement.RequiredWhenReferenced,
            static reader =>
            {
                while (reader.Read())
                {
                }

                return string.Empty;
            });

        return checkpoints;
    }

    /// <summary>
    /// A container whose shared-string table holds <paramref name="entries"/> plain strings.
    /// </summary>
    /// <param name="entries">How many <c>si</c> elements to write.</param>
    /// <param name="declaredCount">
    /// What <c>sst/@count</c> should claim, or null to write the true number.
    /// </param>
    /// <param name="richFourth">
    /// Append a fifth entry carrying run properties and an out-of-enumeration <c>u/@val</c> — the
    /// deviation a reader that materialised an entry before checking the cap would report.
    /// </param>
    private static byte[] Table(int entries, int? declaredCount = null, bool richFourth = false)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<sst xmlns="{OoxmlNamespaces.SpreadsheetMl}" count="{declaredCount ?? entries}">""");
        for (int index = 0; index < entries; index++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<si><t>s{index}</t></si>");
        }

        if (richFourth)
        {
            xml.Append("""<si><r><rPr><u val="wavy"/></rPr><t>past the cap</t></r></si>""");
        }

        xml.Append("</sst>");
        return Package(xml.ToString());
    }

    private static byte[] Package(string sharedStrings) => TestPackage.WithWorkbookRels(
        [
            Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
            Rel.Office("rId2", "sharedStrings", "sharedStrings.xml"),
        ],
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
        ("xl/sharedStrings.xml", sharedStrings));
}
