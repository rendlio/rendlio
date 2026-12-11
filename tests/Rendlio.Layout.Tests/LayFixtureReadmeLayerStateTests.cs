using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// No <c>spec/fixtures/LAY/*/README.md</c> explains an empty layer by a child that has already
/// landed: neither in the retired sentence's three phrasings, whose subject was FS-03 §7's gridline
/// child and §9's border child, nor by naming a layer this engine already emits among the ones still
/// to come, nor by a painter nothing composes. All three children landed — RE-648, RE-625 and
/// RE-1162 phase 4a — and an empty gridline, border, content or drawing layer in a LAY golden is
/// now a fact about the workbook, not about the tree. A fourth census sits beside them for the
/// failure the other three are the wrong shape for: a claim about a <em>different</em> module's
/// composition, which a sibling's merge can falsify without anyone editing the sentence.
/// </summary>
/// <remarks>
/// <para><b>A wrong reason for a right emptiness, which is why nothing else can catch it.</b> The
/// fourteen LAY workbooks the retired sentence was written into declare no
/// <c>printOptions/@gridLines</c> and no styled cell edge, so their goldens hold no layer-2 and no
/// layer-5 op either way: the claim is false and the bytes beside it are right. No golden moves when
/// it is corrected and no other assertion in this assembly reads these files —
/// <see cref="CfFixtureReadmeCitationTests"/> reads CF's READMEs, and the <c>Fs03</c> censuses read
/// FS-03's own fixture table — so the sentence propagated by copy through fourteen READMEs over two
/// months with nothing to stop it. This is the stop.</para>
/// <para><b>Whitespace-normalised, because copies of both claims were line-wrapped.</b> A README's
/// prose wraps at column 100, so <c>children land</c> and <c>have not landed</c> straddle a newline
/// as often as not and a one-line <c>git grep</c> reports fewer sites than there are — it reported
/// fourteen of the sixteen, and it could not see <c>LAY/gridlines-print</c>'s <c>Layers</c> / <c>3,
/// 4, 6 and 7</c> at all. Two things cover that wrap here, and which is worth stating: the patterns'
/// own <c>\s+</c> spans a newline unaided, and the file is folded to single spaces before any of them
/// is applied. So the fold is not what makes a wrapped copy visible; it is what makes the excerpt
/// quoted in the failure one readable line, what lets a clause be cut at a boundary a wrap would
/// otherwise hide, and what keeps the census true of a wrap should a pattern ever be respelled with
/// the literal spaces a <c>git grep</c> uses. <see cref="Control"/> carries a real newline where the
/// sixteenth copy carried one, so whichever of the two is doing the work, the pair is asserted rather
/// than assumed.</para>
/// <para><b>The scope is the directory listing, not a list of names.</b> The next LAY fixture's
/// README will be written by copying an existing one — that is exactly how these sixteen came to
/// exist — so a census that had to be extended by hand for each new fixture would be extended by the
/// same author who copied the sentence. Every directory under <c>spec/fixtures/LAY</c> is read, and
/// a fixture added tomorrow is in scope the day its README is.</para>
/// <para><b>Two censuses of this kind, because a list of phrasings cannot see the subject</b> — and
/// a third, <see cref="No_LAY_fixture_README_explains_an_empty_layer_7_by_an_uncomposed_painter"/>,
/// for the one claim neither of them can reach, which names no layer as pending and so is invisible
/// to a subject reader as well. The three patterns
/// ban three spellings of the retired sentence; they do not ban the claim it makes. Two READMEs
/// outside the fourteen — <c>LAY/border-conflict</c> and <c>LAY/gridlines-print</c>, the two a
/// border- or gridline-minded author is likeliest to copy from — said the same thing about layers 2
/// and 6 in words none of the three reach, and were green here until RE-1025 corrected them:
/// <c>border-conflict</c>'s golden holds 153 <c>line</c> ops and no <c>text</c> op, and
/// <c>gridlines-print</c>'s holds 89 <c>text</c> ops under a paragraph that said the cell contents
/// did not appear. So the second Fact reads the subject rather than the wording: every clause that
/// puts a layer among the ones still to come has its layer numbers checked against the ones this
/// engine already emits. A README may still say which layers are unimplemented and why its golden
/// will be regenerated when they land — most of them do, for layers 3, 4 and 7, which genuinely are
/// their own children's — and that is precisely what a number check can allow and a phrasing list
/// never could. (That list was "layers 3, 4 and 7" while layer 7 was empty; RE-1163 wired it, and
/// what the paragraph says of layer 3 now holds of 7 as well.) <c>none of layers 2</c> is the FS-15 OPEN-5 spelling of the same claim, banned here
/// so it cannot come back through a fixture README; FS module prose is its own module census's
/// business and is not read from this assembly.</para>
/// <para><b>Why the number census is cut into clauses, and which layers it judges.</b> One sentence
/// can carry both lists: <c>LAY/titles-repeat</c> says layers 2 and 5 are implemented and layers 3, 4
/// and 7 are not, in a single sentence joined by a semicolon. A sentence-wide check would read that
/// implemented pair as pending and redden on prose that is true, so the text is cut at each semicolon
/// and at each sentence end before the numbers beside a still-to-come phrase are read. The layers
/// judged are <see cref="Emitted"/> — 1, 2, 3, 5, 6, 7 and 8, which <c>LayoutEngine</c>'s own
/// remarks name as the ones it emits; 4 is the empty one and is free to be called so.</para>
/// <para><b>And <see cref="Emitted"/> is pinned to the sentence it was transcribed from, because the
/// next layer it is wrong about is one the census would then stop reading.</b> A transcribed list
/// goes stale silently: when §12's CF-geometry or drawing child lands,
/// <c>LayoutEngine</c>'s remarks change and this file does not, and the second census keeps letting
/// every LAY README call that layer "still their own children's" long after it draws — the same
/// wrong reason for a right emptiness, one layer over, which is how the sixteen sentences this class
/// retires came to exist in the first place. So the third Fact reads the engine's own sentence and
/// asserts that every layer from 1 to 8 it does not name is one <see cref="Emitted"/> holds. It
/// reddens on the commit that lands the next layer, which is exactly when the READMEs have to be
/// re-read — and it did, on the one that landed §12's layer 3 (RE-657), which is where the list
/// below and every LAY README that had named layer 3 as pending moved together. No count is given
/// here on purpose: the set is whatever the census finds, and a number in this comment would be one
/// more transcription to go stale.</para>
/// </remarks>
public sealed partial class LayFixtureReadmeLayerStateTests
{
    /// <summary>
    /// FS-03 §12's layers this engine emits today, so that a LAY golden lacking one of them lacks it
    /// because its workbook declares nothing for it. <c>LayoutEngine</c>'s remarks name layer 1, the
    /// body layers 2, 3, 5, 6 and 7, and layer 8, and call 4 the only empty one.
    /// </summary>
    /// <remarks>
    /// <b>Layer 7 joined the list when RE-1163 wired §14's fourth bullet</b>, and "emitted" means
    /// exactly what it meant for layers 2, 3, 5 and 6: the engine has a layer that draws, so an
    /// empty layer 7 in a golden is a fact about the workbook — or about which kinds the frames on
    /// it are — rather than about a child the tree still owes. A LAY README may still say that its
    /// own golden holds no <em>picture</em>, because layer 7's picture arm (RE-1248) draws only a
    /// payload the media table admitted and a layout-suite run fills none, and that its own golden
    /// holds no <em>chart</em>, because this assembly lays every golden out with none composed. What
    /// it may no longer say is that no <em>shape</em>, connector or group is painted — RE-1162 phase
    /// 4a composes that painter on every run — nor that a <em>product</em> run paints no chart or no
    /// picture, which RE-1244 and RE-1248 made false (<see cref="No_LAY_fixture_README_claims_the_conversion_composes_no_chart_painter"/>
    /// is the chart half's guard) — nor that layer 7 itself is somebody's unlanded child.
    /// </remarks>
    private static readonly int[] Emitted = [1, 2, 3, 5, 6, 7, 8];

