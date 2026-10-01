using System.Text;
using System.Xml;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-12 §4 and FS-01 §1.4. Every XML part in Rendlio comes through this factory, so what it
/// refuses is what the engine can never be made to parse.
/// </summary>
public sealed class GuardedXmlTests
{
    private const string Part = "xl/worksheets/sheet1.xml";

    private static MemoryStream Bytes(string xml) => new(Encoding.UTF8.GetBytes(xml));

    private static void ReadAll(string xml, ResourceLimits? limits = null)
    {
        using ResourceGovernor governor = GuardedRun.Governor(limits);
        using XmlReader reader = GuardedXml.CreateReader(Bytes(xml), governor, Part);
        while (reader.Read())
        {
        }
    }

    [Fact]
    public void The_settings_are_the_FS01_block()
    {
        XmlReaderSettings settings = GuardedXml.CreateSettings();

        settings.DtdProcessing.ShouldBe(DtdProcessing.Prohibit);
        settings.MaxCharactersFromEntities.ShouldBe(0);
        settings.MaxCharactersInDocument.ShouldBe(0);
        settings.CheckCharacters.ShouldBeTrue();
        settings.IgnoreProcessingInstructions.ShouldBeTrue();
        settings.CloseInput.ShouldBeTrue();

        // XmlReaderSettings.XmlResolver is set-only, so "no external resolution, ever" is
        // asserted where it can be observed: a DOCTYPE naming an external entity is refused
        // before anything could be fetched (An_external_entity_DOCTYPE_is_W8009_and_exit_three).
    }

    [Fact]
    public void Each_call_gets_its_own_settings_instance()
    {
        // XmlReaderSettings is mutable; a shared instance would let one parser's tweak reach
        // every other parser's hardening.
        GuardedXml.CreateSettings().ShouldNotBeSameAs(GuardedXml.CreateSettings());
    }

    [Fact]
    public void A_well_formed_part_reads_through()
    {
        Should.NotThrow(() => ReadAll("<a><b>text</b></a>"));
    }

