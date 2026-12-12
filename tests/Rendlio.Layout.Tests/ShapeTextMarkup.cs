using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7's model, built in a line: the body, paragraph and run records a test hands
/// <see cref="ShapeTextRules"/> and <see cref="ShapeTextLayout"/> in place of a workbook.
/// </summary>
/// <remarks>
/// Every record starts from the model's own all-null value — <see cref="BodyProperties.Default"/>,
/// <see cref="TextRunProperties.Inherited"/> — so a test states the one attribute it is about and
/// every other one reads as the file stating nothing.
/// </remarks>
internal static class ShapeTextMarkup
{
    /// <summary>A body with no <c>a:bodyPr</c> attribute.</summary>
    internal static TextBody Body(params TextParagraph[] paragraphs) => new(BodyProperties.Default, paragraphs);

    /// <summary>A body with the properties given.</summary>
    internal static TextBody Body(BodyProperties properties, params TextParagraph[] paragraphs) =>
        new(properties, paragraphs);

    /// <summary>One <c>a:p</c> with no <c>a:endParaRPr</c>.</summary>
    internal static TextParagraph Paragraph(ParagraphProperties? properties, params TextRun[] runs) =>
        new(properties, runs, EndProperties: null);

    /// <summary>One <c>a:r</c>.</summary>
    internal static TextRun.Text Run(string text, TextRunProperties? properties = null) => new(text, properties);

    /// <summary>An <c>a:rPr</c> stating only what is passed.</summary>
    internal static TextRunProperties Properties(
        int? size = null,
        string? underline = null,
        string? strike = null,
        ShapeColor? color = null,
        string? typeface = null,
        FontScheme? scheme = null,
        int? baseline = null) =>
        TextRunProperties.Inherited with
        {
            SizeHundredths = size,
            Underline = underline,
            Strike = strike,
            Color = color,
            Typeface = typeface,
            TypefaceScheme = scheme,
            Baseline = baseline,
        };
}
