using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Rendlio.Harness;

/// <summary>
/// FS-07's Fixtures row for <c>PDF/min-text</c>: "PdfPig-extracted text equals source string
/// exactly" — the key assertion of <c>F-PDF-embed-subset</c> and <c>F-PDF-tounicode</c>, made here
/// because PdfPig is a harness-only dependency (<c>spec/dependency-policy.json</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>What is read, and from where.</b> The committed <c>expected.pdf</c> — produced by the engine's
/// emitter and pinned byte for byte by <c>tests/Rendlio.Render.Pdf.Tests</c>, which is what makes an
/// extraction from the committed file an extraction from the emitter's output — and the committed
/// <c>input.ir.json</c>, whose <c>text</c> ops' <c>unicode</c> fields are FS-08 §2 rule 3's
/// logical-order strings, "for ToUnicode CMaps and text diffs". This project references nothing
/// under <c>src/</c>, so the display list is read as JSON rather than through the IR reader.
/// </para>
/// <para>
/// <b>Why the letters are cut into runs by glyph count.</b> PdfPig returns the page's letters in
/// content order, one letter per glyph shown — a ligature is one glyph and one letter, whose value
/// is the whole cluster string the CMap maps it to. The emitter writes one <c>BT…ET</c> per run in
/// op order (FS-07 §4), so the letters of run <em>k</em> are the next <c>glyphs.Length</c> letters
/// after run <em>k − 1</em>'s, and the comparison is exact rather than a word-splitting heuristic's.
/// PdfPig's own <c>TextSequence</c> is not that cut: it advances on every text-showing operator,
/// so the run whose raised glyph is shown alone with <c>Tj</c> between two <c>TJ</c> arrays comes
/// back as three sequences.
/// </para>
/// </remarks>
public sealed class MinTextExtractionTests
{
    private const string Fixture = "PDF/min-text";

    private const string Document = "expected.pdf";

    private const string Input = "input.ir.json";

    /// <summary>FS-06 §11.5's <c>TAG+Family</c> over the family the fixture draws with.</summary>
    private static readonly Regex TaggedCarlito = new("^[A-Z]{6}\\+Carlito$", RegexOptions.CultureInvariant);

    [Fact]
    public void Every_runs_extracted_text_equals_its_source_string_exactly()
    {
        List<SourceRun> runs = SourceRuns();
        runs.Count.ShouldBe(3, "the fixture carries three runs");

        using PdfDocument pdf = Open();
        IReadOnlyList<Letter> letters = pdf.GetPage(1).Letters;

        letters.Count.ShouldBe(runs.Sum(static run => run.GlyphCount), "one letter per glyph shown — the ligature is one glyph and one letter");
        LettersByRun(letters, runs)
            .Select(static run => string.Concat(run.Select(static letter => letter.Value)))
            .ToList()
            .ShouldBe(runs.Select(static run => run.Unicode).ToList());

        // And the page as a whole, which is what a select-all and copy gives back.
        string.Concat(letters.Select(static letter => letter.Value)).ShouldBe(string.Concat(runs.Select(static run => run.Unicode)));
    }

    [Fact]
    public void The_document_has_one_page_at_the_inputs_size()
    {
        using PdfDocument pdf = Open();
        using var input = JsonDocument.Parse(File.ReadAllBytes(HarnessRepoPaths.SpecFixtureFile(Fixture, Input)));
        JsonElement page = input.RootElement.GetProperty("pages")[0];

        pdf.NumberOfPages.ShouldBe(1);
        pdf.GetPage(1).Width.ShouldBe(page.GetProperty("widthPt").GetDouble(), 0.001);
        pdf.GetPage(1).Height.ShouldBe(page.GetProperty("heightPt").GetDouble(), 0.001);
    }

    [Fact]
    public void Every_letter_is_drawn_with_the_tagged_subset_of_Carlito()
    {
        using PdfDocument pdf = Open();
        IReadOnlyList<Letter> letters = pdf.GetPage(1).Letters;

        letters.ShouldNotBeEmpty();
        foreach (Letter letter in letters)
        {
            (letter.FontName ?? string.Empty).ShouldMatch(TaggedCarlito.ToString(), $"letter '{letter.Value}'");
        }

        letters.Select(static letter => letter.FontName).Distinct().Count().ShouldBe(1, "one face, one subset, one tag");
    }

