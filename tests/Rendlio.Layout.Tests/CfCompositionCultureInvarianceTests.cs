using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-00 §3 R4 over FS-04 §6: neither a composed facet value nor the display text a claimed
/// <c>numFmt</c> produces nor anything §6 writes into the report moves with the host's ambient
/// culture.
/// </summary>
/// <remarks>
/// <para><b>The gap this file closes.</b>
/// <c>CfEvaluatorTests.Evaluating_under_any_current_culture_changes_nothing</c> sweeps
/// <see cref="CfFixtureNames.All"/>, which <c>CF/dxf-merge</c> is now in — but its description
/// stops at <em>which</em> facets were claimed and by which priority. §6 step 3 is what turns those
/// claims into values, and no culture-scoped test composed one before this file: not a facet value,
/// not the format code the <c>numFmt</c> facet replaces, and not the display string that code
/// produces.</para>
/// <para><b>The display string is the one to press.</b> The parent's acceptance grades this front
/// CRITICAL for one reason: a wrong <c>numFmt</c> changes a numeric token (C-TEXT-NUM), and a
/// changed display string is a changed measured width, which through row heights is a changed page
/// count. A composition that handed FS-02 the right code and a format engine that then printed it
/// through the ambient culture would produce <c>123450,00%</c> on a German machine and
/// <c>123450.00%</c> here, with every facet assertion in <see cref="DxfMergeFixtureTests"/> still
/// green. The same run also crosses FS-01's parse of <c>&lt;v&gt;1234.5&lt;/v&gt;</c>, which a
/// culture-sensitive reader turns into twelve thousand.</para>
/// <para><b>Two kinds of hostile culture, for the two things they catch.</b> The <b>synthetic</b>
/// one is a clone of the invariant culture carrying a comma decimal separator, a dot group
/// separator and a negative sign of <c>!</c> — no real locale spells a minus that way, which is
/// what makes a leaked sign visible in a warning message rather than merely plausible. The
/// <b>real</b> ones are the <c>tr-TR</c>/<c>de-DE</c>/<c>ar-SA</c> trio the sibling files force,
/// and they are the ICU build the Linux runner has and this box does not — row 3 of
/// <c>docs/DEVELOPMENT.md</c> §6's platform checklist. The shape, and the self-check that stops
/// either decaying into a no-op, are <see cref="PageSetupCultureInvarianceTests"/>'.</para>
/// <para>Every assertion compares a culture-scoped run against the <em>invariant</em> one, so this
/// file states one thing — "the culture changes nothing" — and never a second copy of §6's rules.
/// <see cref="DxfMergeFixtureTests"/> and <see cref="CfCompositionTests"/> own those.</para>
/// </remarks>
public sealed class CfCompositionCultureInvarianceTests
{
    /// <summary>B1's display text under its base <c>General</c>, through the FS-02 engine.</summary>
    private const string BaseDisplay = "1234.5";

    /// <summary>B1's display text under the <c>0.00%</c> the rule claims.</summary>
    private const string ClaimedDisplay = "123450.00%";

