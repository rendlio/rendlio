using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>Reads the <c>ctrlProp</c> part of a form control: what it is, its state and its cells (FS-01 §4.14).</summary>
/// <remarks>
/// Its place, its fill and its words stand in other parts, which <see cref="SheetObjects"/> joins to it. A workbook of
/// Excel 2007 has no such part, and then the legacy drawing says the same
/// (<see cref="LegacyDrawingReader"/>).
/// </remarks>
internal static class FormControlReader
{
    private const string Root = "formControlPr";

    /// <summary>Reads the part of one control.</summary>
    /// <param name="package">The container.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator: W1005 for a part that is not well-formed, W2010 for a value of no kind.</param>
    /// <param name="properties">The <c>ctrlProp</c> relationship of the control, or <see langword="null"/>.</param>
    /// <returns>
    /// The part; <see langword="null"/> when there is none, it cannot be read or its root element is another.
    /// </returns>
    internal static StatedControl? Read(
        GuardedPackage package,
        ResourceGovernor governor,
        ReportBuilder report,
        GraphPart? properties) =>
        properties is not { Role: PartRole.FormControl, Part: { } part }
            ? null
            : PartReader.Read(
                package,
                governor,
                report,
                part,
                PartRequirement.Optional,
                reader => Parse(reader, report, part.Name));

    /// <summary>The control that a list of entries counted from 1 names, <c>1 3 5</c> or <c>1, 3, 5</c>.</summary>
    /// <param name="text">The list.</param>
    /// <returns>The numbers above nought, in the order they stand.</returns>
    internal static IReadOnlyList<int> Chosen(string text) =>
    [
        .. text.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(static one => int.TryParse(one, NumberStyles.None, CultureInfo.InvariantCulture, out int entry) ? entry : 0)
            .Where(static entry => entry > 0),
    ];

    private static StatedControl? Parse(XmlReader reader, ReportBuilder report, string partName)
    {
        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return null;
            }
        }

        if (!string.Equals(reader.LocalName, Root, StringComparison.Ordinal)
            || !string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMlX14, StringComparison.Ordinal))
        {
            return null;
        }

        var where = ReportLocation.ForObject(null, partName);
        FormControlKind? kind = reader.GetAttribute("objectType") switch
        {
            "Button" => FormControlKind.Button,
            "CheckBox" => FormControlKind.CheckBox,
            "Radio" => FormControlKind.OptionButton,
            "GBox" => FormControlKind.GroupBox,
            "Label" => FormControlKind.Label,
            "Drop" => FormControlKind.DropDown,
            "List" => FormControlKind.ListBox,
            "Scroll" => FormControlKind.ScrollBar,
            "Spin" => FormControlKind.Spinner,

            // A field to write in and a dialog, which only the dialog sheets of Excel 5 have.
            _ => null,
        };

        if (kind is not { } known)
        {
            return new StatedControl(null);
        }

        var control = new FormControl(known)
        {
            State = reader.GetAttribute("checked") switch
            {
                "Checked" => FormControlState.On,
                "Mixed" => FormControlState.Mixed,
                _ => FormControlState.Off,
            },
            LinkedCell = Reference("fmlaLink"),
            Entries = Reference("fmlaRange"),
            Chosen = Number("sel"),
            AllChosen = reader.GetAttribute("seltype") is "multi" or "extended"
                ? Chosen(reader.GetAttribute("multiSel") ?? string.Empty)
                : null,
            Value = Number("val"),
            Minimum = Number("min"),
            Maximum = Number("max"),
            Horizontal = XmlAttributes.ReadBoolean(reader.GetAttribute("horiz"), Root + "/@horiz", report, where),
        };

        // Behind the attributes, which the reader leaves with the first child.
        return new StatedControl(control with { OwnEntries = OwnEntries(reader) });

        string? Reference(string attribute) => reader.GetAttribute(attribute)?.Trim() is { Length: > 0 } text ? text : null;

        int Number(string attribute) =>
            XmlAttributes.ReadIndex(reader.GetAttribute(attribute), Root + "/@" + attribute, report, where) ?? 0;
    }

    /// <summary>What <c>AddItem</c> of a macro puts into a list: <c>itemLst/item/@val</c>.</summary>
    private static List<string>? OwnEntries(XmlReader reader)
    {
        List<string>? entries = null;
        XmlSubtree.Children(reader, () =>
        {
            if (Is("itemLst"))
            {
                XmlSubtree.Children(reader, () =>
                {
                    if (Is("item"))
                    {
                        (entries ??= []).Add(reader.GetAttribute("val") ?? string.Empty);
                    }

                    return false;
                });
                return true;
            }

            return false;
        });
        return entries;

        bool Is(string name) =>
            string.Equals(reader.LocalName, name, StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMlX14, StringComparison.Ordinal);
    }
}

/// <summary>What a <c>ctrlProp</c> part says.</summary>
/// <param name="Control">The control, or <see langword="null"/> for a kind that is not drawn.</param>
internal sealed record StatedControl(FormControl? Control);
