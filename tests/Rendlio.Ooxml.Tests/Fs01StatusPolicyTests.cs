using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §7's fourth bullet — the three-way status policy — swept over every
/// <c>ReportBuilder.Add</c> call site the front has.
/// </summary>
/// <remarks>
/// <para>§7's rule: detections with <b>no visual impact</b> (macros, connections, pivot caches,
/// customXml, validations, protection, calcChain, external-link refresh) → <c>skipped</c>, and they
/// "never escalate the exit code beyond 1"; anything that <b>would change printed output</b> and is
/// not rendered → <c>unsupported</c> (exit 2); anything <b>rendered inexactly</b> (pattern blends,
/// gradient midpoint, legacy run properties) → <c>approximated</c> (exit 1).</para>
/// <para><b>Two halves, deliberately.</b> The first is §7 read literally: each construct the bullet
/// <em>names</em> is driven and its status asserted. Nothing there is a judgement call — the FS
/// spells the construct and the band, and the hard rule against inferring Excel behaviour applies
/// just as much to inferring which band an unnamed construct belongs in.</para>
/// <para>The second is the completeness floor that keeps the first from going stale: the set of
/// feature ids the front records is source-scanned (RENDLIO003 forces the id at a call site to be a
/// literal <c>Features.*</c> member, so a scan of the sources is exact), and the set of
/// <c>(id, status)</c> pairs it can actually produce is pinned against what the front's own
/// fixtures produce. A call site added later lands here as a failure, and whoever adds it argues
/// its band against §7 rather than inheriting silence.</para>
/// <para><b>Whose ids.</b> The table classifies by who <em>records</em>, not by who owns the id:
/// §7's policy binds every <c>ReportBuilder.Add</c> the front makes. So FS-02's
/// <c>F-NUM-builtin</c> carries a row — FS-01 §6.3's id → code step records it, in
/// <c>StyleTableReader</c>, which is what the scan below sees — while FS-11's other <c>F-REC-*</c> ids
/// reach the same reports from <c>Rendlio.Recalc</c>'s own call sites and are FS-11 §2's to
/// classify.</para>
/// </remarks>
public sealed partial class Fs01StatusPolicyTests
{
    /// <summary>
    /// Every feature id the front records, with the statuses §7 lets it carry. The <c>Why</c> is
    /// which of §7's three bands the pair sits in, so a reader can check the claim against the FS
    /// without reading the call site.
    /// </summary>
    private static readonly (string Id, FeatureStatus[] Statuses, string Why)[] Policy =
    [
        // ---- §7 band 1: no visual impact → skipped ----
        (Features.F_PARSE_Macros, [FeatureStatus.Skipped], "§7 names macros"),
        (Features.F_PARSE_PivotRefresh, [FeatureStatus.Skipped], "§7 names connections, pivot caches, customXml"),
        (Features.F_PARSE_ExternalLinksRefresh, [FeatureStatus.Skipped], "§7 names external-link refresh"),
        (Features.F_PARSE_ExternalLinksDetect, [FeatureStatus.Skipped], "§2.2: cached values render; the refresh is what is skipped"),
        (Features.F_PARSE_DataValidation, [FeatureStatus.Skipped], "§7 names validations"),
        (Features.F_LAY_CommentsPrint, [FeatureStatus.Skipped], "§2.2: not printed at cellComments=none"),
        (Features.F_PARSE_Hyperlinks, [FeatureStatus.Skipped], "§4.8: one that names no cells is no link; every other one is the layout's to report (FS-03 §15)"),
        (Features.F_PARSE_McCompat, [FeatureStatus.Skipped], "§2.3 + OPEN-15: an AlternateContent with no understood Choice and no Fallback"),
        (Features.F_REC_Volatile, [FeatureStatus.Skipped], "FS-11 §2.4: the value Excel saved is the one that prints"),
        (Features.F_REC_ExternalRef, [FeatureStatus.Skipped], "FS-11 §2.4: the same, of a formula that refers to another workbook"),

        // ---- §7 band 2: would change printed output, not rendered → unsupported ----
        (Features.F_PARSE_EmbeddedObjects, [FeatureStatus.Unsupported], "§7 names embedded objects"),
        (Features.F_PARSE_RichValues, [FeatureStatus.Unsupported], "§4.3: a picture in a cell or a linked record is not drawn; the cell prints the value saved beside it"),
        (Features.F_IMG_Metafile, [FeatureStatus.Unsupported], "§7 names metafiles; §2.1: nothing is drawn in their anchor rectangle, and the registry row is OUT — the final reading rather than a milestone gap"),
        (Features.F_IMG_Transcode, [FeatureStatus.Unsupported], "§2.1's media table, the arm this front still records: a declared format §2.1 names no arm for is decoded by no stage and is absent from the printed output, which is §7's second band (OPEN-38). The raster arm's `rendered` and `approximated` readings are the images module's since RE-1253 — it opens the part, so it grades it — and this front's sources record neither"),

        // ---- §7 band 3: rendered inexactly → approximated ----
        (Features.F_STY_FillsGradient, [FeatureStatus.Approximated], "§7 names the gradient midpoint"),
        (Features.F_NUM_Builtin, [FeatureStatus.Approximated], "§6.3's ladder substitutes FS-02 §16's fallback code and the cell still renders, which is §7's third band; §16 grades that path `approximated` itself, and StyleTableReader refuses `rendered` because this stage performs no rendering"),
        (Features.F_CF_ColorScale, [FeatureStatus.Approximated], "FS-04 §1's Open 45: a value object that stated its threshold in BOTH carriers renders from the one its own element carries, so the scale is drawn from a threshold the file also contradicted — §7's third band, and the row states that status word itself. The id is FS-04's; §7 binds it here because this front is what records it"),
        (Features.F_CF_DataBar, [FeatureStatus.Approximated, FeatureStatus.Unsupported], "a rule without its element is not drawn (FS-04 §5.9); "
            + "the same row on a dataBar, and on the classic <dataBar> child alone: §1 scopes the occurrence to the value object the rule renders from, and it keeps an x14:cfvo pair out of the bar entirely while Open 13 stands, so the x14 direction's entry is the twin merge's to raise with Open 13's answer rather than this front's"),
        (Features.F_CF_IconSet, [FeatureStatus.Approximated, FeatureStatus.Unsupported], "the same two on an iconSet (FS-04 §5.10)"),

        // ---- ids that carry more than one band, because the file decides which ----
        (Features.F_PARSE_Tables, [FeatureStatus.Rendered, FeatureStatus.Unsupported], "§4.11: a table prints with its style; one whose part cannot be read prints without"),
        (Features.F_STY_FillsPattern, [FeatureStatus.Rendered, FeatureStatus.Approximated], "§7 names pattern blends; §6.5 renders solid and none faithfully"),
        (Features.F_PARSE_RichText, [FeatureStatus.Rendered, FeatureStatus.Approximated], "§7 names legacy run properties; a run without them is faithful"),
        (Features.F_PARSE_Phonetic, [FeatureStatus.Skipped, FeatureStatus.Unsupported], "§7 names phonetics *displayed*; present-but-not-displayed has no visual impact"),

        // ---- FS-03 §14's anchored frames: the same split, and it is the frame's own @hidden that
        // decides which. This front paints nothing at all, so a frame of a kind IT reports is absent
        // from the page — §7's second band — while one carrying xdr:cNvPr/@hidden is not shown in
        // Excel either and covers no cell (FS-03 OPEN-50), which is a detection with no visual
        // impact and so §7's first. The wording is deliberately identical across the rows: what
        // differs between them is the id, an occurrence's location and the detail, never the band.
        //
        // **Three ids left this list with RE-1162 phase 4a** — F-LAY-shape, F-LAY-connector and
        // F-LAY-group-shape — **and a fourth with phase 5**, F-LAY-textbox, because this front no
        // longer records them: FS-19 §11 gives a kind layer 7 draws to the layer, which grades it
        // `rendered` or `approximated` as its own rules decide. Their bands are FS-19's to state and
        // this policy has nothing to say about them.
        // **F-IMG-picture left it with RE-1248** on exactly that rule: layer 7's picture arm
        // records every picture, at the band FS-03 §14.1 gives it. F-LAY-slicer has left it the same
        // way: its arm is FS-03 §14.2's.
        (Features.F_LAY_Shape, [FeatureStatus.Skipped, FeatureStatus.Unsupported], "FS-03 §14: a frame that is neither picture, shape, chart nor diagram is not drawn; a hidden one would not have printed"),
        (Features.F_LAY_Smartart, [FeatureStatus.Skipped, FeatureStatus.Unsupported], "FS-03 §14: a SmartArt frame is not drawn; a hidden one would not have printed"),
        (Features.F_PARSE_Workbook, [FeatureStatus.Rendered, FeatureStatus.Skipped, FeatureStatus.Unsupported], "§4.1 read as written; §4.9's dialog/macro sheets take the same selected/unselected split as a chartsheet"),
        (Features.F_PARSE_DefinedNames, [FeatureStatus.Rendered, FeatureStatus.Skipped, FeatureStatus.Unsupported], "§4.6: a name that is not a literal reference union is unsupported when it is a print name (it would change printed output) and skipped otherwise"),
        (Features.F_PARSE_MergedCells, [FeatureStatus.Rendered, FeatureStatus.Approximated, FeatureStatus.Skipped], "§4.7: a dropped overlap still renders its cells (approximated); a @ref naming no rectangle contributes nothing"),
        (Features.F_PARSE_CellValues, [FeatureStatus.Rendered, FeatureStatus.Approximated, FeatureStatus.Skipped], "§4.3: a value rendered as text rather than as its type is inexact; one the reader cannot place contributes nothing"),
        (Features.F_PARSE_DateSystems, [FeatureStatus.Rendered, FeatureStatus.Approximated], "§4.4: an ISO date outside the date system's range renders as text"),
        (Features.F_PARSE_Worksheet, [FeatureStatus.Rendered, FeatureStatus.Approximated, FeatureStatus.Skipped, FeatureStatus.Unsupported], "§3/§4.2: normalised order and superseded cells are inexact, unaddressable ones contribute nothing, and a dropped CF rule would have changed printed output"),
        (Features.F_STY_ColorsTheme, [FeatureStatus.Rendered, FeatureStatus.Approximated], "§6.7.2: a substituted colour is inexact"),
        (Features.F_STY_ColorsIndexed, [FeatureStatus.Rendered, FeatureStatus.Approximated], "§6.7.1: same"),
        (Features.F_STY_NumfmtTable, [FeatureStatus.Rendered, FeatureStatus.Approximated], "§6.3: an unknown id falls back to General"),

        // ---- model contracts: parsed as written, so rendered and nothing else (§6.2 note) ----
        (Features.F_PARSE_StrictOoxml, [FeatureStatus.Rendered], "§2.3: the strict form is read like the common one"),
        (Features.F_STY_XfResolution, [FeatureStatus.Rendered], "§6.2 read as written"),
        (Features.F_STY_Fonts, [FeatureStatus.Rendered], "§6.4 is a model contract"),
        (Features.F_STY_Borders, [FeatureStatus.Rendered], "§6.6 is a model contract"),
        (Features.F_STY_Alignment, [FeatureStatus.Rendered], "§6.8 is a model contract"),
        (Features.F_STY_Dxf, [FeatureStatus.Rendered], "§6.2's dxf tail is a model contract"),
        (Features.F_PARSE_SharedStrings, [FeatureStatus.Rendered], "§5 read as written"),
        (Features.F_PARSE_InlineStrings, [FeatureStatus.Rendered], "§5's inline path, same"),
        (Features.F_PARSE_FormulaCached, [FeatureStatus.Rendered], "§4.5: the cached value is the contract; a missing one is FS-11's F-REC-missing-cache"),
    ];

