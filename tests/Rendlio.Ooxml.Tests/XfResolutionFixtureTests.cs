using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The three FS-01 §6.2/§6.3 fixtures, end to end through the real container guards, the real
/// part graph and the real <see cref="StyleTableReader"/>: <c>STY/xf-apply-flags</c>,
/// <c>STY/rowcol-precedence</c> and <c>STY/numfmt-builtin-ids</c>.
/// </summary>
/// <remarks>
/// <para><c>STY/xf-apply-flags</c> is the fixture that closed <b>OPEN-1</b>, and the numbered
/// assertions below are the ones its <c>README.md</c> writes out. Its ground truth is an oracle
/// run against Excel 16.0.20228.20190 recorded in
/// <c>docs/internal/oracle-probes/FS-01-open-1-6-7-9.md</c> §3 — not a reading of Rendlio.</para>
/// <para><c>STY/numfmt-builtin-ids</c> is asserted at the <b>plumbing</b> level only. Its full
/// assertion set needs FS-02's <c>Compile</c> to render the ids, and <c>Rendlio.NumberFormats</c>
/// is still an empty project — see the fixture's README.</para>
/// </remarks>
public sealed class XfResolutionFixtureTests
{
    /// <summary>The loud values <c>STY/xf-apply-flags</c>' <c>cellXfs</c> entries carry.</summary>
    private const int OwnNumberFormatId = 165;
    private const int OwnFontId = 2;
    private const int OwnFillId = 3;
    private const int OwnBorderId = 2;

    /// <summary>The loud values its <c>cellStyleXfs</c> master carries — MASTER must never win.</summary>
    private const int MasterNumberFormatId = 164;
    private const int MasterFontId = 1;
    private const int MasterFillId = 2;
    private const int MasterBorderId = 1;

    /// <summary>
    /// The 6 × 6 matrix of <c>input.xlsx</c>: one group per row of the workbook, and the six
    /// variants across its columns. The <c>cellXfs</c> index of each cell is its <c>@s</c>, which
    /// the fixture writes in reading order from 3.
    /// </summary>
    public static TheoryData<string, int, bool> MatrixCases
    {
        get
        {
            var data = new TheoryData<string, int, bool>();
            string[] groups = ["numFmt", "font", "fill", "border", "alignment", "protection"];
            for (int group = 0; group < groups.Length; group++)
            {
                for (int variant = 0; variant < 6; variant++)
                {
                    // B..D are the three own-value-present variants (flag absent / "0" / "1");
                    // E..G are the three own-value-absent ones.
                    data.Add(groups[group], (group * 6) + 3 + variant, variant < 3);
                }
            }

            return data;
        }
    }