    /// <summary>The engine whose remarks <see cref="Emitted"/> is a transcription of.</summary>
    private const string LayoutEngineSource = "src/Rendlio.Layout/LayoutEngine.cs";

    /// <summary>
    /// The conversion that composes FS-05's painter onto §12's layer-7 seam. Read by path rather
    /// than referenced: FS-00 §4 puts <c>Rendlio.Engine</c> above this assembly, and what is wanted
    /// here is the composition's text and not its behaviour.
    /// </summary>
    private const string WorkbookConversionSource = "src/Rendlio.Engine/WorkbookConversion.cs";

    /// <summary>
    /// The retired sentence, in the spelling and with the line wrap
    /// <c>LAY/wrap-dictionary-script</c> carried before RE-1025. It is the control: a pattern that
    /// had stopped matching would leave the assertion below true of nothing and this class green
    /// while the READMEs drifted freely, and a normalisation that stopped joining wrapped lines
    /// would miss the copies that matter most.
    /// </summary>
    private const string Control =
        "Layers 2–5 and 7 are empty until §7's and §9's children\nland, and each will regenerate "
        + "this golden.";

    /// <summary>
    /// The claim in <c>LAY/border-conflict</c>'s spelling before RE-1025 corrected it. It is the
    /// second census's control, and it is deliberately one the three phrasings do not match: a
    /// control both Facts caught would prove nothing about the one that exists to catch what the
    /// other cannot. It carries the en dash the ranges are written with, so a reader that stopped
    /// expanding <c>2–4</c> into 2, 3 and 4 could not leave this Fact green either.
    /// </summary>
    private const string EmittedLayerControl =
        "Layers 2–4 and 6–7 are their own children's and slot in around it, so the golden is "
        + "regenerated when they land.";

