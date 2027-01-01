using System.Text.RegularExpressions;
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

    /// <summary>
    /// A <c>dxfs</c> table driving every reading of §6.2's tail that touches a number or a token,
    /// for <see cref="Every_number_and_token_a_dxf_states_is_read_invariantly"/>.
    /// </summary>
    /// <remarks>
    /// The second record exists for its schema path alone: its colour is unreadable, so the W2002
    /// it takes prints the 1-based record index <c>DifferentialFormatPath</c> formats.
    /// </remarks>
    private const string CultureProbe =
        """<dxfs count="2"><dxf><numFmt numFmtId="1234567" formatCode="0.0"/>"""
        + """<font><sz val="14.5"/><family val="3"/><charset val="1"/><color rgb="FF102030"/></font>"""
        + """<border diagonalUp="TRUE"><diagonal style="thick"><color indexed="10"/></diagonal></border>"""
        + """<alignment horizontal="fill" vertical="justify" wrapText="true" shrinkToFit="TRUE" """
        + """indent="3" readingOrder="2" textRotation="135"/></dxf>"""
        + """<dxf><font><color rgb="nope"/></font></dxf></dxfs>""";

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
        DxfFill pattern = run.Table.DifferentialFormats[1].Fill.ShouldNotBeNull();
        pattern.Foreground.ShouldBe(Rgba.Black);
        pattern.Background.ShouldBe(Rgba.White);
        run.Table.DifferentialFormats[2].Fill.ShouldNotBeNull().Gradient.ShouldNotBeNull()
            .Stops[0].Color.ShouldBe(Rgba.Black);

        // And the gradient arm of OPEN-33 (e): no `xf` can select a dxf, so §6.5's M1 midpoint
        // warning does not fire here — FS-04 §6 owns what a differential gradient paints (W2511).
        run.Has(ParseWarnings.GradientFillApproximated).ShouldBeFalse();
        run.Has(ParseWarnings.PatternFillApproximated).ShouldBeFalse();
    }

    [Fact]
    public void A_value_no_enum_has_in_a_dxf_names_the_dxf_and_not_a_table_record()
    {
        // The same elements stand in the tables and in a cell format, so a path that did not begin with the dxf
        // would send a reader to the wrong record. The third is a record of the table, and keeps its path.
        StyleRunResult run = StyleRun.Build(StylePackage.With(
            """<fonts count="1"><font><u val="wavy"/></font></fonts>"""
            + """<dxfs count="2"><dxf/><dxf><font><u val="wavy"/><sz val="big"/></font>"""
            + """<fill><patternFill patternType="checkered"/></fill><alignment horizontal="middle" indent="far"/>"""
            + """<border><left style="wavy"/></border></dxf></dxfs>"""));

        run.Warnings
            .Where(static warning => string.Equals(warning.Code, ParseWarnings.UnknownEnumValue, StringComparison.Ordinal))
            .Select(static warning => Regex.Match(warning.Message, "' on (.+);").Groups[1].Value)
            .ShouldBe(
                [
                    "font/u/@val",
                    "dxfs/dxf[2]/font/u/@val",
                    "dxfs/dxf[2]/font/sz/@val",
                    "dxfs/dxf[2]/fill/patternFill/@patternType",
                    "dxfs/dxf[2]/alignment/@horizontal",
                    "dxfs/dxf[2]/alignment/@indent",
                    "dxfs/dxf[2]/border/left/@style",
                ],
                ignoreOrder: true);
    }

    [Theory]
    [InlineData("""<extLst><ext uri="{C7286773-470A-42A8-94C5-96B5CB345126}" xmlns:b="http://schemas.microsoft.com/office/spreadsheetml/2022/featurepropertybag"><b:xfComplement i="0"/></ext></extLst>""", true)]
    [InlineData("""<alignment horizontal="left"/><extLst><ext uri="{C7286773-470A-42A8-94C5-96B5CB345126}" xmlns:b="http://schemas.microsoft.com/office/spreadsheetml/2022/featurepropertybag"><b:xfComplement i="7"/></ext></extLst>""", true)]
    [InlineData("""<extLst><ext uri="{C7286773-470A-42A8-94C5-96B5CB345126}" xmlns:b="urn:another"><b:xfComplement i="0"/></ext></extLst>""", false)]
    [InlineData("<extLst/>", false)]
    [InlineData("", false)]
    public void A_cell_format_says_whether_its_cells_are_check_boxes(string children, bool checkBox)
    {
        // The markup Excel 16.0.20625 writes, and the format after it, which must be read as if nothing had been there.
        StyleTable table = Read(MinimalTables + StylePackage.CellFormats(
            """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0">""" + children + "</xf>",
            """<xf numFmtId="14" fontId="0" fillId="0" borderId="0" xfId="0"/>"""));

        table.Resolve(0).IsCheckBox.ShouldBe(checkBox);
        table.Resolve(1).IsCheckBox.ShouldBeFalse();
        table.Resolve(1).NumberFormatId.ShouldBe(14);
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

    [Fact]
    public void A_dxfs_numFmtId_outside_an_unsigned_integer_states_no_id_and_says_so()
    {
        // The arm `ReadDifferentialNumberFormat` has and §6.2 does not describe. A dxf's `numFmt`
        // is carried verbatim — "the half that is there is kept and the other is null" (OPEN-33
        // (f)) — but a half the file DID write and wrote unreadably is not the same as one it never
        // wrote, and the record cannot tell the two apart: both come back with a null `Id`. The
        // W2010 is therefore the only place the difference survives, which is what makes emitting
        // it the whole of FS-00 §3's "no silent approximation" here.
        StyleRunResult run = Run(
            """<dxfs count="3">"""
            + """<dxf><numFmt numFmtId="not-a-number" formatCode="0.00"/></dxf>"""
            + """<dxf><numFmt numFmtId="-1" formatCode="0.00"/></dxf>"""
            + """<dxf><numFmt formatCode="0.00"/></dxf></dxfs>""");

        // `-1` is refused with `not-a-number`: XmlAttributes.ReadIndex reads the lexical space of
        // an UNSIGNED integer, and a negative id addresses no slot of anything.
        run.Table.DifferentialFormats.Select(static dxf => dxf.NumberFormat).ShouldBe(
            [
                new DxfNumberFormat(null, "0.00"),
                new DxfNumberFormat(null, "0.00"),
                new DxfNumberFormat(null, "0.00"),
            ]);

        // Two of the three wrote something unreadable; the third wrote nothing and owes no warning
        // (a W2010 quotes the value, and there is none). Both name the attribute and quote what
        // they refused, which is the whole of what a reader has to go on.
        IReadOnlyList<string> refused =
        [
            .. run.Warnings
                .Where(static warning =>
                    string.Equals(warning.Code, ParseWarnings.UnknownEnumValue, StringComparison.Ordinal))
                .Select(static warning => warning.Message),
        ];

        refused.Count.ShouldBe(2);
        refused.ShouldAllBe(static message => message.Contains("/numFmt/@numFmtId", StringComparison.Ordinal));
        refused.ShouldContain(static message => message.Contains("not-a-number", StringComparison.Ordinal));
        refused.ShouldContain(static message => message.Contains("-1", StringComparison.Ordinal));

        // And none of the three reached §6.3's table, which is the confusion the two readers exist
        // to prevent: a dxf's numFmt defines nothing workbook-wide, so no cell's id resolves
        // through it and nothing is missing from the table when it does not.
        run.Table.NumberFormats.ShouldBeEmpty();
        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_malformed_diagonal_flag_in_a_dxf_is_a_claim_and_not_an_absence()
    {
        // The `Flag` helper's other arm, which is the reason it exists: it lifts ABSENCE out of
        // XmlAttributes.ReadBoolean and nothing else. A value the file wrote and wrote wrongly
        // still takes the schema default and its W2010 (OPEN-19) — and it has still claimed the
        // attribute. A helper that had returned null for the malformed case too would look
        // identical in every other test and would quietly turn a claim into "leave it alone".
        StyleRunResult run = Run(
            """<dxfs count="2"><dxf><border diagonalUp="yes" diagonalDown="0"/></dxf>"""
            + """<dxf><border/></dxf></dxfs>""");

        DxfBorder claimed = run.Table.DifferentialFormats[0].Border.ShouldNotBeNull();
        claimed.DiagonalUp.ShouldBe(false);
        claimed.DiagonalDown.ShouldBe(false);
        claimed.ClaimsNothing.ShouldBeFalse();

        // Exactly one W2010, for the one attribute that was unreadable: `diagonalDown="0"` is a
        // perfectly good `xsd:boolean` and owes nothing.
        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain("border/@diagonalUp");

        // The other border wrote neither flag, and neither is claimed.
        DxfBorder silent = run.Table.DifferentialFormats[1].Border.ShouldNotBeNull();
        silent.DiagonalUp.ShouldBeNull();
        silent.DiagonalDown.ShouldBeNull();
        silent.ClaimsNothing.ShouldBeTrue();
    }

    [Fact]
    public void A_dxfs_children_are_not_occurrences_of_the_features_that_share_their_readers()
    {
        // The cost of reusing the table readers, and the one a later refactor is most likely to
        // pay by accident: `ReadFont`, `ReadBorder` and `ReadAlignment` are now called from two
        // places, and only one of them may count. FS-09's occurrence answers "what did this file
        // declare" per FEATURE — a dxf's font is an F-STY-dxf occurrence and not an F-STY-fonts
        // one, and `_fonts.Count` driving the fonts tally is the only thing keeping that true.
        //
        // The tables assert the same claim about the model; this asserts it about the report,
        // which is the half a published warning count is read out of.
        StyleRunResult run = Run(
            """<dxfs count="3">"""
            + """<dxf><font><b/></font><border><left style="thin"/></border>"""
            + """<alignment horizontal="center"/></dxf>"""
            + """<dxf><font><i/></font><alignment vertical="top"/></dxf>"""
            + """<dxf><border><top style="thick"/></border></dxf></dxfs>""");

        // One font, one border and one fill — the tables `MinimalTables` declares, and no more.
        run.Feature(Features.F_STY_Fonts, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Feature(Features.F_STY_Borders, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Feature(Features.F_STY_Dxf, FeatureStatus.Rendered).Count.ShouldBe(3);

        // No alignment occurrence at all: §6.8's feature is "an alignment element a CELL can
        // reach" (§6 fixtures table), the xf of this part writes none, and a dxf's alignment is
        // reached through a CF rule rather than through an xf.
        run.HasFeature(Features.F_STY_Alignment, FeatureStatus.Rendered).ShouldBeFalse();

        // The falsifier for all four counts: the dxfs really did state the content, so a reader
        // that had filed any of it under the table's feature would have had something to file.
        run.Table.DifferentialFormats[0].Font.ShouldNotBeNull().Bold.ShouldBe(true);
        run.Table.DifferentialFormats[0].Alignment.ShouldNotBeNull()
            .Horizontal.ShouldBe(HorizontalAlignment.Center);
        run.Table.DifferentialFormats[2].Border.ShouldNotBeNull()
            .Top.ShouldBe(new BorderEdge(BorderStyle.Thick, null));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void Every_number_and_token_a_dxf_states_is_read_invariantly(string culture)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)". StyleTableReaderTests' own
        // culture probe declares no `dxfs` at all, so none of §6.2's tail is reached by it — and
        // the tail brings numeric surface of its own: a `numFmt`'s id, a font's `sz`, `family` and
        // `charset`, a border's flags, an alignment's `indent` and `textRotation`, and the 1-based
        // record index every one of its colour paths is built from.
        //
        // Compared against the invariant run AND stated outright, the way the other two culture
        // theories in this project are: a run that merely agreed with a silently-broken baseline
        // would still fail below.
        StyleRunResult invariant = Run(CultureProbe);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The culture has to be live for any of this to mean anything: this project sets
            // InvariantGlobalization=false, and under the repo-wide default every CultureInfo here
            // would collapse to the invariant one and the theory would pass vacuously.
            CultureInfo.CurrentCulture.Name.ShouldBe(culture);
            CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator
                .ShouldNotBe(CultureInfo.InvariantCulture.NumberFormat.NumberGroupSeparator, culture);

            StyleRunResult run = Run(CultureProbe);

            run.Table.DifferentialFormats.ShouldBe(invariant.Table.DifferentialFormats);
            run.Warnings.Select(static warning => (warning.Code, warning.Message))
                .ShouldBe(invariant.Warnings.Select(static warning => (warning.Code, warning.Message)));

            DxfRecord dxf = run.Table.DifferentialFormats[0];

            // A seven-digit id, so a group separator anywhere in the read or in the message shows.
            dxf.NumberFormat.ShouldBe(new DxfNumberFormat(1234567, "0.0"));

            // `14.5` under de-DE is not 145: the decimal point is xsd:double's and not the host's.
            DxfFont font = dxf.Font.ShouldNotBeNull();
            font.SizePt.ShouldBe(14.5);
            font.Family.ShouldBe(3);
            font.Charset.ShouldBe(1);
            font.Color.ShouldBe(Rgba.FromRgb(0x102030u));

            // xsd:boolean is case-sensitive, so `TRUE` is outside the set and takes the schema
            // default — which for `@diagonalUp` is false, and is a CLAIM of false either way.
            DxfBorder border = dxf.Border.ShouldNotBeNull();
            border.DiagonalUp.ShouldBe(false);
            border.Diagonal.ShouldBe(new BorderEdge(BorderStyle.Thick, Rgba.FromRgb(0xFF0000u)));

            CellAlignment alignment = dxf.Alignment.ShouldNotBeNull();
            alignment.Horizontal.ShouldBe(HorizontalAlignment.Fill);
            alignment.Vertical.ShouldBe(VerticalAlignment.Justify);
            alignment.Indent.ShouldBe(3);
            alignment.ReadingOrder.ShouldBe(TextReadingOrder.RightToLeft);
            alignment.TextRotation.ShouldBe(135);
            alignment.WrapText.ShouldBeTrue();
            alignment.ShrinkToFit.ShouldBeFalse();

            // And the record index inside the W2002 path, which this front introduced: `[2]` is
            // formatted from an int on every host, in ASCII digits and with no separator.
            Paths(run).ShouldBe(["dxfs/dxf[2]/font/color"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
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
