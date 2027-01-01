using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

// The other half of the FS-01 warning table's contract: the document the table transcribes.
//
// DeclaredRows in the sibling file is a hand copy, and a hand copy of a document that keeps
// moving is exactly as trustworthy as the last time somebody re-read it. On this work item it
// was not, twice: FS-01 gained W1030 and re-worded W2007 while this branch was open, and every
// assertion about the table stayed green — they all compare the registered table to the
// transcription, so a transcription that had fallen behind the FS agreed with a production table
// that had fallen behind it too. Both drifts were caught by eye in review, which is not a gate.
//
// So these tests read docs/FS/FS-01-parsing-model-styles.md, the only copy that is normative,
// and pin the registered wording and the severity column to it. Same shape as
// SandboxPolicyContractTests pinning the FS-12 §16 deny-list to the FS modules that own the
// options rather than to its own table.
public sealed partial class ParseWarningsTests
{
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";
    private const string WarningCodesHeading = "## Warning codes";

    /// <summary>
    /// The codes this module's own paths raise, each with a drive that reaches its emit site.
    /// The FS declares a severity per row and the emit sites spell one out as a literal, so
    /// nothing but this connects the two.
    /// </summary>
    public static TheoryData<string> EmittedCodes => new()
    {
        ParseWarnings.NotAZipArchive,
        ParseWarnings.OleCompoundFile,
        ParseWarnings.RequiredPartMissing,
        ParseWarnings.MalformedRequiredPart,
        ParseWarnings.MalformedOptionalPart,
        ParseWarnings.BinaryWorkbookRefused,
        ParseWarnings.UnknownPart,
        ParseWarnings.MetafileNotRendered,
        ParseWarnings.MediaNotRendered,
    };

    /// <summary>Every row of the FS's own table: code and message template, as the FS writes them.</summary>
    public static TheoryData<string, string> FsRows
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach ((string code, string _, string message) in WarningTable())
            {
                data.Add(code, message);
            }

