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
/// <para>
/// <b>And the prose claims FS-06 §12 makes in its own words.</b> Three of them name a specific
/// string or a specific script and are true of the conformance file only in the sense that they
/// are derivable from ten thousand rows nobody will read: the dictionary languages offering no
/// interior opportunity, which is the deviation §12 owns and the premise of the
/// <c>F-TXT-linebreak</c> <c>approximated</c> entry it obliges its consumer to record; and the two
/// number shapes §12 names beyond the ones the fixture holds. Pinned here so that reversing the
/// Example 7 tailoring, or acquiring a break dictionary, names itself against the sentence that
/// said so.
/// </para>
/// </remarks>
public sealed class LineBreakerTests
{
    /// <summary>One past the last Unicode code point.</summary>
    private const int CodeSpace = 0x110000;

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

    /// <summary>
    /// One character per script the <c>SA</c>-origin table knows, with the name FS-06 §12's
    /// consumer will put in its <c>detail</c>.
    /// </summary>
    /// <remarks>
    /// Escapes with the character's name beside them, rather than the glyphs themselves: a lone
    /// letter of a script the reader does not read identifies nothing, and what these rows are
    /// about is precisely which code point maps to which name. All nine scripts are here because
    /// this is where the table is read through the public API rather than as a table —
    /// <c>LineBreakPropertyTests</c> censuses the ranges and totals of each script directly, and
    /// these rows are what say the answer survives the walk over the string, which is a different
    /// piece of code. U+11700 is the one row above the BMP and is therefore the row that fails if
    /// that walk mis-steps a surrogate pair.
    /// </remarks>
    public static TheoryData<string, string, string> DictionaryScriptSamples => new()
    {
        { "\u0E01", "Thai", "THAI CHARACTER KO KAI" },
        { "\u0E81", "Lao", "LAO LETTER KO" },
        { "\u1000", "Myanmar", "MYANMAR LETTER KA — Burmese, whose script Unicode calls Myanmar" },
        { "\u1780", "Khmer", "KHMER LETTER KA" },
        { "\u1950", "Tai_Le", "TAI LE LETTER KA" },
        { "\u1980", "New_Tai_Lue", "NEW TAI LUE LETTER HIGH QA" },
        { "\u1A20", "Tai_Tham", "TAI THAM LETTER HIGH KA" },
        { "\uAA80", "Tai_Viet", "TAI VIET LETTER LOW KO — U+AA7F below it is Myanmar" },
        { "\U00011700", "Ahom", "AHOM LETTER KA — the one sample above the BMP" },
    };

    [Fact]
    public void A_null_string_is_refused()
    {
        Should.Throw<ArgumentNullException>(static () => LineBreaker.Segment(null!))
            .ParamName.ShouldBe("text");

        Should.Throw<ArgumentNullException>(static () => LineBreaker.Units(null!))
            .ParamName.ShouldBe("text");

        Should.Throw<ArgumentNullException>(static () => LineBreaker.DictionaryScripts(null!))
            .ParamName.ShouldBe("text");
    }

    [Fact]
    public void An_empty_string_has_no_units()
    {
        LineBreaker.Segment(string.Empty).ShouldBeEmpty();
    }

    /// <summary>
    /// The lines that a box shows are often the first few of a long text, and the rest is not read for them. Whoever asks
    /// for all of it is asked in turn whether to go on (FS-12 §6).
    /// </summary>
    [Fact]
    public void A_text_is_read_as_far_as_its_units_are_asked_for()
    {
        string text = string.Concat(Enumerable.Repeat("one  two  ", 5_000));
        int asked = 0;

        LineBreaker.Units(text, () => asked++).Take(100).Last().ShouldBe(new LineBreakUnit(495, 5, Mandatory: false));
        asked.ShouldBe(0);

        LineBreaker.Units(text, () => asked++).Count().ShouldBe(10_000);
        asked.ShouldBe(text.Length / TextShaper.CheckpointInterval);
    }

