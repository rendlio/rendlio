using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The names of a pivot table's fields, as the buttons of a pivot chart show them (FS-05 §4.10): its own part has those
/// that a person gave, the part of its cache the others.
/// </summary>
public sealed class PivotFieldReaderTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Table = "xl/pivotTables/pivotTable1.xml";
    private const string Cache = "xl/pivotCache/pivotCacheDefinition1.xml";

    private const string CacheFields =
        """<cacheField name="Land"/><cacheField name="Day"><sharedItems/></cacheField><cacheField name="Amount"/>"""
        + """<cacheField name="Months (Day)"><fieldGroup base="1"/></cacheField><cacheField name="Port_x000a_of call"/>""";

    [Fact]
    public void Each_field_has_the_name_of_the_pivot_table_or_else_that_of_its_source()
    {
        PivotFieldNames names = Read(
            """<pivotFields><pivotField/><pivotField/><pivotField/><pivotField name="Month"/><pivotField/></pivotFields>"""
            + """<rowFields><field x="3"/><field x="0"/></rowFields><colFields><field x="4"/><field x="-2"/></colFields>"""
            + """<pageFields><pageField fld="1"/></pageFields>"""
            + """<dataFields><dataField name="Sum of Amount" fld="2"/><dataField fld="2"/></dataFields>""").ShouldNotBeNull();

        names.Rows.ShouldBe([new("Month", false), new("Land", false)]);
        names.Columns.ShouldBe([new("Port\nof call", false), new("Values", false, IsValues: true)]);
        names.Pages.ShouldBe([new("Day", false)]);
        names.Values.ShouldBe([new("Sum of Amount", false, IsValues: true), new("Amount", false, IsValues: true)]);
    }

    /// <summary>
    /// The cache of a pivot table over the data model calls a field by its place in the model and has beside that what
    /// people see; Excel writes the latter on the button (16.0.20625, 1 January 2027).
    /// </summary>
    [Fact]
    public void A_field_of_the_data_model_has_its_caption_and_not_its_place_in_the_model()
    {
        PivotFieldNames names = Read(
            """<pivotFields><pivotField/><pivotField name="Country"/><pivotField/><pivotField/></pivotFields>"""
            + """<rowFields><field x="1"/><field x="2"/></rowFields>"""
            + """<pageFields><pageField fld="0" hier="1" name="[Trips].[Town].[All]" cap="All"/></pageFields>"""
            + """<dataFields><dataField name="Sum Amount" fld="3"/><dataField fld="3"/></dataFields>""",
            cache: """<cacheField name="[Trips].[Town].[Town]" caption="Town"/><cacheField name="[Trips].[Land].[Land]" caption="Land"/>"""
            + """<cacheField name="[Trips].[Kind].[Kind]" caption="Kind"/><cacheField name="[Measures].[Sum of Amount]" caption="Sum of Amount"/>""")
            .ShouldNotBeNull();

        names.Pages.ShouldBe([new("Town", false)]);
        names.Rows.ShouldBe([new("Country", false), new("Kind", false)]);
        names.Values.ShouldBe([new("Sum Amount", false, IsValues: true), new("Sum of Amount", false, IsValues: true)]);
    }

    /// <summary>
    /// What Excel prints for such caches (16.0.20625, 1 January 2027): a caption counts in a cache of cells too, an empty
    /// one leaves the button empty, and a field of the data model without one shows its place in the model. Of a name with
    /// a line end Excel's button has the first line alone; here it is read whole.
    /// </summary>
    [Theory]
    [InlineData("""<cacheField name="Land" caption="Zed"/>""", "Zed")]
    [InlineData("""<cacheField name="Port" caption="Quay_x000A_2"/>""", "Quay\n2")]
    [InlineData("""<cacheField name="Year" caption=""/>""", "")]
    [InlineData("""<cacheField name="[Trips].[Land].[Land]"/>""", "[Trips].[Land].[Land]")]
    public void A_caption_counts_in_every_cache_and_the_name_only_without_one(string cache, string shown) =>
        Read("""<pivotFields><pivotField/></pivotFields><rowFields><field x="0"/></rowFields>""", cache)
            .ShouldNotBeNull().Rows.ShouldBe([new(shown, false)]);

    [Theory]
    [InlineData("""<pivotFields><pivotField><items><item x="0"/><item h="1" x="1"/></items></pivotField></pivotFields>""", "Land")]
    [InlineData("""<filters><filter fld="0" type="count"/></filters>""", "Land")]
    [InlineData("""<filters><filter fld="1" type="dateBetween"/></filters>""", "Day,Months (Day)")]
    [InlineData("""<pageFields><pageField fld="4" item="2"/></pageFields>""", "Port\nof call")]
    [InlineData("""<pivotFields><pivotField><items><item h="0" x="0"/></items></pivotField></pivotFields>""", "")]
    public void A_field_is_filtered_when_items_of_it_or_of_the_field_it_groups_are_left_out(string says, string filtered)
    {
        PivotFieldNames names = Read(
            says
            + """<rowFields><field x="0"/><field x="1"/><field x="3"/></rowFields>""").ShouldNotBeNull();

        names.Rows.Concat(names.Pages).Where(static one => one.Filtered).Select(static one => one.Name)
            .ShouldBe(filtered.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>A name longer than a field can have, more fields than a chart has room for, and numbers that are none.</summary>
    [Fact]
    public void What_a_part_says_wrongly_of_its_fields_ends_nothing()
    {
        PivotFieldNames names = Read(
            $"""<pivotFields><pivotField name="{new string('n', 30_000)}"/></pivotFields><filters><filter/><filter fld="99999999999"/></filters>"""
            + "<rowFields>" + string.Concat(Enumerable.Repeat("""<field x="0"/>""", 1000)) + "</rowFields>"
            + """<colFields><field/><field x="?"/></colFields>""").ShouldNotBeNull();

        names.Rows.Count.ShouldBe(PivotTableReader.MaxAxisFields);
        names.Rows[0].Name.Length.ShouldBe(PivotFieldReader.MaxNameLength);
        names.Columns.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""<rowFields><field x="0"/><field x="2147483647"/></rowFields>""")]
    [InlineData("""<pageFields><pageField fld="5"/></pageFields>""")]
    [InlineData("""<dataFields><dataField fld="-7"/></dataFields>""")]
    public void Fields_that_nothing_names_are_none(string says) => Read(says).ShouldBeNull();

    [Fact]
    public void A_pivot_table_without_a_cache_has_the_names_of_its_own_part_or_none()
    {
        const string Own = """<pivotFields><pivotField name="Own"/><pivotField/></pivotFields>""";

        Read(Own + """<rowFields><field x="0"/></rowFields>""", cache: null).ShouldNotBeNull().Rows.ShouldBe([new("Own", false)]);
        Read(Own + """<rowFields><field x="1"/></rowFields>""", cache: null).ShouldBeNull();
        Read(string.Empty, asked: "xl/pivotTables/pivotTable9.xml").ShouldBeNull();
        Read("<pivotFields>").ShouldBeNull();
    }

    /// <summary>A cache repeats the texts of its source, with their line ends as escapes: no reason to end the run.</summary>
    [Fact]
    public void A_cache_with_a_text_that_is_too_long_ends_nothing()
    {
        string items = $"""<cacheField name="Land"><sharedItems><s v="{string.Concat(Enumerable.Repeat("line_x000d_", 4_000))}"/></sharedItems></cacheField>""";

        Read("""<rowFields><field x="0"/></rowFields>""", cache: items).ShouldBeNull();
        Read("""<pivotFields><pivotField name="Own"/></pivotFields><rowFields><field x="0"/></rowFields>""", cache: items)
            .ShouldNotBeNull().Rows.ShouldBe([new("Own", false)]);
    }

    private static PivotFieldNames? Read(string says, string? cache = CacheFields, string asked = Table)
    {
        List<(string, string)> parts = [(Table, $"""<pivotTableDefinition xmlns="{Main}" name="P" dataCaption="Figures">{says}</pivotTableDefinition>""")];
        if (cache is not null)
        {
            parts.Add(("xl/pivotTables/_rels/pivotTable1.xml.rels", TestPackage.Rels(Rel.Office("rId1", "pivotCacheDefinition", "../pivotCache/pivotCacheDefinition1.xml"))));
            parts.Add((Cache, $"""<pivotCacheDefinition xmlns="{Main}"><cacheFields>{cache}</cacheFields></pivotCacheDefinition>"""));
        }

        byte[] container = TestPackage.WithWorksheetBody("<sheetData/>", [Rel.Office("rId1", "pivotTable", "../pivotTables/pivotTable1.xml")], [.. parts]);
        using var stream = new MemoryStream(container, writable: false);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(GuardedRun.Messages);
        var reader = new PivotFieldReader(package, OpcPartGraph.Build(package, governor, report), governor, report);
        PivotFieldNames? names = reader.Read(asked);
        reader.Read(asked).ShouldBeSameAs(names);
        return names;
    }
}