    /// <summary>Every <c>s(cell)</c> case <c>STY/rowcol-precedence</c> writes.</summary>
    public static TheoryData<string, int, string> PrecedenceCases
    {
        get
        {
            var data = new TheoryData<string, int, string>();
            foreach (StyleFixtures.PrecedenceCase one in StyleFixtures.PrecedenceCases)
            {
                data.Add(one.Reference, one.ExpectedXf, one.Markup);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(MatrixCases))]
    public void Assertions_1_and_2_the_cellXf_decides_and_the_flags_do_not(string group, int index, bool present)
    {
        // README assertions 1 and 2: for each of the 18 present-cases the effective group value is
        // the cellXf's OWN value whatever the apply* flag says, and for each of the 18
        // absent-cases it is the SCHEMA DEFAULT — never the master's.
        CellFormat format = ApplyFlags().Table.Resolve(index);

        Group(format, group).ShouldBe(present ? Own(group) : Default(group), $"{group} xf {index}");
    }

    [Fact]
    public void Assertion_3_a_bare_xf_resolves_to_the_default_in_all_six_groups()
    {
        // B1 is `<xf xfId="1"/>` — every group absent, pointing at a master loud in all six.
        ApplyFlags().Table.Resolve(1).ShouldBe(CellFormat.Default with { StyleXfId = 1 });
    }

    [Fact]
    public void Assertion_4_an_all_own_xf_resolves_to_its_own_values_in_all_six_groups()
    {
        ApplyFlags().Table.Resolve(2).ShouldBe(new CellFormat(
            OwnNumberFormatId,
            OwnFontId,
            OwnFillId,
            OwnBorderId,
            CellAlignment.Default with { Horizontal = HorizontalAlignment.Right },
            new CellProtection(Locked: true, Hidden: true),
            StyleXfId: 1));
    }

    [Fact]
    public void Assertion_5_none_of_this_is_a_deviation()
    {
        StyleRunResult run = ApplyFlags();

        run.Fault.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
        run.Feature(Features.F_STY_XfResolution, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_master_is_parsed_even_though_it_never_wins()
    {
        // The probe's own control: `wb.Styles` carried ProbeMaster with the exact master values, so
        // "MASTER never wins" is a resolution result and not a parse failure. The same has to be
        // true here or assertions 1–2 would pass vacuously.
        StyleTable table = ApplyFlags().Table;

        table.NamedFormats[1].ShouldBe(new CellFormat(
            MasterNumberFormatId,
            MasterFontId,
            MasterFillId,
            MasterBorderId,
            CellAlignment.Default with
            {
                Horizontal = HorizontalAlignment.Center,
                Vertical = VerticalAlignment.Top,
            },
            new CellProtection(Locked: false, Hidden: false),
            StyleXfId: null));

        table.NamedStyles.Select(static style => style.Name).ShouldBe(["Normal", "ProbeMaster"]);
        table.NumberFormats.Keys.Order().ShouldBe([MasterNumberFormatId, OwnNumberFormatId]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Assertion_6_a_loud_Normal_style_contributes_nothing_either(int index)
    {
        // B2–F2 of input-loud-normal.xlsx. The Normal style declares loud values in all six
        // groups; every one of these cells still resolves to the schema default.
        //
        // The README's caveat applies to the FONT group of these five cells only: Excel did not
        // honour the fontId that workbook declares on cellStyleXfs[0], so there "fell back to
        // fonts[0]" and "inherited from Normal" predict the same reading. The font group is
        // settled by input.xlsx instead, whose master DID come back loud. The other five groups
        // are decisive here.
        CellFormat format = LoudNormal().Table.Resolve(index);

        format.NumberFormatId.ShouldBe(0);
        format.FontId.ShouldBe(0);
        format.FillId.ShouldBe(0);
        format.BorderId.ShouldBe(0);
        format.Alignment.ShouldBe(CellAlignment.Default);
        format.Protection.ShouldBe(CellProtection.Default);
    }

    [Fact]
    public void Assertion_7_apply_zero_beside_a_present_id_still_uses_the_own_value()
    {
        // G2: `<xf fontId="2" xfId="0" applyFont="0"/>`. §6.2's decisive case — the previously
        // documented rule said this inherits, and it does not.
        LoudNormal().Table.Resolve(6).FontId.ShouldBe(OwnFontId);
    }

    [Fact]
    public void Assertion_8_an_out_of_range_xfId_is_W2007_with_no_formatting_effect()
    {
        // F2: `<xf xfId="99"/>` against a one-entry cellStyleXfs.
        StyleRunResult run = LoudNormal();

        run.Warning(ParseWarnings.XfIdOutOfRange).Message
            .ShouldBe("xfId 99 out of range; named-style membership unresolved (no effect on formatting).");
        run.Table.Resolve(5).ShouldBe(CellFormat.Default with { StyleXfId = 99 });

        // The record still says which style the cell claimed membership of; it just has no effect.
        run.Feature(Features.F_STY_XfResolution, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.HasFeature(Features.F_STY_XfResolution, FeatureStatus.Approximated).ShouldBeFalse();
    }

    [Fact]
    public void The_workbook_default_font_is_the_one_the_Normal_style_names()
    {
        // §6.1's rule as written. input-loud-normal.xlsx is the interesting one: its Normal names
        // cellStyleXfs[0], which declares fontId 1.
        //
        // The probe found Excel NOT honouring that declaration (Styles("Normal") came back
        // Calibri 11). That is one incidental datapoint tracked on RE-43, not a resolution — §6.1
        // still reads as it reads, and this asserts §6.1.
        LoudNormal().Table.DefaultFontId.ShouldBe(MasterFontId);
        ApplyFlags().Table.DefaultFontId.ShouldBe(0);
    }

    [Theory]
    [MemberData(nameof(PrecedenceCases))]
    public void The_style_index_of_a_cell_follows_section_6_2s_order(string reference, int expected, string markup)
    {
        // STY/rowcol-precedence, resolved the way a consumer will: the worksheet pass supplies the
        // cell, its row and the sheet's cols spans, and StyleTable.StyleIndexFor picks the index.
        Sheet sheet = WorksheetRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.RowColPrecedence)).Only.Sheet;
        (Row row, Cell cell) = Find(sheet, reference);

        StyleTable.StyleIndexFor(cell, row, sheet.Columns).ShouldBe(expected, $"{reference}: {markup}");
    }

    [Fact]
    public void The_precedence_fixture_resolves_through_its_own_style_table()
    {
        // The other half of the same fixture: the index selected above indexes a real cellXfs
        // table, and each of the four markers comes back as its own distinguishable format.
        StyleRunResult run = StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.RowColPrecedence));
        Sheet sheet = WorksheetRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.RowColPrecedence)).Only.Sheet;

        run.Fault.ShouldBeNull();
        run.Warnings.ShouldBeEmpty();
        run.Table.CellFormats.Select(static format => format.NumberFormatId).ShouldBe([0, 164, 165, 166]);

        foreach (StyleFixtures.PrecedenceCase one in StyleFixtures.PrecedenceCases)
        {
            (Row row, Cell cell) = Find(sheet, one.Reference);
            int index = StyleTable.StyleIndexFor(cell, row, sheet.Columns);

            run.Table.TryResolve(index, out CellFormat format).ShouldBeTrue(one.Reference);
            format.ShouldBeSameAs(run.Table.CellFormats[one.ExpectedXf], one.Reference);
        }
    }

