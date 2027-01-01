using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §11.4's geometry, §11.1's run state and §12's place for both, through <see cref="LayoutEngine"/>
/// over models built by hand: Letter portrait with the Normal margins, so the span is
/// <c>[50.4, 561.6]</c>, the header band starts at 21.6 and the footer band ends at 770.4.
/// </summary>
public sealed class HeaderFooterComposerTests
{
    private const double Left = 50.4;
    private const double Right = 612.0 - 50.4;
    private const double PageHeight = 792.0;
    private const double Band = 21.6;
    private const double NormalSize = 11.0;

    /// <summary>One pixel of Excel's printer, 600 to the inch: every height below is a whole number of them.</summary>
    private const double Px = 0.12;

    /// <summary>Calibri 11 on the printer: how far it reaches above the baseline, and the whole line.</summary>
    private const double Ascent = 88 * Px;
    private const double Line = 121 * Px;

    /// <summary>The same of Calibri 20.</summary>
    private const double Ascent20 = 159 * Px;
    private const double Line20 = 212 * Px;

    /// <summary>How far a section of one line in one style stands off the span and off the band's edge.</summary>
    private const double Inset = 8 * Px;

    private const string Logo = "xl/media/image1.png";

    [Fact]
    public void The_header_is_painted_before_the_sheet_and_the_footer_after_it_both_outside_the_body_clip()
    {
        // §12, measured: Excel paints the header straight on the paper and the footer over everything.
        // The cell is what makes the page able to tell the three apart.
        IrPage page = Layout(Sheet("&LHello", "&LBye")).Result.Ir.Pages.ShouldHaveSingleItem();

        page.Ops.Select(static op => op.Op)
            .ShouldBe(["fillRect", "text", "save", "clipRect", "save", "clipRect", "text", "restore", "restore", "text"]);
        page.Ops.OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["Hello", "x", "Bye"]);

