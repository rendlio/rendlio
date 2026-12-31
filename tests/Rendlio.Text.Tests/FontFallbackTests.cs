using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// Letters the font in use does not have, drawn with the fonts the user has given or allowed (FS-06 §6.4,
/// §10): which one takes them, what happens to a letter nobody has, and what the report says.
/// </summary>
public sealed class FontFallbackTests
{
    private const string Han = TextFixtures.CjkCoverage;

    private static string FixtureFonts =>
        TextRepoPaths.FixtureFile(TextFixtures.CjkFallback, TextFixtures.FontsDirectory);

    /// <summary>FS-06 §10's table: a font of the kind, and the families Excel asked, first to last.</summary>
    public static TheoryData<string, string[]> Orders() => new()
    {
        {
            "Calibri",
            [
                "Cambria Math", "MS Gothic", "Yu Gothic", "Malgun Gothic", "Microsoft JhengHei", "Microsoft YaHei",
                "MingLiU-ExtB", "Segoe UI Emoji", "Segoe UI Symbol",
            ]
        },
        {
            "Times New Roman",
            [
                "Cambria Math", "MS Mincho", "Yu Gothic", "PMingLiU", "SimSun", "Microsoft YaHei", "Batang", "Malgun Gothic",
                "PMingLiU-ExtB", "Segoe UI Emoji", "Segoe UI Symbol",
            ]
        },
        {
            "Courier New",
            [
                "Cambria Math", "Yu Gothic", "Malgun Gothic", "Microsoft JhengHei", "Microsoft YaHei", "MingLiU-ExtB",
                "Segoe UI Emoji", "Segoe UI Symbol",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(Orders))]
    public void The_fonts_are_asked_in_the_order_measured_in_Excel(string inUse, string[] order)
    {
        // Every family has ten letters, each beginning one letter after the one before it in the order. So the
        // tenth letter of a family is in the nine after it too, and in none before it. The scan runs
        // against the order, and a family that is on no list comes first in it.
        string letters = string.Concat(Enumerable.Range('一', order.Length + 9).Select(static letter => (char)letter));
        FakeSystemFontSource fonts = new FakeSystemFontSource().WithBytes("0", Font("Aardvark CJK", letters[..10]));
        for (int index = 0; index < order.Length; index++)
        {
            fonts.WithBytes(((char)('z' - index)).ToString(), Font(order[index], letters[index..(index + 10)]));
        }

        using var run = new ShaperRun(TestOptions.Default with { UseSystemFonts = true, SystemFonts = fonts });

        order.Select((_, index) => Drawn(run, letters[(index + 9)..(index + 10)], inUse).ShouldHaveSingleItem().Family).ShouldBe(order);
    }

    [Fact]
    public void A_range_is_divided_where_a_font_ends_and_stays_with_the_next_one_as_long_as_that_has_it()
    {
        // 客户价格表, "price list for customers", as Excel prints it in a Calibri cell: 客 in one font, 户 in
        // the next that has it, and the rest in that one too, though the first has it as well.
        using ShaperRun run = Fixture();

        Drawn(run, "客户价格表").ShouldBe([(TextFixtures.EastOne.Family, "客"), (TextFixtures.EastTwo.Family, "户价格表")]);
    }

    [Fact]
    public void Every_cell_of_the_fixture_is_drawn_and_the_text_around_stays_in_its_font()
    {
        using ShaperRun run = Fixture();

        // The Japanese one is three runs of one font: hiragana, katakana and kanji are three scripts.
        TextFixtures.CjkFallbackCells.Select(cell => string.Join(" | ", Drawn(run, cell).Select(static part => part.Text))).ShouldBe(
        [
            "客 | 户价格表",
            "ひら | カタ | 中文",
            "고객 |   | 가격표",
            "Nr.  | 中 |  10",
            "中 | 㐀 | 文",
            "ascii",
        ]);

        // Only the one letter nobody has is a box.
        run.Shape(ShapedRuns.Of("中㐀文", TextFixtures.CalibriFamily)).MissingGlyphCount.ShouldBe(1);
    }

    [Fact]
    public void Without_the_folder_the_range_goes_to_the_last_resort_as_a_whole()
    {
        using var run = new ShaperRun(TestOptions.Default);

        Drawn(run, "客户价格表").ShouldBe([(FontResolver.LastResortFamily, "客户价格表")]);
        run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldBeEmpty();
    }

    [Fact]
    public void The_report_names_the_font_and_the_option_it_came_by()
    {
        using ShaperRun run = Fixture();

        run.Shape(ShapedRuns.Of("ひらカタ中文", TextFixtures.CalibriFamily));

        run.Report.Fonts.Substitutions.ShouldBe(
        [
            new FontSubstitution("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Calibri", TextFixtures.EastOne.Family, FontSubstitutionReason.Fallback),
        ]);
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldHaveSingleItem().Message
            .ShouldBe("Some characters are not in the font used for 'Calibri'; they are drawn with 'Rendlio Fixture East One'.");
        run.Warnings(TextWarnings.CjkTextDetected).ShouldBeEmpty();
        run.Warnings(TextWarnings.MissingGlyphs).ShouldBeEmpty();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.Feature(Features.F_TXT_FontsDir, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void A_cell_is_counted_once_however_often_it_is_measured_and_wherever_the_letters_are()
    {
        using ShaperRun run = Fixture();
        StyledRun text = ShapedRuns.Of("中 a 中 b 中", TextFixtures.CalibriFamily, bold: true);

        ReportLocation[] cells = [ReportLocation.ForCell("Sheet1", "A1"), ReportLocation.ForCell("Sheet1", "A2")];

        // As the layout does it: how wide is each, and how wide when it is smaller. So far nothing is on a page.
        foreach (ReportLocation cell in cells)
        {
            run.Shaper.Measure([text], cell);
            run.Shaper.Measure([text with { SizePt = 9.0 }], cell);
        }

        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldBeNull();
        run.Warnings(TextWarnings.CharactersFromAnotherFont).ShouldBeEmpty();

        // Then each is drawn, and drawn again on the next page, whose title rows these are.
        foreach (CellOccasion occasion in (ReadOnlySpan<CellOccasion>)[CellOccasion.First, CellOccasion.Repeat])
        {
            foreach (ReportLocation cell in cells)
            {
                run.Shaper.ShapeCell([[text]], cell, occasion);
            }
        }

        FeatureEntry hops = run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull();
        hops.Locations.ShouldBe(cells);
        hops.Count.ShouldBe(2);

        // The bold it does not have is made, in both cells, and said once for each.
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(2);
        run.Resolver.Faces.Single(static face => face.UsedFamily == TextFixtures.EastOne.Family).Synthetic.ShouldBe(SyntheticStyle.Bold);
    }

    [Fact]
    public void A_stacked_cell_of_a_repeated_title_row_is_counted_once()
    {
        using ShaperRun run = Fixture();
        ReportLocation[] cells = [ReportLocation.ForCell("Sheet1", "A1"), ReportLocation.ForCell("Sheet1", "B1")];

        // Two stacked headings, on the first page and again on the next one.
        foreach (CellOccasion occasion in (ReadOnlySpan<CellOccasion>)[CellOccasion.First, CellOccasion.Repeat])
        {
            foreach (ReportLocation cell in cells)
            {
                ShapedVerticalText stack = run.Shaper.ShapeVertical(
                    "中文",
                    new FontKey(TextFixtures.CalibriFamily, Bold: false, Italic: false),
                    ShapedRuns.SizePt,
                    ShapedRuns.Rgba,
                    ShapedRuns.StackOrigin,
                    cell,
                    occasion);
                stack.Ops.Select(op => run.Resolver.GetFace(op.FontId).UsedFamily)
                    .ShouldBe([TextFixtures.EastOne.Family, TextFixtures.EastOne.Family]);
            }
        }

        FeatureEntry hops = run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull();
        hops.Locations.ShouldBe(cells);
        hops.Count.ShouldBe(2);
    }

    [Fact]
    public void A_bundled_family_that_has_the_letters_goes_before_the_folder()
    {
        // U+0301 is in Caladea and in the folder. It was Caladea's before there was a folder.
        using TempFontDirectory directory = TempFontDirectory.Create().With("face.ttf", Font("MS Gothic", "abcdefghí"));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Fallback(new FontKey(ShapedRuns.BundledFamily, Bold: false, Italic: false), 0x0301).UsedFamily.ShouldBe("Caladea");
    }

    [Fact]
    public void A_bundled_family_goes_before_the_folder_in_a_part_of_a_text_too()
    {
        // No bundled family has both, so the text is divided. The folder's font has both, and gets the one that
        // was a box before there was a folder; after it, it keeps the other one as well.
        using TempFontDirectory directory = TempFontDirectory.Create().With("face.ttf", Font("MS Gothic", "☺一丁丂七丄丅丆万中"));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        Drawn(run, "☺中").ShouldBe([("Liberation Sans", "☺"), ("MS Gothic", "中")]);
        Drawn(run, "中☺").ShouldBe([("MS Gothic", "中☺")]);
    }

    [Fact]
    public void The_folder_goes_before_the_fonts_of_the_computer_whatever_their_names()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With("face.ttf", Font("Zebra CJK", Han));
        FakeSystemFontSource system = new FakeSystemFontSource().WithBytes("MS Gothic#0", Font("MS Gothic", Han));
        FontResolverOptions both = TestOptions.WithFontsDirectory(directory.Path) with { UseSystemFonts = true, SystemFonts = system };

        using var withFolder = new ShaperRun(both);
        Drawn(withFolder, "中").ShouldBe([("Zebra CJK", "中")]);

        using var without = new ShaperRun(both with { FontDirectories = [] });
        Drawn(without, "中").ShouldBe([("MS Gothic", "中")]);
        without.Feature(Features.F_TXT_SystemFonts, FeatureStatus.Rendered).ShouldNotBeNull();

        // Not allowed is not asked, and in the sandbox neither of the two is.
        using var notAllowed = new ShaperRun(both with { FontDirectories = [], UseSystemFonts = false });
        Drawn(notAllowed, "中").ShouldBe([(FontResolver.LastResortFamily, "中")]);
        using var sandboxed = new ShaperRun(both with { Sandbox = TestOptions.Sandboxed().Sandbox });
        Drawn(sandboxed, "中").ShouldBe([(FontResolver.LastResortFamily, "中")]);
        system.Enumerations.ShouldBe(2);
    }

    [Fact]
    public void Families_on_no_list_are_asked_in_the_order_of_the_folder()
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("b.ttf", Font("Alpha CJK", Han))
            .With("a.ttf", Font("Omega CJK", Han));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        Drawn(run, "中").ShouldBe([("Omega CJK", "中")]);
    }

    [Fact]
    public void A_font_that_says_nothing_of_its_kind_is_of_the_kind_its_name_has()
    {
        // Neither font in use fills in its OS/2 class or its PANOSE. Garamond is on FS-06 §1 step 5b's list of
        // serif families, and the other is on no list.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("a.ttf", Font("Garamond", TextFixtures.DefaultCoverage))
            .With("b.ttf", Font("Rendlio Unheard Of", TextFixtures.DefaultCoverage))
            .With("c.ttf", Font("MS Gothic", Han))
            .With("d.ttf", Font("MS Mincho", Han));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        Drawn(run, "1中", "Garamond").ShouldBe([("Garamond", "1"), ("MS Mincho", "中")]);
        Drawn(run, "1中", "Rendlio Unheard Of").ShouldBe([("Rendlio Unheard Of", "1"), ("MS Gothic", "中")]);
    }

    [Fact]
    public void A_letter_whose_glyph_the_font_does_not_have_is_looked_for_in_the_next_one()
    {
        // The first font's cmap sends 中 to glyph 500, and it has eleven.
        byte[] cmap = SyntheticSfnt.Cmap((
            SyntheticSfnt.WindowsPlatform,
            SyntheticSfnt.WindowsBmpEncoding,
            SyntheticSfnt.SegmentedSubtable(('一', '一', 1), ('中', '中', 500))));
        byte[] past = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            [.. Tables(Font("MS Gothic", Han)).Select(table => table.Tag == "cmap" ? ("cmap", cmap) : table)]);
        using TempFontDirectory directory = TempFontDirectory.Create().With("a.ttf", past).With("b.ttf", Font("Yu Gothic", Han));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        Drawn(run, "一").ShouldBe([("MS Gothic", "一")]);
        Drawn(run, "中").ShouldBe([("Yu Gothic", "中")]);
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldBeEmpty();
    }

