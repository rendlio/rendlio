using Rendlio.Model;
using Rendlio.NumberFormats;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout;

/// <summary>FS-03 §8.8: of a text that stands on one line Excel prints the first 1,024 characters.</summary>
/// <remarks>
/// <para>
/// Asked by the range (<see cref="TextReach"/>) and by the page (<see cref="CellContentLayout"/>) alike, so that a
/// text is never printed past the columns that were counted for it. Nothing is reported: Excel leaves out the same
/// characters.
/// </para>
/// <para>
/// Measured (Excel 16.0.20625). They are UTF-16 units, line feeds among them, and always the first ones, also of a
/// right-aligned or a centred text. A run with a format of its own has 1,024 for itself, also beside one that looks
/// the same; runs without one share theirs with the runs of that kind next to them. A wrapped text has no limit.
/// </para>
/// </remarks>
internal static class OneLineText
{
    /// <summary>The characters Excel prints of one run.</summary>
    internal const int MaxCharacters = 1024;

    /// <summary>A cell's value and its display, each as long as a text on one line is printed.</summary>
    /// <param name="value">The cell's value; everything but a text is answered as it is.</param>
    /// <param name="display">What it shows.</param>
    /// <returns>The same two, where nothing is too long.</returns>
    internal static (CellValue Value, CellDisplay Display) Of(CellValue value, CellDisplay display)
    {
        if (value is not CellValue.Text { Value: RichText stored }
            || display.Segments.Sum(static segment => segment is OutText shown ? shown.Text.Length : 0) <= MaxCharacters)
        {
            return (value, display);
        }

        // A format that adds something shows the text in the cell's own font: there are no runs then.
        if (display.Segments is not [OutText only] || !string.Equals(only.Text, CfCellText.Flatten(stored), StringComparison.Ordinal))
        {
            return (value, display with
            {
                Segments = [.. display.Segments.Select(static segment => segment is OutText shown ? new OutText(Start(shown.Text, MaxCharacters)) : segment)],
            });
        }

        RichText printed = Of(stored);
        return (new CellValue.Text(printed), display with { Segments = [new OutText(CfCellText.Flatten(printed))] });
    }

    /// <summary>The runs of a text, each as long as it is printed.</summary>
    /// <param name="text">The text as the cell holds it.</param>
    /// <returns>As many runs as the text has.</returns>
    internal static RichText Of(RichText text)
    {
        var printed = new List<RichRun>(text.Runs.Count);
        int left = MaxCharacters;
        bool shared = false;
        foreach (RichRun run in text.Runs)
        {
            if (!shared || run.Props is not null)
            {
                left = MaxCharacters;
            }

            shared = run.Props is null;
            string start = Start(run.Text, left);
            left = start.Length < run.Text.Length ? 0 : left - start.Length;
            printed.Add(run with { Text = start });
        }

        return new RichText(printed);
    }

    /// <summary>The first characters of a text; one that takes two units is not divided.</summary>
    internal static string Start(string text, int length) =>
        text.Length <= length ? text
        : length > 0 && char.IsHighSurrogate(text[length - 1]) ? text[..(length - 1)]
        : text[..length];
}
