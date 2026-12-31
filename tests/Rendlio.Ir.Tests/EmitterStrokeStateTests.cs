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
/// <b>What the type holds shrank when OPEN-5 resolved.</b> A <c>strokePath</c>'s cap and join are
/// the op's own now, so they are not constants at all; what is left here is the pair the
/// <c>line</c> op draws with — FS-08 §3.1 gives that op neither — plus the miter limit and the
/// dash phase, which §3.1 puts on no op and both back-ends therefore fix. The assertions below
/// are correspondingly split: the two <c>LineOp*</c> values are pinned to §3.1's
/// <c>strokePath</c> defaults, and the operands of the <c>strokePath</c> op are pinned in the suite of
/// the PDF emitter.
/// </para>
/// <para>
/// Sited here rather than in either emitter's suite for the same reason the type is:
/// <c>Rendlio.Render.Pdf</c> and <c>Rendlio.Render.Png</c> are siblings that cannot see each other,
/// so a test in one of them could only ever pin one side of the equality.
/// </para>
/// </remarks>
public sealed class EmitterStrokeStateTests
{
    [Fact]
    public void The_state_is_the_one_section_4_fixes_for_the_PDF_operators()
    {
        Assert.Equal(IrLineCap.Butt, EmitterStrokeState.LineOpCap);
        Assert.Equal(IrLineJoin.Miter, EmitterStrokeState.LineOpJoin);
        Assert.Equal(10.0, EmitterStrokeState.MiterLimit);
        Assert.Equal(0.0, EmitterStrokeState.DashPhase);

        // The `line` pair is FS-08 §3.1's own `strokePath` defaults, reached for the op §3.1 gives
        // no cap and no join. That is what makes them the neutral choice for it rather than a
        // preference, and it is why §4's Line row can write `0 J 0 j` without naming a rule of its
        // own. Read off a defaulted op rather than retyped, so a change to §3.1's defaults reddens
        // here instead of moving what `line` draws.
        IrStrokePathOp defaults = new([new IrPathSeg('M', [0.0, 0.0])], 0x000000FFu, 1.0);
        Assert.Equal(EmitterStrokeState.LineOpCap, defaults.Cap);
        Assert.Equal(EmitterStrokeState.LineOpJoin, defaults.Join);
    }

    [Fact]
    public void The_type_holds_no_cap_or_join_a_strokePath_could_be_drawn_with()
    {
        // The one way this change can rot: an emitter child reading a constant off this type for a
        // `strokePath` and drawing butt for an op that asked for round. OPEN-5 resolved that a
        // `strokePath` takes its own values, so the members are named for the single op that has
        // none — and this asserts the naming rather than trusting it, because `Cap`/`Join` were
        // exactly the names that would have let the mistake compile.
        string[] members =
        [
            .. typeof(EmitterStrokeState)
                .GetFields()
                .Select(static field => field.Name)
                .OrderBy(static name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(["DashPhase", "LineOpCap", "LineOpJoin", "MiterLimit"], members);
    }

    [Fact]
    public void The_state_lives_below_both_emitters()
    {
        Assert.Equal("Rendlio.Ir", typeof(EmitterStrokeState).Assembly.GetName().Name);
        Assert.Equal("Rendlio.Ir", typeof(EmitterStrokeState).Namespace);
    }

    [Fact]
    public void Every_pair_FS08_admits_is_drawable_and_none_of_them_is_this_types_business()
    {
        // What replaced the narrowing predicate. FS-08 §3.1 admits three caps and three joins;
        // OPEN-5 resolved that both back-ends draw the one the op carries, so there is no pair
        // this type turns into another and no pair either back-end refuses. The enums are counted
        // rather than listed because that is the thing that can grow: a fourth cap would give
        // §4's operand table a value it does not map and §11's switch an arm it does not have,
        // and both would still compile.
        Assert.Equal(3, Enum.GetValues<IrLineCap>().Length);
        Assert.Equal(3, Enum.GetValues<IrLineJoin>().Length);

        // The operands are not an FS-07 invention: the IR enums declare their values in ISO
        // 32000-1 §8.4.3.3's and §8.4.3.4's order, which is what makes the table a cast rather than
        // a choice, and is the fact §4's paragraph and OPEN-5 both rest on. Reordering either enum
        // would leave every row above still present and every operand wrong.
        Assert.Equal(0, (int)IrLineCap.Butt);
        Assert.Equal(1, (int)IrLineCap.Round);
        Assert.Equal(2, (int)IrLineCap.Square);
        Assert.Equal(0, (int)IrLineJoin.Miter);
        Assert.Equal(1, (int)IrLineJoin.Round);
        Assert.Equal(2, (int)IrLineJoin.Bevel);
    }

    private static string Text(string relativePath) => Encoding.UTF8.GetString(
        File.ReadAllBytes(Goldens.ResolveRepositoryPath(relativePath)));
}