    /// <summary>
    /// The third census's control: the clause twenty-six of these READMEs carried until RE-1162
    /// phase 4a, wrapped where they wrapped it. Its subject is a <em>painter</em> rather than a
    /// layer number, which is why neither Fact above could see it — layer 7 has been in
    /// <see cref="Emitted"/> since RE-1163, so the number census reads the sentence as true, and
    /// the wording is none of <see cref="Retired"/>'s three.
    /// </summary>
    private const string PainterControl =
        "Layer 7 (§14's fourth bullet) is wired and is empty here for a different\nreason: no "
        + "painter is composed at this milestone, and this workbook anchors no frame.";

    /// <summary>
    /// The negative control: <see cref="PainterControl"/> with one word inserted, and the tail made
    /// true of it. A README whose frames are all SmartArt diagrams may still say a painter is
    /// uncomposed, because none is — no module in <c>src/</c> paints one. What
    /// <see cref="UncomposedPainter"/> bans is the <em>unqualified</em> claim, and the pattern
    /// discriminates by requiring the words to be adjacent. A pattern loosened until it matched
    /// this sentence would ban a true spelling along with the false one, which is why the control
    /// is asserted rather than the exclusion being described.
    /// </summary>
    /// <remarks>
    /// <b>A minimal pair, and the kind has to be one that is still true.</b> This was
    /// <c>LAY/drawing-frame-pages</c>' <em>chart</em> sentence until RE-1244 composed FS-05's
    /// painter in <c>WorkbookConversion</c> and made the half of it that spoke for the product
    /// false — a control is an exemplar of a true sentence, so a sibling landing can turn a guard
    /// into a licence without anyone touching the guard. It was then the <em>picture</em> sentence,
    /// until RE-1248 landed layer 7's picture arm and made that one false too — the second time a
    /// landing moved this control. The SmartArt spelling is a kind no module in the tree paints,
    /// and differing from the positive control by a single word is what makes this an assertion
    /// about adjacency rather than about two unrelated sentences.
    /// <see cref="No_LAY_fixture_README_claims_the_conversion_composes_no_chart_painter"/> is what
    /// now holds the chart half, and it reads a call rather than a wording.
    /// </remarks>
    private const string QualifiedPainterControl =
        "Layer 7 (§14's fourth bullet) is wired and is empty here for a different\nreason: no "
        + "SmartArt painter is composed at this milestone, and every frame this workbook anchors "
        + "is a SmartArt diagram.";

    /// <summary>
    /// The fourth census's control: the claim <c>LAY/drawing-frame-pages</c> carried until RE-1244
    /// composed FS-05's painter, in that README's own words.
    /// </summary>
    /// <remarks>
    /// <b>Its own control, because the Fact's other one cannot fail for it.</b>
    /// <see cref="ComposedChartPainter"/> reads <c>WorkbookConversion</c> and answers "is the
    /// composition still there"; nothing answers "does the ban still match anything", and that is
    /// the failure <see cref="Control"/> exists for one census up — a pattern that stopped matching
    /// leaves the sweep true of nothing and this class green while the READMEs drift. The wrap is
    /// inside the token rather than where the README put it (after <c>of</c>), on purpose: the
    /// pattern's only moving parts are its two <c>\s*</c>, a break after <c>of</c> exercises
    /// neither, and folding a break into the space they have to cross is what
    /// <see cref="Normalised"/> is here to do.
    /// </remarks>
    private const string NullChartPainterControl =
        "**`expected.ir.json` is here, and it is the run with no painter composed** — which is "
        + "every run of the product at this milestone, since `WorkbookConversion` passes "
        + "`ChartPainter:\nnull`.";

