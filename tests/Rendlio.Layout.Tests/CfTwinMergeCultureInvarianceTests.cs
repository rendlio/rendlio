using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-00 §3 R4 over FS-04 §1's twin path: neither the twin key's answer nor anything the merge
/// writes into the report moves with the host's ambient culture.
/// </summary>
/// <remarks>
/// <para><b>The gap this file closes.</b>
/// <c>CfEvaluatorTests.Evaluating_under_any_current_culture_changes_nothing</c> runs over
/// <see cref="CfFixtureNames.All"/>, and none of those six workbooks carries an <c>extLst</c> —
/// so §1's ASCII case fold, its tile decomposition and W2514's two counted message holes are
/// reached by no culture-scoped test at all. The one committed workbook with an x14 half is
/// <c>PARSE/cf-blocks-parse</c>, which belongs to FS-01's area and is not in that list.</para>
/// <para><b>Why the id half is the one to press.</b> It is a <em>case</em> comparison, and the
/// obvious spellings of one — <c>char.ToLower</c>, a <c>CompareInfo</c> with
/// <see cref="CompareOptions.IgnoreCase"/> — read the host's casing table. This module has already
/// measured that class of divergence once (<see cref="CfTextFold"/>, FS-04 Open 12). tr-TR is what
/// makes the claim falsifiable: it parts <c>i</c> from <c>I</c>, which no other culture in the
/// table below does and which every GUID-shaped id can contain. The control test measures that the
/// host really does part them, so a green run here is never a run where setting the culture did
/// nothing.</para>
/// <para>The assertions compare a culture-scoped run against the <em>invariant</em> one rather than
/// against a written-out expectation, so this file states one thing — "the culture changes
/// nothing" — and never a second copy of §1's rules. <see cref="CfTwinMergeTests"/> owns those.</para>
/// </remarks>
public sealed class CfTwinMergeCultureInvarianceTests
{
    /// <summary>The fixture whose x14 half FS-04 §1 is read against (FS-01 §3 parses it).</summary>
    private const string BlocksFixture = "PARSE/cf-blocks-parse";

    /// <summary>An id whose only letters are the pair tr-TR disagrees about.</summary>
    private const string DottedId = "{IIII-FACE}";

    /// <summary>The same id in the other ASCII case — §1 makes the two one id.</summary>
    private const string DotlessId = "{iiii-face}";