    [Fact]
    public void The_whole_composition_is_the_same_under_a_comma_decimal_culture()
    {
        // Every cell of the fixture composed, and every warning §6 raised, against the invariant
        // run — so a culture reaching the base style, a facet value, FS-01 §6.3's ladder or
        // W2510/W2511's message holes lands here whichever of them it was.
        string invariant = Describe(Run());

        InCommaDecimalCulture(() => Describe(Run())).ShouldBe(invariant);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_whole_composition_is_the_same_under_a_real_foreign_culture(string culture)
    {
        // Real ICU rather than a hand-built NumberFormatInfo, because the ICU build on the Linux
        // runner is not the one on this box. tr-TR is the sharpest of the three: it parts i from I,
        // and every format code in this fixture — `0.000`, `#,##0.00`, `0.00%` — is a string this
        // front carries and FS-02 later folds.
        string invariant = Describe(Run());

        InCulture(culture, () => Describe(Run())).ShouldBe(invariant);
    }

    [Fact]
    public void The_claimed_numFmts_display_string_is_the_same_under_a_comma_decimal_culture()
    {
        // The facet the parent grades CRITICAL, end to end and under the culture that would break
        // it: the cached value FS-01 read, through the code §6 claimed, to the text FS-02 prints.
        // A comma decimal separator anywhere on that path reads out as `123450,00%`.
        (string Base, string Claimed) invariant = Displays(Run());

        invariant.ShouldBe((BaseDisplay, ClaimedDisplay));
        InCommaDecimalCulture(() => Displays(Run())).ShouldBe(invariant);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_claimed_numFmts_display_string_is_the_same_under_a_real_foreign_culture(string culture)
    {
        InCulture(culture, () => Displays(Run())).ShouldBe((BaseDisplay, ClaimedDisplay));
    }

    [Fact]
    public void The_substituted_numFmtId_is_reported_with_the_invariant_sign()
    {
        // FS-01 §6.3's unknown arm, whose W2001 prints the id the file stated. A `@numFmtId` is
        // carried as an int and a file may state a negative one, so the hole has a negative number
        // to format — and under this culture a message built through the ambient culture reads
        // `Unknown numFmtId !5` , which no consumer grepping FS-01's own wording would ever find.
        // The same sentence WarningMessageTable's own remarks make load-bearing: a warning that
        // reads differently on two machines is not a contract.
        BuiltInFormatCodes.Resolve(customFormats: null, -5).Origin.ShouldBe(NumberFormatOrigin.Unknown);

        ReportWarning warning = InCommaDecimalCulture(() => Warn(id: -5));

        warning.Code.ShouldBe(ParseWarnings.UnknownNumberFormatId);
        warning.Message.ShouldBe("Unknown numFmtId -5; General used.");
        warning.Message.ShouldNotContain("!");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_approximated_numFmtId_is_reported_the_same_under_a_real_foreign_culture(string culture)
    {
        // FS-02 §16.2's alias arm and the other of the two holes this front fills: an id and the
        // code substituted for it. The code is a format string, which is the member a culture-aware
        // comparer or casing would reach.
        //
        // Id 27 raises W2112 as well — it aliases id 14, which §16.3 makes machine-composed — and
        // that row has the same two holes, so it is held to the same standard here rather than
        // left as the one message in this front nothing checks.
        InCulture(culture, () => Warn(id: 27, NumberFormatWarnings.BuiltInApproximated).Message)
            .ShouldBe("Built-in numFmtId 27 approximated with 'm/d/yyyy'");

        InCulture(culture, () => Warn(id: 27, NumberFormatWarnings.BuiltInMachineComposed).Message)
            .ShouldBe("Built-in numFmtId 27 has no single code; pinned to 'm/d/yyyy'");
    }

    [Fact]
    public void The_ladder_resolves_the_same_code_under_a_comma_decimal_culture()
    {
        // §6's one facet whose value is not written out in the dxf. The lookup is by int and the
        // answer is a string, so there is nothing here a culture should reach — which is exactly
        // why it is worth a line: the arm that resolves an id is the arm a later reader is most
        // likely to reach for a `ToString()` in.
        string?[] invariant = Codes();

        InCommaDecimalCulture(Codes).ShouldBe(invariant);
        invariant.ShouldBe([BuiltInFormatCodes.General, "m/d/yyyy", "0.00%", "0.000"]);
    }

    /// <summary>The four codes FS-01 §6.3's ladder answers with, one per arm.</summary>
    private static string?[] Codes() =>
    [
        CfComposition.CodeOf(new DxfNumberFormat(Id: 9999, Code: null), StyleTable.Synthetic),
        CfComposition.CodeOf(new DxfNumberFormat(Id: 27, Code: null), StyleTable.Synthetic),
        CfComposition.CodeOf(new DxfNumberFormat(Id: 166, Code: "0.00%"), StyleTable.Synthetic),
        Run().BaseAt("A1").NumberFormatCode,
    ];

    /// <summary>B1's display text before and after §6's claim, through the real FS-02 engine.</summary>
    private static (string Base, string Claimed) Displays(CfRunResult run)
    {
        CellRef at = A1.Parse("B1");
        Cell cell = run.Sheet.Rows.Single(row => row.Index1 == at.Row1).Cells.Single(candidate => candidate.Ref == at);
        var value = Rendlio.NumberFormats.CellValue.ForNumber(((Rendlio.Model.CellValue.Number)cell.Value).Value);

        return (Render(run.BaseAt("B1").NumberFormatCode, value), Render(run.ComposedAt("B1").NumberFormatCode, value));
    }

    /// <summary>A format code and a value through the real FS-02 engine, as its display string.</summary>
    private static string Render(string code, in Rendlio.NumberFormats.CellValue value)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            code,
            CultureSpec.EnUs,
            date1904: false,
            IndexedPalette.Default.LegacyValues);

        compiled.Diagnostics.ShouldBeEmpty(code);
        return string.Concat(engine.Format(value, compiled).Segments
            .OfType<OutText>()
            .Select(static segment => segment.Text));
    }

    /// <summary>The one warning §6 raises for a rule whose dxf claims its format by id alone.</summary>
    private static ReportWarning Warn(int id) => Warn(id, code: null);

    /// <summary>
    /// The one warning this front raises for an id, or — when <paramref name="code"/> is given —
    /// the one it raises under that code.
    /// </summary>
    /// <param name="id">The dxf's <c>numFmtId</c>.</param>
    /// <param name="code">
    /// The warning code to select, for an id that raises more than one. Since FS-02 §16.3 landed,
    /// a reserved id aliasing a machine-composed one raises both W2103 and W2112, so a caller that
    /// wants one of them has to say which — and one that expects a single warning still gets the
    /// single-item check.
    /// </param>
    /// <returns>The warning.</returns>
    private static ReportWarning Warn(int id, string? code)
    {
        var report = new ReportBuilder(CfRun.Messages);
        CfDxfReport.Report(
            report,
            "Sheet1",
            Rule(),
            DxfRecord.None with { NumberFormat = new DxfNumberFormat(id, Code: null) },
            StyleTable.Synthetic);

        IReadOnlyList<ReportWarning> warnings = CfRun.Seal(report).Warnings;

        return code is null
            ? warnings.ShouldHaveSingleItem()
            : warnings.Single(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));
    }

