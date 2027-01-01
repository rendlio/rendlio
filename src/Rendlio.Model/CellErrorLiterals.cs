namespace Rendlio.Model;

/// <summary>How the errors of cells are spelled: FS-01 §4.3's fourteen literals.</summary>
public static class CellErrorLiterals
{
    /// <summary>Every literal with its error, in the order of the FS table.</summary>
    public static IReadOnlyList<(string Literal, CellError Error)> All { get; } =
    [
        ("#NULL!", CellError.Null),
        ("#DIV/0!", CellError.Div0),
        ("#VALUE!", CellError.Value),
        ("#REF!", CellError.Ref),
        ("#NAME?", CellError.Name),
        ("#NUM!", CellError.Num),
        ("#N/A", CellError.NA),
        ("#GETTING_DATA", CellError.GettingData),
        ("#SPILL!", CellError.Spill),
        ("#CALC!", CellError.Calc),
        ("#FIELD!", CellError.Field),
        ("#CONNECT!", CellError.Connect),
        ("#BLOCKED!", CellError.Blocked),
        ("#PYTHON!", CellError.Python),
    ];

    /// <summary>The literal of an error.</summary>
    /// <param name="error">The error.</param>
    /// <returns>
    /// The literal, or <see langword="null"/> for <see cref="CellError.Unknown"/>, whose text is the file's own.
    /// </returns>
    public static string? Of(CellError error) => All.FirstOrDefault(row => row.Error == error).Literal;
}