    /// <summary>§7's no-visual-impact list, which "never escalates the exit code beyond 1".</summary>
    private static readonly string[] NoVisualImpact =
    [
        Features.F_PARSE_Macros,
        Features.F_PARSE_PivotRefresh,
        Features.F_PARSE_ExternalLinksRefresh,
        Features.F_PARSE_ExternalLinksDetect,
        Features.F_PARSE_DataValidation,
        Features.F_LAY_CommentsPrint,
        Features.F_PARSE_Hyperlinks,
    ];

    public static TheoryData<string> FrontInputs => Fs01DeterminismTests.FrontInputs;

    [Fact]
    public void Every_feature_id_the_front_records_is_classified()
    {
        // The completeness floor. RENDLIO003 forces the id at a call site to be a literal
        // Features.* member, which is what makes a source scan exact here rather than indicative.
        RecordedIds().ShouldBe([.. Policy.Select(static row => row.Id).OrderBy(static id => id, StringComparer.Ordinal)]);
    }

    [Fact]
    public void The_policy_table_lists_no_id_and_no_status_twice()
    {
        // A duplicated row would let two different claims about one id both pass.
        Policy.Select(static row => row.Id).Distinct(StringComparer.Ordinal).Count().ShouldBe(Policy.Length);

        foreach ((string id, FeatureStatus[] statuses, string why) in Policy)
        {
            statuses.Distinct().Count().ShouldBe(statuses.Length, id);
            statuses.ShouldNotBeEmpty(id);
            why.ShouldNotBeNullOrWhiteSpace(id);
        }
    }