    /// <summary>What to write instead, quoted in the failure so the fix does not need this file.</summary>
    private const string Remedy =
        "Layers 2 (§7's gridlines), 3 (§12's cell fills), 5 (§9's borders) and 7 (§14's drawing "
        + "frames) are implemented; this workbook declares no printed gridlines, no filled cell, no "
        + "border and no frame a painter draws, so they contribute nothing here. Layer 4 — FS-04's "
        + "CF geometry — is still its own child's, and it will regenerate this golden when it lands.";

    [Fact]
    public void No_LAY_fixture_README_blames_an_empty_layer_on_an_unlanded_gridline_or_border_child()
    {
        // The control first: everything below is a claim about a pattern, and a pattern that no
        // longer matches the sentence it was written for makes every one of those claims vacuous.
        Retired().IsMatch(Normalised(Control)).ShouldBeTrue();

        var stale = new List<string>();

        foreach ((string fixture, string normalised) in Readmes())
        {
            foreach (Match match in Retired().Matches(normalised))
            {
                // The surrounding words rather than the matched phrase alone: three words is not
                // enough to find the sentence in a file that wraps, and the point of the failure is
                // that the author can go straight to it.
                int start = Math.Max(0, match.Index - 90);
                int end = Math.Min(normalised.Length, match.Index + match.Length + 40);
                stale.Add($"LAY/{fixture}: \"…{normalised[start..end]}…\"");
            }
        }

        stale.ShouldBeEmpty(
            "FS-03 §7's gridline child (RE-648) and §9's border child (RE-625) both landed on "
            + "2026-11-12, and src/Rendlio.Layout/LayoutEngine.cs now names layer 4 as the "
            + "only empty one. A LAY golden with no gridline and no border op has one now because "
            + "its workbook declares neither, so say that instead of blaming an unlanded child — "
            + $"e.g. \"{Remedy}\"");
    }

    [Fact]
    public void No_LAY_fixture_README_puts_an_emitted_layer_among_the_ones_still_to_land()
    {
        // Two claims about the control, and the second is the one the first cannot make: the three
        // phrasings do not reach this sentence, which is why this census exists, and the numbers
        // read out of it are the emitted ones it names — 2, 3, 6 and 7, out of the 2, 3, 4, 6, 7 its
        // two ranges expand to. A reader that stopped expanding ranges, stopped splitting on "and",
        // or stopped recognising the still-to-come phrase would fail here rather than go quiet.
        // The 7 arrived with RE-1163: the control sentence did not move, Emitted did, and this list
        // is the one place that shows a layer changing state rather than merely being renamed.
        Retired().IsMatch(Normalised(EmittedLayerControl)).ShouldBeFalse();
        EmittedLayersCalledPending(Normalised(EmittedLayerControl))
            .Select(finding => finding.Layer)
            .ShouldBe([2, 3, 6, 7]);

        var stale = new List<string>();

        foreach ((string fixture, string normalised) in Readmes())
        {
            foreach ((int layer, string clause) in EmittedLayersCalledPending(normalised))
            {
                stale.Add($"LAY/{fixture}: layer {layer} — \"…{Excerpt(clause)}…\"");
            }
        }

        stale.ShouldBeEmpty(
            "src/Rendlio.Layout/LayoutEngine.cs names FS-03 §12's layer 4 as the only empty one, "
            + "so layers 1, 2, 3, 5, 6, 7 and 8 are emitted and a LAY golden without one "
            + "of them is short because its workbook declares nothing for it — no printed "
            + "gridlines, no fill, no styled edge, no cell value, no frame a composed painter "
            + "draws — and not because the tree owes it. Name the declaration that is missing "
            + $"instead, and leave the still-its-own-child's list to layer 4 — e.g. \"{Remedy}\"");
    }

