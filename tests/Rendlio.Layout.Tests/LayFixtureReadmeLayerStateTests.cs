using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// No <c>spec/fixtures/LAY/*/README.md</c> explains an empty layer 2 or layer 5 by saying that
/// FS-03 §7's gridline child or §9's border child has not landed. Both landed — RE-648 and RE-625 —
/// and an empty gridline or border layer in a LAY golden is now a fact about the workbook, not
/// about the tree.
/// </summary>
/// <remarks>
/// <para><b>A wrong reason for a right emptiness, which is why nothing else can catch it.</b> Every
/// LAY workbook this sentence was written into declares no <c>printOptions/@gridLines</c> and no
/// styled cell edge, so its golden holds no layer-2 and no layer-5 op either way: the claim is false
/// and the bytes beside it are right. No golden moves when it is corrected and no other assertion in
/// this assembly reads these files — <see cref="CfFixtureReadmeCitationTests"/> reads CF's READMEs,
/// and the <c>Fs03</c> censuses read FS-03's own fixture table — so the sentence propagated by copy
/// through fourteen READMEs over two months with nothing to stop it. This is the stop.</para>
/// <para><b>Whitespace-normalised, because two of the sixteen copies were line-wrapped.</b> A
/// README's prose wraps at column 100, so <c>children land</c> and <c>have not landed</c> straddle a
/// newline as often as not and a one-line <c>git grep</c> reports fewer sites than there are — it
/// reported fourteen of the sixteen. Two things cover that wrap here, and which is worth stating:
/// the pattern's own <c>\s+</c> spans a newline unaided, and the file is folded to single spaces
/// before the pattern is applied. So the fold is not what makes a wrapped copy visible; it is what
/// makes the excerpt quoted in the failure one readable line, and what keeps the census true of a
/// wrap should the pattern ever be respelled with the literal spaces a <c>git grep</c> uses.
/// <see cref="Control"/> carries a real newline where the sixteenth copy carried one, so whichever
/// of the two is doing the work, the pair is asserted rather than assumed.</para>
/// <para><b>The scope is the directory listing, not a list of names.</b> The next LAY fixture's
/// README will be written by copying an existing one — that is exactly how these sixteen came to
/// exist — so a census that had to be extended by hand for each new fixture would be extended by the
/// same author who copied the sentence. Every directory under <c>spec/fixtures/LAY</c> is read, and
/// a fixture added tomorrow is in scope the day its README is.</para>
/// <para><b>What the three patterns ban, and what they do not.</b> They ban three phrasings, not the
/// subject: a README may still say which layers are unimplemented and why its golden will be
/// regenerated when they land — several do, for layers 3, 4 and 7, which genuinely are their own
/// children's. What it may not do is reach for the retired sentence, whose subject was layers 2 and
/// 5 and whose every copy is now false. <c>none of layers 2</c> is the FS-15 OPEN-5 spelling of the
/// same claim, banned here so it cannot come back through a fixture README; FS module prose is its
/// own module census's business and is not read from this assembly.</para>
/// </remarks>
public sealed partial class LayFixtureReadmeLayerStateTests
{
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

        string[] fixtures =
        [
            .. Directory
                .EnumerateDirectories(Path.Combine(LayoutRepoPaths.Root, "spec", "fixtures", "LAY"))
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal),
        ];

        fixtures.ShouldNotBeEmpty();

        var stale = new List<string>();

        foreach (string fixture in fixtures)
        {
            // ReadAllText and not a probe-then-read: a LAY fixture whose README is gone is a finding
            // of its own, and swallowing it here would turn this census into one that quietly reads
            // fewer files than it claims to.
            string normalised = Normalised(
                File.ReadAllText(Path.Combine(LayoutRepoPaths.Fixture("LAY/" + fixture), "README.md")));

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

    /// <summary>Any run of whitespace, including the newline a wrapped sentence straddles.</summary>
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
