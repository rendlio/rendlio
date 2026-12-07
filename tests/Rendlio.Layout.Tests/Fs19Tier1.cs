using System.Collections.Immutable;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §2.2's tier-1 candidate list, and the two facts about it this front established by reading
/// <c>presetShapeDefinitions.xml</c> — shared by every suite below that needs one of them.
/// </summary>
/// <remarks>
/// Transcribed from FS-19 §2.2's own code block rather than read out of the asset: the point of a
/// census is to hold the committed file to the document, so both sides have to exist independently.
/// <see cref="PresetGeometryAssetTests"/> is where they are compared.
/// </remarks>
internal static class Fs19Tier1
{
    /// <summary>FS-19 §2.2's candidate list, verbatim and in its order.</summary>
    internal static readonly ImmutableArray<string> Candidates =
    [
        "rect", "roundRect", "snip1Rect", "snip2SameRect", "snip2DiagRect", "snipRoundRect",
        "round1Rect", "round2SameRect", "round2DiagRect", "ellipse", "triangle", "rtTriangle",
        "parallelogram", "trapezoid", "diamond", "pentagon", "hexagon", "heptagon", "octagon",
        "decagon", "dodecagon", "pie", "chord", "arc", "blockArc", "donut", "noSmoking", "frame",
        "halfFrame", "corner", "diagStripe", "plus", "plaque", "teardrop", "heart", "lightningBolt",
        "wave", "doubleWave", "star4", "star5", "star6", "star7", "star8", "star10", "star12",
        "star16", "star24", "star32", "irregularSeal1", "irregularSeal2", "rightArrow", "leftArrow",
        "upArrow", "downArrow", "leftRightArrow", "upDownArrow", "quadArrow", "leftRightUpArrow",
        "bentArrow", "uturnArrow", "leftUpArrow", "bentUpArrow", "notchedRightArrow", "homePlate",
        "chevron", "stripedRightArrow", "rightArrowCallout", "leftArrowCallout", "upArrowCallout",
        "downArrowCallout", "wedgeRectCallout", "wedgeRoundRectCallout", "wedgeEllipseCallout",
        "cloudCallout", "flowChartProcess", "flowChartAlternateProcess", "flowChartDecision",
        "flowChartInputOutput", "flowChartPredefinedProcess", "flowChartInternalStorage",
        "flowChartDocument", "flowChartMultidocument", "flowChartTerminator", "flowChartPreparation",
        "flowChartManualInput", "flowChartManualOperation", "flowChartConnector",
        "flowChartOffpageConnector", "flowChartPunchedCard", "flowChartPunchedTape",
        "flowChartSummingJunction", "flowChartOr", "flowChartCollate", "flowChartSort",
        "flowChartExtract", "flowChartMerge", "flowChartOnlineStorage", "flowChartDelay",
        "flowChartDisplay", "line", "lineInv", "straightConnector1", "bentConnector2",
        "bentConnector3", "bentConnector4", "bentConnector5", "curvedConnector2", "curvedConnector3",
        "curvedConnector4", "curvedConnector5", "leftBracket", "rightBracket", "leftBrace",
        "rightBrace", "bracketPair", "bracePair", "mathPlus", "mathMinus", "mathMultiply",
        "mathDivide", "mathEqual", "mathNotEqual",
    ];

    /// <summary>
    /// The candidates the transcription could not carry, with why — FS-19 §2.2's amended sentence
    /// and FS-19 OPEN-27.
    /// </summary>
    /// <remarks>
    /// One name: <c>upArrow</c> is a member of <c>ST_ShapeType</c> (§20.1.10.56) and has no
    /// <c>presetShapeDefinition</c> in the 5th edition's electronic attachment at all, which
    /// instead declares <c>upDownArrow</c> twice with byte-identical content. So there is nothing to
    /// transcribe for it and nothing may be invented; the painter reports
    /// <c>F-LAY-shape-geometry-other</c> for it, which is FS-19 §2.1's already-specified arm for a
    /// preset outside the table.
    /// </remarks>
    internal static readonly ImmutableArray<string> WithoutADefinition = ["upArrow"];

    /// <summary>
    /// The twelve presets <c>docs/internal/corpus-intake/shape-census.md</c> observed, with the
    /// occurrence counts it gives them.
    /// </summary>
    /// <remarks>
    /// FS-19 §2.1's OPEN-6 names this census as the check on any exclusion: "none of the twelve
    /// presets that census observed may be excluded without the ≥ 95 % coverage claim being
    /// re-taken". Carried here so the claim is asserted rather than asserted-about.
    /// </remarks>
    internal static readonly ImmutableArray<(string Preset, int Occurrences)> Observed =
    [
        ("rect", 850),
        ("rightArrowCallout", 71),
        ("line", 71),
        ("leftBrace", 58),
        ("ellipse", 52),
        ("roundRect", 39),
        ("arc", 18),
        ("straightConnector1", 12),
        ("downArrowCallout", 8),
        ("chevron", 4),
        ("upArrowCallout", 2),
        ("curvedConnector3", 2),
    ];

    /// <summary>Every candidate the asset is expected to carry.</summary>
    internal static IEnumerable<string> Transcribed =>
        Candidates.Where(static c => !WithoutADefinition.Contains(c));
}
