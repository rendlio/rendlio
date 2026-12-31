using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-12 §4 item 3 over a string that arrives in pieces: the sum is held to
/// <see cref="ResourceLimits.MaxStringLength"/>, and not only each piece.
/// </summary>
public sealed class TextCapTests
{
    private const string Part = "xl/sharedStrings.xml";

    // A hundred and not ten: the namespace of the root is an attribute value, and held to the cap as well.
    // A # below stands for ten characters, and an @ for ten that are written as an escape each.
    private static readonly ResourceLimits Hundred = ResourceLimits.Defaults with { MaxStringLength = 100 };

    [Theory]
    [InlineData("##########")]
    [InlineData("#####<!-- a comment -->#####")]
    [InlineData("<![CDATA[#####]]><![CDATA[#####]]>")]
    [InlineData("##<other>#####</other>###")]
    public void A_string_at_the_cap_is_read_whole_however_it_is_cut(string content) =>
        Read(content, GuardedXml.ReadText).ShouldBe(Written("##########"));

    [Theory]
    [InlineData("#####<!-- a comment -->#####0")]
    [InlineData("<![CDATA[#####]]><![CDATA[#####0]]>")]
    [InlineData("##<other>#####</other>###0")]
    [InlineData("#<!---->#<!---->#<!---->#<!---->#<!---->#<!---->#<!---->#<!---->#<!---->#<!---->0")]
    public void A_string_over_the_cap_is_refused_however_it_is_cut(string content)
    {
        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(() => Read(content, GuardedXml.ReadText));

        refusal.Kind.ShouldBe(LimitKind.StringLength);
        refusal.Message.ShouldContain(Part);
    }

    [Fact]
    public void The_filter_for_alternate_content_passes_the_cap_on()
    {
        using var governor = new ResourceGovernor(Hundred, CancellationToken.None);
        using XmlReader guarded = GuardedXml.CreateReader(Bytes("#####<!---->#####0"), governor, Part);
        using XmlReader reader = AlternateContent.CreateReader(guarded, static () => { });
        reader.MoveToContent();

        Should.Throw<ResourceLimitException>(() => GuardedXml.ReadText(reader)).Message.ShouldContain(Part);
    }

    [Theory]
    [InlineData("<r><t>#####</t></r><r><t>#####</t></r>")]
    [InlineData("<t>#####</t><r><t>#####</t></r>")]
    public void The_runs_of_a_cell_at_the_cap_are_read(string content) =>
        string.Concat(Read(content, Rich).Runs.Select(static run => run.Text)).ShouldBe(Written("##########"));

    [Theory]
    [InlineData("<r><t>#####</t></r><r><t>#####0</t></r>")]
    [InlineData("<t>#####</t><r><t>#####0</t></r>")]
    public void The_runs_of_a_cell_over_the_cap_are_refused(string content) =>
        Should.Throw<ResourceLimitException>(() => Read(content, Rich)).Kind.ShouldBe(LimitKind.StringLength);

    [Fact]
    public void A_cell_has_no_more_runs_than_it_may_have_characters()
    {
        Read(string.Concat(Enumerable.Repeat("<r/>", 100)), Rich).Runs.Count.ShouldBe(100);
        Should.Throw<ResourceLimitException>(() => Read(string.Concat(Enumerable.Repeat("<r/>", 101)), Rich))
            .Kind.ShouldBe(LimitKind.StringLength);
    }

    [Theory]
    [InlineData("<t>@@@@@@@@@@</t>")]
    [InlineData("<t>#####@@@@@</t>")]
    [InlineData("<t>@@@@@<!-- a comment -->@@@@@</t>")]
    [InlineData("<t>_x00<!-- a comment -->40_<!-- a comment -->#########012345678</t>")]
    [InlineData("<r><t>@@@@@</t></r><r><t>@@@@@</t></r>")]
    public void An_escape_in_a_cell_is_the_one_character_it_stands_for(string content)
    {
        // Excel 16.0.20625 opens a cell of 32,767 escapes and refuses one of 32,768 (31 December 2026).
        string.Concat(Read(content, Rich).Runs.Select(static run => run.Text)).Length.ShouldBe(100);

        string over = content.Replace("</t>", "0</t>", StringComparison.Ordinal);
        Should.Throw<ResourceLimitException>(() => Read(over, Rich)).Kind.ShouldBe(LimitKind.StringLength);
    }