    /// <summary>
    /// No LAY README explains an empty layer 7 by a painter nothing composes, because
    /// <c>Rendlio.Layout.ShapeFramePainter</c> is composed on every run since RE-1162 phase 4a.
    /// </summary>
    /// <remarks>
    /// <para><b>A third census, because the second cannot see a reason that names no layer as
    /// pending.</b> The clause <see cref="PainterControl"/> quotes puts no layer in the future —
    /// it says layer 7 is <em>wired</em> — so <see cref="StillToCome"/> never reads it, and layer 7
    /// has been in <see cref="Emitted"/> since RE-1163 in any case. It is the same failure the two
    /// Facts above exist for, one step further out: a wrong <em>reason</em> for a right emptiness,
    /// and the twenty-six copies of it were as green here as the sixteen were before RE-1025.</para>
    /// <para><b>Why a phrasing list is the right instrument for once.</b> The second census reads
    /// the subject rather than the wording precisely because a list of phrasings cannot see a
    /// claim. This one is narrow on purpose: it bans the spelling that <em>propagated</em> through
    /// this directory and the two it wore in the files beside it, because the next README here
    /// will be written by copying one of them. What it cannot catch
    /// is a fourth spelling — and that is what a sweep at the moment a painter lands is for; the
    /// technique is recorded with the change that landed this one. So this Fact is a ratchet on the
    /// copies, not a proof that the claim is gone.</para>
    /// </remarks>
    [Fact]
    public void No_LAY_fixture_README_explains_an_empty_layer_7_by_an_uncomposed_painter()
    {
        // Both controls first, and the negative one is the half that matters here: a pattern
        // loosened until it caught "no SmartArt painter is composed" would ban a sentence a LAY
        // README is right to make, and this Fact would then be a fault generator rather than a
        // guard. The two controls differ by one word, so what is asserted is the adjacency.
        UncomposedPainter().IsMatch(Normalised(PainterControl)).ShouldBeTrue();
        UncomposedPainter().IsMatch(Normalised(QualifiedPainterControl)).ShouldBeFalse();

        var stale = new List<string>();

        foreach ((string fixture, string normalised) in Readmes())
        {
            foreach (Match match in UncomposedPainter().Matches(normalised))
            {
                int start = Math.Max(0, match.Index - 90);
                int end = Math.Min(normalised.Length, match.Index + match.Length + 40);
                stale.Add($"LAY/{fixture}: \"…{normalised[start..end]}…\"");
            }
        }

        stale.ShouldBeEmpty(
            "RE-1162 phase 4a composes Rendlio.Layout.ShapeFramePainter on every run, so an empty "
            + "layer 7 in a LAY golden is a fact about which kinds the workbook's frames are — it "
            + "anchors none, or the ones it anchors are a picture (RE-1248's arm draws only a "
            + "payload the media table admitted, and this assembly's runs fill none; a conversion "
            + "does), a kind no painter draws (a SmartArt diagram, a form control) or a chart (this "
            + "assembly composes none, and references no chart module; a conversion does — "
            + "RE-1244) — and not about a painter the tree still owes. "
            + "Name the kind, e.g. \"Layer 7 — §14's drawing frames — is wired, and draws nothing "
            + "here: this workbook anchors no frame.\"");
    }