    [Theory]
    [MemberData(nameof(FrontInputs))]
    public void No_fixture_records_a_status_the_policy_does_not_allow(string input)
    {
        string path = FrontFixtureInventory.Absolute(input);

        foreach (FeatureEntry entry in Observed(path))
        {
            (string Id, FeatureStatus[] Statuses, string Why) row = Policy
                .SingleOrDefault(candidate => string.Equals(candidate.Id, entry.Id, StringComparison.Ordinal));

            // FS-11's ids reach these reports too (the off-mode pass runs inside WorksheetRun);
            // they are FS-11 §2's to classify, not §7's.
            if (row.Id is null)
            {
                entry.Id.ShouldStartWith(
                    "F-REC-",
                    Case.Sensitive,
                    $"{input}: {entry.Id} is recorded by the front and §7's policy table does not classify it");
                continue;
            }

            if (!row.Statuses.Contains(entry.Status))
            {
                throw new ShouldAssertException(
                    $"{input}: {entry.Id} is {entry.Status} and §7's policy allows only "
                    + $"{string.Join(", ", row.Statuses)} — {row.Why}");
            }
        }
    }

    [Fact]
    public void Every_construct_section_7_puts_in_the_skipped_band_is_skipped()
    {
        // §7's first list, driven: the detect-only fixture carries macros, external links,
        // connections/pivotCache/customXml, comments, validations and hyperlinks at once.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DetectOnlyParts));

        foreach (string id in NoVisualImpact)
        {
            run.Feature(id, FeatureStatus.Skipped).Count.ShouldBeGreaterThan(0, id);
        }

        // "never escalate the exit code beyond 1" — the clause is about the whole band together,
        // so it is asserted on the run that carries all of it rather than one id at a time.
        run.ExitCode.ShouldBe(1);
        run.Features.ShouldAllBe(static entry => entry.Status != FeatureStatus.Unsupported);
    }