            return data;
        }
    }

    [Fact]
    public void The_FS_document_still_holds_the_table_this_class_transcribes()
    {
        // Read before anything is compared to it: a row parser that matched nothing would make
        // every theory below vacuous and all of them would pass. The loose count is every line
        // in the section that opens a code cell at all, so a reformatted table fails here rather
        // than silently shrinking the set under test.
        string section = WarningCodesSection();
        (string Code, string Severity, string Message)[] rows = WarningTable();

        rows.Length.ShouldBe(CodeRowStart().Count(section));
        rows.Length.ShouldBeGreaterThan(30);

        // In FS order, not as a set: DeclaredRows follows the document, and a row inserted in
        // the middle of the FS table should be visible as one.
        rows.Select(static row => row.Code).ShouldBe(DeclaredCodes);
    }

    [Theory]
    [MemberData(nameof(FsRows))]
    public void Every_row_the_FS_writes_is_registered_with_the_FS_wording(string code, string message)
    {
        ParseWarnings.Messages.Contains(code).ShouldBeTrue(code);

        // The one rewrite ParseWarnings is allowed to make, applied here rather than assumed:
        // FS-01 writes named holes and WarningMessageTable.Format is string.Format, so the holes
        // become positional in order of appearance. Everything else must be the FS text.
        Template(code).ShouldBe(Positional(message), code);
    }

    [Theory]
    [MemberData(nameof(EmittedCodes))]
    public void Every_code_the_module_raises_carries_the_FS_severity(string code)
    {
        WarningSeverity expected = Severity(Column(code));

        Emit(code).Severity.ShouldBe(expected, code);
    }

    /// <summary>
    /// The codes FS-01's table marks "no longer emitted" (RE-1148, RE-1954): allocated, still
    /// registered with their templates, and raised by nothing. Read out of the FS rather than listed
    /// here, so retiring a fifth code — or reviving one of these — has to move the document and this
    /// test together.
    /// </summary>
    [Fact]
    public void The_retired_codes_keep_their_templates_and_are_raised_by_nothing()
    {
        string[] retired =
        [
            .. WarningTable()
                .Where(static row => row.Message.Length > 0)
                .Select(static row => row.Code)
                .Where(RetiredInTheFs),
        ];

        retired.ShouldBe(
            [
                ParseWarnings.StrictNamespace,
                ParseWarnings.IgnoredPart,
                ParseWarnings.DataValidationSkipped,
                ParseWarnings.AlternateContentSkipped,
            ],
            "FS-01's 'no longer emitted' set has moved. The codes retired so far are W1008, W1012, "
            + "W1015 and W1029; a fifth needs its emitter removed and its drive taken out of "
            + "EmittedCodes, and a revived one needs the FS row un-marked.");

        foreach (string code in retired)
        {
            // Allocated, not deleted: the template stays registered so the code can never be
            // reused for a different sentence, and FsRows above still pins its wording to the FS.
            ParseWarnings.Messages.Contains(code).ShouldBeTrue(code);

            // And no drive reaches it. Emit() answers only for the codes this module raises, so a
            // retired code throwing from its default arm is the structural half of "raised by
            // nothing" — reviving an emitter without adding a drive fails here.
            Should.Throw<InvalidOperationException>(() => Emit(code), code);
        }

        // The behavioural half, and the only one that could not be satisfied by editing this file:
        // the fixture that carries every §2.2 part family and every §4.9 content rule raises none
        // of them. A census of a document cannot see an emitter that is still wired up.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DetectOnlyParts));

        foreach (string code in retired)
        {
            run.Count(code).ShouldBe(0, code);
        }
    }

    /// <summary>Whether the FS's "when" column marks a code as retired.</summary>
    /// <param name="code">The code to look up.</param>
    /// <returns><see langword="true"/> when the row says the code is no longer emitted.</returns>
    private static bool RetiredInTheFs(string code) =>
        FsRow(code).Contains("no longer emitted", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void The_severity_column_uses_only_the_names_FS_09_defines()
    {
        // Three names, and the two codes whose severity turns on what the sheet asks for. A fourth spelling would be a new
        // severity concept, and Severity() below maps it to nothing.
        foreach ((string code, string severity, string _) in WarningTable())
        {
            severity.ShouldBeOneOf(["error", "warn", "info", "info/warn"], code);
        }

        WarningTable()
            .Where(static row => string.Equals(row.Severity, "info/warn", StringComparison.Ordinal))
            .Select(static row => row.Code)
            .ShouldBe([ParseWarnings.SheetNotRendered, ParseWarnings.PhoneticGuidePresent], ignoreOrder: true);
    }

    /// <summary>
    /// The FS-01 "Warning codes" section, sliced out by heading so no other table in the module
    /// can contribute rows.
    /// </summary>
    private static string WarningCodesSection()
    {
        string document = File.ReadAllText(
            Path.Combine(RepoPaths.Root, Fs01.Replace('/', Path.DirectorySeparatorChar)));

        int start = document.IndexOf(WarningCodesHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{WarningCodesHeading}' is gone from {Fs01}");

        int end = document.IndexOf("\n## ", start + WarningCodesHeading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    private static (string Code, string Severity, string Message)[] WarningTable() =>
    [
        .. CodeRow().Matches(WarningCodesSection()).Select(static row => (
            row.Groups["code"].Value,
            row.Groups["severity"].Value,
            row.Groups["message"].Value)),
    ];

    private static string Column(string code) =>
        WarningTable().Single(row => string.Equals(row.Code, code, StringComparison.Ordinal)).Severity;

    /// <summary>The FS row for one code, whole, so the "when" column can be read as well.</summary>
    /// <param name="code">The code to look up.</param>
    /// <returns>The Markdown row, from its leading pipe to the end of the line.</returns>
    private static string FsRow(string code)
    {
        string section = WarningCodesSection();
        int start = section.IndexOf("| " + code + " |", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{code}' has no row in {Fs01}'s warning table.");

        int end = section.IndexOf('\n', start);
        return end < 0 ? section[start..] : section[start..end];
    }

    private static WarningSeverity Severity(string spelling) => spelling switch
    {
        "error" => WarningSeverity.Error,
        "warn" => WarningSeverity.Warn,
        "info" => WarningSeverity.Info,
        _ => throw new InvalidOperationException(
            $"FS-01 spells this severity '{spelling}'. W1025's dual 'info/warn' is deliberately "
                + "not mapped: no code this module raises has one, and picking a branch here "
                + "would be inventing the rule."),
    };

    /// <summary>Rewrites the FS's named holes as positional ones, in order of appearance.</summary>
    private static string Positional(string message)
    {
        int next = 0;
        return Placeholder().Replace(
            message,
            _ => "{" + next++.ToString(CultureInfo.InvariantCulture) + "}");
    }

    /// <summary>
    /// Runs the shortest input that reaches <paramref name="code"/>'s emit site and returns the
    /// warning it recorded. Each of these paths has its own test elsewhere asserting what the
    /// code means; what is under test here is only the severity it carries.
    /// </summary>
    private static ReportWarning Emit(string code) => code switch
    {
        ParseWarnings.NotAZipArchive =>
            GraphRun.Build(Encoding.UTF8.GetBytes("not a container")).Warning(code),

        ParseWarnings.OleCompoundFile =>
            GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.EncryptedCfb)).Warning(code),

        ParseWarnings.RequiredPartMissing => GraphRun.Build(TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes()),
            ("_rels/.rels", TestPackage.Rels()))).Warning(code),

        // The declared-encoding branch of §1.4 rather than malformed markup: the graph reads the
        // workbook only as far as its root element, so a body that will not parse is the
        // workbook model's W1004 (§4) and not this stage's.
        ParseWarnings.MalformedRequiredPart => GraphRun.Build(TestPackage.Of(
            ("[Content_Types].xml", TestPackage.ContentTypes(("/xl/workbook.xml", TestPackage.WorkbookType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", "<?xml version=\"1.0\" encoding=\"windows-1252\"?>"
                + "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"/>")))
            .Warning(code),

        // The committed fixture, not a synthetic package: PARSE/xlsb-refusal exists for exactly
        // this refusal, and a second hand-built .xlsb-shaped container here would be a copy of it.
        ParseWarnings.BinaryWorkbookRefused =>
            GraphRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.XlsbRefusal)).Warning(code),

        ParseWarnings.MalformedOptionalPart => GraphRun.Build(TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "sheet.xml")],
            ("xl/sheet.xml", TestPackage.Worksheet()),
            ("xl/_rels/sheet.xml.rels", "<Relationships><Relationship></Relationships>"))).Warning(code),

        ParseWarnings.UnknownPart => GraphRun.Build(TestPackage.WithWorkbookRels(
            [new Rel("rId1", "http://example.invalid/relationships/mystery", "mystery.xml")],
            ("xl/mystery.xml", "<any/>"))).Warning(code),

        ParseWarnings.AlternateContentSkipped => SkippedAlternateContent(),

        // §2.1's two media arms this front still reports, one part each: the committed IMG fixtures
        // carry two and three parts, and `Warning` wants exactly one. Which arm a declared format
        // falls in is MediaPartsTests' subject; what is under test here is only the severity. W4103
        // is driven with a format §2.1 does not name, because a raster is the images module's since
        // RE-1253 — and its W4101 and W4103 severities are held there, by
        // Rendlio.Images.Tests.MediaTranscodeTests, the stage that raises them.
        ParseWarnings.MetafileNotRendered =>
            WorksheetRun.Build(TestPackage.WithAnchoredMedia("xl/media/image1.emf", "image/x-emf"))
                .Warning(code),

        ParseWarnings.MediaNotRendered =>
            WorksheetRun.Build(TestPackage.WithAnchoredMedia("xl/media/image1.webp", "image/webp"))
                .Warning(code),

        _ => throw new InvalidOperationException(
            $"'{code}' is in EmittedCodes with no drive: add one rather than dropping the row."),
    };

    private static ReportWarning SkippedAlternateContent()
    {
        string xml = "<root xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\">"
            + "<mc:AlternateContent><mc:Choice Requires=\"un\" xmlns:un=\""
            + ParseFixtures.NotUnderstoodNamespace
            + "\"><dropped/></mc:Choice></mc:AlternateContent></root>";

        var report = new ReportBuilder(ParseWarnings.Messages);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");
        using XmlReader filtered = AlternateContent.CreateReader(guarded, report, "part.xml");

        while (filtered.Read())
        {
            // The filter decides during the walk; the report is what gets inspected.
        }

        return GraphRun.Seal(report).Warnings.Single(static entry =>
            string.Equals(entry.Code, ParseWarnings.AlternateContentSkipped, StringComparison.Ordinal));
    }

    /// <summary>One row of the FS's markdown table: <c>| code | severity | message | when |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*(?<code>W[0-9]{4})\s*\|\s*(?<severity>[a-z/]+)\s*\|\s*(?<message>[^|]*?)\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRow();

    /// <summary>Anything that opens a code cell, however the rest of the row is shaped.</summary>
    [GeneratedRegex(@"^\|\s*W[0-9]{4}\b", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRowStart();
}
