using System.Globalization;

namespace Rendlio.Text.Tests;

/// <summary>
/// <see cref="LineBreaker"/>'s contract — the parts of it Unicode's conformance file cannot state.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="LineBreakConformanceTests"/> settles whether the <em>rules</em> are right, over ten
/// thousand cases. What it says nothing about is the shape of the answer: that the units are
/// offsets into the string the caller passed rather than into a filtered one, that
/// <see cref="LineBreakUnit.Mandatory"/> means what FS-06 §12 says it means, that a surrogate pair
/// is never cut in half, and that none of it reads the ambient culture. Those are this suite's.
/// </para>
/// <para>
/// <b>The mandatory rows are the ones FS-03 §8.5 step 1 does not cover.</b> That step splits on
/// U+000A, and UAX&#160;#14 has six other hard breaks; each is a row below, so the claim in
/// <see cref="LineBreaker"/>'s remarks — that the two rules are not the same set — is measured
/// rather than asserted in prose.
/// </para>
/// </remarks>
public sealed class LineBreakerTests
{
    /// <summary>
    /// UAX&#160;#14's hard line breaks, each with the class LB4 or LB5 handles it under.
    /// </summary>
    public static TheoryData<string, string, string> HardBreaks => new()
    {
        { "\u000A", "LF", "LINE FEED — the one FS-03 §8.5 step 1 splits on itself" },
        { "\u000B", "BK", "LINE TABULATION" },
        { "\u000C", "BK", "FORM FEED" },
        { "\u000D", "CR", "CARRIAGE RETURN, on its own" },
        { "\u0085", "NL", "NEXT LINE" },
        { "\u2028", "BK", "LINE SEPARATOR" },
        { "\u2029", "BK", "PARAGRAPH SEPARATOR" },
    };

    [Fact]
    public void A_null_string_is_refused()
    {
        Should.Throw<ArgumentNullException>(static () => LineBreaker.Segment(null!))
            .ParamName.ShouldBe("text");
    }

