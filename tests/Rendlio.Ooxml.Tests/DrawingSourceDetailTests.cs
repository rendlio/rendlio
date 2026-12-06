using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §2.1's three byte sources, as FS-03 §14's frame pass words them: one
/// <c>F-IMG-picture</c> status for all three, and a <c>detail</c> that says which the frame had.
/// </summary>
/// <remarks>
/// <para><b>Why a detail and not three statuses.</b> The page loses a picture in every one of these
/// cases, so <c>unsupported</c> is the true status for all three (FS-09 §7) and splitting the entry
/// would put one picture under two ids. What differs is <em>whether the loss can ever be closed</em>
/// — a milestone gap for an embedded payload, a permanent fact for a linked one and for a dangling
/// one — and FS-09 §6 gives an aggregated entry exactly one field for that.</para>
/// <para><b>And the counts stay one per frame.</b> <see cref="ReportBuilder.Add"/> aggregates by
/// <c>(id, status)</c>, so a second <c>unsupported</c> entry raised anywhere else for the same
/// picture would count it twice. That is the reason <c>Rendlio.Images.MediaNormalisation</c> raises
/// W4106 and no occurrence: the frame pass has already said there is a picture here, and the
/// module that opens the parts only has to say what happened to the bytes.</para>
/// </remarks>
public sealed class DrawingSourceDetailTests
{
    /// <summary>
    /// One case per <see cref="PictureSource"/>: the wording a frame earns, keyed on a phrase
    /// nothing else in the three details carries.
    /// </summary>
    public static TheoryData<PictureSource, string?, string> Sources => new()
    {
        { PictureSource.Embedded, "xl/media/image1.png", "Layer 7" },
        { PictureSource.None, null, "Layer 7" },
        { PictureSource.Dangling, null, "does not hold the bytes" },
        { PictureSource.Linked, null, "@r:link" },
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public void A_pictures_detail_says_which_of_the_three_byte_sources_it_had(
        PictureSource source,
        string? imagePart,
        string phrase)
    {
        CompatibilityReport report = Report(Frame(source, imagePart));

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_IMG_Picture);
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain(phrase);
    }

    /// <summary>
    /// The two byteless arms say so in as many words — the claim that separates them from a
    /// picture whose codec this milestone merely has not written yet.
    /// </summary>
    [Theory]
    [InlineData(PictureSource.Dangling)]
    [InlineData(PictureSource.Linked)]
    public void A_byteless_picture_is_the_final_reading_and_says_so(PictureSource source)
    {
        FeatureEntry entry = Report(Frame(source, imagePart: null)).Features.ShouldHaveSingleItem();

        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("final reading rather than a milestone gap");
    }

    /// <summary>
    /// A hidden frame is <c>skipped</c> whatever its source, because FS-03 OPEN-50 gives it no
    /// coverage and Excel does not show it: the hidden wording wins over all three.
    /// </summary>
    [Theory]
    [InlineData(PictureSource.Embedded)]
    [InlineData(PictureSource.Dangling)]
    [InlineData(PictureSource.Linked)]
    public void A_hidden_picture_is_skipped_whatever_its_source(PictureSource source)
    {
        FeatureEntry entry = Report(Frame(source, imagePart: null) with { Hidden = true })
            .Features.ShouldHaveSingleItem();

        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("xdr:cNvPr/@hidden");
    }

    /// <summary>
    /// Two frames of different sources are two occurrences of one entry, and the detail is the
    /// first one recorded — FS-09 §6's rule, and FS-09 OPEN-7's known cost. The W-code is what
    /// keeps the loser visible, which is why the dangling arm has one and the linked arm's
    /// permanence is stated in FS-01 §2.1 instead.
    /// </summary>
    [Fact]
    public void Two_sources_on_one_sheet_aggregate_into_one_entry()
    {
        CompatibilityReport report = Report(
            Frame(PictureSource.Embedded, "xl/media/image1.png"),
            Frame(PictureSource.Dangling, imagePart: null));

        FeatureEntry entry = report.Features.ShouldHaveSingleItem();
        entry.Count.ShouldBe(2);
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("Layer 7");
    }

    private static DrawingFrame Frame(PictureSource source, string? imagePart) => new(
        DrawingFrameKind.Picture,
        GraphicFrameContent.None,
        new DrawingAnchor(
            DrawingAnchorKind.OneCell,
            From: new DrawingAnchorCell(1, 0, 1, 0),
            To: null,
            Position: null,
            Extent: new EmuVector(914_400, 914_400)),
        Name: "Picture 1",
        Hidden: false,
        ChartPartName: null,
        ImagePartName: imagePart,
        Source: source,
        Content: null,
        PrintsWithSheet: true);

    private static CompatibilityReport Report(params DrawingFrame[] frames)
    {
        var builder = new ReportBuilder(GuardedRun.Messages);
        DrawingFrames.Report(Workbook(frames), builder);
        return GraphRun.Seal(builder);
    }

    private static WorkbookModel Workbook(params DrawingFrame[] frames) => new(
        DateSystem.Date1900,
        [
            new Sheet(
                Index: 0,
                SheetId: 1,
                Name: "Sheet1",
                SheetKind.Worksheet,
                SheetVisibility.Visible,
                RightToLeft: false,
                SheetFormat.Unspecified,
                Columns: [],
                Rows: [],
                Merges: [],
                Hyperlinks: [],
                ConditionalFormatting: [],
                ConditionalFormattingExtensions: [],
                SparklineGroups: [],
                Print: null,
                SheetDetections.None,
                Drawings: frames),
        ],
        DefinedNames: [],
        DocProps: null,
        WorkbookDetections.None);
}
