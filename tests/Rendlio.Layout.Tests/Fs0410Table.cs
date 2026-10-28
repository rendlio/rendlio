namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.10's "Built-in sets and glyph order" table, transcribed from the FS.
/// <para>
/// This is the oracle the committed asset is held against, and it is written out here rather than
/// read from <c>spec/icons/cf-icons.json</c> on purpose: an assertion that reads the asset for both
/// sides of the comparison would pass for any asset at all. Two of the twenty rows are the FS's own
/// shorthand — <c>4ArrowsGray</c> and <c>5ArrowsGray</c> are tabulated as "same shapes, gray", so
/// their ids are derived by the colour-suffix substitution <c>3ArrowsGray</c> spells out against
/// <c>3Arrows</c>. That derivation is not taken on trust either:
/// <c>CfIconAssetTests.The_gray_arrow_sets_are_the_coloured_ones_in_gray</c> asserts the geometry is
/// literally the same path, which is what "same shapes" says.
/// </para>
/// </summary>
internal static class Fs0410Table
{
    /// <summary>The twenty built-in sets, in the order FS-04 §5.10 tabulates them.</summary>
    internal static readonly (string Set, string[] Icons)[] Rows =
    [
        ("3Arrows", ["arrow-down-red", "arrow-side-yellow", "arrow-up-green"]),
        ("3ArrowsGray", ["arrow-down-gray", "arrow-side-gray", "arrow-up-gray"]),
        ("3Flags", ["flag-red", "flag-yellow", "flag-green"]),
        ("3TrafficLights1", ["circle-red", "circle-yellow", "circle-green"]),
        ("3TrafficLights2", ["light-red", "light-yellow", "light-green"]),
        ("3Signs", ["diamond-red", "triangle-yellow", "circle-green"]),
        ("3Symbols", ["cross-circled-red", "exclaim-circled-yellow", "check-circled-green"]),
        ("3Symbols2", ["cross-red", "exclaim-yellow", "check-green"]),
        ("4Arrows", ["arrow-down-red", "arrow-downincline-yellow", "arrow-upincline-yellow", "arrow-up-green"]),
        ("4ArrowsGray", ["arrow-down-gray", "arrow-downincline-gray", "arrow-upincline-gray", "arrow-up-gray"]),
        ("4RedToBlack", ["circle-black", "circle-gray", "circle-lightred", "circle-red"]),
        ("4Rating", ["bars-1", "bars-2", "bars-3", "bars-4"]),
        ("4TrafficLights", ["circle-black", "circle-red", "circle-yellow", "circle-green"]),
        ("5Arrows", ["arrow-down-red", "arrow-downincline-yellow", "arrow-side-yellow", "arrow-upincline-yellow", "arrow-up-green"]),
        ("5ArrowsGray", ["arrow-down-gray", "arrow-downincline-gray", "arrow-side-gray", "arrow-upincline-gray", "arrow-up-gray"]),
        ("5Rating", ["bars-0", "bars-1", "bars-2", "bars-3", "bars-4"]),
        ("5Quarters", ["quarter-0", "quarter-1", "quarter-2", "quarter-3", "quarter-4"]),
        ("3Triangles", ["triangle-down-red", "dash-yellow", "triangle-up-green"]),
        ("3Stars", ["star-empty", "star-half", "star-full"]),
        ("5Boxes", ["boxes-0", "boxes-1", "boxes-2", "boxes-3", "boxes-4"]),
    ];

    /// <summary>The seventeen classic sets plus the three x14 ones — twenty in all.</summary>
    internal const int SetCount = 20;

    /// <summary>xUnit member data: one case per row of the table.</summary>
    /// <returns>Each row as <c>(setName, iconIds)</c>.</returns>
    public static TheoryData<string, string[]> Sets()
    {
        TheoryData<string, string[]> data = [];
        foreach ((string set, string[] icons) in Rows)
        {
            data.Add(set, icons);
        }

        return data;
    }
}
