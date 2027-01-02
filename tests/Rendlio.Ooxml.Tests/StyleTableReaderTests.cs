using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="StyleTableReader"/> against hand-built style parts: FS-01 §6.1's tables and caps,
/// §6.2's xf records, §6.3's id plumbing, and FS-12 §5's W8103.
/// </summary>
public sealed class StyleTableReaderTests
{
    private const string MinimalTables =
        """<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>"""
        + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
        + """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""";

    /// <summary>
    /// A style part driving every numeric and token reading the pass makes, plus one occurrence of
    /// each warning whose message carries a value: W2007, W2001, W2010
    /// (<c>shrinkToFit="TRUE"</c>, outside <c>xsd:boolean</c>'s case-sensitive lexical space) and
    /// W2002 (the second palette entry).
    /// </summary>
    /// <remarks>
    /// The two ids are deliberately seven digits wide. <see cref="WarningMessageTable.Format"/>
    /// already formats with the invariant culture, so the width is not what makes the *culture*
    /// comparison bite — it is what makes the literal assertions below bite: a template that
    /// acquired a group separator or any culture-sensitive format specifier turns <c>1234567</c>
    /// into <c>1,234,567</c>, which a three-digit id would have hidden.
    /// </remarks>
    private const string CultureProbe =
        MinimalTables
        + """<numFmts count="1"><numFmt numFmtId="164" formatCode="0.0"/></numFmts>"""
        + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
        + """<cellXfs count="2">"""
        + """<xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="1234567">"""
        + """<alignment horizontal="fill" vertical="justify" wrapText="true" shrinkToFit="TRUE" """
        + """indent="3" readingOrder="2" textRotation="135"/></xf>"""
        + """<xf numFmtId="7654321" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs>"""
        + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>"""
        + """<colors><indexedColors><rgbColor rgb="FF102030"/><rgbColor rgb="nope"/>"""
        + """</indexedColors></colors>""";

    [Fact]
    public void A_workbook_with_no_style_part_gets_the_synthetic_defaults()
    {
        // §6.1: "Missing styles.xml → synthetic defaults". Silently — a file that declares no
        // styles renders every cell in the default format faithfully, so there is nothing to say.
        // The font is the body typeface of the theme Excel gives such a workbook (§6.7.3), in 11 pt.
        StyleRunResult run = StyleRun.Build(StylePackage.WithoutStyles());

        run.Fault.ShouldBeNull();
        run.Table.CellFormats.ShouldBe(StyleTable.Synthetic.CellFormats);
        run.Table.Fonts.ShouldHaveSingleItem().ShouldBe(FontRecord.Default with
        {
            Name = "Aptos Narrow",
            SizePt = 11.0,
            Color = Rgba.Black,
            ColorKind = FontColorKind.ThemeText,
            Scheme = FontScheme.Minor,
        });
        run.Table.HasFontOfNewWorkbook.ShouldBeTrue();
        run.Warnings.ShouldBeEmpty();
        run.HasFeature(Features.F_STY_XfResolution, FeatureStatus.Rendered).ShouldBeFalse();
        run.HasFeature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    /// <summary>
    /// FS-03 §16.1: the words before the notes at the end of a sheet are bold only with the first font of a new workbook,
    /// as the file states it. Excel 16.0.20625 printed a workbook for each row.
    /// </summary>
    /// <param name="stated">What the file states.</param>
    /// <param name="instead">What stands there instead.</param>
    /// <param name="expected">Whether it is that font.</param>
    [Theory]
    [InlineData("", "", true)]
    [InlineData("<sz ", "<b val=\"0\"/><sz ", true)]
    [InlineData("theme=\"1\"", "theme=\"1\" tint=\"0\"", true)]
    [InlineData("<sz ", "<b/><sz ", false)]
    [InlineData("<sz ", "<i/><sz ", false)]
    [InlineData("<sz ", "<u/><sz ", false)]
    [InlineData("<sz ", "<strike/><sz ", false)]
    [InlineData("<scheme", "<charset val=\"238\"/><scheme", false)]
    [InlineData("\"11\"", "\"10\"", false)]
    [InlineData("\"11\"", "\"12\"", false)]
    [InlineData("theme=\"1\"", "theme=\"0\"", false)]
    [InlineData("theme=\"1\"", "theme=\"3\"", false)]
    [InlineData("theme=\"1\"", "rgb=\"FF000000\"", false)]
    [InlineData("<color theme=\"1\"/>", "", false)]
    [InlineData("Aptos Narrow", "Calibri", false)]
    [InlineData("<family val=\"2\"/>", "<family val=\"3\"/>", false)]
    [InlineData("<family val=\"2\"/>", "", false)]
    [InlineData("minor", "major", false)]
    [InlineData("<scheme val=\"minor\"/>", "", false)]
    public void Only_the_font_that_Excel_gives_a_new_workbook_is_that_font(string stated, string instead, bool expected)
    {
        const string font = """<font><sz val="11"/><color theme="1"/><name val="Aptos Narrow"/><family val="2"/><scheme val="minor"/></font>""";
        string changed = stated.Length == 0 ? font : font.Replace(stated, instead, StringComparison.Ordinal);

        StyleRun.Build(StylePackage.With($"<fonts>{changed}<font/></fonts>")).Table.HasFontOfNewWorkbook.ShouldBe(expected);
    }

    [Fact]
    public void A_malformed_style_part_is_a_required_part_failure()
    {
        // §1.4 lists styles among the required parts, so an XmlException there is W1004, exit 3 —
        // not the W1005 skip an optional part takes.
        byte[] container = StylePackage.With(MinimalTables + "<cellXfs><xf/>");

        StyleRunResult run = StyleRun.Build(container);

        run.FaultCode.ShouldBe(ParseWarnings.MalformedRequiredPart);
        run.ExitCode.ShouldBe(3);
        run.Status.ShouldBe(ReportStatus.InvalidInput);
    }

    [Fact]
    public void The_slot_counts_come_from_the_elements_and_not_from_the_count_attributes()
    {
        // §6.1 needs the tables so an xf's ids can be range-checked, and a @count a producer got
        // wrong must not become the range. Every @count below disagrees with what follows it.
        string body =
            """<fonts count="9"><font/><font/></fonts>"""
            + """<fills count="0"><fill/><fill/><fill/></fills>"""
            + """<borders count="7"><border/></borders>"""
            + StylePackage.CellFormats(1)
            + """<dxfs count="1"><dxf/><dxf/><dxf/><dxf/></dxfs>"""
            + """<tableStyles count="0" defaultTableStyle="TableStyleMedium2"><tableStyle name="a"/></tableStyles>""";

        StyleTable table = StyleRun.Build(StylePackage.With(body)).Table;

        table.FontCount.ShouldBe(2);
        table.FillCount.ShouldBe(3);
        table.BorderCount.ShouldBe(1);
        table.DifferentialFormatCount.ShouldBe(4);
        table.TableStyleCount.ShouldBe(1);
    }

    [Fact]
    public void A_record_is_matched_only_inside_the_table_that_owns_it()
    {
        // `numFmt` is a child of `numFmts` and of every `dxf`; `xf` means one thing inside
        // `cellXfs` and another inside `cellStyleXfs`. A name-keyed walk would read all of them the
        // same way, which is why the walk is depth-keyed.
        string body = MinimalTables
            + """<numFmts count="1"><numFmt numFmtId="164" formatCode="0.0"/></numFmts>"""
            + """<cellStyleXfs count="1"><xf numFmtId="1" fontId="1" fillId="0" borderId="0"/></cellStyleXfs>"""
            + StylePackage.CellFormats("""<xf numFmtId="2" fontId="0" fillId="0" borderId="0" xfId="0"/>""")
            + StylePackage.NormalStyle
            + """<dxfs count="1"><dxf><numFmt numFmtId="165" formatCode="&quot;NOPE&quot;0"/></dxf></dxfs>""";

        StyleTable table = StyleRun.Build(StylePackage.With(body)).Table;

        table.NumberFormats.Keys.ShouldBe([164]);
        table.CellFormats.ShouldHaveSingleItem().NumberFormatId.ShouldBe(2);
        table.NamedFormats.ShouldHaveSingleItem().NumberFormatId.ShouldBe(1);

        // The dxf's own numFmt is the differential format's (§6.2), never the workbook's (§6.3):
        // one is a per-property override and the other maps an id for every cell that names it.
        table.DifferentialFormatCount.ShouldBe(1);
        table.DifferentialFormats.ShouldHaveSingleItem().NumberFormat
            .ShouldBe(new DxfNumberFormat(165, "\"NOPE\"0"));
    }

    [Fact]
    public void Markup_in_a_namespace_this_module_does_not_read_is_consumed_whole()
    {
        // §2.3: unknown markup is ignored — and ignoring an element is not stepping over it. An xf
        // one level inside a producer's own element is not a child of cellXfs and must not be
        // counted as one (the reading FS-01 OPEN-23 (f) records for the worksheet part).
        string body = MinimalTables
            + """<cellXfs count="2"><xf/><xf numFmtId="3" fontId="0" fillId="0" borderId="0" xfId="0"/>"""
            + """<foo:ext><xf numFmtId="9" fontId="0" fillId="0" borderId="0" xfId="0"/></foo:ext></cellXfs>"""
            + """<foo:ext><cellStyles count="1"><cellStyle name="Ghost" xfId="0" builtinId="0"/></cellStyles></foo:ext>""";

        StyleTable table = StyleRun.Build(StylePackage.With(body)).Table;

        table.CellFormats.Select(static format => format.NumberFormatId).ShouldBe([0, 3]);
        table.NamedStyles.ShouldBeEmpty();
    }

    [Fact]
    public void A_cell_format_carries_the_four_ids_and_the_two_child_elements()
    {
        string body = MinimalTables + StylePackage.CellFormats(
            """<xf numFmtId="164" fontId="2" fillId="3" borderId="4" xfId="0">"""
            + """<alignment horizontal="right" vertical="top" wrapText="1" shrinkToFit="1" indent="3" """
            + """readingOrder="2" textRotation="135"/>"""
            + """<protection locked="0" hidden="1"/></xf>""") + StylePackage.NormalStyle;

        CellFormat format = StyleRun.Build(StylePackage.With(body)).Table.Resolve(0);

        format.ShouldBe(new CellFormat(
            NumberFormatId: 164,
            FontId: 2,
            FillId: 3,
            BorderId: 4,
            new CellAlignment(
                HorizontalAlignment.Right,
                VerticalAlignment.Top,
                WrapText: true,
                ShrinkToFit: true,
                Indent: 3,
                TextReadingOrder.RightToLeft,
                TextRotation: 135),
            new CellProtection(Locked: false, Hidden: true),
            StyleXfId: 0));
    }

    [Fact]
    public void An_absent_group_takes_the_schema_default_and_not_the_named_style()
    {
        // §6.2 after OPEN-1: "Effective format = cellXfs[s] alone." The cellStyleXfs record below
        // is loud in all six groups and the cellXfs entry states none of them.
        string body = MinimalTables
            + """<numFmts count="1"><numFmt numFmtId="164" formatCode="&quot;MASTER&quot;0.0"/></numFmts>"""
            + """<cellStyleXfs count="1"><xf numFmtId="164" fontId="1" fillId="1" borderId="1">"""
            + """<alignment horizontal="center" vertical="top"/><protection locked="0" hidden="1"/>"""
            + """</xf></cellStyleXfs>"""
            + StylePackage.CellFormats("""<xf xfId="0"/>""")
            + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""";

