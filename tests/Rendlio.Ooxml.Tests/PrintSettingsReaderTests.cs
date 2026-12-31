using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.10's carrier at the edges <c>spec/fixtures/PARSE/print-settings</c> does not reach:
/// attribute values outside their schema type, elements written twice, and markup this module does
/// not read placed inside one of the six.
/// </summary>
public sealed class PrintSettingsReaderTests
{
    [Theory]
    [InlineData("""<pageSetup scale="abc"/>""", "pageSetup/@scale")]
    [InlineData("""<pageSetup blackAndWhite="True"/>""", "pageSetup/@blackAndWhite")]
    [InlineData("""<pageMargins left="wide"/>""", "pageMargins/@left")]
    [InlineData("""<printOptions gridLines="yes"/>""", "printOptions/@gridLines")]
    [InlineData("""<headerFooter scaleWithDoc="TRUE"/>""", "headerFooter/@scaleWithDoc")]
    [InlineData("""<rowBreaks><brk id="-1"/></rowBreaks>""", "rowBreaks/brk/@id")]
    public void A_value_outside_its_schema_type_is_W2010_and_the_member_stays_null(string body, string attribute)
    {
        // FS-01 OPEN-19's established reading: W2010 with the attribute's schema default, located at
        // the sheet that carried it. Null rather than a substituted number, because §4.10 rule 2
        // makes FS-03 the owner of every default — including the two that are `true`
        // (@scaleWithDoc, @alignWithMargins, FS-03 §11.4), which a false-on-malformed reader would
        // silently invert. `True` and `TRUE` are not `xsd:boolean`: its lexical space is
        // case-sensitive (XML Schema Part 2 §3.2.2).
        WorksheetRunResult run = Run(body);

        ReportWarning warning = run.Warning(ParseWarnings.UnknownEnumValue);
        warning.Message.ShouldContain(attribute);
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe("Sheet1");

        // The member the row's attribute maps to, named by the attribute itself — the mapping §4.10
        // documents, so `Member` is that table rather than test plumbing. Asserted per row and not
        // through a flattened carrier: every member here is a nullable value type, so no rendering
        // of the record could ever contain the raw text, and an assertion phrased that way would
        // pass just as happily against a reader that substituted the schema default.
        Member(run.Only.Sheet.Print.ShouldNotBeNull(), attribute).ShouldBeNull();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void An_enumerated_attribute_outside_FS_03s_value_set_is_carried_verbatim()
    {
        // §4.10: the four enumerated attributes are strings, so FS-03 §5.1/§5.2/§5.5 can report
        // what it does not recognise. Mapping them onto enums here would mean inventing an answer
        // for a value FS-03 owns — and it would mean this module reporting a page-setup deviation,
        // which is the duplicate-code failure the warning tables refuse.
        PrintSettings print = Run("""<pageSetup orientation="sideways" errors="sometimes"/>""")
            .Only.Sheet.Print.ShouldNotBeNull();

        print.PageSetup.ShouldNotBeNull().Orientation.ShouldBe("sideways");
        print.PageSetup.Errors.ShouldBe("sometimes");
    }

    [Fact]
    public void An_enumerated_attribute_written_empty_is_carried_as_empty_and_not_as_absent()
    {
        // Verbatim means verbatim: an empty attribute value is a statement the file made, and it is
        // FS-03's to interpret.
        Run("""<pageSetup orientation=""/>""").Only.Sheet.Print
            .ShouldNotBeNull().PageSetup.ShouldNotBeNull().Orientation.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("-0.5", -0.5)]
    [InlineData("1e3", 1000.0)]
    [InlineData("0.7000000000000001", 0.7000000000000001)]
    public void A_margin_no_page_could_use_is_still_carried_unchanged(string stated, double expected)
    {
        // §4.10 rule 1, on the one member that is a number a later reader would be tempted to
        // sanity-check: "no unit conversion, no clamping". A negative margin and one 1 000 inches
        // wide are both statements the file made, and FS-03 §5.4 owns what a page does with them —
        // a clamp here would be a deviation this module cannot report (there is no code for it) and
        // FS-03 cannot see. The exponent row is `xsd:double`'s lexical space, which the schema type
        // admits whether or not a producer writes it, and the third is the full round-trip of a
        // double: a carrier that re-formatted the value would lose the last digit.
        WorksheetRunResult run = Run($"""<pageMargins left="{stated}"/>""");

        run.Only.Sheet.Print.ShouldNotBeNull().PageMargins.ShouldNotBeNull().Left.ShouldBe(expected);
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_second_pageSetup_wins()
    {
        // The schema admits one. FS-01 states no rule for a file that writes two, so the later
        // element wins — the reading §4.1's cell ordering already takes for two `c` elements in one
        // column (OPEN-23 (d)) — rather than the two being merged attribute by attribute, which
        // would build a page setup no element in the file states.
        PageSetup setup = Run("""<pageSetup paperSize="9" scale="50"/><pageSetup paperSize="1"/>""")
            .Only.Sheet.Print.ShouldNotBeNull().PageSetup.ShouldNotBeNull();

        setup.PaperSize.ShouldBe(1);
        setup.Scale.ShouldBeNull();
    }

    [Fact]
    public void A_second_rowBreaks_accumulates()
    {
        // The exception to the rule above, and why: `rowBreaks` holds a list, a second element
        // contradicts nothing in the first, and replacing would drop breaks the file states.
        Run("""<rowBreaks><brk id="1" man="1"/></rowBreaks><rowBreaks><brk id="2" man="1"/></rowBreaks>""")
            .Only.Sheet.Print.ShouldNotBeNull().RowBreaks
            .Select(static brk => brk.Id)
            .ShouldBe([1, 2]);
    }

    [Fact]
    public void A_brk_written_inside_foreign_markup_is_not_claimed()
    {
        // §2.3 again (OPEN-23 (f)): a wrapper this module does not read is consumed whole, so a
        // `brk` one level inside it never becomes one of the sheet's breaks.
        Run("""<colBreaks><foo:ext><brk id="3" man="1"/></foo:ext></colBreaks>""")
            .Only.Sheet.Print.ShouldNotBeNull().ColumnBreaks.ShouldBeEmpty();
    }

    [Fact]
    public void A_header_element_written_inside_foreign_markup_is_not_claimed()
    {
        HeaderFooter headerFooter = Run("""<headerFooter><foo:ext><oddHeader>&amp;Cnope</oddHeader></foo:ext></headerFooter>""")
            .Only.Sheet.Print.ShouldNotBeNull().HeaderFooter.ShouldNotBeNull();

        headerFooter.OddHeader.ShouldBeNull();
    }

    [Fact]
    public void A_header_string_split_across_nodes_comes_back_whole()
    {
        // The strings pass through XmlText.Read, which concatenates text, CDATA and significant
        // whitespace — so a producer that split a header across a CDATA section does not lose half
        // of it, and FS-03 §11.1's tokenizer sees one string.
        Run("<headerFooter><oddHeader>&amp;L<![CDATA[left]]> and more</oddHeader></headerFooter>")
            .Only.Sheet.Print.ShouldNotBeNull().HeaderFooter.ShouldNotBeNull()
            .OddHeader.ShouldBe("&Lleft and more");
    }

    [Theory]
    [InlineData("<oddHeader>&amp;C x  y </oddHeader>", "&C x  y")]
    [InlineData("<oddHeader>  x&amp;R\n</oddHeader>", "x&R")]
    [InlineData("""<oddHeader xml:space="preserve"> &amp;C x </oddHeader>""", " &C x ")]
    [InlineData("""<oddHeader xml:space="preserve">   </oddHeader>""", "   ")]
    [InlineData("<oddHeader>   </oddHeader>", "")]
    public void Blanks_at_the_ends_of_a_header_string_count_only_where_the_file_says_so(string element, string expected)
    {
        // As Excel reads them (measured 2026-12-30): the blanks inside a string are content always, those
        // around it only under `xml:space="preserve"`, which Excel writes itself when there are any.
        Run($"<headerFooter>{element}</headerFooter>")
            .Only.Sheet.Print.ShouldNotBeNull().HeaderFooter.ShouldNotBeNull()
            .OddHeader.ShouldBe(expected);
    }

    [Fact]
    public void The_escapes_of_every_header_and_footer_string_are_read_as_those_of_a_cell()
    {
        // As Excel reads them (measured 2026-12-31): _xHHHH_ is a character, in small letters too, _x005F_
        // guards an underscore, and what is no whole escape is text.
        HeaderFooter read = Run(
                "<headerFooter><oddHeader>a_x000D_b</oddHeader><oddFooter>a_x000d_b</oddFooter>"
                + "<evenHeader>8/12_x005F_x000D_</evenHeader><evenFooter>a_x0041_b</evenFooter>"
                + "<firstHeader>a_x00D_ _x000D b</firstHeader><firstFooter>a_x000A_b</firstFooter></headerFooter>")
            .Only.Sheet.Print.ShouldNotBeNull().HeaderFooter.ShouldNotBeNull();

        read.OddHeader.ShouldBe("a\rb");
        read.OddFooter.ShouldBe("a\rb");
        read.EvenHeader.ShouldBe("8/12_x000D_");
        read.EvenFooter.ShouldBe("aAb");
        read.FirstHeader.ShouldBe("a_x00D_ _x000D b");
        read.FirstFooter.ShouldBe("a\nb");
    }

    [Theory]
    [InlineData("oddHeader")]
    [InlineData("oddFooter")]
    [InlineData("evenHeader")]
    [InlineData("evenFooter")]
    [InlineData("firstHeader")]
    [InlineData("firstFooter")]
    public void A_header_or_footer_is_as_long_as_the_characters_its_escapes_stand_for(string element)
    {
        // 35,000 characters in the file, more than one string may have (FS-12 §4 item 3).
        string written = string.Concat(Enumerable.Repeat("_x0041_", 5_000));

        HeaderFooter read = Run($"<headerFooter><{element}>{written}</{element}></headerFooter>")
            .Only.Sheet.Print.ShouldNotBeNull().HeaderFooter.ShouldNotBeNull();

        string? text = element switch
        {
            "oddHeader" => read.OddHeader,
            "oddFooter" => read.OddFooter,
            "evenHeader" => read.EvenHeader,
            "evenFooter" => read.EvenFooter,
            "firstHeader" => read.FirstHeader,
            _ => read.FirstFooter,
        };
        text.ShouldBe(new string('A', 5_000));
    }

    [Fact]
    public void An_element_carrying_nothing_still_makes_the_carrier_exist()
    {
        // §4.10: null means the sheet said nothing about printing. A bare `<printOptions/>` is
        // something it said, so the carrier exists and the element is present with every member
        // null — which is what lets FS-03 tell "the file states no centering" from "the file states
        // no printOptions" if it ever needs to.
        PrintSettings print = Run("<printOptions/>").Only.Sheet.Print.ShouldNotBeNull();

        print.PrintOptions.ShouldBe(new PrintOptions(null, null, null, null));
        print.PageSetup.ShouldBeNull();
        print.FitToPage.ShouldBeNull();
    }

    [Fact]
    public void The_print_elements_are_read_wherever_the_schema_puts_them_relative_to_each_other()
    {
        // §3's list is document order, and a producer writes it that way — but the reader must not
        // depend on it, because each element arrives through its own dispatch. Reversed here, which
        // no schema-valid file does, precisely so the assembly cannot be reading positionally.
        PrintSettings print = Run(
                """<colBreaks><brk id="1" man="1"/></colBreaks><headerFooter><oddHeader>&amp;Ch</oddHeader></headerFooter>"""
                + """<pageSetup paperSize="9"/><pageMargins left="1"/><printOptions gridLines="1"/>""")
            .Only.Sheet.Print.ShouldNotBeNull();

        print.ColumnBreaks.Count.ShouldBe(1);
        print.HeaderFooter.ShouldNotBeNull().OddHeader.ShouldBe("&Ch");
        print.PageSetup.ShouldNotBeNull().PaperSize.ShouldBe(9);
        print.PageMargins.ShouldNotBeNull().Left.ShouldBe(1);
        print.PrintOptions.ShouldNotBeNull().Gridlines.ShouldBe(true);
    }

    [Fact]
    public void A_print_element_written_where_FS_01_does_not_place_it_is_not_read()
    {
        // §3's list names the `worksheet` element's own children. A `pageSetup` inside `sheetPr` is
        // markup the pass consumes whole (OPEN-23 (f)), so it cannot set the sheet's page setup —
        // and the sheet ends up with no carrier at all, because nothing it stated was in the right
        // place.
        Run("""<sheetPr><pageSetup paperSize="9"/></sheetPr>""", before: true)
            .Only.Sheet.Print.ShouldBeNull();
    }

    [Theory]
    [InlineData("""<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>""", true)]
    [InlineData("<sheetPr><pageSetUpPr/></sheetPr>", false)]
    public void A_sheet_stating_only_the_pageSetUpPr_flag_still_carries_the_record(string body, bool expected)
    {
        // The boundary of §4.10's null rule from the other side. `PrintSettingsFixtureTests` covers
        // the two ends — a sheet stating nothing carries no record, a sheet stating the flag *and*
        // print elements carries one — and this covers the middle: the flag alone is a statement,
        // and it arrives on `PrintSettings` because §4.1 has no other member for it. A reader that
        // asked only whether one of the six elements had been seen would answer null here and lose
        // the one attribute FS-03 §5.3 step 1 branches its whole fit-versus-scale rule on.
        PrintSettings print = Run(body, before: true).Only.Sheet.Print.ShouldNotBeNull();

        print.FitToPage.ShouldBe(expected);
        print.PageSetup.ShouldBeNull();
        print.PrintOptions.ShouldBeNull();
        print.PageMargins.ShouldBeNull();
        print.HeaderFooter.ShouldBeNull();
        print.RowBreaks.ShouldBeEmpty();
        print.ColumnBreaks.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""<printOptions gridLines="1"/><printOptions headings="1"/>""", "printOptions")]
    [InlineData("""<pageMargins left="1"/><pageMargins right="1"/>""", "pageMargins")]
    [InlineData(
        """<headerFooter scaleWithDoc="1"><oddHeader>&amp;Cone</oddHeader></headerFooter><headerFooter><oddFooter>&amp;Ctwo</oddFooter></headerFooter>""",
        "headerFooter")]
    public void A_second_singleton_element_replaces_the_first_rather_than_merging_with_it(
        string body,
        string element)
    {
        // `A_second_pageSetup_wins` states the rule; this states that it is the *same* rule for
        // every element the schema admits once, which is what the reader's shared switch means.
        // Merging attribute by attribute would build a print model no element in the file states
        // — the failure mode the assertion is phrased to catch, since each row's second element
        // carries a different attribute from its first.
        PrintSettings print = Run(body).Only.Sheet.Print.ShouldNotBeNull();

        switch (element)
        {
            case "printOptions":
                print.PrintOptions.ShouldBe(new PrintOptions(null, null, null, Headings: true));
                break;
            case "pageMargins":
                print.PageMargins.ShouldBe(new PageMargins(null, 1, null, null, null, null));
                break;
            case "headerFooter":
                HeaderFooter headerFooter = print.HeaderFooter.ShouldNotBeNull();
                headerFooter.ScaleWithDoc.ShouldBeNull();
                headerFooter.OddHeader.ShouldBeNull();
                headerFooter.OddFooter.ShouldBe("&Ctwo");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(element), element, "No element is mapped.");
        }
    }

    [Fact]
    public void A_second_colBreaks_accumulates_the_way_rowBreaks_does()
    {
        // The list-valued exception, on the axis `A_second_rowBreaks_accumulates` does not cover:
        // the two share one method, and a reader that accumulated into the wrong field would show
        // up here and nowhere else.
        PrintSettings print = Run(
                """<colBreaks><brk id="1" man="1"/></colBreaks><colBreaks><brk id="2" man="1"/></colBreaks>""")
            .Only.Sheet.Print.ShouldNotBeNull();

        print.ColumnBreaks.Select(static brk => brk.Id).ShouldBe([1, 2]);
        print.RowBreaks.ShouldBeEmpty();
    }

    [Fact]
    public void An_element_this_reader_does_not_own_is_left_unclaimed()
    {
        // The reader recognises its own six by local name and answers `false` for anything else,
        // which is what lets `WorksheetChildren` ask it before falling through to the streamed
        // pass's own consume-whole arm. Answering `true` here — or throwing — would make an
        // element the pass owns disappear into the print carrier.
        using var content = new StringReader($"""<autoFilter xmlns="{OoxmlNamespaces.SpreadsheetMl}" ref="A1:B2"/>""");
        using var reader = XmlReader.Create(content);
        _ = reader.MoveToContent();

        var print = new PrintSettingsReader(new ReportBuilder(GuardedRun.Messages), "Sheet1");

        print.Read(reader).ShouldBeFalse();

        // Unclaimed means untouched: the reader is still on the element the caller offered, so the
        // pass can consume it itself.
        reader.LocalName.ShouldBe("autoFilter");
        reader.NodeType.ShouldBe(XmlNodeType.Element);
    }

    private static WorksheetRunResult Run(string body, bool before = false) =>
        WorksheetRun.Build(TestPackage.WithWorksheetBody(before ? body + "<sheetData/>" : "<sheetData/>" + body));

    /// <summary>
    /// The one member an <c>element/@attribute</c> path lands on — FS-01 §4.10's mapping, for the
    /// theory above to assert against the exact slot rather than against the carrier as a whole.
    /// </summary>
    /// <param name="print">The carrier the sheet came back with.</param>
    /// <param name="attribute">The schema path, as W2010's message spells it.</param>
    /// <returns>The member's value, boxed.</returns>
    private static object? Member(PrintSettings print, string attribute) => attribute switch
    {
        "pageSetup/@scale" => print.PageSetup.ShouldNotBeNull().Scale,
        "pageSetup/@blackAndWhite" => print.PageSetup.ShouldNotBeNull().BlackAndWhite,
        "pageMargins/@left" => print.PageMargins.ShouldNotBeNull().Left,
        "printOptions/@gridLines" => print.PrintOptions.ShouldNotBeNull().Gridlines,
        "headerFooter/@scaleWithDoc" => print.HeaderFooter.ShouldNotBeNull().ScaleWithDoc,
        "rowBreaks/brk/@id" => print.RowBreaks.ShouldHaveSingleItem().Id,
        _ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, "No member is mapped."),
    };
}
