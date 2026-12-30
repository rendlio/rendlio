using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The seams FS-01 §5's readers leave for the callers that do not exist yet — where the
/// <see cref="XmlReader"/> is left, what a nested string does to the streaming pass, and how the
/// text of a <c>t</c> is joined before it is decoded — plus the argument contracts both readers
/// publish. The element semantics live in <see cref="RichTextReaderTests"/> and the part-level
/// pass in <see cref="SharedStringReaderTests"/>; nothing here repeats either.
/// </summary>
public sealed class RichTextBoundaryTests
{
    private const string InlineElement = "is";
    private const string StringElement = "si";

    private static ResolvedTheme Theme { get; } =
        new(new Rgba?[ResolvedTheme.SlotCount], "Cambria", "Calibri");

    [Fact]
    public void Every_inline_string_in_a_sheet_is_reached_by_a_caller_that_only_calls_Read()
    {
        // The boundary this WI stops at: §4.3's value reader will drive the same XmlReader, hit a
        // c/@t="inlineStr", hand the reader to RichTextReader.Read and carry on with its own loop.
        // That only works if Read consumes the `is` EXACTLY — one node too few and the loop
        // re-enters the element it just read, one too many and the next cell's `is` is swallowed.
        // Three cells, and the middle one carries a sibling after its `is` so over-consumption
        // cannot hide behind a cell boundary.
        var report = new ReportBuilder(GuardedRun.Messages);
        List<RichText> texts = ReadInlineCells(
            """
            <row r="1">
              <c r="A1" t="inlineStr"><is><t>first</t></is></c>
              <c r="B1" t="inlineStr"><is><r><t>sec</t></r><r><t>ond</t></r></is><extLst/></c>
              <c r="C1" t="inlineStr"><is><t>third</t></is></c>
            </row>
            """,
            report);

        texts.Count.ShouldBe(3);
        texts[0].Runs.Select(run => run.Text).ShouldBe(["first"]);
        texts[1].Runs.Select(run => run.Text).ShouldBe(["sec", "ond"]);
        texts[2].Runs.Select(run => run.Text).ShouldBe(["third"]);

        // One occurrence per cell that carried its own text, which is what F-PARSE-inline-strings
        // counts — and a count of three is only reachable if all three were read.
        Build(report).Features
            .Single(entry => string.Equals(entry.Id, Features.F_PARSE_InlineStrings, StringComparison.Ordinal))
            .Count.ShouldBe(3);
    }

    [Theory]
    [InlineData("""<is><t>a</t></is>""", InlineElement)]
    [InlineData("""<is><r><rPr><b/></rPr><t>a</t></r></is>""", InlineElement)]
    [InlineData("""<is></is>""", InlineElement)]
    [InlineData("""<si><t>a</t><rPh sb="0" eb="1"><t>guide</t></rPh></si>""", StringElement)]
    public void A_string_that_was_written_open_leaves_the_reader_on_its_end_tag(string element, string localName)
    {
        // Read's own documented postcondition, asserted directly rather than through a caller that
        // happens to survive a violation. The nodes AFTER the string are the part a caller sees.
        (XmlNodeType type, string name, bool empty) = ReadAndReport(element, localName);

        type.ShouldBe(XmlNodeType.EndElement);
        name.ShouldBe(localName);
        empty.ShouldBeFalse();
    }

    [Theory]
    [InlineData("""<is/>""", InlineElement)]
    [InlineData("""<si/>""", StringElement)]
    public void A_self_closing_string_is_not_advanced_past(string element, string localName)
    {
        // The other half, and the asymmetry a refactor is most likely to "tidy away": an empty
        // element has no end tag to stop on, so Read returns with the reader still ON it. That is
        // the SAME contract from the caller's side — its next Read() lands on the next sibling —
        // and a reader that advanced here to make the two look alike would skip that sibling.
        (XmlNodeType type, string name, bool empty) = ReadAndReport(element, localName);

        type.ShouldBe(XmlNodeType.Element);
        name.ShouldBe(localName);
        empty.ShouldBeTrue();
    }