    [Fact]
    public void An_empty_string_has_no_units()
    {
        LineBreaker.Segment(string.Empty).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(HardBreaks))]
    public void Each_of_UAX14s_hard_breaks_ends_a_mandatory_unit(string character, string cls, string why)
    {
        LineBreakProperty.Of(char.ConvertToUtf32(character, 0)).ToString().ShouldBe(cls, why);

        IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment("a" + character + "b");

        units.Count.ShouldBe(2, why);
        units[0].ShouldBe(new LineBreakUnit(0, 2, Mandatory: true), why);
        units[1].ShouldBe(new LineBreakUnit(2, 1, Mandatory: false), why);
    }

    /// <summary>
    /// CR LF is one break, not two — LB5's first line.
    /// </summary>
    /// <remarks>
    /// The row that would fail if the mandatory rules were applied per character: a workbook
    /// written on Windows and a cell pasted from one both carry the pair, and splitting it would
    /// put an empty line between every two lines of such a cell.
    /// </remarks>
    [Fact]
    public void A_CR_LF_pair_is_one_hard_break()
    {
        LineBreaker.Segment("a\r\nb").ShouldBe(
        [
            new LineBreakUnit(0, 3, Mandatory: true),
            new LineBreakUnit(3, 1, Mandatory: false),
        ]);
    }

    /// <summary>
    /// A string that ends with a hard break says so, and one that merely ends does not.
    /// </summary>
    /// <remarks>
    /// FS-06 §12 puts the end of the text outside <see cref="LineBreakUnit.Mandatory"/> — LB3's
    /// break there is a position rather than a character — so the flag on the last unit is a fact
    /// about the last character and nothing else. A caller deciding whether a cell ends in an empty
    /// line reads exactly this.
    /// </remarks>
    [Fact]
    public void The_end_of_the_text_is_mandatory_only_when_a_hard_break_put_it_there()
    {
        LineBreaker.Segment("a\n")[^1].Mandatory.ShouldBeTrue();
        LineBreaker.Segment("a")[^1].Mandatory.ShouldBeFalse();
        LineBreaker.Segment("a ")[^1].Mandatory.ShouldBeFalse();
    }

    /// <summary>
    /// The offsets are into the string that was passed, not into FS-06 §6.1's filtered form.
    /// </summary>
    /// <remarks>
    /// The characters here are exactly the two §6.1 edits — a C0 control it drops and a tab it
    /// replaces with a space — so a front that filtered first would return offsets a caller could
    /// not slice its own string with, and would also answer a different question: U+0009 is
    /// <c>BA</c> and breaks after, while the U+0020 it would become is <c>SP</c> and breaks after
    /// too but takes the trailing-space rules with it.
    /// </remarks>
    [Fact]
    public void The_offsets_index_the_string_that_was_passed()
    {
        const string text = "ab\tc";

        text.ShouldNotBe(TextFilter.Filter(text));

        IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment(text);

        units.Select(unit => text.Substring(unit.Start, unit.Length)).ShouldBe(["ab\t", "c"]);
    }

    /// <summary>
    /// A unit never cuts a surrogate pair, and an unpaired surrogate is a unit's worth of text
    /// rather than an exception.
    /// </summary>
    /// <remarks>
    /// FS-06 §6.1 filters no such thing, so both shapes reach this front from a real workbook: the
    /// pair from any supplementary-plane character, the lone half from a file whose UTF-16 was
    /// truncated. UAX&#160;#14 classifies the surrogate range as <c>SG</c> and LB1 resolves it to
    /// <c>AL</c>, which is why the lone half behaves like a letter here.
    /// </remarks>
    [Fact]
    public void Surrogates_are_kept_whole_and_a_lone_half_is_still_text()
    {
        const string pair = "\U0001F600\U0001F600";

        LineBreaker.Segment(pair).ShouldBe(
        [
            new LineBreakUnit(0, 2, Mandatory: false),
            new LineBreakUnit(2, 2, Mandatory: false),
        ]);

        LineBreaker.Segment("a\uD800b").ShouldBe([new LineBreakUnit(0, 3, Mandatory: false)]);
    }

    /// <summary>
    /// One word with no opportunity in it comes back as one unit, however long.
    /// </summary>
    /// <remarks>
    /// FS-03 §8.5 step 2 places such a unit alone and lets it overflow, so this front must hand it
    /// over whole rather than cut it at some width it has no way to know.
    /// </remarks>
    [Fact]
    public void A_word_with_no_opportunity_inside_it_is_one_unit()
    {
        const string word = "Unbreakablewordwithnoopportunity";

        LineBreaker.Segment(word).ShouldBe([new LineBreakUnit(0, word.Length, Mandatory: false)]);
    }

    /// <summary>
    /// The joiner rules hold a sequence together across characters that would otherwise part.
    /// </summary>
    /// <remarks>
    /// Three shapes a cell really holds: an emoji ZWJ sequence (LB8a), a flag written as two
    /// regional indicators (LB30a) — where a third indicator starts a second flag rather than
    /// joining the first — and a word joiner between two ideographs, which LB11 refuses to part
    /// although LB31 parts the same two without it.
    /// </remarks>
    [Fact]
    public void The_joiners_hold_a_sequence_together()
    {
        // 👨‍👩‍👧 — three emoji held by two ZWJ.
        LineBreaker.Segment("\U0001F468\u200D\U0001F469\u200D\U0001F467").Count.ShouldBe(1);

        // 🇬🇧 — one flag; the pair is a unit, and a third indicator starts a new one.
        LineBreaker.Segment("\U0001F1EC\U0001F1E7").Count.ShouldBe(1);
        LineBreaker.Segment("\U0001F1EC\U0001F1E7\U0001F1EC").Count.ShouldBe(2);

        // U+2060 WORD JOINER between two ideographs that LB31 would otherwise part.
        LineBreaker.Segment("中文").Count.ShouldBe(2);
        LineBreaker.Segment("中\u2060文").Count.ShouldBe(1);
    }

    /// <summary>
    /// The answer does not read the ambient culture.
    /// </summary>
    /// <remarks>
    /// Both cultures, for the reason <see cref="ShapingCultureTests"/> uses both: <c>de-DE</c> is
    /// the comma decimal separator, which reaches the number pattern of UAX&#160;#14 §8.2 Example 7
    /// — the one rule here that is about digits and separators, and therefore the one a
    /// culture-aware parse could plausibly have crept into. <c>tr-TR</c> is the dotted/dotless i,
    /// which reaches nothing in these tables and is exactly why it is worth a row: a table lookup
    /// that had gone through a case conversion would fail here and nowhere else. FS-00 §3 R4 makes
    /// the claim, and a row height that moved with the host's locale is what it forbids.
    /// </remarks>
    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void The_units_are_the_same_under_every_culture(string culture)
    {
        string invariant = TestCultures.In(CultureInfo.InvariantCulture.Name, Describe);

        TestCultures.In(culture, () => Describe().ShouldBe(invariant));
    }

    private static string Describe()
    {
        var described = new List<string>();
        foreach (string text in TextFixtures.LineBreakCells.Append("İIıi 1.234,56 €"))
        {
            foreach (LineBreakUnit unit in LineBreaker.Segment(text))
            {
                described.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{unit.Start}:{unit.Length}:{unit.Mandatory}"));
            }
        }

        return string.Join('|', described);
    }
}
