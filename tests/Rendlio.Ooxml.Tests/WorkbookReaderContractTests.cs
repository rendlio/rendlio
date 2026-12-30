using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The contract around <see cref="WorkbookReader.Read"/> rather than the FS rules inside it: the
/// argument guards it documents, the markup a hostile file can put where §4.6 expects text, the
/// ambient culture it must not read, and the two places where a rule of §4.1 meets a rule of
/// FS-12 §5.
/// </summary>
public sealed class WorkbookReaderContractTests
{
    [Fact]
    public void Read_rejects_null_arguments()
    {
        using var stream = new MemoryStream(
            TestPackage.WithWorkbookRels(
                [Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml")],
                ("xl/worksheets/sheet1.xml", TestPackage.Worksheet())),
            writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(GuardedRun.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);

        Should.Throw<ArgumentNullException>(() => WorkbookReader.Read(null!, graph, governor, report))
            .ParamName.ShouldBe("package");
        Should.Throw<ArgumentNullException>(() => WorkbookReader.Read(package, null!, governor, report))
            .ParamName.ShouldBe("graph");
        Should.Throw<ArgumentNullException>(() => WorkbookReader.Read(package, graph, null!, report))
            .ParamName.ShouldBe("governor");
        Should.Throw<ArgumentNullException>(() => WorkbookReader.Read(package, graph, governor, null!))
            .ParamName.ShouldBe("report");
    }

    [Fact]
    public void A_defined_name_split_across_a_child_element_is_read_rather_than_thrown()
    {
        // XmlText.Read exists because XmlReader.ReadElementContentAsString throws
        // InvalidOperationException on an element with children — an exception type FS-01 §1.4 maps
        // to nothing, which would surface as an internal error (exit 5) on markup any file can
        // supply. So what is pinned is the absence of that: the run completes, the reader carries
        // on to the sheet after it, and the text is the text nodes the element holds.
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="Split">Sheet1!<extLst/>$A$1</definedName><definedName name="After">Sheet1!$B$2</definedName></definedNames>""");

        result.Fault.ShouldBeNull();
        WorkbookModel workbook = result.Workbook.ShouldNotBeNull();

        workbook.DefinedNames.Select(static name => name.Name).ShouldBe(["Split", "After"]);
        workbook.DefinedNames[0].Text.ShouldBe("Sheet1!$A$1");
        workbook.DefinedNames[1].Areas.ShouldHaveSingleItem()
            .Range.ShouldBe(new CellRange(new CellRef(2, 2), new CellRef(2, 2)));
        result.Has(ParseWarnings.DefinedNameNotReferenceUnion).ShouldBeFalse();
    }

    [Fact]
    public void A_defined_name_in_a_CDATA_section_is_read()
    {
        // CDATA is one of the three node kinds XmlText.Read's own <returns> promises to collect,
        // and it is the one a producer can use without any of §4.6's characters needing escaping.
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="Cdata"><![CDATA[Sheet1!$C$3]]></definedName></definedNames>""");

        DefinedName name = result.Workbook.ShouldNotBeNull().DefinedNames.ShouldHaveSingleItem();
        name.Text.ShouldBe("Sheet1!$C$3");
        name.Areas.ShouldHaveSingleItem().Range
            .ShouldBe(new CellRange(new CellRef(3, 3), new CellRef(3, 3)));
    }

    [Fact]
    public void An_empty_defined_name_element_is_recorded_and_located_without_a_warning()
    {
        // The degenerate text: `<definedName name="Empty"/>` states a name and no reference at
        // all. §4.6 admits no empty production, so it fails the grammar like any other text that
        // does — and §4.6's "keeps every name" means it is on the model with empty Areas rather
        // than dropped, which is what tells a later reader that the file declared it.
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="Empty"/></definedNames>""");

        result.Fault.ShouldBeNull();

        // W1023 is the two print built-ins' since RE-1148, so `Empty` takes the occurrence and
        // nothing else — and the occurrence is where the name survives: FS-09 §2's objectId, the
        // same spelling the warning's location used to carry.
        result.Warnings.ShouldBeEmpty();
        result.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Skipped)
            .Locations
            .ShouldHaveSingleItem()
            .ObjectId
            .ShouldBe("Empty");

        DefinedName name = result.Workbook.ShouldNotBeNull().DefinedNames.ShouldHaveSingleItem();
        name.Text.ShouldBeEmpty();
        name.IsReferenceUnion.ShouldBeFalse();
        result.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("_xlnm.Print_Area", "OFFSET(S!$A$1,0,0,2,2)")]
    [InlineData("_xlnm.Print_Area", "S!#REF!")]
    [InlineData("_xlnm.Print_Titles", "OFFSET(S!$1:$1,0,0)")]
    public void An_unreadable_print_name_for_the_whole_workbook_costs_no_page_and_no_exit_code(
        string printName,
        string text)
    {
        // Measured in Excel 16.0.20625: a print area or print titles without @localSheetId apply to
        // no sheet, whether they can be read or not, and every sheet prints whole (FS-01 §4.6).
        // PrintNames.For agrees, so nothing was ignored that would have printed.
        WorkbookRunResult result = Read(
            $"""<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="{printName}">{text}</definedName></definedNames>""");

        IReadOnlyList<DefinedName> names = result.Workbook.ShouldNotBeNull().DefinedNames;
        names.ShouldHaveSingleItem().LocalSheetId.ShouldBeNull();
        PrintNames.For(names, 0).AreaUnresolved.ShouldBeFalse();
        PrintNames.For(names, 0).TitlesUnresolved.ShouldBeFalse();

        result.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Skipped).Count.ShouldBe(1);
        result.Warnings.ShouldBeEmpty();
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void An_unreadable_print_area_whose_sheet_number_cannot_be_read_is_still_unsupported()
    {
        // This one was meant for a sheet, and which one is what the file no longer says.
        WorkbookRunResult result = Read(
            """<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="_xlnm.Print_Area" localSheetId="x">OFFSET(S!$A$1,0,0,2,2)</definedName></definedNames>""");

        result.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Unsupported).Count.ShouldBe(1);
        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void A_dropped_sheet_element_is_not_counted_against_MaxSheets()
    {
        // Two rules meeting: OPEN-20 keeps a nameless entry's *position* so @localSheetId stays
        // addressable, and FS-12 §5's W8107 counts how many sheets the workbook *declares*. A
        // position that leaked into the count would fault a workbook at the cap for markup that
        // declares no sheet — a resource-limit refusal of a file that is inside the limit.
        WorkbookRunResult result = Read(
            """<sheets><sheet sheetId="1" r:id="rId1"/><sheet name="A" sheetId="2" r:id="rId1"/><sheet name="B" sheetId="3" r:id="rId1"/></sheets>""",
            ResourceLimits.Defaults with { MaxSheets = 2 });

        result.Fault.ShouldBeNull();
        result.Workbook.ShouldNotBeNull().Sheets
            .Select(static sheet => (sheet.Index, sheet.Name))
            .ShouldBe([(1, "A"), (2, "B")]);
    }

    [Fact]
    public void The_same_fixture_reads_the_same_way_under_a_hostile_culture()
    {
        // FS-00 §3 R4 and FS-01 §7: parsing is a pure function of the input bytes, and the ambient
        // culture is not an input. A library never chooses the culture it runs under, so nothing
        // this reader produces — the model, the warnings, the feature entries, the exit code — may
        // move with it.
        //
        // What this can and cannot catch, stated so it is not mistaken for more than it is: the
        // numbers the reader formats today are all non-negative ints written with the "G" format,
        // which carries no group separator under any culture, so this pass is a net for what comes
        // later (a count in a message, a measured value, a double) rather than a trap the current
        // code could spring. The parse side, which genuinely can move, is asserted directly by
        // An_out_of_space_localSheetId_is_refused_identically_under_a_hostile_culture.
        Snapshot invariant = ReadFixture();
        Snapshot hostile = InCommaDecimalCulture(ReadFixture);

        hostile.ShouldBe(invariant);
    }

    [Theory]

    // The hostile culture's negative sign. This is the discriminating case: the reader asks for
    // NumberStyles.None in the invariant culture, so it refuses this — but a plain
    // int.TryParse(value, out _) reads NumberFormatInfo.CurrentInfo with NumberStyles.Integer, and
    // would scope the name to sheet -5 on a host whose negative sign happens to be '!' while
    // refusing it everywhere else.
    [InlineData("!5")]

    // The same trap from the other side: what the invariant culture calls a negative sign.
    [InlineData("-5")]

    // NumberStyles.None admits no sign and no surrounding whitespace, in any culture.
    [InlineData("+5")]
    [InlineData(" 5")]
    public void An_out_of_space_localSheetId_is_refused_identically_under_a_hostile_culture(
        string written)
    {
        // §4.6's @localSheetId is a sheet index, and an index Rendlio reads differently on a German
        // host than on an American one is not the deterministic parse FS-01 §7 promises — it would
        // silently move a print area to another sheet. The refusal (W2010, workbook-scoped) has to
        // be the same under both, and the message has to quote the value the file wrote rather than
        // a reformatting of it.
        string body =
            $"""<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets><definedNames><definedName name="N" localSheetId="{written}">S!$A$1</definedName></definedNames>""";

        ReportWarning Warn() => Read(body).Warning(ParseWarnings.UnknownEnumValue);

        ReportWarning invariant = Warn();
        ReportWarning hostile = InCommaDecimalCulture(Warn);

        invariant.Message
            .ShouldBe($"Unknown enum value '{written}' on definedName/@localSheetId; default used.");
        hostile.Message.ShouldBe(invariant.Message);
        hostile.Location?.ObjectId.ShouldBe(invariant.Location?.ObjectId);

        InCommaDecimalCulture(() => Read(body)).Workbook.ShouldNotBeNull()
            .DefinedNames.ShouldHaveSingleItem().LocalSheetId.ShouldBeNull();
    }

    /// <summary>
    /// Everything one read of a fixture lets a culture-sensitive path reach: the model as flat
    /// values, and every report line the run produced.
    /// </summary>
    /// <param name="Sheets">Each sheet's index, name, kind and visibility.</param>
    /// <param name="Names">Each defined name's name, scope, text and parsed areas.</param>
    /// <param name="Warnings">Each warning's code, message and location.</param>
    /// <param name="Features">Each feature entry's id, status, count and locations.</param>
    /// <param name="ExitCode">The run's exit code.</param>
    private sealed record Snapshot(
        string Sheets,
        string Names,
        string Warnings,
        string Features,
        int ExitCode);

    private static Snapshot ReadFixture()
    {
        WorkbookRunResult result =
            WorkbookRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DefinedNamesPrint));
        WorkbookModel workbook = result.Workbook.ShouldNotBeNull();

        return new Snapshot(
            Join(workbook.Sheets.Select(static sheet =>
                $"{sheet.Index}|{sheet.Name}|{sheet.Kind}|{sheet.Visibility}")),
            Join(workbook.DefinedNames.Select(static name =>
                $"{name.Name}|{name.LocalSheetId}|{name.Text}|" + Join(name.Areas.Select(static area =>
                    $"{area.Sheet};{area.Kind};{area.Range.From.Row1};{area.Range.From.Col1};{area.Range.To.Row1};{area.Range.To.Col1}")))),
            Join(result.Warnings.Select(static warning =>
                $"{warning.Code}|{warning.Message}|{warning.Location?.Sheet}|{warning.Location?.ObjectId}")),
            Join(result.Features.Select(static entry =>
                $"{entry.Id}|{entry.Status}|{entry.Count}|" + Join(entry.Locations.Select(static location =>
                    $"{location.Sheet};{location.ObjectId}")))),
            result.ExitCode);
    }

    private static string Join(IEnumerable<string> parts) => string.Join(" / ", parts);

    /// <summary>
    /// Reads a workbook whose body is <paramref name="body"/>, behind a single worksheet
    /// relationship (<c>rId1</c>) that every <c>sheet</c> entry may point at.
    /// </summary>
    /// <param name="body">The children of the <c>workbook</c> element.</param>
    /// <param name="limits">Limits for the run; the FS-12 §5 defaults when omitted.</param>
    /// <returns>The outcome.</returns>
    private static WorkbookRunResult Read(string body, ResourceLimits? limits = null) =>
        WorkbookRun.Build(
            TestPackage.WithWorkbookBody(
                body,
                [Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml")],
                ("xl/worksheets/sheet1.xml", TestPackage.Worksheet())),
            limits);

    /// <summary>
    /// Runs <paramref name="body"/> under a culture that separates decimals with a comma and
    /// groups with a dot, then restores the ambient one.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run.</param>
    /// <returns>The body's result.</returns>
    /// <remarks>
    /// The repo builds with <c>InvariantGlobalization=true</c> (Directory.Build.props), so this
    /// host cannot construct <c>de-DE</c>; a clone of the invariant culture carrying the separators
    /// that matter is hostile in exactly the way a German host is and needs no ICU data. Same
    /// technique and same reasoning as <c>Rendlio.Engine.Tests.OutputCultureInvarianceTests</c>.
    /// </remarks>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            CultureInfo.CurrentCulture = culture;

            // Self-checks: if the culture ever stops being hostile these tests become no-ops. The
            // second is the trap the localSheetId theory is built on — a parse that reads the
            // ambient culture takes '!' for a minus sign here and nowhere else — so it is proven
            // rather than asserted about.
            1048576.5.ToString("N1", CultureInfo.CurrentCulture).ShouldBe("1.048.576,5");
            int.TryParse("!5", out int negated).ShouldBeTrue();
            negated.ShouldBe(-5);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
