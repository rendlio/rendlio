using System.Text.Json.Nodes;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 OPEN-19: what §7 row 5 does when the run's embedded subset is CFF-flavoured and carries no
/// <c>glyf</c> record to draw gid 0 from.
/// </summary>
/// <remarks>
/// <para>
/// <b>The case is reachable from a supported input, which is why it is a fallback and not a
/// refusal.</b> FS-06 §1 admits a user's own face through <c>--fonts-dir</c>; FS-06 §6 step 7 emits
/// gid 0 in the run's <em>own</em> resolved font rather than swapping to the last-resort one; FS-06
/// §11 copies a <c>CFF </c> table into the subset whole. So an <c>.otf</c>, one uncovered character
/// and <see cref="PdfProfile.PdfA2b"/> put a glyph in front of this front that it has no geometry
/// for — and FS-00 §10 says the engine reports what it cannot render and never throws for content.
/// The same document renders through the PNG back-end (which falls back to the platform scaler,
/// FS-07 §11) and under <see cref="PdfProfile.Pdf17"/>.
/// </para>
/// <para>
/// <b>What the fallback keeps and what it gives up.</b> ISO 19005-2 §6.2.11.8 forbids the
/// <em>reference</em>, and no reference is written on this branch either — so the document is still
/// conformant, which is the half a validator can see. What is given up is the ink: nothing is drawn
/// where the placeholder would have been. That is a deviation from faithful rendering, FS-00 §3 R2
/// makes it a report entry, and W7004 plus an <c>unsupported</c> <c>F-PDF-a2b</c> occurrence is that
/// entry.
/// </para>
/// <para>
/// The font here is <see cref="SyntheticSubset.Cff"/> rather than a vendored <c>.otf</c>: no
/// bundled face is CFF-flavoured, and adding one is an ADR-016 licence decision this rule does not
/// need. What the bytes have to be right about is the table directory — an <c>OTTO</c> face with
/// <c>head</c>, <c>maxp</c> and <c>CFF </c>, and no <c>glyf</c>/<c>loca</c> pair — and they are.
/// </para>
/// </remarks>
public sealed class Fs07NotdefFallbackTests
{
    private const double PageHeight = 100.0;

    private const uint Black = 0x000000FFu;

    /// <summary>The em the advances below are measured in, so a <c>/W</c> value is the advance.</summary>
    private const ushort UnitsPerEm = 1000;

    /// <summary>The run's size, at which gid 1's 500-unit advance is exactly 5 pt.</summary>
    private const double SizePt = 10.0;

    private static readonly IrFont Otf = new(0, "SyntheticCff", 400, false, new string('c', 64));

    /// <summary>
    /// A handoff whose subset is CFF-flavoured: gid 0 retained as FS-06 §11.1 always retains it,
    /// and two ordinary glyphs either side of it.
    /// </summary>
    private static readonly PdfEmbeddedFont Font = new(
        Otf,
        SyntheticSubset.Cff(),
        "ABCDEF",
        [0, 1, 2],
        new SortedDictionary<ushort, string> { [0] = "⌘", [1] = "a", [2] = "b" },
        new Dictionary<ushort, ushort> { [0] = 500, [1] = 500, [2] = 600 },
        UnitsPerEm,
        glyphCount: 8,
        SyntheticStyle.None);

    [Fact]
    public void A_missing_glyph_in_a_CFF_font_is_omitted_rather_than_crashing_the_page()
    {
        // The whole finding in one assertion: this used to throw NotSupportedException, which
        // OutputProtocol classifies as an internal error and the user reads as exit 5 — the engine
        // telling them it has a bug, for an input it supports. It now emits a page.
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);

        writer.TextRun(MiddleRun(), Font, PdfProfile.PdfA2b);