    [Fact]
    public void An_external_entity_DOCTYPE_is_W8009_and_exit_three()
    {
        const string Xxe = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE a [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
            <a>&xxe;</a>
            """;

        InvalidContainerException exception = Should.Throw<InvalidContainerException>(() => ReadAll(Xxe));
        exception.Fault.Code.ShouldBe(SecurityWarnings.DtdProhibited);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain(Part);
    }

    [Fact]
    public void A_billion_laughs_DTD_is_refused_at_the_DOCTYPE_without_expanding_anything()
    {
        // The point of DtdProcessing.Prohibit: the expansion never starts, so the cost of
        // refusing this is the cost of reading its first line.
        const string BillionLaughs = """
            <?xml version="1.0"?>
            <!DOCTYPE lolz [
              <!ENTITY lol "lol">
              <!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
              <!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">
              <!ENTITY lol4 "&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;">
            ]>
            <lolz>&lol4;</lolz>
            """;

        Should.Throw<InvalidContainerException>(() => ReadAll(BillionLaughs))
            .Fault.Code.ShouldBe(SecurityWarnings.DtdProhibited);
    }

    [Fact]
    public void A_DOCTYPE_hidden_behind_a_comment_is_still_found()
    {
        const string Xml = """
            <?xml version="1.0"?>
            <!-- a comment that mentions <!DOCTYPE but is not one -->
            <!DOCTYPE a>
            <a/>
            """;

        Should.Throw<InvalidContainerException>(() => ReadAll(Xml))
            .Fault.Code.ShouldBe(SecurityWarnings.DtdProhibited);
    }

    [Fact]
    public void Malformed_markup_that_is_not_a_DOCTYPE_stays_an_XmlException()
    {
        // FS-01 §1.4 maps this to W1004 in the parser, which can only happen if the guard
        // does not swallow it as a DTD rejection.
        Should.Throw<XmlException>(() => ReadAll("<a><b></a>"));
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\"?><a/>")]
    [InlineData("<!-- only a comment --><a/>")]
    [InlineData("   <a/>")]
    [InlineData("<a>text with <!DOCTYPE inside it</a>")]
    public void The_prolog_scan_does_not_see_a_DOCTYPE_where_there_is_none(string xml)
    {
        GuardedXmlReader.ScanPrologForDoctype(xml).ShouldBeFalse();
    }

    [Theory]
    [InlineData("<!DOCTYPE a><a/>")]
    [InlineData("<?xml version=\"1.0\"?>\n<!DOCTYPE a>\n<a/>")]
    [InlineData("<?xml version=\"1.0\"?><!--c--><?pi?>\n\t<!DOCTYPE a SYSTEM \"x.dtd\">\n<a/>")]
    public void The_prolog_scan_finds_a_DOCTYPE_wherever_the_prolog_allows_one(string xml)
    {
        GuardedXmlReader.ScanPrologForDoctype(xml).ShouldBeTrue();
    }

    [Fact]
    public void A_UTF16_part_with_a_DOCTYPE_is_classified_from_its_BOM()
    {
        // The prolog scan decodes what FS-01 §1.4 admits; a UTF-16 part that evaded it would
        // report the wrong code for the same attack.
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<!DOCTYPE a><a/>")];

        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader reader = GuardedXml.CreateReader(new MemoryStream(utf16), governor, Part);

        Should.Throw<InvalidContainerException>(() => reader.Read())
            .Fault.Code.ShouldBe(SecurityWarnings.DtdProhibited);
    }

    [Fact]
    public void Nesting_past_the_depth_cap_is_W8010_and_exit_four()
    {
        ResourceLimitException exception = Should.Throw<ResourceLimitException>(
            () => ReadAll(Nested(200)));

        exception.Kind.ShouldBe(LimitKind.XmlDepth);
        exception.Fault.Code.ShouldBe(SecurityWarnings.XmlDepthExceeded);
        exception.Fault.ExitCode.ShouldBe(4);
        exception.Message.ShouldContain("128");
        exception.Message.ShouldContain(Part);
    }

    [Fact]
    public void Nesting_exactly_at_the_cap_is_allowed()
    {
        // Off-by-one here would refuse legitimate workbooks, so the boundary is pinned from
        // both sides: 128 levels of nesting reach Depth 128 at the innermost text node.
        Should.NotThrow(() => ReadAll(Nested(128)));
        Should.Throw<ResourceLimitException>(() => ReadAll(Nested(129)));
    }

    [Fact]
    public void A_text_node_over_the_string_cap_is_W8102_and_exit_four()
    {
        string xml = "<a>" + new string('x', 40_000) + "</a>";

        ResourceLimitException exception = Should.Throw<ResourceLimitException>(() => ReadAll(xml));
        exception.Kind.ShouldBe(LimitKind.StringLength);
        exception.Fault.Code.ShouldBe(SecurityWarnings.StringTooLong);
        exception.Fault.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void An_attribute_value_over_the_string_cap_is_W8102()
    {
        string xml = $"""<a r="{new string('x', 40_000)}"/>""";

        Should.Throw<ResourceLimitException>(() => ReadAll(xml))
            .Fault.Code.ShouldBe(SecurityWarnings.StringTooLong);
    }

    [Fact]
    public void A_string_exactly_at_the_cap_is_allowed()
    {
        Should.NotThrow(() => ReadAll("<a>" + new string('x', 32_767) + "</a>"));
        Should.Throw<ResourceLimitException>(() => ReadAll("<a>" + new string('x', 32_768) + "</a>"));
    }

    [Fact]
    public void CDATA_is_measured_like_any_other_text()
    {
        string xml = "<a><![CDATA[" + new string('x', 40_000) + "]]></a>";

        Should.Throw<ResourceLimitException>(() => ReadAll(xml))
            .Fault.Code.ShouldBe(SecurityWarnings.StringTooLong);
    }

    [Fact]
    public void The_reader_checkpoints_the_governor_every_ten_thousand_nodes()
    {
        // FS-12 §6 item 3. Proven through the deadline: a run that is already out of time must
        // not be able to keep reading forever between checkpoints.
        var time = new FakeTimeProvider();
        using var governor = new ResourceGovernor(
            ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(60) },
            time,
            CancellationToken.None);

        var xml = new StringBuilder("<a>");
        for (int index = 0; index < 12_000; index++)
        {
            xml.Append("<b/>");
        }

        xml.Append("</a>");

        using XmlReader reader = GuardedXml.CreateReader(Bytes(xml.ToString()), governor, Part);
        reader.Read();
        time.Advance(TimeSpan.FromSeconds(61));

        Should.Throw<ResourceLimitException>(() =>
        {
            while (reader.Read())
            {
            }
        }).Kind.ShouldBe(LimitKind.Timeout);
    }

    [Fact]
    public void Disposing_the_reader_closes_the_part_stream()
    {
        // CloseInput is set; a part stream left open per part would leak a handle per workbook.
        Stream stream = Bytes("<a/>");
        using ResourceGovernor governor = GuardedRun.Governor();
        using (XmlReader reader = GuardedXml.CreateReader(stream, governor, Part))
        {
            reader.Read();
        }

        stream.CanRead.ShouldBeFalse();
    }

    [Fact]
    public void The_factory_rejects_null_arguments()
    {
        using ResourceGovernor governor = GuardedRun.Governor();

        Should.Throw<ArgumentNullException>(() => GuardedXml.CreateReader(null!, governor, Part));
        Should.Throw<ArgumentNullException>(() => GuardedXml.CreateReader(Bytes("<a/>"), null!, Part));
        Should.Throw<ArgumentNullException>(() => GuardedXml.CreateReader(Bytes("<a/>"), governor, null!));
    }

    private static string Nested(int depth)
    {
        var builder = new StringBuilder();
        for (int level = 0; level < depth; level++)
        {
            builder.Append("<n>");
        }

        builder.Append('x');
        for (int level = 0; level < depth; level++)
        {
            builder.Append("</n>");
        }

        return builder.ToString();
    }
}
