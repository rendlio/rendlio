using System.Collections.Immutable;

namespace Rendlio.Layout.Tests;

/// <summary>FS-19 §2.2's list of the presets, and what is known of them — shared by every suite below that needs one of them.</summary>
/// <remarks>
/// Transcribed from FS-19 §2.2's own code block rather than read out of the asset: the point is to hold the
/// committed file to the document, so both sides have to exist independently.
/// <see cref="PresetGeometryAssetTests"/> is where they are compared.
/// </remarks>
internal static class Fs19Presets
{
    /// <summary>The 187 members of <c>ST_ShapeType</c>, FS-19 §2.2's list.</summary>
    internal static readonly ImmutableArray<string> Names =
    [
        "accentBorderCallout1", "accentBorderCallout2", "accentBorderCallout3", "accentCallout1", "accentCallout2",
        "accentCallout3", "actionButtonBackPrevious", "actionButtonBeginning", "actionButtonBlank",
        "actionButtonDocument", "actionButtonEnd", "actionButtonForwardNext", "actionButtonHelp",
        "actionButtonHome", "actionButtonInformation", "actionButtonMovie", "actionButtonReturn",
        "actionButtonSound", "arc", "bentArrow", "bentConnector2", "bentConnector3", "bentConnector4",
        "bentConnector5", "bentUpArrow", "bevel", "blockArc", "borderCallout1", "borderCallout2", "borderCallout3",
        "bracePair", "bracketPair", "callout1", "callout2", "callout3", "can", "chartPlus", "chartStar", "chartX",
        "chevron", "chord", "circularArrow", "cloud", "cloudCallout", "corner", "cornerTabs", "cube",
        "curvedConnector2", "curvedConnector3", "curvedConnector4", "curvedConnector5", "curvedDownArrow",
        "curvedLeftArrow", "curvedRightArrow", "curvedUpArrow", "decagon", "diagStripe", "diamond", "dodecagon",
        "donut", "doubleWave", "downArrow", "downArrowCallout", "ellipse", "ellipseRibbon", "ellipseRibbon2",
        "flowChartAlternateProcess", "flowChartCollate", "flowChartConnector", "flowChartDecision",
        "flowChartDelay", "flowChartDisplay", "flowChartDocument", "flowChartExtract", "flowChartInputOutput",
        "flowChartInternalStorage", "flowChartMagneticDisk", "flowChartMagneticDrum", "flowChartMagneticTape",
        "flowChartManualInput", "flowChartManualOperation", "flowChartMerge", "flowChartMultidocument",
        "flowChartOfflineStorage", "flowChartOffpageConnector", "flowChartOnlineStorage", "flowChartOr",
        "flowChartPredefinedProcess", "flowChartPreparation", "flowChartProcess", "flowChartPunchedCard",
        "flowChartPunchedTape", "flowChartSort", "flowChartSummingJunction", "flowChartTerminator", "foldedCorner",
        "frame", "funnel", "gear6", "gear9", "halfFrame", "heart", "heptagon", "hexagon", "homePlate",
        "horizontalScroll", "irregularSeal1", "irregularSeal2", "leftArrow", "leftArrowCallout", "leftBrace",
        "leftBracket", "leftCircularArrow", "leftRightArrow", "leftRightArrowCallout", "leftRightCircularArrow",
        "leftRightRibbon", "leftRightUpArrow", "leftUpArrow", "lightningBolt", "line", "lineInv", "mathDivide",
        "mathEqual", "mathMinus", "mathMultiply", "mathNotEqual", "mathPlus", "moon", "nonIsoscelesTrapezoid",
        "noSmoking", "notchedRightArrow", "octagon", "parallelogram", "pentagon", "pie", "pieWedge", "plaque",
        "plaqueTabs", "plus", "quadArrow", "quadArrowCallout", "rect", "ribbon", "ribbon2", "rightArrow",
        "rightArrowCallout", "rightBrace", "rightBracket", "round1Rect", "round2DiagRect", "round2SameRect",
        "roundRect", "rtTriangle", "smileyFace", "snip1Rect", "snip2DiagRect", "snip2SameRect", "snipRoundRect",
        "squareTabs", "star10", "star12", "star16", "star24", "star32", "star4", "star5", "star6", "star7", "star8",
        "straightConnector1", "stripedRightArrow", "sun", "swooshArrow", "teardrop", "trapezoid", "triangle",
        "upArrow", "upArrowCallout", "upDownArrow", "upDownArrowCallout", "uturnArrow", "verticalScroll", "wave",
        "wedgeEllipseCallout", "wedgeRectCallout", "wedgeRoundRectCallout",
    ];

    /// <summary>
    /// The one the standard's file states no definition for, and which is drawn from a measured one
    /// (FS-19 §2.2, ~~OPEN-27~~).
    /// </summary>
    internal const string Measured = "upArrow";

    /// <summary>
    /// The twelve presets the unpublished corpus-intake record shape-census observed, with the
    /// occurrence counts it gives them.
    /// </summary>
    /// <remarks>
    /// FS-19 §2.2 rests its claim of coverage on this census. Carried here so the claim is asserted rather than
    /// asserted-about.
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
}