    [Fact]
    public void A_sibling_after_a_string_is_still_the_callers_next_node()
    {
        // The postcondition restated as the property that actually matters, for both spellings.
        NextElementAfter("""<is><t>a</t></is><f>SUM(A1)</f>""", InlineElement).ShouldBe("f");
        NextElementAfter("""<is/><f>SUM(A1)</f>""", InlineElement).ShouldBe("f");
        NextElementAfter("""<si><t>a</t></si><si><t>b</t></si>""", StringElement).ShouldBe(StringElement);
    }

    [Fact]
    public void A_string_nested_inside_another_is_consumed_by_the_outer_read_and_never_counted_twice()
    {
        // SharedStringReader matches `si` at ANY depth, which is only safe because
        // RichTextReader.Read consumes each one whole. The claim is in the reader's remarks; this
        // is the markup that falsifies it. A depth-blind pass would report two entries here, and
        // a depth-blind text walk would fold "inner" into the first one.
        RichTextRunResult result = RichTextRun.Build(
            Package("""<si><t>outer</t><si><t>inner</t></si></si>"""));

        result.Fault.ShouldBeNull();
        result.Strings.Count.ShouldBe(1);
        result.Runs(0).ShouldBe(["outer"]);
    }

    [Fact]
    public void The_text_of_an_element_is_joined_before_the_escape_grammar_runs_over_it()
    {
        // XmlReader hands a t's characters over in as many nodes as it likes: a comment or a CDATA
        // section each end one text node and start another. §5's escape is a property of the
        // ELEMENT's text, so the join has to come first — decoding node by node would leave an
        // escape that straddles a boundary undecoded, and a producer that emitted one would
        // silently ship `_x0041_` into the rendered cell.
        Read("<si><t>a<!--split-->b</t></si>").ShouldBe(["ab"]);
        Read("<si><t>_x00<!--split-->41_</t></si>").ShouldBe(["A"]);
        Read("<si><t>a<![CDATA[_x0042_]]>c</t></si>").ShouldBe(["aBc"]);
        Read("<si><t>_x00<![CDATA[42_]]></t></si>").ShouldBe(["B"]);

        // And a character reference is resolved by the XML layer before the escape layer sees it,
        // so the two do not compose into a second decoding pass: &#95; IS an underscore, and the
        // seven characters it opens are then a real escape.
        Read("<si><t>&#95;x0043_</t></si>").ShouldBe(["C"]);
        Read("<si><t>a&amp;b</t></si>").ShouldBe(["a&b"]);
    }

    [Fact]
    public void A_run_whose_properties_follow_its_text_is_read_the_same_way()
    {
        // CT_RElt declares rPr first. A file that writes it last is malformed rather than
        // meaningful, and the reader's switch does not depend on the order — pinned because the
        // obvious "read rPr, then read t" rewrite does, and would drop the properties silently.
        RichText text = ReadOne("""<si><r><t>x</t><rPr><b/><sz val="12"/></rPr></r></si>""");

        RichRun run = text.Runs.ShouldHaveSingleItem();
        run.Text.ShouldBe("x");
        run.Props.ShouldNotBeNull().Bold.ShouldBe(true);
        run.Props.SizePt.ShouldBe(12d);
    }