    [Fact]
    public void A_text_whose_escapes_are_not_read_is_as_long_as_it_stands_in_the_file()
    {
        Read("@", GuardedXml.ReadText).ShouldBe(Written("@"));
        Should.Throw<ResourceLimitException>(() => Read("@@", GuardedXml.ReadText)).Kind.ShouldBe(LimitKind.StringLength);
        Should.Throw<ResourceLimitException>(() => Read("""<t a="@@">a</t>""", Rich)).Kind.ShouldBe(LimitKind.StringLength);
    }

    [Fact]
    public void The_pieces_of_a_text_with_escapes_are_held_to_the_cap_together()
    {
        Read("#####<!---->@@@@@", static reader => XmlText.ReadDecoded(reader)).Length.ShouldBe(100);
        Should.Throw<ResourceLimitException>(() => Read("#####<!---->@@@@@0", static reader => XmlText.ReadDecoded(reader)))
            .Kind.ShouldBe(LimitKind.StringLength);
    }

    [Fact]
    public void A_cell_in_pieces_is_read_no_further_than_its_longest_form_in_the_file()
    {
        // A hundred escapes are the most a string of a hundred characters takes. The piece behind them is one
        // too many, so the fault that follows it is never reached.
        Should.Throw<ResourceLimitException>(() => Read("<t>@@@@@@@@@@<!---->0</broken>", Rich))
            .Kind.ShouldBe(LimitKind.StringLength);
    }

    [Fact]
    public void A_very_large_limit_refuses_no_short_text()
    {
        // Seven times this limit is more than an int holds, and would be below zero in one.
        ResourceLimits large = ResourceLimits.Defaults with { MaxStringLength = 1_000_000_000 };

        Read("<t>@#<!---->@</t>", Rich, large).Runs.ShouldHaveSingleItem().Text.Length.ShouldBe(30);
    }

    [Theory]
    [InlineData("0.5", 1.0)]
    [InlineData("12.5", 12.5)]
    [InlineData("410", 409.55)]
    [InlineData("107374182", 409.55)]
    [InlineData("107374183", 1.0)]
    [InlineData("1e30", 1.0)]
    public void A_run_has_the_size_Excel_draws_it_at(string value, double points)
    {
        // Read back from Excel 16.0.20625 on 30 December 2026: Characters(1, 5).Font.Size.
        RichText text = Read($"""<r><rPr><sz val="{value}"/></rPr><t>Huge</t></r>""", Rich, ResourceLimits.Defaults);

        text.Runs.ShouldHaveSingleItem().Props.ShouldNotBeNull().SizePt.ShouldBe(points);
    }

    private static RichText Rich(XmlReader reader) =>
        new RichTextReader(new ReportBuilder(ParseWarnings.Messages), theme: null, IndexedPalette.Default)
            .Read(reader, static () => ReportLocation.ForSheet("S"));

    private static T Read<T>(string content, Func<XmlReader, T> read, ResourceLimits? limits = null)
    {
        using var governor = new ResourceGovernor(limits ?? Hundred, CancellationToken.None);
        using XmlReader reader = GuardedXml.CreateReader(Bytes(content), governor, Part);
        reader.MoveToContent();
        return read(reader);
    }

    private static string Written(string content) => content
        .Replace("#", "0123456789", StringComparison.Ordinal)
        .Replace("@", string.Concat(Enumerable.Repeat("_x0040_", 10)), StringComparison.Ordinal);

    private static MemoryStream Bytes(string content) => new(Encoding.UTF8.GetBytes(
        $"""<si xmlns="{OoxmlNamespaces.SpreadsheetMl}">{Written(content)}</si>"""));
}
