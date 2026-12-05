using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// Holds <see cref="PdfWarnings"/> to the rows of FS-07's own warning-code table that <em>this</em>
/// module owns: the same codes, the same wording, and the severities the table assigns them.
/// </summary>
/// <remarks>
/// <para>
/// The table exists so that a code always reads the same way (FS-09 §6), so a template edited in one
/// of the two places and not the other is exactly the drift worth a gate. The rows are parsed out of
/// the FS rather than transcribed here — a transcription checked against a transcription agrees with
/// itself whatever either says. Same shape, and same reason, as
/// <c>tests/Rendlio.Text.Tests/TextWarningsTests.cs</c>.
/// </para>
/// <para>
/// <b>FS-07's block is published in two tables, and this one is half of it.</b> FS-00 §8 gives the
/// whole of <c>W7xxx</c> to FS-07 and FS-00 §4 makes the two back-ends siblings that must not
/// reference each other, so the raster front publishes its own rows in
/// <c>Rendlio.Render.Png.PngWarnings</c> — a type this project cannot name. <see cref="NotOwned"/>
/// is therefore a literal list of the codes this module deliberately does not register, and the
/// <em>partition</em> — that every FS row is claimed by exactly one of the two, and no row by both
/// — is asserted where both are visible: <c>tests/Rendlio.Render.Png.Tests</c> links each
/// back-end for FS-07's <c>PNG/pdf-raster-agreement</c> row, and
/// <c>Fs07PngWarningTableTests.Every_FS_07_row_is_registered_by_exactly_one_of_the_two_back_ends</c>
/// is the census. What is still complete here is this half: a row this module <em>should</em> own
/// and does not still reds below, because the list of the ones it should not is literal.
/// </para>
/// </remarks>
public sealed partial class Fs07WarningTableTests
{
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    private const string WarningsHeading = "## Warning codes";

    /// <summary>The severity FS-07's table states for each code, checked against the FS below.</summary>
    private static readonly (string Code, string Severity)[] Severities =
    [
        (PdfWarnings.OutputSizeBudgetExceeded, "warn"),
        (PdfWarnings.NotdefSubstituted, "info"),
        (PdfWarnings.ImageTranscoded, "info"),
        (PdfWarnings.NotdefOutlineUnavailable, "warn"),
        (PdfWarnings.ImageNotDrawn, "warn"),
    ];

    /// <summary>
    /// The FS-07 rows this module deliberately does not register, because the raster back-end does
    /// (see the type's remarks).
    /// </summary>
    /// <remarks>
    /// Literal rather than derived, and that is the point: a row added to FS-07 that nobody claims
    /// is a code no module can format, and the way this file can tell that from "a row the sibling
    /// owns" is that the sibling's rows are written down. W7005 is the raster fallback of §11's
    /// <c>Image</c> row — <c>PngWarnings.ImageNotDrawn</c>.
    /// </remarks>
    private static readonly string[] NotOwned = ["W7005"];

