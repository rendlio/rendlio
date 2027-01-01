using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>What a name or a reference comes to (FS-01 §4.6).</summary>
public enum NameTargetKind
{
    /// <summary>Not to be told here: a function that is not read, or a result that is not there.</summary>
    NotTold,

    /// <summary>The cells of its areas.</summary>
    Cells,

    /// <summary>The values that stand in the cells of its areas, none of them empty, and not the cells: <c>IFERROR(Data!$A$1:$A$5,0)</c>.</summary>
    ValuesOfCells,

    /// <summary>A number, a text or a truth.</summary>
    Value,

    /// <summary>An error that its formula gives.</summary>
    Error,

    /// <summary>A name that is not there, or whose cells are gone, or the cells of another workbook.</summary>
    Nowhere,

    /// <summary>No reference at all: a name without its sheet, a formula, <c>Data!#REF!</c>.</summary>
    NoReference,
}

/// <summary>What a name or a reference comes to, and its areas where it has any.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Areas">The areas, in their order.</param>
public sealed record NameTarget(NameTargetKind Kind, IReadOnlyList<NameArea> Areas);

/// <summary>
/// Where the names of a workbook lead (FS-01 §4.6): to the areas that are written in them, or to those that their
/// formula gives from the values of the cells.
/// </summary>
/// <remarks>
/// One instance serves a workbook, for its print areas, its charts and its linked shapes. A name is worked out once,
/// however many of them ask for it, and all names together have one allowance of steps.
/// </remarks>
public sealed class NamedCells
{
    private static readonly NameTarget Nowhere = new(NameTargetKind.Nowhere, []);
    private static readonly NameTarget NoReference = new(NameTargetKind.NoReference, []);
    private static readonly NameTarget NotTold = new(NameTargetKind.NotTold, []);

    private readonly PrintAreaFormula _formulas;
    private readonly Dictionary<string, Sheet> _sheets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Name, int? Sheet), DefinedName> _names = [];
    private readonly Dictionary<string, DefinedName> _firstOfASheet = [];
    private readonly Dictionary<DefinedName, NameTarget> _targets = new(ReferenceEqualityComparer.Instance);

    /// <summary>Binds the names to the cells they are worked out from.</summary>
    /// <param name="workbook">The workbook, with the results that are printed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> is null.</exception>
    public NamedCells(WorkbookModel workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);

        _formulas = new PrintAreaFormula(workbook);
        foreach (Sheet sheet in workbook.Sheets)
        {
            _sheets.TryAdd(sheet.Name, sheet);
        }

        foreach (DefinedName name in workbook.DefinedNames)
        {
            string key = name.Name.ToUpperInvariant();
            _names.TryAdd((key, name.LocalSheetId), name);
            if (name.LocalSheetId is not null)
            {
                _firstOfASheet.TryAdd(key, name);
            }
        }
    }

    /// <summary>What a name comes to on a sheet, as its print area for one.</summary>
    /// <param name="name">One of the names of the workbook.</param>
    /// <param name="sheet">The sheet, on which <c>INDIRECT("B2")</c> is a cell of it.</param>
    /// <returns>Its cells, or what it is in place of them.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public NameTarget Of(DefinedName name, Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(sheet);

        return name.Areas.Count > 0 ? new NameTarget(NameTargetKind.Cells, name.Areas) : _formulas.Find(name.Text, sheet);
    }

    /// <summary>Where the reference of a chart leads.</summary>
    /// <param name="reference">
    /// Cells, <c>Data!$B$2:$B$7</c>; a name with a sheet or the workbook before it, <c>Data!Sales</c>, <c>[0]!Sales</c>;
    /// or a part of a table, <c>Orders[Amount]</c>.
    /// </param>
    /// <param name="own">The sheet the chart is on.</param>
    /// <returns>The cells, or what the reference is in place of them.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// Read in Excel 16.0.20625 on 2026-12-31. With a sheet, the name of that sheet goes before the one of the workbook.
    /// With <c>[0]</c>, the one of the workbook goes first, then that of the own sheet, then that of any other.
    /// </remarks>
    public NameTarget Follow(string reference, Sheet own)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(own);

        if (DefinedNameGrammar.TryParse(reference, out IReadOnlyList<NameArea>? areas))
        {
            // The cells of another workbook stay as they were read the last time. No sheet has a bracket in its name.
            return areas.Any(static area => area.Sheet.Contains('[')) ? Nowhere : new NameTarget(NameTargetKind.Cells, areas);
        }

        int mark = reference.LastIndexOf('!');
        if (mark < 0)
        {
            return reference.Contains('[') && !reference.Contains('(') ? _formulas.Find(reference, sheet: null) : NoReference;
        }

        string name = reference[(mark + 1)..];
        if (name.Length == 0 || !name.All(FormulaText.BelongsToAName) || SheetOf(reference[..mark]) is not { } scope)
        {
            return NoReference;
        }

        if (Find(scope, name.ToUpperInvariant(), own) is not { } found)
        {
            // A file before the name can be this very file, and what it is called is not known here.
            return scope.Contains(".xls", StringComparison.OrdinalIgnoreCase) ? NotTold : Nowhere;
        }

        if (!_targets.TryGetValue(found, out NameTarget? target))
        {
            target = found.Areas.Count > 0 ? new NameTarget(NameTargetKind.Cells, found.Areas) : _formulas.Find(found.Text, sheet: null);
            _targets[found] = target;
        }

        return target;
    }

    /// <summary>Where the link of a shape leads, which can be a formula and needs no sheet.</summary>
    /// <param name="link">What <see cref="Follow"/> takes, a cell or a name of the own sheet, or a formula that gives cells.</param>
    /// <param name="own">The sheet the shape is on.</param>
    /// <returns>The cells, or what the link is in place of them.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public NameTarget FollowLink(string link, Sheet own)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(own);

        string sheet = $"'{own.Name.Replace("'", "''", StringComparison.Ordinal)}'!";
        NameTarget target = Follow(link.Contains('!') || link.Contains('[') ? link : sheet + link, own);
        return target.Kind == NameTargetKind.NoReference && link.Contains('(')
            ? _formulas.Find(link, own, inName: false)
            : target;
    }

    /// <summary>What a name stands on, or <see langword="null"/> where a formula stands before it. <c>'Report (2)'</c> is a sheet.</summary>
    private static string? SheetOf(string scope) =>
        scope is not ['\'', .. var quoted, '\''] ? scope.Contains('(') ? null : scope
            : quoted.Replace("''", string.Empty, StringComparison.Ordinal).Contains('\'') ? null
            : quoted.Replace("''", "'", StringComparison.Ordinal);

    private DefinedName? Find(string scope, string name, Sheet own) =>
        scope == "[0]"
            ? _names.GetValueOrDefault((name, null)) ?? _names.GetValueOrDefault((name, own.Index)) ?? _firstOfASheet.GetValueOrDefault(name)
            : _sheets.TryGetValue(scope, out Sheet? sheet)
                ? _names.GetValueOrDefault((name, sheet.Index)) ?? _names.GetValueOrDefault((name, null))
                : null;
}
