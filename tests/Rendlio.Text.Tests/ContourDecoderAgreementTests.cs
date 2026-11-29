using System.Globalization;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// The tree's two <c>glyf</c> contour decoders, held to each other over every glyph of every
/// vendored face.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this suite exists.</b> FS-06 §11.6's rule is that no font table is parsed twice by code
/// free to disagree about it, and a <c>glyf</c> record's contours are decoded twice: by §13's
/// decoder (<see cref="SfntGlyphSource"/>'s points and <see cref="GlyphOutlineSource"/>'s walk,
/// for FS-03 §8.6 step 5's producer-side flattening of a rotated run), and by
/// <see cref="SfntGlyphOutlines"/> in <c>Rendlio.Ir</c>, the leaf both emitters draw from (FS-07
/// §11's raster glyphs and FS-07 §7 row 5's PDF placeholder). The two are separately written and
/// neither delegates to the other. Nothing else in the tree crosses them:
/// <c>SharedOutlineReaderTests</c> compares two <em>sinks</em> over one walk, and
/// <see cref="GlyphOutlineTests"/> exercises §13's decoder alone. So the harm §11.6 names — "two
/// implementations of one binary format are each self-consistent while contradicting each other
/// about a face both fronts have to agree on" — had nothing watching for it. This suite is that
/// watch, and it stands until FS-06 OPEN-19's fold leaves one decoder.
/// </para>
/// <para>
/// <b>This assembly is the only one that can take the comparison.</b> <c>Rendlio.Text</c>
/// references <c>Rendlio.Ir</c>, so both decoders are visible here; neither emitter may reference
/// <c>Rendlio.Text</c> (FS-07 §1, FS-00 §3 R1), so neither could host it.
/// </para>
/// <para>
/// <b>Agreement is asserted in two parts, because the two parts are true to different strengths.</b>
/// A path's <em>spelling</em> — how many segments, which command each is, how many arguments it
/// carries — matches exactly, and has to: a different spelling of one outline is the divergence
/// this suite exists to catch, and FS-07 §11 makes it reach pixels, since Skia picks its
/// anti-aliaser by a path's point count. Every <em>endpoint</em> coordinate is bit-identical too,
/// because both decoders compute <c>units × sizePt / unitsPerEm</c> over the same operands in the
/// same order. A cubic's two <b>control points</b> are not, because the two raise TrueType's
/// quadratic at different stages — §13's in design units before the scale,
/// <see cref="SfntGlyphOutlines"/>'s in points after it — so <c>C1 = P0 + ⅔(P1 − P0)</c> is
/// evaluated over different operands and rounds differently in the last bits.
/// </para>
/// <para>
/// <b>The control-point bound is measured, and the headroom either side of it is what makes it
/// worth asserting.</b> Across all the bundled faces at <see cref="SweepSizePt"/> — every glyph —
/// the widest parting is <b>1.7763568394002505e-15 pt</b>. It was measured over the eight faces
/// FS-06 §2 bundled at the time (RE-691, some 2.2 million coordinates) and the sweep now covers the
/// twenty-six ADR-018 left behind it, which is three times the glyphs and the same bound. The smallest
/// error that could mean anything is one design unit, <c>12 / 2048</c> = 5.9e-3 pt on a Carlito
/// face, and FS-08 §6 quantises the IR to 1e-4 pt. <see cref="ControlPointBoundPt"/> sits three
/// orders above the measured noise and nine below the smallest real error, so it admits the
/// rounding and can admit nothing else.
/// </para>
/// <para>
/// <b>Coordinates are compared by value, which is deliberate.</b> §13's decoder folds a negative
/// zero to positive (<c>GlyphOutlineSource.Canonical</c>) and the shared reader does not, so the
/// two spell a zero coordinate's sign differently. FS-08 §6's serializer writes <c>0</c> for a
/// rounded zero of either sign, so that cannot reach the bytes, and <c>==</c> holds <c>-0.0</c>
/// equal to <c>0.0</c> — the comparison that matches what the IR means by the number.
/// </para>
/// </remarks>
public sealed class ContourDecoderAgreementTests
{
    private const string FontResourcePrefix = "Rendlio.Text.Assets.Fonts.";

    /// <summary>
    /// The size the sweep outlines at. 12 pt over Carlito's 2048-unit em is not a terminating
    /// fraction, so the comparison is a statement about binary64 agreement rather than about
    /// integers surviving a multiply.
    /// </summary>
    private const double SweepSizePt = 12.0;

    /// <summary>
    /// How far apart the two decoders' cubic control points may land, in points, at
    /// <see cref="SweepSizePt"/>. Derived in the class remarks: three orders above the measured
    /// worst and nine below one design unit.
    /// </summary>
    private const double ControlPointBoundPt = 1e-12;

    /// <summary>
    /// A cubic's argument list is <c>[c1x, c1y, c2x, c2y, x, y]</c>: the first four are the raised
    /// control points and the last two the on-curve endpoint. The split matters because only the
    /// control points are computed differently by the two decoders.
    /// </summary>
    private const int CubicControlArgs = 4;