    [Fact]
    public void The_precedence_fixture_is_read_in_document_order()
    {
        // The fixture's subject is §6.2's selection, so §3's normalisation must not be running:
        // a W1030 here would mean the generator wrote the rows out of order.
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.RowColPrecedence));

        run.Has(ParseWarnings.OutOfOrderRowsOrCells).ShouldBeFalse();
        run.Has(ParseWarnings.CellOutsideSheetLimits).ShouldBeFalse();
    }

    [Fact]
    public void Every_built_in_id_the_numfmt_fixture_uses_resolves_without_a_warning()
    {
        // §6.3's plumbing over FS-02 §16's implicit range: every id 0–49 names a format, so none
        // of them is the W2001 path and the feature is `rendered`.
        StyleRunResult run = NumberFormats();

        run.Fault.ShouldBeNull();
        run.Has(ParseWarnings.UnknownNumberFormatId).ShouldBeFalse();
        run.Feature(Features.F_STY_NumfmtTable, FeatureStatus.Rendered).Count.ShouldBe(1);
        run.ExitCode.ShouldBe(0);

        run.Table.CellFormats.Count.ShouldBe(StyleFixtures.BuiltInNumberFormatIds.Count);
        foreach (int id in StyleFixtures.BuiltInNumberFormatIds)
        {
            run.Table.CellFormats[id].NumberFormatId.ShouldBe(id);
            run.Table.IsKnownNumberFormatId(id).ShouldBeTrue(Invariant(id));
        }
    }

    [Fact]
    public void The_custom_entry_wins_over_the_built_in_id_it_collides_with()
    {
        // §6.3: "custom numFmts/numFmt entries … override the built-in table on collision (valid
        // per ECMA-376; no warning)". Which code FS-02 §16 gives id 5 is FS-02's business; what
        // FS-01 owes is that the workbook's own entry is the one that comes out.
        StyleRunResult run = NumberFormats();

        run.Table.NumberFormats.Keys.ShouldBe([StyleFixtures.OverriddenBuiltInId]);
        run.Table.TryGetNumberFormatCode(StyleFixtures.OverriddenBuiltInId, out string? code).ShouldBeTrue();
        code.ShouldBe(StyleFixtures.OverriddenFormatCode);
        run.Warnings.ShouldBeEmpty();
    }

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static StyleRunResult ApplyFlags() =>
        StyleRun.BuildFile(Path.Combine(RepoPaths.Fixture("STY/xf-apply-flags"), "input.xlsx"));

    private static StyleRunResult LoudNormal() =>
        StyleRun.BuildFile(Path.Combine(RepoPaths.Fixture("STY/xf-apply-flags"), "input-loud-normal.xlsx"));

    private static StyleRunResult NumberFormats() =>
        StyleRun.BuildFile(RepoPaths.FixtureInput(StyleFixtures.NumFmtBuiltInIds));

    private static (Row Row, Cell Cell) Find(Sheet sheet, string reference)
    {
        A1Reference.TryParse(reference, out int column, out int rowIndex).ShouldBe(A1TokenKind.Cell, reference);
        Row row = sheet.Rows.Single(candidate => candidate.Index1 == rowIndex);
        return (row, row.Cells.Single(cell => cell.Ref.Col1 == column));
    }

    /// <summary>One of §6.2's six groups, as the one value that distinguishes it.</summary>
    private static object Group(CellFormat format, string group) => group switch
    {
        "numFmt" => format.NumberFormatId,
        "font" => format.FontId,
        "fill" => format.FillId,
        "border" => format.BorderId,
        "alignment" => format.Alignment.Horizontal,
        "protection" => format.Protection.Hidden,
        _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Not one of §6.2's six groups."),
    };

    private static object Own(string group) => group switch
    {
        "numFmt" => OwnNumberFormatId,
        "font" => OwnFontId,
        "fill" => OwnFillId,
        "border" => OwnBorderId,
        "alignment" => HorizontalAlignment.Right,
        "protection" => true,
        _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Not one of §6.2's six groups."),
    };

    private static object Default(string group) => Group(CellFormat.Default, group);
}