    [Theory]
    [InlineData("""<u val=""/>""", "rPr/u/@val")]
    [InlineData("""<vertAlign val=""/>""", "rPr/vertAlign/@val")]
    [InlineData("""<scheme val=""/>""", "rPr/scheme/@val")]
    [InlineData("""<b val=""/>""", "rPr/b/@val")]
    public void An_empty_attribute_value_is_outside_the_enumeration_rather_than_absent_from_it(
        string markup,
        string attribute)
    {
        // `val=""` is a STATED value, and no enumeration in §5 contains it — so it takes OPEN-19's
        // reading (W2010 plus the attribute's documented fallback) rather than the silent
        // inherit an ABSENT @val earns. The two routes reach different places on purpose, and a
        // reader that folded `""` into its null case would lose the warning for all four.
        var report = new ReportBuilder(GuardedRun.Messages);
        ReadOne($"<si><r><rPr>{markup}</rPr><t>x</t></r></si>", report);

        ReportWarning warning = Build(report).Warnings
            .Where(entry => string.Equals(entry.Code, ParseWarnings.UnknownEnumValue, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        warning.Message.ShouldContain(attribute);
    }

    [Fact]
    public void An_empty_underline_and_vertAlign_value_still_land_on_their_own_fallbacks()
    {
        // The fallbacks the warning above accompanies, which are not the same for the two: §5
        // gives an unknown u/@val Single, and §6.8 gives an unknown enum elsewhere "dropped".
        RunProperties underline = ReadOne("""<si><r><rPr><u val=""/></rPr><t>x</t></r></si>""")
            .Runs[0].Props.ShouldNotBeNull();
        underline.Underline.ShouldBe(UnderlineKind.Single);

        ReadOne("""<si><r><rPr><vertAlign val=""/></rPr><t>x</t></r></si>""")
            .Runs[0].Props.ShouldNotBeNull().VertAlign.ShouldBe(VertAlignKind.Baseline);
    }

    [Theory]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1e400")]
    [InlineData("-1e400")]
    public void A_size_that_parses_to_an_infinity_is_dropped_and_W2010(string value)
    {
        // Since .NET Core 3.0 double.TryParse SUCCEEDS on both spellings of an infinity — the
        // symbol, and a literal that overflows the type — so the parse alone admits them and only
        // the IsFinite guard keeps them out. Without it the model would carry a font size of
        // infinity into layout, which is a worse failure than the one W2010 reports.
        var report = new ReportBuilder(GuardedRun.Messages);
        RichText text = ReadOne($"""<si><r><rPr><sz val="{value}"/></rPr><t>x</t></r></si>""", report);

        text.Runs[0].Props.ShouldNotBeNull().SizePt.ShouldBeNull();
        Build(report).Warnings
            .ShouldHaveSingleItem()
            .Message.ShouldContain("rPr/sz/@val");
    }

    [Fact]
    public void A_member_a_malformed_child_could_not_set_stays_open_to_a_later_one()
    {
        // The other half of "each member takes its first STATED value". A repeat whose first
        // spelling set the member is closed (RichTextReaderTests pins that); a repeat whose first
        // spelling set nothing is not, which reads more of the file rather than less.
        RunProperties reopened = ReadOne(
                """<si><r><rPr><rFont val=""/><rFont val="Consolas"/></rPr><t>x</t></r></si>""")
            .Runs[0].Props.ShouldNotBeNull();
        reopened.FontName.ShouldBe("Consolas");

        // Same rule through the other route into "stated nothing": an attribute that was refused.
        RunProperties afterRefusal = ReadOne(
                """<si><r><rPr><sz val="0"/><sz val="9"/></rPr><t>x</t></r></si>""")
            .Runs[0].Props.ShouldNotBeNull();
        afterRefusal.SizePt.ShouldBe(9d);
    }

    [Fact]
    public void Read_refuses_a_null_location_factory()
    {
        // The second of Read's two null checks. Its own case because the factory is called
        // lazily — a reader that only dereferenced it when there was something to report would
        // pass a null through every silent string in a two-million-entry table and fail on the
        // first one that warned.
        byte[] bytes = Encoding.UTF8.GetBytes(
            $"""<?xml version="1.0" encoding="UTF-8"?><si xmlns="{OoxmlNamespaces.SpreadsheetMl}"><t>a</t></si>""");

        using var stream = new MemoryStream(bytes, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader reader = GuardedXml.CreateReader(stream, governor, "xl/sharedStrings.xml");
        reader.Read();

        var strings = new RichTextReader(new ReportBuilder(GuardedRun.Messages), null, IndexedPalette.Default);
        Should.Throw<ArgumentNullException>(() => strings.Read(reader, null!));
    }

    [Fact]
    public void The_shared_string_pass_refuses_null_arguments()
    {
        // Five parameters on a public static entry point, and its XML doc promises this for all
        // of them. Checked before the part is located, so the assertion holds on a workbook that
        // has no shared-string table at all.
        byte[] container = TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml")],
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()));

        using var stream = new MemoryStream(container, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);

        var report = new ReportBuilder(GuardedRun.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);
        var strings = new RichTextReader(report, null, IndexedPalette.Default);

        Should.Throw<ArgumentNullException>(() =>
            SharedStringReader.Read(null!, graph, governor, report, strings));
        Should.Throw<ArgumentNullException>(() =>
            SharedStringReader.Read(package, null!, governor, report, strings));
        Should.Throw<ArgumentNullException>(() =>
            SharedStringReader.Read(package, graph, null!, report, strings));
        Should.Throw<ArgumentNullException>(() =>
            SharedStringReader.Read(package, graph, governor, null!, strings));
        Should.Throw<ArgumentNullException>(() =>
            SharedStringReader.Read(package, graph, governor, report, null!));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_fixture_reads_the_same_on_every_host_culture(string culture)
    {
        // FS-01 §7: the ambient culture is not an input. de-DE is already pinned by
        // RichTextFixtureTests because it moves NUMBERS; the two added here move STRINGS and
        // digits, which is what §5's readers are mostly made of. tr-TR maps `i` to `İ`, so any
        // culture-sensitive comparison of the rPr children `i`, `italic`, `single` or `minor`
        // resolves differently there; ar-SA can select Arabic-Indic digits, which a report path
        // formatting `sst/si[n]` through the current culture would emit.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Probe(culture);

            RichTextRunResult result = RichTextRun.BuildFile(
                RepoPaths.FixtureInput(ParseFixtures.RichTextEscapes));

            // Every decoded run of every entry, byte for byte.
            for (int index = 0; index < ParseFixtures.RichTextStrings.Count; index++)
            {
                result.Runs(index).ShouldBe(
                    ParseFixtures.RichTextStrings[index].ExpectedRuns,
                    ParseFixtures.RichTextStrings[index].Name);
            }

            // The three members whose reads are the culture-sensitive ones: a double, a typeface
            // matched by ordinal comparison, and an enumeration token.
            RunProperties rich = result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextRuns)]
                .Runs[0].Props.ShouldNotBeNull();
            rich.SizePt.ShouldBe(ParseFixtures.RichTextRunSizePt);
            rich.Italic.ShouldBe(true);
            rich.Underline.ShouldBe(UnderlineKind.Double);

            result.Strings[ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextScheme)]
                .Runs[0].Props.ShouldNotBeNull()
                .FontName.ShouldBe(ParseFixtures.RichTextMinorLatin);

