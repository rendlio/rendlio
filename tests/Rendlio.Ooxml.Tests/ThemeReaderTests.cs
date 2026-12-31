using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="ThemeReader"/> against <c>xl/theme/theme1.xml</c>: FS-01 §6.7.2's slot forms, §6.4's
/// font scheme, and the optional-part rules of §2.1/§1.4.
/// </summary>
public sealed class ThemeReaderTests
{
    private const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string ThemePart = "xl/theme/theme1.xml";

    private static readonly string[] SlotNames =
        ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    [Fact]
    public void A_package_with_no_theme_part_gets_the_theme_Excel_gives_it_and_says_nothing()
    {
        // §2.1 makes the theme optional, and an optional part that is simply absent is not a
        // finding. §6.7.3: Excel takes its own of 2023.
        ThemeRunResult run = ThemeRun.Build(TestPackage.WithWorkbookRels(
            [Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml")],
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet())));

        run.Theme.ShouldBeSameAs(OfficeThemes.Default);
        run.Has(ParseWarnings.MalformedOptionalPart).ShouldBeFalse();
        run.Report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_STY_ColorsTheme, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("123820", "Cambria", "Calibri", 0x1F_497D, 0x4F_81BD, 0x80_0080, 6350)]
    [InlineData("124226", "Cambria", "Calibri", 0x1F_497D, 0x4F_81BD, 0x80_0080, 9525)]
    [InlineData("153223", "Calibri Light", "Calibri", 0x44_546A, 0x44_72C4, 0x95_4F72, 6350)]
    [InlineData("166925", "Calibri Light", "Calibri", 0x44_546A, 0x44_72C4, 0x95_4F72, 6350)]
    [InlineData("202300", "Aptos Display", "Aptos Narrow", 0x0E_2841, 0x15_6082, 0x96_607D, 12700)]
    public void A_theme_version_Excel_keeps_a_theme_for_wins_over_the_theme_part(
        string version, string major, string minor, uint dark2, uint accent1, uint followed, long firstLine)
    {
        // §6.7.3, measured: 124226 with a part of other colours and faces prints in the colours and faces of 2007.
        // One of the two packages holds such a part, the other none, and both read the same.
        ThemeRunResult over = ThemeRun.Build(Package(Theme(Slot("accent1", Literal(4))), version));
        ThemeRunResult without = ThemeRun.Build(WithoutPart(version));

        ResolvedTheme theme = over.Theme.ShouldNotBeNull();
        theme.MajorLatinTypeface.ShouldBe(major);
        theme.MinorLatinTypeface.ShouldBe(minor);
        theme.Color(ThemeColorSlot.Dark1).ShouldBe(Rgba.Black);
        theme.Color(ThemeColorSlot.Light1).ShouldBe(Rgba.White);
        theme.Color(ThemeColorSlot.Dark2).ShouldBe(Rgba.FromRgb(dark2));
        theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(accent1));
        theme.Color(ThemeColorSlot.FollowedHyperlink).ShouldBe(Rgba.FromRgb(followed));
        theme.Slots.ShouldAllBe(static slot => slot != null);

        FormatScheme styles = theme.FormatScheme.ShouldNotBeNull();
        styles.LineStyles.Count.ShouldBe(3);
        styles.LineStyles[0].Width.ShouldBe(firstLine);
        styles.FillStyles.Count.ShouldBe(3);
        styles.EffectStyles.Count.ShouldBe(3);