    /// <summary>A text of full stops, in which no line can end, and a letter with marks without an end: one unit each.</summary>
    [Theory]
    [InlineData("\u3002")]
    [InlineData("\u0301")]
    public void A_host_can_end_a_text_in_which_no_line_can_end(string character)
    {
        string text = "a" + string.Concat(Enumerable.Repeat(character, 3 * TextShaper.CheckpointInterval));
        int asked = 0;

        LineBreaker.Units(text, () => asked++).Count().ShouldBe(1);
        asked.ShouldBe(3);

        asked = 0;
        Should.Throw<OperationCanceledException>(() => LineBreaker.Units(text, () =>
        {
            asked++;
            throw new OperationCanceledException();
        }).Count());
        asked.ShouldBe(1);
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

    /// <summary>
    /// One two-word sample per script UAX&#160;#14 leaves to a dictionary, with the units FS-06
    /// §12 says this engine returns for it.
    /// </summary>
    /// <remarks>
    /// Written as escapes rather than as themselves for the reason
    /// <see cref="TextFixtures.LineBreakCells"/>'s no-break space is: what the row means has to be
    /// a property of the declaration, and none of these scripts is legible in a diff. Every sample
    /// is two ordinary words with one U+0020 between them, so the row states both halves of the
    /// claim at once — nothing inside a word, and the space still works.
    /// </remarks>
    public static TheoryData<string, string[], string> DictionaryLanguages => new()
    {
        {
            "สวัสดี ภาษาไทย",
            ["สวัสดี ", "ภาษาไทย"],
            "Thai — the script §12 names first, and the one a spreadsheet is likeliest to hold"
        },
        {
            "ສະບາຍດີ ລາວ",
            ["ສະບາຍດີ ", "ລາວ"],
            "Lao"
        },
        {
            "កម្ពុជា អក្សរ",
            ["កម្ពុជា ", "អក្សរ"],
            "Khmer — its U+17D2 COENG is SA too, so the subscript stack does not part either"
        },
        {
            "မင်္ဂလာ ပါ",
            ["မင်္ဂလာ ", "ပါ"],
            "Burmese"
        },
    };

    /// <summary>
    /// A run of one of the dictionary languages offers no opportunity inside a word — FS-06 §12's
    /// stated deviation, and the thing its consumer's <c>approximated</c> entry is about.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The mechanism is asserted beside the outcome, because the outcome alone would also be
    /// produced by a table that simply had no entry for these scripts. UAX&#160;#14 gives them
    /// class <c>SA</c> and leaves their breaking to a dictionary; LB1 resolves <c>SA</c> to
    /// <c>AL</c> or <c>CM</c> at derivation time, which is the annex's own default for an
    /// implementation without one — so every letter here is a letter to LB28 and there is nothing
    /// left between them to break at.
    /// </para>
    /// <para>
    /// <b>This is a deviation from correct breaking, not a bug, and it is deliberate.</b> The
    /// engine will not read the host's ICU to fix it (FS-00 §3 R4), and Excel's own
    /// dictionary does put the line somewhere else (FS-06 OPEN-16). What this row guards is that the
    /// deviation stays the documented one: a break table for these scripts arriving quietly, or
    /// LB1's resolution being moved, would change a row height for every Thai cell in a corpus and
    /// this is the only assertion that would say so.
    /// </para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(DictionaryLanguages))]
    public void A_dictionary_language_breaks_at_its_spaces_and_nowhere_else_FS06_12(
        string text,
        string[] expected,
        string script)
    {
        ArgumentNullException.ThrowIfNull(text);

        foreach (char character in text)
        {
            if (character == ' ')
            {
                continue;
            }

            LineBreakClass cls = LineBreakProperty.Of(character);

            (cls is LineBreakClass.AL or LineBreakClass.CM).ShouldBeTrue(string.Create(
                CultureInfo.InvariantCulture,
                $"{script}: U+{(int)character:X4} is {cls}, so LB1 did not resolve SA here"));
        }

        Units(text).ShouldBe(expected, script);
    }

    /// <summary>
    /// Every dictionary script names itself, and a run of one of them still offers nothing inside.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The two halves FS-06 §12's consumer joins, taken per script. The name is what its
    /// <c>detail</c> carries; the run is why there is a <c>detail</c> to carry — every one of
    /// these letters is <c>Lo</c> in the UCD and therefore <c>AL</c> after LB1, so LB28 holds two
    /// of them together and no column width would put a line between them.
    /// </para>
    /// <para>
    /// <see cref="A_dictionary_language_breaks_at_its_spaces_and_nowhere_else_FS06_12"/> makes the
    /// second claim over whole words in four of the nine scripts, against the resolved class. This
    /// one makes it in all nine and against the public surface the consumer will actually call.
    /// </para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(DictionaryScriptSamples))]
    public void Each_dictionary_script_names_itself_and_holds_a_run_together(
        string sample,
        string script,
        string character)
    {
        ArgumentNullException.ThrowIfNull(sample);

        LineBreaker.DictionaryScripts(sample).ShouldBe([script], character);

        string run = sample + sample;

        LineBreaker.Segment(run)
            .ShouldBe([new LineBreakUnit(0, run.Length, Mandatory: false)], character);
    }

    /// <summary>
    /// All 758 of them, not the nine that stand for them: every code point in the
    /// <c>SA</c>-origin table names its script through the public surface, and a run of any one of
    /// them still offers nothing inside.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Each_dictionary_script_names_itself_and_holds_a_run_together"/> takes one letter
    /// per script, which is the right shape for a row a reader checks by hand and leaves 749 code
    /// points sampled rather than measured. Two claims are worth the whole table. The first is that
    /// the walk agrees with the table everywhere â the sampled rows reach exactly one code point
    /// above the BMP, so 51 of Ahom's 52 are otherwise asserted by nothing, and a surrogate step
    /// that was wrong only for the low half of a pair would pass every row above.
    /// </para>
    /// <para>
    /// The second is the premise itself. FS-03 Â§8.5 and FS-06 Â§12 now both state, as the reason
    /// the <c>approximated</c> entry exists, that a run of one of these scripts offers <em>no</em>
    /// interior opportunity; nine doubled letters cannot say that of a table of 758, and the
    /// members most likely to break it are the ones no sample row holds â the vowel signs and tone
    /// marks, which are <c>Mn</c>/<c>Mc</c> in the UCD and therefore the <c>CM</c> half of LB1's
    /// resolution rather than the <c>AL</c> half every sample row exercises. A code point that
    /// admitted a break here would not be a wrong table; it would make the FS sentence false, and
    /// this is the assertion that would say which one.
    /// </para>
    /// <para>
    /// Failures are collected rather than thrown at the first, because "U+0E31 and 40 others" and
    /// "U+0E31" are different findings and the count is what says which.
    /// </para>
    /// </remarks>
    [Fact]
    public void Every_dictionary_code_point_names_its_script_and_holds_a_run_together()
    {
        List<string> wrong = [];
        int measured = 0;
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            string? script = LineBreakProperty.DictionaryScript(codePoint);
            if (script is null)
            {
                continue;
            }

            measured++;
            string one = char.ConvertFromUtf32(codePoint);
            IReadOnlyList<string> named = LineBreaker.DictionaryScripts(one);
            if (named.Count != 1 || !string.Equals(named[0], script, StringComparison.Ordinal))
            {
                wrong.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"U+{codePoint:X4} is {script} in the table and [{string.Join(", ", named)}] through the public surface"));
                continue;
            }

