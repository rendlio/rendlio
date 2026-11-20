using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.9's per-page geometry as expressions: <see cref="PageAxis.TryProject"/>, which is
/// "laid out once in sheet space … clipped to that page's slice" on one axis, and the reference
/// spelling <b>W3013</b> quotes.
/// </summary>
/// <remarks>
/// The fixture pins what the pages draw; this pins the projection itself, including the cases a
/// two-strip workbook only reaches one at a time — a range that begins before the band, one that
/// ends after it, one that does both, and one the page does not draw at all.
/// </remarks>
public sealed class MergeLayoutTests
{
    /// <summary>Every column of these axes is this wide, so an offset is a count times a constant.</summary>
    private const double ExtentPt = 10.0;

    private const double Eps = LayoutConstants.Eps;

    [Fact]
    public void A_range_the_page_draws_whole_projects_to_its_own_offsets()
    {
        // Columns 5..9 are the page's band; the range is 6..8, inside it. So the projection is the
        // members' own offsets, the drawn part is the whole of it, and nothing needs clipping away.
        PageAxis axis = Axis(first: 5, last: 9);

        axis.TryProject(6, 8, out PageSpan span).ShouldBeTrue();

        span.FirstDrawn.ShouldBe(6);
        span.OffsetPt.ShouldBe(1.0 * ExtentPt, Eps);
        span.ExtentPt.ShouldBe(3.0 * ExtentPt, Eps);
        span.DrawnStartPt.ShouldBe(span.OffsetPt, Eps);
        span.DrawnEndPt.ShouldBe(span.OffsetPt + span.ExtentPt, Eps);
        span.Whole.ShouldBeTrue();
    }

    [Fact]
    public void A_range_beginning_before_the_band_starts_at_a_negative_offset()
    {
        // The anchor is on the previous strip. §8.9 lays the range out once in sheet space, so the
        // union's left edge is where it would be if the page drew those columns too — which is off
        // the near edge of the block, at a negative offset — and only the drawn part is inside.
        PageAxis axis = Axis(first: 5, last: 9);

        axis.TryProject(3, 6, out PageSpan span).ShouldBeTrue();

        span.FirstDrawn.ShouldBe(5);
        span.OffsetPt.ShouldBe(-2.0 * ExtentPt, Eps);
        span.ExtentPt.ShouldBe(4.0 * ExtentPt, Eps);
        span.DrawnStartPt.ShouldBe(0.0, Eps);
        span.DrawnEndPt.ShouldBe(2.0 * ExtentPt, Eps);
        span.Whole.ShouldBeFalse();
    }

    [Fact]
    public void A_range_running_past_the_band_keeps_the_extent_of_what_is_off_the_page()
    {
        PageAxis axis = Axis(first: 5, last: 9);

        axis.TryProject(8, 12, out PageSpan span).ShouldBeTrue();

        span.FirstDrawn.ShouldBe(8);
        span.OffsetPt.ShouldBe(3.0 * ExtentPt, Eps);
        span.ExtentPt.ShouldBe(5.0 * ExtentPt, Eps);
        span.DrawnStartPt.ShouldBe(3.0 * ExtentPt, Eps);
        span.DrawnEndPt.ShouldBe(5.0 * ExtentPt, Eps);
        span.Whole.ShouldBeFalse();
    }

    [Fact]
    public void The_extrapolation_stops_at_the_grid_which_states_nothing_beyond_it()
    {
        // The grid covers 1..12 here, and a range reaching past it gains nothing for the members the
        // grid does not carry: outside it every entry is zero, so the sum is bounded by the grid
        // rather than by the sheet's own 1 048 576 rows.
        PageAxis axis = Axis(first: 5, last: 9);

        axis.TryProject(8, 40, out PageSpan span).ShouldBeTrue();
        span.ExtentPt.ShouldBe(5.0 * ExtentPt, Eps);
    }

    [Fact]
    public void A_range_the_page_draws_no_member_of_projects_to_nothing()
    {
        PageAxis axis = Axis(first: 5, last: 9);

        axis.TryProject(1, 4, out PageSpan before).ShouldBeFalse();
        before.ShouldBe(default(PageSpan));

        axis.TryProject(10, 12, out _).ShouldBeFalse();
    }

    [Fact]
    public void A_page_that_repeats_titles_projects_from_the_band_the_range_reaches()
    {
        // §6.1's title band is drawn first and the body follows it, so the two are adjacent in page
        // space and disjoint in sheet space. A range inside either projects to that band's own
        // offsets; a range spanning the seam is FS-03 OPEN-43 and comes out as the box its drawn
        // members occupy, which is what this asserts rather than a sheet-space union no page has.
        var axis = PageAxis.Of(
            new PageBand(1, 2),
            new PageBand(20, 24),
            static _ => ExtentPt,
            new PageBand(1, 30));

        axis.TryProject(1, 2, out PageSpan titles).ShouldBeTrue();
        titles.OffsetPt.ShouldBe(0.0, Eps);
        titles.ExtentPt.ShouldBe(2.0 * ExtentPt, Eps);
        titles.Whole.ShouldBeTrue();

        axis.TryProject(21, 22, out PageSpan body).ShouldBeTrue();
        body.OffsetPt.ShouldBe(3.0 * ExtentPt, Eps);
        body.Whole.ShouldBeTrue();

        // The seam: rows 2 and 20 are adjacent on the page and eighteen apart in the sheet.
        axis.TryProject(2, 20, out PageSpan across).ShouldBeTrue();
        across.FirstDrawn.ShouldBe(2);
        across.OffsetPt.ShouldBe(1.0 * ExtentPt, Eps);
        across.ExtentPt.ShouldBe(2.0 * ExtentPt, Eps);
        across.Whole.ShouldBeTrue();
    }

    [Fact]
    public void W3013s_reference_is_the_ranges_two_corners()
    {
        MergeLayout.Reference(new CellRange(new CellRef(1, 7), new CellRef(1, 9))).ShouldBe("G1:I1");
        MergeLayout.Reference(new CellRange(new CellRef(2, 2), new CellRef(3, 3))).ShouldBe("B2:C3");
    }

    [Fact]
    public void Arguments_are_guarded()
    {
        Sheet sheet = TestSheets.Of();
        var layout = new MergeLayout(sheet, []);

        Should.Throw<ArgumentNullException>(() => new MergeLayout(null!, []));
        Should.Throw<ArgumentNullException>(() => new MergeLayout(sheet, null!));
        Should.Throw<ArgumentNullException>(() => layout.Page(null!, Axis(1, 2)));
        Should.Throw<ArgumentNullException>(() => layout.Page(Axis(1, 2), null!));
        Should.Throw<ArgumentNullException>(() => layout.Report(null!));
    }

    /// <summary>An axis with no title band, a body of the given indices, and every entry <see cref="ExtentPt"/> wide.</summary>
    private static PageAxis Axis(int first, int last) =>
        PageAxis.Of(titles: null, new PageBand(first, last), static _ => ExtentPt, new PageBand(1, 12));
}
