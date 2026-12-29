using Rendlio.Harness.Pipeline;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>
/// Takes turned text out of what is written on a page, on both sides alike.
/// </summary>
/// <remarks>
/// A heading turned by 90 degrees is a heading for whoever looks at the page and nothing for whoever counts
/// words: the reader gives Excel's one letter at a time, and our program draws it as outlines, so that our PDF
/// holds no text there at all. Counted, each of its letters would be a missing word on a page where every word
/// stands in its place. Whether it is drawn right is seen by the likeness.
/// </remarks>
internal static class TurnedText
{
    /// <summary>The pages without the words that begin with a turned letter.</summary>
    internal static IReadOnlyList<PageText> TakeOut(byte[] pdf, IReadOnlyList<PageText> pages, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(pages);

        using var document = PdfDocument.Open(pdf);
        var upright = new List<PageText>(pages.Count);
        foreach (PageText page in pages)
        {
            ct.ThrowIfCancellationRequested();
            Page read = document.GetPage(page.Page);

            // The same two numbers the reader takes for where a word begins.
            HashSet<(double Left, double Baseline)> turned =
            [
                .. read.Letters
                    .Where(static letter => letter.TextOrientation != TextOrientation.Horizontal)
                    .Select(letter => (letter.StartBaseLine.X, read.Height - letter.StartBaseLine.Y)),
            ];
            upright.Add(turned.Count == 0
                ? page
                : page with { Tokens = [.. page.Tokens.Where(word => !turned.Contains((word.LeftPt, word.BaselineTopPt)))] });
        }

        return upright;
    }
}