    /// <summary>
    /// No LAY README tells its reader that the conversion composes no chart painter, because
    /// <c>WorkbookConversion</c> composes FS-05's and passes it as <c>ChartPainter</c> on every run
    /// (RE-1244).
    /// </summary>
    /// <remarks>
    /// <para><b>A code fact, not a phrasing, because this claim went false without being written
    /// again.</b> The three censuses above read wording, and wording is the right instrument for a
    /// sentence that spreads by copy. This one is for the other failure: a sentence that was true
    /// when it was written and that somebody else's merge falsified. These READMEs carried "the run
    /// with no chart painter composed … which is every run of the product, since
    /// <c>WorkbookConversion</c> passes <c>ChartPainter: null</c>" — a checkable claim about a call
    /// that now reads <c>ChartPainter: chartPainter</c>. No phrasing census can see that, because
    /// nothing about the phrasing changed.</para>
    /// <para><b>What a README may still say.</b> The true version is about its own golden:
    /// <see cref="LayoutEngineRun"/> defaults <c>chartPainter</c> to null and this assembly
    /// references no chart module, so a LAY golden's layer 7 holds no chart whatever
    /// <c>Rendlio.Engine</c> composes. Which run, not which milestone — that is the whole
    /// distinction this Fact keeps.</para>
    /// <para><b>The control is the half that moves.</b> A wording census fails when an author
    /// writes the banned words; this one has to fail when another module changes, so the positive
    /// control reads the composition out of <c>WorkbookConversion</c> itself. If that call ever
    /// goes back to null, the control fails first and says so, rather than this Fact going on
    /// banning a sentence that had become true again.</para>
    /// <para><b>Scope, stated because it is narrower than the claim, and the residue named rather
    /// than implied.</b> This reads the LAY READMEs, which is this class's remit.
    /// <c>docs/FS/FS-03-layout-print.md</c>'s fixture table and FS-13's <c>OPEN-27</c> carried the
    /// same sentence and are not in this scan. They are corrected on this tree and they are not
    /// equally held: <c>Fs13OpenRowTests.PipelineImplemented</c> pins <c>OPEN-27</c>'s subject and
    /// its citing file from the harness assembly, whereas FS-03's fixture table has no census over
    /// its rows at all and is the FS-03 front's to gate if it ever wants one. So this is a ratchet
    /// on the copies here, and the third copy is held by nothing — which is the shape of the next
    /// failure, and is said here so a later reader does not have to rediscover it.</para>
    /// </remarks>
    [Fact]
    public void No_LAY_fixture_README_claims_the_conversion_composes_no_chart_painter()
    {
        // Both controls first, as the three Facts above do. This one's pair is unlike theirs: one
        // reads another project's source — everything below is false the moment that composition
        // goes away — and one reads the banned wording, so that a sweep matching nothing cannot
        // pass for a directory that is clean.
        NullChartPainter().IsMatch(Normalised(NullChartPainterControl)).ShouldBeTrue();

        ComposedChartPainter()
            .IsMatch(Normalised(LayoutRepoPaths.Doc(WorkbookConversionSource)))
            .ShouldBeTrue(
                $"{WorkbookConversionSource} is where a conversion composes FS-05's painter onto "
                + "FS-03 §12's layer-7 seam, and this Fact bans the LAY READMEs from saying "
                + "otherwise. If that composition moved or went away, move this control with it — "
                + "and re-read every LAY README before deciding the sentences it bans have become "
                + "true again.");

        var stale = new List<string>();

        foreach ((string fixture, string normalised) in Readmes())
        {
            foreach (Match match in NullChartPainter().Matches(normalised))
            {
                int start = Math.Max(0, match.Index - 90);
                int end = Math.Min(normalised.Length, match.Index + match.Length + 40);
                stale.Add($"LAY/{fixture}: \"…{normalised[start..end]}…\"");
            }
        }

        stale.ShouldBeEmpty(
            "WorkbookConversion composes FS-05's painter and passes it as ChartPainter on every "
            + "conversion (RE-1244), so no LAY README may tell its reader the product passes null. "
            + "The true claim is about the golden: LayoutEngineRun defaults chartPainter to null "
            + "and Rendlio.Layout.Tests references no chart module, so a LAY golden's layer 7 holds "
            + "no chart. Say which run makes it, not which milestone it is.");
    }

    /// <summary>
    /// Layers 1–8 are §12's whole list; this asserts only what has been measured.
    /// </summary>
    [Fact]
    public void Emitted_is_every_layer_up_to_8_that_LayoutEngine_does_not_call_empty()
    {
        // The doc-comment markers first, so a sentence that wraps across two /// lines folds to one
        // the way a wrapped README does — the engine's runs to the column these files all wrap at.
        string remarks = Normalised(
            LayoutRepoPaths.Doc(LayoutEngineSource).Replace("///", " ", StringComparison.Ordinal));

        MatchCollection sentences = StillEmpty().Matches(remarks);

        // One sentence, because the assertion below reads one. A second would be a layer list this
        // Fact silently ignored, and the first thing to do with it is to look at it.
        sentences.Count.ShouldBe(
            1,
            $"{LayoutEngineSource} states which of FS-03 §12's layers it still leaves empty exactly "
            + "once, and that sentence is where Emitted comes from. If the wording moved, move "
            + "StillEmpty() with it rather than leaving this Fact true of nothing.");

        int[] empty = [.. LayerNumbers(sentences[0].Groups[1].Value).Order()];
        int[] emitted = [.. Enumerable.Range(1, 8).Except(empty)];

        emitted.ShouldBe(
            Emitted,
            $"{LayoutEngineSource} now calls layers {string.Join(", ", empty)} empty, so FS-03 §12's "
            + "emitted layers are no longer the ones Emitted lists. Update Emitted, and then re-read "
            + "every spec/fixtures/LAY/*/README.md that puts a newly emitted layer among the ones "
            + "still to come — the census above could not see those while Emitted was stale, which "
            + "is the whole failure this class exists to stop.");
    }