    [Fact]
    public void A_private_use_character_is_not_looked_for_in_another_font()
    {
        // Every icon font has one at U+E001, and each another. Between two letters it is a box, and the font of
        // the letters, which has a sign there, does not lend it.
        FakeSystemFontSource fonts = new FakeSystemFontSource().WithBytes("icons", Font("Icons", "一丁丂七丄丅丆万丈\uE001"));
        using var run = new ShaperRun(TestOptions.Default with { UseSystemFonts = true, SystemFonts = fonts });

        Drawn(run, "一\uE001丁").ShouldBe([("Icons", "一"), (FontResolver.LastResortFamily, "\uE001"), ("Icons", "丁")]);
    }

    [Fact]
    public void A_text_as_long_as_a_cell_may_be_is_divided_at_every_letter()
    {
        // The font in use has every other letter of it.
        FakeSystemFontSource fonts = new FakeSystemFontSource()
            .WithBytes("a", Font("In Use", "一丁丂七丄丅丆万丈三"))
            .WithBytes("b", Font("Other", "上下丌不与丏丐丑丒专"));
        using var run = new ShaperRun(TestOptions.Default with { UseSystemFonts = true, SystemFonts = fonts });
        string text = string.Concat(Enumerable.Repeat("一不", 16_000));

        IReadOnlyList<(string Family, string Text)> drawn = Drawn(run, text, "In Use");

        drawn.Count.ShouldBe(32_000);
        drawn.Take(3).ShouldBe([("In Use", "一"), ("Other", "不"), ("In Use", "一")]);
    }