    /// <summary>A named hole in an FS message template, e.g. <c>{sizeMB}</c>.</summary>
    [GeneratedRegex(@"\{[^{}]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex NamedHole();

    [Fact]
    public void The_table_carries_every_FS_07_row_and_no_others()
    {
        List<(string Code, string Severity, string Template)> rows = Rows();

        // Both cardinals are pinned on purpose: derived from Severities.Length or from NotOwned
        // they would be satisfied by editing those, and these assertions exist to make a row added
        // to the FS an edit here rather than a silent widening. Six rows since §6's image table
        // landed W7006, of which one is the sibling back-end's: W7005 is deliberately NOT this
        // table's, because FS-00 §8 gives the whole W7xxx block to FS-07 while FS-00 §4 keeps the
        // two back-ends from sharing a table, so that row arrives with the raster front and this
        // table stays the PDF half. PdfWarnings' remarks carry the argument. Assert.Single is
        // xUnit2013's spelling of the second cardinal, and it reddens on a second entry exactly as
        // the literal did.
        Assert.Equal(6, rows.Count);
        Assert.Single(NotOwned);
        Assert.Equal(rows.Count - NotOwned.Length, Severities.Length);

        foreach ((string code, _, string template) in rows)
        {
            if (NotOwned.Contains(code, StringComparer.Ordinal))
            {
                // Not this module's to spell, and asserted as not: a code the raster front owns
                // that this table had also registered would be the double claim Combine throws on.
                Assert.False(PdfWarnings.Messages.Contains(code), code);
                continue;
            }

            Assert.True(PdfWarnings.Messages.Contains(code), code);
            Assert.Equal(template, PdfWarnings.Messages.Format(code, Arguments(template)));
        }

        // And nothing beyond them: a code registered here that FS-07 does not publish would be a
        // sentence no document owns.
        //
        // "Registered" here means declared as a constant on PdfWarnings, because that is as far as
        // the reach goes: WarningMessageTable publishes Contains, Format and Combine and no key
        // enumeration, so a further WarningMessageDefinition handed to Create without a constant
        // beside it is invisible to this loop. Closing that would mean widening either the table's
        // surface or this module's for a test, which is the trade FS-09 §6 does not ask for — the
        // wording still has to come from the table, and it does. The ceiling is recorded rather
        // than papered over.
        foreach (string code in RegisteredCodes())
        {
            Assert.Contains(code, rows.Select(row => row.Code));
            Assert.DoesNotContain(code, NotOwned);
        }
    }

    [Fact]
    public void The_registered_codes_are_the_ones_the_module_declares()
    {
        // The reflection sweep below is what makes the "and no others" half of the test above
        // non-vacuous, so it has to find something. A renamed constant would otherwise empty it.
        Assert.Equal(
            [
                PdfWarnings.OutputSizeBudgetExceeded,
                PdfWarnings.NotdefSubstituted,
                PdfWarnings.ImageTranscoded,
                PdfWarnings.NotdefOutlineUnavailable,
                PdfWarnings.ImageNotDrawn,
            ],
            RegisteredCodes().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_registered_code_is_in_the_FS_07_range()
    {
        // FS-00 §8 gives W7xxx — PDF and PNG output — to FS-07. A code outside it belongs to another
        // module's table, and Combine would then throw at composition rather than here.
        foreach (string code in RegisteredCodes())
        {
            Assert.True(WarningMessageTable.CodePattern().IsMatch(code), code);
            int number = int.Parse(code[1..], CultureInfo.InvariantCulture);
            Assert.InRange(number, 7000, 7999);
        }
    }

    [Fact]
    public void Every_row_this_module_does_not_own_is_still_an_FS_07_row()
    {
        // NotOwned is a literal list, so it can go stale in the other direction: a code retired
        // from FS-07 and left here would quietly excuse this module from a row that no longer
        // exists, and the count above would still add up. The partition census in
        // tests/Rendlio.Render.Png.Tests is what checks the sibling really registers them.
        string[] codes = [.. Rows().Select(row => row.Code)];

        foreach (string code in NotOwned)
        {
            Assert.Contains(code, codes);
        }
    }

    [Fact]
    public void The_severities_FS_07_states_are_the_ones_this_module_assumes()
    {
        List<(string Code, string Severity, string Template)> rows = Rows();

        foreach ((string code, string severity) in Severities)
        {
            Assert.Equal(
                severity,
                rows.Single(row => string.Equals(row.Code, code, StringComparison.Ordinal)).Severity);
        }
    }

    [Fact]
    public void Every_template_formats_with_the_arguments_its_holes_imply()
    {
        // WarningMessageTable.Format runs every template through string.Format, including the
        // no-argument case, so an unescaped brace is a FormatException at the moment a warning is
        // raised — in production, at the least convenient time. Rendering every one here is what
        // moves that to now. W7003's arrow is part of the wording and has to survive the round trip,
        // and W7004's `--format pdf` is a remedy FS-00 §10 requires a message to carry.
        Assert.Equal(
            "Output PDF is 63.4 MB (budget 50 MB); consider --dpi/image-heavy input review.",
            PdfWarnings.Messages.Format(PdfWarnings.OutputSizeBudgetExceeded, ["63.4"]));

        Assert.Equal(
            "7 missing glyph(s) drawn as placeholder boxes to satisfy PDF/A-2b (.notdef forbidden).",
            PdfWarnings.Messages.Format(PdfWarnings.NotdefSubstituted, [7]));

        Assert.Equal(
            "Image '3' transcoded (CMYK JPEG → RGB Flate).",
            PdfWarnings.Messages.Format(PdfWarnings.ImageTranscoded, [3, "CMYK JPEG", "RGB Flate"]));

        Assert.Equal(
            "2 missing glyph(s) omitted: PDF/A-2b forbids a .notdef reference and this font's CFF "
            + "outlines cannot be drawn as a placeholder; --format pdf shows them.",
            PdfWarnings.Messages.Format(PdfWarnings.NotdefOutlineUnavailable, [2]));

        Assert.Equal(
            "Image '4' not drawn: its bytes could not be decoded.",
            PdfWarnings.Messages.Format(
                PdfWarnings.ImageNotDrawn,
                [4, PdfWarnings.ImageNotDrawnReasons(PdfImageFallback.Undecodable)]));
    }

    [Fact]
    public void Every_fallback_cause_has_a_phrase_and_the_non_cause_has_none()
    {
        // FS-09 §6 keeps a warning's wording in the table, so W7006's second hole takes a published
        // phrase per cause and never a call site's string. A PdfImageFallback member added without
        // one would reach a user as an empty clause; PdfImageFallback.None is not a cause and is
        // asserted to be refused rather than worded, because a fallback phrase for an image that
        // WAS drawn would be a sentence no decision produced.
        foreach (PdfImageFallback fallback in Enum.GetValues<PdfImageFallback>())
        {
            if (fallback == PdfImageFallback.None)
            {
                Assert.Throws<ArgumentOutOfRangeException>(
                    () => PdfWarnings.ImageNotDrawnReasons(fallback));
                continue;
            }

            string phrase = PdfWarnings.ImageNotDrawnReasons(fallback);

            Assert.NotEmpty(phrase);
            Assert.StartsWith("it", phrase, StringComparison.Ordinal);
            Assert.DoesNotContain('.', phrase);
        }

        // And the sweep found something, so the loop is not vacuous.
        Assert.Equal(8, Enum.GetValues<PdfImageFallback>().Length);
    }

    [Fact]
    public void Registering_the_table_twice_is_refused() =>
        // Later children of this front emit these codes; they never re-publish the rows. This is what
        // makes that a rule rather than a convention.
        Assert.Throws<ArgumentException>(() => PdfWarnings.Messages.Combine(PdfWarnings.Messages));

    [Fact]
    public void The_table_composes_with_another_module_that_owns_a_range()
    {
        // FS-00 §8 partitions the ranges and Combine throws rather than picking a winner, so this is
        // the cheapest possible check that FS-07's block does not overlap a neighbour's.
        WarningMessageTable composed = PdfWarnings.Messages.Combine(WarningMessageTable.Create(
            [new("W5001", "a neighbouring module's row")]));

        Assert.True(composed.Contains(PdfWarnings.OutputSizeBudgetExceeded));
        Assert.True(composed.Contains("W5001"));
    }

    /// <summary>Every code <see cref="PdfWarnings"/> declares as a constant.</summary>
    /// <returns>The codes.</returns>
    private static IReadOnlyList<string> RegisteredCodes() =>
        [.. typeof(PdfWarnings)
            .GetFields()
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Where(value => WarningMessageTable.CodePattern().IsMatch(value))];

    /// <summary>FS-07's warning-code table, row by row.</summary>
    /// <returns>Code, severity and template per row, in FS order.</returns>
    private static List<(string Code, string Severity, string Template)> Rows()
    {
        string markdown = SpecFixtures.ReadRepositoryText(Fs07).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = markdown.IndexOf(WarningsHeading, StringComparison.Ordinal);
        Assert.True(start >= 0, WarningsHeading + " is missing from " + Fs07);

        int end = markdown.IndexOf("\n## ", start + WarningsHeading.Length, StringComparison.Ordinal);
        string section = end < 0 ? markdown[start..] : markdown[start..end];

        List<(string Code, string Severity, string Template)> rows = [];
        foreach (string line in section.Split('\n'))
        {
            string[] cells = line.Split('|');
            if (cells.Length < 5)
            {
                continue;
            }

            string code = cells[1].Trim();
            if (!WarningMessageTable.CodePattern().IsMatch(code))
            {
                continue;
            }

            rows.Add((code, cells[2].Trim(), cells[3].Trim()));
        }

        return rows;
    }

    /// <summary>
    /// The arguments that fill one FS template: its named holes, in order, spelled as themselves.
    /// </summary>
    /// <remarks>
    /// Filling each hole with its own name is what makes the comparison a comparison of wording: the
    /// registered template and the FS template render to the same sentence only if the literal text
    /// between the holes, and the order of the holes, both match.
    /// </remarks>
    /// <param name="template">The FS template.</param>
    /// <returns>One argument per hole.</returns>
    private static IReadOnlyList<object?> Arguments(string template) =>
        [.. NamedHole().Matches(template).Select(match => (object?)match.Value)];
}
