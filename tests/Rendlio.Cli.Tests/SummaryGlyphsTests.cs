using System.Text;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Which of FS-10 §6's two forms a run renders in — <see cref="SummaryGlyphs.For"/>, the measurement
/// FS-10 OPEN-2's documented degrade turns on.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="HumanSummaryTests"/> asserts what each form prints once it has been chosen. This file
/// is the choice itself, and it is the half nothing else in the tree reaches: the summary suites
/// hand a form in, <c>CliRun</c>'s host carries the default, and the spawned-binary rows observe the
/// answer for one console — the redirected one — without ever asking the function.
/// </para>
/// <para>
/// The property under test is the one the source states: <b>every</b> glyph the Unicode form can
/// emit has to survive, not a sampled one. The trap is named there in code-page terms — 437 carries
/// <c>→</c> and <c>·</c> and carries neither <c>✘</c> nor <c>⚠</c> — and that code page needs a
/// package this repo may not add, so the shape is reproduced two ways that need none: an in-box
/// encoding that genuinely carries some of the set and not the rest
/// (<see cref="Encoding.Latin1"/>), and an encoding that mangles exactly one nominated glyph
/// (<see cref="Missing"/>), which is what lets every one of the six be named.
/// </para>
/// </remarks>
public sealed class SummaryGlyphsTests
{
    /// <summary>Every glyph <see cref="SummaryGlyphs.Unicode"/> can put on stderr.</summary>
    /// <remarks>
    /// Six and not §6's five: <see cref="SummaryGlyphs.Rendered"/> reaches a diagnose's stderr
    /// exactly as the others do (FS-10 OPEN-14 (d)), so a console that cannot carry it has not
    /// earned this form either — and that is the row a five-glyph round trip would lose.
    /// </remarks>
    public static TheoryData<string> EveryGlyph() =>
    [
        SummaryGlyphs.Unicode.Arrow,
        SummaryGlyphs.Unicode.Approximated,
        SummaryGlyphs.Unicode.Unsupported,
        SummaryGlyphs.Unicode.Attention,
        SummaryGlyphs.Unicode.Separator,
        SummaryGlyphs.Unicode.Rendered,
    ];

    [Fact]
    public void A_host_that_cannot_name_its_encoding_gets_the_fallback()
    {
        // The null case is CliHost's: a platform with no console, or one whose encoding property
        // throws. FS-10 §6's fallback is what a console that cannot answer gets, because the
        // fallback is legible everywhere and §6's own glyphs are not.
        SummaryGlyphs.For(null).ShouldBe(SummaryGlyphs.Ascii);
    }

    [Theory]
    [MemberData(nameof(Unicodes))]
    public void An_encoding_that_carries_all_six_earns_FS10_section_6_own_glyphs(Encoding encoding)
    {
        SummaryGlyphs.For(encoding).ShouldBe(SummaryGlyphs.Unicode);
        SummaryGlyphs.For(encoding).IsUnicode.ShouldBeTrue();
    }

    [Fact]
    public void An_ASCII_console_gets_the_fallback_because_five_of_the_six_are_not_ASCII()
    {
        SummaryGlyphs.For(Encoding.ASCII).ShouldBe(SummaryGlyphs.Ascii);
    }

    [Fact]
    public void An_encoding_carrying_some_of_the_set_is_not_mistaken_for_one_carrying_it()
    {
        // The in-box stand-in for the code page the source names. Latin-1 round-trips two of the six
        // — `~` at 0x7E and `·` at 0xB7 — and represents none of the other four, so an
        // implementation that sampled the wrong pair would call it Unicode-capable and then write
        // three of §6's markers as `?`.
        SummaryGlyphs.For(Encoding.Latin1).ShouldBe(
            SummaryGlyphs.Ascii,
            "an encoding that carries part of the set carries the set for no reader.");

        Carries(Encoding.Latin1, SummaryGlyphs.Unicode.Approximated).ShouldBeTrue();
        Carries(Encoding.Latin1, SummaryGlyphs.Unicode.Separator).ShouldBeTrue();
        Carries(Encoding.Latin1, SummaryGlyphs.Unicode.Arrow).ShouldBeFalse(
            "the fixture only makes its point while Latin-1 is a partial carrier of the set.");
    }

