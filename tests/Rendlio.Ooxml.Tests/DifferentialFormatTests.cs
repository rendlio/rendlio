using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §6.2's dxf tail against hand-built style parts: the readings <c>STY/dxf-records</c>
/// cannot reach — the <b>W2006</b> out-of-range path, the <c>scheme</c> question that needs a
/// theme, and the placement rules the walk enforces.
/// </summary>
/// <remarks>
/// What the fixture <em>does</em> pin — every property, the per-facet nulls, the colour ladder and
/// the two warnings — is <see cref="StyleRecordFixtureTests"/>'s, against committed bytes.
/// </remarks>
public sealed class DifferentialFormatTests
{
    private const string MinimalTables =
        """<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>"""
        + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
        + """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""";

    /// <summary>The FS-01 §6.2 sentence <b>W2006</b> is, with the index it names.</summary>
    private const string DxfIndexOutOfRangeMessage = "dxf index 7 out of range; differential format ignored.";

    [Fact]
    public void An_index_that_addresses_no_dxf_is_the_W2006_path()
    {
        // §6.2's only stated rule about a dxf index: "Out-of-range dxf index → W2006". The range
        // check lives on the table so the CF-mapping front and FS-04's evaluation share one, and
        // the substitution it hands back overrides nothing — composing DxfRecord.None onto a cell
        // is what "differential format ignored" means.
        StyleTable table = Read("""<dxfs count="3"><dxf><font><b/></font></dxf><dxf/><dxf/></dxfs>""");

        table.DifferentialFormatCount.ShouldBe(3);
        table.TryResolveDifferentialFormat(0, out DxfRecord first).ShouldBeTrue();
        first.Font.ShouldNotBeNull().Bold.ShouldBe(true);

        foreach (int past in (ReadOnlySpan<int>)[3, 4, int.MaxValue, -1, int.MinValue])
        {
            table.TryResolveDifferentialFormat(past, out DxfRecord none)
                .ShouldBeFalse(past.ToString(CultureInfo.InvariantCulture));
            none.ShouldBeSameAs(DxfRecord.None);
            none.ClaimsNothing.ShouldBeTrue();
        }

        // The last in-range index is in range: an off-by-one here would report a dxf the file
        // declared as missing, and drop formatting the workbook asked for.
        table.TryResolveDifferentialFormat(2, out _).ShouldBeTrue();
    }

    [Fact]
    public void The_W2006_a_consumer_raises_reads_as_the_FS_writes_it()
    {
        // The other half of the same path, through the machinery a consumer actually uses: FS-01's
        // table gives W2006 one hole, and a caller that passed no index — or two — would throw at
        // the moment it reported, in production, at the decision point the warning exists for.
        var report = new ReportBuilder(GuardedRun.Messages);
        StyleTable table = Read("""<dxfs count="1"><dxf/></dxfs>""");
        var location = ReportLocation.ForObject(null, "xl/styles.xml");

        table.TryResolveDifferentialFormat(7, out DxfRecord dxf).ShouldBeFalse();
        report.Warn(ParseWarnings.DxfIndexOutOfRange, WarningSeverity.Warn, [7], location);

        ReportWarning warning = report.Build(GuardedRun.Envelope([], TerminalCondition.None))
            .Warnings.ShouldHaveSingleItem();

        warning.Code.ShouldBe("W2006");
        warning.Message.ShouldBe(DxfIndexOutOfRangeMessage);
        dxf.ShouldBe(DxfRecord.None);
    }

    [Fact]
    public void A_workbook_with_no_style_part_declares_no_differential_format()
    {
        // §6.1's synthetic defaults give the font, fill and border tables one slot each because
        // xf 0 names them. Nothing names a dxf but a CF rule, and a workbook with no styles.xml has
        // none — so the table is empty and every index into it is the W2006 path.
        StyleTable table = StyleRun.Build(StylePackage.WithoutStyles()).Table;

        table.DifferentialFormats.ShouldBeEmpty();
        table.DifferentialFormatCount.ShouldBe(0);
        table.TryResolveDifferentialFormat(0, out DxfRecord none).ShouldBeFalse();
        none.ShouldBeSameAs(DxfRecord.None);
    }