    [Theory]
    [MemberData(nameof(GlyphOutlineTests.VendoredFaces), MemberType = typeof(GlyphOutlineTests))]
    public void The_two_contour_decoders_draw_one_geometry_for_every_glyph_of_a_vendored_face(
        string file)
    {
        BundledFontFace face = BundledFonts.Faces.Single(
            candidate => candidate.ResourceName == FontResourcePrefix + file);
        byte[] bytes = face.ReadBytes();

        GlyphOutlineSource.TryOpen(Resolved(face, bytes), out GlyphOutlineSource? section13)
            .ShouldBeTrue($"'{file}' carries TrueType outlines.");
        SfntGlyphOutlines.TryRead(bytes, $"'{file}', a vendored face.", out SfntGlyphOutlines? shared)
            .ShouldBeTrue($"'{file}' carries TrueType outlines.");

        section13!.GlyphCount.ShouldBe(
            shared!.GlyphCount, "the two decoders read one face's maxp.numGlyphs.");
        section13.UnitsPerEm.ShouldBe(
            shared.UnitsPerEm, "the two decoders read one face's head.unitsPerEm.");

        StringBuilder spelling = new();
        StringBuilder endpoints = new();
        StringBuilder controls = new();
        double worstPt = 0.0;
        int drawn = 0;
        int endpointArgs = 0;
        int controlArgs = 0;

        for (ushort gid = 0; gid < section13.GlyphCount; gid++)
        {
            IReadOnlyList<IrPathSeg> mine = section13.Outline(gid, SweepSizePt);

            // The shared reader answers null for a glyph that draws nothing where §13 answers an
            // empty list. The two are one answer; the difference is the sink's contract rather than
            // the decode's, and FS-06 §13 rule 6 states why this front spells it the second way.
            IReadOnlyList<IrPathSeg> theirs = shared.Outline(gid, SweepSizePt) ?? [];

            if (mine.Count != theirs.Count)
            {
                spelling.Append(CultureInfo.InvariantCulture, $"gid {gid}: {mine.Count} vs {theirs.Count} segments; ");
                continue;
            }

            if (mine.Count > 0)
            {
                drawn++;
            }

            for (int i = 0; i < mine.Count; i++)
            {
                (char cmd, double[] a) = (mine[i].Cmd, mine[i].Args);
                (char otherCmd, double[] b) = (theirs[i].Cmd, theirs[i].Args);

                if (cmd != otherCmd || a.Length != b.Length)
                {
                    spelling.Append(CultureInfo.InvariantCulture, $"gid {gid} seg {i}: '{cmd}'/{a.Length} vs '{otherCmd}'/{b.Length}; ");
                    continue;
                }

                for (int arg = 0; arg < a.Length; arg++)
                {
                    if (cmd == 'C' && arg < CubicControlArgs)
                    {
                        controlArgs++;
                        double parting = Math.Abs(a[arg] - b[arg]);
                        worstPt = Math.Max(worstPt, parting);
                        if (!(parting <= ControlPointBoundPt))
                        {
                            controls.Append(CultureInfo.InvariantCulture, $"gid {gid} seg {i} arg {arg}: {R(a[arg])} vs {R(b[arg])}; ");
                        }
                    }
                    else
                    {
                        endpointArgs++;
                        if (a[arg] != b[arg])
                        {
                            endpoints.Append(CultureInfo.InvariantCulture, $"gid {gid} seg {i} arg {arg}: {R(a[arg])} vs {R(b[arg])}; ");
                        }
                    }
                }
            }
        }

        Cap(spelling).ShouldBeEmpty(
            $"'{file}': the two decoders spell an outline differently. That is a geometry "
            + "difference rather than a rounding one, and FS-07 §11 makes it reach pixels "
            + "(FS-06 §11.6, OPEN-19).");

        Cap(endpoints).ShouldBeEmpty(
            $"'{file}': an endpoint coordinate differs between the two decoders. Endpoints are "
            + "'units × sizePt / unitsPerEm' on both sides and so are bit-identical; only a "
            + "cubic's control points may part (FS-06 OPEN-19).");

        Cap(controls).ShouldBeEmpty(
            $"'{file}': a cubic control point parts by more than {ControlPointBoundPt} pt — worst "
            + $"{R(worstPt)}. The quadratic raise is an exact identity on both sides, so the only "
            + "admitted parting is the rounding of the stage it is evaluated at (FS-06 OPEN-19).");

        // Non-vacuity: a face that opened but yielded nothing would satisfy all three sweeps.
        drawn.ShouldBeGreaterThan(0, $"'{file}': no glyph drew ink, so nothing was compared.");
        endpointArgs.ShouldBeGreaterThan(0, $"'{file}': no endpoint coordinate was compared.");
        controlArgs.ShouldBeGreaterThan(
            0,
            $"'{file}': no cubic was compared, so the raise — the one thing the two decoders do "
            + "differently — went unexercised.");
    }

    /// <summary>A round-trippable coordinate, for a failure message that can be checked by hand.</summary>
    /// <param name="value">The coordinate.</param>
    /// <returns>Its shortest round-trippable spelling.</returns>
    private static string R(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// A report, truncated. Every glyph of a face can fail at once and the whole list would bury
    /// the assertion's own sentence; the first few name the defect just as well.
    /// </summary>
    /// <param name="report">The accumulated differences.</param>
    /// <returns>The report, bounded.</returns>
    private static string Cap(StringBuilder report) =>
        report.Length <= 400 ? report.ToString() : report.ToString(0, 400) + "…";

    /// <summary>A resolved font over one vendored face's bytes.</summary>
    /// <param name="face">The bundled face.</param>
    /// <param name="bytes">Its bytes, read once and handed to both decoders.</param>
    /// <returns>The resolved font.</returns>
    private static ResolvedFont Resolved(BundledFontFace face, byte[] bytes) =>
        new(
            IrFontId: 0,
            Requested: new FontKey(face.Family, face.Bold, face.Italic),
            UsedFamily: face.Family,
            UsedBold: face.Bold,
            UsedItalic: face.Italic,
            Source: FontSource.Bundled,
            SubstitutionReason: null,
            FontBytes: bytes,
            SourceSha256: face.Sha256,
            Synthetic: SyntheticStyle.None);
}
