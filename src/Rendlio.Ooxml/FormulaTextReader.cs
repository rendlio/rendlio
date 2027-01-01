using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads the formulas of a workbook, which the first reading lets go (FS-01 §4.5 rule 1), for the few
/// workbooks whose cells are calculated (FS-11 §3).
/// </summary>
/// <remarks>
/// It goes over the sheets a second time through the same reader, with another idea of what a cell holds.
/// So the rules about where a cell is, which of two stands and in which order they come (FS-01 §3) are
/// applied once and cannot differ between a value and the formula it belongs to. What this reading finds
/// wrong with a sheet the first one has said, and it is not said again.
/// </remarks>
public static class FormulaTextReader
{
    /// <summary>Reads the formulas.</summary>
    /// <param name="package">The open container.</param>
    /// <param name="graph">Its parts.</param>
    /// <param name="governor">The run's governor.</param>
    /// <returns>
    /// The worksheets of the workbook, each with its cells: a formula has its text and nothing else counts.
    /// <see langword="null"/> when the workbook is so large that a second reading would pass the limit on
    /// what is unpacked of it.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ResourceLimitException">The run passed its deadline or its memory cap.</exception>
    public static IReadOnlyList<Sheet>? Read(GuardedPackage package, OpcPartGraph graph, ResourceGovernor governor)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);

        if (package.TotalUncompressedBytes > governor.Limits.MaxUncompressedTotal / 2)
        {
            return null;
        }

        var unheard = new ReportBuilder(IntakeMessages.Messages);
        WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, unheard);
        var budget = UsedRangeBudget.For(governor.Limits);
        var texts = new Texts();
        List<Sheet> sheets = [];
        foreach (Sheet sheet in read.Workbook.Sheets)
        {
            if (sheet.Kind == SheetKind.Worksheet && read.SheetParts.TryGetValue(sheet.Index, out OpcPart? part))
            {
                sheets.Add(WorksheetReader.ReadContent(
                    package, graph, governor, unheard, budget, sheet, part, texts).Sheet);
            }
        }

        return sheets;
    }

    private sealed class Texts : ICellValueReader
    {
        public CellContent Read(XmlReader reader, ReportLocation location)
        {
            bool isDynamic = reader.GetAttribute("cm") is not null;
            CellFormula? formula = null;
            XmlChildren.Each(reader, child =>
            {
                if (string.Equals(child, "f", StringComparison.Ordinal))
                {
                    FormulaKind kind = TypedCellValueReader.KindOf(reader.GetAttribute("t"));
                    CellRange? fills = kind is FormulaKind.Array or FormulaKind.DataTable
                        && A1Reference.TryParseRectangle(reader.GetAttribute("ref") ?? string.Empty, out CellRange range)
                        ? range
                        : null;
                    string? shared = kind is FormulaKind.Shared ? reader.GetAttribute("si") : null;
                    formula = new CellFormula(kind, HasCachedValue: false, XmlText.Read(reader))
                    {
                        Fills = fills,
                        SharedIndex = shared,
                        IsDynamic = isDynamic && kind is FormulaKind.Array,
                    };
                }
            });

            return new CellContent(CellValue.Blank.Instance, formula);
        }
    }
}
