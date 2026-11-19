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
/// <c>strokePath</c> defaults, and the mapping the <c>strokePath</c> op now uses is pinned in
/// <c>Fs07CrossFrontTests</c> against §4's operand table.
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

        Assert.Contains("<cap> J <join> j 10 M", strokeRow, StringComparison.Ordinal);
        Assert.Contains("[d…] 0 d", strokeRow, StringComparison.Ordinal);

        // What the constants here stand for, after OPEN-5: the invariant half of that sequence.
        // The cap and the join are operands read off the op, so a row that respelled them as
        // constants again would be re-narrowing the stroke.
        Assert.DoesNotContain("0 J 0 j", strokeRow, StringComparison.Ordinal);
        Assert.Contains("miter limit 10 and dash phase 0 are fixed", strokeRow, StringComparison.Ordinal);

        // And §4's Line row is where the two `LineOp*` constants below are spent — the op FS-08
        // §3.1 gives neither, so the operands are literal there and nowhere else.
        string lineRow = Single(
            Lines(Fs07).Where(static line =>
                line.TrimStart().StartsWith("| Line |", StringComparison.Ordinal)
                && !line.Contains("canvas.DrawLine", StringComparison.Ordinal)),
            "FS-07 §4's Line row");

        Assert.Contains("`0 J 0 j`", lineRow, StringComparison.Ordinal);
    }

    [Fact]
    public void Section_11_still_requires_the_raster_state_to_be_this_state()
    {
        string strokeRow = Single(
            Lines(Fs07).Where(static line =>
                line.TrimStart().StartsWith("| StrokePath |", StringComparison.Ordinal)
                && line.Contains("SKStrokeCap", StringComparison.Ordinal)),
            "FS-07 §11's StrokePath row");

        Assert.Contains("`SKStrokeCap` from the op's `cap`", strokeRow, StringComparison.Ordinal);
        Assert.Contains("`SKStrokeJoin` from the op's `join`", strokeRow, StringComparison.Ordinal);
        Assert.Contains("StrokeMiter=10", strokeRow, StringComparison.Ordinal);
        Assert.Contains("SKPathEffect.CreateDash(dash, 0)", strokeRow, StringComparison.Ordinal);

        // The clause that makes one shared constant the right shape for this rather than two
        // independently correct copies — and, since OPEN-5, the clause that binds the per-op half
        // as well: the two back-ends have to agree on the mapping, not only on the constants.
        Assert.Contains(
            "constants must equal §4's PDF stroke state",
            strokeRow,
            StringComparison.Ordinal);
        Assert.Contains("so must the cap/join mapping", strokeRow, StringComparison.Ordinal);

        // §11's Line row spends the same two constants §4's does, spelled in Skia's vocabulary.
        string lineRow = Single(
            Lines(Fs07).Where(static line =>
                line.TrimStart().StartsWith("| Line |", StringComparison.Ordinal)
                && line.Contains("canvas.DrawLine", StringComparison.Ordinal)),
            "FS-07 §11's Line row");

        Assert.Contains("SKStrokeCap.Butt", lineRow, StringComparison.Ordinal);
        Assert.Contains("SKStrokeJoin.Miter", lineRow, StringComparison.Ordinal);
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

        // §4's operand table is the mapping both back-ends read, so every value has a row in it.
        // Nine pairs, six values, six rows — and the table is where a fourth cap would be missing.
        string section = Section(Fs07, "## 4.");
        foreach (string row in new[]
        {
            "| `cap: \"butt\"` | `0 J` | `SKStrokeCap.Butt` |",
            "| `cap: \"round\"` | `1 J` | `SKStrokeCap.Round` |",
            "| `cap: \"square\"` | `2 J` | `SKStrokeCap.Square` |",
            "| `join: \"miter\"` | `0 j` | `SKStrokeJoin.Miter` |",
            "| `join: \"round\"` | `1 j` | `SKStrokeJoin.Round` |",
            "| `join: \"bevel\"` | `2 j` | `SKStrokeJoin.Bevel` |",
        })
        {
            Assert.Contains(row, section, StringComparison.Ordinal);
        }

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

    [Fact]
    public void The_narrowing_is_gone_and_so_is_everything_it_owed()
    {
        // FS-07 OPEN-5 (RE-764) is resolved, and this is the half of the resolution that is an
        // absence: no feature row, no W7xxx code, no report entry, because there is no longer a
        // deviation to report. An absence is what rots quietly — a later child could allocate the
        // row §4's earlier draft asked for and wire an entry nothing narrows — so it is asserted.
        string document = Text(Fs07);

        Assert.Contains("| OPEN-5 |", document, StringComparison.Ordinal);
        Assert.Contains(
            "**Resolved: the emitters honour all six.**",
            document,
            StringComparison.Ordinal);

        // No W7xxx row is about a cap or a join. This used to read "the table stops at W7003", and
        // that was a tripwire on a NUMBER rather than on the narrowing — it fired the moment §7 row
        // 5 allocated W7004 for a CFF-flavoured subset (RE-691, FS-07 OPEN-19), which has nothing to
        // do with strokes. Re-aimed at the subject: whatever the table grows to, no row of it may be
        // about the six values §4 now honours, because a code allocated for one is the narrowing
        // coming back in through the report.
        string codes = Section(Fs07, "## Warning codes");
        foreach (string allocated in new[] { "| W7001 |", "| W7002 |", "| W7003 |" })
        {
            Assert.Contains(allocated, codes, StringComparison.Ordinal);
        }

        //
        // Whole words, not substrings: "cap" inside "escape" is not a stroke cap, and a needle that
        // said it was would red a future row for a reason that has nothing to do with this one.
        foreach (string row in codes.Split('\n').Where(line => line.StartsWith("| W7", StringComparison.Ordinal)))
        {
            string[] words = Words(row);
            foreach (string stroke in new[] { "cap", "caps", "join", "joins", "miter", "bevel", "butt", "square" })
            {
                Assert.DoesNotContain(stroke, words, StringComparer.OrdinalIgnoreCase);
            }
        }

        // And W7004, the one row that has been allocated since, is §7 row 5's — named here so that
        // renumbering it onto a stroke deviation is an edit a reader of this test would see.
        Assert.Contains(
            codes.Split('\n').Where(line => line.StartsWith("| W7004 |", StringComparison.Ordinal)),
            row => row.Contains(".notdef", StringComparison.Ordinal));

        // The other unallocated half: FS-09 §2 requires an entry to carry a feature `id`, and no
        // stroke-cap row was ever registered. Asserted from the registry itself, because a child
        // could add one there without touching FS-07 at all — and a feature row that exists is an
        // invitation to raise the entry it was meant for.
        string features = Text("spec/features.yaml");
        foreach (string coinage in new[] { "stroke-cap", "stroke-join", "line-cap", "line-join" })
        {
            Assert.DoesNotContain(coinage, features, StringComparison.OrdinalIgnoreCase);
        }

        // And §4 no longer prescribes the entry: the paragraph that did is the one OPEN-5 removed,
        // and it named the FS-09 §6 rule its `detail` had to satisfy.
        string section = Section(Fs07, "## 4.");
        Assert.Contains("none of the six is approximated", section, StringComparison.Ordinal);
        Assert.DoesNotContain("The narrowing is **reported**", section, StringComparison.Ordinal);
    }

    /// <summary>
    /// A line's runs of ASCII letters — the words the stroke vocabulary is looked for among, so
    /// that "cap" is matched as a word and not as the middle of "escape".
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The words.</returns>
    private static string[] Words(string line)
    {
        List<string> words = [];
        var word = new StringBuilder();

        foreach (char character in line + " ")
        {
            if (char.IsAsciiLetter(character))
            {
                word.Append(character);
                continue;
            }

            if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        return [.. words];
    }

    /// <summary>One <c>##</c>-level section of a document, heading included.</summary>
    /// <param name="relativePath">The document.</param>
    /// <param name="heading">The heading the section starts with, e.g. <c>## 4.</c>.</param>
    /// <returns>The section's text.</returns>
    private static string Section(string relativePath, string heading)
    {
        string[] lines = Lines(relativePath);
        int start = Array.FindIndex(lines, line => line.StartsWith(heading, StringComparison.Ordinal));
        Assert.True(start >= 0, $"{relativePath} has no heading starting '{heading}'.");

        int end = Array.FindIndex(lines, start + 1, line => line.StartsWith("## ", StringComparison.Ordinal));
        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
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
