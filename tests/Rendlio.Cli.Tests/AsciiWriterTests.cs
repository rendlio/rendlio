namespace Rendlio.Cli.Tests;

/// <summary>
/// The fold a line leaves this binary through when the console has not been shown to carry FS-10
/// §6's own glyphs — §6's "plain ASCII fallback", applied to the whole stream.
/// </summary>
/// <remarks>
/// <para>
/// It matters because most of what the FS-10 §6 summary prints is not this project's prose: the
/// compat report's <c>detail</c> strings and warning templates are the FS's own, carry <c>§</c> and
/// em dashes by the hundred, and belong to a dozen modules. A per-string discipline cannot hold for
/// them; a fold on the way out can.
/// </para>
/// <para>
/// Whether the fold is applied at all is <see cref="SummaryGlyphs.For"/>'s measurement, spent in
/// <c>RendlioCli</c> — see <see cref="SummaryGlyphsTests"/> for that half. FS-10 <b>OPEN-2</b> still
/// owns the Windows console question this degrades for.
/// </para>
/// </remarks>
public sealed class AsciiWriterTests
{
    /// <summary>
    /// Each glyph <see cref="SummaryGlyphs.Unicode"/> can emit, paired with the reading
    /// <see cref="SummaryGlyphs.Ascii"/> gives it.
    /// </summary>
    /// <remarks>
    /// Five of the six. <see cref="SummaryGlyphs.Separator"/> is the stated exception — the fallback
    /// form reads <c>·</c> as <c>|</c> because a middle dot separates three clauses on §6's last
    /// line and <c>.</c> would run into the file names on either side of it, where this table folds
    /// it to <c>.</c> for the prose it appears in. Its row is the <c>"exit 2 · docs"</c> line above.
    /// </remarks>
    public static TheoryData<string, string> EveryGlyph()
    {
        var pairs = new TheoryData<string, string>();
        pairs.Add(SummaryGlyphs.Unicode.Arrow, SummaryGlyphs.Ascii.Arrow);
        pairs.Add(SummaryGlyphs.Unicode.Approximated, SummaryGlyphs.Ascii.Approximated);
        pairs.Add(SummaryGlyphs.Unicode.Unsupported, SummaryGlyphs.Ascii.Unsupported);
        pairs.Add(SummaryGlyphs.Unicode.Attention, SummaryGlyphs.Ascii.Attention);
        pairs.Add(SummaryGlyphs.Unicode.Rendered, SummaryGlyphs.Ascii.Rendered);
        return pairs;
    }

    [Theory]
    [InlineData("FS-01 §4.9", "FS-01 section 4.9")]
    [InlineData("a — b", "a - b")]
    [InlineData("a – b", "a - b")]
    [InlineData("'quoted'", "'quoted'")]
    [InlineData("“quoted”", "\"quoted\"")]
    [InlineData("a → b", "a -> b")]
    [InlineData("exit 2 · docs", "exit 2 . docs")]
    [InlineData("more…", "more...")]
    [InlineData("2 × 3", "2 x 3")]
    [InlineData("n ≤ 5", "n <= 5")]
    [InlineData("bg × (1−c)", "bg x (1-c)")]
    [InlineData("a:xfrm/@rot (30°) not applied", "a:xfrm/@rot (30 degrees) not applied")]
    [InlineData("plain ascii", "plain ascii")]
    public void The_characters_this_repos_prose_uses_have_readings(string text, string expected) =>
        AsciiWriter.Fold(text).ShouldBe(expected);

    [Theory]
    [MemberData(nameof(EveryGlyph))]
    public void Every_glyph_the_summary_can_print_has_a_row_here(string glyph, string reading)
    {
        // A glyph with no row becomes AsciiWriter.Replacement, and the path is real: the FS-10 §6
        // markers reach report prose and warning templates as well as the summary's own lines — the
        // middle dot arrived in this table for exactly that reason.
        //
        // Asserted against SummaryGlyphs.Ascii rather than against a literal, because the fallback
        // form documents its readings as being this table's: a line that reached the fold and a line
        // rendered in the fallback have to be the same bytes, and pinning both sides to one source
        // is what keeps them so.
        AsciiWriter.Fold(glyph).ShouldBe(
            reading,
            $"'{glyph}' folds to something other than the fallback form's reading of it.");
        AsciiWriter.Fold(glyph).ShouldNotContain(
            AsciiWriter.Replacement,
            $"'{glyph}' has no row in the readings table.");
    }

    [Theory]
    [InlineData("Ünité", "Unite")]
    [InlineData("Ångström", "Angstrom")]
    [InlineData("naïve", "naive")]
    public void A_letter_survives_the_fold_even_when_its_diacritic_does_not(string text, string expected)
    {
        // A sheet name is workbook-controlled and reaches the summary through a location, so the
        // fold has to keep it legible rather than replace it wholesale. The exact bytes are in the
        // report beside it, which is the artefact a machine reads.
        AsciiWriter.Fold(text).ShouldBe(expected);
    }

    [Fact]
    public void A_character_with_no_ascii_form_becomes_the_replacement()
    {
        AsciiWriter.Fold("中文").ShouldBe(
            new string(AsciiWriter.Replacement, 2),
            "a CJK sheet name has no ASCII reading; the report carries the exact one.");
    }

    [Fact]
    public void An_ascii_string_is_returned_unchanged()
    {
        const string Untouched = "{\"mode\":\"diagnose\",\"pages\":{\"count\":0}}";

        AsciiWriter.Fold(Untouched).ShouldBeSameAs(
            Untouched,
            "a report read back through '--report -' is already ASCII (FS-10 §7.1 rule 2), so the "
            + "fold must not rebuild it — and must not be able to corrupt it.");
    }

    [Fact]
    public void Everything_written_through_it_is_ascii()
    {
        using var inner = new StringWriter();
        using (var folded = new AsciiWriter(inner))
        {
            folded.Write("§1 ");
            folded.Write('—');
            folded.WriteLine(" façade");
            folded.WriteLine();
            folded.WriteLine((string?)null);
        }

        string written = inner.ToString();

        written.ShouldAllBe(static character => character <= 0x7F);
        written.ShouldContain("section 1 - facade");
    }

    [Fact]
    public void It_does_not_close_the_writer_it_wraps()
    {
        // RendlioCli disposes it (CA2000) and the process's stderr has to survive that.
        using var inner = new StringWriter();
        using (var folded = new AsciiWriter(inner))
        {
            folded.Write("before");
        }

        inner.Write(" after");
        inner.ToString().ShouldBe("before after");
    }

    [Fact]
    public void Null_is_refused()
    {
        Should.Throw<ArgumentNullException>(static () => new AsciiWriter(null!));
        Should.Throw<ArgumentNullException>(static () => AsciiWriter.Fold(null!));
    }
}
