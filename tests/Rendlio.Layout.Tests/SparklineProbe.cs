using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Shared scaffolding for the two FS-04 §9 suites that read a sparkline's ops as a whole — the IR
/// contract and the culture sweep — rather than one coordinate at a time.
/// </summary>
/// <remarks>
/// <para><b>Why a canonical rendering rather than record equality.</b> <see cref="IrStrokePathOp"/>
/// carries its segments as a list, which the compiler-generated <c>Equals</c> compares by
/// reference, so two structurally identical op lists are never equal (<c>DocumentIr</c>'s own
/// remarks say so). FS-08 §6's serializer is the project's answer to that question everywhere else
/// and is the answer here.</para>
/// <para><b>The carrier is <see cref="IrProbe"/>'s.</b> Same document, same page, so a finding from
/// <see cref="IrProbe.Validate(IReadOnlyList{IrOp})"/> and a difference in <see cref="Canonical"/>
/// are about the same bytes.</para>
/// </remarks>
internal static class SparklineProbe
{
    /// <summary>A well-formed 64-character lowercase-hex digest; content irrelevant to these tests.</summary>
    private const string ZeroSha256 = "0000000000000000000000000000000000000000000000000000000000000000";

    /// <summary>The plot box the §9 suites measure in — <c>SparklineFixtureTests</c>'.</summary>
    internal static IrRect Box { get; } = new(0d, 0d, 100d, 50d);

    /// <summary>The three fixtures that draw, plus the one whose groups are mostly refused.</summary>
    internal static IReadOnlyList<string> Fixtures { get; } =
    [
        CfFixtureNames.SparklineLine,
        CfFixtureNames.SparklineColumn,
        CfFixtureNames.SparklineWinLoss,
        CfFixtureNames.SparklineUnsupported,
    ];

    /// <summary>FS-08 §6's canonical bytes for <paramref name="ops"/>, as text.</summary>
    /// <param name="ops">The ops to render.</param>
    /// <returns>The canonical JSON of the smallest document that carries them.</returns>
    internal static string Canonical(IReadOnlyList<IrOp> ops) =>
        IrJson.Write(new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", ZeroSha256, true, null),
            [],
            [],
            [new IrPage(612.0, 792.0, ops)]));

    /// <summary>
    /// Every sparkline one fixture plans, with the ops it draws in <see cref="Box"/>, keyed by the
    /// host cell's A1 address.
    /// </summary>
    /// <param name="fixture">The fixture id, e.g. <c>CF/sparkline-line</c>.</param>
    /// <returns>One entry per drawable sparkline, in plan order.</returns>
    /// <remarks>
    /// A list of pairs rather than a dictionary: nothing in §9.1 stops two groups of one sheet
    /// hosting sparklines in the same cell, and a key collision would be this helper deciding
    /// something FS-04 does not.
    /// </remarks>
    internal static IReadOnlyList<(string Host, IReadOnlyList<IrOp> Ops)> Drawn(string fixture)
    {
        CfRunResult run = CfRun.Of(fixture);
        return
        [
            .. SparklineLayer
                .Plan(run.Sheet, [run.Sheet], run.Builder)
                .Select(cell => (cell.Host.ToA1(), SparklinePlot.Build(cell.Group, cell.Values, Box))),
        ];
    }

    /// <summary>A group of <paramref name="type"/> with every mark off — only §9.4's geometry left.</summary>
    /// <param name="type">What the group draws.</param>
    /// <returns>The group.</returns>
    internal static SparklineGroup Group(SparklineType type) => new(
        type,
        SparklineGroup.DefaultLineWeightPt,
        SparklineEmptyCells.Zero,
        ShowMarkers: false,
        ShowHigh: false,
        ShowLow: false,
        ShowFirst: false,
        ShowLast: false,
        ShowNegative: false,
        DisplayXAxis: false,
        StatesUnreadOptions: false,
        SparklineColors.None with { Series = Rgba.FromRgb(0x37, 0x60, 0x92) },
        [new Sparkline(new CellRef(1, 8), null, new CellRange(new CellRef(1, 1), new CellRef(1, 6)), "A1:F1")]);
}
