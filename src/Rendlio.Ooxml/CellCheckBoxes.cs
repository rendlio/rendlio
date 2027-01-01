using System.Globalization;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Which formats show TRUE and FALSE as a check box (FS-01 §6.11). A format names an entry of the workbook's
/// <c>FeaturePropertyBags</c> part, and four bags further that part says <c>Checkbox</c>.
/// </summary>
internal static class CellCheckBoxes
{
    /// <summary>The <c>ext/@uri</c> under which an <c>xf</c> names its entry.</summary>
    internal const string ExtensionUri = "{C7286773-470A-42A8-94C5-96B5CB345126}";

    private const string Bag = "bag";
    private const string BagId = "bagId";

    internal static readonly IReadOnlySet<int> None = new HashSet<int>();

    /// <summary>Reads the part.</summary>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator: W1005 for a part that is not well-formed.</param>
    /// <returns>The entries, <c>xfComplement/@i</c>, that are check boxes; none without the part.</returns>
    internal static IReadOnlySet<int> Read(
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        if (graph.Workbook?.Part is not OpcPart workbook
            || graph.OfRole(PartRole.FeatureProperties)
                .FirstOrDefault(part => string.Equals(part.Source, workbook.Name, StringComparison.Ordinal))?.Part is not OpcPart part)
        {
            return None;
        }

        var checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);
        return PartReader.Read(
            package, governor, report, part, PartRequirement.Optional, reader => Resolve(Bags(reader, checkpoints))) ?? None;
    }

    /// <summary>The number of the entry that an <c>xf</c>'s <c>ext</c> names, or -1.</summary>
    /// <param name="reader">The reader, on the <c>ext</c> of <see cref="ExtensionUri"/>; left on its end tag.</param>
    /// <returns><c>xfComplement/@i</c>.</returns>
    internal static int EntryOf(XmlReader reader)
    {
        int entry = -1;
        XmlSubtree.Children(reader, () =>
        {
            if (string.Equals(reader.LocalName, "xfComplement", StringComparison.Ordinal))
            {
                entry = Index(reader.GetAttribute("i"));
            }

            return false;
        });
        return entry;
    }

    private static List<PropertyBag> Bags(XmlReader reader, CheckpointCounter checkpoints)
    {
        var bags = new List<PropertyBag>();
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || !string.Equals(reader.LocalName, Bag, StringComparison.Ordinal))
            {
                continue;
            }

            checkpoints.Advance();
            var bag = new PropertyBag(reader.GetAttribute("type"), [], []);
            bags.Add(bag);

            // Either a key with one bag, or a key with a list of them.
            XmlSubtree.Children(reader, () =>
            {
                string key = reader.GetAttribute("k") ?? string.Empty;
                if (string.Equals(reader.LocalName, BagId, StringComparison.Ordinal))
                {
                    bag.One.TryAdd(key, Index(XmlText.Read(reader)));
                    return true;
                }

                if (!string.Equals(reader.LocalName, "a", StringComparison.Ordinal))
                {
                    return false;
                }

                var many = new List<int>();
                XmlSubtree.Children(reader, () =>
                {
                    if (!string.Equals(reader.LocalName, BagId, StringComparison.Ordinal))
                    {
                        return false;
                    }

                    checkpoints.Advance();
                    many.Add(Index(XmlText.Read(reader)));
                    return true;
                });
                bag.Many.TryAdd(key, many);
                return true;
            });
        }

        return bags;
    }

    private static HashSet<int> Resolve(List<PropertyBag> bags)
    {
        var boxes = new HashSet<int>();
        List<int> formats = bags.Find(static bag => bag.Type == "XFComplements")?.Many.GetValueOrDefault("MappedFeaturePropertyBags") ?? [];
        for (int entry = 0; entry < formats.Count; entry++)
        {
            if (Next(Next(At(formats[entry]), "XFControls"), "CellControl") is { Type: "Checkbox" })
            {
                boxes.Add(entry);
            }
        }

        return boxes;

        PropertyBag? Next(PropertyBag? bag, string key) =>
            bag is not null && bag.One.TryGetValue(key, out int next) ? At(next) : null;

        PropertyBag? At(int index) => index >= 0 && index < bags.Count ? bags[index] : null;
    }

    private static int Index(string? text) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int index) ? index : -1;

    /// <summary>One <c>bag</c>: its type, and the bags it names, one or several under a key.</summary>
    private sealed record PropertyBag(string? Type, Dictionary<string, int> One, Dictionary<string, List<int>> Many);
}