        // Named literally, so that it cannot drift into agreement with a wrong frame.
        PageAssembly.FrameOpCount.ShouldBe(4);
    }

    [Fact]
    public void A_header_picture_as_large_as_the_paper_lies_under_the_cells_and_one_of_a_footer_over_them()
    {
        // The way to make a watermark in Excel: `&C&G` with a picture of the whole paper. Painted after
        // the cells it hides every one of them.
        HeaderFooterPicture[] pictures =
            [.. ((string[])["CH", "CF"]).Select(static place => new HeaderFooterPicture(place, 612.0, PageHeight, PictureSource.Embedded, Logo))];
        (LayoutResult result, _) = Layout(
            [
                Sheet("&C&G", name: "Watermark") with { HeaderPictures = pictures },
                Sheet(string.Empty, "&C&G", name: "Stamp", index: 1) with { HeaderPictures = pictures },
            ],
            LayoutEngineRun.Options,
            media: PictureFramePainterTests.Media(Logo));

        result.Ir.Pages.Count.ShouldBe(2);
        result.Ir.Pages[0].Ops.Select(static op => op.Op).ShouldBe(["fillRect", "image", "save", "clipRect", "save", "clipRect", "text", "restore", "restore"]);
        result.Ir.Pages[1].Ops.Select(static op => op.Op).ShouldBe(["fillRect", "save", "clipRect", "save", "clipRect", "text", "restore", "restore", "image"]);
        result.Ir.Pages[0].Ops.OfType<IrImageOp>().ShouldHaveSingleItem().Rect.H.ShouldBe(PageHeight, tolerance: 4.0);
    }

    [Fact]
    public void A_bordered_page_keeps_layer_5_inside_the_clip_and_the_header_before_it()
    {
        // §12 wraps "the body layers 2–7" in save/clipRect/…/restore and emits the header outside that
        // clip. §9's border strokes are layer 5, so a page carrying both is the only shape that tells
        // the two apart: every other §11 test lays out a sheet with no border.
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x", style: 1))], name: "S") with
        {
            Print = Print("&LHello", string.Empty),
        };

        IrPage page = Layout([sheet], LayoutEngineRun.Options, Bordered()).Result.Ir.Pages.ShouldHaveSingleItem();

        page.Ops.Select(static op => op.Op)
            .ShouldBe(["fillRect", "text", "save", "clipRect", "line", "save", "clipRect", "text", "restore", "restore"]);

        page.InsideTheBodyClip().Select(static op => op.Op).ShouldBe(["line", "save", "clipRect", "text", "restore"]);
        IrTextOp header = page.UnderTheBody().ShouldHaveSingleItem().ShouldBeOfType<IrTextOp>();
        header.Unicode.ShouldBe("Hello");

        // What a render of this page would show, taken off the page's own clip rectangle rather
        // than off a repeated constant: the stroke lies within the body the clip states, the cell's
        // glyphs do too, and the header's baseline is above all of it — in §5.4's band, which is why
        // §12 puts it outside.
        IrRect body = page.Ops.OfType<IrClipRectOp>().First().Rect;
        IrLineOp stroke = page.Ops.OfType<IrLineOp>().ShouldHaveSingleItem();

        stroke.Y1.ShouldBeInRange(body.Y, body.Y + body.H);
        stroke.X1.ShouldBeInRange(body.X, body.X + body.W);
        page.InsideTheBodyClip().OfType<IrTextOp>().ShouldHaveSingleItem()
            .YBaselinePt.ShouldBeInRange(body.Y, body.Y + body.H);
        header.YBaselinePt.ShouldBeLessThan(body.Y);
    }

    [Fact]
    public void The_left_section_starts_at_the_left_margin_and_the_header_top_is_the_header_band()
    {
        // §11.4: "Left section left-aligned at span start"; §5.4: "the header block's top edge sits
        // at y = header". One line in one style stands eight pixels in from both.
        IrTextOp op = Text(Layout(Sheet("&LHello")))[0];

        op.XPt.ShouldBe(Left + Inset, tolerance: 1e-9);
        op.YBaselinePt.ShouldBe(Band + Inset + Ascent, tolerance: 1e-9);
        op.SizePt.ShouldBe(NormalSize);
    }

    [Theory]
    [InlineData("&LHello&B&I", "a style that no text follows is a second one")]
    [InlineData("&L&BHello&B", "so is the end of the only one")]
    [InlineData("&LHe&Bllo", "two styles")]
    [InlineData("&LHello\nyou", "two lines")]
    public void A_section_of_several_styles_or_lines_starts_at_the_margin_and_the_band_itself(string header, string why)
    {
        IrTextOp op = Text(Layout(Sheet(header)))[0];

        op.XPt.ShouldBe(Left, tolerance: 1e-9, why);
        op.YBaselinePt.ShouldBe(Band + Ascent, tolerance: 1e-9, why);
    }

    [Fact]
    public void The_center_section_is_centered_on_the_spans_midpoint()
    {
        // §11.4: "center section centered on the span's midpoint". The initial section is center
        // (§11.1 rule 1), so no marker is needed. One line in one style stands three pixels to the left.
        IrTextOp op = Text(Layout(Sheet("Hello")))[0];

        op.XPt.ShouldBe(((Left + Right) / 2.0) - (Advance("Hello") / 2.0) - (3 * Px), tolerance: 1e-9);
    }

    [Fact]
    public void The_right_section_ends_at_the_right_margin()
    {
        // §11.4: "right section right-aligned at span end".
        IrTextOp op = Text(Layout(Sheet("&RHello")))[0];

        (op.XPt + Advance("Hello")).ShouldBe(Right - Inset, tolerance: 1e-9);
    }

    [Fact]
    public void Colliding_sections_overlap_rather_than_reflow()
    {
        // §11.4: "Sections that collide simply overlap: each has the whole span". Two long sections
        // whose lines cross are each placed where their own rule puts them.
        string wide = new('W', 45);
        IrTextOp[] ops = Text(Layout(Sheet("&L" + wide + "&R" + wide)));

        ops.Length.ShouldBe(2);
        ops[0].XPt.ShouldBe(Left + Inset, tolerance: 1e-9);
        (ops[1].XPt + Advance(wide)).ShouldBe(Right - Inset, tolerance: 1e-9);
        (ops[0].XPt + Advance(wide)).ShouldBeGreaterThan(ops[1].XPt);
    }

    [Fact]
    public void A_line_longer_than_the_span_goes_on_in_the_next_one()
    {
        // §11.4: "A line longer than the span goes on in the next one", here twice; every line of the
        // section is aligned on its own, and the two sections beside it are where they were.
        const string Word = "wood ";
        string text = string.Concat(Enumerable.Repeat(Word, 50)).TrimEnd();
        IrTextOp[] ops = Text(Layout(Sheet("&L" + text + "&Rend")));

        ops.Length.ShouldBe(4);
        string.Concat(ops[..3].Select(static op => op.Unicode)).ShouldBe(text);
        ops[..3].ShouldAllBe(static op => op.XPt == Left);
        ops[0].Unicode.ShouldEndWith(Word);
        Advance(ops[0].Unicode.TrimEnd()).ShouldBeLessThanOrEqualTo(Right - Left);
        Advance(ops[0].Unicode + Word.TrimEnd()).ShouldBeGreaterThan(Right - Left);
        ops[1].YBaselinePt.ShouldBe(ops[0].YBaselinePt + Line, tolerance: 1e-9);
        ops[2].YBaselinePt.ShouldBe(ops[1].YBaselinePt + Line, tolerance: 1e-9);
        ops[3].YBaselinePt.ShouldBe(Band + Inset + Ascent, tolerance: 1e-9);
    }

    [Theory]

    // Between the margins, in printer pixels, and the words of the first line in Excel's own print of the header.
    [InlineData(3245, 7)]
    [InlineData(3265, 8)]
    public void A_header_divides_at_the_word_it_divides_at_in_Excel_where_the_font_has_widths_of_its_own(int spanPx, int words)
    {
        // Eight words of 392 pixels in Times New Roman 8 and seven blanks of 17 are 3,255; the design widths make 3,295.
        string header = "&L&\"Times New Roman,Regular\"&8" + string.Join(' ', Enumerable.Repeat("Advertisement", 8));
        double margin = (612.0 - (spanPx * Px)) / 2.0;
        Sheet sheet = Sheet(header);
        sheet = sheet with { Print = sheet.Print! with { PageMargins = new PageMargins(margin / 72.0, margin / 72.0, 1.0, 0.75, 0.3, 0.3) } };

        Text(Layout(sheet))[0].Unicode.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(words);
    }

    [Fact]
    public void Blanks_at_a_lines_end_stand_past_the_margin_it_is_aligned_to()
    {
        // §11.4. The blank a line wraps after, and the ones the string itself ends a line with.
        IrTextOp[] wrapped = Text(Layout(Sheet("&R" + string.Concat(Enumerable.Repeat("wood ", 30)))));
        IrTextOp[] ended = Text(Layout(Sheet("&Rone  \ntwo")));

        wrapped.Length.ShouldBe(2);
        wrapped[0].Unicode.ShouldEndWith("wood ");
        wrapped[0].XPt.ShouldBe(Right - Advance(wrapped[0].Unicode.TrimEnd()), tolerance: 1e-9);

        ended[0].Unicode.ShouldBe("one  ");
        ended[0].XPt.ShouldBe(Right - Advance("one"), tolerance: 1e-9);
    }

    /// <summary>FS-06 §6.5 in a header: letter by letter, and kerned beside a sign, in the section that holds it (measured).</summary>
    [Fact]
    public void A_sign_kerns_its_own_section_and_no_other()
    {
        IrTextOp[] ops = Text(Layout(Sheet("&LAVx → x&RAVx", footer: "&CAVx")));

        ops.Select(static op => op.Unicode).ShouldBe(["AVx → x", "AVx", "AVx"]);
        double plain = Advance("A");
        ops[0].Glyphs[0].AdvPt.ShouldBeLessThan(plain - 0.1);
        ops[1].Glyphs[0].AdvPt.ShouldBe(plain, tolerance: 1e-9);
        ops[2].Glyphs[0].AdvPt.ShouldBe(plain, tolerance: 1e-9);
    }

    [Fact]
    public void A_footer_that_wraps_grows_upward()
    {
        string text = string.Concat(Enumerable.Repeat("wood ", 30)).TrimEnd();
        IrTextOp[] ops = Text(Layout(Sheet(header: string.Empty, footer: "&R" + text)));

        ops.Length.ShouldBe(2);
        ops[1].YBaselinePt.ShouldBe(PageHeight - Band - Line + Ascent, tolerance: 1e-9);
        ops[0].YBaselinePt.ShouldBe(ops[1].YBaselinePt - Line, tolerance: 1e-9);
        (ops[1].XPt + Advance(ops[1].Unicode)).ShouldBe(Right, tolerance: 1e-9);
    }

    [Fact]
    public void A_header_at_half_the_size_has_room_for_twice_the_words_and_lines_half_as_high()
    {
        string text = string.Concat(Enumerable.Repeat("wood ", 50)).TrimEnd();
        Sheet half = Sheet("&L" + text) with
        {
            Print = Print("&L" + text, string.Empty) with { PageSetup = PageSetupRun.EmptyPageSetup with { Scale = 50 } },
        };

        IrTextOp[] ops = Text(Layout(half));

        ops.Length.ShouldBe(2);
        ops[0].SizePt.ShouldBe(NormalSize / 2.0);
        ops[1].YBaselinePt.ShouldBe(ops[0].YBaselinePt + (Line / 2.0), tolerance: 1e-9);

        // On the paper a word and its blank are 115 pixels wide, so the 4,260 between the margins hold 37 of them.
        ops[0].Unicode.Trim().Split(' ').Length.ShouldBe(37);
    }

    [Theory]

    // The room is what lies between the margins, in pixels on the paper, a few beside the one where Excel (16.0.20625)
    // takes the eighth word into the first line. Counted at 100 % each of these headers divides at another word.
    [InlineData("Times New Roman", 8, 60, 1922, 7)]
    [InlineData("Times New Roman", 8, 60, 1928, 8)]
    [InlineData("Times New Roman", 8, 75, 2405, 8)]
    [InlineData("Calibri", 11, 45, 2041, 8)]
    [InlineData("Arial", 9, 60, 2407, 7)]
    [InlineData("Arial", 9, 60, 2411, 8)]
    public void A_header_divides_by_the_widths_of_the_size_it_is_printed_at(string family, int size, int scale, int roomPx, int words)
    {
        string text = $"&L&\"{family},Regular\"&{size}{string.Join(' ', Enumerable.Repeat("Advertisement", 8))}";
        Sheet sheet = Sheet(text) with
        {
            Print = Print(text, string.Empty) with
            {
                PageSetup = PageSetupRun.EmptyPageSetup with { Scale = scale },
                PageMargins = PageSetupRun.EmptyPageMargins with { Left = 0.5, Right = 8.0 - (roomPx / 600.0) },
            },
        };

        Text(Layout(sheet))[0].Unicode.Trim().Split(' ').Length.ShouldBe(words);
    }

    [Fact]
    public void A_picture_is_stretched_over_the_gaps_to_its_texts_but_for_one_that_opens_its_section()
    {
        // §11.5: a text beside a picture stands 0.13 em of its own size away, and Excel draws the picture
        // over those gaps, unless it is the first thing of its section.
        HeaderFooterPicture[] logos =
            [.. ((string[])["LH", "RH"]).Select(static place => new HeaderFooterPicture(place, 60.0, 30.0, PictureSource.Embedded, Logo))];
        (LayoutResult result, CompatibilityReport report) = Layout(
            [Sheet("&L&Gafter&Rbefore&Gafter") with { HeaderPictures = logos }],
            LayoutEngineRun.Options,
            media: PictureFramePainterTests.Media(Logo));

        IrPage page = result.Ir.Pages.ShouldHaveSingleItem();
        IrRect[] pictures = [.. page.OutsideTheBodyClip().OfType<IrImageOp>().Select(static op => op.Rect)];
        IrTextOp[] texts = Text(page);
        const double Gap = 0.13 * 92 * Px;

        pictures.Length.ShouldBe(2);
        pictures[0].X.ShouldBe(Left, tolerance: 1e-9);
        texts[0].XPt.ShouldBe(Left + pictures[0].W + Gap, tolerance: 1e-9);

        pictures[1].W.ShouldBe(pictures[0].W + (2 * Gap), tolerance: 1e-9);
        pictures[1].X.ShouldBe(texts[1].XPt + Advance("before"), tolerance: 1e-9);
        texts[2].XPt.ShouldBe(pictures[1].X + pictures[1].W, tolerance: 1e-9);
        report.Feature(Features.F_LAY_HfPicture, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(2);
    }

    [Fact]
    public void Footer_lines_stack_upward_from_the_footer_band()
    {
        // §5.4: "the footer block's bottom edge sits at y = pageH − footer. Lines stack upward" —
        // two lines of Calibri 11 end on that edge, so the block starts two pitches above it.
        IrTextOp[] ops = Text(Layout(Sheet(header: string.Empty, footer: "&Lone\ntwo")));
        double top = PageHeight - Band - (2 * Line);

        ops.Select(static op => op.Unicode).ShouldBe(["one", "two"]);
        ops[0].YBaselinePt.ShouldBe(top + Ascent, tolerance: 1e-9);
        ops[1].YBaselinePt.ShouldBe(top + Line + Ascent, tolerance: 1e-9);
    }

    [Fact]
    public void Each_footer_section_ends_on_the_same_bottom_edge_whatever_its_line_count()
    {
        IrTextOp[] ops = Text(Layout(Sheet(header: string.Empty, footer: "&Lone\ntwo&Rone")));

        // The left section's last line and the right section's only line share a baseline, but for the
        // inset of a section that is one line in one style.
        ops.Select(static op => op.Unicode).ShouldBe(["one", "two", "one"]);
        ops[2].YBaselinePt.ShouldBe(ops[1].YBaselinePt - Inset, tolerance: 1e-9);
        ops[1].YBaselinePt.ShouldBe(ops[0].YBaselinePt + Line, tolerance: 1e-9);
    }

    [Fact]
    public void Line_pitch_is_the_line_height_of_the_lines_largest_font()
    {
        // §11.4: a line reaches above and below its baseline as far as the text that takes most there.
        // Line 1 carries 11 pt and 20 pt runs, so line 2 starts one 20 pt line below the band.
        IrTextOp[] ops = Text(Layout(Sheet("&Lsmall&20BIG\n&11next")));

        ops.Select(static op => op.Unicode).ShouldBe(["small", "BIG", "next"]);
        ops[0].YBaselinePt.ShouldBe(Band + Ascent20, tolerance: 1e-9);
        ops[1].YBaselinePt.ShouldBe(ops[0].YBaselinePt);
        ops[2].YBaselinePt.ShouldBe(Band + Line20 + Ascent, tolerance: 1e-9);
    }

    [Fact]
    public void An_empty_line_still_takes_a_pitch_from_the_state_font()
    {
        // Two consecutive breaks: the middle line has no run and still occupies a line, as high as the
        // style in force where it ends.
        IrTextOp[] ops = Text(Layout(Sheet("&Lone\n\nthree")));
        IrTextOp[] tall = Text(Layout(Sheet("&Lone\n&20\n&11three")));

        ops.Select(static op => op.Unicode).ShouldBe(["one", "three"]);
        ops[1].YBaselinePt.ShouldBe(ops[0].YBaselinePt + (2 * Line), tolerance: 1e-9);
        tall[1].YBaselinePt.ShouldBe(tall[0].YBaselinePt + Line + Line20, tolerance: 1e-9);
    }

    [Fact]
    public void Each_line_of_a_center_section_is_centered_on_its_own()
    {
        IrTextOp[] ops = Text(Layout(Sheet("&Cab\nabcdef")));

        ops[0].XPt.ShouldBe(((Left + Right) / 2.0) - (Advance("ab") / 2.0), tolerance: 1e-9);
        ops[1].XPt.ShouldBe(((Left + Right) / 2.0) - (Advance("abcdef") / 2.0), tolerance: 1e-9);
    }

    [Fact]
    public void scaleWithDoc_multiplies_the_sizes_by_the_scale_and_clear_leaves_them_alone()
    {
        // §11.4: "scaleWithDoc=1: the finished header or footer is multiplied by s/100; =0: always 100%".
        Sheet scaled = Sheet("&L&20Hi") with
        {
            Print = Print("&L&20Hi", string.Empty) with
            {
                PageSetup = PageSetupRun.EmptyPageSetup with { Scale = 50 },
            },
        };
        Sheet unscaled = scaled with
        {
            Print = scaled.Print! with
            {
                HeaderFooter = scaled.Print!.HeaderFooter! with { ScaleWithDoc = false },
            },
        };

        Text(Layout(scaled))[0].SizePt.ShouldBe(10.0);
        Text(Layout(unscaled))[0].SizePt.ShouldBe(20.0);

        // The heights scale with the size and the inset does not.
        Text(Layout(scaled))[0].YBaselinePt.ShouldBe(Band + Inset + (Ascent20 / 2.0), tolerance: 1e-9);
        Text(Layout(unscaled))[0].YBaselinePt.ShouldBe(Band + Inset + Ascent20, tolerance: 1e-9);
    }

    [Fact]
    public void scaleWithDoc_uses_the_scale_fit_mode_computed_and_not_the_ceiling_it_searched_from()
    {
        // §11.4 multiplies header/footer sizes by "s/100", and §5.3 is what `s` is: step 1 for a
        // stated scale, steps 2-7 for fit mode, where the search *replaces* the value step 1 would
        // have given. So the composer owes its factor to the setup the pagination pass narrowed, not
        // to the ceiling the resolver left it at. The sibling test above states @scale directly, and
        // at a stated scale those two setups are the same object — which is why it cannot see this.
        //
        // The scale is §5.3's own arithmetic on this class's Letter portrait: the body is
        // 612 - 100.8 = 511.2 pt wide and five 116.76 pt columns are 583.8 pt of sheet space. Step 5
        // takes the largest integer s holding one column strip - 583.8 x 0.87 = 507.9 fits,
        // 583.8 x 0.88 = 513.7 does not - so sX = 87, and @fitToHeight=0 leaves the row axis
        // unconstrained, so step 7's min is that 87. The single page is the other half of the
        // bracket: at any scale above 87 these columns need a second strip, so a search that landed
        // high would not produce one page at all.
        Sheet fitted = FiveColumns("&L&20Hi", fitMode: true);
        IrTextOp run = Text(Layout(fitted)).ShouldHaveSingleItem();

        run.SizePt.ShouldBe(20.0 * 0.87, tolerance: 1e-9);

        // And what the factor does *not* reach. §11.4 gives the band its own geometry — the span is
        // "[leftMargin, pageW − rightMargin]", stated with no scale in it — and scales font sizes
        // alone; §5.3's "every coordinate" is the sheet-space-to-page-space mapping body content is
        // paginated in, which a header is never in. So the left section still starts at the margin
        // itself, not at 43.848.
        run.XPt.ShouldBe(Left + Inset, tolerance: 1e-9);

        // The two controls that make 17.4 mean "the computed scale reached the composer" rather than
        // "some factor did". The same five columns outside fit mode state no @scale at all, so step 1
        // gives 100 and the header is the stated size — and at 100 they need the second column strip
        // the search exists to avoid, so the page count is step 5's work stated from the other side:
        // one page above is only reachable at s ≤ 87, and 17.4 pt only at exactly 87.
        IReadOnlyList<IrPage> unfitted = Layout(FiveColumns("&L&20Hi", fitMode: false)).Result.Ir.Pages;

        unfitted.Count.ShouldBe(2);
        Text(unfitted[0]).ShouldHaveSingleItem().SizePt.ShouldBe(20.0);

        // … and §11.4's "=0: always 100%" has to hold against a *computed* scale too, which is a
        // second thing a stated-scale test cannot reach: here the factor is available and refused.
        Sheet clear = fitted with
        {
            Print = fitted.Print! with
            {
                HeaderFooter = fitted.Print!.HeaderFooter! with { ScaleWithDoc = false },
            },
        };

        Text(Layout(clear)).ShouldHaveSingleItem().SizePt.ShouldBe(20.0);
    }

    [Fact]
    public void alignWithMargins_false_uses_three_quarters_of_an_inch_from_both_edges()
    {
        // §11.4: "three quarters of an inch from both edges of the paper". Two sheets differing only in
        // the attribute, and neither owes the report anything but the header it drew.
        Sheet aligned = Sheet("&LLeft&CCenter&RRight", name: "Aligned", index: 0);
        Sheet unaligned = Sheet("&LLeft&CCenter&RRight", name: "Unaligned", index: 1) with
        {
            Print = Print("&LLeft&CCenter&RRight", string.Empty) with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddHeader = "&LLeft&CCenter&RRight", AlignWithMargins = false },
            },
        };

        (LayoutResult result, CompatibilityReport report) = Layout(aligned, unaligned);

        const double Unaligned = 54.0;
        IrTextOp[] margins = Text(result.Ir.Pages[0]);
        IrTextOp[] edges = Text(result.Ir.Pages[1]);
        edges[0].XPt.ShouldBe(margins[0].XPt - Left + Unaligned, tolerance: 1e-9);
        edges[1].XPt.ShouldBe(margins[1].XPt, tolerance: 1e-9);
        edges[2].XPt.ShouldBe(margins[2].XPt - Right + (612.0 - Unaligned), tolerance: 1e-9);
        edges.Select(static op => op.YBaselinePt).ShouldBe(margins.Select(static op => op.YBaselinePt));

        report.Warnings(LayoutWarnings.AlignWithMarginsTreatedAsTrue).ShouldBeEmpty();
        report.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated).ShouldBeNull();
        report.Feature(Features.F_LAY_Hf, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(2);
    }

    [Fact]
    public void A_sheet_whose_pages_select_no_string_draws_nothing_and_records_nothing()
    {
        // §11.3: "Empty string = no header/footer". A sheet with no headerFooter at all, and one whose
        // only stated string is a first footer no page selects, both leave the frame alone.
        Sheet none = Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: "None", index: 0);
        Sheet unselected = Sheet(string.Empty, name: "Unselected", index: 1) with
        {
            Print = Print(string.Empty, string.Empty) with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { FirstFooter = "never", DifferentFirst = false },
            },
        };

        (LayoutResult result, CompatibilityReport report) = Layout(none, unselected);

        // "Draws nothing" is a claim about headers and footers, and it is read where they are: outside
        // the body clip. Both sheets carry a cell, so their pages are no longer empty — §8's content draws
        // inside the clip (RE-622), which is also why `Ir.Fonts` can no longer stand in for "no
        // header run was ever shaped". It says the opposite now, and deliberately: the one face is
        // the cell's, and it is asserted here so that a header leaking into it would still be a red.
        result.Ir.Pages.ShouldAllBe(static page => page.OutsideTheBodyClip().Count == 0);
        result.Ir.Pages.ShouldAllBe(static page => page.InsideTheBodyClip().OfType<IrTextOp>().Count() == 1);
        result.Ir.Fonts.ShouldHaveSingleItem();
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Hf);
        report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_HfVariants);

        // Less FS-06 §3's metric substitution, which is the honest floor of any layout run over a
        // sheet with a character on it now that §8 resolves the cell font: these sheets declare
        // Calibri, which is not bundled and which §3's table maps to Carlito. The exclusion is that
        // one code — a W5001 or a W5003 would still fail this, because either would mean a font
        // stopped resolving the way the sheet was authored.
        report.Warnings
            .Where(static warning => !string.Equals(
                warning.Code,
                TextWarnings.MetricCompatibleSubstitution,
                StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_first_footer_under_differentFirst_means_no_footer_on_the_first_paper()
    {
        // Rows 1 and 60 on Letter portrait: two pages, the first with the first header and no footer.
        Sheet sheet = TwoPages("S", 0, "&Lodd") with
        {
            Print = Print("&Lodd", "&Lfoot") with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with
                {
                    OddHeader = "&Lodd",
                    OddFooter = "&Lfoot",
                    FirstHeader = "&Lfirst",
                    FirstFooter = string.Empty,
                    DifferentFirst = true,
                },
            },
        };

        (LayoutResult result, CompatibilityReport report) = Layout(sheet);

        Text(result.Ir.Pages[0]).Select(static op => op.Unicode).ShouldBe(["first"]);
        Text(result.Ir.Pages[1]).Select(static op => op.Unicode).ShouldBe(["odd", "foot"]);
        report.Feature(Features.F_LAY_HfVariants, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void The_report_records_hf_per_sheet_that_drew_one_and_variants_only_where_an_attribute_is_set()
    {
        Sheet plain = Sheet("&Lplain", name: "Plain", index: 0);
        Sheet variants = Sheet("&Lodd", name: "Variants", index: 1) with
        {
            Print = Print("&Lodd", string.Empty) with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddHeader = "&Lodd", EvenHeader = "&Leven", DifferentOddEven = true },
            },
        };

        (LayoutResult _, CompatibilityReport report) = Layout(plain, variants);

        FeatureEntry hf = report.Feature(Features.F_LAY_Hf, FeatureStatus.Rendered).ShouldNotBeNull();
        hf.Count.ShouldBe(2);
        hf.Locations.ShouldBe([ReportLocation.ForSheet("Plain"), ReportLocation.ForSheet("Variants")]);

        FeatureEntry hfVariants = report.Feature(Features.F_LAY_HfVariants, FeatureStatus.Rendered).ShouldNotBeNull();
        hfVariants.Count.ShouldBe(1);
        hfVariants.Locations.ShouldBe([ReportLocation.ForSheet("Variants")]);
    }

    [Fact]
    public void The_logical_numbering_and_the_physical_total_reach_the_page_text()
    {
        // Three sheets: two pages, then two pages restarted at 10, then one page continuing — &N is
        // the physical six throughout (§11.3).
        Sheet first = TwoPages("First", 0, "&C&P of &N");
        Sheet restarted = TwoPages("Restarted", 1, "&C&P of &N") with
        {
            Print = Print("&C&P of &N", string.Empty) with
            {
                PageSetup = PageSetupRun.EmptyPageSetup with { FirstPageNumber = 10, UseFirstPageNumber = true },
            },
        };
        Sheet last = Sheet("&C&P of &N (&P+1, &P-1)", name: "Last", index: 2);

        (LayoutResult result, CompatibilityReport _) = Layout(first, restarted, last);

        result.Ir.Pages.Select(page => string.Concat(Text(page).Select(static op => op.Unicode)))
            .ShouldBe(["1 of 5", "2 of 5", "10 of 5", "11 of 5", "12 of 5 (13, 11)"]);
    }

    [Fact]
    public void Odd_and_even_go_by_the_papers_place_and_not_by_the_number_printed_on_it()
    {
        Sheet restarted = TwoPages("Restarted", 0, "&Codd &P") with
        {
            Print = Print("&Codd &P", string.Empty) with
            {
                PageSetup = PageSetupRun.EmptyPageSetup with { FirstPageNumber = 10, UseFirstPageNumber = true },
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddHeader = "&Codd &P", EvenHeader = "&Ceven &P", DifferentOddEven = true },
            },
        };

        (LayoutResult result, CompatibilityReport _) = Layout(restarted);

        result.Ir.Pages.Select(page => string.Concat(Text(page).Select(static op => op.Unicode)))
            .ShouldBe(["odd 10", "even 11"]);
    }

    [Fact]
    public void The_first_header_stands_on_the_first_paper_of_the_print_and_on_no_other()
    {
        // §11.3: the second sheet states a first header of its own and begins on the third paper, which
        // is an odd one; the third begins on the fourth, which is even.
        Sheet[] sheets =
        [
            Variants(TwoPages("A", 0, "&Codd &A")),
            Variants(Sheet("&Codd &A", name: "B", index: 1)),
            Variants(TwoPages("C", 2, "&Codd &A")),
        ];

        (LayoutResult result, CompatibilityReport _) = Layout(sheets);

        result.Ir.Pages.Select(page => string.Concat(Text(page).Select(static op => op.Unicode)))
            .ShouldBe(["first A", "even A", "odd B", "even C", "odd C"]);

        static Sheet Variants(Sheet sheet) => sheet with
        {
            Print = sheet.Print! with
            {
                HeaderFooter = sheet.Print!.HeaderFooter! with
                {
                    EvenHeader = "&Ceven &A",
                    FirstHeader = "&Cfirst &A",
                    DifferentFirst = true,
                    DifferentOddEven = true,
                },
            },
        };
    }

    [Fact]
    public void A_sheet_that_prints_nothing_takes_no_place()
    {
        // §11.3: a hidden sheet and an empty one in between, and the next begins on the second paper.
        Sheet odd = Sheet("&Codd", name: "A", index: 0);
        Sheet hidden = Sheet("&Codd", name: "Hidden", index: 1) with { Visibility = SheetVisibility.Hidden };
        Sheet empty = Of([PlainRow(3, Blank("C3", 0))], name: "Empty", index: 2) with { Print = Print("&Codd", string.Empty) };
        Sheet even = Sheet("&Codd", name: "B", index: 3) with
        {
            Print = Print("&Codd", string.Empty) with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddHeader = "&Codd", EvenHeader = "&Ceven", DifferentOddEven = true },
            },
        };

        (LayoutResult result, CompatibilityReport _) = Layout(odd, hidden, empty, even);

        result.Ir.Pages.Select(page => string.Concat(Text(page).Select(static op => op.Unicode))).ShouldBe(["odd", "even"]);
    }

    [Fact]
    public void The_counter_and_the_place_run_on_across_a_second_print_area()
    {
        // §6.4 concatenates a sheet's print areas into one page sequence, so §11.3's counter and its
        // first paper run on over the areas: two rectangles are three pages numbered 1, 2, 3 with one
        // first header, not two runs of 1.
        //
        // Every other §11 test lays out a sheet with a single area — the used range — where a
        // counter kept per area and one kept per sheet emit the identical text. This is the shape
        // that tells them apart, and it is the shape §12's page assembly walks: areas, then pages
        // within each.
        Sheet sheet = TwoPages("S", 0, "&C&P of &N") with
        {
            Print = Print("&C&P of &N", string.Empty) with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with
                {
                    OddHeader = "&C&P of &N",
                    FirstHeader = "&Cfirst &P of &N",
                    DifferentFirst = true,
                },
            },
        };

        // Rows 1 and 60 at 15 pt: A1:A60 is two pages, A1:A5 one more, in the name's order (§4.1).
        (LayoutResult result, CompatibilityReport report) =
            Layout([sheet], LayoutEngineRun.Options, names: [PrintAreas(("A1", "A60"), ("A1", "A5"))]);

        result.Ir.Pages.Select(page => string.Concat(Text(page).Select(static op => op.Unicode)))
            .ShouldBe(["first 1 of 3", "2 of 3", "3 of 3"]);

        // &N is the physical total of the whole job and the sheet is one sheet, however many
        // rectangles it printed — so the page map's count is that same 3 (§11.2, FS-09's sheets[]).
        result.PageMaps.ShouldHaveSingleItem().PageCount.ShouldBe(3);
        report.Feature(Features.F_LAY_HfVariants, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void The_fonts_table_carries_every_face_the_headers_used_in_first_use_order()
    {
        // The default face first (Carlito, FS-06 §3's Calibri substitute), then the bold Caladea a
        // &"Cambria,Bold" run asked for; each op's fontId resolves and the document validates.
        (LayoutResult result, CompatibilityReport _) = Layout(Sheet("&Lplain &\"Cambria,Bold\"serif"));

        result.Ir.Fonts.Select(static font => (font.Family, font.Weight, font.Italic))
            .ShouldBe([("Carlito", 400, false), ("Caladea", 700, false)]);
        Text(result.Ir.Pages[0]).Select(static op => op.FontId).ShouldBe([0, 1]);
        IrValidator.Validate(result.Ir).Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Toggles_flip_and_a_section_starts_from_the_default_state()
    {
        // §11.1 rule 5: "Toggles (flip state)". &B on, then off; and the center section is not bold
        // although the left section's toggle was never turned off (OPEN-37: state is per section).
        (LayoutResult result, CompatibilityReport _) = Layout(Sheet("&L&Bbold&Bregular&Cplain&L&Bagain"));

        IrTextOp[] ops = Text(result.Ir.Pages[0]);
        ops.Select(static op => op.Unicode).ShouldBe(["bold", "regular", "again", "plain"]);
        // "&L&Bagain" is the left section's third piece (§11.1 rule 1: repeats append), so its stream
        // is &B bold &B regular &B again and the third toggle turns bold back on for "again".
        ops.Select(op => result.Ir.Fonts[op.FontId].Weight).ShouldBe([700, 400, 700, 400]);
        result.Ir.Fonts.Count.ShouldBe(2);
    }

    [Fact]
    public void Superscript_and_subscript_exclude_each_other_and_go_through_FS06_section_7()
    {
        // §11.1 rule 5: "X and Y are mutually exclusive: enabling one disables the other". &X then &Y
        // is a subscript; one more &Y is back on the baseline. FS-06 §7: 2/3 size, +0.2 × size down.
        IrTextOp[] ops = Text(Layout(Sheet("&L&X&Ysub&Ybase")));

        ops.Select(static op => op.Unicode).ShouldBe(["sub", "base"]);
        ops[0].SizePt.ShouldBe(NormalSize * 2.0 / 3.0, tolerance: 1e-9);
        ops[0].YBaselinePt.ShouldBe(ops[1].YBaselinePt + (0.2 * NormalSize), tolerance: 1e-9);
        ops[1].SizePt.ShouldBe(NormalSize);
    }

    [Fact]
    public void Underline_and_strikethrough_toggles_draw_FS06_section_8s_rules_after_the_run()
    {
        // The decoration is FS-06 §8's fillRect, in the run's colour, after the run's text op; the
        // §8 entry it earns is FS-06's, recorded into the same report.
        (LayoutResult result, CompatibilityReport report) = Layout(Sheet("&L&U&KFF0000under&U&S plain"));

        List<IrOp> ops = [.. result.Ir.Pages[0].OutsideTheBodyClip()];
        ops[0].ShouldBeOfType<IrTextOp>().Unicode.ShouldBe("under");
        ops[0].ShouldBeOfType<IrTextOp>().Rgba.ShouldBe(Rgba.FromRgb(0xFF, 0x00, 0x00).Value);
        IrFillRectOp underline = ops[1].ShouldBeOfType<IrFillRectOp>();
        underline.Rgba.ShouldBe(Rgba.FromRgb(0xFF, 0x00, 0x00).Value);
        underline.Rect.X.ShouldBe(Left);
        underline.Rect.Y.ShouldBeGreaterThan(((IrTextOp)ops[0]).YBaselinePt);

        // " plain" is struck through, so its text op is followed by a strike rect above the baseline.
        ops[2].ShouldBeOfType<IrTextOp>().Unicode.ShouldBe(" plain");
        ops[3].ShouldBeOfType<IrFillRectOp>().Rect.Y.ShouldBeLessThan(((IrTextOp)ops[2]).YBaselinePt);

        report.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldNotBeNull();
        report.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldNotBeNull();
    }

    [Fact]
    public void The_double_underline_toggle_draws_FS06_section_8s_second_rule()
    {
        // §11.1's third decoration toggle. &E is a kind and not a second flag: FS-06 §8's `double`
        // row is "y₁ = yB + pos; y₂ = y₁ + 2t; each height t", so the run is followed by TWO rects a
        // fixed distance apart — where a state that had folded &E into &U would draw one, and one
        // that had treated the two as independent flags would draw three.
        (LayoutResult result, CompatibilityReport report) = Layout(Sheet("&L&Etwice"));

        List<IrOp> ops = [.. result.Ir.Pages[0].OutsideTheBodyClip()];
        ops.Count.ShouldBe(3);

        IrTextOp text = ops[0].ShouldBeOfType<IrTextOp>();
        text.Unicode.ShouldBe("twice");

        IrFillRectOp first = ops[1].ShouldBeOfType<IrFillRectOp>();
        IrFillRectOp second = ops[2].ShouldBeOfType<IrFillRectOp>();

        // Both under the baseline, both spanning the run, the second exactly two thicknesses below
        // the first — the table's own arithmetic, read off the two rects rather than restated.
        first.Rect.Y.ShouldBeGreaterThan(text.YBaselinePt);
        second.Rect.H.ShouldBe(first.Rect.H, tolerance: 1e-9);
        second.Rect.W.ShouldBe(first.Rect.W, tolerance: 1e-9);
        second.Rect.X.ShouldBe(first.Rect.X, tolerance: 1e-9);
        (second.Rect.Y - first.Rect.Y).ShouldBe(2.0 * first.Rect.H, tolerance: 1e-9);

        // One cell, one entry: FS-09 §6 counts the cell that drew a rule of the kind, not the rules.
        report.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void The_default_font_is_the_Normal_face_at_its_size_in_black()
    {
        // §11.4: a text without a code before it is in the workbook's first font, which here states no colour.
        (LayoutResult result, CompatibilityReport _) = Layout(Sheet("&Lx"));

        IrTextOp op = Text(result.Ir.Pages[0])[0];
        op.SizePt.ShouldBe(LayoutEngineRun.NormalSizePt);
        op.Rgba.ShouldBe(Rgba.Black.Value);
        result.Ir.Fonts[op.FontId].Family.ShouldBe("Carlito");
        result.Ir.Fonts[op.FontId].Weight.ShouldBe(400);
    }

    [Fact]
    public void A_header_starts_from_the_marks_and_the_colour_of_the_first_font()
    {
        // §11.4, measured: the first font's bold, italic, line through, line under and colour are the header's
        // until a code flips them. `&U` takes a double line away, `&"Arial,Regular"` the bold and the italic
        // alone, and an `&K` too near the end of the string goes back to black and not to the font's colour.
        var red = Rgba.FromRgb(0xC0_0000u);
        var styles = StyleTable.WithoutStyles(FontRecord.Default with
        {
            Bold = true,
            Italic = true,
            Strike = true,
            Underline = UnderlineKind.Double,
            Color = red,
        });
        (LayoutResult result, CompatibilityReport _) = Layout(
            [Sheet("&Lplain&C&B&S&Uflipped&R&\"Arial,Regular\"named&K12")],
            LayoutEngineRun.Options,
            styles);

        List<IrOp> ops = [.. result.Ir.Pages[0].OutsideTheBodyClip()];
        IrTextOp[] texts = [.. ops.OfType<IrTextOp>()];
        texts.Select(op => (op.Unicode, result.Ir.Fonts[op.FontId].Weight, result.Ir.Fonts[op.FontId].Italic, op.Rgba)).ShouldBe(
        [
            ("plain", 700, true, red.Value),
            ("flipped", 400, true, red.Value),
            ("named", 400, false, red.Value),
            ("12", 400, false, Rgba.Black.Value),
        ]);

        // Two lines under a text and one through it, but for the one whose codes took them away.
        texts.Select(text => ops.Skip(ops.IndexOf(text) + 1).TakeWhile(static op => op is IrFillRectOp).Count()).ShouldBe([3, 0, 3, 3]);
    }

    [Fact]
    public void A_header_under_a_raised_first_font_is_raised_until_X_flips_it()
    {
        // §11.4, measured.
        IrTextOp[] ops = Text(Layout(
            [Sheet("&Lraised&X normal")],
            LayoutEngineRun.Options,
            StyleTable.WithoutStyles(FontRecord.Default with { VertAlign = VertAlignKind.Superscript })));

        ops.Select(static op => op.SizePt).ShouldBe([NormalSize * 2.0 / 3.0, NormalSize], tolerance: 1e-9);
    }

    [Theory]
    [InlineData(UnderlineKind.None, new[] { 0, 1, 2, 0, 0, 2, 0 })]
    [InlineData(UnderlineKind.Single, new[] { 1, 0, 2, 1, 0, 2, 0 })]
    [InlineData(UnderlineKind.Double, new[] { 2, 0, 0, 1, 2, 2, 1 })]
    [InlineData(UnderlineKind.SingleAccounting, new[] { 0, 0, 2, 1, 0, 2, 0 })]
    [InlineData(UnderlineKind.DoubleAccounting, new[] { 0, 0, 2, 1, 0, 2, 0 })]
    public void The_lines_under_a_text_begin_with_that_of_the_first_font(UnderlineKind first, int[] lines)
    {
        // §11.4: how many lines Excel 16.0.20625 draws, 2027-01-01. An accounting one is none, and the codes flip it all the same.
        string[] codes = ["", "&U", "&E", "&U&U", "&E&E", "&U&E", "&E&U"];

        codes.Select(code => Layout(
                [Sheet($"&L{code}text")],
                LayoutEngineRun.Options,
                StyleTable.WithoutStyles(FontRecord.Default with { Underline = first })).Result.Ir.Pages[0].OutsideTheBodyClip().OfType<IrFillRectOp>().Count())
            .ShouldBe(lines);
    }

    [Theory]
    [InlineData(new[] { 1, 1, 1, 1, 0 }, true, false, "five: the last one the file lists is painted last")]
    [InlineData(new[] { 0, 0, 0, 0, 1 }, false, false, "five, the other way round")]
    [InlineData(new[] { 0, 0, 0, 0, 0, 0 }, true, false, "six in the footer's font: whichever is the last")]
    [InlineData(new[] { 1, 1, 1, 1, 1, 1 }, false, false, "six in another font")]
    [InlineData(new[] { 1, 0, 0, 0, 0, 0 }, false, true, "six in two fonts: the order is one of Excel's own")]
    public void The_merged_range_that_Excel_paints_last_says_whether_a_footer_is_black(int[] merged, bool black, bool open, string why)
    {
        // §11.4, measured: merged ranges are painted after every other cell, so neither the one below them nor
        // their place on the page counts. The file lists them here from the bottom of the page upward.
        var red = Rgba.FromRgb(0xC0_0000u);
        Cell[] anchors = [.. merged.Select((style, listed) => TestSheets.Text($"A{2 * (merged.Length - listed)}", "merged", style))];
        Sheet sheet = Of(
            [
                .. anchors.OrderBy(static cell => cell.Ref.Row1).Select(static cell => PlainRow(cell.Ref.Row1, cell)),
                PlainRow(30, TestSheets.Text("A30", "below", black ? 1 : 0)),
            ],
            merges: [.. anchors.Select(static cell => new CellRange(cell.Ref, cell.Ref with { Col1 = 2 }))],
            name: "S") with
        {
            Print = Print("&Lhead", "&Lfirst&Csecond"),
        };

        (LayoutResult Result, CompatibilityReport Report) run = Layout(
            [sheet],
            LayoutEngineRun.Options,
            Styles([Xf(), Xf(fontId: 1)], fonts: [FontRecord.Default with { Color = red }, FontRecord.Default with { Bold = true }]));

        Text(run).Select(static op => (op.Unicode, op.Rgba)).ShouldBe(
            [("head", red.Value), ("first", black ? Rgba.Black.Value : red.Value), ("second", red.Value)], why);
        FeatureEntry? told = run.Report.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated);
        (told is not null).ShouldBe(open, why);
        if (told is not null)
        {
            told.Detail.ShouldBe(HeaderFooterComposer.FooterColorOpenDetail);
            told.Locations.ShouldBe([ReportLocation.ForSheet("S")]);
        }
    }

    [Fact]
    public void A_footer_in_black_and_white_is_black_whatever_the_last_cell_is()
    {
        // §5.5 and §11.4: six merged ranges in two fonts, of which it is not known which one Excel paints last. The text is
        // black all the same, so nothing is open.
        Cell[] anchors = [.. Enumerable.Range(1, 6).Select(static at => TestSheets.Text($"A{2 * at}", "merged", at == 6 ? 1 : 0))];
        Sheet sheet = Of(
            [.. anchors.Select(static cell => PlainRow(cell.Ref.Row1, cell))],
            merges: [.. anchors.Select(static cell => new CellRange(cell.Ref, cell.Ref with { Col1 = 2 }))],
            name: "S");
        StyleTable styles = Styles(
            [Xf(), Xf(fontId: 1)],
            fonts: [FontRecord.Default with { Color = Rgba.FromRgb(0xC0_0000u) }, FontRecord.Default with { Bold = true }]);
        PrintSettings print = Print(string.Empty, "&Lfirst");

        (LayoutResult Result, CompatibilityReport Report) coloured = Layout([sheet with { Print = print }], LayoutEngineRun.Options, styles);
        (LayoutResult Result, CompatibilityReport Report) black = Layout(
            [sheet with { Print = print with { PageSetup = (print.PageSetup ?? PageSetupRun.EmptyPageSetup) with { BlackAndWhite = true } } }],
            LayoutEngineRun.Options,
            styles);

        coloured.Report.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated).ShouldNotBeNull();
        Text(black).ShouldHaveSingleItem().Rgba.ShouldBe(Rgba.Black.Value);
        black.Report.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Theory]
    [InlineData(2, "C1 dark|A2 own", "", "black", "the nearest text to the left, near or far")]
    [InlineData(2, "C1 dark|A2 own 12", "", "red", "but no number")]
    [InlineData(2, "C1 dark|A2 own 12 right", "", "red", "no matter how it is aligned")]
    [InlineData(2, "C1 dark|A2 own 12 right indent", "", "black", "unless it has an indent")]
    [InlineData(2, "C1 dark|A2 own 12 left indent", "", "black", "on either side")]
    [InlineData(2, "C1 dark|A2 own 12 slanted", "", "black", "or is slanted")]
    [InlineData(2, "C1 dark|A2 own|C2 dark empty across", "", "red", "the first column of the page has an empty cell that is centered across columns")]
    [InlineData(2, "C1 dark|A2 own|C2 dark empty fill", "", "red", "or filled")]
    [InlineData(2, "C1 dark|A2 own|C2 dark empty right", "", "black", "an empty cell of another alignment")]
    [InlineData(2, "C1 dark|A2 own|B2 dark empty across", "", "black", "or one before the page")]
    [InlineData(2, "C1 dark|A2 own|B2 dark 12", "", "red", "a value between the text and the page")]
    [InlineData(2, "C1 dark|A2 own", "B2:B3", "red", "an empty merged range between them")]
    [InlineData(2, "C1 dark|A2 own", "C2:C3", "red", "an empty merged range at the edge of the page")]
    [InlineData(2, "C1 dark|A2 own|C2 dark", "", "red", "the page's own cells of a row are after it")]
    [InlineData(2, "C1 dark|A2 own|C3 dark", "", "red", "and so is the next row")]
    [InlineData(1, "A1 dark|D2 own right", "", "black", "the nearest value to the right, a text aligned to the right")]
    [InlineData(1, "A1 dark|C2 own center", "", "black", "or centered")]
    [InlineData(1, "A1 dark|C2 own across", "", "black", "or centered across columns")]
    [InlineData(1, "A1 dark|C2 own", "", "red", "no other text")]
    [InlineData(1, "A1 dark|C2 own 12 right indent", "", "red", "and no number")]
    [InlineData(1, "A1 dark|C2 own 12 slanted", "", "black", "unless it is slanted")]
    [InlineData(1, "A1 dark|A2 dark|C2 own right", "", "black", "it is after the page's own cells of its row")]
    [InlineData(1, "A1 dark|B2 dark|C2 own right", "", "red", "the last column of the page is not empty")]
    [InlineData(1, "A1 dark|C1 own", "C1:D1", "black", "a merged range in the next column")]
    [InlineData(1, "A1 dark|D1 own", "D1:D2", "red", "one farther to the right")]
    [InlineData(2, "C1 dark|A1 own", "A1:B1", "red", "one to the left")]
    [InlineData(2, "C1 own|A2 own shrunk", "", "red", "a text to the left that is made smaller to fit its cell is in another font")]
    [InlineData(1, "A1 dark|C2 own right shrunk", "", "black", "one to the right is not")]
    [InlineData(1, "A1 own|C1 own shrunk", "C1:D1", "red", "and a merged range is")]
    [InlineData(1, "A1 dark|A2 own empty|C1 dark", "A2:B2", "red", "an empty merged range on the page")]
    [InlineData(1, "C1 dark|D2 own", "", "open", "a page without a value of its own, and the font beside it")]
    [InlineData(1, "C1 dark|C2 dark", "", "red", "such a page, and another font beside it")]
    public void A_cell_beside_the_page_can_be_the_last_one(int page, string cells, string merged, string footer, string why)
    {
        // §11.4, measured: Excel goes through the cells beside a page as well, printed there or not. Columns A and B
        // are the first page here and C and D the second.
        var red = Rgba.FromRgb(0xC0_0000u);
        string[] fonts = ["own", "dark"];
        CellAlignment[] alignments =
        [
            CellAlignment.Default,
            CellAlignment.Default with { Horizontal = HorizontalAlignment.Right },
            CellAlignment.Default with { Horizontal = HorizontalAlignment.Center },
            CellAlignment.Default with { Horizontal = HorizontalAlignment.CenterContinuous },
            CellAlignment.Default with { Horizontal = HorizontalAlignment.Right, Indent = 1 },
            CellAlignment.Default with { Horizontal = HorizontalAlignment.Left, Indent = 1 },
            CellAlignment.Default with { Horizontal = HorizontalAlignment.Fill },
            CellAlignment.Default with { TextRotation = 45 },
            CellAlignment.Default with { ShrinkToFit = true },
            CellAlignment.Default with { Horizontal = HorizontalAlignment.Right, ShrinkToFit = true },
        ];
        string[] aligned = ["", "right", "center", "across", "right indent", "left indent", "fill", "slanted", "shrunk", "right shrunk"];
        IEnumerable<Cell> stated = cells.Split('|').Select(cell =>
        {
            string[] said = cell.Split(' ', 3);
            string rest = said.Length > 2 ? said[2] : string.Empty;
            bool number = rest.StartsWith("12", StringComparison.Ordinal);
            bool empty = rest.StartsWith("empty", StringComparison.Ordinal);
            string alignment = number ? rest[2..].Trim() : empty ? rest[5..].Trim() : rest;
            int style = (Array.IndexOf(fonts, said[1]) * aligned.Length) + Array.IndexOf(aligned, alignment);
            string text = alignment.EndsWith("shrunk", StringComparison.Ordinal) ? "a text longer than its column and the next" : "x";
            return number ? Number(said[0], 12, style) : empty ? Blank(said[0], style) : TestSheets.Text(said[0], text, style);
        });
        Sheet sheet = Of(
            [.. stated.GroupBy(static cell => cell.Ref.Row1).OrderBy(static row => row.Key).Select(static row => PlainRow(row.Key, [.. row.OrderBy(static cell => cell.Ref.Col1)]))],
            merges: merged.Length == 0 ? [] : [Range(merged.Split(':')[0], merged.Split(':')[1])],
            name: "S") with
        {
            Print = Print(string.Empty, "&Lfoot") with { ColumnBreaks = [new PageBreak(Id: 2, Min: 0, Max: CellRef.MaxRow - 1, Manual: true)] },
        };

        (LayoutResult Result, CompatibilityReport Report) run = Layout(
            [sheet],
            LayoutEngineRun.Options,
            Styles(
                [.. fonts.SelectMany((_, font) => alignments.Select(alignment => Xf(fontId: font) with { Alignment = alignment }))],
                fonts: [FontRecord.Default with { Color = red }, FontRecord.Default with { Bold = true }]));

        run.Result.Ir.Pages.Count.ShouldBe(2);
        Text(run.Result.Ir.Pages[page - 1]).ShouldHaveSingleItem().Rgba.ShouldBe(footer == "black" ? Rgba.Black.Value : red.Value, why);
        (run.Report.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated) is not null).ShouldBe(footer == "open", why);
    }

    [Theory]
    [InlineData("B1:C1", "", true, "it begins in the column beside the page")]
    [InlineData("B1:C1", "B", true, "that column is hidden, and the range reaches the next one")]
    [InlineData("C1:D1", "", false, "one column farther")]
    [InlineData("C1:D1", "B", true, "the next shown column")]
    [InlineData("B1:B2", "B", false, "nothing of it is shown")]
    [InlineData("A3:B3", "", true, "the row below the page")]
    [InlineData("A3:B3", "2", false, "the page ends in a hidden row, and that is the one behind its last shown row")]
    [InlineData("A3:B3", "3", false, "that row is hidden")]
    [InlineData("A4:B4", "", false, "one row farther")]
    public void A_merged_range_right_behind_a_page_is_its_last_cell(string merged, string hidden, bool black, string why)
    {
        // §11.4, measured. The first page is column A with rows 1 and 2.
        var red = Rgba.FromRgb(0xC0_0000u);
        string[] corners = merged.Split(':');
        Cell[] cells = [TestSheets.Text("A1", "dark", style: 1), TestSheets.Text("A2", "dark", style: 1), TestSheets.Text(corners[0], "merged")];
        Sheet sheet = Of(
            [
                .. Enumerable.Range(1, 4).Select(row =>
                    PlainRow(row, [.. cells.Where(cell => cell.Ref.Row1 == row)]) with { Hidden = hidden == row.ToString(CultureInfo.InvariantCulture) }),
            ],
            merges: [Range(corners[0], corners[1])],
            columns: hidden == "B" ? [new ColumnSpan(2, 2, 9.0, Hidden: true, CustomWidth: true, StyleXf: null, OutlineLevel: 0)] : [],
            name: "S") with
        {
            Print = Print(string.Empty, "&Lfoot") with
            {
                RowBreaks = [new PageBreak(Id: 2, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true)],
                ColumnBreaks = [new PageBreak(Id: 1, Min: 0, Max: CellRef.MaxRow - 1, Manual: true)],
            },
        };

        LayoutResult result = Layout(
            [sheet],
            LayoutEngineRun.Options,
            Styles([Xf(), Xf(fontId: 1)], fonts: [FontRecord.Default with { Color = red }, FontRecord.Default with { Bold = true }])).Result;

        Text(result.Ir.Pages[0]).ShouldHaveSingleItem().Rgba.ShouldBe(black ? Rgba.Black.Value : red.Value, why);
    }

    [Theory]
    [InlineData(1, true, "the page begins right behind them, and they are part of it")]
    [InlineData(2, false, "a row between them and the page")]
    public void Repeated_rows_count_for_the_color_of_the_footer_of_the_page_right_behind_them(int breakAfter, bool black, string why)
    {
        // §11.4, measured, with a merged range in the repeated row: the last of its own page in any case.
        var red = Rgba.FromRgb(0xC0_0000u);
        Sheet sheet = Of(
            [PlainRow(1, TestSheets.Text("A1", "title")), PlainRow(3, TestSheets.Text("A3", "dark", style: 1))],
            merges: [Range("A1", "B1")],
            name: "S") with
        {
            Print = Print(string.Empty, "&Lfoot") with { RowBreaks = [new PageBreak(Id: breakAfter, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true)] },
        };

        LayoutResult result = Layout(
            [sheet],
            LayoutEngineRun.Options,
            Styles([Xf(), Xf(fontId: 1)], fonts: [FontRecord.Default with { Color = red }, FontRecord.Default with { Bold = true }]),
            [new DefinedName(DefinedName.PrintTitles, 0, "S!$1:$1", [new NameArea("S", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)))])]).Result;

        result.Ir.Pages.Select(static page => page.InsideTheBodyClip().OfType<IrTextOp>().Select(static op => op.Unicode)).ShouldBe([["title"], ["title", "dark"]]);
        result.Ir.Pages.SelectMany(Text).Select(static op => op.Rgba).ShouldBe([Rgba.Black.Value, black ? Rgba.Black.Value : red.Value], why);
    }

    [Theory]
    [InlineData(3, 2, 3, "note", "red black", "on the first page")]
    [InlineData(3, 5, 6, "note", "black red", "on the second one")]
    [InlineData(3, 3, 4, "note", "red red", "on both")]
    [InlineData(3, 1, 1, "note", "red black", "on what the second page repeats, which is no part of it")]
    [InlineData(1, 1, 1, "note", "red red", "but it is of a page that begins right behind it")]
    [InlineData(3, 2, 3, " ", "red black", "a blank is a text")]
    [InlineData(3, 2, 3, "", "black black", "a note without a text")]
    [InlineData(3, 2, 3, "no room", "black black", "a box without room for its text")]
    [InlineData(3, 2, 3, "not printed", "black black", "a note that is not printed")]
    [InlineData(3, 2, 3, "no notes", "black black", "a sheet that prints none")]
    public void A_page_that_writes_a_note_keeps_the_color_of_its_footer(int breakAfter, int first, int last, string note, string expected, string why)
    {
        // §11.4, measured: all cells are in the footer's font, and the first row or column is repeated on the second page.
        var red = Rgba.FromRgb(0xC0_0000u);
        foreach (bool across in new[] { false, true })
        {
            DrawingAnchorCell from = across ? new(first, 0, 3, 0) : new(3, 0, first, 0);
            DrawingAnchorCell to = across ? new(last + 1, 0, 5, 0) : new(5, 0, last + 1, 0);
            if (note == "no room")
            {
                to = across ? new(first, 20_000, 5, 0) : new(3, 20_000, last + 1, 0);
            }

            var box = new NoteBox(
                new DrawingAnchor(DrawingAnchorKind.TwoCell, from, to, Position: null, Extent: null),
                Printed: note != "not printed",
                Order: 1,
                Rgba.White,
                new NoteBoxLine(Rgba.Black, 0.75, null),
                Rgba.Black,
                Shadow: null,
                HorizontalAlignment.Left,
                VerticalAlignment.Top,
                Margins: null,
                Constructs: []);
            Row[] rows = across
                ? [PlainRow(1, [.. "ABCDEF".Select(static column => TestSheets.Text($"{column}1", "x"))])]
                : [.. Enumerable.Range(1, 6).Select(static row => PlainRow(row, TestSheets.Text($"A{row}", "x")))];
            PageBreak[] breaks = [new PageBreak(Id: breakAfter, Min: 0, Max: (across ? CellRef.MaxRow : CellRef.MaxColumn) - 1, Manual: true)];
            Sheet sheet = Of(rows, name: "S") with
            {
                Notes = [new SheetNote(new CellRef(1, 1), RichText.Plain(note), IsThreaded: false, box)],
                Print = Print(string.Empty, "&Lfoot") with
                {
                    PageSetup = PageSetupRun.EmptyPageSetup with { CellComments = note == "no notes" ? null : "asDisplayed" },
                    RowBreaks = across ? [] : breaks,
                    ColumnBreaks = across ? breaks : [],
                },
            };
            NameArea repeated = across
                ? new NameArea("S", NameAreaKind.ColumnRange, new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 1)))
                : new NameArea("S", NameAreaKind.RowRange, new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn)));

            LayoutResult result = Layout(
                [sheet],
                LayoutEngineRun.Options,
                Styles([Xf()], fonts: [FontRecord.Default with { Color = red }]),
                [new DefinedName(DefinedName.PrintTitles, 0, across ? "S!$A:$A" : "S!$1:$1", [repeated])]).Result;

            uint[] feet = [.. result.Ir.Pages.Select(static page => page.Ops.OfType<IrTextOp>().Single(static op => op.Unicode == "foot").Rgba)];
            string.Join(' ', feet.Select(color => color == Rgba.Black.Value ? "black" : color == red.Value ? "red" : "another")).ShouldBe(expected, why);
        }
    }

    [Theory]
    [InlineData("&14", 14.0, "same", true, "the first font in another size")]
    [InlineData("&14", 14.0, "other slot", true, "a record of the other typeface of the theme")]
    [InlineData("&14", 14.0, "charset 0", true, "no charset is the same as 0")]
    [InlineData("&14", 14.0, "charset 1", false, "and not the same as 1")]
    [InlineData("&14", 14.0, "no family", false, "a record that states no family")]
    [InlineData("&14", 14.0, "blue", false, "another color")]
    [InlineData("&14", 14.0, "italic", false, "another mark")]
    [InlineData("&\"CALIBRI,Regular\"&14", 14.0, "same", true, "the typeface of the first font by its name")]
    [InlineData("&\"Arial,Regular\"&14", 14.0, "same", false, "another typeface")]
    [InlineData("&\"-,Regular\"&14", 14.0, "same", false, "the typeface of the theme, though it is the same")]
    [InlineData("&\"Calibri,Bold\"&14", 14.0, "same", false, "bold by its name")]
    [InlineData("&KC00000&14", 14.0, "same", false, "a color of its own, though it is that of the first font")]
    public void A_footer_is_black_where_the_last_cell_is_in_the_font_record_its_codes_find(string codes, double size, string cell, bool black, string why)
    {
        // §11.4, measured: a record is found by its typeface, size, color and marks, by its charset, and by whether it
        // states a family; the slot of the theme it names does not count.
        var red = Rgba.FromRgb(0xC0_0000u);
        FontRecord first = FontRecord.Default with { Name = "Calibri", SizePt = NormalSize, Color = red, Family = 2, Scheme = FontScheme.Minor };
        FontRecord last = first with { SizePt = size };
        last = cell switch
        {
            "same" => last,
            "other slot" => last with { Scheme = FontScheme.Major },
            "charset 0" => last with { Charset = 0 },
            "charset 1" => last with { Charset = 1 },
            "no family" => last with { Family = null },
            "blue" => last with { Color = Rgba.FromRgb(0x0000C0u) },
            "italic" => last with { Italic = true },
            _ => throw new ArgumentOutOfRangeException(nameof(cell), cell, "Unknown font."),
        };

        IrTextOp op = Text(Layout(
            [
                Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(2, TestSheets.Text("A2", "x", style: 1))], name: "S") with { Print = Print(string.Empty, $"&L{codes} text") },
            ],
            LayoutEngineRun.Options,
            Styles([Xf(), Xf(fontId: 1)], fonts: [first, last]))).ShouldHaveSingleItem();

        op.Unicode.Trim().ShouldBe("text");
        op.Rgba.ShouldBe(black ? Rgba.Black.Value : red.Value, why);
    }

    [Theory]
    [InlineData("&14", "Calibri", null, 1, true, "a record without one")]
    [InlineData("&14", "Calibri", 2, 1, true, "and with one")]
    [InlineData("&\"Arial,Regular\"", "Arial", null, 1, true, "the same for a typeface by its name")]
    [InlineData("&\"Arial,Regular\"", "Arial", 2, 1, true, "and with one")]
    [InlineData("&\"Arial,Regular\"", "Arial", 2, 2, false, "the first of the two is the one")]
    [InlineData("&\"Arial,Regular\"", "Arial", null, 2, false, "whichever that is")]
    public void Under_a_first_font_without_a_family_it_does_not_count(string codes, string typeface, int? family, int cell, bool black, string why)
    {
        // §11.4, measured.
        var red = Rgba.FromRgb(0xC0_0000u);
        FontRecord first = FontRecord.Default with { Name = "Calibri", SizePt = NormalSize, Color = red };
        FontRecord second = first with { Name = typeface, SizePt = codes == "&14" ? 14.0 : NormalSize, Family = family };

        Text(Layout(
            [Of([PlainRow(1, TestSheets.Text("A1", "x", style: cell))], name: "S") with { Print = Print(string.Empty, $"&L{codes} text") }],
            LayoutEngineRun.Options,
            Styles([Xf(), Xf(fontId: 1), Xf(fontId: 2)], fonts: [first, second, second with { Family = family is null ? 2 : null }])))
            .ShouldHaveSingleItem().Rgba.ShouldBe(black ? Rgba.Black.Value : red.Value, why);
    }

    [Theory]
    [InlineData("&LLeft&CMiddle&RRight", "Left")]
    [InlineData("&CMiddle&LLeft&RRight", "Middle")]
    [InlineData("&RRight&CMiddle&LLeft", "Right")]
    [InlineData("Middle&LLeft", "Middle")]
    [InlineData("&CPage &P of &N&LCompany", "Page 1 of 1")]
    [InlineData("&C&LLeft&RRight", "Left")]
    [InlineData("&C&B&LLeft", "Left")]
    [InlineData("&C &LLeft", " ")]
    [InlineData("&C&K00B050Middle&LLeft", "")]
    [InlineData("&C&BMiddle&LLeft", "")]
    [InlineData("&COne\nTwo&LLeft", "")]
    [InlineData("&C\n&LLeft", "")]
    [InlineData("&C&G&LLeft", "Left")]
    [InlineData("&C&LLeft&CMiddle", "Left")]
    public void The_first_text_of_a_footer_is_the_first_of_its_string(string footer, string black)
    {
        // §11.4, measured: which section comes first is the string's to say, and the first with something in it
        // decides. Is that one a blank, in a color of its own, in another font or of two lines, then no other text is black.
        IrTextOp[] texts = Text(Layout(
            [Sheet(string.Empty, footer)],
            LayoutEngineRun.Options,
            Styles([Xf()], fonts: [FontRecord.Default with { Color = Rgba.FromRgb(0xC0_0000u) }])));

        string.Join('|', texts.Where(static op => op.Rgba == Rgba.Black.Value).Select(static op => op.Unicode)).ShouldBe(black);
    }

    [Fact]
    public void A_picture_can_be_what_a_footer_begins_with()
    {
        // §11.4, measured: then no text is black; a &G without a picture (above) is nothing.
        var red = Rgba.FromRgb(0xC0_0000u);
        Text(Layout(
            [Sheet(string.Empty, "&C&G&LLeft") with { HeaderPictures = [new HeaderFooterPicture("CF", 60.0, 30.0, PictureSource.Embedded, Logo)] }],
            LayoutEngineRun.Options,
            Styles([Xf()], fonts: [FontRecord.Default with { Color = red }]),
            media: PictureFramePainterTests.Media(Logo)))
            .ShouldHaveSingleItem().Rgba.ShouldBe(red.Value);
    }

    [Fact]
    public void The_first_the_even_and_the_odd_footer_each_have_a_first_text_of_their_own()
    {
        // §11.4 with §11.3, measured 2027-01-01, Excel 16.0.20625: each of the three strings has an order of its own, and each page a last cell.
        Row[] rows = [.. Enumerable.Range(1, 5).Select(static row => PlainRow(row, TestSheets.Text($"A{row}", "x", style: row == 4 ? 1 : 0)))];
        Sheet sheet = Of(rows, name: "S") with
        {
            Print = Print(string.Empty, string.Empty) with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with
                {
                    FirstFooter = "&Cfirst middle&Lfirst left",
                    EvenFooter = "&Reven right&Leven left",
                    OddFooter = "&Lodd left&Codd middle",
                    DifferentFirst = true,
                    DifferentOddEven = true,
                },
                RowBreaks = [.. Enumerable.Range(1, 4).Select(static row => new PageBreak(Id: row, Min: 0, Max: CellRef.MaxColumn - 1, Manual: true))],
            },
        };

        LayoutResult result = Layout(
            [sheet],
            LayoutEngineRun.Options,
            Styles([Xf(), Xf(fontId: 1)], fonts: [FontRecord.Default with { Color = Rgba.FromRgb(0xC0_0000u) }, FontRecord.Default with { Bold = true }])).Result;

        result.Ir.Pages.Select(Text).ShouldAllBe(static texts => texts.Length == 2);
        result.Ir.Pages.Select(static page => Text(page).SingleOrDefault(static op => op.Rgba == Rgba.Black.Value)?.Unicode)
            .ShouldBe(["first middle", "even right", "odd left", null, "odd left"]);
    }

    [Theory]
    [InlineData("A1 B2, D5 E6", "red black", "the last cell of each area is its own")]
    [InlineData("D5 E6, A1 B2", "black red", "in whichever order they are printed")]
    [InlineData("A1 A2, B1 B2", "black black", "a text beside an area counts though another area holds it")]
    public void Each_print_area_has_a_last_cell_of_its_own(string areas, string expected, string why)
    {
        // §11.4, measured 2027-01-01, Excel 16.0.20625: these very cells, printed in these very areas.
        var red = Rgba.FromRgb(0xC0_0000u);
        string[] own = areas.StartsWith("A1 A2", StringComparison.Ordinal) ? ["A2"] : ["B1", "A2", "E6"];
        string[] dark = areas.StartsWith("A1 A2", StringComparison.Ordinal) ? ["A1", "B1"] : ["A1", "B2", "D5", "E5", "D6"];
        IEnumerable<Cell> cells = [.. own.Select(static at => TestSheets.Text(at, "own")), .. dark.Select(static at => TestSheets.Text(at, "dark", style: 1))];
        Sheet sheet = Of(
            [.. cells.GroupBy(static cell => cell.Ref.Row1).OrderBy(static row => row.Key).Select(static row => PlainRow(row.Key, [.. row.OrderBy(static cell => cell.Ref.Col1)]))],
            name: "S") with
        {
            Print = Print(string.Empty, "&Lfoot"),
        };

        LayoutResult result = Layout(
            [sheet],
            LayoutEngineRun.Options,
            Styles([Xf(), Xf(fontId: 1)], fonts: [FontRecord.Default with { Color = red }, FontRecord.Default with { Bold = true }]),
            [PrintAreas([.. areas.Split(", ").Select(static area => (area.Split(' ')[0], area.Split(' ')[1]))])]).Result;

        string.Join(' ', result.Ir.Pages.Select(static page => Text(page).ShouldHaveSingleItem().Rgba == Rgba.Black.Value ? "black" : "red")).ShouldBe(expected, why);
    }

    [Theory]
    [InlineData(true, true, true, "it is made smaller with the sheet")]
    [InlineData(true, false, false, "it stays as large as it is, and the cells do not")]
    [InlineData(false, false, true, "the sheet stays as large as it is, too")]
    public void A_footer_on_a_sheet_that_is_made_to_fit_is_black_at_the_scale_of_its_cells(bool fitMode, bool scaleWithDoc, bool black, string why)
    {
        // §11.4, measured 2027-01-01, Excel 16.0.20625: what counts is the scale that comes out, not one the file states.
        Sheet columns = FiveColumns(string.Empty, fitMode);
        Sheet sheet = columns with
        {
            Print = columns.Print! with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddFooter = "&Lfoot", ScaleWithDoc = scaleWithDoc },
            },
        };

        LayoutResult result = Layout(
            [sheet],
            LayoutEngineRun.Options,
            Styles([Xf()], fonts: [FontRecord.Default with { Color = Rgba.FromRgb(0xC0_0000u) }])).Result;

        result.Ir.Pages.Count.ShouldBe(fitMode ? 1 : 2);
        (Text(result.Ir.Pages[0]).ShouldHaveSingleItem().Rgba == Rgba.Black.Value).ShouldBe(black, why);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_number_that_its_data_bar_hides_is_the_last_cell_all_the_same(int style, bool black)
    {
        // §11.4, measured 2027-01-01, Excel 16.0.20625: as one that its number format hides.
        var bar = new DataBarSpec(
            new Cfvo(CfvoType.Min, null, Gte: true, Formula: null),
            new Cfvo(CfvoType.Max, null, Gte: true, Formula: null),
            Rgba.FromRgb(0x638EC6u),
            MinLength: 10,
            MaxLength: 90,
            ShowValue: false,
            Gradient: true,
            Border: false,
            BorderColor: null,
            NegativeFill: null,
            NegativeBorderColor: null,
            AxisColor: null,
            DataBarDirection.Context,
            DataBarAxisPosition.None,
            NegativeSameAsPositive: true,
            NegativeBorderSameAsPositive: true);
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", "x", style: 1 - style)), PlainRow(2, Number("A2", 3, style))], name: "S") with
        {
            Print = Print(string.Empty, "&Lfoot"),
        };

        IrPage page = Layout(
            [CfTestRules.With(sheet, CfTestRules.Rule(CfRuleType.DataBar, "A2", "A2") with { DataBar = bar })],
            LayoutEngineRun.Options,
            Styles(
                [Xf(), Xf(fontId: 1)],
                fonts: [FontRecord.Default with { Color = Rgba.FromRgb(0xC0_0000u) }, FontRecord.Default with { Bold = true }])).Result.Ir.Pages.ShouldHaveSingleItem();

        page.InsideTheBodyClip().OfType<IrTextOp>().Select(static op => op.Unicode).ShouldBe(["x"]);
        (Text(page).ShouldHaveSingleItem().Rgba == Rgba.Black.Value).ShouldBe(black);
    }

    [Theory]
    [InlineData("A1 short", "", false, true, "a text that fits")]
    [InlineData("A1 long", "", false, false, "one that is made smaller")]
    [InlineData("A1 long", "", true, true, "in a cell that wraps nothing is made smaller")]
    [InlineData("A1 long", "A1:F1", false, true, "one that fits its merged range")]
    [InlineData("A1 long", "A1:B1", false, false, "and one that does not")]
    [InlineData("A1 1234567890123", "", false, false, "a number")]
    [InlineData("A1 12", "", false, true, "a number that fits")]
    [InlineData("A1 long|A2 short", "", false, true, "it is not the last one")]
    [InlineData("A1 short|A2 long", "", false, false, "the last one alone counts")]
    public void A_text_made_smaller_to_fit_its_cell_is_in_another_font(string cells, string merged, bool wraps, bool black, string why)
    {
        // §11.4 and §8.7, measured: shrinkToFit alone changes nothing, a text that it makes smaller is in no record.
        var red = Rgba.FromRgb(0xC0_0000u);
        Cell[] stated =
        [
            .. cells.Split('|').Select(static cell => cell.Split(' ')).Select(static said => said[1] switch
            {
                "short" => TestSheets.Text(said[0], "short"),
                "long" => TestSheets.Text(said[0], "a text longer than its column and the next"),
                _ => Number(said[0], double.Parse(said[1], CultureInfo.InvariantCulture)),
            }),
        ];

        (LayoutResult Result, CompatibilityReport Report) run = Layout(
            [
                Of(
                    [.. stated.Select(static cell => PlainRow(cell.Ref.Row1, cell))],
                    merges: merged.Length == 0 ? [] : [Range(merged.Split(':')[0], merged.Split(':')[1])]) with { Print = Print(string.Empty, "&Lfoot") },
            ],
            LayoutEngineRun.Options,
            Styles(
                [Xf() with { Alignment = CellAlignment.Default with { ShrinkToFit = true, WrapText = wraps } }],
                fonts: [FontRecord.Default with { Color = red }]));

        Text(run).ShouldHaveSingleItem().Rgba.ShouldBe(black ? Rgba.Black.Value : red.Value, why);
        run.Report.Feature(Features.F_LAY_Hf, FeatureStatus.Approximated).ShouldBeNull(why);
    }

    [Theory]
    [InlineData(18, 60, false)]
    [InlineData(19, 60, true)]
    [InlineData(19, 100, false)]
    [InlineData(20, 100, true)]
    [InlineData(19, 40, false)]
    [InlineData(21, 40, true)]
    public void A_text_can_be_made_smaller_at_one_scale_of_the_print_and_not_at_another(int letters, int scale, bool smaller)
    {
        // §11.4 and §8.7, measured 2027-01-01, Excel 16.0.20625: so many letters i in a column of the default width. The
        // footer keeps its color exactly where the letters come out smaller than their font.
        var red = Rgba.FromRgb(0xC0_0000u);
        IrPage page = Layout(
            [
                Of([PlainRow(1, TestSheets.Text("A1", new string('i', letters)))], name: "S") with
                {
                    Print = Print(string.Empty, "&Lfoot") with { PageSetup = PageSetupRun.EmptyPageSetup with { Scale = scale } },
                },
            ],
            LayoutEngineRun.Options,
            Styles([Xf() with { Alignment = CellAlignment.Default with { ShrinkToFit = true } }], fonts: [FontRecord.Default with { Color = red }])).Result.Ir.Pages.ShouldHaveSingleItem();

        (page.InsideTheBodyClip().OfType<IrTextOp>().ShouldHaveSingleItem().SizePt < (NormalSize * scale / 100.0) - 1e-6).ShouldBe(smaller);
        Text(page).ShouldHaveSingleItem().Rgba.ShouldBe(smaller ? red.Value : Rgba.Black.Value);
    }

    [Fact]
    public void Asking_for_the_last_cell_writes_nothing_into_the_report()
    {
        // A2 stands outside the print area and is the cell the color hangs on. Under a black first font nobody asks for
        // it, and the two reports have to be the same: a cell that is not printed is not in them.
        string[] reports = [.. new[] { Rgba.Black, Rgba.FromRgb(0xC0_0000u) }.Select(color =>
        {
            (LayoutResult result, CompatibilityReport report) = Layout(
                [
                    Of(
                        [
                            PlainRow(1, TestSheets.Text("C1", "dark", style: 1)),
                            PlainRow(2, TestSheets.Text("A2", "a text longer than its column and the next")),
                        ],
                        name: "S") with { Print = Print(string.Empty, "&Lfoot") },
                ],
                LayoutEngineRun.Options,
                Styles(
                    [Xf() with { Alignment = CellAlignment.Default with { ShrinkToFit = true } }, Xf(fontId: 1)],
                    fonts: [FontRecord.Default with { Color = color }, FontRecord.Default with { Bold = true }]),
                [PrintAreas(("C1", "D2"))]);

            Text(result.Ir.Pages.ShouldHaveSingleItem()).ShouldHaveSingleItem().Rgba.ShouldBe(color.Value);
            return string.Join(" | ", [
                .. report.Features.Select(static entry => $"{entry.Id} {entry.Status} {entry.Count} {string.Join(' ', entry.Locations)}"),
                .. report.Warnings.Select(static warning => $"{warning.Code} {warning.Message}"),
            ]);
        })];

        reports[1].ShouldBe(reports[0]);
        reports[1].ShouldNotContain("A2");
    }

    [Theory]
    [InlineData("regular", "not bold", "", true, "a rule that changes nothing")]
    [InlineData("regular", "red", "", true, "nor does the color the cell has")]
    [InlineData("regular", "bold", "", false, "one that makes it bold")]
    [InlineData("regular", "bold", "&B", true, "and a footer in bold")]
    [InlineData("bold", "not bold", "", true, "a bold cell that a rule makes regular")]
    [InlineData("bold", "not bold", "&B", false, "and a footer in bold")]
    [InlineData("bold", "bold", "&B", true, "a bold one stays bold")]
    [InlineData("black", "red", "", true, "a rule that gives a cell the footer's color")]
    [InlineData("regular", "italic", "", false, "one that makes it italic")]
    [InlineData("regular", "italic", "&I", false, "no record of the file is in italics")]
    [InlineData("themed", "not bold", "", true, "the color of the theme stays one")]
    [InlineData("narrow", "bold", "&B", false, "a text that fits in regular and is made smaller in bold")]
    [InlineData("narrow", "", "", true, "and the same without the rule")]
    [InlineData("regular", "struck", "", false, "a line through it")]
    [InlineData("regular", "underlined", "", false, "a line under it")]
    [InlineData("regular", "filled", "", true, "a rule that says nothing of the font")]
    [InlineData("made", "", "&B", true, "a font that a table style made")]
    [InlineData("made", "", "", false, "and another footer")]
    public void A_cell_is_in_the_font_that_its_rules_make_of_it(string cell, string rule, string codes, bool black, string why)
    {
        // §11.4, measured: what counts is the font a cell is printed in, and that is the first record that looks like it.
        var red = Rgba.FromRgb(0xC0_0000u);
        FontRecord first = FontRecord.Default with { Color = red, ColorKind = cell == "themed" ? FontColorKind.Theme : FontColorKind.Stated };
        DxfFont says = rule switch
        {
            "bold" => DxfFont.None with { Bold = true },
            "not bold" => DxfFont.None with { Bold = false },
            "italic" => DxfFont.None with { Italic = true },
            "red" => DxfFont.None with { Color = red },
            "struck" => DxfFont.None with { Strike = true },
            "underlined" => DxfFont.None with { Underline = UnderlineKind.Single },
            _ => DxfFont.None,
        };
        CellFormat shrinks = Xf() with { Alignment = CellAlignment.Default with { ShrinkToFit = true } };
        StyleTable plain = Styles([Xf(), Xf(fontId: 1), Xf(fontId: 2), Xf(), shrinks], fonts: [first, first with { Bold = true }, FontRecord.Default]);
        var styles = new StyleTable(
            plain.CellFormats,
            plain.NamedFormats,
            plain.NamedStyles,
            plain.NumberFormats,
            plain.Fonts,
            plain.Fills,
            plain.Borders,
            [DxfRecord.None with { Font = says }],
            plain.TableStyleCount,
            plain.Palette)
        {
            AddedFormats = [Xf(fontId: -1)],
            AddedFonts = [first with { Bold = true }],
        };
        int style = Array.IndexOf(["made", "regular", "bold", "black", "themed", "narrow"], cell) - 1;
        Sheet sheet = Of([PlainRow(1, TestSheets.Text("A1", cell == "narrow" ? new string('i', 18) : "x", style: style))]) with
        {
            Print = Print(string.Empty, $"&L{codes}foot"),
        };

        Text(Layout([CfTestRules.With(sheet, CfTestRules.Rule(CfRuleType.UniqueValues, "A1", "A1", dxfId: 0))], LayoutEngineRun.Options, styles))
            .ShouldHaveSingleItem().Rgba.ShouldBe(black ? Rgba.Black.Value : red.Value, why);
    }

    [Theory]
    [InlineData(2, null, 0, true, "the first font by its name")]
    [InlineData(null, null, 0, false, "it states no family")]
    [InlineData(null, null, 1, false, "nor is the second one found then")]
    [InlineData(2, 238, 0, false, "it states a charset, and the string none")]
    [InlineData(2, 238, 1, true, "the second one has no charset")]
    public void The_first_font_by_its_name_can_be_another_record(int? family, int? charset, int cell, bool black, string why)
    {
        // §11.4, measured. The second font is the first one with a family and without a charset.
        var red = Rgba.FromRgb(0xC0_0000u);
        FontRecord first = FontRecord.Default with { Name = "Calibri", SizePt = NormalSize, Color = red, Family = family, Charset = charset };

        Text(Layout(
            [Of([PlainRow(1, TestSheets.Text("A1", "x", style: cell))], name: "S") with { Print = Print(string.Empty, "&L&\"Calibri,Regular\"text") }],
            LayoutEngineRun.Options,
            Styles([Xf(), Xf(fontId: 1)], fonts: [first, first with { Family = 2, Charset = null }])))
            .ShouldHaveSingleItem().Rgba.ShouldBe(black ? Rgba.Black.Value : red.Value, why);
    }

    [Fact]
    public void A_dash_family_returns_to_the_default_family()
    {
        // Without a theme; with one it is the theme's (HeaderFooterResolutionTests).
        (LayoutResult result, CompatibilityReport _) = Layout(Sheet("&L&\"Cambria,Regular\"serif&\"-,Regular\"sans"));

        IrTextOp[] ops = Text(result.Ir.Pages[0]);
        ops.Select(op => result.Ir.Fonts[op.FontId].Family).ShouldBe(["Caladea", "Carlito"]);
    }

    [Fact]
    public void Two_runs_serialize_to_the_same_bytes_in_either_mode_and_the_injected_timestamp_is_what_a_non_deterministic_run_prints()
    {
        // FS-03 §1's double-run diff, twice: once deterministic, and once non-deterministic with the
        // same injected timestamp — which is what shows that nothing ambient reached the page.
        Sheet sheet = Sheet("&L&D &T&C&F&R&A");
        var injected = new RenderOptions(
            deterministic: false,
            referenceDateTime: new DateTime(2026, 8, 19, 13, 5, 9, DateTimeKind.Utc),
            CultureSpec.EnUs,
            "budget.xlsx");

        byte[] deterministicA = IrJson.WriteUtf8(Layout([sheet], LayoutEngineRun.Options).Result.Ir);
        byte[] deterministicB = IrJson.WriteUtf8(Layout([sheet], LayoutEngineRun.Options).Result.Ir);
        deterministicA.ShouldBe(deterministicB);

        LayoutResult injectedA = Layout([sheet], injected).Result;
        byte[] injectedB = IrJson.WriteUtf8(Layout([sheet], injected).Result.Ir);
        IrJson.WriteUtf8(injectedA.Ir).ShouldBe(injectedB);

        Text(injectedA.Ir.Pages[0]).Select(static op => op.Unicode).ShouldBe(["8/19/2026 13:05:09", "budget.xlsx", "S"]);
        Text(Layout([sheet], LayoutEngineRun.Options).Result.Ir.Pages[0]).Select(static op => op.Unicode)
            .ShouldBe(["1/1/2000 00:00:00", "input.xlsx", "S"]);
        injectedA.Ir.Meta.Deterministic.ShouldBeFalse();
    }

    /// <summary>A Letter-portrait worksheet with one cell and the given odd header and footer.</summary>
    private static Sheet Sheet(string header, string footer = "", string name = "S", int index = 0) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x"))], name: name, index: index) with { Print = Print(header, footer) };

    /// <summary>
    /// A Letter-portrait worksheet five 108.75 pt columns wide — 543.75 pt against the 511.2 pt body,
    /// so §5.3's one-strip target is met at <c>s = 94</c> and missed at 95.
    /// </summary>
    /// <param name="header">The odd header.</param>
    /// <param name="fitMode">
    /// <see langword="true"/> for §5.3 step 2's fit mode with the row axis unconstrained;
    /// <see langword="false"/> for the same sheet stating no scale at all, which step 1 resolves to 100.
    /// </param>
    /// <returns>The sheet.</returns>
    private static Sheet FiveColumns(string header, bool fitMode) =>
        Of(
            [PlainRow(1, TestSheets.Text("A1", "x"), TestSheets.Text("E1", "x"))],
            columns: [new ColumnSpan(1, 5, PaginationFixtures.TwentyChars, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)],
            name: "S") with
        {
            Print = (fitMode
                ? PageSetupRun.Print(
                    PageSetupRun.EmptyPageSetup with { FitToWidth = 1, FitToHeight = FitScale.Unconstrained },
                    fitToPage: true)
                : PageSetupRun.Print()) with
            {
                HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddHeader = header, OddFooter = string.Empty },
            },
        };

    /// <summary>A two-page Letter-portrait worksheet: rows 1 and 60 at 15 pt, 45 rows to a page.</summary>
    private static Sheet TwoPages(string name, int index, string header) =>
        Of([PlainRow(1, TestSheets.Text("A1", "x")), PlainRow(60, TestSheets.Text("A60", "x"))], name: name, index: index) with
        {
            Format = new SheetFormat(DefaultRowHeightPt: 15.0, CustomHeight: false, BaseColumnWidth: null, DefaultColumnWidthChars: null, ZeroHeight: false),
            Print = Print(header, string.Empty),
        };

    /// <summary>
    /// A style table whose <c>xf</c> 1 draws one thin bottom edge and nothing else — the smallest
    /// sheet-side statement that puts a §9 stroke on a page.
    /// </summary>
    /// <returns>The table.</returns>
    private static StyleTable Bordered() => Styles(
        [Xf(), Xf(borderId: 1)],
        borders:
        [
            BorderRecord.None,
            BorderRecord.None with { Bottom = new BorderEdge(BorderStyle.Thin, Rgba.FromRgb(0xAA0000u)) },
        ]);

    private static PrintSettings Print(string header, string footer) => PageSetupRun.Print() with
    {
        HeaderFooter = PageSetupRun.EmptyHeaderFooter with { OddHeader = header, OddFooter = footer },
    };

    /// <summary>
    /// A sheet-scoped <c>_xlnm.Print_Area</c> over one or more rectangles of sheet 0, in the order
    /// given — §4.1's ordered list, which §6.4 emits the pages of one rectangle after another.
    /// </summary>
    /// <param name="ranges">The rectangles, as A1 corner pairs.</param>
    /// <returns>The name, its text and its areas agreeing.</returns>
    private static DefinedName PrintAreas(params (string From, string To)[] ranges) => new(
        DefinedName.PrintArea,
        0,
        string.Join(',', ranges.Select(static range => $"S!${range.From[..1]}${range.From[1..]}:${range.To[..1]}${range.To[1..]}")),
        [.. ranges.Select(static range => new NameArea("S", NameAreaKind.Rectangle, Range(range.From, range.To)))]);

    private static (LayoutResult Result, CompatibilityReport Report) Layout(params Sheet[] sheets) =>
        Layout(sheets, LayoutEngineRun.Options);

    private static (LayoutResult Result, CompatibilityReport Report) Layout(
        Sheet[] sheets,
        RenderOptions options,
        StyleTable? styles = null,
        DefinedName[]? names = null,
        IReadOnlyDictionary<string, MediaImage>? media = null)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);
        var inputs = new LayoutInputs(
            styles ?? Styles([Xf()]),
            LayoutEngineRun.NormalFace,
            NormalSize,
            text.Fonts,
            text.Shaper,
            ResourceLimits.Defaults,
            CfReferenceDate.DeterministicReferenceDate,
            "0.0.0",
            new string('0', 64));

        var workbook = new WorkbookModel(DateSystem.Date1900, sheets, names ?? [], null, WorkbookDetections.None);
        LayoutResult result = new LayoutEngine(inputs).Layout(
            media is null ? workbook : workbook with { Media = media },
            options,
            report);

        return (result, LayoutReport.Seal(report));
    }

    /// <summary>The texts of the header and the footer of a one-page result, in paint order.</summary>
    private static IrTextOp[] Text((LayoutResult Result, CompatibilityReport Report) run) =>
        Text(run.Result.Ir.Pages.ShouldHaveSingleItem());

    /// <summary>The texts of a page's header and footer, in paint order — what stands outside §12's body clip.</summary>
    private static IrTextOp[] Text(IrPage page) =>
        [.. page.OutsideTheBodyClip().OfType<IrTextOp>()];

    /// <summary>The advance of a string in the default face at the Normal size — what a section's width is.</summary>
    private static double Advance(string text)
    {
        using var stage = TextStage.Create();
        return stage.Shaper.Shape(
            [new StyledRun(text, LayoutEngineRun.NormalFace.Requested, NormalSize, Rgba.Black.Value)],
            ReportLocation.ForSheet("S")).AdvancePt;
    }
}
