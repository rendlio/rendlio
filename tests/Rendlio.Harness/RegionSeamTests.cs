using System.Text;

namespace Rendlio.Harness;

/// <summary>
/// FS-13 §3 step 4's region seam: the geometry that crosses it, the three sources that fill it, and
/// the record a source that cannot run leaves behind.
/// </summary>
public sealed class RegionSeamTests
{
    /// <summary>A source that always produces what it was handed.</summary>
    /// <param name="Name">Its name.</param>
    /// <param name="Regions">What it produces.</param>
    private sealed record FakeSource(string Name, IReadOnlyList<ProbeRegion> Regions) : IRegionSource
    {
        public RegionSourceOutcome Collect(CancellationToken ct = default) =>
            RegionSourceOutcome.Found(Regions);
    }

    [Fact]
    public void A_rectangle_maps_to_pixels_at_the_fs_scale()
    {
        // The colour-delta fixture's CF probe, and the pixel rectangle its README states: "The
        // region is 375 × 100 px."
        var region = new RectPt(
            HarnessPairs.FieldLeftPt,
            HarnessPairs.FieldTopPt,
            HarnessPairs.CfProbeWidthPt,
            HarnessPairs.CfProbeHeightPt);

        region.ToPixels().ShouldBe(new PixelRect(150, 500, 375, 100));

        // Both edges go through the same conversion, so two rectangles sharing an edge in points
        // share it in pixels — which is what keeps a union of word boxes from acquiring one-pixel
        // seams down the middle of a line of text.
        new RectPt(10.0, 0.0, 3.3, 1.0).ToPixels().Right
            .ShouldBe(new RectPt(13.3, 0.0, 5.0, 1.0).ToPixels().Left);
    }

    [Fact]
    public void Inflating_grows_all_four_sides()
    {
        RectPt inflated = new RectPt(100.0, 200.0, 40.0, 10.0).Inflate(OracleRegionMasks.TextInflationPt);

        inflated.LeftPt.ShouldBe(98.5);
        inflated.TopPt.ShouldBe(198.5);
        inflated.WidthPt.ShouldBe(43.0);
        inflated.HeightPt.ShouldBe(13.0);
        inflated.RightPt.ShouldBe(141.5);
        inflated.BottomPt.ShouldBe(211.5);
    }

    [Fact]
    public void Intersecting_clips_and_reports_no_overlap_as_empty()
    {
        var raster = new PixelRect(0, 0, 100, 80);

        new PixelRect(90, 70, 40, 40).Intersect(raster).ShouldBe(new PixelRect(90, 70, 10, 10));
        new PixelRect(-5, -5, 10, 10).Intersect(raster).ShouldBe(new PixelRect(0, 0, 5, 5));
        new PixelRect(200, 0, 10, 10).Intersect(raster).IsEmpty.ShouldBeTrue();
        new PixelRect(10, 10, 5, 5).Intersect(raster).ShouldBe(new PixelRect(10, 10, 5, 5));
        new PixelRect(10, 10, 5, 5).Area.ShouldBe(25);
    }

    [Fact]
    public void An_unavailable_source_contributes_a_recorded_empty_set_and_an_hrn013()
    {
        IRegionSource available = new FakeSource(
            "fake",
            [new ProbeRegion(1, RegionKind.Cf, new RectPt(0, 0, 10, 10), "fake")]);

        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [available, RegionSources.WorkbookProbes()]);

        set.Regions.Count.ShouldBe(1, "the available source's region, and nothing invented");

        set.Sources.Count.ShouldBe(2, "both sources are recorded, including the one that could not run");
        set.Sources[0].ShouldBe(new RegionSourceRecord("fake", true, null, 1));
        set.Sources[1].Name.ShouldBe(RegionSources.WorkbookProbesName);
        set.Sources[1].Available.ShouldBeFalse();
        set.Sources[1].RegionCount.ShouldBe(0);
        set.Sources[1].UnavailableReason.ShouldNotBeNullOrWhiteSpace();

