using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// No <c>spec/fixtures/LAY/*/README.md</c> explains an empty layer by a child that has already
/// landed: neither in the retired sentence's three phrasings, whose subject was FS-03 §7's gridline
/// child and §9's border child, nor by naming a layer this engine already emits among the ones still
/// to come. Both children landed — RE-648 and RE-625 — and an empty gridline, border or content
/// layer in a LAY golden is now a fact about the workbook, not about the tree.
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
/// <para><b>Two censuses, because a list of phrasings cannot see the subject.</b> The three patterns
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
/// never could. <c>none of layers 2</c> is the FS-15 OPEN-5 spelling of the same claim, banned here
/// so it cannot come back through a fixture README; FS module prose is its own module census's
/// business and is not read from this assembly.</para>
/// <para><b>Why the number census is cut into clauses, and which layers it judges.</b> One sentence
/// can carry both lists: <c>LAY/titles-repeat</c> says layers 2 and 5 are implemented and layers 3, 4
/// and 7 are not, in a single sentence joined by a semicolon. A sentence-wide check would read that
/// implemented pair as pending and redden on prose that is true, so the text is cut at each semicolon
/// and at each sentence end before the numbers beside a still-to-come phrase are read. The layers
/// judged are <see cref="Emitted"/> — 1, 2, 5, 6 and 8, which <c>LayoutEngine</c>'s own remarks name
/// as the ones it emits; 3, 4 and 7 are the empty ones and are free to be called so. Layer 9, FS-15's
/// watermark, is deliberately left unjudged: whether it is emitted is not this assembly's to say, and
/// a census that guessed would be asserting something it had not measured.</para>
/// </remarks>
public sealed partial class LayFixtureReadmeLayerStateTests
{
    /// <summary>
    /// FS-03 §12's layers this engine emits today, so that a LAY golden lacking one of them lacks it
    /// because its workbook declares nothing for it. <c>LayoutEngine</c>'s remarks name layer 1, the
    /// body layers 2, 5 and 6, and layer 8, and call 3, 4 and 7 the only empty ones.
    /// </summary>
    private static readonly int[] Emitted = [1, 2, 5, 6, 8];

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

    /// <summary>What to write instead, quoted in the failure so the fix does not need this file.</summary>
    private const string Remedy =
        "Layers 2 (§7's gridlines) and 5 (§9's borders) are implemented; this workbook declares "
        + "neither printed gridlines nor a border, so they contribute nothing here. Layers 3, 4 and "
        + "7 — cell fills, FS-04's CF geometry and drawings — are still their own children's, and "
        + "each will regenerate this golden when it lands.";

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
            + "2026-11-12, and src/Rendlio.Layout/LayoutEngine.cs names layers 3, 4 and 7 as the "
            + "only empty ones. A LAY golden with no gridline and no border op has one now because "
            + "its workbook declares neither, so say that instead of blaming an unlanded child — "
            + $"e.g. \"{Remedy}\"");
    }

    [Fact]
    public void No_LAY_fixture_README_puts_an_emitted_layer_among_the_ones_still_to_land()
    {
        // Two claims about the control, and the second is the one the first cannot make: the three
        // phrasings do not reach this sentence, which is why this census exists, and the numbers
        // read out of it are the emitted ones it names — 2 and 6, out of the 2, 3, 4, 6, 7 its two
        // ranges expand to. A reader that stopped expanding ranges, stopped splitting on "and", or
        // stopped recognising the still-to-come phrase would fail here rather than go quiet.
        Retired().IsMatch(Normalised(EmittedLayerControl)).ShouldBeFalse();
        EmittedLayersCalledPending(Normalised(EmittedLayerControl))
            .Select(finding => finding.Layer)
            .ShouldBe([2, 6]);

        var stale = new List<string>();

        foreach ((string fixture, string normalised) in Readmes())
        {
            foreach ((int layer, string clause) in EmittedLayersCalledPending(normalised))
            {
                stale.Add($"LAY/{fixture}: layer {layer} — \"…{Excerpt(clause)}…\"");
            }
        }

        stale.ShouldBeEmpty(
            "src/Rendlio.Layout/LayoutEngine.cs names FS-03 §12's layers 3, 4 and 7 as the only "
            + "empty ones, so layers 1, 2, 5, 6 and 8 are emitted and a LAY golden without one of "
            + "them is short because its workbook declares nothing for it — no printed gridlines, "
            + "no styled edge, no cell value — and not because the tree owes it. Name the "
            + "declaration that is missing instead, and leave the still-their-own-children's list "
            + $"to layers 3, 4 and 7 — e.g. \"{Remedy}\"");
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