            // The one warning the fixture raises, and the ASCII digits its location is spelled in.
            int entry = ParseFixtures.RichTextIndexOf(ParseFixtures.RichTextUnknownUnderline) + 1;
            result.Warning(ParseWarnings.UnknownEnumValue)
                .Location.ShouldNotBeNull()
                .ObjectId.ShouldBe(string.Format(CultureInfo.InvariantCulture, "sst/si[{0}]", entry));

            result.Count(ParseWarnings.LegacyRunPropertiesIgnored).ShouldBe(1);
            result.ExitCode.ShouldBe(1);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Fails when <paramref name="culture"/> carries invariant data, which would make every
    /// assertion under it a no-op. The name alone does not prove it — a fallback culture still
    /// reports the name it was asked for.
    /// </summary>
    private static void Probe(string culture)
    {
        switch (culture)
        {
            case "tr-TR":
                "i".ToUpper(CultureInfo.CurrentCulture).ShouldBe("İ");
                break;

            case "ar-SA":
                CultureInfo.CurrentCulture.NumberFormat.NativeDigits[1].ShouldBe("١");
                break;

            default:
                14.5.ToString("N1", CultureInfo.CurrentCulture).ShouldBe("14,5");
                break;
        }
    }

    /// <summary>Reads every inline string a sheet's <c>sheetData</c> holds, the way §4.3 will.</summary>
    private static List<RichText> ReadInlineCells(string sheetData, ReportBuilder report)
    {
        var texts = new List<RichText>();
        Drive(
            $"""<worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}"><sheetData>{sheetData}</sheetData></worksheet>""",
            InlineElement,
            report,
            (strings, reader) =>
            {
                texts.Add(strings.Read(reader, static () => ReportLocation.ForCell(null, "A1")));
                return true;
            });

        return texts;
    }