        set.Diagnostics.Count.ShouldBe(1);
        set.Diagnostics[0].Code.Id.ShouldBe("HRN013");
        set.Diagnostics[0].IsError.ShouldBeFalse();
        set.Diagnostics[0].Line.ShouldStartWith(
            "HRN013: Region source workbook-probes unavailable for PUB-0001: ");
    }

    [Fact]
    public void A_source_that_ran_and_found_nothing_is_not_a_diagnostic()
    {
        // The distinction the whole seam exists for. An empty set that was measured is a statement
        // about the page; an empty set that was never read is a gap, and only the second gets a row.
        RegionSet set = RegionSources.Collect("PUB-0001", [new FakeSource("fake", [])]);

        set.Regions.ShouldBeEmpty();
        set.Diagnostics.ShouldBeEmpty();
        set.Sources.ShouldBe([new RegionSourceRecord("fake", true, null, 0)]);
    }

    [Fact]
    public void Two_sources_under_one_name_are_refused()
    {
        Should.Throw<ArgumentException>(() => RegionSources.Collect(
            "PUB-0001",
            [new FakeSource("same", []), new FakeSource("same", [])]));
    }

    [Fact]
    public void Regions_are_readable_a_page_at_a_time()
    {
        RegionSet set = RegionSources.Collect(
            "PUB-0001",
            [
                new FakeSource(
                    "fake",
                    [
                        new ProbeRegion(1, RegionKind.Cf, new RectPt(0, 0, 10, 10), "fake"),
                        new ProbeRegion(2, RegionKind.Chart, new RectPt(0, 0, 10, 10), "fake"),
                        new ProbeRegion(1, RegionKind.Text, new RectPt(5, 5, 10, 10), "fake"),
                    ]),
            ]);

        set.OnPage(1).Count.ShouldBe(2);
        set.OnPage(2).Count.ShouldBe(1);
        set.OnPage(3).ShouldBeEmpty();
    }

    [Fact]
    public void The_committed_region_file_reads_as_the_cf_probe_its_fixture_documents()
    {
        var source = new FixtureRegionFile(
            HarnessFixturePaths.FixtureFile(HarnessPairs.ColourDelta, HarnessPairs.RegionsFileName));

        RegionSourceOutcome outcome = source.Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);
        outcome.Regions.ShouldBe([
            new ProbeRegion(
                1,
                RegionKind.Cf,
                new RectPt(
                    HarnessPairs.FieldLeftPt,
                    HarnessPairs.FieldTopPt,
                    HarnessPairs.CfProbeWidthPt,
                    HarnessPairs.CfProbeHeightPt),
                FixtureRegionFile.SourceName),
        ]);
    }

    [Fact]
    public void A_region_file_that_is_not_there_is_unavailable_and_says_where_it_looked()
    {
        string missing = HarnessFixturePaths.FixtureFile(HarnessPairs.IdenticalPair, HarnessPairs.RegionsFileName);
        File.Exists(missing).ShouldBeFalse("only one fixture in the tree commits a region file");

        RegionSourceOutcome outcome = new FixtureRegionFile(missing).Collect();

        outcome.Available.ShouldBeFalse();
        outcome.Regions.ShouldBeEmpty();
        outcome.UnavailableReason.ShouldNotBeNull()
            .ShouldContain("spec/fixtures/HARNESS/harness-identical-pair/regions.json");
    }

    /// <summary>Each way a region file can be wrong, and the clause it is refused with.</summary>
    /// <param name="body">The file's contents.</param>
    /// <param name="clause">A phrase the reason has to carry.</param>
    [Theory]
    [InlineData("not json at all", "is not JSON")]
    [InlineData("{\"schemaVersion\": 2, \"units\": \"x\", \"regions\": []}", "schemaVersion 1")]
    [InlineData("{\"schemaVersion\": 1, \"units\": \"points\", \"regions\": []}", "units this reader does not read")]
    [InlineData("{\"schemaVersion\": 1, \"units\": \"" + FixtureRegionFile.Units + "\"}", "no regions array")]
    [InlineData(
        "{\"schemaVersion\": 1, \"units\": \"" + FixtureRegionFile.Units
            + "\", \"regions\": [{\"kind\": \"text\", \"page\": 1, \"leftPt\": 0, \"topPt\": 0, \"widthPt\": 1, \"heightPt\": 1}]}",
        "has no kind of 'cf' or 'chart'")]
    [InlineData(
        "{\"schemaVersion\": 1, \"units\": \"" + FixtureRegionFile.Units
            + "\", \"regions\": [{\"kind\": \"cf\", \"page\": 0, \"leftPt\": 0, \"topPt\": 0, \"widthPt\": 1, \"heightPt\": 1}]}",
        "no 1-based page")]
    [InlineData(
        "{\"schemaVersion\": 1, \"units\": \"" + FixtureRegionFile.Units
            + "\", \"regions\": [{\"kind\": \"cf\", \"page\": 1, \"leftPt\": 0}]}",
        "does not state leftPt, topPt, widthPt and heightPt")]
    public void A_region_file_that_will_not_read_is_unavailable_rather_than_empty(string body, string clause)
    {
        string path = Path.Combine(Path.GetTempPath(), "rendlio-regions-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, body, new UTF8Encoding(false));

            RegionSourceOutcome outcome = new FixtureRegionFile(path).Collect();

            outcome.Available.ShouldBeFalse(body);
            outcome.Regions.ShouldBeEmpty();
            outcome.UnavailableReason.ShouldNotBeNull().ShouldContain(clause);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_oracle_masks_of_a_text_only_pair_are_its_word_boxes_inflated_and_nothing_else()
    {
        byte[] oracle = HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair);

        PdfTextDocument document = PdfTextExtraction.Extract(oracle).Document.ShouldNotBeNull();
        RegionSourceOutcome outcome = new OracleRegionMasks(oracle).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        // Every text region is one word's box, inflated. The count is the extractor's, not a number
        // restated here: what is asserted is that the two agree.
        ProbeRegion[] text = [.. outcome.Regions.Where(static region => region.Kind == RegionKind.Text)];
        text.Length.ShouldBe(document.Pages[0].Words.Count);
        text.Length.ShouldBeGreaterThanOrEqualTo(
            12,
            "the shared front page draws four rows of three columns");

        foreach (ProbeRegion region in text)
        {
            region.Page.ShouldBe(1);
            region.Source.ShouldBe(OracleRegionMasks.SourceName);
        }

        PdfWordBox first = document.Pages[0].Words[0];
        text[0].Bounds.ShouldBe(first.Bounds.Inflate(OracleRegionMasks.TextInflationPt));

        // And no table mask: MinimalPdf paints with `re … f` and the content stream contains no
        // stroking operator at all, which is the distinction two fixture READMEs rely on.
        outcome.Regions.ShouldNotContain(static region => region.Kind == RegionKind.Table);
    }

    [Fact]
    public void A_word_box_is_where_the_generator_drew_the_word()
    {
        // The flip, end to end. MinimalPdf places baselines from the page's top edge; PdfPig reports
        // them from the bottom; this is where the two have to agree, and a sign error would put
        // every mask on the wrong half of the page while every count above still passed.
        PdfTextDocument document = PdfTextExtraction
            .Extract(HarnessPairs.OracleBytes(HarnessPairs.IdenticalPair))
            .Document
            .ShouldNotBeNull();

        PdfWordBox region = document.Pages[0].Words
            .First(static word => word.Text.StartsWith("Region", StringComparison.Ordinal));

        region.Bounds.LeftPt.ShouldBe(HarnessPairs.ColumnLeftsPt[0], 0.01);
        region.BaselineTopPt.ShouldBe(HarnessPairs.BaselineTopPt(0), 0.01);

        // The box sits on the baseline: its bottom is the baseline, give or take the descender of a
        // word that has none.
        region.Bounds.BottomPt.ShouldBe(HarnessPairs.BaselineTopPt(0), 0.5);
        region.Bounds.TopPt.ShouldBeLessThan(region.Bounds.BottomPt);
    }

    /// <summary>
    /// A stroked rule long enough to be a table mask, one too short, and one that is neither
    /// horizontal nor vertical.
    /// </summary>
    [Fact]
    public void A_table_mask_is_a_long_axis_aligned_stroke_and_only_that()
    {
        const double Width = 1.0;

        var page = new MinimalPdfPage([], [])
        {
            Strokes =
            [
                // Horizontal, 100 pt — a table mask.
                new MinimalPdfStroke(72.0, 240.0, 172.0, 240.0, Width, MinimalPdfColour.Black),

                // Vertical, 90 pt — a table mask.
                new MinimalPdfStroke(300.0, 200.0, 300.0, 290.0, Width, MinimalPdfColour.Black),

                // Horizontal but 30 pt — under FS-13's 36 pt threshold.
                new MinimalPdfStroke(72.0, 400.0, 102.0, 400.0, Width, MinimalPdfColour.Black),

                // 100 pt but diagonal — neither horizontal nor vertical.
                new MinimalPdfStroke(72.0, 500.0, 142.0, 570.0, Width, MinimalPdfColour.Black),
            ],
        };

        byte[] pdf = MinimalPdf.Write(
            new MinimalPdfDocument(HarnessPairs.PageWidthPt, HarnessPairs.PageHeightPt, [], [page]));

        RegionSourceOutcome outcome = new OracleRegionMasks(pdf).Collect();

        outcome.Available.ShouldBeTrue(outcome.UnavailableReason);

        ProbeRegion[] masks = [.. outcome.Regions.Where(static region => region.Kind == RegionKind.Table)];
        masks.Length.ShouldBe(2, "two of the four segments are long axis-aligned strokes");

        // The mask is the ink: the segment's own extent, grown by half the line width across it.
        masks[0].Bounds.ShouldBe(new RectPt(72.0, 239.5, 100.0, 1.0));
        masks[1].Bounds.ShouldBe(new RectPt(299.5, 200.0, 1.0, 90.0));

        foreach (ProbeRegion mask in masks)
        {
            mask.Page.ShouldBe(1);
            mask.Source.ShouldBe(OracleRegionMasks.SourceName);
        }
    }

    [Fact]
    public void A_hairline_gets_a_mask_one_raster_pixel_thick_rather_than_none()
    {
        // ISO 32000-1 §8.4.3.2: line width 0 is the thinnest line the device can draw. A mask of
        // zero height would enclose no pixel and the rule would be silently unmeasured.
        var segment = new PdfStrokedSegment(72.0, 240.0, 172.0, 240.0, 0.0);

        RectPt mask = OracleRegionMasks.TableMask(segment).ShouldNotBeNull();

        mask.HeightPt.ShouldBe(OracleRegionMasks.RasterPixelPt, 1e-12);
        OracleRegionMasks.RasterPixelPt.ShouldBe(72.0 / 150.0, 1e-15);
    }

    [Fact]
    public void A_segment_at_exactly_the_threshold_is_not_a_table_mask()
    {
        // FS-13 §3 step 4 says "longer than 36 pt", so 36.0 is not one.
        OracleRegionMasks.TableMask(
            new PdfStrokedSegment(0.0, 0.0, OracleRegionMasks.TableSegmentMinimumPt, 0.0, 1.0))
            .ShouldBeNull();

        OracleRegionMasks.TableMask(
            new PdfStrokedSegment(0.0, 0.0, OracleRegionMasks.TableSegmentMinimumPt + 0.01, 0.0, 1.0))
            .ShouldNotBeNull();
    }

    [Fact]
    public void A_segment_within_a_raster_pixel_of_an_axis_still_counts_as_on_it()
    {
        // FS-13 OPEN-21's fallback: below one raster pixel the departure cannot be seen in the
        // images the metric is computed over, so that is where "horizontal" stops.
        double inside = OracleRegionMasks.RasterPixelPt / 2.0;
        double outside = OracleRegionMasks.RasterPixelPt * 2.0;

        OracleRegionMasks.TableMask(new PdfStrokedSegment(0.0, 100.0, 60.0, 100.0 + inside, 1.0))
            .ShouldNotBeNull();
        OracleRegionMasks.TableMask(new PdfStrokedSegment(0.0, 100.0, 60.0, 100.0 + outside, 1.0))
            .ShouldBeNull();
    }

    [Fact]
    public void A_document_that_will_not_read_makes_the_mask_source_unavailable()
    {
        RegionSourceOutcome outcome = new OracleRegionMasks("this is not a PDF"u8.ToArray()).Collect();

        outcome.Available.ShouldBeFalse();
        outcome.Regions.ShouldBeEmpty();
        outcome.UnavailableReason.ShouldNotBeNull().ShouldContain("text layer");
    }
}