    [Fact]
    public void A_family_gives_the_face_of_the_requested_style()
    {
        // Noto Sans CJK: the black weight's file comes first in the folder and says "Noto Sans CJK" as the
        // regular one does, but not in name ID 1.
        byte[] black = Weight("Rendlio Sans CJK Black", bold: false);
        byte[] regular = Weight("Rendlio Sans CJK", bold: false);
        byte[] bold = Weight("Rendlio Sans CJK", bold: true);
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("Rendlio-Black.ttf", black).With("Rendlio-Bold.ttf", bold).With("Rendlio-Regular.ttf", regular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Fallback(new FontKey("Calibri", Bold: false, Italic: false), '5').UsedFamily.ShouldBe("Carlito", "a digit is everybody's");
        ResolvedFont upright = run.Fallback(new FontKey("Calibri", Bold: false, Italic: false), '中');
        ResolvedFont strong = run.Fallback(new FontKey("Calibri", Bold: true, Italic: false), '中');

        upright.UsedFamily.ShouldBe("Rendlio Sans CJK");
        upright.FontBytes.ShouldBe(regular);
        strong.FontBytes.ShouldBe(bold);
        strong.Synthetic.ShouldBe(SyntheticStyle.None);

        static byte[] Weight(string name, bool bold)
        {
            byte[] font = TextFixtures.Font(new FixtureFace("", "Rendlio Sans CJK", bold, Italic: false, FsType: 0, Han));
            byte[] names = SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, name), TextFixtures.WindowsName(16, "Rendlio Sans CJK"));
            return SyntheticSfnt.Assemble(
                SyntheticSfnt.TrueTypeVersion,
                [.. Tables(font).Select(table => table.Tag == "name" ? ("name", names) : table)]);
        }
    }

    [Theory]
    [InlineData("RB", true, false)]
    [InlineData("RI", false, true)]
    [InlineData("R", false, false)]
    public void A_bold_italic_letter_of_another_font_keeps_what_that_font_can_give(
        string shipped,
        bool usedBold,
        bool usedItalic)
    {
        // Yu Gothic has a bold face and no italic one: Excel slants the bold one, as in a cell whose own font
        // it is (FS-06 §1).
        using var directory = TempFontDirectory.Create();
        foreach (char style in shipped)
        {
            directory.With(new FixtureFace($"Han-{style}.ttf", "Rendlio Han", style == 'B', style == 'I', 0, Han));
        }

        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont letter = run.Fallback(new FontKey("Calibri", Bold: true, Italic: true), '中');

        letter.UsedFamily.ShouldBe("Rendlio Han");
        letter.UsedBold.ShouldBe(usedBold);
        letter.UsedItalic.ShouldBe(usedItalic);
        letter.Synthetic.ShouldBe(
            (usedBold ? SyntheticStyle.None : SyntheticStyle.Bold)
            | (usedItalic ? SyntheticStyle.None : SyntheticStyle.Oblique));
    }

    [Fact]
    public void A_font_whose_licence_forbids_embedding_is_named_and_the_next_one_draws()
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("a.ttf", Font("MS Gothic", Han, fsType: 0x0002))
            .With("b.ttf", Font("Yu Gothic", Han));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        Drawn(run, "中").ShouldBe([("Yu Gothic", "中")]);
        Drawn(run, "文").ShouldBe([("Yu Gothic", "文")]);
        run.Warnings(TextWarnings.EmbeddingRestricted).ShouldHaveSingleItem().Message
            .ShouldBe("Font 'MS Gothic' forbids embedding (fsType); not used.");
    }

    [Fact]
    public void A_family_is_judged_by_a_face_that_may_be_embedded()
    {
        // The first file of the family may not be embedded and has other letters. The second may, and has these.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("a.ttf", Font("MS Gothic", "0123456789", fsType: 0x0002))
            .With("b.ttf", Font("MS Gothic", Han))
            .With("c.ttf", Font("Yu Gothic", Han));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        Drawn(run, "中").ShouldBe([("MS Gothic", "中")]);
    }

    [Fact]
    public void A_damaged_font_is_named_and_the_next_one_draws()
    {
        // Its first glyph ends inside its points. The scan does not see that; whoever draws with it does.
        byte[] damaged = Font("MS Gothic", Han, outlineUnits: 300);
        damaged = SyntheticSfnt.PatchUInt16(damaged, SyntheticSfnt.TableOffset(damaged, "glyf") + 10, 0x7000);
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("a.ttf", damaged)
            .With("b.ttf", Font("Yu Gothic", Han));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        Drawn(run, "中").ShouldBe([("Yu Gothic", "中")]);
        Drawn(run, "文").ShouldBe([("Yu Gothic", "文")]);
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem().Message
            .ShouldBe("Font file 'a.ttf' in fonts directory could not be read; ignored.");
    }

    [Fact]
    public void The_same_folder_gives_the_same_fonts_in_the_same_order()
    {
        string[] first = Report();

        Report().ShouldBe(first);

        static string[] Report()
        {
            using ShaperRun run = Fixture();
            foreach (string cell in TextFixtures.CjkFallbackCells)
            {
                run.Shape(ShapedRuns.Of(cell, TextFixtures.CalibriFamily));
            }

            return
            [
                CompatibilityReportSerializer.ToJson(run.Report),
                .. run.Resolver.Faces.Select(static face => $"{face.IrFontId} {face.UsedFamily} {face.SourceSha256}"),
            ];
        }
    }

    private static ShaperRun Fixture() => new(TestOptions.WithFontsDirectory(FixtureFonts));

    /// <summary>What draws a text: each font, and the characters it takes.</summary>
    private static IReadOnlyList<(string Family, string Text)> Drawn(ShaperRun run, string text, string family = TextFixtures.CalibriFamily) =>
        [.. run.ShapeText(text, family).Ops.Select(op => (run.Resolver.GetFace(op.FontId).UsedFamily, op.Unicode))];

    /// <summary>A font of ten characters.</summary>
    private static byte[] Font(string family, string covers, int fsType = 0, int outlineUnits = 0) =>
        TextFixtures.Font(new FixtureFace("", family, Bold: false, Italic: false, fsType, covers, outlineUnits));

    private static IEnumerable<(string Tag, byte[] Bytes)> Tables(byte[] font)
    {
        for (int record = SyntheticSfnt.OffsetTableLength; ; record += SyntheticSfnt.DirectoryRecordLength)
        {
            string tag = System.Text.Encoding.ASCII.GetString(font, record, 4);
            int at = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            yield return (tag, font[at..(at + length)]);
            if (tag == "post")
            {
                yield break;
            }
        }
    }
}