    /// <summary>Where the reader sits once one string has been read.</summary>
    private static (XmlNodeType Type, string LocalName, bool Empty) ReadAndReport(
        string element,
        string localName)
    {
        (XmlNodeType, string, bool) position = default;
        Drive(
            Wrap(element),
            localName,
            new ReportBuilder(GuardedRun.Messages),
            (strings, reader) =>
            {
                strings.Read(reader, static () => ReportLocation.ForObject(null, "sst/si[1]"));
                position = (reader.NodeType, reader.LocalName, reader.IsEmptyElement);
                return false;
            });

        return position;
    }

    /// <summary>The local name of the first element the caller reaches after one string.</summary>
    private static string NextElementAfter(string body, string localName)
    {
        string next = string.Empty;
        Drive(
            Wrap(body),
            localName,
            new ReportBuilder(GuardedRun.Messages),
            (strings, reader) =>
            {
                strings.Read(reader, static () => ReportLocation.ForObject(null, "sst/si[1]"));

                while (reader.Read())
                {
                    if (reader.NodeType == XmlNodeType.Element)
                    {
                        next = reader.LocalName;
                        break;
                    }
                }

                return false;
            });

        return next;
    }

    /// <summary>The decoded text of every run of the first <c>si</c> in <paramref name="element"/>.</summary>
    private static IReadOnlyList<string> Read(string element) =>
        [.. ReadOne(element).Runs.Select(run => run.Text)];

    /// <summary>The first <c>si</c> of <paramref name="element"/>, read with a theme in place.</summary>
    private static RichText ReadOne(string element, ReportBuilder? report = null)
    {
        RichText text = RichText.Empty;
        Drive(
            Wrap(element),
            StringElement,
            report ?? new ReportBuilder(GuardedRun.Messages),
            (strings, reader) =>
            {
                text = strings.Read(reader, static () => ReportLocation.ForObject(null, "sst/si[1]"));
                return false;
            });

        return text;
    }

    /// <summary>
    /// Streams <paramref name="xml"/> through a guarded reader and invokes <paramref name="onHit"/>
    /// on every element named <paramref name="localName"/>, stopping when it returns false.
    /// </summary>
    private static void Drive(
        string xml,
        string localName,
        ReportBuilder report,
        Func<RichTextReader, XmlReader, bool> onHit)
    {
        byte[] bytes = Encoding.UTF8.GetBytes($"""<?xml version="1.0" encoding="UTF-8"?>{xml}""");

        using var stream = new MemoryStream(bytes, writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader reader = GuardedXml.CreateReader(stream, governor, "xl/worksheets/sheet1.xml");

        var strings = new RichTextReader(report, Theme, IndexedPalette.Default);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
                && !onHit(strings, reader))
            {
                return;
            }
        }
    }

    private static string Wrap(string body) =>
        $"""<root xmlns="{OoxmlNamespaces.SpreadsheetMl}">{body}</root>""";

    private static byte[] Package(string entries) => TestPackage.WithWorkbookRels(
        [
            Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
            Rel.Office("rId2", "sharedStrings", "sharedStrings.xml"),
        ],
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
        (
            "xl/sharedStrings.xml",
            $"""<?xml version="1.0" encoding="UTF-8"?><sst xmlns="{OoxmlNamespaces.SpreadsheetMl}">{entries}</sst>"""));

    private static CompatibilityReport Build(ReportBuilder report) => report.Build(
        GuardedRun.Envelope([], TerminalCondition.None) with { Mode = ReportMode.Diagnose });
}
