using System.Text.Json;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/table-styles/built-in.json</c> (FS-01 §6.9) holds every style Excel ships for tables and pivot
/// tables, and nothing a reader of its README would not expect.
/// </summary>
public sealed class BuiltInTableStylesTests
{
    /// <summary>ST_TableStyleType, in the order of the format.</summary>
    private static readonly string[] Parts =
    [
        "wholeTable", "headerRow", "totalRow", "firstColumn", "lastColumn", "firstRowStripe", "secondRowStripe",
        "firstColumnStripe", "secondColumnStripe", "firstHeaderCell", "lastHeaderCell", "firstTotalCell",
        "lastTotalCell", "firstSubtotalColumn", "secondSubtotalColumn", "thirdSubtotalColumn", "firstSubtotalRow",
        "secondSubtotalRow", "thirdSubtotalRow", "blankRow", "firstColumnSubheading", "secondColumnSubheading",
        "thirdColumnSubheading", "firstRowSubheading", "secondRowSubheading", "thirdRowSubheading",
        "pageFieldLabels", "pageFieldValues",
    ];

    private static readonly string[] Sides = ["left", "right", "top", "bottom", "vertical", "horizontal"];

    [Fact]
    public void Every_style_of_Excel_is_there_under_its_name()
    {
        using JsonDocument data = Read();
        JsonElement root = data.RootElement;

        Names(root, "tables").ShouldBe(
            [.. Numbered("TableStyleLight", 21), .. Numbered("TableStyleMedium", 28), .. Numbered("TableStyleDark", 11)]);
        Names(root, "pivotTables").ShouldBe(
            [.. Numbered("PivotStyleLight", 28), .. Numbered("PivotStyleMedium", 28), .. Numbered("PivotStyleDark", 28)]);

        Names(root, "tables").ShouldContain(root.GetProperty("defaultTable").GetString());
        Names(root, "pivotTables").ShouldContain(root.GetProperty("defaultPivotTable").GetString());
    }

    [Theory]
    [InlineData("tables", 13, 434)]
    [InlineData("pivotTables", 28, 965)]
    public void Every_part_of_a_style_says_something_and_only_in_the_words_of_the_README(string kind, int known, int count)
    {
        using JsonDocument data = Read();
        int parts = 0;

        foreach (JsonProperty style in data.RootElement.GetProperty(kind).EnumerateObject())
        {
            foreach (JsonProperty part in style.Value.EnumerateObject())
            {
                string where = style.Name + " " + part.Name;
                parts++;
                Parts.Take(known).ShouldContain(part.Name, where);
                part.Value.EnumerateObject().ShouldNotBeEmpty(where);

                foreach (JsonProperty says in part.Value.EnumerateObject())
                {
                    switch (says.Name)
                    {
                        case "bold":
                            says.Value.GetBoolean().ShouldBeTrue(where);
                            break;

                        case "text" or "fill":
                            IsColour(says.Value, where);
                            break;

                        case "lines":
                            foreach (JsonProperty line in says.Value.EnumerateObject())
                            {
                                Sides.ShouldContain(line.Name, where);
                                string kindOfLine = line.Value.GetProperty("style").GetString()!;
                                string[] lines = ["none", "thin", "medium", "thick", "double"];
                                lines.ShouldContain(kindOfLine, where);
                                if (kindOfLine != "none")
                                {
                                    IsColour(line.Value, where);
                                }
                            }

                            break;

                        default:
                            throw new InvalidOperationException($"{where} says '{says.Name}'.");
                    }
                }
            }
        }

        parts.ShouldBe(count);
    }

    /// <summary>One style by hand: blue header over blue stripes, white lines between them.</summary>
    [Fact]
    public void Medium_9_reads_as_it_looks()
    {
        using JsonDocument data = Read();
        JsonElement style = data.RootElement.GetProperty("tables").GetProperty("TableStyleMedium9");

        style.GetProperty("headerRow").GetProperty("fill").GetProperty("theme").GetInt32().ShouldBe(4);
        style.GetProperty("headerRow").GetProperty("text").GetProperty("theme").GetInt32().ShouldBe(0);
        style.GetProperty("headerRow").GetProperty("bold").GetBoolean().ShouldBeTrue();
        style.GetProperty("headerRow").GetProperty("lines").GetProperty("bottom").GetProperty("style").GetString()
            .ShouldBe("thick");
        style.GetProperty("firstRowStripe").GetProperty("fill").GetProperty("tint").GetDouble().ShouldBe(0.6, 1e-4);
    }

    private static void IsColour(JsonElement colour, string where)
    {
        colour.GetProperty("theme").GetInt32().ShouldBeInRange(0, 9, where);
        if (colour.TryGetProperty("tint", out JsonElement tint))
        {
            Math.Abs(tint.GetDouble()).ShouldBeInRange(0.0001, 0.9999, where);
        }
    }

    private static IEnumerable<string> Numbered(string name, int count) =>
        Enumerable.Range(1, count).Select(number => FormattableString.Invariant($"{name}{number}"));

    private static string[] Names(JsonElement root, string kind) =>
        [.. root.GetProperty(kind).EnumerateObject().Select(static style => style.Name)];

    private static JsonDocument Read() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "spec", "table-styles", "built-in.json")));
}
