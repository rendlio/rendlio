using System.Globalization;
using System.Text;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §6's shaping never reads the ambient culture.
/// </summary>
/// <remarks>
/// <para>
/// The §1 counterpart is <see cref="FontResolutionCultureTests"/>, and this is the other half of
/// the same rule over different surfaces. Resolution compares text; shaping produces
/// <em>numbers</em> — the advances and offsets FS-06 §6.6's formula computes, the missing-glyph
/// count W5004 carries — and a number is the thing a culture spells differently. Under
/// <c>de-DE</c> a double written through the ambient culture reads <c>5,5</c> where the canonical
/// serializer must write <c>5.5</c>, and FS-08 §6's canonical form is a byte contract: a golden
/// written on one machine has to load on another (FS-00 §3 R4).
/// </para>
/// <para>
/// Both cultures, because they fail differently. <c>de-DE</c> is the comma decimal separator, the
/// one that reaches every advance in the IR. <c>tr-TR</c> is the dotted/dotless i, which reaches
/// the family names the §6.4 chain puts in <c>fonts[]</c>, in <c>fonts.substitutions[]</c> and
/// inside W5003's sentence — so a fold or a case conversion that went through the ambient culture
/// on the shaping side would show here rather than only in §1's suite.
/// </para>
/// <para>
/// The assertion is a whole-output diff rather than a list of fields, for the reason
/// <c>FontResolutionCultureTests.The_whole_report_is_the_same_under_every_culture</c> is: a named
/// field is a field someone thought of, and the failure mode here is a <c>ToString</c> nobody
/// thought of.
/// </para>
/// </remarks>
public sealed class ShapingCultureTests
{
    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void The_canonical_IR_is_the_same_under_every_culture(string culture)
    {
        byte[] invariant = TestCultures.In(CultureInfo.InvariantCulture.Name, ShapeToCanonicalIr);

        TestCultures.In(culture, () => ShapeToCanonicalIr().ShouldBe(invariant));
    }

    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void The_whole_shaping_report_is_the_same_under_every_culture(string culture)
    {
        string invariant = TestCultures.In(CultureInfo.InvariantCulture.Name, ShapeAndDescribeReport);

        TestCultures.In(culture, () => ShapeAndDescribeReport().ShouldBe(invariant));
    }

    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void W5004s_count_is_spelled_the_same_under_every_culture(string culture)
    {
        // Named on its own as well as inside the report diff above, because this is the one hole in
        // an FS-06 message that carries a number rather than a name: W5004's "{0} character(s)".
        // A count formatted through the ambient culture is the shape of bug that only a culture
        // with different digits or grouping would ever show.
        string message = TestCultures.In(culture, () =>
        {
            using var run = new ShaperRun(TestOptions.Default);
            run.Shaper.ShapeCell([[ShapedRuns.Of("中文中")]], TestLocations.Cell);
            return run.Warnings(TextWarnings.MissingGlyphs).ShouldHaveSingleItem().Message;
        });

        message.ShouldBe(
            "3 character(s) in Fonts!A1 have no glyph in any available font; rendered as placeholder.");
    }

    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void W5005_and_its_feature_entry_are_the_same_under_every_culture(string culture)
    {
        // FS-06 §6.3's report is the other sentence this module publishes about a cell rather than
        // about a font, and the whole-report diff above never reaches it: neither ShapeToCanonicalIr
        // nor ShapeAndDescribeReport shapes a character with Bidi_Class R or AL, so §6.3's warning
        // and its `unsupported` detail are outside both. The detection itself cannot read a culture
        // — it is a binary search over committed integers — but the two strings it publishes travel
        // through the same templates and the same serializer as W5003's, which is where a fold or a
        // ToString would show.
        (string Message, string? Detail, byte[] Ir) invariant =
            TestCultures.In(CultureInfo.InvariantCulture.Name, ShapeRightToLeftAndDescribe);

        TestCultures.In(culture, () =>
        {
            (string message, string? detail, byte[] ir) = ShapeRightToLeftAndDescribe();

            message.ShouldBe(invariant.Message);
            detail.ShouldBe(invariant.Detail);
            ir.ShouldBe(invariant.Ir);
        });
    }

    /// <summary>
    /// One right-to-left cell: FS-06 §6.3's warning, its feature detail, and the canonical IR.
    /// </summary>
    /// <remarks>
    /// The Hebrew half of <c>TXT/rtl-detect-m1</c>'s mixed cell, so the run reaches both scripts'
    /// paths — a Latin span the bundled face draws and a right-to-left one it does not, which is
    /// what puts a W5004 count and a W5005 sentence in the same report.
    /// </remarks>
    /// <returns>The warning's message, the feature entry's detail, and the canonical IR bytes.</returns>
    private static (string Message, string? Detail, byte[] Ir) ShapeRightToLeftAndDescribe()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.Shape(ShapedRuns.Of(TextFixtures.MixedText));

        return (
            run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem().Message,
            run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldNotBeNull().Detail,
            ShapedIr.Canonical(run.Resolver, line));
    }

    /// <summary>
    /// One shaping run over text that reaches every numeric path §6 has, as canonical IR bytes.
    /// </summary>
    /// <remarks>
    /// The kerned pair and the ligature give advances that are not round numbers; the second run
    /// is a different script and a different style, so a second font id and a second set of
    /// metrics; the Han character is the missing-glyph path. Through
    /// <see cref="ShapedIr.Canonical(FontResolver, ShapedLine[])"/>, so what is compared is FS-08 §6's canonical form — the
    /// serializer a golden is written with — and not a rendering this test invented.
    /// </remarks>
    private static byte[] ShapeToCanonicalIr()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.Shape(
            ShapedRuns.Of(TextFixtures.ShapedText),
            ShapedRuns.Of("дΩ", bold: true),
            ShapedRuns.Of("中"));

        return ShapedIr.Canonical(run.Resolver, line);
    }

    /// <summary>
    /// One shaping run that substitutes, warns and counts, flattened to text with its report.
    /// </summary>
    /// <remarks>
    /// The families here are deliberately the ones a Turkish fold moves: <c>Carlito</c> requested
    /// for the §6.4 hop onto <c>Caladea</c>, and a family spelled with an ASCII <c>I</c> that
    /// nothing carries, so §1 answers it at step 6 and its name travels through
    /// <c>fonts.missing[]</c>, a substitution row and W5003's sentence.
    /// </remarks>
    private static string ShapeAndDescribeReport()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // A hop out of an available family (Caladea maps U+0301 and Carlito does not), a family
        // nothing answers, and a cell whose characters no font can draw.
        run.Shaper.ShapeCell([[ShapedRuns.Of("́")]], TestLocations.Cell);
        run.Shaper.ShapeCell([[ShapedRuns.Of("Ii", DottedFamily)]], TestLocations.OtherCell);
        run.Shaper.ShapeCell([[ShapedRuns.Of("中文")]], TestLocations.Cell);

        var text = new StringBuilder();
        foreach (IrFont font in run.Resolver.ToIrFonts())
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"font {font.Id}|{font.Family}|{font.Weight}|{font.Italic}|{font.SourceSha256}");
        }

        text.AppendLine(CompatibilityReportSerializer.ToJson(run.Report));
        return text.ToString();
    }

    /// <summary>
    /// A family no source carries, spelled with the ASCII <c>I</c> a <c>tr-TR</c> fold would
    /// lowercase to the dotless <c>ı</c>.
    /// </summary>
    private const string DottedFamily = "Rendlio Istanbul";
}
