namespace Rendlio.Cli.Tests;

/// <summary>
/// The fold every line leaves this binary through — FS-10 §6's "plain ASCII fallback", applied
/// unconditionally because whether a console has Unicode is FS-10 OPEN-2.
/// </summary>
/// <remarks>
/// It matters because most of what the FS-10 §6 summary prints is not this project's prose: the
/// compat report's <c>detail</c> strings and warning templates are the FS's own, carry <c>§</c> and
/// em dashes by the hundred, and belong to a dozen modules. A per-string discipline cannot hold for
/// them; a fold on the way out can.
/// </remarks>
public sealed class AsciiWriterTests
{
    [Theory]
    [InlineData("FS-01 §4.9", "FS-01 section 4.9")]
    [InlineData("a — b", "a - b")]
    [InlineData("a – b", "a - b")]
    [InlineData("'quoted'", "'quoted'")]
    [InlineData("“quoted”", "\"quoted\"")]
    [InlineData("a → b", "a -> b")]
    [InlineData("more…", "more...")]
    [InlineData("2 × 3", "2 x 3")]
    [InlineData("n ≤ 5", "n <= 5")]
    [InlineData("plain ascii", "plain ascii")]
    public void The_characters_this_repos_prose_uses_have_readings(string text, string expected) =>
        AsciiWriter.Fold(text).ShouldBe(expected);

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