        CellFormat format = StyleRun.Build(StylePackage.With(body)).Table.Resolve(0);

        format.ShouldBe(CellFormat.Default with { StyleXfId = 0 });
    }

    [Fact]
    public void An_empty_alignment_element_is_the_schema_default()
    {
        // §6.2: "an element present but empty equals the default, so the useful test is
        // per-attribute, not per-element".
        string body = MinimalTables + StylePackage.CellFormats("""<xf xfId="0"><alignment/><protection/></xf>""");

        CellFormat format = StyleRun.Build(StylePackage.With(body)).Table.Resolve(0);

        format.Alignment.ShouldBe(CellAlignment.Default);
        format.Protection.ShouldBe(CellProtection.Default);
    }

    [Fact]
    public void A_protection_element_that_states_only_hidden_keeps_locked_true()
    {
        // The one schema default in §6.2's list that is not false.
        string body = MinimalTables + StylePackage.CellFormats("""<xf xfId="0"><protection hidden="1"/></xf>""")
            + StylePackage.NormalStyle;

        StyleRun.Build(StylePackage.With(body)).Table.Resolve(0).Protection
            .ShouldBe(new CellProtection(Locked: true, Hidden: true));
    }

    [Theory]
    [InlineData("""horizontal="sideways" """, "alignment/@horizontal", "sideways")]
    [InlineData("""vertical="middle" """, "alignment/@vertical", "middle")]
    [InlineData("""readingOrder="3" """, "alignment/@readingOrder", "3")]
    [InlineData("""readingOrder="ltr" """, "alignment/@readingOrder", "ltr")]
    [InlineData("""textRotation="181" """, "alignment/@textRotation", "181")]
    [InlineData("""textRotation="254" """, "alignment/@textRotation", "254")]
    [InlineData("""wrapText="True" """, "alignment/@wrapText", "True")]
    public void An_alignment_value_outside_its_declared_set_is_W2010_and_the_default(
        string attribute,
        string path,
        string value)
    {
        // §6.8: "Unknown enum values → attribute dropped + W2010" — and OPEN-19's reading extends
        // it to the numeric attributes, whose lexical space is the same kind of declared set.
        string body = MinimalTables
            + StylePackage.CellFormats(FormattableString.Invariant($"""<xf xfId="0"><alignment {attribute}/></xf>"""));

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.Resolve(0).Alignment.ShouldBe(CellAlignment.Default);
        run.Warning(ParseWarnings.UnknownEnumValue).Message
            .ShouldBe(FormattableString.Invariant($"Unknown enum value '{value}' on {path}; default used."));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(CellAlignment.StackedRotation)]
    public void The_rotations_section_6_8_admits_are_kept(int rotation)
    {
        string body = MinimalTables + StylePackage.CellFormats(FormattableString.Invariant(
            $"""<xf xfId="0"><alignment textRotation="{rotation}"/></xf>""")) + StylePackage.NormalStyle;

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.Resolve(0).Alignment.TextRotation.ShouldBe(rotation);
        run.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
    }

    [Fact]
    public void An_xf_with_no_xfId_records_no_named_style_membership()
    {
        string body = MinimalTables + StylePackage.CellFormats("""<xf numFmtId="0"/>""");

        StyleRun.Build(StylePackage.With(body)).Table.Resolve(0).StyleXfId.ShouldBeNull();
    }

    [Fact]
    public void An_out_of_range_xfId_is_W2007_and_changes_no_formatting()
    {
        // §6.2: "@xfId is a style-membership back-pointer, not a resolution input … An out-of-range
        // @xfId is therefore recorded with W2007 and has no effect on the resolved format."
        string body = MinimalTables
            + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
            + StylePackage.CellFormats("""<xf numFmtId="7" fontId="0" fillId="0" borderId="0" xfId="99"/>""")
            + StylePackage.NormalStyle;

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warning(ParseWarnings.XfIdOutOfRange).Message
            .ShouldBe("xfId 99 out of range; named-style membership unresolved (no effect on formatting).");
        run.Table.Resolve(0).ShouldBe(CellFormat.Default with { NumberFormatId = 7, StyleXfId = 99 });

        // No effect on formatting means no approximation either: the resolution was faithful.
        run.Feature(Features.F_STY_XfResolution, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.HasFeature(Features.F_STY_XfResolution, FeatureStatus.Approximated).ShouldBeFalse();
    }

    [Fact]
    public void One_out_of_range_xfId_repeated_is_reported_once()
    {
        // The same unresolved reference on a thousand xfs is one fact about the file. Distinct
        // values are reported separately, in ascending order.
        string body = MinimalTables
            + """<cellStyleXfs count="1"><xf/></cellStyleXfs>"""
            + StylePackage.CellFormats(
                """<xf xfId="99"/>""",
                """<xf xfId="99"/>""",
                """<xf xfId="7"/>""",
                """<xf xfId="0"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Count(ParseWarnings.XfIdOutOfRange).ShouldBe(2);
        run.Warnings
            .Where(warning => string.Equals(warning.Code, ParseWarnings.XfIdOutOfRange, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldBe([
                "xfId 7 out of range; named-style membership unresolved (no effect on formatting).",
                "xfId 99 out of range; named-style membership unresolved (no effect on formatting).",
            ]);
    }

    [Fact]
    public void A_custom_number_format_overrides_a_built_in_id_silently()
    {
        // §6.3: "Custom numFmts/numFmt entries map id → code and override the built-in table on
        // collision (valid per ECMA-376; no warning)."
        string body = MinimalTables
            + """<numFmts count="1"><numFmt numFmtId="5" formatCode="&quot;OWN&quot;0.0"/></numFmts>"""
            + StylePackage.CellFormats("""<xf numFmtId="5" xfId="0"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.TryGetNumberFormatCode(5, out string? code).ShouldBeTrue();
        code.ShouldBe("\"OWN\"0.0");
        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void A_numFmtId_that_names_nothing_is_W2001_and_General()
    {
        // §6.3: "Effective id resolution: custom table first, then the FS-02 §16 built-in table,
        // else W2001 + General."
        string body = MinimalTables + StylePackage.CellFormats("""<xf numFmtId="300" xfId="0"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warning(ParseWarnings.UnknownNumberFormatId).Message.ShouldBe("Unknown numFmtId 300; General used.");
        run.Table.IsKnownNumberFormatId(300).ShouldBeFalse();
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Approximated).Detail
            .ShouldBe(StyleTableReader.UnknownNumberFormatDetail);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void One_unknown_numFmtId_shared_by_several_xfs_is_reported_once_per_id()
    {
        string body = MinimalTables + StylePackage.CellFormats(
            """<xf numFmtId="300" xfId="0"/>""",
            """<xf numFmtId="300" xfId="0"/>""",
            """<xf numFmtId="200" xfId="0"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warnings
            .Where(w => string.Equals(w.Code, ParseWarnings.UnknownNumberFormatId, StringComparison.Ordinal))
            .Select(static w => w.Message)
            .ShouldBe(["Unknown numFmtId 200; General used.", "Unknown numFmtId 300; General used."]);
    }

    [Fact]
    public void One_fallback_numFmtId_shared_by_several_xfs_is_reported_once_per_id()
    {
        // FS-02 §16's "emit W2103 once per id", against the case that tells the two readings apart:
        // three xfs naming id 27. STY/numfmt-builtin-ids writes exactly one xf per id, so a reader
        // that reported per *referencing xf* rather than per distinct id would pass that fixture
        // and put three copies of one sentence in a real workbook's report.
        string body = MinimalTables + StylePackage.CellFormats(
            """<xf numFmtId="27"/>""",
            """<xf numFmtId="27"/>""",
            """<xf numFmtId="23"/>""",
            """<xf numFmtId="27"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        Approximations(run).ShouldBe([
            "Number format 23 approximated with 'General'",
            "Number format 27 approximated with 'm/d/yyyy'",
        ]);
        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
        run.Feature(Features.F_NUM_Builtin, FeatureStatus.Approximated).Count.ShouldBe(1);
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_custom_entry_for_a_reserved_id_takes_it_off_the_W2103_path_entirely()
    {
        // §6.3's step 1 wins over step 2 whichever arm step 2 would have taken, so a workbook that
        // redefines a reserved id has nothing approximated about it: no W2103, and no F-NUM-builtin
        // occurrence at all — not an `approximated` one with a zero count, and not a `rendered` one
        // vouching for a code this stage never formats. STY/numfmt-builtin-ids overrides id 5,
        // which §16 pins, so the fixture cannot distinguish this from "custom beats pinned".
        string body = MinimalTables
            + """<numFmts count="1"><numFmt numFmtId="27" formatCode="yyyy"/></numFmts>"""
            + StylePackage.CellFormats("""<xf numFmtId="27"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.TryGetNumberFormatCode(27, out string? code).ShouldBeTrue();
        code.ShouldBe("yyyy");
        run.Warnings.ShouldBeEmpty();
        run.HasFeature(Features.F_NUM_Builtin, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_NUM_Builtin, FeatureStatus.Rendered).ShouldBeFalse();
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void An_unknown_id_and_a_fallback_id_each_take_only_their_own_code()
    {
        // The ladder answers both questions from one walk, which is what keeps an id from carrying
        // both codes or neither. So the two arms are asserted together and by count: W2001 names
        // 300 and only 300, W2103 names 27 and only 27, and the two features are graded from
        // different arms — F-STY-numfmt-table `approximated` for the id that mapped to nothing,
        // F-NUM-builtin `approximated` for the id that mapped to a substitute.
        string body = MinimalTables + StylePackage.CellFormats(
            """<xf numFmtId="27"/>""",
            """<xf numFmtId="300"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warning(ParseWarnings.UnknownNumberFormatId).Message
            .ShouldBe("Unknown numFmtId 300; General used.");
        Approximations(run).ShouldBe(["Number format 27 approximated with 'm/d/yyyy'"]);
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Approximated).Detail
            .ShouldBe(StyleTableReader.UnknownNumberFormatDetail);

        run.Feature(Features.F_NUM_Builtin, FeatureStatus.Approximated).Detail
            .ShouldBe(StyleTableReader.ApproximatedNumberFormatDetail);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_regional_built_in_id_is_reported_and_is_no_approximation()
    {
        // FS-02 §16.3: every id whose code Excel composes from the machine. The file states no code,
        // so the printed one departs from nothing in it: the warning stays, no occurrence, exit 0.
        int[] ids = [.. BuiltInFormatCodes.MachineComposedIds.Order()];
        string body = MinimalTables + StylePackage.CellFormats(
            [.. ids.Select(static id => FormattableString.Invariant($"<xf numFmtId=\"{id}\"/>"))]);

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warnings.Select(static warning => (warning.Code, warning.Severity)).ShouldBe(
            ids.Select(static _ => (NumberFormatWarnings.BuiltInMachineComposed, WarningSeverity.Info)));
        run.HasFeature(Features.F_NUM_Builtin, FeatureStatus.Approximated).ShouldBeFalse();
        run.HasFeature(Features.F_NUM_Builtin, FeatureStatus.Rendered).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_numFmtId_only_a_cellStyleXfs_entry_names_is_reported_by_neither_code()
    {
        // The ids §6.3 resolves are `cellXfs`' alone — "a cellStyleXfs entry never reaches a cell
        // (§6.2), so warning about its id would report a substitution that never happens" — and
        // that exclusion is the set W2103's "once per distinct id" counts over, so it decides the
        // cardinality as much as the dedup does. It is also *not* the rule this same part follows
        // for fills, which count a cellStyleXfs reference deliberately (OPEN-29 (k), pinned by
        // FillReaderTests.A_cellStyleXfs_reference_is_enough_to_make_a_fill_selectable).
        //
        // `A_named_styles_number_format_is_not_checked` already states the rule for the W2001 arm,
        // with the same id 300 below. What it cannot state is the arm §6.3 added: an id the named
        // table alone reaches now has a *second* reportable outcome, and the silence owed to it is
        // a missing warning plus a missing F-NUM-builtin occurrence plus exit 0, none of which a
        // `Has(W2001)` check can see. Both ids sit in one part so the two arms are claimed against
        // the same read.
        string body = MinimalTables
            + """<cellStyleXfs count="2"><xf numFmtId="27" fontId="0" fillId="0" borderId="0"/>"""
            + """<xf numFmtId="300" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
            + StylePackage.CellFormats("""<xf numFmtId="0" xfId="0"/>""")
            + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        // One id from each reportable arm, so a reader that counted the named table would be loud
        // twice over, in two different codes.
        run.Fault.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
        run.HasFeature(Features.F_NUM_Builtin, FeatureStatus.Approximated).ShouldBeFalse();
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_W2103s_of_one_read_ascend_by_id_and_do_not_move_on_a_second_read()
    {
        // §6.3: "each is reported once per distinct numFmtId per conversion, ascending". Written
        // against a part whose xfs are in no order at all, since a reader that echoed document
        // order would look ascending on any workbook a generator wrote. Twice over the same bytes
        // for FS-00 §3 R4: a report whose warning order moved between runs would make two
        // conversions of one file differ in a way no later stage can normalise.
        // Ids 41 and 44 sat here until §16 pinned them; ids 50 and 33 replace them, and are better
        // for the purpose than the pair they replace — 33 aliases id 21 rather than id 14, and 50
        // is above the implicit range, so the five ids now span every alias group §16.2 has.
        string body = MinimalTables + StylePackage.CellFormats(
            """<xf numFmtId="50"/>""",
            """<xf numFmtId="27"/>""",
            """<xf numFmtId="33"/>""",
            """<xf numFmtId="23"/>""",
            """<xf numFmtId="36"/>""");

        byte[] container = StylePackage.With(body);

        IReadOnlyList<string> first = Approximations(StyleRun.Build(container));

        first.ShouldBe([
            "Number format 23 approximated with 'General'",
            "Number format 27 approximated with 'm/d/yyyy'",
            "Number format 33 approximated with 'h:mm:ss'",
            "Number format 36 approximated with 'm/d/yyyy'",
            "Number format 50 approximated with 'm/d/yyyy'",
        ]);
        Approximations(StyleRun.Build(container)).ShouldBe(first);

        // The second code the same walk emits, on the same rule and over the same bytes. Four of
        // the five ids owe it — 23 aliases id 0, which no regional setting moves — so this list is
        // not a copy of the one above with a different template, and an emitter that ordered its
        // two loops differently would show up here rather than nowhere.
        IReadOnlyList<string> composed = MachineComposed(StyleRun.Build(container));

        composed.ShouldBe([
            "Built-in numFmtId 27 has no single code; pinned to 'm/d/yyyy'",
            "Built-in numFmtId 33 has no single code; pinned to 'h:mm:ss'",
            "Built-in numFmtId 36 has no single code; pinned to 'm/d/yyyy'",
            "Built-in numFmtId 50 has no single code; pinned to 'm/d/yyyy'",
        ]);
        MachineComposed(StyleRun.Build(container)).ShouldBe(composed);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_W2103_wording_does_not_move_with_the_ambient_culture(string culture)
    {
        // W2103's template interpolates an id, and FS-01 §7 allows no locale reads. The id is
        // deliberately in the four digits an `ar-SA` or `de-DE` group separator would reach —
        // there is no such built-in id, so the reserved one beside it carries the numeral-shape
        // half and a custom id carries the width half through W2001's own template.
        string body = MinimalTables + StylePackage.CellFormats(
            """<xf numFmtId="36"/>""",
            """<xf numFmtId="1234"/>""");

        byte[] container = StylePackage.With(body);
        IReadOnlyList<string> invariant = Approximations(StyleRun.Build(container));

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The same guard the CultureProbe theory makes: InvariantGlobalization would collapse
            // every culture here and the theory would pass without testing anything.
            CultureInfo.CurrentCulture.Name.ShouldBe(culture);

            StyleRunResult run = StyleRun.Build(container);

            Approximations(run).ShouldBe(invariant);
            Approximations(run).ShouldBe(["Number format 36 approximated with 'm/d/yyyy'"]);
            run.Warning(ParseWarnings.UnknownNumberFormatId).Message
                .ShouldBe("Unknown numFmtId 1234; General used.");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_existence_check_does_not_depend_on_which_table_came_first(bool numberFormatsFirst)
    {
        // §6.3's check is asked of the finished table, not of whatever had been read when the xf
        // went by. Written the other way round it would report W2001 for an id the very same
        // StyleTable answers `true` for — a report contradicting the table it was built beside.
        // CT_Stylesheet's sequence does put numFmts first; this reader is order-agnostic
        // everywhere else and stays so here.
        const string numberFormats = """<numFmts count="1"><numFmt numFmtId="164" formatCode="0.0"/></numFmts>""";

        // No @xfId: the body declares no cellStyleXfs, and a membership pointer into a table that
        // is not there would raise a W2007 this case is not about.
        string cellFormats = StylePackage.CellFormats("""<xf numFmtId="164"/>""");
        string body = MinimalTables
            + (numberFormatsFirst ? numberFormats + cellFormats : cellFormats + numberFormats);

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warnings.ShouldBeEmpty();
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Table.IsKnownNumberFormatId(164).ShouldBeTrue();
        run.Table.TryGetNumberFormatCode(164, out string? code).ShouldBeTrue();
        code.ShouldBe("0.0");
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_named_styles_number_format_is_not_checked()
    {
        // §6.2 makes cellStyleXfs unreachable from a cell's format, so an id there is never
        // substituted for and warning about it would report a fallback that never happens.
        string body = MinimalTables
            + """<cellStyleXfs count="1"><xf numFmtId="300"/></cellStyleXfs>"""
            + StylePackage.CellFormats("""<xf numFmtId="0" xfId="0"/>""");

        StyleRun.Build(StylePackage.With(body)).Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
    }

    [Fact]
    public void The_later_of_two_numFmt_entries_for_one_id_wins()
    {
        // §6.3 states no rule; the later element wins, which is the reading FS-01 OPEN-23 (d)
        // already took for two elements declaring the same thing (OPEN-28).
        string body = MinimalTables
            + """<numFmts count="2"><numFmt numFmtId="164" formatCode="FIRST"/>"""
            + """<numFmt numFmtId="164" formatCode="SECOND"/></numFmts>"""
            + StylePackage.CellFormats(1);

        StyleRun.Build(StylePackage.With(body)).Table.TryGetNumberFormatCode(164, out string? code).ShouldBeTrue();
        code.ShouldBe("SECOND");
    }

    [Fact]
    public void A_numFmt_with_no_formatCode_declares_nothing()
    {
        string body = MinimalTables
            + """<numFmts count="1"><numFmt numFmtId="164"/></numFmts>"""
            + StylePackage.CellFormats("""<xf numFmtId="164" xfId="0"/>""");

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.NumberFormats.ShouldBeEmpty();
        run.Warning(ParseWarnings.UnknownNumberFormatId).Message.ShouldBe("Unknown numFmtId 164; General used.");
    }

    [Fact]
    public void The_Normal_style_is_the_entry_of_builtinId_zero()
    {
        string body = MinimalTables
            + """<cellStyleXfs count="2"><xf fontId="4"/><xf fontId="9"/></cellStyleXfs>"""
            + StylePackage.CellFormats(1)
            + """<cellStyles count="2"><cellStyle name="Heading 1" xfId="0" builtinId="16"/>"""
            + """<cellStyle name="Normal" xfId="1" builtinId="0"/></cellStyles>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.NormalStyle.ShouldBe(new NamedCellStyle("Normal", 1, 0));
        run.Table.NamedStyles.Select(static style => style.Name).ShouldBe(["Heading 1", "Normal"]);
    }

    [Fact]
    public void A_Normal_style_whose_xfId_addresses_nothing_is_W2007()
    {
        string body = MinimalTables
            + """<cellStyleXfs count="1"><xf fontId="4"/></cellStyleXfs>"""
            + StylePackage.CellFormats(1)
            + """<cellStyles count="1"><cellStyle name="Normal" xfId="42" builtinId="0"/></cellStyles>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warning(ParseWarnings.XfIdOutOfRange).Message.ShouldStartWith("xfId 42 out of range");
    }

    [Fact]
    public void A_cellStyle_with_no_name_is_still_the_Normal_style_if_it_says_so()
    {
        // §6.1's rule keys on @builtinId, not on @name, so a nameless entry serves it.
        string body = MinimalTables
            + """<cellStyleXfs count="2"><xf fontId="4"/><xf fontId="9"/></cellStyleXfs>"""
            + StylePackage.CellFormats(1)
            + """<cellStyles count="1"><cellStyle xfId="1" builtinId="0"/></cellStyles>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.NamedStyles.ShouldHaveSingleItem().ShouldBe(new NamedCellStyle(null, 1, 0));
        run.Table.NormalStyle.ShouldNotBeNull().Name.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_cellStyle_whose_xfId_is_unreadable_states_no_membership()
    {
        // The same attribute name reads the same way on both tables: `xf/@xfId` outside its lexical
        // space is "states none" (W2010 + null), and so is `cellStyle/@xfId`. Reading it as 0 would
        // let a malformed value silently address a real record (FS-01 OPEN-28).
        string body = MinimalTables
            + """<cellStyleXfs count="2"><xf fontId="4"/><xf fontId="9"/></cellStyleXfs>"""
            + StylePackage.CellFormats(1)
            + """<cellStyles count="1"><cellStyle name="Normal" xfId="one" builtinId="0"/></cellStyles>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warning(ParseWarnings.UnknownEnumValue).Message
            .ShouldBe("Unknown enum value 'one' on cellStyle/@xfId; default used.");
        run.Table.NormalStyle.ShouldNotBeNull().StyleXfId.ShouldBeNull();

        // And no W2007, because the attribute addresses nothing rather than something out of range.
        run.Has(ParseWarnings.XfIdOutOfRange).ShouldBeFalse();
    }

    [Fact]
    public void A_style_part_that_declares_no_cellXfs_still_resolves_xf_zero()
    {
        // The part states no cell format at all, so §6.1's synthetic xf 0 stands in — the same
        // reading as a missing part. Without it every cell in the workbook would resolve through
        // the out-of-range arm and be reported as addressing nothing (FS-01 OPEN-28).
        StyleTable table = StyleRun.Build(StylePackage.With(MinimalTables)).Table;

        table.CellFormats.ShouldHaveSingleItem().ShouldBe(CellFormat.Default);
        table.TryResolve(0, out CellFormat format).ShouldBeTrue();
        format.ShouldBe(CellFormat.Default);
    }

    [Fact]
    public void An_indexedColors_list_overrides_the_palette_from_index_zero_upward()
    {
        // §6.7.1: "replaces the palette from index 0 upward in file order; missing tail entries
        // keep the defaults". Index 8 is the falsifier — the default palette repeats 0–7 at 8–15.
        string body = MinimalTables
            + StylePackage.CellFormats(1)
            + """<colors><indexedColors><rgbColor rgb="FF102030"/><rgbColor rgb="FF203040"/>"""
            + """</indexedColors></colors>""";

        IndexedPalette palette = StyleRun.Build(StylePackage.With(body)).Table.Palette;

        palette.Table[0].ShouldBe(Rgba.FromRgb(0x10_2030u));
        palette.Table[1].ShouldBe(Rgba.FromRgb(0x20_3040u));
        palette.Table[2].ShouldBe(IndexedPalette.Default.Table[2]);
        palette.Table[8].ShouldBe(IndexedPalette.Default.Table[8]);
    }

    [Fact]
    public void A_malformed_palette_entry_is_W2002_and_keeps_its_position()
    {
        // §6.7 rule 2's code for a colour that names nothing. Dropping the entry instead would
        // shift every later one onto the wrong index (FS-01 OPEN-28).
        string body = MinimalTables
            + StylePackage.CellFormats(1)
            + """<colors><indexedColors><rgbColor rgb="FF102030"/><rgbColor rgb="nope"/>"""
            + """<rgbColor rgb="FF304050"/></indexedColors></colors>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        // The 1-based position is part of the place FS-09 §5 lets the message name, and it is what
        // stops n bad entries producing n byte-identical warnings.
        run.Warning(ParseWarnings.InvalidColour).Message
            .ShouldBe("Invalid colour on colors/indexedColors/rgbColor[2]; default substituted.");
        run.Table.Palette.Table[0].ShouldBe(Rgba.FromRgb(0x10_2030u));
        run.Table.Palette.Table[1].ShouldBe(IndexedPalette.Default.Table[1]);
        run.Table.Palette.Table[2].ShouldBe(Rgba.FromRgb(0x30_4050u));
    }

    [Fact]
    public void Two_malformed_palette_entries_are_two_distinguishable_warnings()
    {
        string body = MinimalTables
            + StylePackage.CellFormats(1)
            + """<colors><indexedColors><rgbColor rgb="nope"/><rgbColor rgb="FF203040"/>"""
            + """<rgbColor rgb=""/></indexedColors></colors>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Warnings
            .Where(w => string.Equals(w.Code, ParseWarnings.InvalidColour, StringComparison.Ordinal))
            .Select(static w => w.Message)
            .ShouldBe([
                "Invalid colour on colors/indexedColors/rgbColor[1]; default substituted.",
                "Invalid colour on colors/indexedColors/rgbColor[3]; default substituted.",
            ]);

        run.Table.Palette.Table[0].ShouldBe(IndexedPalette.Default.Table[0]);
        run.Table.Palette.Table[1].ShouldBe(Rgba.FromRgb(0x20_3040u));
        run.Table.Palette.Table[2].ShouldBe(IndexedPalette.Default.Table[2]);
    }

    [Fact]
    public void An_indexedColors_list_longer_than_the_palette_reports_its_tail_and_drops_it()
    {
        // OPEN-21 (g)'s shape — "an indexedColors list longer than the 64-entry palette" — reached
        // through the real reader rather than through IndexedPalette.WithOverride, and with the
        // last entry malformed so the reader's own past-the-table fallback runs. Nothing here may
        // throw: an unbounded list is markup a hostile file can write, and the entries past index
        // 63 are dropped (64/65 are system colours, not palette entries).
        var list = new StringBuilder("""<colors><indexedColors>""");
        for (int index = 0; index < IndexedPalette.TableSize; index++)
        {
            list.Append("""<rgbColor rgb="FF102030"/>""");
        }

        list.Append("""<rgbColor rgb="nope"/></indexedColors></colors>""");

        StyleRunResult run = StyleRun.Build(
            StylePackage.With(MinimalTables + StylePackage.CellFormats(1) + list.ToString()));

        run.Fault.ShouldBeNull();

        // The position is still the file's own, 1-based, even though the entry names no palette slot.
        run.Warning(ParseWarnings.InvalidColour).Message
            .ShouldBe("Invalid colour on colors/indexedColors/rgbColor[65]; default substituted.");

        IndexedPalette palette = run.Table.Palette;
        palette.Table.Count.ShouldBe(IndexedPalette.TableSize);
        palette.Table[IndexedPalette.TableSize - 1].ShouldBe(Rgba.FromRgb(0x10_2030u));
    }

    [Fact]
    public void Every_malformed_entry_past_the_palette_is_named_by_its_own_place()
    {
        // What the reader keeps stops growing at 64, so the place it names is the one it counted and not the
        // length of what it kept.
        string list = "<colors><indexedColors>"
            + string.Concat(Enumerable.Repeat("""<rgbColor rgb="FF102030"/>""", IndexedPalette.TableSize))
            + """<rgbColor rgb="nope"/><rgbColor rgb="FF102030"/><rgbColor rgb="nope"/></indexedColors></colors>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(MinimalTables + StylePackage.CellFormats(1) + list));

        run.Report.Warnings.Where(static warning => warning.Code == ParseWarnings.InvalidColour)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Invalid colour on colors/indexedColors/rgbColor[65]; default substituted.",
                "Invalid colour on colors/indexedColors/rgbColor[67]; default substituted.",
            ]);
        run.Table.Palette.Table.Count.ShouldBe(IndexedPalette.TableSize);
    }

    [Fact]
    public void A_workbook_with_no_colors_element_keeps_the_default_palette()
    {
        StyleRun.Build(StylePackage.With(MinimalTables + StylePackage.CellFormats(1)))
            .Table.Palette.ShouldBeSameAs(IndexedPalette.Default);
    }

    [Fact]
    public void An_mruColors_list_is_not_a_palette_override()
    {
        // §6.7.1 names `indexedColors`; `mruColors` is the UI's recently-used swatches and
        // replaces nothing.
        string body = MinimalTables
            + StylePackage.CellFormats(1)
            + """<colors><mruColors><color rgb="FF102030"/></mruColors></colors>""";

        StyleRun.Build(StylePackage.With(body)).Table.Palette.ShouldBeSameAs(IndexedPalette.Default);
    }

    [Fact]
    public void More_cellXfs_records_than_the_cap_allows_is_W8103()
    {
        // FS-12 §5's style cap, driven from a lowered limit so the assertion does not need the
        // 3.5 MiB SEC/styles-overflow input. The cap counts cellXfs entries — the table every cell
        // indexes — which is what that fixture is built around.
        ResourceLimits limits = ResourceLimits.Defaults with { MaxStyles = 4 };
        byte[] container = StylePackage.With(MinimalTables + StylePackage.CellFormats(5));

        StyleRunResult run = StyleRun.Build(container, limits);

        run.FaultCode.ShouldBe(SecurityWarnings.StylesExceeded);
        run.Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.Styles);
        run.ExitCode.ShouldBe(4);
        run.Status.ShouldBe(ReportStatus.ResourceLimit);
        run.Warning(SecurityWarnings.StylesExceeded).Message
            .ShouldBe("Style record count exceeds 4 (RENDLIO_MAX_STYLES)");
    }

    [Fact]
    public void Exactly_the_cap_is_allowed()
    {
        ResourceLimits limits = ResourceLimits.Defaults with { MaxStyles = 4 };

        StyleRunResult run = StyleRun.Build(StylePackage.With(MinimalTables + StylePackage.CellFormats(4)), limits);

        run.Fault.ShouldBeNull();
        run.Table.CellFormats.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData("numFmts", """<numFmt numFmtId="200" formatCode="0"/><numFmt numFmtId="201" formatCode="0"/>""", """<numFmt numFmtId="202" formatCode="0"/>""")]
    [InlineData("fonts", "<font/><font/>", "<font/>")]
    [InlineData("fills", "<fill/><fill/>", "<fill/>")]
    [InlineData("borders", "<border/><border/>", "<border/>")]
    [InlineData("cellStyleXfs", "<xf/><xf/>", "<xf/>")]
    [InlineData("cellXfs", "<xf/><xf/>", "<xf/>")]
    [InlineData("cellStyles", "<cellStyle/><cellStyle/>", "<cellStyle/>")]
    [InlineData("tableStyles", "<tableStyle/><tableStyle/>", "<tableStyle/>")]
    public void Every_table_of_the_part_is_held_to_the_cap(string table, string full, string more)
    {
        ResourceLimits limits = ResourceLimits.Defaults with { MaxStyles = 2 };

        StyleRun.Build(StylePackage.With($"<{table}>{full}</{table}>"), limits).Fault.ShouldBeNull();

        StyleRunResult run = StyleRun.Build(StylePackage.With($"<{table}>{full}{more}</{table}>"), limits);

        run.Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.Styles);
        run.Fault.ShouldNotBeNull().Fault.Code.ShouldBe(SecurityWarnings.StylesExceeded);
    }

    [Fact]
    public void Differential_formats_have_sixteen_times_the_room()
    {
        // Excel opens a workbook with 200 000 of them, and refuses 70 000 fonts, fills or borders.
        ResourceLimits limits = ResourceLimits.Defaults with { MaxStyles = 2 };
        string full = string.Concat(Enumerable.Repeat("<dxf/>", 32));

        StyleRun.Build(StylePackage.With($"<dxfs>{full}</dxfs>"), limits)
            .Table.DifferentialFormatCount.ShouldBe(32);
        StyleRun.Build(StylePackage.With($"<dxfs>{full}<dxf/></dxfs>"), limits)
            .Fault.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.Styles);
    }

    [Theory]
    [InlineData("fontId", 3)]
    [InlineData("fillId", 99)]
    [InlineData("borderId", int.MaxValue)]
    public void An_id_that_names_no_record_is_reported_once_for_the_workbook(string attribute, int id)
    {
        string body = "<fonts><font/><font/><font/></fonts><fills><fill/><fill/><fill/></fills>"
            + "<borders><border/><border/><border/></borders><cellXfs>"
            + string.Concat(Enumerable.Repeat($"""<xf {attribute}="{id}"/>""", 3)) + $"""<xf {attribute}="2"/></cellXfs>""";

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        ReportWarning warning = run.Report.Warnings
            .Where(static one => one.Code == ParseWarnings.StyleRecordMissing).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe($"A cell format states {attribute} {id}, which names no record; the default was used.");
    }

    [Fact]
    public void A_part_that_leaves_a_table_out_lacks_no_record()
    {
        // 0 is what the schema gives an xf that states nothing, so there is nothing missing.
        StyleRunResult run = StyleRun.Build(StylePackage.With("<cellXfs><xf/><xf fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellXfs>"));

        run.Count(ParseWarnings.StyleRecordMissing).ShouldBe(0);
    }

    [Theory]
    [InlineData("1", 1.0)]
    [InlineData("10.5", 10.5)]
    [InlineData("409.55", 409.55)]
    [InlineData("409.59", 409.55)]
    public void A_size_a_font_can_have_is_kept(string value, double points)
    {
        StyleRunResult run = StyleRun.Build(StylePackage.With($"""<fonts><font><sz val="{value}"/></font></fonts>"""));

        run.Table.Fonts.ShouldHaveSingleItem().SizePt.ShouldBe(points);
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(0);
    }

    [Theory]
    [InlineData("0.99")]
    [InlineData("409.6")]
    [InlineData("410")]
    [InlineData("1e30")]
    [InlineData("1e300")]
    public void A_size_no_font_can_have_is_dropped_and_reported(string value)
    {
        StyleRunResult run = StyleRun.Build(StylePackage.With($"""<fonts><font><sz val="{value}"/></font></fonts>"""));

        run.Table.Fonts.ShouldHaveSingleItem().SizePt.ShouldBe(11.0, "as if the first font stated none");
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(1);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(ResourceGovernor.EntryCheckpointInterval, 1)]
    [InlineData(2 * ResourceGovernor.EntryCheckpointInterval, 2)]
    public void The_style_pass_takes_one_checkpoint_every_ten_thousand_records(int records, int expected)
    {
        // FS-12 §6 item 3 — "one every 10,000 sharedStrings/styles entries". A cadence one order of
        // magnitude off is a deadline that arrives one order of magnitude late, and nothing else in
        // the suite would notice.
        //
        // Measured as the difference against a control package whose style part holds the SAME xf
        // elements under a wrapper the pass consumes whole (§2.3, a producer's own namespace). The
        // wrapper's name is chosen to be exactly as long as `cellXfs`, so the two parts are the
        // same length to the byte and the same node count to the node — which holds fixed the two
        // things this cadence is entangled with: the guarded reader's own 10,000-NODE cadence, and
        // whatever the container walk spends on a part of that size. Only the record cadence is
        // left in the difference.
        var control = new StyleCheckpointProbe();
        var subject = new StyleCheckpointProbe();

        Measure(control, Table("foo:xfs", records));
        Measure(subject, Table("cellXfs", records));

        (subject.Checkpoints - control.Checkpoints).ShouldBe(expected);

        static void Measure(StyleCheckpointProbe probe, string body)
        {
            using ResourceGovernor governor = probe.Governor();
            StyleRun.Build(StylePackage.With(body), governor: governor).Fault.ShouldBeNull();
        }
    }

    [Fact]
    public void The_two_cadence_packages_differ_only_in_the_wrapper()
    {
        // The construction the theory above rests on, asserted rather than assumed: same length,
        // same element count, and the control really is the foreign-namespace one.
        string counted = Table("cellXfs", 64);
        string ignored = Table("foo:xfs", 64);

        ignored.Length.ShouldBe(counted.Length);
        Count(ignored, "<xf ").ShouldBe(Count(counted, "<xf "));
        Count(ignored, "<foo:xfs").ShouldBe(1);
        Count(counted, "<cellXfs").ShouldBe(1);

        static int Count(string text, string token) =>
            (text.Length - text.Replace(token, string.Empty, StringComparison.Ordinal).Length) / token.Length;
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(ResourceGovernor.EntryCheckpointInterval, 1)]
    public void The_fills_table_takes_a_checkpoint_on_the_same_cadence(int records, int expected)
    {
        // Since FS-01 §6.5 landed, `fills` is a table the pass materialises a record per slot for
        // rather than a counter it increments, and its arm of the walk `return`s rather than
        // `break`s — so `ReadFill`'s own `_entries.Advance()` is the only thing keeping a part with
        // a million fills cancellable and its deadline observed. Measured exactly as the xf cadence
        // above is, against a control whose identical `fill` elements sit under a foreign-namespace
        // wrapper of the same length, so only the record cadence is left in the difference.
        var control = new StyleCheckpointProbe();
        var subject = new StyleCheckpointProbe();

        Measure(control, Fills("foo:f", records));
        Measure(subject, Fills("fills", records));

        (subject.Checkpoints - control.Checkpoints).ShouldBe(expected);

        static void Measure(StyleCheckpointProbe probe, string body)
        {
            using ResourceGovernor governor = probe.Governor();
            StyleRun.Build(StylePackage.With(body), governor: governor).Fault.ShouldBeNull();
        }
    }

    [Fact]
    public void The_two_fill_cadence_packages_differ_only_in_the_wrapper()
    {
        // The construction the theory above rests on, asserted rather than assumed — the same
        // check The_two_cadence_packages_differ_only_in_the_wrapper makes for `cellXfs`.
        string counted = Fills("fills", 64);
        string ignored = Fills("foo:f", 64);

        ignored.Length.ShouldBe(counted.Length);
        Count(ignored, "<fill>").ShouldBe(Count(counted, "<fill>"));
        Count(ignored, "<foo:f ").ShouldBe(1);
        Count(counted, "<fills ").ShouldBe(1);

        static int Count(string text, string token) =>
            (text.Length - text.Replace(token, string.Empty, StringComparison.Ordinal).Length) / token.Length;
    }

    /// <summary>
    /// Every W2103 the run recorded, in report order, worded by the composed table rather than by
    /// this file — FS-02 owns the row, and a second copy of its wording here would drift silently.
    /// </summary>
    private static IReadOnlyList<string> Approximations(StyleRunResult run) =>
    [
        .. run.Warnings
            .Where(static warning => string.Equals(
                warning.Code,
                NumberFormatWarnings.BuiltInApproximated,
                StringComparison.Ordinal))
            .Select(static warning => warning.Message),
    ];

    /// <summary>The run's W2112 messages, in emission order — §16.3's half of the same walk.</summary>
    /// <param name="run">The style read.</param>
    /// <returns>Every machine-composed warning, in the order the reader wrote them.</returns>
    private static IReadOnlyList<string> MachineComposed(StyleRunResult run) =>
    [
        .. run.Warnings
            .Where(static warning => string.Equals(
                warning.Code,
                NumberFormatWarnings.BuiltInMachineComposed,
                StringComparison.Ordinal))
            .Select(static warning => warning.Message),
    ];

    /// <summary>
    /// A style part holding <paramref name="records"/> identical <c>fill</c> elements under
    /// <paramref name="wrapper"/>. <c>fills</c> and <c>foo:f</c> are the same length, so the two
    /// bodies are byte-for-byte the same size.
    /// </summary>
    /// <remarks>
    /// <c>patternType="none"</c> deliberately: a table of ten thousand of them raises no warning, and
    /// the cadence is measured against an empty warning list.
    /// </remarks>
    private static string Fills(string wrapper, int records) => string.Concat(
        FormattableString.Invariant($"<{wrapper} count=\"{records}\">"),
        string.Concat(Enumerable.Repeat(
            """<fill><patternFill patternType="none"/></fill>""",
            records)),
        FormattableString.Invariant($"</{wrapper}>"));

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_style_read_never_reads_the_current_culture(string culture)
    {
        // FS-01 §7: "no locale reads (invariant culture everywhere)", the same three cultures
        // Fs01ColorTableTests uses and for the same reasons — de-DE swaps the decimal separator,
        // tr-TR has the dotless 'i' that folds a case-insensitive comparison, ar-SA carries
        // non-Latin digits and its own negative sign. This project sets
        // InvariantGlobalization=false precisely so these are real cultures.
        //
        // The style part below drives every reading that touches a number or a token: the four id
        // attributes, indent/readingOrder/textRotation, xsd:boolean, the two alignment enums, the
        // ids inside W2001/W2007's messages, W2010's echo of a raw value, and the 1-based palette
        // position in W2002. Compared against the invariant run rather than against hard-coded
        // strings, so the assertion cannot drift away from the messages the report actually builds.
        StyleRunResult invariant = StyleRun.Build(StylePackage.With(CultureProbe));

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The culture has to be live for any of this to mean anything: this project sets
            // InvariantGlobalization=false, and under the repo-wide default every CultureInfo
            // above would collapse to the invariant one and the theory would pass vacuously.
            CultureInfo.CurrentCulture.Name.ShouldBe(culture);
            CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator
                .ShouldNotBe(CultureInfo.InvariantCulture.NumberFormat.NumberGroupSeparator, culture);

            StyleRunResult run = StyleRun.Build(StylePackage.With(CultureProbe));

            run.Table.CellFormats.ShouldBe(invariant.Table.CellFormats);
            run.Table.NamedStyles.ShouldBe(invariant.Table.NamedStyles);
            run.Table.NumberFormats.OrderBy(static entry => entry.Key)
                .ShouldBe(invariant.Table.NumberFormats.OrderBy(static entry => entry.Key));
            run.Table.Palette.Table.ShouldBe(invariant.Table.Palette.Table);

            run.Warnings.Select(static warning => (warning.Code, warning.Message))
                .ShouldBe(invariant.Warnings.Select(static warning => (warning.Code, warning.Message)));

            // The readings the probe exists to pin, stated outright so a run that agreed with a
            // silently-broken invariant baseline would still fail here.
            CellFormat format = run.Table.Resolve(0);
            format.NumberFormatId.ShouldBe(164);
            format.Alignment.TextRotation.ShouldBe(135);
            format.Alignment.Indent.ShouldBe(3);
            format.Alignment.ReadingOrder.ShouldBe(TextReadingOrder.RightToLeft);
            format.Alignment.Horizontal.ShouldBe(HorizontalAlignment.Fill);
            format.Alignment.Vertical.ShouldBe(VerticalAlignment.Justify);

            // xsd:boolean is case-sensitive: under tr-TR "TRUE" must not fold into "true".
            format.Alignment.WrapText.ShouldBeTrue();
            format.Alignment.ShrinkToFit.ShouldBeFalse();

            run.Warning(ParseWarnings.XfIdOutOfRange).Message.ShouldContain("1234567");
            run.Warning(ParseWarnings.UnknownNumberFormatId).Message.ShouldContain("7654321");
            run.Warning(ParseWarnings.InvalidColour).Message.ShouldContain("rgbColor[2]");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Only_an_alignment_a_cell_can_reach_is_a_feature_occurrence()
    {
        // §6.2 makes cellStyleXfs unreachable from cell formatting, so an alignment stated there
        // renders in no cell at all and a `rendered` F-STY-alignment occurrence for it would put a
        // claim in the compat report that the output does not bear out. The record is still parsed —
        // §6.1 reads cellStyleXfs for the default font and for reporting style usage.
        string body = MinimalTables
            + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0">"""
            + """<alignment horizontal="center"/></xf></cellStyleXfs>"""
            + StylePackage.CellFormats(
                """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0">"""
                + """<alignment vertical="top"/></xf>""",
                """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""")
            + StylePackage.NormalStyle;

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.NamedFormats.ShouldHaveSingleItem().Alignment.Horizontal
            .ShouldBe(HorizontalAlignment.Center);
        run.Table.Resolve(0).Alignment.Vertical.ShouldBe(VerticalAlignment.Top);
        run.Table.Resolve(1).Alignment.ShouldBe(CellAlignment.Default);

        // One occurrence: the cellXfs entry that states one. Not the named record above it, and not
        // the cellXfs entry that states none.
        run.Feature(Features.F_STY_Alignment, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void Each_bad_record_colour_is_reported_under_its_own_record()
    {
        // FS-09 §5 lets a warning name the place and not the value, so a colour that named nothing
        // has only its place to be told apart by — and a style record has no sheet, row or cell, so
        // every one of them shares the pass's part-level location. Without the record's position in
        // the path, three malformed fonts would be three byte-identical W2002 entries saying neither
        // which font nor whether three were bad or one was counted thrice. Same rule the palette
        // override already follows for `colors/indexedColors/rgbColor[n]`.
        string body =
            """<fonts count="3"><font><color rgb="ZZZZZZZZ"/></font><font><color rgb="nope"/></font>"""
            + """<font><color rgb="ZZZZZZZZ"/></font></fonts>"""
            + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
            + """<borders count="1"><border><left style="thin"><color rgb="ZZZZZZZZ"/></left>"""
            + """<right style="thin"><color rgb="ZZZZZZZZ"/></right></border></borders>"""
            + StylePackage.CellFormats(1);

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        // Five malformed colours, five entries — and five DISTINCT messages, which is the point:
        // the first and third fonts write byte-identical markup, and the two sides write the same
        // markup as each other.
        List<string> messages =
        [
            .. run.Warnings
                .Where(warning => string.Equals(warning.Code, ParseWarnings.InvalidColour, StringComparison.Ordinal))
                .Select(static warning => warning.Message),
        ];

        messages.Count.ShouldBe(5);
        messages.Distinct(StringComparer.Ordinal).Count().ShouldBe(5);
        foreach (string place in (string[])
            [
                "fonts/font[1]/color",
                "fonts/font[2]/color",
                "fonts/font[3]/color",
                "borders/border[1]/left/color",
                "borders/border[1]/right/color",
            ])
        {
            messages.ShouldContain(message => message.Contains(place, StringComparison.Ordinal), place);
        }

        // The substitution itself is §6.7 rule 2's context default, and the records still parse.
        run.Table.Fonts.Select(static font => font.Color).ShouldAllBe(color => color == Rgba.Black);
        run.Table.ResolveBorder(0).Left.ShouldBe(new BorderEdge(BorderStyle.Thin, Rgba.Black));
    }

    [Fact]
    public void A_font_child_stated_twice_takes_its_first_value()
    {
        // §6.4 declares each child of a `font` at most once, so a repeat is malformed markup that
        // needs a rule rather than an accident. First wins — the reading RichTextReader already
        // takes for the same properties on an `rPr` (FS-01 OPEN-32).
        string body =
            """<fonts count="1"><font><name val="First"/><name val="Second"/><sz val="8"/><sz val="9"/>"""
            + """<u val="double"/><u val="none"/><color rgb="FF102030"/><color rgb="FF405060"/></font></fonts>"""
            + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
            + """<borders count="1"><border/></borders>"""
            + StylePackage.CellFormats(1);

        FontRecord font = StyleRun.Build(StylePackage.With(body)).Table.ResolveFont(0);

        font.Name.ShouldBe("First");
        font.SizePt.ShouldBe(8);
        font.Underline.ShouldBe(UnderlineKind.Double);
        font.Color.ShouldBe(Rgba.FromRgb(0x102030u));
    }

    [Fact]
    public void A_border_side_stated_twice_takes_its_first_element()
    {
        string body =
            """<fonts count="1"><font/></fonts>"""
            + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
            + """<borders count="1"><border><left style="thick"/><left style="hair"/></border></borders>"""
            + StylePackage.CellFormats(1);

        BorderRecord border = StyleRun.Build(StylePackage.With(body)).Table.ResolveBorder(0);

        border.Left.Style.ShouldBe(BorderStyle.Thick);
    }

    /// <summary>
    /// A side keeps that its colour is the system's background, which Excel prints otherwise than another white: only where
    /// <c>@indexed</c> decides (FS-01 §6.7), and in a differential format too.
    /// </summary>
    /// <param name="color">The attributes of the side's colour.</param>
    /// <param name="isBackground">Whether it is the background.</param>
    [Theory]
    [InlineData("indexed=\"65\"", true)]
    [InlineData("auto=\"0\" indexed=\"65\"", true)]
    [InlineData("indexed=\"9\"", false)]
    [InlineData("indexed=\"64\"", false)]
    [InlineData("rgb=\"FFFFFFFF\"", false)]
    [InlineData("rgb=\"FFFFFFFF\" indexed=\"65\"", false)]
    [InlineData("theme=\"0\" indexed=\"65\"", false)]
    [InlineData("auto=\"1\" indexed=\"65\"", false)]
    public void A_border_side_keeps_whether_its_colour_is_the_systems_background(string color, bool isBackground)
    {
        string border = $"""<border><left/><right/><top/><bottom style="thin"><color {color}/></bottom></border>""";
        StyleTable table = StyleRun.Build(StylePackage.With(
            """<fonts count="1"><font/></fonts><fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
            + $"""<borders count="1">{border}</borders>"""
            + StylePackage.CellFormats(1)
            + $"""<dxfs count="1"><dxf>{border}</dxf></dxfs>""")).Table;

        foreach (BorderEdge? edge in (ReadOnlySpan<BorderEdge?>)[table.ResolveBorder(0).Bottom, table.DifferentialFormats[0].Border?.Bottom])
        {
            edge.ShouldNotBeNull().IsBackground.ShouldBe(isBackground);
        }
    }

    [Fact]
    public void A_font_or_border_outside_its_own_table_is_not_a_record()
    {
        // The walk is depth-keyed and table-keyed for the reason the class remark gives: `font` and
        // `border` mean something inside `fonts`/`borders` and nothing at all elsewhere. A `dxf`
        // carries both names and its records are §6.2's differential formats, never the tables'.
        string body =
            """<fonts count="1"><font><name val="Real"/></font></fonts>"""
            + """<fills count="1"><fill><patternFill patternType="none"/><font><name val="Ghost"/></font></fill></fills>"""
            + """<borders count="1"><border><left style="thin"/></border></borders>"""
            + StylePackage.CellFormats(1)
            + """<dxfs count="1"><dxf><font><name val="Ghost"/><b/></font>"""
            + """<border><left style="thick"/><right style="thick"/></border></dxf></dxfs>"""
            + """<foo:ext><fonts count="1"><font><name val="Ghost"/></font></fonts></foo:ext>""";

        StyleTable table = StyleRun.Build(StylePackage.With(body)).Table;

        table.Fonts.ShouldHaveSingleItem().Name.ShouldBe("Real");
        table.Borders.ShouldHaveSingleItem().ShouldBe(
            BorderRecord.None with { Left = new BorderEdge(BorderStyle.Thin, null) });

        // The dxf's font and border are read, and read as the differential format's own: the
        // "Ghost" face is a record of the dxfs table and of no other (§6.2).
        table.DifferentialFormatCount.ShouldBe(1);
        DxfRecord dxf = table.DifferentialFormats.ShouldHaveSingleItem();
        dxf.Font.ShouldNotBeNull().Name.ShouldBe("Ghost");
        dxf.Font.Bold.ShouldBe(true);
        dxf.Border.ShouldNotBeNull().Left.ShouldBe(new BorderEdge(BorderStyle.Thick, null));
        dxf.Border.Top.ShouldBeNull();
    }

    [Fact]
    public void A_font_child_in_a_namespace_this_module_does_not_read_is_not_a_font_child()
    {
        // §2.3 again, one level down: a producer's own element inside a `font` is consumed whole,
        // so the `name` it wraps is not the font's own.
        string body =
            """<fonts count="1"><font><foo:ext><name val="Ghost"/></foo:ext><name val="Real"/></font></fonts>"""
            + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
            + """<borders count="1"><border><foo:ext><left style="thick"/></foo:ext></border></borders>"""
            + StylePackage.CellFormats(1);

        StyleTable table = StyleRun.Build(StylePackage.With(body)).Table;

        table.ResolveFont(0).Name.ShouldBe("Real");
        table.ResolveBorder(0).ShouldBe(BorderRecord.None);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_record_colour_resolves_against_the_palette_whichever_order_the_part_states_it(
        bool colorsLast)
    {
        // §6.7.1's override is the last child of `styleSheet` in CT_Stylesheet's sequence and every
        // font and border precedes it, so a reader that resolved a colour where it read it would
        // resolve it against the DEFAULT palette in exactly the workbooks that replace it — and
        // silently, because the substitution is a colour rather than an error. This reader defers
        // instead, which also makes it order-agnostic: a producer that wrote `colors` first gets
        // the same answer, the same way §6.3's id check does not care where `numFmts` sits.
        const string colors = """<colors><indexedColors><rgbColor rgb="FF102030"/></indexedColors></colors>""";
        string tables =
            """<fonts count="1"><font><color indexed="0"/></font></fonts>"""
            + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
            + """<borders count="1"><border><left style="thin"><color indexed="0"/></left></border></borders>"""
            + StylePackage.CellFormats(1);

        StyleTable table = StyleRun.Build(StylePackage.With(colorsLast ? tables + colors : colors + tables)).Table;

        // Index 0 is black in §6.7.1's default palette, so a reader that ignored the override
        // cannot pass this by accident.
        Rgba.TryParseArgb("FF102030", out Rgba overridden).ShouldBeTrue();
        IndexedPalette.Default.Table[0].ShouldBe(Rgba.Black);
        table.ResolveFont(0).Color.ShouldBe(overridden);
        table.ResolveBorder(0).Left.Color.ShouldBe(overridden);
    }

    [Fact]
    public void A_record_that_states_no_colour_states_no_colour()
    {
        // §6.7 rule 5 answers "this *element* named no colour"; a record that writes no `color`
        // element named nothing to begin with, and the model keeps the difference. Nothing is
        // reported either way — an absent element is not a deviation.
        string body =
            """<fonts count="1"><font><name val="Real"/></font></fonts>"""
            + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
            + """<borders count="1"><border><left style="thin"/></border></borders>"""
            + StylePackage.CellFormats(1);

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.ResolveFont(0).Color.ShouldBeNull();
        run.Table.ResolveBorder(0).Left.Color.ShouldBeNull();

        // The package's own `xfId="0"` against no cellStyleXfs is W2007 and is not this test's
        // subject; what matters is that an absent colour element raised nothing of its own.
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
        run.Has(ParseWarnings.IndexedColourOutOfPalette).ShouldBeFalse();
        run.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
    }

    [Fact]
    public void A_scheme_in_a_workbook_with_no_theme_takes_the_typeface_of_the_theme_Excel_gives_it()
    {
        // §6.4 and §6.7.3, measured: a font of the scheme `major` that names another typeface prints in Aptos
        // Display when the workbook holds no theme. StylePackage builds no theme part.
        string body =
            """<fonts count="1"><font><name val="Stated"/><scheme val="major"/></font></fonts>"""
            + """<fills count="1"><fill><patternFill patternType="none"/></fill></fills>"""
            + """<borders count="1"><border/></borders>"""
            + StylePackage.CellFormats(1);

        StyleRunResult run = StyleRun.Build(StylePackage.With(body));

        run.Table.ResolveFont(0).ShouldBe(FontRecord.Default with
        {
            Name = "Aptos Display",
            SizePt = 11.0,
            Scheme = FontScheme.Major,
        });
        run.Has(ParseWarnings.UnknownEnumValue).ShouldBeFalse();
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
    }

    [Fact]
    public void What_the_first_font_leaves_out_is_the_themes_body_typeface_and_11_points()
    {
        // §6.4, measured. Without a name the first font is the body typeface whichever scheme it states, and a
        // later font that leaves something out states nothing for it: the first is what it falls back to.
        const string Slots = """<a:accent1><a:srgbClr val="4472C4"/></a:accent1>""";
        const string Rest = """<font/><font><scheme val="major"/></font><font><sz val="14"/></font></fonts>""";

        static IReadOnlyList<FontRecord> Fonts(string first) =>
            StyleRun.Build(StylePackage.WithTheme("<fonts>" + first + Rest, Slots)).Table.Fonts;

        IReadOnlyList<FontRecord> empty = Fonts("<font/>");
        empty[0].ShouldBe(FontRecord.Default with { Name = "Calibri", SizePt = 11.0 });
        empty[1].ShouldBe(FontRecord.Default);
        empty[2].ShouldBe(FontRecord.Default with { Name = "Cambria", Scheme = FontScheme.Major });
        empty[3].ShouldBe(FontRecord.Default with { SizePt = 14.0 });

        Fonts("""<font><sz val="14"/><scheme val="major"/></font>""")[0].ShouldBe(
            FontRecord.Default with { Name = "Calibri", SizePt = 14.0, Scheme = FontScheme.Major });
        Fonts("""<font><name val="Arial"/></font>""")[0]
            .ShouldBe(FontRecord.Default with { Name = "Arial", SizePt = 11.0 });
    }

    [Fact]
    public void A_part_that_declares_no_fonts_has_the_themes_and_one_without_borders_has_none()
    {
        // §6.4: Excel gives the workbook a first font, in the first text colour of its theme. Nothing stands in
        // for an absent `borders`: the part declared no record, so there is none, and an id that addresses
        // nothing is signalled rather than silently defaulted (FS-01 OPEN-32).
        StyleTable table = StyleRun.Build(StylePackage.WithTheme(
            StylePackage.CellFormats(1),
            """<a:dk1><a:srgbClr val="101010"/></a:dk1>""")).Table;

        table.Fonts.ShouldHaveSingleItem().ShouldBe(FontRecord.Default with
        {
            Name = "Calibri",
            SizePt = 11.0,
            Color = Rgba.FromRgb(0x10_1010u),
            ColorKind = FontColorKind.ThemeText,
            Scheme = FontScheme.Minor,
        });
        table.Borders.ShouldBeEmpty();
        table.TryResolveFont(1, out FontRecord font).ShouldBeFalse();
        font.ShouldBe(FontRecord.Default);
        table.TryResolveBorder(0, out BorderRecord border).ShouldBeFalse();
        border.ShouldBe(BorderRecord.None);
    }

    /// <summary>
    /// The workbook's own code for number format 0 counts in every cell where the workbook names a cell style, whatever its name.
    /// Without one the first cell format and each one that says the same are <c>General</c>, and only the others take the code.
    /// Every other id is what the workbook makes of it, with and without (measured).
    /// </summary>
    /// <param name="cellStyles">The <c>cellStyles</c> of the style part.</param>
    /// <param name="first">The code of the cells of the first format.</param>
    [Theory]
    [InlineData(StylePackage.NormalStyle, "0.00")]
    [InlineData("""<cellStyles count="1"><cellStyle name="Report" xfId="0"/></cellStyles>""", "0.00")]
    [InlineData("", "General")]
    public void A_code_for_format_0_counts_for_every_cell_where_the_workbook_names_a_cell_style(string cellStyles, string first)
    {
        StyleTable table = StyleRun.Build(StylePackage.With(
            """
            <numFmts count="3"><numFmt numFmtId="0" formatCode="0.00"/><numFmt numFmtId="2" formatCode="0.0"/><numFmt numFmtId="164" formatCode="0&quot; kg&quot;"/></numFmts>
            """ + StylePackage.CellFormats(
                """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""",
                """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" applyNumberFormat="1"/>""",
                """<xf numFmtId="0" xfId="0"><alignment horizontal="general"/></xf>""",
                """<xf numFmtId="0" fontId="1" xfId="0"/>""",
                """<xf numFmtId="0" fillId="2" xfId="0"/>""",
                """<xf numFmtId="0" borderId="1" xfId="0"/>""",
                """<xf numFmtId="0" xfId="0"><alignment horizontal="left"/></xf>""",
                """<xf numFmtId="0" xfId="0"><protection locked="0"/></xf>""",
                """<xf numFmtId="2" xfId="0"/>""",
                """<xf numFmtId="164" xfId="0"/>""") + cellStyles)).Table;

        table.CellFormats.Select(format => BuiltInFormatCodes.Resolve(table.NumberFormats, format.NumberFormatId).Code)
            .ShouldBe([first, first, first, "0.00", "0.00", "0.00", "0.00", "0.00", "0.0", "0\" kg\""]);
    }

    /// <summary>
    /// In a workbook that names no cell style Excel prints the first cell format, and each one that says the same, plain: in the
    /// first font and as <c>General</c>, without a fill, a border or an alignment. Every other format is as it says (measured).
    /// </summary>
    [Fact]
    public void Without_a_named_cell_style_the_first_cell_format_is_the_plain_one()
    {
        const string All = """numFmtId="4" fontId="1" fillId="2" borderId="1" """;
        const string Left = """<alignment horizontal="left"/><protection locked="0"/></xf>""";
        string formats = """<cellStyleXfs count="2"><xf numFmtId="9" fontId="2"/><xf/></cellStyleXfs>""" + StylePackage.CellFormats(
            $"""<xf {All}xfId="1">{Left}""",
            $"""<xf {All}xfId="0">{Left}""",
            $"""<xf {All}>{Left}""",
            $"""<xf {All}xfId="7">{Left}""",
            $"""<xf {All}xfId="1">{Left}""",
            $"""<xf {All}xfId="0"/>""",
            """<xf numFmtId="4" xfId="0"/>""");

        StyleTable table = StyleRun.Build(StylePackage.With(formats)).Table;
        StyleTable named = StyleRun.Build(StylePackage.With(formats + StylePackage.NormalStyle)).Table;

        for (int index = 0; index < 4; index++)
        {
            table.CellFormats[index].ShouldBe(CellFormat.Default with { StyleXfId = named.CellFormats[index].StyleXfId });
        }

        // The first counts as one of style 0 whatever it says, so one of style 1 is another format.
        table.CellFormats.Skip(4).ShouldBe(named.CellFormats.Skip(4));
        named.CellFormats[0].ShouldBe(named.CellFormats[4]);
        named.CellFormats[0].FontId.ShouldBe(1);
    }

    [Fact]
    public void A_cancelled_host_stops_the_style_read()
    {
        // FS-12 §9 through §6's cadence: the read observes the token rather than finishing and
        // reporting afterwards. Driven against the reader directly, with the container and the
        // graph already built, so the refusal cannot be the container walk's.
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        var report = new ReportBuilder(GuardedRun.Messages);
        byte[] container = StylePackage.With(MinimalTables + StylePackage.CellFormats(3));
        using var stream = new MemoryStream(container, writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, report);

        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(
            () => StyleTableReader.Read(package, graph, governor, report));
    }

    /// <summary>
    /// A style part holding <paramref name="records"/> identical <c>xf</c> elements under
    /// <paramref name="wrapper"/>. <c>cellXfs</c> and <c>foo:xfs</c> are the same length, so the two
    /// bodies are byte-for-byte the same size.
    /// </summary>
    private static string Table(string wrapper, int records) => string.Concat(
        FormattableString.Invariant($"<{wrapper} count=\"{records}\">"),
        string.Concat(Enumerable.Repeat(
            """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""",
            records)),
        FormattableString.Invariant($"</{wrapper}>"));

    [Fact]
    public void Reading_a_style_table_needs_every_argument()
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        var report = new ReportBuilder(GuardedRun.Messages);
        using var stream = new MemoryStream(StylePackage.WithoutStyles(), writable: false);
        using var package = GuardedPackage.Open(stream, governor);
        var graph = OpcPartGraph.Build(package, governor, report);

        Should.Throw<ArgumentNullException>(() => StyleTableReader.Read(null!, graph, governor, report));
        Should.Throw<ArgumentNullException>(() => StyleTableReader.Read(package, null!, governor, report));
        Should.Throw<ArgumentNullException>(() => StyleTableReader.Read(package, graph, null!, report));
        Should.Throw<ArgumentNullException>(() => StyleTableReader.Read(package, graph, governor, null!));
    }

    /// <summary>
    /// Counts <see cref="ResourceGovernor.Checkpoint(PipelineStage)"/> calls through the memory
    /// probe, which a checkpoint samples exactly once when a cap is set and the sample is under
    /// FS-12 §7 item 2's collect threshold. The same shape <c>WorksheetReaderTests</c> uses.
    /// </summary>
    private sealed class StyleCheckpointProbe
    {
        /// <summary>
        /// A cap no sample can approach, so the memory check is reached and returns after one
        /// sample. Not <see cref="long.MaxValue"/>: 90% of it does not survive the round trip back
        /// through <see cref="long"/>, which would force a collection and a second sample.
        /// </summary>
        private const long NonTrippingMemoryCap = 8L * 1024 * 1024 * 1024;

        internal int Checkpoints { get; private set; }

        internal ResourceGovernor Governor() => new(
            ResourceLimits.Defaults with { MaxMemoryBytes = NonTrippingMemoryCap },
            new FakeTimeProvider(),
            () =>
            {
                Checkpoints++;
                return 0L;
            },
            static () => { },
            CancellationToken.None);
    }
}
