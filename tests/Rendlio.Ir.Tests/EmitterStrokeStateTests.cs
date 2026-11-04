using System.Text;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="EmitterStrokeState"/> against the two FS-07 sections it exists to keep in agreement:
/// §4's PDF stroke operators and §11's raster paint.
/// </summary>
/// <remarks>
/// <para>
/// §11's <c>StrokePath</c> row states the binding in prose — its "constants must equal §4's PDF
/// stroke state" — and prose is what a back-end drifts out of silently. The type turns that into one
/// set of values both back-ends read. These tests are the other half: that the values are the ones
/// the two sections print, so the shared constant cannot drift away from the spec it shares.
/// </para>
/// <para>
/// Sited here rather than in either emitter's suite for the same reason the type is:
/// <c>Rendlio.Render.Pdf</c> and <c>Rendlio.Render.Png</c> are siblings that cannot see each other,
/// so a test in one of them could only ever pin one side of the equality.
/// </para>
/// </remarks>
public sealed class EmitterStrokeStateTests
{
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>Every cap/join pair FS-08 §3.1 admits, and whether FS-07 §4/§11 narrow it away.</summary>
    public static TheoryData<IrLineCap, IrLineJoin, bool> Pairs
    {
        get
        {
            TheoryData<IrLineCap, IrLineJoin, bool> pairs = [];
            foreach (IrLineCap cap in Enum.GetValues<IrLineCap>())
            {
                foreach (IrLineJoin join in Enum.GetValues<IrLineJoin>())
                {
                    pairs.Add(cap, join, cap != IrLineCap.Butt || join != IrLineJoin.Miter);
                }
            }

            return pairs;
        }
    }

    [Fact]
    public void The_state_is_the_one_section_4_fixes_for_the_PDF_operators()
    {
        Assert.Equal(IrLineCap.Butt, EmitterStrokeState.Cap);
        Assert.Equal(IrLineJoin.Miter, EmitterStrokeState.Join);
        Assert.Equal(10.0, EmitterStrokeState.MiterLimit);
        Assert.Equal(0.0, EmitterStrokeState.DashPhase);

        // The values are FS-08 §3.1's own defaults for the op, which is what makes "narrowed" mean
        // "the producer asked for something other than the default" rather than an arbitrary pick.
        IrStrokePathOp defaults = new([new IrPathSeg('M', [0.0, 0.0])], 0x000000FFu, 1.0);
        Assert.Equal(EmitterStrokeState.Cap, defaults.Cap);
        Assert.Equal(EmitterStrokeState.Join, defaults.Join);
    }

    [Fact]
    public void Section_4_still_spells_the_operators_these_constants_stand_for()
    {
        // `0 J 0 j 10 M` is the PDF line-cap, line-join and miter-limit operator sequence, and the
        // `[d…] 0 d` before it carries the dash phase. If §4 respelled any of them, the constants
        // above would be standing for a rule that had moved.
        // Both §4 and §11 have a `| StrokePath |` row; the raster one is told apart by its vocabulary
        // rather than by position, so a section moved in the file does not move the assertion.
        string strokeRow = Single(
            Lines(Fs07).Where(static line =>
                line.TrimStart().StartsWith("| StrokePath |", StringComparison.Ordinal)
                && !line.Contains("SKStrokeCap", StringComparison.Ordinal)),
            "FS-07 §4's StrokePath row");

        Assert.Contains("0 J 0 j 10 M", strokeRow, StringComparison.Ordinal);
        Assert.Contains("[d…] 0 d", strokeRow, StringComparison.Ordinal);
        Assert.Contains("butt caps, miter joins, miter limit 10", strokeRow, StringComparison.Ordinal);
    }

