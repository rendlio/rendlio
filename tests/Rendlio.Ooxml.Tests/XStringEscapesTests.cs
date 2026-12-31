namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §5's <c>_xHHHH_</c> escape grammar as a unit (ECMA-376 Part 1 §22.9.2.19,
/// <c>ST_Xstring</c>). The workbook-level version of this lives in
/// <see cref="RichTextFixtureTests"/>; here are the shapes it would be uneconomical to put in a
/// fixture — every boundary of the four-digit window, and the one case a two-pass decoder gets
/// wrong.
/// </summary>
public sealed class XStringEscapesTests
{
    public static TheoryData<string, string, string> Cases => new()
    {
        // encoded, decoded, what it pins
        { "plain", "plain", "no underscore at all" },
        { string.Empty, string.Empty, "the empty string" },
        { "_x0041_", "A", "an escape that is the whole string" },
        { "_x0061_", "a", "lower-case output" },
        { "_x004a__x00e9_", "Jé", "lower-case hex digits, twice running" },
        { "_x004A__x00E9_", "Jé", "upper-case hex digits give the same characters" },
        { "a_x0041_b", "aAb", "an escape between ordinary characters" },
        { "_x0041_tail", "Atail", "an escape at the start" },
        { "head_x0041_", "headA", "an escape at the end" },
        { "_x0000_", "\0", "the bottom of the four-digit window" },
        { "_xFFFF_", "￿", "the top of it" },
        { "_xffff_", "￿", "the top of it, lower case" },

        // §5's reason for spelling the algorithm out. A second pass over the output of the first
        // would decode the residue and produce "A".
        { "_x005F_x0041_", "_x0041_", "the literal-escape interplay" },
        { "_x005F__x0041_", "_A", "an escaped underscore then a real escape" },
        { "_x005F__x005F_", "__", "two escaped underscores" },
        { "_x005F_", "_", "the escaped underscore alone" },
        { "_x005f_x0041_", "_x0041_", "the same interplay with lower-case hex digits" },
        { "_x0041__", "A_", "the character after an escape is not part of it" },

        // Near-misses. Every one of these stays literal, character for character.
        { "_xZZZZ_", "_xZZZZ_", "digits outside hex" },
        { "_x00G0_", "_x00G0_", "one digit outside hex" },
        { "_x12_", "_x12_", "two digits instead of four" },
        { "_x00123_", "_x00123_", "five digits" },
        { "_X0041_", "_X0041_", "an upper-case x is not the escape" },
        { "_x0041", "_x0041", "no trailing underscore" },
        { "_x004", "_x004", "a tail shorter than the window" },
        { "_x", "_x", "the marker alone" },
        { "_", "_", "an underscore alone" },
        { "__x0041_", "_A", "a bare underscore then an escape" },
        { "snake_case_name", "snake_case_name", "ordinary underscores in ordinary text" },

        // The scan resumes one character on from a marker that did not match, so the escape
        // starting inside it is still found: "_x" is emitted, then "_x0041_" decodes.
        { "_x_x0041_", "_xA", "a failed marker does not swallow the escape inside it" },

        // The trailing underscore belongs to the escape that consumed it, so what follows is six
        // ordinary characters rather than another escape missing its opener.
        { "_x0041_x0042_", "Ax0042_", "the residue of one escape cannot start another" },

        // Two escapes forming one astral character: §5 says emit the code unit, so the pair
        // survives as a pair.
        { "_xD83D__xDE00_", "😀", "a surrogate pair spelled as two escapes" },

        // The scan indexes UTF-16 code units, which is the unit an escape names, so an
        // astral character beside one is neither split nor stepped over. A rewrite that
        // iterated runes instead would put the four-digit window one code unit out here.
        { "\U0001F600_x0041_", "\U0001F600A", "an astral character before an escape" },
        { "_x0041_\U0001F600", "A\U0001F600", "an astral character after one" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_grammar_decodes_as_FS_01_5_states(string encoded, string decoded, string pins)
    {
        XStringEscapes.Decode(encoded).ShouldBe(decoded, pins);
        XStringEscapes.DecodedLength(encoded).ShouldBe(decoded.Length, pins);
    }

    [Fact]
    public void Text_with_no_underscore_is_returned_unchanged_and_uncopied()
    {
        // Not a micro-optimisation to be tidy about: a shared-string table runs to two million
        // entries (FS-12 §5) and almost none of them hold an escape, so the common path has to be
        // free. Reference equality is the only way to assert that it is.
        const string text = "an ordinary label";

        XStringEscapes.Decode(text).ShouldBeSameAs(text);
    }

    [Fact]
    public void An_unpaired_surrogate_is_neither_repaired_nor_refused()
    {
        // Decode is a pure text transform, not a Unicode validator. Its own case rather
        // than a Cases row: a lone surrogate in a theory argument reaches the xUnit display
        // name, which the TRX logger then has to write into XML.
        XStringEscapes.Decode("\uD83D_x0041_").ShouldBe("\uD83DA");
        XStringEscapes.Decode("_x0041_\uDE00").ShouldBe("A\uDE00");
    }

    [Fact]
    public void A_null_input_is_refused_rather_than_returned()
    {
        Should.Throw<ArgumentNullException>(() => XStringEscapes.Decode(null!));
    }

    [Fact]
    public void A_long_run_of_escapes_decodes_in_one_pass()
    {
        // The loop's index arithmetic is the whole implementation, so one case exercises it past
        // any plausible buffer boundary rather than at three characters.
        const int repeats = 5_000;
        string encoded = string.Concat(Enumerable.Repeat("_x0041__x005F_", repeats));

        XStringEscapes.Decode(encoded).ShouldBe(string.Concat(Enumerable.Repeat("A_", repeats)));
    }
}
