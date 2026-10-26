using System.Globalization;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfTextFold"/> — the primitive FS-04 §5.1, §5.2 and §5.4 fold through, pinned where
/// it agrees with Unicode simple case folding and where it does not (FS-04 <b>OPEN-12</b>).
/// </summary>
public sealed class CfTextFoldTests
{
    /// <summary>
    /// The complete BMP set on which <see cref="StringComparison.OrdinalIgnoreCase"/> and Unicode
    /// simple case folding disagree: five code points that fold onto an ordinary letter whose
    /// invariant <em>uppercase</em> they do not share. Enumerated over the whole plane rather than
    /// sampled — see this file's census test — so the row list is the finding, not an excerpt.
    /// </summary>
    public static TheoryData<string, string, string> DivergesFromSimpleFolding => new()
    {
        { "\u212A", "K", "KELVIN SIGN" },
        { "\u212A", "k", "KELVIN SIGN" },
        { "\u212B", "\u00C5", "ANGSTROM SIGN" },
        { "\u212B", "\u00E5", "ANGSTROM SIGN" },
        { "\u1E9E", "ß", "LATIN CAPITAL LETTER SHARP S" },
        { "\u03F4", "\u0398", "GREEK CAPITAL THETA SYMBOL" },
        { "\u03F4", "\u03B8", "GREEK CAPITAL THETA SYMBOL" },
        { "\u2126", "\u03A9", "OHM SIGN" },
        { "\u2126", "\u03C9", "OHM SIGN" },
    };

    [Theory]
    [InlineData("abc", "ABC")]
    [InlineData("Rendlio", "rENDLIO")]
    [InlineData("", "")]
    [InlineData("é", "É")]
    public void Ascii_and_ordinary_letters_fold_together(string left, string right)
    {
        CfTextFold.AreEqual(left, right).ShouldBeTrue();
        CfTextFold.Compare(left, right).ShouldBe(0);
    }

    [Theory]

    // U+0131 LATIN SMALL LETTER DOTLESS I against both cases of the ASCII i. Unicode simple case
    // folding leaves U+0131 alone, so all three pairs are correctly unequal — under a Turkish
    // culture-sensitive comparer the second would be equal and the first would not.
    [InlineData("ı", "i")]
    [InlineData("ı", "I")]

    // U+0130 LATIN CAPITAL LETTER I WITH DOT ABOVE. Simple folding leaves it alone too; only
    // *full* folding decomposes it to i + U+0307, which §5.1 does not ask for.
    [InlineData("İ", "i")]
    [InlineData("İ", "I")]

    // U+00DF against "ss": simple folding leaves the sharp s alone, and only full folding expands
    // it. A fold that expanded would also change the string's length, which §5.2's substring
    // semantics are defined over.
    [InlineData("ß", "ss")]
    [InlineData("ß", "SS")]
    public void The_pairs_simple_folding_keeps_apart_stay_apart(string left, string right)
    {
        CfTextFold.AreEqual(left, right).ShouldBeFalse();
    }

    [Theory]

