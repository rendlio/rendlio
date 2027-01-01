using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>The parts of a table and of a pivot table by the names <c>ST_TableStyleType</c> gives them (FS-01 §6.9, §6.12).</summary>
internal static class TableStyleParts
{
    /// <summary>The part of a name.</summary>
    /// <param name="type"><c>tableStyleElement/@type</c>, or <see langword="null"/>.</param>
    /// <returns>The part, or <see langword="null"/> for a name that is none.</returns>
    internal static TableStylePart? Named(string? type) => type switch
    {
        "wholeTable" => TableStylePart.WholeTable,
        "firstColumnStripe" => TableStylePart.FirstColumnStripe,
        "secondColumnStripe" => TableStylePart.SecondColumnStripe,
        "firstRowStripe" => TableStylePart.FirstRowStripe,
        "secondRowStripe" => TableStylePart.SecondRowStripe,
        "lastColumn" => TableStylePart.LastColumn,
        "firstColumn" => TableStylePart.FirstColumn,
        "headerRow" => TableStylePart.HeaderRow,
        "totalRow" => TableStylePart.TotalRow,
        "firstHeaderCell" => TableStylePart.FirstHeaderCell,
        "lastHeaderCell" => TableStylePart.LastHeaderCell,
        "firstTotalCell" => TableStylePart.FirstTotalCell,
        "lastTotalCell" => TableStylePart.LastTotalCell,
        "firstSubtotalColumn" => TableStylePart.FirstSubtotalColumn,
        "secondSubtotalColumn" => TableStylePart.SecondSubtotalColumn,
        "thirdSubtotalColumn" => TableStylePart.ThirdSubtotalColumn,
        "firstSubtotalRow" => TableStylePart.FirstSubtotalRow,
        "secondSubtotalRow" => TableStylePart.SecondSubtotalRow,
        "thirdSubtotalRow" => TableStylePart.ThirdSubtotalRow,
        "blankRow" => TableStylePart.BlankRow,
        "firstColumnSubheading" => TableStylePart.FirstColumnSubheading,
        "secondColumnSubheading" => TableStylePart.SecondColumnSubheading,
        "thirdColumnSubheading" => TableStylePart.ThirdColumnSubheading,
        "firstRowSubheading" => TableStylePart.FirstRowSubheading,
        "secondRowSubheading" => TableStylePart.SecondRowSubheading,
        "thirdRowSubheading" => TableStylePart.ThirdRowSubheading,
        "pageFieldLabels" => TableStylePart.PageFieldLabels,
        "pageFieldValues" => TableStylePart.PageFieldValues,
        _ => null,
    };
}