    [Fact]
    public void Protection_and_calc_chain_are_the_bands_two_silent_members()
    {
        // §7 lists protection and calcChain in the skipped band, and FS-01 gives neither a feature
        // id — OPEN-25 is open about exactly that. So the honest assertion is the one the FS
        // supports: each is reported (protection as W1027 info) or deliberately silent (calcChain),
        // and neither produces an occurrence that could escalate the verdict. Asserted here so the
        // gap is visible in the audit rather than absent from it.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DetectOnlyParts));

        run.Warning(ParseWarnings.ProtectionPresent).Severity.ShouldBe(WarningSeverity.Info);
        run.Features
            .SelectMany(static entry => entry.Locations)
            .Where(static location => location.ObjectId is not null
                && location.ObjectId.Contains("calcChain", StringComparison.Ordinal))
            .ShouldBeEmpty();
        run.Warnings
            .Where(static warning => warning.Message.Contains("calcChain", StringComparison.Ordinal))
            .ShouldBeEmpty();
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Every_construct_section_7_puts_in_the_approximated_band_is_approximated()
    {
        // §7's third list, one drive each, and each drive is the fixture built for that construct.
        StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.PatternFillsAll))
            .Feature(Features.F_STY_FillsPattern, FeatureStatus.Approximated)
            .Count.ShouldBe(17);

        StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.GradientM1))
            .Feature(Features.F_STY_FillsGradient, FeatureStatus.Approximated)
            .Count.ShouldBeGreaterThan(0);

        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.RichTextEscapes))
            .Feature(Features.F_PARSE_RichText, FeatureStatus.Approximated)
            .Count.ShouldBe(1);
    }

    [Fact]
    public void An_approximation_on_its_own_is_exit_one_and_never_two()
    {
        // The other half of the band's contract. Driven on the gradient fixture, whose only finding
        // is the midpoint: an approximation that reached exit 2 would tell a caller the file holds
        // content Rendlio would not render, which is a different and false statement.
        StyleRunResult run = StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.GradientM1));

        run.Report.Features.ShouldAllBe(static entry => entry.Status != FeatureStatus.Unsupported);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void The_policy_table_covers_every_status_the_report_can_carry()
    {
        // A band the table forgot entirely would be invisible above. Every declared FeatureStatus
        // has to appear on some row, so adding a fifth status to FS-09 §3 lands here.
        foreach (FeatureStatus status in Enum.GetValues<FeatureStatus>())
        {
            Policy.ShouldContain(row => row.Statuses.Contains(status), status.ToString());
        }
    }

    /// <summary>
    /// Every <c>Features.*</c> id the front's sources name at a <c>ReportBuilder.Add</c> call site,
    /// ordered. Scanned out of <c>Rendlio.Ooxml</c> alone: <c>Rendlio.Model</c> records nothing (it
    /// holds no accumulator) and <c>Rendlio.Report</c>'s only mentions are the generated registry
    /// and its own tests' scaffolding.
    /// </summary>
    private static IReadOnlyList<string> RecordedIds() =>
    [
        .. FrontSource.Files
            .Where(static file => file.Id.StartsWith("Rendlio.Ooxml/", StringComparison.Ordinal))
            .SelectMany(static file => FeatureConstant().Matches(file.Code).Select(static match => match.Groups["member"].Value))
            .Select(Registered)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static id => id, StringComparer.Ordinal),
    ];

    /// <summary>The registry id a generated <c>Features</c> member name stands for.</summary>
    private static string Registered(string member)
    {
        string? value = (string?)typeof(Features)
            .GetField(member)
            .ShouldNotBeNull($"Features.{member} is named in the sources but is not a generated member")
            .GetValue(null);

        return value.ShouldNotBeNull(member);
    }

    /// <summary>Every feature entry the front's two runs record for one workbook.</summary>
    private static IEnumerable<FeatureEntry> Observed(string path) =>
        WorksheetRun.BuildFile(path).Report.Features.Concat(StyleRun.BuildFile(path).Report.Features);

    [GeneratedRegex(@"Features\.(?<member>F_[A-Za-z0-9_]+)", RegexOptions.CultureInvariant)]
    private static partial Regex FeatureConstant();
}