    [Fact]
    public void The_ligature_comes_back_as_the_two_letters_it_was_typed_as()
    {
        // FS-06 §11.6's lead-glyph rule through a reader: "Profit" is five glyphs, and the one that
        // is the fi ligature carries a two-character value in the CMap.
        List<SourceRun> runs = SourceRuns();
        using PdfDocument pdf = Open();
        List<Letter> profit = LettersByRun(pdf.GetPage(1).Letters, runs)[1];

        profit.Count.ShouldBe(5);
        profit.Select(static letter => letter.Value).ShouldContain("fi");
        string.Concat(profit.Select(static letter => letter.Value)).ShouldBe("Profit");
    }

    [Fact]
    public void The_raised_glyphs_baseline_is_where_its_dy_puts_it_and_the_others_sit_on_the_runs()
    {
        // FS-07 §4: a glyph with dy ≠ 0 starts a fresh Tm at its absolute position, so a reader sees
        // it on a baseline of its own — 3 pt below the run's, +y down in the IR, −3 in PDF space.
        List<SourceRun> runs = SourceRuns();
        SourceRun raised = runs[2];
        raised.Unicode.ShouldBe("H2O");
        raised.GlyphDy.ShouldBe([0.0, 3.0, 0.0]);

        using PdfDocument pdf = Open();
        Page page = pdf.GetPage(1);
        List<Letter> letters = LettersByRun(page.Letters, runs)[2];

        letters.Count.ShouldBe(3);
        letters[0].StartBaseLine.Y.ShouldBe(page.Height - raised.YBaselinePt, 0.001);
        letters[1].StartBaseLine.Y.ShouldBe(page.Height - (raised.YBaselinePt + 3.0), 0.001);
        letters[2].StartBaseLine.Y.ShouldBe(page.Height - raised.YBaselinePt, 0.001);
        letters[0].StartBaseLine.X.ShouldBe(raised.XPt, 0.001);
        letters[0].PointSize.ShouldBe(raised.SizePt, 0.001);
    }

    [Fact]
    public void The_first_run_starts_at_the_origin_the_input_states()
    {
        List<SourceRun> runs = SourceRuns();

        using PdfDocument pdf = Open();
        Page page = pdf.GetPage(1);
        Letter first = LettersByRun(page.Letters, runs)[0][0];

        first.StartBaseLine.X.ShouldBe(runs[0].XPt, 0.001);
        first.StartBaseLine.Y.ShouldBe(page.Height - runs[0].YBaselinePt, 0.001);
    }

    private static PdfDocument Open() =>
        PdfDocument.Open(File.ReadAllBytes(HarnessRepoPaths.SpecFixtureFile(Fixture, Document)));

    /// <summary>The page's letters cut into runs: the next <c>GlyphCount</c> letters, per run, in content order.</summary>
    private static List<List<Letter>> LettersByRun(IReadOnlyList<Letter> letters, IReadOnlyList<SourceRun> runs)
    {
        List<List<Letter>> byRun = [];
        int next = 0;
        foreach (SourceRun run in runs)
        {
            byRun.Add([.. letters.Skip(next).Take(run.GlyphCount)]);
            next += run.GlyphCount;
        }

        next.ShouldBe(letters.Count, "the runs' glyph counts account for every letter on the page");
        return byRun;
    }

    /// <summary>The <c>text</c> ops of the committed input, in paint order.</summary>
    private static List<SourceRun> SourceRuns()
    {
        using var input = JsonDocument.Parse(File.ReadAllBytes(HarnessRepoPaths.SpecFixtureFile(Fixture, Input)));
        List<SourceRun> runs = [];
        foreach (JsonElement op in input.RootElement.GetProperty("pages")[0].GetProperty("ops").EnumerateArray())
        {
            if (op.GetProperty("op").GetString() != "text")
            {
                continue;
            }

            runs.Add(new SourceRun(
                op.GetProperty("unicode").GetString() ?? string.Empty,
                op.GetProperty("xPt").GetDouble(),
                op.GetProperty("yBaselinePt").GetDouble(),
                op.GetProperty("sizePt").GetDouble(),
                op.GetProperty("glyphs").EnumerateArray().Select(static glyph => glyph.GetProperty("dyPt").GetDouble()).ToList()));
        }

        return runs;
    }

    /// <summary>One <c>text</c> op as the committed input states it.</summary>
    private sealed record SourceRun(string Unicode, double XPt, double YBaselinePt, double SizePt, IReadOnlyList<double> GlyphDy)
    {
        /// <summary>How many glyphs the run shows — and therefore how many letters a reader gives back for it.</summary>
        public int GlyphCount => GlyphDy.Count;

        /// <summary>The text, spelled invariantly for a message.</summary>
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"'{Unicode}' at ({XPt}, {YBaselinePt})");
    }
}