    [Fact]
    public void Section_11_still_requires_the_raster_state_to_be_this_state()
    {
        string strokeRow = Single(
            Lines(Fs07).Where(static line =>
                line.TrimStart().StartsWith("| StrokePath |", StringComparison.Ordinal)
                && line.Contains("SKStrokeCap", StringComparison.Ordinal)),
            "FS-07 §11's StrokePath row");

        Assert.Contains("SKStrokeCap.Butt", strokeRow, StringComparison.Ordinal);
        Assert.Contains("SKStrokeJoin.Miter", strokeRow, StringComparison.Ordinal);
        Assert.Contains("StrokeMiter=10", strokeRow, StringComparison.Ordinal);
        Assert.Contains("SKPathEffect.CreateDash(dash, 0)", strokeRow, StringComparison.Ordinal);

        // The clause that makes one shared constant the right shape for this rather than two
        // independently correct copies.
        Assert.Contains(
            "constants must equal §4's PDF stroke state",
            strokeRow,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_home_below_both_emitters_is_the_one_section_4_settles()
    {
        // The type is FS-07 policy in an FS-08 assembly, and that is deliberate: FS-07 §4 reaches the
        // same conclusion for GlyphPlacement and states the reasoning, including the review note this
        // type inherits. Pinned so the siting cannot be read as incidental, and so a change of mind
        // in §4 reddens here rather than leaving an orphaned helper in a leaf library.
        string document = Text(Fs07);

        Assert.Contains("**Where `GlyphPlacement` lives: `Rendlio.Ir`.**", document, StringComparison.Ordinal);
        Assert.Contains(
            "siblings at stage 7 that must not reference each other",
            document,
            StringComparison.Ordinal);
        Assert.Contains(
            "a non-serialized static helper is outside the FS-08 §2 rule 4 freeze",
            document,
            StringComparison.Ordinal);

        Assert.Equal("Rendlio.Ir", typeof(EmitterStrokeState).Assembly.GetName().Name);
        Assert.Equal("Rendlio.Ir", typeof(EmitterStrokeState).Namespace);
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Narrows_is_true_for_every_pair_but_the_one_the_state_draws(
        IrLineCap cap,
        IrLineJoin join,
        bool expected)
    {
        Assert.Equal(expected, EmitterStrokeState.Narrows(cap, join));
    }

    [Fact]
    public void Narrows_covers_the_nine_pairs_FS08_admits_and_narrows_eight_of_them()
    {
        // The theory above is generated from the enums, so this is the assertion that the enums are
        // still the three-by-three FS-08 §3.1 admits: a fourth cap would silently add three rows to
        // the theory and nothing would say the narrowing had grown.
        Assert.Equal(3, Enum.GetValues<IrLineCap>().Length);
        Assert.Equal(3, Enum.GetValues<IrLineJoin>().Length);

        int narrowed = 0;
        foreach (IrLineCap cap in Enum.GetValues<IrLineCap>())
        {
            foreach (IrLineJoin join in Enum.GetValues<IrLineJoin>())
            {
                if (EmitterStrokeState.Narrows(cap, join))
                {
                    narrowed++;
                }
            }
        }

        Assert.Equal(8, narrowed);
    }

    [Fact]
    public void The_narrowing_is_still_the_documented_fallback_and_not_a_closed_decision()
    {
        // FS-07 OPEN-5 (RE-764) holds open whether the narrowing survives. While it does, this type
        // is the fallback in force; if the row is ever resolved the other way, both back-ends honour
        // all six values and this type's Narrows predicate loses its callers. Pinned so that the
        // constants are not mistaken for a settled rule.
        string document = Text(Fs07);

        Assert.Contains("| OPEN-5 |", document, StringComparison.Ordinal);
        Assert.Contains(
            "**Open, documented fallback in force:** the §4/§11 constants stand",
            document,
            StringComparison.Ordinal);
    }

    private static string Text(string relativePath) => Encoding.UTF8.GetString(
        File.ReadAllBytes(Goldens.ResolveRepositoryPath(relativePath)));

    private static string[] Lines(string relativePath) => Text(relativePath).Split('\n');

    private static string Single(IEnumerable<string> candidates, string what)
    {
        string[] found = [.. candidates];
        Assert.True(found.Length == 1, $"expected exactly one {what}, found {found.Length}.");
        return found[0];
    }
}