    /// <summary>A rule of the shape §6's report reads — its kind and its range.</summary>
    private static CfRule Rule() => new(
        Priority: 1,
        CfRuleType.NotContainsBlanks,
        StopIfTrue: false,
        DxfId: 0,
        Ranges: [new CellRange(A1.Parse("A1"), A1.Parse("A9"))],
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
        DataBar: null,
        IconSet: null,
        TwinId: null);

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.DxfMerge);

    /// <summary>
    /// The whole of what §6 produced for the fixture, flattened to text — every cell's eleven
    /// composed facets and every warning, each scalar written with an explicit invariant format so
    /// the description itself can never be what varies.
    /// </summary>
    private static string Describe(CfRunResult run)
    {
        var text = new StringBuilder();
        int cells = 0;

        foreach (Row row in run.Sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                string reference = cell.Ref.ToA1();
                CfCellFormat @base = run.BaseAt(reference);
                CfCellFormat composed = run.ComposedAt(reference);

                text.Append(CultureInfo.InvariantCulture, $"{reference} base={Facets(@base)}\n");
                text.Append(CultureInfo.InvariantCulture, $"{reference} composed={Facets(composed)}\n");
                cells++;
            }
        }

        foreach (ReportWarning warning in run.Warnings)
        {
            text.Append(CultureInfo.InvariantCulture, $"warn {warning.Code} {warning.Severity} ");
            text.Append(CultureInfo.InvariantCulture, $"{warning.Message} {warning.Location?.Ref}\n");
        }

        foreach (FeatureEntry entry in run.Features)
        {
            text.Append(CultureInfo.InvariantCulture, $"feat {entry.Id} {entry.Status} x{entry.Count} {entry.Detail}\n");
        }

        // Not vacuous: the sweep really did cross the cells whose composition varies. A fixture
        // that lost its rows would otherwise leave every comparison above true of nothing.
        cells.ShouldBe(5);
        run.Warnings.Count.ShouldBe(10);

        return text.ToString();
    }

    /// <summary>One composed format as one line, in <see cref="CfFacet"/> order.</summary>
    private static string Facets(CfCellFormat format) => string.Create(
        CultureInfo.InvariantCulture,
        $"{format.Bold} {format.Italic} {format.Strike} {format.Underline} {format.FontColor} "
            + $"{format.Fill} {format.Left} {format.Right} {format.Top} {format.Bottom} "
            + $"'{format.NumberFormatCode}'");

    /// <summary>Runs <paramref name="body"/> under a real named culture, then restores it.</summary>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The control the sibling files need for the same reason: under InvariantGlobalization
            // setting the culture does nothing at all, and a test that then compares two identical
            // runs passes forever. None of the three separates fractions with a dot.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldNotBe("1.5", customMessage: culture);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected.
    /// </summary>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimalCulture();

            // Self-check: if the culture ever stops being hostile these tests become no-ops, and a
            // no-op that asserts equality between two identical runs passes forever.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            (-2.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!2,5");
            double.Parse("1234.5", CultureInfo.CurrentCulture).ShouldBe(12345.0);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>The hostile culture: comma fractions, dot groups, and foreign signs.</summary>
    private static CultureInfo CommaDecimalCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