        without.Theme.ShouldBeSameAs(theme);
        without.Report.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_STY_ColorsTheme, StringComparison.Ordinal));
        over.Feature(Features.F_STY_ColorsTheme, FeatureStatus.Rendered).Count.ShouldBe(1);
        over.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("123821")]
    [InlineData("124227")]
    [InlineData("125725")]
    [InlineData("153222")]
    [InlineData("164011")]
    [InlineData("166924")]
    [InlineData("202301")]
    [InlineData("4294967295")]
    public void Any_other_theme_version_leaves_the_theme_part_in_force(string version)
    {
        // §6.7.3, measured on these numbers: right beside a known one, and what other Excels wrote.
        ThemeRun.Build(Package(Theme(Slot("accent1", Literal(4))), version)).Theme.ShouldNotBeNull()
            .Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(0x11_1104u));
        ThemeRun.Build(WithoutPart(version)).Theme.ShouldBeSameAs(OfficeThemes.Default);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("166925.0")]
    [InlineData("0x28C0D")]
    [InlineData("99999999999999999999")]
    public void A_theme_version_that_is_no_number_is_W2010_and_counts_as_none(string version)
    {
        // The schema has an unsigned integer there. What cannot be read as one says so and picks no theme.
        ThemeRunResult part = ThemeRun.Build(Package(Theme(Slot("accent1", Literal(4))), version));

        part.Theme.ShouldNotBeNull().Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(0x11_1104u));
        part.Warning(ParseWarnings.UnknownEnumValue).Message
            .ShouldBe($"Unknown enum value '{version}' on workbookPr/@defaultThemeVersion; default used.");
        ThemeRun.Build(WithoutPart(version)).Theme.ShouldBeSameAs(OfficeThemes.Default);
    }

    [Fact]
    public void Nothing_in_a_theme_part_that_Excel_passes_over_is_a_finding()
    {
        ThemeRunResult run = ThemeRun.Build(Package("<a:theme><a:themeElements></a:theme>", "166925"));

        run.Theme.ShouldNotBeNull().MinorLatinTypeface.ShouldBe("Calibri");
        run.Has(ParseWarnings.MalformedOptionalPart).ShouldBeFalse();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Every_srgbClr_slot_resolves_to_its_literal_value()
    {
        ThemeRunResult run = ThemeRun.Build(Package(Theme(SlotNames
            .Select(static (slot, index) => Slot(slot, Literal(index)))
            .ToArray())));

        run.Theme.ShouldNotBeNull();
        for (int index = 0; index < SlotNames.Length; index++)
        {
            run.Theme.Slots[index].ShouldBe(Rgba.FromRgb((uint)(0x11_1100 + index)), SlotNames[index]);
        }

        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
        run.Feature(Features.F_STY_ColorsTheme, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    [Fact]
    public void Slots_are_matched_by_element_name_so_an_omitted_one_shifts_nothing()
    {
        // CT_ColorScheme declares twelve NAMED children, so a producer that omits dk2 leaves
        // accent1 where it is. A positional reader would slide every later slot up one.
        ThemeRunResult run = ThemeRun.Build(Package(Theme(
            Slot("dk1", Literal(0)),
            Slot("lt1", Literal(1)),
            Slot("accent1", Literal(4)))));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Dark1).ShouldBe(Rgba.FromRgb(0x11_1100u));
        run.Theme.Color(ThemeColorSlot.Light1).ShouldBe(Rgba.FromRgb(0x11_1101u));
        run.Theme.Color(ThemeColorSlot.Dark2).ShouldBeNull();
        run.Theme.Color(ThemeColorSlot.Light2).ShouldBeNull();
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(0x11_1104u));
    }

    [Fact]
    public void A_sysClr_slot_resolves_through_the_pinned_table_and_ignores_lastClr()
    {
        // §6.7.2, FS-01 OPEN-6 resolved: @val decides and @lastClr is ignored even when present and
        // disagreeing. The disagreeing value below is loud on purpose.
        ThemeRunResult run = ThemeRun.Build(Package(Theme(
            Slot("dk1", """<a:sysClr val="windowText" lastClr="FF0000"/>"""),
            Slot("lt1", """<a:sysClr val="window"/>"""),
            Slot("accent1", """<a:sysClr val="btnShadow" lastClr="00FF00"/>"""),
            Slot("accent2", """<a:sysClr val="hotLight"/>"""))));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Dark1).ShouldBe(Rgba.Black);
        run.Theme.Color(ThemeColorSlot.Light1).ShouldBe(Rgba.White);
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(0xA0_A0A0u));
        run.Theme.Color(ThemeColorSlot.Accent2).ShouldBe(Rgba.FromRgb(0x00_66CCu));
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
    }

    [Fact]
    public void A_sysClr_name_outside_the_table_is_black_and_W2002()
    {
        // "A @val outside this table → 000000 + W2002" — including a @val outside
        // ST_SystemColorVal entirely, which Excel refuses to open. Rendlio renders it and reports
        // the substitution; that is the deliberate deviation, and this pins that it is reported.
        ThemeRunResult run = ThemeRun.Build(Package(Theme(
            Slot("accent1", """<a:sysClr val="notARealColour" lastClr="00FF00"/>"""),
            Slot("accent2", """<a:srgbClr val="00B0F0"/>"""))));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.Black);

        // The tripwire: if the theme had not parsed at all, accent1 would be null rather than
        // black and this reading would prove nothing.
        run.Theme.Color(ThemeColorSlot.Accent2).ShouldBe(Rgba.FromRgb(0x00_B0F0u));

        ReportWarning warning = run.Warning(ParseWarnings.InvalidColour);
        warning.Message.ShouldBe("Invalid colour on clrScheme/accent1/sysClr; default substituted.");
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location?.ObjectId.ShouldBe(ThemePart);

        // Rendered inexactly, which §7's status policy calls `approximated`. The detail is
        // ColorReader's shared wording — one sentence for every cause, because ReportBuilder keeps
        // only the first non-null detail per (id, status).
        run.Feature(Features.F_STY_ColorsTheme, FeatureStatus.Approximated).Detail
            .ShouldBe(ColorReader.ThemeColorSubstituted);
    }

    [Fact]
    public void A_malformed_srgbClr_val_leaves_the_slot_unset_and_is_W2002()
    {
        // Not six hex digits, so the slot states no colour. Left unset rather than guessed at —
        // the colour that references it then takes §6.7 rule 5's context default (FS-01 OPEN-21).
        ThemeRunResult run = ThemeRun.Build(Package(Theme(Slot("accent1", """<a:srgbClr val="FF00B0F0"/>"""))));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBeNull();
        run.Warning(ParseWarnings.InvalidColour).Message
            .ShouldBe("Invalid colour on clrScheme/accent1/srgbClr; default substituted.");
    }

    [Fact]
    public void A_slot_in_a_colour_form_the_FS_gives_no_rule_for_is_left_unset()
    {
        // §6.7.2: "Each slot is a:srgbClr/@val or a:sysClr." Anything else — a:scrgbClr, a:hslClr,
        // a:prstClr, a:schemeClr — has no rule, so the slot stays unset (FS-01 OPEN-21). No warning:
        // nothing was substituted here, and the colour that references the slot reports its own.
        ThemeRunResult run = ThemeRun.Build(Package(Theme(
            Slot("accent1", """<a:prstClr val="red"/>"""),
            Slot("accent2", """<a:scrgbClr r="50000" g="50000" b="50000"/>"""),
            Slot("accent3", """<a:srgbClr val="00B0F0"/>"""))));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBeNull();
        run.Theme.Color(ThemeColorSlot.Accent2).ShouldBeNull();
        run.Theme.Color(ThemeColorSlot.Accent3).ShouldBe(Rgba.FromRgb(0x00_B0F0u));
        run.Has(ParseWarnings.InvalidColour).ShouldBeFalse();
    }

    [Fact]
    public void A_drawingml_transform_nested_in_a_slot_is_not_applied()
    {
        // §6.7.2 gives the slot as the colour's @val and nothing else, so a child transform is not
        // part of the rule and is not applied (FS-01 OPEN-21). If it were, accent1 would come back
        // lightened rather than as written.
        ThemeRunResult run = ThemeRun.Build(Package(Theme(
            Slot("accent1", """<a:srgbClr val="4472C4"><a:lumMod val="60000"/><a:lumOff val="40000"/></a:srgbClr>"""))));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(0x44_72C4u));
    }

    [Fact]
    public void The_first_colour_child_of_a_slot_wins()
    {
        // CT_Color holds exactly one child. Schema-invalid markup with two must resolve
        // deterministically, and "first wins" is the implemented rule.
        ThemeRunResult run = ThemeRun.Build(Package(Theme(
            Slot("accent1", """<a:srgbClr val="00B0F0"/><a:srgbClr val="FF0000"/>"""))));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(0x00_B0F0u));
    }

    [Fact]
    public void The_font_scheme_yields_the_major_and_minor_latin_typefaces()
    {
        // §6.4: a font carrying scheme/@val takes the theme's latin typeface. The east-asian and
        // complex-script faces are the text module's at M5, so they are deliberately not read.
        ThemeRunResult run = ThemeRun.Build(Package(Theme(
            [Slot("accent1", Literal(4))],
            """<a:fontScheme name="P"><a:majorFont><a:latin typeface="Cambria"/><a:ea typeface="Meiryo"/><a:cs typeface="Arial"/></a:majorFont><a:minorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont></a:fontScheme>""")));

        run.Theme.ShouldNotBeNull();
        run.Theme.MajorLatinTypeface.ShouldBe("Cambria");
        run.Theme.MinorLatinTypeface.ShouldBe("Calibri");
    }

    [Fact]
    public void An_empty_typeface_attribute_is_no_typeface()
    {
        // A theme spells "no face here" as typeface="". Reading it as a font name would make the
        // text module look for a family called the empty string.
        ThemeRunResult run = ThemeRun.Build(Package(Theme(
            [Slot("accent1", Literal(4))],
            """<a:fontScheme name="P"><a:majorFont><a:latin typeface=""/></a:majorFont><a:minorFont><a:latin typeface="Calibri"/></a:minorFont></a:fontScheme>""")));

        run.Theme.ShouldNotBeNull();
        run.Theme.MajorLatinTypeface.ShouldBeNull();
        run.Theme.MinorLatinTypeface.ShouldBe("Calibri");
    }

    [Fact]
    public void A_theme_with_no_colour_scheme_at_all_yields_twelve_unset_slots()
    {
        ThemeRunResult run = ThemeRun.Build(Package(
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}" name="P"><a:themeElements><a:clrScheme name="P"/><a:fontScheme name="P"/><a:fmtScheme name="P"/></a:themeElements></a:theme>"""));

        run.Theme.ShouldNotBeNull();
        run.Theme.Slots.Count.ShouldBe(ResolvedTheme.SlotCount);
        run.Theme.Slots.ShouldAllBe(static slot => slot == null);
    }

    [Fact]
    public void A_colour_outside_the_theme_elements_colour_scheme_is_not_a_slot()
    {
        // The depth-relative walk under test. a:srgbClr occurs all over a theme part — in
        // a:fmtScheme's fill styles, and again in every a:extraClrSchemeLst entry — so a reader
        // matching the name alone would take a gradient stop or a spare scheme as accent1.
        ThemeRunResult run = ThemeRun.Build(Package(
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}" name="P"><a:themeElements><a:clrScheme name="P"><a:accent1><a:srgbClr val="00B0F0"/></a:accent1></a:clrScheme><a:fontScheme name="P"/><a:fmtScheme name="P"><a:fillStyleLst><a:solidFill><a:srgbClr val="123456"/></a:solidFill></a:fillStyleLst></a:fmtScheme></a:themeElements><a:extraClrSchemeLst><a:extraClrScheme><a:clrScheme name="Decoy"><a:accent1><a:srgbClr val="FF00FF"/></a:accent1><a:dk1><a:srgbClr val="FF00FF"/></a:dk1></a:clrScheme></a:extraClrScheme></a:extraClrSchemeLst></a:theme>"""));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(0x00_B0F0u));
        run.Theme.Color(ThemeColorSlot.Dark1).ShouldBeNull();
        run.Theme.Slots.ShouldNotContain(Rgba.FromRgb(0x12_3456u));
        run.Theme.Slots.ShouldNotContain(Rgba.FromRgb(0xFF_00FFu));
    }

    [Fact]
    public void A_colour_scheme_outside_theme_elements_is_never_read()
    {
        // The same guard from the other side: a part whose only a:clrScheme sits in
        // a:extraClrSchemeLst declares no theme colours at all.
        ThemeRunResult run = ThemeRun.Build(Package(
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}" name="P"><a:extraClrSchemeLst><a:extraClrScheme><a:clrScheme name="Decoy"><a:accent1><a:srgbClr val="FF00FF"/></a:accent1></a:clrScheme></a:extraClrScheme></a:extraClrSchemeLst><a:themeElements><a:fontScheme name="P"><a:minorFont><a:latin typeface="Calibri"/></a:minorFont></a:fontScheme></a:themeElements></a:theme>"""));

        run.Theme.ShouldNotBeNull();
        run.Theme.Slots.ShouldAllBe(static slot => slot == null);
        run.Theme.MinorLatinTypeface.ShouldBe("Calibri");
    }

    [Fact]
    public void A_second_colour_scheme_under_theme_elements_is_not_read()
    {
        // CT_BaseStyles declares one a:clrScheme, so a part carrying two is schema-invalid — and
        // Rendlio does not validate, so something has to decide. The reader takes the first and
        // ignores the rest. Untested, the guard flag that implements that would be indistinguishable
        // from no guard at all on every well-formed file, and the day a producer emitted two the
        // behaviour would be whatever the loop happened to do — here, silently last-wins.
        ThemeRunResult run = ThemeRun.Build(Package(
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}" name="P"><a:themeElements><a:clrScheme name="First"><a:accent1><a:srgbClr val="4472C4"/></a:accent1></a:clrScheme><a:clrScheme name="Second"><a:accent1><a:srgbClr val="FF00FF"/></a:accent1><a:dk1><a:srgbClr val="FF00FF"/></a:dk1></a:clrScheme><a:fontScheme name="P"/></a:themeElements></a:theme>"""));

        run.Theme.ShouldNotBeNull();
        run.Theme.Color(ThemeColorSlot.Accent1).ShouldBe(Rgba.FromRgb(0x44_72C4u));
        run.Theme.Color(ThemeColorSlot.Dark1).ShouldBeNull();
        run.Theme.Slots.ShouldNotContain(Rgba.FromRgb(0xFF_00FFu));
    }

    [Fact]
    public void A_second_font_scheme_under_theme_elements_is_not_read()
    {
        // The same guard on the §6.4 half. First wins, so the typefaces a later child declares
        // cannot displace the ones the part opened with.
        ThemeRunResult run = ThemeRun.Build(Package(
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}" name="P"><a:themeElements><a:clrScheme name="P"/><a:fontScheme name="First"><a:majorFont><a:latin typeface="Cambria"/></a:majorFont><a:minorFont><a:latin typeface="Calibri"/></a:minorFont></a:fontScheme><a:fontScheme name="Second"><a:majorFont><a:latin typeface="Decoy"/></a:majorFont><a:minorFont><a:latin typeface="Decoy"/></a:minorFont></a:fontScheme></a:themeElements></a:theme>"""));

        run.Theme.ShouldNotBeNull();
        run.Theme.MajorLatinTypeface.ShouldBe("Cambria");
        run.Theme.MinorLatinTypeface.ShouldBe("Calibri");
    }

    [Fact]
    public void A_malformed_theme_part_is_W1005_and_the_conversion_continues()
    {
        // §1.4's optional path: the part is skipped, the run continues, and the workbook counts as one
        // without a theme.
        ThemeRunResult run = ThemeRun.Build(Package("<a:theme><a:themeElements></a:theme>"));

        run.Theme.ShouldBeSameAs(OfficeThemes.Default);
        run.Warning(ParseWarnings.MalformedOptionalPart).Message
            .ShouldBe($"Optional part {ThemePart} cannot be read; part skipped.");
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_theme_reached_from_somewhere_other_than_the_workbook_is_not_the_workbooks_theme()
    {
        // A chart part may carry a theme of its own; §6.7.2's scheme is the workbook's, so the
        // relationship's source decides rather than the role alone.
        ThemeRunResult run = ThemeRun.Build(TestPackage.Of(
            (
                "[Content_Types].xml",
                TestPackage.ContentTypes(
                    ("/xl/workbook.xml", TestPackage.WorkbookType),
                    ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                    ("/" + ThemePart, ThemeContentType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
            (
                "xl/worksheets/_rels/sheet1.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "theme", "../theme/theme1.xml"))),
            (ThemePart, Theme(Slot("accent1", Literal(4))))));

        run.Theme.ShouldBeSameAs(OfficeThemes.Default);
    }

    [Fact]
    public void The_same_theme_part_reads_to_the_same_slots_twice()
    {
        // FS-00 §3 R4, and the assertion the sysClr fixture's README asks for: nothing here reads
        // the host system palette, so two runs over the same bytes agree.
        byte[] container = Package(Theme(
            Slot("dk1", """<a:sysClr val="windowText"/>"""),
            Slot("accent1", """<a:srgbClr val="4472C4"/>""")));

        ThemeRunResult first = ThemeRun.Build(container);
        ThemeRunResult second = ThemeRun.Build(container);

        second.Theme.ShouldNotBeNull();
        first.Theme.ShouldNotBeNull();
        second.Theme.Slots.ShouldBe(first.Theme.Slots);
        second.Report.Warnings.Select(static warning => warning.Message)
            .ShouldBe(first.Report.Warnings.Select(static warning => warning.Message));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        using var stream = new MemoryStream(Package(Theme(Slot("accent1", Literal(4)))), writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(stream, governor);
        var report = new ReportBuilder(GuardedRun.Messages);
        var graph = OpcPartGraph.Build(package, governor, report);

        Should.Throw<ArgumentNullException>(() => ThemeReader.Read(null!, graph, governor, report, null));
        Should.Throw<ArgumentNullException>(() => ThemeReader.Read(package, null!, governor, report, null));
        Should.Throw<ArgumentNullException>(() => ThemeReader.Read(package, graph, null!, report, null));
        Should.Throw<ArgumentNullException>(() => ThemeReader.Read(package, graph, governor, null!, null));
    }

    private static string Literal(int index) =>
        $"""<a:srgbClr val="{(0x11_1100 + index).ToString("X6", System.Globalization.CultureInfo.InvariantCulture)}"/>""";

    private static string Slot(string name, string color) => $"<a:{name}>{color}</a:{name}>";

    private static string Theme(params string[] slots) => Theme(slots, """<a:fontScheme name="P"/>""");

    private static string Theme(string[] slots, string fontScheme)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append($"""<a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}" name="Probe">""");
        xml.Append("<a:themeElements>");
        xml.Append("""<a:clrScheme name="Probe">""");
        foreach (string slot in slots)
        {
            xml.Append(slot);
        }

        xml.Append("</a:clrScheme>");
        xml.Append(fontScheme);
        xml.Append("""<a:fmtScheme name="Probe"/>""");
        xml.Append("</a:themeElements></a:theme>");
        return xml.ToString();
    }

    private static string Properties(string? version) =>
        version is null ? string.Empty : $"<workbookPr defaultThemeVersion=\"{version}\"/>";

    private static byte[] WithoutPart(string version) => TestPackage.Of(
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", TestPackage.Workbook(properties: Properties(version))),
        ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()));

    private static byte[] Package(string theme, string? version = null) => TestPackage.Of(
        (
            "[Content_Types].xml",
            TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/" + ThemePart, ThemeContentType))),
        ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
        ("xl/workbook.xml", TestPackage.Workbook(properties: Properties(version))),
        (
            "xl/_rels/workbook.xml.rels",
            TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "theme", "theme/theme1.xml"))),
        ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
        (ThemePart, theme));
}