    /// <summary>
    /// Every LAY fixture's README, folded to single spaces, in ordinal directory order.
    /// </summary>
    private static (string Fixture, string Normalised)[] Readmes()
    {
        (string Fixture, string Normalised)[] readmes =
        [
            .. Directory
                .EnumerateDirectories(Path.Combine(LayoutRepoPaths.Root, "spec", "fixtures", "LAY"))
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal)
                // ReadAllText and not a probe-then-read: a LAY fixture whose README is gone is a
                // finding of its own, and swallowing it here would turn this census into one that
                // quietly reads fewer files than it claims to.
                .Select(fixture => (
                    fixture,
                    Normalised(File.ReadAllText(
                        Path.Combine(LayoutRepoPaths.Fixture("LAY/" + fixture), "README.md"))))),
        ];

        readmes.ShouldNotBeEmpty();
        return readmes;
    }

    /// <summary>
    /// Every emitted layer this text puts among the ones still to come, with the clause that does
    /// it. A clause with no still-to-come phrase is not read for numbers at all, so prose that
    /// simply says which layer draws what is never a finding.
    /// </summary>
    private static IEnumerable<(int Layer, string Clause)> EmittedLayersCalledPending(
        string normalised)
    {
        foreach (string clause in Clause().Split(normalised))
        {
            if (!StillToCome().IsMatch(clause))
            {
                continue;
            }

            foreach (Match reference in LayerList().Matches(clause))
            {
                foreach (int layer in LayerNumbers(reference.Groups[1].Value))
                {
                    if (Emitted.Contains(layer))
                    {
                        yield return (layer, clause);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The layers a reference names, with <c>2–4</c> expanded to 2, 3 and 4. A part that is not a
    /// number or a range is skipped rather than guessed at.
    /// </summary>
    private static IEnumerable<int> LayerNumbers(string list)
    {
        foreach (string part in Separator().Split(list))
        {
            Match range = LayerRange().Match(part.Trim());
            if (!range.Success)
            {
                continue;
            }

            int first = int.Parse(range.Groups[1].Value, CultureInfo.InvariantCulture);
            int last = range.Groups[2].Success
                ? int.Parse(range.Groups[2].Value, CultureInfo.InvariantCulture)
                : first;

            for (int layer = first; layer <= last; layer++)
            {
                yield return layer;
            }
        }
    }

    /// <summary>The clause, trimmed to something an author can find the sentence by.</summary>
    private static string Excerpt(string clause) => clause.Length <= 160 ? clause : clause[..160];

    /// <summary>The text folded to single spaces, so a line-wrapped copy reads as one line.</summary>
    private static string Normalised(string text) => Whitespace().Replace(text, " ");

    /// <summary>
    /// The three spellings of the retired claim. <c>children\s+land</c> deliberately also catches
    /// <c>children lands</c> and <c>children landed</c>: the sentence is the thing being retired,
    /// and a copy that inflects the verb is the same copy.
    /// </summary>
    [GeneratedRegex(
        @"have\s+not\s+landed|children\s+land|none\s+of\s+layers\s+2",
        RegexOptions.CultureInvariant)]
    private static partial Regex Retired();

    /// <summary>
    /// Three spellings of the uncomposed-painter claim. The first is the one that actually
    /// propagated here — twenty-six of these READMEs carried it; the other two are banned ahead of
    /// a copy rather than after one, because they are what the same sentence looked like in the
    /// sibling files RE-1162 phase 4a corrected beside them (<c>LayoutEngineTests</c>,
    /// <c>AssemblyOrderFixtures</c>, <c>DrawingFramePagesFixtureTests</c>) and a README author
    /// copies from whatever is nearest. Adjacency is what makes them discriminate:
    /// <c>no SmartArt painter is composed</c> names a kind between the words, so it does not match
    /// — <see cref="QualifiedPainterControl"/> is the assertion of that rather than the description
    /// of it. Naming a kind is what takes a sentence out of <em>this</em> census; it is not what
    /// makes it true, and the two are worth keeping apart, because
    /// <c>no chart painter is composed</c> also names one and is true only of the runs this
    /// assembly makes. <see cref="No_LAY_fixture_README_claims_the_conversion_composes_no_chart_painter"/>
    /// is what holds that half, by reading the composition rather than the words.
    /// </summary>
    [GeneratedRegex(
        @"no\s+painter\s+(?:is|was)\s+composed|no\s+painter\s+exists"
        + @"|painter\s+no\s+run\s+composes",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UncomposedPainter();

    /// <summary>
    /// The composition <see cref="No_LAY_fixture_README_claims_the_conversion_composes_no_chart_painter"/>
    /// reads as its control: the named argument as <c>WorkbookConversion</c> writes it, over text
    /// folded to single spaces so a re-wrap of that call does not read as its removal.
    /// </summary>
    [GeneratedRegex(@"ChartPainter\s*:\s*chartPainter", RegexOptions.CultureInvariant)]
    private static partial Regex ComposedChartPainter();

    /// <summary>
    /// The claim about that call which is false. Spelled as the call is, because that is how the
    /// READMEs quoted it and because a claim in those words is one an author can check in a minute.
    /// </summary>
    [GeneratedRegex(@"ChartPainter\s*:\s*null", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NullChartPainter();

    /// <summary>
    /// The constructions that put a layer in the future. Broader than <see cref="Retired"/> on
    /// purpose: this one is paired with a layer number, so it may cast a wide net without banning
    /// any wording — a clause it matches is read for its numbers and is a finding only if one of
    /// them is already emitted.
    /// </summary>
    [GeneratedRegex(
        @"their own child|(?:have|has)\s+not\s+landed|children\s+land|when\s+(?:they|it)\s+lands?"
        + @"|(?:have|has)\s+yet\s+to\s+land|not\s+emitted\s+yet|not\s+yet\s+emitted|empty\s+until"
        + @"|none\s+of\s+layers\s+2|not\s+yet\s+implemented|unimplemented",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StillToCome();

    /// <summary>
    /// A layer reference and the numbers it names: <c>layer 6</c>, <c>Layers 2–4 and 6–7</c>,
    /// <c>Layers 3, 4, 6 and 7</c>. The range separator is the en dash and the hyphen; the em dash
    /// the prose brackets its asides with is not one, so <c>Layers 3, 4 and 7 — cell fills</c> ends
    /// at the 7.
    /// </summary>
    [GeneratedRegex(
        @"[Ll]ayers?\s+(\d+(?:\s*[-–]\s*\d+)?(?:\s*(?:,|and|&)\s*\d+(?:\s*[-–]\s*\d+)?)*)",
        RegexOptions.CultureInvariant)]
    private static partial Regex LayerList();

    /// <summary>
    /// <c>LayoutEngine</c>'s own statement of which of FS-03 §12's layers it leaves empty. Group 1
    /// is the layer list and is read by <see cref="LayerNumbers"/> — the same reader the census
    /// uses, so a range written with an en dash expands here too.
    /// </summary>
    /// <remarks>
    /// <c>is|are</c>, because the list shrank to one layer when RE-1163 wired §12's layer 7 and the
    /// engine's sentence became singular. The alternation is what the class remarks promised would
    /// happen: the wording moved, and this pattern moved with it rather than being left true of
    /// nothing.
    /// </remarks>
    [GeneratedRegex(
        @"[Ll]ayers?\s+(\d+(?:\s*[-–]\s*\d+)?(?:\s*(?:,|and|&)\s*\d+(?:\s*[-–]\s*\d+)?)*)"
        + @"\s+(?:is|are)\s+still\s+empty",
        RegexOptions.CultureInvariant)]
    private static partial Regex StillEmpty();

    /// <summary>The separators inside a layer reference.</summary>
    [GeneratedRegex(@"\s*(?:,|and|&)\s*", RegexOptions.CultureInvariant)]
    private static partial Regex Separator();

    /// <summary>One layer number, or an inclusive range of them.</summary>
    [GeneratedRegex(@"^(\d+)(?:\s*[-–]\s*(\d+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex LayerRange();

    /// <summary>
    /// A clause boundary: a semicolon, or a sentence end before something that starts a new one.
    /// </summary>
    [GeneratedRegex(@";\s+|(?<=[.:])\s+(?=[A-Z*`""“\[])", RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    /// <summary>Any run of whitespace, including the newline a wrapped sentence straddles.</summary>
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