    [Fact]
    public void A_dxf_font_that_states_a_scheme_keeps_the_typeface_it_wrote()
    {
        // §6.4's "a scheme value replaces the typeface with the theme fontScheme major/minor latin
        // typeface at model build" is a rule about the records a cell is drawn from. A dxf is a
        // per-property override, and substituting here would put a font.name claim on a record that
        // claims none — a property FS-04 §6 does not even accept as a facet (FS-01 OPEN-33).
        //
        // The same part declares the same scheme in both places, so the two readings are compared
        // against one theme rather than against two workbooks.
        byte[] container = StylePackage.WithTheme(
            """<fonts count="2"><font><name val="Calibri"/></font>"""
                + """<font><name val="Stated"/><scheme val="major"/></font></fonts>"""
                + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
                + """<borders count="1"><border/></borders>"""
                + StylePackage.CellFormats(1)
                + """<dxfs count="2"><dxf><font><name val="Stated"/><scheme val="major"/></font></dxf>"""
                + """<dxf><font><scheme val="minor"/></font></dxf></dxfs>""",
            """<a:dk1><a:srgbClr val="000000"/></a:dk1>""");

        StyleTable table = StyleRun.Build(container).Table;

        // The table record takes the theme's face, which is what StylePackage's theme calls it.
        table.ResolveFont(1).Name.ShouldBe("Cambria");
        table.ResolveFont(1).Scheme.ShouldBe(FontScheme.Major);

        // The differential fonts keep what they wrote — including nothing at all.
        table.TryResolveDifferentialFormat(0, out DxfRecord stated).ShouldBeTrue();
        stated.Font.ShouldNotBeNull().Name.ShouldBe("Stated");
        stated.Font.Scheme.ShouldBe(FontScheme.Major);

        table.TryResolveDifferentialFormat(1, out DxfRecord bare).ShouldBeTrue();
        bare.Font.ShouldNotBeNull().Name.ShouldBeNull();
        bare.Font.Scheme.ShouldBe(FontScheme.Minor);
    }

    [Fact]
    public void A_dxf_child_in_a_namespace_this_module_does_not_read_is_not_a_dxf_child()
    {
        // §2.3, inside a dxf: markup in a namespace this module does not read is consumed whole
        // rather than stepped over, so a `font` one level inside a producer's own element is not
        // the differential format's font (the reading FS-01 OPEN-23 (f) records).
        StyleTable table = Read(
            """<dxfs count="2"><dxf><foo:ext><font><b/></font></foo:ext></dxf>"""
            + """<dxf><foo:font><b/></foo:font><font><i/></font></dxf></dxfs>""");

        table.TryResolveDifferentialFormat(0, out DxfRecord wrapped).ShouldBeTrue();
        wrapped.ShouldBe(DxfRecord.None);

        table.TryResolveDifferentialFormat(1, out DxfRecord foreign).ShouldBeTrue();
        foreign.Font.ShouldNotBeNull().Bold.ShouldBeNull();
        foreign.Font.Italic.ShouldBe(true);
    }

    [Fact]
    public void A_dxf_outside_the_dxfs_table_is_not_a_differential_format()
    {
        // The walk is depth-keyed and table-keyed: `dxf` means something inside `dxfs` and nothing
        // anywhere else, the same way `xf` means one thing inside `cellXfs` and another inside
        // `cellStyleXfs`.
        StyleTable table = Read(
            """<dxfs count="1"><dxf><font><b/></font></dxf></dxfs>"""
            + """<tableStyles count="1"><dxf><font><i/></font></dxf></tableStyles>"""
            + """<foo:ext><dxfs count="1"><dxf><font><strike/></font></dxf></dxfs></foo:ext>""");

        table.DifferentialFormats.ShouldHaveSingleItem().Font.ShouldNotBeNull().Bold.ShouldBe(true);
    }