    // Σ, σ and ς all fold to U+03C3, so every pairing of the three is equal — the case §5.1's
    // "Unicode simple case folding" is most often cited for, and the one an uppercase-based
    // comparison happens to get right.
    [InlineData("Σ", "σ")]
    [InlineData("ς", "σ")]
    [InlineData("ς", "Σ")]
    public void Greek_sigma_folds_in_all_three_forms(string left, string right)
    {
        CfTextFold.AreEqual(left, right).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(DivergesFromSimpleFolding))]
    public void The_five_code_points_that_diverge_from_simple_folding_are_pinned(
        string symbol,
        string letter,
        string name)
    {
        // FS-04 OPEN-12. Unicode's CaseFolding.txt maps each of these onto the ordinary letter, so
        // simple case folding calls the pair equal; ordinal ignore-case is ordinal comparison after
        // invariant *uppercasing*, and each symbol uppercases to itself. The divergence is
        // recorded rather than corrected — a bespoke folding table would be this module inventing
        // behaviour FS-04 does not state.
        CfTextFold.AreEqual(symbol, letter).ShouldBeFalse(name);
        CfTextFold.Contains(symbol + "x", letter).ShouldBeFalse(name);
    }

    [Fact]
    public void The_divergence_set_is_exactly_those_five_code_points()
    {
        // The census behind the theory above, so the set cannot grow or shrink unnoticed — on a
        // runtime change, on a different ICU build, or on the Linux leg. A code point diverges when
        // it shares an invariant lowercase with another (which is what simple case folding follows
        // for every one of these) while not comparing OrdinalIgnoreCase-equal to it.
        var byLower = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (int code = 0; code <= 0xFFFF; code++)
        {
            if (code is >= 0xD800 and <= 0xDFFF)
            {
                continue;
            }

            string one = ((char)code).ToString();
            string lower = one.ToLowerInvariant();
            if (!byLower.TryGetValue(lower, out List<int>? bucket))
            {
                bucket = [];
                byLower.Add(lower, bucket);
            }

            bucket.Add(code);
        }

        List<string> diverging =
        [
            .. byLower.Values
                .Where(static bucket => bucket.Count > 1)
                .SelectMany(static bucket => bucket
                    .Where(code => bucket.Any(other =>
                        other != code
                        && !CfTextFold.AreEqual(((char)code).ToString(), ((char)other).ToString()))))
                .Distinct()
                .OrderBy(static code => code)
                .Select(static code => FormattableString.Invariant($"U+{code:X4}")),
        ];

        // The five symbols, and the ordinary letters they fold onto — both sides of each pair, so
        // a change on either is visible.
        diverging.ShouldBe(
        [
            "U+004B", "U+006B", "U+00C5", "U+00DF", "U+00E5",
            "U+0398", "U+03A9", "U+03B8", "U+03C9", "U+03F4",
            "U+1E9E", "U+2126", "U+212A", "U+212B",
        ]);
    }

    [Fact]
    public void No_materialised_fold_key_is_offered()
    {
        // The reason CfTextFold has no Fold(string) method, measured rather than argued: the only
        // candidate key is ToUpperInvariant, and it answers differently under ICU and under the
        // InvariantGlobalization mode the CLI and every published binary run in — while the
        // comparison this type does expose answers the same in both. A key would therefore make
        // §5.4's duplicate detection depend on how the host runtime was built, which FS-00 §3 R4
        // forbids. This test project opts out of InvariantGlobalization (see its csproj), so it is
        // the ICU half of that measurement.
        "\u017F".ToUpperInvariant().ShouldBe("S");
        CfTextFold.AreEqual("\u017F", "S").ShouldBeFalse();

        typeof(CfTextFold).GetMethods()
            .Select(static method => method.Name)
            .ShouldNotContain("Fold");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_fold_never_reads_the_current_culture(string culture)
    {
        // §5.1: "culture-invariant". tr-TR is what makes this falsifiable — a culture-sensitive
        // comparer parts i from I there, which the control below shows it does — and de-DE and
        // el-GR cover the sharp s and the sigmas the theories above turn on.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            CfTextFold.AreEqual("i", "I").ShouldBeTrue();
            CfTextFold.AreEqual("ı", "I").ShouldBeFalse();
            CfTextFold.AreEqual("ς", "Σ").ShouldBeTrue();
            CfTextFold.AreEqual("ß", "SS").ShouldBeFalse();
            CfTextFold.Contains("Straße", "STRAßE").ShouldBeTrue();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void The_culture_control_shows_a_culture_sensitive_comparison_would_answer_differently()
    {
        // Without this, "never reads the current culture" could pass on a host where setting the
        // culture does nothing at all — which is exactly what happens under InvariantGlobalization,
        // and why this project opts out of it.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            // Through CompareInfo rather than StringComparison.CurrentCultureIgnoreCase, which
            // CA1309 makes a build error repo-wide — the rule is right about production code and
            // this is the one place that needs the behaviour it bans, so the comparison is spelt
            // with an explicit culture and options instead of suppressed.
            CultureInfo.CurrentCulture.CompareInfo.Compare("i", "I", CompareOptions.IgnoreCase).ShouldNotBe(0);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("Rendlio Sheets", "SHEETS", true)]
    [InlineData("Rendlio Sheets", "", true)]
    [InlineData("Rendlio Sheets", "sheetz", false)]
    public void Contains_folds_both_sides(string text, string needle, bool expected)
    {
        // §5.2: "both S and T are Unicode-simple-case-folded; containsText = S contains T
        // (ordinal)". The empty needle is §5.2's own case: "empty T: contains/beginsWith/endsWith
        // match every cell".
        CfTextFold.Contains(text, needle).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Rendlio", "REND", true, false)]
    [InlineData("Rendlio", "LIO", false, true)]
    [InlineData("Rendlio", "", true, true)]
    [InlineData("Rendlio", "Rendlio", true, true)]
    public void StartsWith_and_EndsWith_fold_both_sides(
        string text,
        string needle,
        bool starts,
        bool ends)
    {
        CfTextFold.StartsWith(text, needle).ShouldBe(starts);
        CfTextFold.EndsWith(text, needle).ShouldBe(ends);
    }

    [Fact]
    public void The_comparer_and_the_comparison_are_the_same_primitive()
    {
        // §5.4 groups with the comparer while §5.1 and §5.2 compare with the comparison, so the
        // two must never be able to disagree — which they cannot when both name the same
        // StringComparison. Asserted rather than assumed, because the fix for a future divergence
        // is to change one of them and this is what would notice.
        CfTextFold.Comparison.ShouldBe(StringComparison.OrdinalIgnoreCase);
        CfTextFold.Comparer.ShouldBeSameAs(StringComparer.OrdinalIgnoreCase);

        foreach ((string left, string right) in new[]
        {
            ("a", "A"),
            ("ı", "I"),
            ("ς", "Σ"),
            ("\u212A", "k"),
            ("\u017F", "s"),
        })
        {
            CfTextFold.Comparer.Equals(left, right).ShouldBe(CfTextFold.AreEqual(left, right), $"{left}/{right}");
        }
    }

    [Fact]
    public void Nulls_are_answered_rather_than_thrown_for_by_the_equality_and_ordering()
    {
        CfTextFold.AreEqual(null, null).ShouldBeTrue();
        CfTextFold.AreEqual(null, "a").ShouldBeFalse();
        CfTextFold.Compare(null, "a").ShouldBeLessThan(0);

        // The substring operations take strings, so a null there is a caller's bug rather than a
        // value to fold.
        Should.Throw<ArgumentNullException>(static () => CfTextFold.Contains(null!, "a"));
        Should.Throw<ArgumentNullException>(static () => CfTextFold.StartsWith("a", null!));
        Should.Throw<ArgumentNullException>(static () => CfTextFold.EndsWith(null!, "a"));
    }
}