        Assert.Equal(1, writer.NotdefOutlinesUnavailable);
        Assert.Equal(0, writer.NotdefPlaceholders);
    }

    [Fact]
    public void The_omitted_glyph_is_still_not_referenced_and_nothing_is_filled_in_its_place()
    {
        // Both halves of the fallback, read off the operator text. The forbidding half holds — ISO
        // 19005-2 §6.2.11.8 is about the reference and there is none — and the drawing half does
        // not, which is exactly what the report entry is for. `f` is FS-07 §4's fill operator; the
        // run draws no path of its own, so any `f` here would be a placeholder.
        //
        // The codes are parsed rather than searched for, because a `0000` substring is in every one
        // of these streams already: FS-07 §4's fill-colour row writes black as
        // `0.0000 0.0000 0.0000 rg`. PdfStreams.GlyphCodes carries the argument.
        string[] lines = Lines(MiddleRun(), PdfProfile.PdfA2b);
        List<string> codes = PdfStreams.GlyphCodes(string.Join('\n', lines));

        Assert.Equal(["0001", "0002"], codes);
        Assert.DoesNotContain(lines, line => line.EndsWith(" f", StringComparison.Ordinal) || line == "f");
    }

    [Fact]
    public void The_glyph_after_an_omitted_one_still_lands_on_its_resolved_origin()
    {
        // The subtle failure the WI names, and it is the same one whether the placeholder is drawn
        // or omitted: a shown glyph moves a viewer's pen by the font's advance and a skipped glyph
        // moves it by nothing, so the stretch after the gap has to open with its own Tm at an
        // absolute origin. gid 1 is 5 pt wide and gid 0 is 5 pt wide, so gid 2 sits at x = 10 + 5 +
        // 5 = 20 — the origin GlyphPlacement.Resolve computes, which is the number the raster
        // back-end draws at too.
        IrTextOp run = MiddleRun();
        string[] lines = Lines(run, PdfProfile.PdfA2b);

        GlyphOrigin[] origins = GlyphPlacement.Resolve(run);
        Assert.Equal(20.0, origins[2].XPt);

        Assert.Equal(
            ["BT", "/F0 10 Tf", "0.0000 0.0000 0.0000 rg", "1 0 0 -1 10 20 Tm", "[<0001>] TJ", "ET"],
            lines[..6]);
        Assert.Equal(["BT", "/F0 10 Tf", "0.0000 0.0000 0.0000 rg", "1 0 0 -1 20 20 Tm", "[<0002>] TJ", "ET"], lines[6..]);
    }

    [Fact]
    public void Under_Pdf17_the_same_run_shows_gid_0_and_counts_nothing()
    {
        // Row 5 is conditioned on the profile and on nothing else, so the CFF fallback is too: a
        // 1.7 document references .notdef like any other glyph, reads no outline table at all, and
        // raises neither W7002 nor W7004.
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);
        writer.TextRun(MiddleRun(), Font, PdfProfile.Pdf17);

        Assert.Contains(
            "[<000100000002>] TJ",
            writer.ToStreamText().Split('\n'),
            StringComparer.Ordinal);

        Assert.Equal(0, writer.NotdefOutlinesUnavailable);
        Assert.Equal(0, writer.NotdefPlaceholders);
    }

    [Fact]
    public void W7004_carries_the_count_and_an_unsupported_occurrence_of_the_profile_feature()
    {
        CompatibilityReport report = Record(placeholders: 0, outlinesUnavailable: 3);

        ReportWarning warning = Assert.Single(report.Warnings);
        Assert.Equal(PdfWarnings.NotdefOutlineUnavailable, warning.Code);

        // `warn`, not `info`: W7002 is info because the page still carries the ink, and this one is
        // the case where it does not.
        Assert.Equal(WarningSeverity.Warn, warning.Severity);
        Assert.Equal(PdfWarnings.Messages.Format(PdfWarnings.NotdefOutlineUnavailable, [3]), warning.Message);

        FeatureEntry entry = Assert.Single(report.Features);
        Assert.Equal(Features.F_PDF_A2b, entry.Id);
        Assert.Equal(FeatureStatus.Unsupported, entry.Status);
        Assert.NotNull(entry.Detail);
        Assert.Contains("OPEN-19", entry.Detail, StringComparison.Ordinal);

        ReportLocation location = Assert.Single(entry.Locations);
        Assert.Null(location.Sheet);
        Assert.Null(location.Ref);
        Assert.Equal(PdfNotdefPlaceholders.OutputObjectId, location.ObjectId);
    }

    [Fact]
    public void A_document_that_both_drew_and_omitted_placeholders_records_both()
    {
        // Two fonts on one page is all it takes, and the two counts are disjoint rather than one
        // being a subset of the other — so a reader is told how many glyphs kept row 5's promise
        // and how many did not, instead of one number that means neither.
        CompatibilityReport report = Record(placeholders: 2, outlinesUnavailable: 1);

        Assert.Equal(
            [PdfWarnings.NotdefSubstituted, PdfWarnings.NotdefOutlineUnavailable],
            report.Warnings.Select(warning => warning.Code).Order(StringComparer.Ordinal));

        Assert.Equal(
            [FeatureStatus.Rendered, FeatureStatus.Unsupported],
            report.Features
                .Where(entry => string.Equals(entry.Id, Features.F_PDF_A2b, StringComparison.Ordinal))
                .Select(entry => entry.Status)
                .Order());
    }

    [Fact]
    public void Neither_count_raises_anything_when_both_are_zero()
    {
        // The Pdf17 shape, and the PdfA2b document that simply had no missing glyph: Record says
        // nothing at all rather than filing a zero.
        CompatibilityReport report = Record(placeholders: 0, outlinesUnavailable: 0);

        Assert.Empty(report.Warnings);
        Assert.Empty(report.Features);
    }

    [Fact]
    public void A_negative_count_is_refused_by_name()
    {
        var report = new ReportBuilder(PdfWarnings.Messages);

        Assert.Equal(
            "placeholders",
            Assert.Throws<ArgumentOutOfRangeException>(() => PdfNotdefPlaceholders.Record(-1, 0, report)).ParamName);
        Assert.Equal(
            "outlinesUnavailable",
            Assert.Throws<ArgumentOutOfRangeException>(() => PdfNotdefPlaceholders.Record(0, -1, report)).ParamName);
        Assert.Equal(
            "report",
            Assert.Throws<ArgumentNullException>(() => PdfNotdefPlaceholders.Record(1, 1, null!)).ParamName);
    }

    /// <summary>
    /// A run of three glyphs whose middle one is gid 0 — the case that separates a fallback which
    /// keeps the rest of the run in place from one that shifts it.
    /// </summary>
    /// <returns>The run.</returns>
    private static IrTextOp MiddleRun() =>
        new(
            0,
            SizePt,
            Black,
            10.0,
            20.0,
            IrTextDirection.Ltr,
            "a⌘b",
            [new IrGlyph(1, 5.0, 0.0, 0.0), new IrGlyph(0, 5.0, 0.0, 0.0), new IrGlyph(2, 6.0, 0.0, 0.0)]);

    /// <summary>The operator text of one run, without the §3 flip prefix.</summary>
    /// <param name="run">The run.</param>
    /// <param name="profile">The profile — row 5's condition.</param>
    /// <returns>The lines.</returns>
    private static string[] Lines(IrTextOp run, PdfProfile profile)
    {
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);
        writer.TextRun(run, Font, profile);
        return writer.ToStreamText().TrimEnd('\n').Split('\n')[1..];
    }

    /// <summary>One document's two counts, through <see cref="PdfNotdefPlaceholders.Record"/>.</summary>
    /// <param name="placeholders">Glyphs drawn as placeholders.</param>
    /// <param name="outlinesUnavailable">Glyphs omitted for want of a <c>glyf</c> outline.</param>
    /// <returns>The sealed report.</returns>
    private static CompatibilityReport Record(int placeholders, int outlinesUnavailable)
    {
        var builder = new ReportBuilder(PdfWarnings.Messages);
        PdfNotdefPlaceholders.Record(placeholders, outlinesUnavailable, builder);

        return builder.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            new JsonObject(),
            ReportMode.Diagnose,
            PageCount: 1,
            FormulaReport.None,
            Timings.Zero));
    }
}