    private const string OtherId = "{FC87AEE6-9EDD-4A0A-B7FB-166176984837}";

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_merge_answers_the_same_under_any_current_culture(string culture)
    {
        // One merge covering every place in this pass an implementation can pick the host up: the
        // id fold (ASCII case, both directions), the tile decomposition (a two-piece sqref against a
        // one-piece block), W2514's {detail} hole in the arm that formats an integer, and the
        // content routing's message. Compared whole, warnings included.
        string invariant = Describe();

        InCulture(culture, () => Describe().ShouldBe(invariant));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_id_half_folds_the_ASCII_letters_whatever_the_culture_is(string culture)
    {
        // §1: "compared as an ASCII case-insensitive string". ASCII, not the host's — an id whose
        // only letters are I and i is one id in every culture, including the one whose casing table
        // says otherwise.
        InCulture(culture, () =>
        {
            CfTwinKey.SameId(DottedId, DotlessId).ShouldBeTrue();
            CfTwinKey.SameId(DottedId, OtherId).ShouldBeFalse();

            // And the non-ASCII half of the same sentence: the fold leaves everything else alone,
            // whatever the culture would have done with it.
            CfTwinKey.SameId("{ÁBC}", "{ábc}").ShouldBeFalse();
            CfTwinKey.SameId("{Áb}", "{ÁB}").ShouldBeTrue();
        });
    }

    [Fact]
    public void The_culture_control_shows_a_culture_sensitive_fold_would_answer_differently()
    {
        // Without this, the theory above could pass on a host where setting the culture does nothing
        // at all — which is what happens under InvariantGlobalization, and why this project opts out
        // of it (see the csproj, and CfTextFoldTests for the same control).
        //
        // Through CompareInfo rather than StringComparison.CurrentCultureIgnoreCase, which CA1309
        // makes a build error repo-wide: the rule is right about production code, and this is the
        // one place that needs the behaviour it bans.
        InCulture("tr-TR", () =>
            CultureInfo.CurrentCulture.CompareInfo.Compare(DottedId, DotlessId, CompareOptions.IgnoreCase)
                .ShouldNotBe(0));
    }

    [Fact]
    public void The_committed_x14_workbook_parses_and_merges_identically_run_twice()
    {
        // FS-00 §3 R4 through the whole front — FS-01's parse of both halves, then §1's merge —
        // over the one committed workbook that has an x14 half. CfEvaluatorTests' two determinism
        // tests cannot see this file because it is not a CF/ fixture.
        Rendered(CfRun.Of(BlocksFixture)).ShouldBe(Rendered(CfRun.Of(BlocksFixture)));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_committed_x14_workbook_merges_the_same_under_any_current_culture(string culture)
    {
        // The same run under a culture, including the canonical report the engine actually emits —
        // so a culture reaching the twin key, W2514's holes or the serializer shows up here.
        string invariant = Rendered(CfRun.Of(BlocksFixture));

        InCulture(culture, () => Rendered(CfRun.Of(BlocksFixture)).ShouldBe(invariant));
    }

    /// <summary>Runs <paramref name="body"/> with <paramref name="culture"/> current, then restores.</summary>
    private static void InCulture(string culture, Action body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// One merge over hand-built rules, flattened to text — every scalar written with an explicit
    /// invariant format so the description itself can never be what varies, and every warning
    /// message taken verbatim because those <em>are</em> the merge's output.
    /// </summary>
    private static string Describe()
    {
        IReadOnlyList<CfRule> rules =
        [
            Bar(1, DotlessId, "A1:A4"),
            Bar(2, OtherId, "B1:B10"),
            Bar(3, OtherId, "C1:C10"),
        ];

        CfRuleExtension[] twins =
        [
            // Both halves agree — the id in the other ASCII case, the sqref in two pieces.
            Twin(DottedId, unread: CfUnreadX14Content.None, "A3:A4", "A1:A2"),

            // The id selects two rules and the cells select neither: W2514's counted arm.
            Twin(OtherId, unread: CfUnreadX14Content.None, "Z1:Z2"),

            // Unmatchable and carrying content §1 does not read: both reports, one of them the
            // content routing's.
            Twin("{NOBODY}", unread: CfUnreadX14Content.Other, "D1"),
        ];

        var report = new ReportBuilder(CfWarnings.Messages);
        IReadOnlyList<CfRule> merged = CfTwinMerge.Instance.Merge(rules, twins, "Sheet1", report);

        var text = new StringBuilder();
        foreach (CfRule rule in merged)
        {
            DataBarSpec? bar = rule.DataBar;
            text.Append(CultureInfo.InvariantCulture, $"p={rule.Priority} type={rule.Type} ");
            text.Append(CultureInfo.InvariantCulture, $"stop={rule.StopIfTrue} dxf={rule.DxfId} ");
            text.Append(CultureInfo.InvariantCulture, $"min={bar?.MinLength} max={bar?.MaxLength} ");
            text.Append(CultureInfo.InvariantCulture, $"axis={bar?.AxisPosition} dir={bar?.Direction} ");
            text.Append(CultureInfo.InvariantCulture, $"grad={bar?.Gradient} border={bar?.Border}\n");
        }

        foreach (ReportWarning warning in CfRun.Seal(report).Warnings)
        {
            text.Append(CultureInfo.InvariantCulture, $"warn {warning.Code} {warning.Severity} ");
            text.Append(CultureInfo.InvariantCulture, $"{warning.Message} {warning.Location?.Ref}\n");
        }

        return text.ToString();
    }

    /// <summary>A fixture run as the engine would publish it, plus the merged rules it evaluated.</summary>
    private static string Rendered(CfRunResult run)
    {
        var text = new StringBuilder();
        foreach (CfRule rule in run.Rules)
        {
            DataBarSpec? bar = rule.DataBar;
            text.Append(CultureInfo.InvariantCulture, $"p={rule.Priority} type={rule.Type} twin={rule.TwinId} ");
            text.Append(CultureInfo.InvariantCulture, $"min={bar?.MinLength} max={bar?.MaxLength} ");
            text.Append(CultureInfo.InvariantCulture, $"axis={bar?.AxisPosition} dir={bar?.Direction} ");
            text.Append(CultureInfo.InvariantCulture, $"negSame={bar?.NegativeSameAsPositive} ");
            text.Append(CultureInfo.InvariantCulture, $"negBorderSame={bar?.NegativeBorderSameAsPositive}\n");
        }

        text.Append(CompatibilityReportSerializer.ToJson(run.Report));
        return text.ToString();
    }

    /// <summary>FS-04 §1's classic default column, as the parse leaves a <c>dataBar</c> with no twin.</summary>
    private static DataBarSpec ClassicBar() => new(
        Min: new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null),
        Max: new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null),
        Fill: Rgba.FromRgb(0x638EC6u),
        MinLength: 10,
        MaxLength: 90,
        ShowValue: true,
        Gradient: true,
        Border: false,
        BorderColor: null,
        NegativeFill: null,
        NegativeBorderColor: null,
        AxisColor: null,
        Direction: DataBarDirection.Context,
        AxisPosition: DataBarAxisPosition.None,
        NegativeSameAsPositive: true,
        NegativeBorderSameAsPositive: true);

    private static CfRule Bar(int priority, string? twinId, string range) => new(
        Priority: priority,
        Type: CfRuleType.DataBar,
        StopIfTrue: false,
        DxfId: null,
        Ranges: Ranges(range),
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: false,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: ClassicBar(),
        IconSet: null,
        TwinId: twinId);

    private static CfRuleExtension Twin(string? id, CfUnreadX14Content unread, params string[] ranges) => new(
        id,
        CfRuleType.DataBar,
        Ranges(ranges),
        new CfDataBarExtension(
            MinLength: 0,
            MaxLength: null,
            Border: true,
            Gradient: null,
            Direction: DataBarDirection.RightToLeft,
            AxisPosition: DataBarAxisPosition.Middle,
            NegativeBarColorSameAsPositive: null,
            NegativeBarBorderColorSameAsPositive: true,
            BorderColor: null,
            NegativeFillColor: null,
            NegativeBorderColor: null,
            AxisColor: null,
            Cfvos: []),
        unread);

    private static CellRange[] Ranges(params string[] references) =>
        [.. references.Select(static reference =>
        {
            int colon = reference.IndexOf(':', StringComparison.Ordinal);
            return colon < 0
                ? new CellRange(A1.Parse(reference), A1.Parse(reference))
                : new CellRange(A1.Parse(reference[..colon]), A1.Parse(reference[(colon + 1)..]));
        })];
}
