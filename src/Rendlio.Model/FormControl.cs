namespace Rendlio.Model;

/// <summary>What a form control is (<c>formControlPr/@objectType</c>, or <c>x:ClientData/@ObjectType</c>).</summary>
public enum FormControlKind
{
    /// <summary>A button.</summary>
    Button,

    /// <summary>A check box.</summary>
    CheckBox,

    /// <summary>An option button, of which one in a group is chosen.</summary>
    OptionButton,

    /// <summary>A frame with a title, around other controls.</summary>
    GroupBox,

    /// <summary>A text.</summary>
    Label,

    /// <summary>A drop-down, which shows the chosen entry.</summary>
    DropDown,

    /// <summary>A list, which shows as many entries as it has rows.</summary>
    ListBox,

    /// <summary>A scroll bar.</summary>
    ScrollBar,

    /// <summary>Two arrows, one above the other.</summary>
    Spinner,
}

/// <summary>Whether a check box is ticked or an option button chosen.</summary>
public enum FormControlState
{
    /// <summary>It is not.</summary>
    Off,

    /// <summary>It is.</summary>
    On,

    /// <summary>Neither: a check box filled with grey.</summary>
    Mixed,
}

/// <summary>A form control of a sheet, as its parts state it (FS-01 §4.15).</summary>
/// <param name="Kind">What it is.</param>
/// <remarks>
/// The cells it is linked to are named here and not read. Excel shows what stands in them now, and the state here is
/// the one that the file keeps beside them.
/// </remarks>
public sealed record FormControl(FormControlKind Kind)
{
    /// <summary>The state of a check box or an option button.</summary>
    public FormControlState State { get; init; }

    /// <summary>The reference of the cell that holds its value, or <see langword="null"/>.</summary>
    public string? LinkedCell { get; init; }

    /// <summary>The reference of the cells that a list or a drop-down takes its entries from, or <see langword="null"/>.</summary>
    public string? Entries { get; init; }

    /// <summary>The entries that stand in the file itself, or <see langword="null"/>. <see cref="Entries"/> goes before them.</summary>
    public IReadOnlyList<string>? OwnEntries { get; init; }

    /// <summary>The chosen entry, counted from 1; 0 for none.</summary>
    public int Chosen { get; init; }

    /// <summary>All chosen entries of a list that allows several, counted from 1; <see langword="null"/> for any other.</summary>
    public IReadOnlyList<int>? AllChosen { get; init; }

    /// <summary>The value of a scroll bar, or how many entries stand above the first that a list shows.</summary>
    public int Value { get; init; }

    /// <summary>How many rows a list has, whatever its height. With 0 it shows no entry.</summary>
    public int Rows { get; init; }

    /// <summary>The smallest value of a scroll bar.</summary>
    public int Minimum { get; init; }

    /// <summary>The largest value of a scroll bar.</summary>
    public int Maximum { get; init; }

    /// <summary>Whether a scroll bar lies across.</summary>
    public bool Horizontal { get; init; }

    /// <summary>The words of a check box, an option button, a group box, a label or a button, or <see langword="null"/>.</summary>
    public TextBody? Text { get; init; }

    /// <inheritdoc/>
    public bool Equals(FormControl? other) =>
        other is not null
        && Kind == other.Kind
        && State == other.State
        && string.Equals(LinkedCell, other.LinkedCell, StringComparison.Ordinal)
        && string.Equals(Entries, other.Entries, StringComparison.Ordinal)
        && ModelSequence.Equal(OwnEntries, other.OwnEntries)
        && Chosen == other.Chosen
        && ModelSequence.Equal(AllChosen, other.AllChosen)
        && Value == other.Value
        && Rows == other.Rows
        && Minimum == other.Minimum
        && Maximum == other.Maximum
        && Horizontal == other.Horizontal
        && Text == other.Text;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(
        HashCode.Combine(Kind, State, LinkedCell, Entries, ModelSequence.Hash(OwnEntries), Chosen, ModelSequence.Hash(AllChosen)),
        HashCode.Combine(Value, Rows, Minimum, Maximum, Horizontal, Text));
}
