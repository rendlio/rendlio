using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19's five fixtures under a hostile ambient culture — the generator that writes them, the parse
/// that reads them back, the layout that turns them into canonical IR, the report that flags them,
/// and the grade a diagnose gives them without a page.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these five need their own row in this project's culture family.</b> Eight
/// <c>*CultureInvarianceTests</c> already cover FS-03's sections, and each of them is scoped to the
/// fixtures of the section it was written for — so none of them reaches a
/// <see cref="ShapeFixtures"/> workbook, and until this class nothing ran a drawing part under a
/// named culture at all. That matters more here than the frame count suggests, because these five
/// packages are the <em>input</em> every later RE-1162 phase asserts against: a fixture whose bytes
/// depend on the box that generated them is a fixture whose meaning does.
/// </para>
/// <para>
/// <b>The generator is the half a golden cannot cover.</b>
/// <c>ShapeFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces</c> compares
/// <see cref="ShapeFixtures.Workbook"/> against the committed <c>input.xlsx</c> on every run — but
/// only ever in whatever culture the run happens to be in, which on this box and on the Linux leg
/// alike is the invariant one. The generator writes two <see cref="double"/> holes into the
/// worksheet part, <see cref="ShapeFixtures.ColumnWidthChars"/> at <c>10.7109375</c> and
/// <see cref="ShapeFixtures.RowHeightPt"/>, and the first of them is the one with a fractional part
/// a comma culture moves. Written through <c>string.Create(CultureInfo.InvariantCulture, …)</c>
/// today; nothing held it there, and the failure mode is not a red test on the box that introduces
/// it — it is a <c>width="10,7109375"</c> in a package a contributor in a comma locale regenerates,
/// which desktop Excel repairs and <c>spec/excel-verdicts.json</c>'s hash pin then disowns.
/// </para>
/// <para>
/// <b>Real cultures rather than a hand-built <see cref="NumberFormatInfo"/></b>, for the reason
/// <c>PageSetupCultureInvarianceTests</c> gives: the ICU build on the Linux runner is not this box's
/// (row 3 of the platform checklist). This project opts out of the repo-wide
/// <c>InvariantGlobalization</c> so that setting a culture does something, and
/// <see cref="InCulture{T}"/> asserts on every call that it did.
/// </para>
/// <para>
/// <c>tr-TR</c> earns its row twice over, as it does in the eight suites beside this one: it is the
/// culture whose case mapping sends <c>I</c> to a dotless <c>ı</c>, so a preset token, a sheet name
/// or a <c>cNvPr/@name</c> cased or compared under the ambient culture diverges there and nowhere
/// else in this list. Every frame name these fixtures declare is ASCII with a capital <c>I</c>
/// reachable in <c>Filled Group</c>, <c>Nested Inner</c> and <c>Inline Rect</c>.
/// </para>
/// </remarks>
public sealed class ShapeFixtureCultureInvarianceTests
{
    /// <summary>
    /// The invariant spelling of the one fractional number these packages state — the byte a comma
    /// culture moves, and the reason the generator half of this class is not a formality.
    /// </summary>
    private const string ColumnWidthMarkup = "width=\"10.7109375\"";

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Every_shape_fixture_generates_its_committed_bytes_under_a_real_foreign_culture(string culture)
    {
        foreach (string fixture in ShapeFixtures.All)
        {
            byte[] committed = File.ReadAllBytes(LayoutFixtureRun.InputPath(fixture));
            byte[] foreign = InCulture(culture, () => ShapeFixtures.Workbook(fixture));

            foreign.ShouldBe(committed, $"{fixture} under {culture}");
        }
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_fractional_column_width_is_the_hole_this_class_is_about(string culture)
    {
        // Not vacuous, in the only direction that matters: the committed packages really do state a
        // number whose invariant spelling a comma culture would rewrite. If a later edit drops the
        // stated grid to integers, this row fails and says so, rather than the generator theory
        // above quietly becoming a comparison of two culture-free strings.
        string foreignSpelling =
            InCulture(culture, () => ShapeFixtures.ColumnWidthChars.ToString(CultureInfo.CurrentCulture));

        foreignSpelling.ShouldNotBe(
            ShapeFixtures.ColumnWidthChars.ToString(CultureInfo.InvariantCulture),
            customMessage: culture);

        foreach (string fixture in ShapeFixtures.All)
        {
            LayoutFixtureRun.Part(fixture, "xl/worksheets/sheet1.xml")
                .ShouldContain(ColumnWidthMarkup, customMessage: fixture);
        }
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Every_shape_fixture_parses_to_the_same_frames_under_a_real_foreign_culture(string culture)
    {
        // FS-03 §14's reading of a drawing part is product code, and it is the whole of what any
        // phase-1 expectation rests on: the kinds, the names, the @hidden flags and the anchors.
        foreach (string fixture in ShapeFixtures.All)
        {
            IReadOnlyList<string> invariant = Frames(fixture);
            IReadOnlyList<string> foreign = InCulture(culture, () => Frames(fixture));

            foreign.ShouldBe(invariant, $"{fixture} under {culture}");
        }
    }

    [Fact]
    public void The_parsed_frames_cover_every_kind_a_culture_could_move()
    {
        // Not vacuous: the comparison above is over a non-empty projection that reaches all four
        // frame kinds and both @hidden values, so it cannot pass by finding nothing on either side.
        IReadOnlyList<string> all = [.. ShapeFixtures.All.SelectMany(Frames)];

        // Derived from the declarations rather than written out, for the reason ShapeFixtureTests
        // gives: a fixture that gains a frame moves both sides, and only a cardinal in prose rots.
        all.Count.ShouldBe(ShapeFixtures.All
            .SelectMany(ShapeFixtures.Sheets)
            .Sum(static sheet => sheet.Frames.Count));
        all.ShouldNotBeEmpty();

        foreach (DrawingFrameKind kind in new[]
        {
            DrawingFrameKind.Shape,
            DrawingFrameKind.TextBox,
            DrawingFrameKind.Connector,
            DrawingFrameKind.GroupShape,
        })
        {
            all.ShouldContain(
                line => line.StartsWith($"{kind}|", StringComparison.Ordinal),
                customMessage: kind.ToString());
        }

        all.ShouldContain(line => line.Contains("|True|", StringComparison.Ordinal), "a hidden frame");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Every_shape_fixture_lays_out_to_its_committed_golden_under_a_real_foreign_culture(string culture)
    {
        // The whole path — FS-01's parse of the committed bytes, FS-03 §5's resolution, §12's layers
        // and FS-08 §6's canonical serializer — under the foreign culture, against the bytes
        // committed from the invariant one. Since RE-1162 phase 4a these five goldens carry layer 7
        // as well as the grid and the extent, so what a culture could now move includes every
        // coordinate of every outline FS-19 §2 evaluates.
        foreach (string fixture in ShapeFixtures.All)
        {
            byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));
            byte[] foreign = InCulture(culture, () => LayoutEngineRun.Layout(fixture).Canonical);

            golden.ShouldNotBeEmpty(fixture);
            foreign.ShouldBe(golden, $"{fixture} under {culture}");
        }
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_shape_fixtures_honest_flag_reads_the_same_under_a_real_foreign_culture(string culture)
    {
        // The report as the whole run composes it, which since RE-1162 phase 4a is where FS-19 §11's
        // occurrences and the W42xx rows live — and the half of the claim the golden above cannot
        // make, because a `detail`, a warning message and a location list are all text. Every
        // fixture, because no single one reaches all five ids: shapes-basic carries no connector and
        // connectors carries no group.
        foreach (string fixture in ShapeFixtures.All)
        {
            IReadOnlyList<string> invariant = DrawingReport(fixture);
            IReadOnlyList<string> foreign = InCulture(culture, () => DrawingReport(fixture));

            foreign.ShouldBe(invariant, $"{fixture} under {culture}");
        }
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_diagnose_grade_reads_the_same_under_a_real_foreign_culture(string culture)
    {
        // FS-09 §5's reading of the same decisions without a page (RE-1434): DrawingLayer.Classify
        // over the parsed model, which is the call a diagnose makes per sheet. Its own arithmetic —
        // the stated box, the two skip predicates — formats nothing, so what a culture could move is
        // the painter's text again, reached by a route the theory above does not take.
        foreach (string fixture in ShapeFixtures.All)
        {
            IReadOnlyList<string> invariant = Graded(fixture);
            IReadOnlyList<string> foreign = InCulture(culture, () => Graded(fixture));

            invariant.ShouldNotBeEmpty(fixture);
            foreign.ShouldBe(invariant, $"{fixture} under {culture}");
        }
    }

    /// <summary>
    /// The projection the theory above compares really does carry FS-19's ids, a per-frame count and
    /// a sheet-qualified location list — the three places an ordinal-vs-culture difference could
    /// show.
    /// </summary>
    /// <remarks>
    /// <b><see cref="Features.F_LAY_ShapeGeometryOther"/> is now among them.</b> That row is minted
    /// by RE-1228 and its fixture is <c>LAY/shapes-basic</c>, whose <c>cube</c> frame is the tier-2
    /// preset the bucket exists for; RE-1162 phase 4a is the phase that evaluates a preset at all,
    /// so the occurrence the paragraph this replaces called a "stated baseline to move" has been
    /// moved. It is the only one in the tree.
    /// </remarks>
    [Fact]
    public void The_reported_ids_are_the_five_this_milestones_report_emits()
    {
        IReadOnlyList<string> all = [.. ShapeFixtures.All.SelectMany(DrawingReport)];

        foreach (string id in DrawingIds)
        {
            all.ShouldContain(
                line => line.StartsWith($"F {id} ", StringComparison.Ordinal),
                customMessage: id);
        }

        // Every W42xx row these five reach, which is what makes the warnings' own messages part of
        // the culture comparison rather than only their codes.
        all.ShouldContain(line => line.StartsWith("W W42", StringComparison.Ordinal));

        // A count above one and a non-empty location list, which is what the comparison is over.
        all.ShouldContain(line => line.Contains(" x1 [", StringComparison.Ordinal));
        all.ShouldContain(line => line.Contains($"{FeatureStatus.Skipped} x", StringComparison.Ordinal));
        all.ShouldAllBe(line => !line.Contains("[]", StringComparison.Ordinal)
            || line.StartsWith("exit ", StringComparison.Ordinal));
    }

    /// <summary>
    /// One fixture's frames, flattened to the fields <c>DrawingReader</c> publishes today, in
    /// document order.
    /// </summary>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    /// <returns>One line per frame, sheet-qualified.</returns>
    private static IReadOnlyList<string> Frames(string fixture)
    {
        LayoutFixtureRunResult run = LayoutFixtureRun.Read(fixture);

        return
        [
            .. run.Workbook.Sheets.SelectMany(sheet => sheet.Drawings.Select(frame => string.Create(
                CultureInfo.InvariantCulture,
                $"{frame.Kind}|{frame.Name}|{frame.Hidden}|{frame.Anchor.Kind}|"
                    + $"{frame.Anchor.From?.Col1},{frame.Anchor.From?.Row1}|"
                    + $"{frame.Anchor.To?.Col1},{frame.Anchor.To?.Row1}|"
                    + $"{frame.Anchor.Position}|{frame.Anchor.Extent}|{sheet.Name}"))),
        ];
    }

    /// <summary>
    /// The report FS-03 §14's drawing pass records for one fixture, as
    /// <see cref="ReportShape"/>'s comparable projection.
    /// </summary>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    /// <returns>The projection.</returns>
    private static IReadOnlyList<string> DrawingReport(string fixture)
    {
        // Both passes, because FS-19 §11 splits them across two stages: `DrawingFrames.Report` runs
        // after MODEL and flags the kinds layer 7 does not draw, and the layer itself writes the
        // rest while it draws. A projection over one of them would miss the ids the other owns.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        var builder = new ReportBuilder(LayoutFixtureRun.ParseMessages);
        DrawingFrames.Report(LayoutFixtureRun.Read(fixture).Workbook, builder);

        return
        [
            .. ReportShape.Of(run.Report).Where(Drawing),
            .. ReportShape.Of(LayoutReport.Seal(builder)).Where(Drawing),
        ];
    }

    /// <summary>
    /// The rows a diagnose's frame grade writes for one fixture, as <see cref="ReportShape"/>'s
    /// comparable projection.
    /// </summary>
    /// <param name="fixture">The <c>LAY/name</c> id.</param>
    /// <returns>The projection.</returns>
    /// <remarks>
    /// The package is parsed again on every call, so the foreign arm reaches the reader as well as
    /// the grade rather than classifying a model the invariant arm already built.
    /// </remarks>
    private static IReadOnlyList<string> Graded(string fixture)
    {
        var builder = new ReportBuilder(LayoutStageMessages.Messages);
        WorkbookModel workbook = LayoutFixtureRun.Read(fixture).Workbook;
        var pictures = PictureInspection.Create(workbook.Media);
        foreach (Sheet sheet in workbook.Sheets)
        {
            DrawingLayer.Classify(sheet, pictures, builder);
        }

        return [.. ReportShape.Of(LayoutReport.Seal(builder)).Where(Drawing)];
    }

    /// <summary>
    /// Whether one projected line is about a drawing frame — one of FS-19's five registry rows, or
    /// one of its W4201–W4299 codes.
    /// </summary>
    /// <remarks>
    /// The layout report carries the sheet's own rows and FS-06's font ones beside these, and every
    /// one of them is another module's claim about culture. Narrowing here keeps this theory about
    /// what its name says while leaving those to the suites that own them.
    /// </remarks>
    private static bool Drawing(string line) =>
        line.StartsWith("W W42", StringComparison.Ordinal)
        || DrawingIds.Any(id => line.StartsWith($"F {id} ", StringComparison.Ordinal));

    /// <summary>FS-19's five registry rows.</summary>
    private static readonly string[] DrawingIds =
    [
        Features.F_LAY_Shape,
        Features.F_LAY_ShapeGeometryOther,
        Features.F_LAY_Textbox,
        Features.F_LAY_Connector,
        Features.F_LAY_GroupShape,
    ];

    /// <summary>Runs <paramref name="body"/> under a real named culture, then restores the previous one.</summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="culture">The culture name.</param>
    /// <param name="body">The work to do under it.</param>
    /// <returns>What the body produced.</returns>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Under InvariantGlobalization setting the culture does nothing at all, and a test that
            // then compares two identical runs passes forever. All three locales separate fractions
            // with a comma.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5", customMessage: culture);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