    [Theory]
    [MemberData(nameof(EveryGlyph))]
    public void A_console_that_mangles_any_single_glyph_gets_the_fallback(string glyph)
    {
        // One row per glyph, so the claim is "all six are asked" rather than "at least one is".
        // Without this the round trip could drop any single glyph from its list and stay green:
        // no in-box encoding separates `✘` from `⚠` from `✓`.
        var encoding = new Missing(glyph);

        Carries(encoding, glyph).ShouldBeFalse("the fixture is written to mangle exactly this one.");
        SummaryGlyphs.For(encoding).ShouldBe(
            SummaryGlyphs.Ascii,
            $"a console that cannot carry '{glyph}' would print it as a substitution character.");
    }

    [Fact]
    public void An_encoding_that_throws_rather_than_substituting_is_answered_the_same_way()
    {
        // Encodings can be configured to raise instead of emitting a fallback character. The answer
        // is the one the substituting encodings give by failing the comparison — it cannot carry the
        // glyph — and a thrown EncoderFallbackException reaching Main would be exit 5 for a console
        // that is merely old.
        var strict = Encoding.GetEncoding(
            Encoding.ASCII.WebName,
            EncoderFallback.ExceptionFallback,
            DecoderFallback.ExceptionFallback);

        SummaryGlyphs.For(strict).ShouldBe(SummaryGlyphs.Ascii);
    }

    [Fact]
    public void The_two_forms_answer_IsUnicode_the_way_the_stream_wrapper_reads_them()
    {
        // RendlioCli spends this one bit: the fold is applied exactly when it is false. Asserted
        // because the two constants are the only inputs that decision has.
        SummaryGlyphs.Unicode.IsUnicode.ShouldBeTrue();
        SummaryGlyphs.Ascii.IsUnicode.ShouldBeFalse();
    }

    [Fact]
    public void Every_reading_in_the_fallback_form_is_ASCII()
    {
        // §6 calls it the "plain ASCII fallback", and RE-281 measured what one byte above 0x7F does
        // to a redirected stderr out of a published apphost. A reading that was itself non-ASCII
        // would defeat the fallback on the one console it exists for.
        foreach (string reading in new[]
        {
            SummaryGlyphs.Ascii.Arrow,
            SummaryGlyphs.Ascii.Approximated,
            SummaryGlyphs.Ascii.Unsupported,
            SummaryGlyphs.Ascii.Attention,
            SummaryGlyphs.Ascii.Separator,
            SummaryGlyphs.Ascii.Rendered,
        })
        {
            reading.ShouldNotBeEmpty();
            reading.Where(static character => character > 0x7F).ShouldBeEmpty();
        }
    }

    /// <summary>The in-box encodings that represent every code point.</summary>
    public static TheoryData<Encoding> Unicodes() =>
    [
        Encoding.UTF8,
        Encoding.Unicode,
        Encoding.BigEndianUnicode,
        Encoding.UTF32,
    ];

    /// <summary>Whether one string survives a round trip through an encoding.</summary>
    private static bool Carries(Encoding encoding, string text) =>
        string.Equals(encoding.GetString(encoding.GetBytes(text)), text, StringComparison.Ordinal);

    /// <summary>
    /// UTF-8 with one nominated glyph replaced on the way out — an encoding that carries everything
    /// except the character under test.
    /// </summary>
    /// <remarks>
    /// A test double rather than a real code page, because the code page the source names (437) is
    /// only reachable through <c>System.Text.Encoding.CodePages</c>, and CONTRIBUTING.md makes a new
    /// package an ADR. What is being tested is not a code page anyway: it is that the round trip
    /// asks about every glyph, and an encoding that fails exactly one asks that question directly.
    /// </remarks>
    private sealed class Missing(string glyph) : Encoding
    {
        private readonly char[] _excluded = glyph.ToCharArray();

        public override int GetByteCount(char[] chars, int index, int count) =>
            UTF8.GetByteCount(Substituted(chars, index, count));

        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex) =>
            UTF8.GetBytes(Substituted(chars, charIndex, charCount), 0, charCount, bytes, byteIndex);

        public override int GetCharCount(byte[] bytes, int index, int count) =>
            UTF8.GetCharCount(bytes, index, count);

        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) =>
            UTF8.GetChars(bytes, byteIndex, byteCount, chars, charIndex);

        public override int GetMaxByteCount(int charCount) => UTF8.GetMaxByteCount(charCount);

        public override int GetMaxCharCount(int byteCount) => UTF8.GetMaxCharCount(byteCount);

        private char[] Substituted(char[] chars, int index, int count)
        {
            char[] copy = new char[count];
            Array.Copy(chars, index, copy, 0, count);

            for (int position = 0; position < copy.Length; position++)
            {
                if (Array.IndexOf(_excluded, copy[position]) >= 0)
                {
                    copy[position] = '?';
                }
            }

            return copy;
        }
    }
}