            string run = one + one;
            IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment(run);
            if (units.Count != 1 || units[0] != new LineBreakUnit(0, run.Length, Mandatory: false))
            {
                wrong.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"U+{codePoint:X4} ({script}) doubled offers {units.Count} units, so a dictionary-script run does have an interior opportunity"));
            }
        }

        wrong.ShouldBeEmpty();
        measured.ShouldBe(758);
    }

    /// <summary>
    /// Text this engine breaks correctly names no script, so its cells owe no entry.
    /// </summary>
    /// <remarks>
    /// The negative half of the contract, and the one that decides how often the entry appears: an
    /// <c>approximated</c> occurrence on every wrapped cell in a Latin workbook would say the
    /// engine had approximated something it did not. The two non-Latin rows are the ones a
    /// looser rule would catch by accident — Han is <c>ID</c> and Hebrew is <c>HL</c>, both
    /// broken by rules of the annex rather than by a dictionary it declined to write.
    /// </remarks>
    [Theory]
    [InlineData("", "the empty string, which has no characters to carry a script")]
    [InlineData("Rendlio Sheets renders", "Latin words and the spaces between them")]
    [InlineData("\u4E2D\u6587", "Han — ID, and LB31 breaks between them without a dictionary")]
    [InlineData("\u05D0\u05D1", "Hebrew — HL, which LB21a and LB21b answer for")]
    [InlineData("$1,234.56", "a number, held whole by the Example 7 tailoring")]
    public void Text_this_engine_breaks_correctly_names_no_script(string text, string why)
    {
        LineBreaker.DictionaryScripts(text).ShouldBeEmpty(why);
    }

    /// <summary>
    /// A cell holding two of them names both, once each, in the order they first appear.
    /// </summary>
    /// <remarks>
    /// A glossary column is the shape, and it is why the answer is a list: a <c>detail</c> naming
    /// only the first script found would be true and incomplete. Once each, because the entry is
    /// about the cell rather than about its characters, and in first-appearance order because that
    /// is the only ordering the input decides — anything else would need a comparison, and a
    /// culture-aware one is what FS-00 §3 R4 forbids.
    /// </remarks>
    [Fact]
    public void A_cell_holding_two_of_them_names_both_once_in_first_appearance_order()
    {
        LineBreaker.DictionaryScripts("\u1780 a \u0E01 \u1780").ShouldBe(["Khmer", "Thai"]);
    }

    /// <summary>
    /// An unpaired surrogate is stepped over rather than through.
    /// </summary>
    /// <remarks>
    /// The walk over the string is the same one <see cref="LineBreaker.Segment"/>'s folding pass
    /// makes, and it has the same two boundaries — a lone half is one code unit and a real pair
    /// is two. A walk that mis-stepped here would read the low half of an Ahom letter as a code
    /// point of its own and miss the script, or read past a truncated cell's last code unit.
    /// </remarks>
    [Fact]
    public void An_unpaired_surrogate_does_not_derail_the_walk()
    {
        LineBreaker.DictionaryScripts("\uD800\u0E01").ShouldBe(["Thai"]);
        LineBreaker.DictionaryScripts("\u0E01\uD800").ShouldBe(["Thai"]);
        LineBreaker.DictionaryScripts("\uD800").ShouldBeEmpty();
        LineBreaker.DictionaryScripts("\uDC00").ShouldBeEmpty();
    }

    /// <summary>
    /// The scripts, like the units, do not read the ambient culture.
    /// </summary>
    /// <remarks>
    /// <c>tr-TR</c> for the reason
    /// <see cref="The_units_are_the_same_under_every_culture"/> uses it: the names this returns are
    /// compared and de-duplicated as strings, and a comparison that had gone through the ambient
    /// culture's casing would fold <c>Tai_Le</c> and <c>Tai_Tham</c> differently on a Turkish host
    /// than on any other. A report <c>detail</c> that changed with the box is what FS-00 §3 R4
    /// forbids.
    /// </remarks>
    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void The_scripts_are_the_same_under_every_culture(string culture)
    {
        TestCultures.In(culture, static () =>
            LineBreaker.DictionaryScripts("\u1A20\u0E01\u1780")
                .ShouldBe(["Tai_Tham", "Thai", "Khmer"]));
    }

    /// <summary>
    /// The two number shapes FS-06 §12 names beyond the two the fixture holds, whole.
    /// </summary>
    /// <remarks>
    /// §12 and <see cref="LineBreaker"/>'s own remarks argue the Example 7 tailoring by naming
    /// three strings, and <c>spec/fixtures/TXT/linebreak-uax14</c> pins only the third. These are
    /// the other two, so the sentence that justifies the tailoring is asserted in the words it was
    /// written in: under the annex's default LB25 each of these offers an interior opportunity, and
    /// a narrow column would put part of a number on a line of its own.
    /// </remarks>
    [Theory]
    [InlineData("$(12.35)", "the parenthesised negative — PR, then Example 7's (OP | HY) × NU")]
    [InlineData("2,1234", "the annex's own illustration of what its default LB25 approximates")]
    public void The_number_shapes_FS06_12_names_come_back_whole(string text, string why)
    {
        ArgumentNullException.ThrowIfNull(text);

        LineBreaker.Segment(text)
            .ShouldBe([new LineBreakUnit(0, text.Length, Mandatory: false)], why);
    }

    /// <summary>
    /// Two hard breaks in a row are two units, and the empty line between them is not lost.
    /// </summary>
    /// <remarks>
    /// A blank line inside a wrapped cell is the shape, and it is ordinary — alt-Enter twice. The
    /// interesting unit is the middle one, which is the lone U+000A: it is a unit of length 1
    /// carrying <see cref="LineBreakUnit.Mandatory"/>, so a caller tiling the string gets an empty
    /// line rather than one break where the author wrote two.
    /// </remarks>
    [Fact]
    public void Two_hard_breaks_in_a_row_leave_the_empty_line_between_them()
    {
        LineBreaker.Segment("a\n\nb").ShouldBe(
        [
            new LineBreakUnit(0, 2, Mandatory: true),
            new LineBreakUnit(2, 1, Mandatory: true),
            new LineBreakUnit(3, 1, Mandatory: false),
        ]);
    }

    /// <summary>
    /// A surrogate half at either end of the string is read without stepping past it.
    /// </summary>
    /// <remarks>
    /// The pair test inside the segmenter is <c>index + 1 &lt; text.Length</c>, so the two rows
    /// that would catch an off-by-one in it are a high surrogate as the <em>last</em> code unit —
    /// where a wrong comparison indexes past the end — and a low surrogate as the first, where a
    /// pair test that only looked at the second half would consume a character that is not there.
    /// <see cref="Surrogates_are_kept_whole_and_a_lone_half_is_still_text"/> covers the interior
    /// case; these are the boundaries, and both are reachable from a truncated UTF-16 cell.
    /// </remarks>
    [Fact]
    public void A_lone_surrogate_at_either_end_is_read_without_running_off_the_string()
    {
        LineBreaker.Segment("a\uD800").ShouldBe([new LineBreakUnit(0, 2, Mandatory: false)]);
        LineBreaker.Segment("\uDC00a").ShouldBe([new LineBreakUnit(0, 2, Mandatory: false)]);
    }

    private static IReadOnlyList<string> Units(string text) =>
        [.. LineBreaker.Segment(text).Select(unit => text.Substring(unit.Start, unit.Length))];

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