    [Fact]
    public void The_style_cap_counts_cell_formats_and_not_differential_formats()
    {
        // FS-12 §5's RENDLIO_MAX_STYLES is the format's own ceiling on `cellXfs` — the table every
        // cell indexes — and §5 gives the dxfs table none, the same reading `fills` takes. A cap
        // invented here would refuse a workbook FS-12 admits.
        ResourceLimits limits = ResourceLimits.Defaults with { MaxStyles = 1 };
        string body = MinimalTables
            + StylePackage.CellFormats(1)
            + """<dxfs count="4"><dxf/><dxf/><dxf/><dxf/></dxfs>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body), limits);

        run.Fault.ShouldBeNull();
        run.Table.DifferentialFormatCount.ShouldBe(4);
    }

    [Fact]
    public void A_malformed_fill_colour_in_a_dxf_names_the_dxf_and_not_the_fills_table()
    {
        // The reason `FillDraft.Resolve` takes a `colorPathPrefix` at all. Its three colour paths
        // are the constants `patternFill/fgColor`, `patternFill/bgColor` and
        // `gradientFill/stop/color`, which name a place in the `fills` table — so a dxf that did
        // not prefix them would send a reader to a `fills` record that does not contain the bad
        // value. FS-09 §5 asks the message to name the place.
        //
        // The subjects are the SECOND and THIRD dxf, so the 1-based index is falsifiable too, and
        // the fixture cannot reach any of this: every colour STY/dxf-records states is well-formed,
        // and adding a malformed one would change input.xlsx's bytes and oblige a fresh
        // desktop-Excel probe for a verdict already recorded.
        StyleRunResult run = Run(
            """<dxfs count="3"><dxf/>"""
            + """<dxf><fill><patternFill patternType="solid"><fgColor rgb="not-a-colour"/>"""
            + """<bgColor rgb="also-not-a-colour"/></patternFill></fill></dxf>"""
            + """<dxf><fill><gradientFill><stop position="0"><color rgb="nor-is-this"/></stop>"""
            + """<stop position="1"><color rgb="FF00FF00"/></stop></gradientFill></fill></dxf></dxfs>""");

        Paths(run).ShouldBe(
            [
                "dxfs/dxf[2]/fill/patternFill/bgColor",
                "dxfs/dxf[2]/fill/patternFill/fgColor",
                "dxfs/dxf[3]/fill/gradientFill/stop/color",
            ],
            ignoreOrder: true);

        // §6.7 rule 2's other half, per context: a malformed foreground takes the text/border
        // default and a malformed background the fill default (§6.5's two omitted-colour values).
        var pattern = (Fill.Pattern)run.Table.DifferentialFormats[1].Fill.ShouldNotBeNull();
        pattern.Foreground.ShouldBe(Rgba.Black);
        pattern.Background.ShouldBe(Rgba.White);
        ((Fill.Gradient)run.Table.DifferentialFormats[2].Fill.ShouldNotBeNull())
            .Stops[0].Color.ShouldBe(Rgba.Black);

        // And the gradient arm of OPEN-33 (e): no `xf` can select a dxf, so §6.5's M1 midpoint
        // warning does not fire here — FS-04 §6 owns what a differential gradient paints (W2511).
        run.Has(ParseWarnings.GradientFillApproximated).ShouldBeFalse();
        run.Has(ParseWarnings.PatternFillApproximated).ShouldBeFalse();
    }

    [Fact]
    public void A_malformed_border_colour_in_a_dxf_names_the_dxf_and_not_the_borders_table()
    {
        // The same claim for the third `colorPathPrefix` call site. Two sides, because the path is
        // built per side and a reader that named one for the other would still look right in a
        // one-side test — and the second dxf again, for the index.
        StyleRunResult run = Run(
            """<dxfs count="2"><dxf/>"""
            + """<dxf><border><left><color rgb="not-a-colour"/></left>"""
            + """<diagonal style="thin"><color rgb="also-not-a-colour"/></diagonal></border></dxf></dxfs>""");

        Paths(run).ShouldBe(
            ["dxfs/dxf[2]/border/diagonal/color", "dxfs/dxf[2]/border/left/color"],
            ignoreOrder: true);

        DxfBorder border = run.Table.DifferentialFormats[1].Border.ShouldNotBeNull();
        border.Left.ShouldNotBeNull().Color.ShouldBe(Rgba.Black);
        border.Diagonal.ShouldNotBeNull().Color.ShouldBe(Rgba.Black);

        // The side that was never written is still unclaimed: a substituted colour is not a claim
        // on an edge the dxf said nothing about.
        border.Right.ShouldBeNull();
    }

    [Fact]
    public void A_dxf_record_is_read_whichever_order_the_part_states_its_tables()
    {
        // The palette a dxf's @indexed colour resolves against is `colors/indexedColors`, the last
        // child of `styleSheet` — so a reader that resolved a dxf colour where it read it would
        // resolve it against the DEFAULT palette in exactly the workbooks that replace it, and
        // silently, because the substitution is a colour rather than an error.
        const string dxfs = """<dxfs count="1"><dxf><font><color indexed="1"/></font></dxf></dxfs>""";
        const string colors = """<colors><indexedColors><rgbColor rgb="FF010203"/><rgbColor rgb="FF040506"/>"""
            + """</indexedColors></colors>""";

        StyleTable overridden = Read(MinimalTables + StylePackage.CellFormats(1) + dxfs + colors);
        StyleTable plain = Read(MinimalTables + StylePackage.CellFormats(1) + dxfs);

        overridden.DifferentialFormats.ShouldHaveSingleItem()
            .Font.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0x040506u));
        plain.DifferentialFormats.ShouldHaveSingleItem()
            .Font.ShouldNotBeNull().Color.ShouldBe(IndexedPalette.Default.Table[1]);
    }

    private static StyleTable Read(string body) => Run(body).Table;

    private static StyleRunResult Run(string body) => StyleRun.Build(StylePackage.With(MinimalTablesFor(body)));

    /// <summary>
    /// The schema path every <b>W2002</b> of a run names, read back out of the message.
    /// </summary>
    /// <remarks>
    /// Off the message rather than off a path the test also builds: W2002's whole content is
    /// "invalid colour on <em>this</em> place", and a test that compared the reader's path to its
    /// own copy of the same expression would pass however wrong both were. The wording is FS-01's
    /// table verbatim (<c>Invalid colour on {0}; default substituted.</c>), which
    /// <see cref="ParseWarningsTests"/> pins independently.
    /// </remarks>
    private static IReadOnlyList<string> Paths(StyleRunResult run) =>
    [
        .. run.Warnings
            .Where(static warning => string.Equals(warning.Code, ParseWarnings.InvalidColour, StringComparison.Ordinal))
            .Select(static warning => warning.Message["Invalid colour on ".Length..^"; default substituted.".Length]),
    ];

    /// <summary>
    /// The body with §6.1's other tables in front of it, unless the caller already wrote them.
    /// </summary>
    private static string MinimalTablesFor(string body) =>
        body.StartsWith("<fonts", StringComparison.Ordinal)
            ? body
            : MinimalTables + StylePackage.CellFormats(1) + body;
}
